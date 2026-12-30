using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using HitBuffer = Keen.VRage.Library.Memory.Buffer;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Queries;
using SE2Core;
using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal readonly record struct ShotHit(Vector3D Position, Vector3 Normal, long Target, long Block, int Grid);

// Only use on the simulation thread, during the owning server session.
internal sealed class ShotQuery
{
    private readonly Scene scene;
    private bool reportedFraction,reportedPane;
    private readonly IPhysics physics;
    internal IPhysics Physics=>physics;

    private ShotQuery(Scene scene, IPhysics physics) => (this.scene, this.physics) = (scene, physics);

    internal static ShotQuery? TryCreate()
    {
        if (Sessions.Server is not { IsUnloading:false } server) return null;
        foreach (var component in server.SessionComponents.Components)
            if (component is IPhysics physics) return new(server.Scene, physics);
        return null;
    }

    // 4.1.1.97 PackedUInt32 stores both index and generation in one 64-bit word.
    internal static long Id(DEntity entity) => entity.IsEmpty ? -1 : Unsafe.BitCast<DEntity,long>(entity);
    internal static DEntity Probe(long id) => Unsafe.BitCast<long,DEntity>(id);

    internal static bool IsFiringPiece(DEntity weapon, DEntity body, DEntity block) =>
        !weapon.IsEmpty && (body == weapon || block == weapon);

    // Avoid the native full-range AllHits call that faulted in preflight.
    // Closest normally suffices. Only retry a rejected shape in short local
    // intervals so self-exclusion cannot hide neighboring armor.
    internal bool Forward(Vector3D start,Vector3D direction,double length,CubeBlockComponent weapon,out ShotHit hit)
    {
        var end=start+direction*length;
        if(CastCore(start,end,weapon,out hit,out bool hadCandidates,closest:true))return true;
        if(!hadCandidates)return false;
        for(double offset=0;offset<length;offset+=4)
            if(Cast(start+direction*offset,start+direction*Math.Min(length,offset+4),weapon,out hit))return true;
        return false;
    }

    // False means clear. Query failures propagate to the caller so they cannot grant a permit.
    internal bool Cast(Vector3D from, Vector3D to, CubeBlockComponent? ignoreWeapon,
        out ShotHit hit, bool barrel = false, HashSet<long>? ignored = null, ContactPath? path=null) =>
        CastCore(from,to,ignoreWeapon,out hit,out _,barrel,ignored,path);

    private bool CastCore(Vector3D from, Vector3D to, CubeBlockComponent? ignoreWeapon,
        out ShotHit hit, out bool hadCandidates, bool barrel=false, HashSet<long>? ignored=null,
        ContactPath? path=null, bool closest=false)
    {
        hadCandidates=false;
        hit = default;
        if (barrel && ignoreWeapon == null) throw new ArgumentNullException(nameof(ignoreWeapon));
        if (ignoreWeapon != null && ignoreWeapon.Entity.Scene != scene)
            throw new InvalidOperationException("Mismatched MSW shot scene");
        if (from == to) return false;
        if(!double.IsFinite(from.LengthSquared()+to.LengthSquared()))
            throw new InvalidOperationException("Invalid MSW ray coordinates");
        var line = new LineD(from, to);
        // The owner must stay in one mutable local. Havok may grow the buffer
        // and refresh the borrowed reference during the synchronous call.
        var hits = HitBuffer.Inline8<SweepQueryHit>(Allocator.Heap);
        try
        {
            using var args = SolidRay(from,to);
            // Do not ignore the entire compound body. Separate subcolliders may be
            // adjacent armour, other guns, or custom multi-box blocks on this grid.
            physics.CastRay(hits.GetReference(), in args, closest ? CollisionPreset.Closest : new CollisionPreset(CollisionPresetType.AllHits));
            hadCandidates=hits.Count>0;
            double nearest = double.PositiveInfinity;
            for (int i = 0; i < hits.Count; ++i)
            {
                var candidate = hits[i];
                double fraction=candidate.Fraction;
                if(path==null && fraction>=nearest && fraction<=1)continue;
                var position=candidate.Position;
                var normal=candidate.Normal;
                var body = candidate.Body.IsEmpty ? null :
                    Entity.TryGetFromDataEntity(new DEntityContext(scene, candidate.Body));
                var gridPhysics = body?.TryGet<GridPhysicsComponent>();
                var block = gridPhysics?.TryGetBlockFromHit(
                    candidate.SubCollider, candidate.Position, candidate.Normal);
                block ??= body?.TryGet<CubeBlockComponent>()?.Entity;
                if (block!=null && (ignored?.Contains(Id(block.DEntity))==true ||
                    block.TryGet<CubeBlockComponent>()?.IsDestroyed==true)) continue;
                if (ignoreWeapon != null)
                {
                    // Only the matching block on the compound grid is exempt. No distance,
                    // bore or barrel-length tolerance that could hide neighbouring geometry.
                    if (IsFiringPiece(ignoreWeapon.Entity.DEntity, candidate.Body, block?.DEntity ?? default)) continue;
                    if (barrel && candidate.Body != ignoreWeapon.Grid.Entity.DEntity &&
                        body?.TryGet<CubeBlockComponent>()?.Grid != ignoreWeapon.Grid) continue;
                }
                if (gridPhysics != null && !BlockPhysicsUtils.IsHitBlockSolid(body!, in candidate, in line))
                {
                    // The visibility helper rejects transparent materials as well
                    // as empty openings. Require a real precise collider crossing.
                    if(block==null)continue;
                    var pose=block.Data.GetWorldTransform();
                    var local=WorldTransform.TransformInv(line,pose);
                    var a=(Vector3)local.From;
                    var b=(Vector3)local.To;
                    if(a==b || BlockPhysicsUtils.RaycastBlockPrecisely(block,new Line(a,b)) is not {} precise)
                        continue;
                    position=WorldTransform.Transform(precise.Position,pose);
                    normal=WorldTransform.TransformDirection(precise.Normal,pose);
                    fraction=FirePath.RecoverFraction(Point(from),Point(to),Point(position));
                    if(!reportedPane)
                    {
                        Log.Write($"MSW precise surface accepted block={Id(block.DEntity)}");
                        reportedPane=true;
                    }
                }
                if(!double.IsFinite(position.LengthSquared()) || !float.IsFinite(normal.LengthSquared()))
                    throw new InvalidOperationException("Nonfinite collision geometry");
                if(!(fraction>=0 && fraction<=1))
                {
                    double recovered=FirePath.RecoverFraction(Point(from),Point(to),Point(position));
                    if(!reportedFraction)
                    {
                        Log.Write($"MSW collision fraction raw={fraction:R} projected={recovered:R}");
                        reportedFraction=true;
                    }
                    fraction=recovered;
                    position=from+(to-from)*fraction;
                }
                if(path==null && fraction>=nearest)continue;
                var gridEntity = body?.TryGet<CubeBlockComponent>()?.Grid?.Entity ?? body;
                int grid = gridEntity != null && gridEntity.Data.TryGet<GridIdData>(out var id) ? id.Id : -1;
                if (ignoreWeapon != null && candidate.Body == ignoreWeapon.Grid.Entity.DEntity && grid < 0)
                    throw new InvalidOperationException("Unresolved firing grid");
                long target=Id(candidate.Body),blockId=block==null ? -1 : Id(block.DEntity);
                if(path!=null)
                {
                    path.Add(fraction,new(Point(position),new(normal.X,normal.Y,normal.Z),target,blockId,grid));
                }
                if(fraction>=nearest)continue;
                nearest = fraction;
                hit = new(position,normal,target,blockId,grid);
            }
            return double.IsFinite(nearest);
        }
        finally { hits.Dispose(); }
    }

    private static Point3 Point(Vector3D value)=>new(value.X,value.Y,value.Z);

    private static RayCastArgs SolidRay(Vector3D from,Vector3D to)
    {
        var args=RayCastArgs.CreateFromTo(from,to);
        args.Flags=RayCastFlags.TreatConvexesAsSolid;
        return args;
    }
}

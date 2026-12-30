using System.Reflection;
using Keen.Game2.Simulation.GameSystems.BlockCatalogs;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.DCS.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using HitBuffer = Keen.VRage.Library.Memory.Buffer;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Colliders;
using Keen.VRage.Physics.Queries;
using System.Runtime.CompilerServices;
using ModularShipWeapons.Core.Adapter;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.Game2.Simulation.RuntimeSystems.CoreScenes;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static class CompoundPhysics
{
    public static void Declare()
    {
        if (!Feature.Offline && !ContentRegistration.SpineRequested) return;
        Feature.Define("MSW grid collision", f =>
        {
            catalog = f.NeedField(typeof(BlockPhysicsProvider), "_compositeToCatalogIds");
            var services = typeof(InProcessGameServicesComponent);
            engine = f.NeedField(services,"_physicsEngine");
            provider = f.NeedField(services,"_blockPhysicsProvider");
            f.Postfix(services,"PostInit",typeof(CompoundPhysics),nameof(Ready));
            f.Postfix(typeof(BlockPhysicsProvider), "Dispose", typeof(CompoundPhysics), nameof(Release));
        });
    }

    private static FieldInfo? catalog, engine, provider;

    // Hook the service owner. The small factory can be inlined by the retail JIT.
    private static void Ready(InProcessGameServicesComponent __instance)
    {
        var source = provider!.GetValue(__instance);
        Log.Write($"MSW physics service {source?.GetType().Name ?? "missing"}");
        if (source is not BlockPhysicsProvider blocks || engine!.GetValue(__instance) is not IVRagePhysics physics)
            throw new InvalidOperationException("MSW physics service unavailable");
        if (!Owners.TryGetValue(blocks,out _)) Register(physics,blocks);
    }
    private static readonly ConditionalWeakTable<BlockPhysicsProvider,List<IPhysicsCollider>> Owners = new();

    private static void Release(BlockPhysicsProvider __instance)
    {
        if (!Owners.TryGetValue(__instance,out var owned)) return;
        Owners.Remove(__instance);
        for (int i=owned.Count-1;i>=0;i--) owned[i].Dispose();
    }

    private static void Register(IVRagePhysics physics, BlockPhysicsProvider __result)
    {
        var ids = (Dictionary<EntityCompositeDefinition,int>)catalog!.GetValue(__result)!;
        var pending = new Dictionary<EntityCompositeDefinition,int>();
        var expected = new HashSet<Guid> { BlockRecipe.Spine };
        if (ContentRegistration.ModulesRequested) expected.UnionWith(ModuleCatalog.All.Select(m=>m.Id).Where(ModuleMounts.Custom));
        if (ContentRegistration.TurretRequested) foreach (var turret in ModuleCatalog.Turrets) expected.Add(turret.Id);
        var owned = Owners.GetOrCreateValue(__result);
        foreach (var composite in ids.Keys.ToArray())
        foreach (var cube in composite.Definitions.OfType<CubeBlockDefinition>())
        {
            if (!ModuleMounts.Custom(cube.Guid)) continue;
            var data = ModuleMounts.Geometry(cube.Guid);
            if (!cube.OccupiedGridCellsGroups.SequenceEqual(data.CellGroups))
                throw new InvalidOperationException($"MSW occupancy mismatch {cube.Guid}");
            var regions = BlockPhysicsProvider.GetBlockBounds(cube);
            if (regions.Length != data.CellGroups.Length) throw new InvalidOperationException("MSW lost regions");
            var shape = Create(physics.Colliders,data.CellGroups,owned);
            Verify(shape,data.CellGroups,cube.Guid);
            expected.Remove(cube.Guid);
            pending[composite] = __result.BlockCatalog.Add(regions,shape);
            if (pending[composite]<0) throw new InvalidOperationException($"MSW rejected collider {cube.Guid}");
            Log.Write($"MSW collision ray check {cube.Guid} groups={regions.Length} index={pending[composite]}");
        }
        if (expected.Count != 0) throw new InvalidOperationException("MSW missing colliders " + string.Join(",",expected));
        foreach (var pair in pending) ids[pair.Key] = pair.Value;
        Log.Write($"MSW grid colliders installed {pending.Count}");
    }

    // All revised shapes are extrusions along one native axis. Probe every column,
    // including empty corners and both recessed strips. This runs once per catalog.
    private static void Verify(IPhysicsCollider shape, System.Collections.Immutable.ImmutableArray<BoundingBoxI> boxes, Guid id)
    {
        var instances=HitBuffer.Inline16<ICompoundCollider.CompoundInstance>(Allocator.Heap);
        try
        {
            ((IStaticCompoundCollider)shape).GetInstances(instances.GetReference());
            if (instances.Count!=boxes.Length) throw new InvalidOperationException($"MSW wrong leaf count {id}");
            foreach (var box in boxes)
            {
                bool matched = false;
                for (int k=0;k<instances.Count;k++)
                {
                    var leaf = instances[k];
                    var aabb = leaf.Collider.GetBoundingBox(leaf.Orientation);
                    var lo = aabb.Min + leaf.Translation;
                    var hi = aabb.Max + leaf.Translation;
                    if ((lo - ((Vector3)box.Min*.25f-new Vector3(.125f))).Length()<.002f &&
                        (hi - ((Vector3)box.Max*.25f+new Vector3(.125f))).Length()<.002f)
                        matched=true;
                }
                if (!matched) throw new InvalidOperationException($"MSW missing native box {id} {box} first={instances[0].Translation} {instances[0].Collider.GetBoundingBox(Quaternion.Identity)}");
            }
        }
        finally { instances.Dispose(); }
        var actual = shape.GetBoundingBox(Quaternion.Identity);
        Log.Write($"MSW collider {id} native bounds {actual}");
        VerifyColumns(shape,boxes,id,Quaternion.Identity);
    }

    private static void VerifyColumns(IPhysicsCollider shape, System.Collections.Immutable.ImmutableArray<BoundingBoxI> boxes, Guid id, Quaternion rotation)
    {
        var bounds = ModuleMounts.Geometry(id).Bounds;
        var alongX = ComponentCatalog.Current.ById[id].Native.ProbeAxis == Core.Cell.X;
        var axis = alongX ? Vector3.UnitX : Vector3.UnitY;
        int start = alongX ? bounds.Min.Y : bounds.Min.X;
        int end = alongX ? bounds.Max.Y : bounds.Max.X;
        for (int i=start;i<=end;i++)
        for (int z=bounds.Min.Z;z<=bounds.Max.Z;z++)
        {
            var cell = alongX ? new Vector3I(bounds.Min.X,i,z) : new Vector3I(i,bounds.Min.Y,z);
            // Occupancy maxima are inclusive. BoundingBoxI.Contains excludes the upper plane.
            bool solid = boxes.Any(b=>cell.X>=b.Min.X && cell.X<=b.Max.X &&
                cell.Y>=b.Min.Y && cell.Y<=b.Max.Y && cell.Z>=b.Min.Z && cell.Z<=b.Max.Z);
            var startPoint = Vector3.Transform((Vector3)cell*.25f-axis,rotation);
            using var args = RayCastArgs.CreateFromDirection(startPoint,Vector3.Transform(axis,rotation),5);
            var hits=HitBuffer.Inline1<ColliderSweepQueryHit>(Allocator.Heap);
            try
            {
                shape.CastRay(hits.GetReference(),in args,rotation,CollisionPreset.Closest);
                if ((hits.Count>0)!=solid) throw new InvalidOperationException($"MSW collider mismatch {id} at {cell} expected={solid} hits={hits.Count}");
            }
            finally { hits.Dispose(); }
        }
    }

    private static IPhysicsCollider Create(IPhysicsColliders factory, System.Collections.Immutable.ImmutableArray<BoundingBoxI> boxes,List<IPhysicsCollider> owned)
    {
        // StaticCompoundColliderArgs borrows the input for allocation only.
        // Keep the child collider leases in owned, independent of this descriptor.
        var parts = new Buffer<ICompoundCollider.CompoundInstance>(boxes.Length,Allocator.Heap);
        try
        {
            foreach (var box in boxes)
            {
                var center = (Vector3)(box.Min+box.Max)*.125f;
                var half = (Vector3)(box.Max-box.Min+Vector3I.One)*.125f;
                var child = factory.AllocateCollider(new BoxColliderArgs(half));
                owned.Add(child);
                // Use the instance transform for offsets, including asymmetric pivots.
                parts.Add(new ICompoundCollider.CompoundInstance(child,center,Quaternion.Identity,Vector3.One));
            }
            var compound = factory.AllocateCollider(new StaticCompoundColliderArgs(parts));
            owned.Add(compound);
            return compound;
        }
        finally { parts.Dispose(); }
    }
}

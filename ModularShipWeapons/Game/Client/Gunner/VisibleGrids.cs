using System.Reflection;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Client.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using HitBuffer=Keen.VRage.Library.Memory.Buffer;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Queries;
using MSW.Turrets;
using SE2Core;
using N=System.Numerics;

namespace ModularShipWeapons.Game;

// Only client first hits. A replicated native candidate or an independently
// confirmed local owner is required even for a visible, solid grid.
internal static partial class GunnerHud
{
    internal sealed class VisibleGrids
    {
        private static readonly FieldInfo? targets=typeof(TargetingGridClientComponent)
            .GetField("_gridTargets",BindingFlags.NonPublic|BindingFlags.Instance);
        private readonly record struct Sampled(Entity Entity,Vector3D Local,string Label);
        private readonly Sampled[] seen=new Sampled[6];
        private readonly HashSet<Entity> own=new();
        private long next;
        private bool failed;
        private int count,phase;

        internal void Reset()
        {
            Array.Clear(seen);
            own.Clear();
            failed=false;
            next=count=phase=0;
        }

        internal GridSet Sample(CubeBlockComponent weapon,WorldTransform view,double range,long now,float zoom)
        {
            if(failed || !(range>0) || Sessions.Client is not {IsUnloading:false} client) return default;
            try
            {
                foreach(var component in client.SessionComponents.Components)
                    if(component is IPhysics physics) return Query(weapon,view,range,now,zoom,physics);
            }
            catch(Exception ex)
            {
                Reset();
                failed=true;
                Log.Write($"MSW optical contacts unavailable: {ex.Message}");
            }
            return default;
        }

        private GridSet Query(CubeBlockComponent weapon,WorldTransform view,double range,long now,float zoom,IPhysics physics)
        {
            var grid=weapon.Grid;
            var scene=weapon.Entity.Scene;
            var components=Sessions.Client!.SessionComponents;
            var players=components.TryGet<ClientPlayersSessionComponent>();
            var permissions=components.TryGet<PermissionsSessionComponent>();
            var native=grid.Entity.TryGet<TargetingGridClientComponent>();
            var known=native!=null ? targets?.GetValue(native) as HashSet<Entity> : null;
            bool Allowed(Entity entity) => entity.Scene==scene && entity!=grid.Entity && !own.Contains(entity) &&
                entity.TryGet<CubeGridComponent>() is {GridClosing:false} &&
                entity.TryGet<GridPhysicsComponent>()!=null &&
                entity.TryGet<GridRenderComponent>()?.RenderRootEntity.IsValid==true &&
                (known?.Contains(entity)==true || (players!=null && players.LocalPlayerIdentity.IsValid() &&
                    permissions?.IsOwner(entity,players.LocalPlayerIdentity)==true));

            Entity? First(Vector3D direction,double distance,out Vector3D point)
            {
                point=default;
                using var args=RayCastArgs.CreateFromDirection(view.Position,(Vector3)direction,(float)distance);
                var hits=HitBuffer.Inline1<SweepQueryHit>(Allocator.Heap);
                try
                {
                    physics.CastRay(hits.GetReference(),in args,CollisionPreset.Closest);
                    if(hits.Count==0 || hits[0].Body.IsEmpty) return null;
                    point=hits[0].Position;
                    return Entity.TryGetFromDataEntity(new DEntityContext(scene,hits[0].Body));
                }
                finally { hits.Dispose(); }
            }

            bool poll=now>=next;
            if(poll)
            {
                next=now+125;
                own.Clear();
                foreach(var part in grid.GridGraphHandler.GetAllConnectedEntities(grid.Entity)) own.Add(part);
            }
            int used=0;
            void Add(Entity entity,Vector3D hit,string? name)
            {
                if(used>=6 || !Allowed(entity) || !entity.Data.TryGet<GridIdData>(out var id) || id.Id<0 ||
                    !entity.Data.TryGet<BoundingBoxData>(out _)) return;
                for(int i=0;i<used;i++) if(seen[i].Entity==entity) return;
                var world=entity.Data.GetWorldTransform();
                if(name==null)
                {
                    name=Clean(entity.TryGet<CubeGridComponent>()!.DisplayName.ToString());
                }
                seen[used++]=new(entity,WorldTransform.TransformInv(hit,world),name);
            }

            for(int i=0;i<count;i++)
            {
                var old=seen[i];
                if(!Allowed(old.Entity)) continue;
                var direction=WorldTransform.Transform(old.Local,old.Entity.Data.GetWorldTransform())-view.Position;
                var d=direction.Length();
                var rel=Local(direction,view);
                if(d<=.01 || d>range || rel.Z>=0 || Math.Abs(rel.X/rel.Z)>.8/zoom || Math.Abs(rel.Y/rel.Z)>.6/zoom) continue;
                if(First(direction/d,Math.Min(range,d+.25),out var hit)==old.Entity) Add(old.Entity,hit,old.Label);
            }
            if(poll)
            {
                // Stagger two rings of probes around the sight. No global enumeration.
                for(int i=-1;i<12 && used<6;i++)
                {
                    double a=(i+phase*.25)*Math.PI/3;
                    double r=i<0 ? 0 : (i<6 ? .07 : .17)/zoom;
                    var ray=WorldTransform.TransformDirection(new Vector3((float)(r*Math.Cos(a)),(float)(r*Math.Sin(a)),-1),view);
                    if(First(Vector3D.Normalize(ray),range,out var hit) is {} entity) Add(entity,hit,null);
                }
                phase=(phase+1)%4;
            }
            if(count>used) Array.Clear(seen,used,count-used);
            count=used;
            return Project(view,range);
        }

        // Resolve the same local bounds against the latest native transforms.
        // Never interpolate the aim or accumulate screen-space drift.
        internal GridSet Project(WorldTransform view,double range)
        {
            GridSet result=default;
            try
            {
                for(int i=0;i<count;i++)
                {
                    var entry=seen[i];
                    var entity=entry.Entity;
                    if(entity.Scene!=Sessions.Client?.Scene || entity.TryGet<CubeGridComponent>() is not {GridClosing:false} ||
                        !entity.Data.TryGet<GridIdData>(out var id) || id.Id<0 ||
                        !entity.Data.TryGet<BoundingBoxData>(out var data)) continue;
                    var world=entity.Data.GetWorldTransform();
                    var distance=(WorldTransform.Transform(entry.Local,world)-view.Position).Length();
                    if(!(distance<=range)) continue;
                    var bounds=data.BoundingBox;
                    var center=WorldTransform.Transform(new Vector3D(bounds.Center),world);
                    var half=bounds.HalfExtents;
                    N.Vector3 Axis(Vector3 v) => Local(WorldTransform.TransformDirection(v,world),view);
                    result[i]=new(id.Id,entry.Label,(float)distance,Local(center-view.Position,view),
                        Axis(new(half.X,0,0)),Axis(new(0,half.Y,0)),Axis(new(0,0,half.Z)));
                }
            }
            catch(Exception ex)
            {
                Reset();
                failed=true;
                Log.Write($"MSW optical projection unavailable: {ex.Message}");
                return default;
            }
            return result;
        }

        private static N.Vector3 Local(Vector3D vector,WorldTransform view)
        {
            var p=WorldTransform.TransformDirectionInv((Vector3)vector,view);
            return new(p.X,p.Y,p.Z);
        }

        private static string Clean(string? name)
        {
            if(string.IsNullOrWhiteSpace(name)) return "Grid";
            Span<char> text=stackalloc char[22];
            int n=0;
            foreach(char c in name)
            {
                if(n==text.Length) break;
                if(char.IsLetterOrDigit(c) || c is ' ' or '-' or '_') text[n++]=c;
            }
            return text[..n].Trim().IsEmpty ? "Grid" : new string(text[..n].Trim());
        }
    }
}

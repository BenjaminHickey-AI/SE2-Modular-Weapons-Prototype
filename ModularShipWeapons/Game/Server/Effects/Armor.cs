using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Armors;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Colliders;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    private sealed partial class Simulation
    {
        private ArmorPass armorPass;
        private readonly CueBuffer armorEvents=new();
        private readonly CombatCue[] resolved=new CombatCue[VisualLimits.Pending];
        private bool surfaceWarning;
        private void FinishArmor(double distance)
        {
            armorPass.Finish(distance,armorEvents);
            int count=armorEvents.Take(resolved);
            for(int i=0;i<count;i++)Link.Effects.Push(resolved[i]);
        }

        // Only these intact, full rectangular vanilla armor shapes can
        // substitute for a missing individual collider on a merged grid.
        private static readonly Guid[] solidArmor=[
            new("0db270ea-76ce-4f66-9fb0-58091a22f745"),new("33a9090e-8477-4913-bbdb-6b480f909f0f"),
            new("8d1bb6ab-e03e-4e5d-a6fa-437e0e6656f4")];

        private ArmorSurface CaptureSurface(in Impact impact)
        {
            bool metal=false;
            try
            {
                var hit=impact.Hit;
                if(hit.Block==-1 || Sessions.Server is not {} server ||
                    !server.Scene.IsEntityAlive(ShotQuery.Probe(hit.Block)) ||
                    Entity.TryGetFromDataEntity(new DEntityContext(server.Scene,ShotQuery.Probe(hit.Block))) is not {} entity ||
                    entity.TryGet<CubeBlockComponent>() is not {} block || block.IsDestroyed || block.Grid==null)return default;
                var armor=entity.TryGet<ArmorBlockComponent>();
                metal=armor!=null || ModuleCatalog.ById.ContainsKey(block.Definition.Guid);
                if(!metal)return default;
                var line=new LineD(World(impact.From),World(impact.To));
                var gridRay=WorldTransform.TransformInv(line,block.Grid.Entity.Data.GetWorldTransform());
                double at=(hit.Position-impact.From).Length;
                double back=0;
                if(BlockPhysicsUtils.TryGetBlockCurrentCollider(entity) is IBoxCollider box)
                {
                    var ray=WorldTransform.TransformInv(line,entity.Data.GetWorldTransform());
                    var bounds=box.Bounds;
                    var inv=Quaternion.Inverse(bounds.Orientation);
                    back=ArmorSurface.BackFace(Point(Vector3.Transform((Vector3)ray.From-bounds.Center,inv)),
                        Point(Vector3.Transform((Vector3)ray.To-bounds.Center,inv)),Point(bounds.HalfExtent),at);
                }
                else if(armor!=null && block.HealthIntegrity>=.9999f && block.BuildProgress>=.9999f &&
                    Array.IndexOf(solidArmor,armor.Definition.Guid)>=0)
                {
                    var bounds=CubeGridCoords.GridToLocal(block.AABB);
                    back=ArmorSurface.BackFace(Point(gridRay.From-bounds.Center),Point(gridRay.To-bounds.Center),
                        Point(bounds.HalfExtents),at);
                }
                if(!(back>0))return new(true);
                var outside=gridRay.From+Vector3D.Normalize(gridRay.To-gridRay.From)*(back+.002);
                var neighbor=block.Grid.CubeBlockStorage.TryGetCubeBlock(CubeGridCoords.LocalToGrid((Vector3)outside));
                return new(true,back,neighbor==null);
            }
            catch(Exception e)
            {
                if(!surfaceWarning)Log.Write($"MSW AP surface detail unavailable: {e.Message}");
                surfaceWarning=true;
                return new(metal);
            }
        }
    }
}

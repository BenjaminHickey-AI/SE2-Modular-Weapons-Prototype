using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Data;
using SE2Core;
using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    private static class RecoilImpulse
    {

        // Called synchronously from the server Scene.Tick after the shot is accepted.
        internal static bool Apply(CubeBlockComponent block, Vector3 origin, Vector3 muzzle, double overflowRU)
        {
            if (!(overflowRU > 0) || block.IsDestroyed || block.Grid?.Entity is not {} grid ||
                grid.Scene is not {} scene || scene != Sessions.Server?.Scene || !scene.IsCurrentThreadDCS() ||
                grid.TryGet<WorldTransformComponent>() is not {} transform) return false;

            var world = transform.WorldTransform;
            if (!world.IsValidAndRotationIsNormalized(.002f)) return false;
            // Center of the stationary T100 ring's bottom face, independent of aim.
            var up = Base6Directions.GetIntVector(block.BlockOrientation.Up);
            var mount = CubeGridCoords.GridToLocal(block.AABB).Center - new Vector3(up.X,up.Y,up.Z) * .25f;
            var point = WorldTransform.Transform(new Vector3D(mount), world);
            var bore = WorldTransform.TransformDirection(muzzle - origin, world);
            var dynamicGrid = grid.TryGet<GridPhysicsComponent>()?.CurrentMotionType == BodyArgs.Motion.Dynamic;
            if (RecoilKick.Create(dynamicGrid, new(point.X,point.Y,point.Z),
                new(bore.X,bore.Y,bore.Z), overflowRU) is not {} kick) return false;
            var impulse = new Vector3((float)kick.Impulse.X,(float)kick.Impulse.Y,(float)kick.Impulse.Z);
            return RigidBodyDataFunctions.TryApplyImpulse(impulse, point, grid);
        }
    }
}

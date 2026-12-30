using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using HitBuffer = Keen.VRage.Library.Memory.Buffer;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Queries;
using SE2Core;

namespace ModularShipWeapons.Game;

using MSW.Turrets;

internal static partial class GunnerHud
{
    internal static class GunnerProjection
    {
        private const float Reach=2000;
        private static bool noPhysicsQuery;
        private static long lastTicket=-1,nextRange;
        private static double? range;
        private static readonly VisibleGrids grids=new();

        internal static void Release()=>grids.Reset();

        internal static void RefreshPose(long ticket,in WorldTransform view)
        {
            if(!Enabled || staged.Ticket!=ticket || ticket!=Ticket) return;
            staged=staged with { Contacts=grids.Project(view,staged.Ammo.Range) };
        }

        internal static void Sample(long ticket,CubeBlockComponent block,RelativeTransform muzzle,
            RelativeTransform camera,RelativeTransform desired,System.Numerics.Vector3 outlet,float retraction,float yaw,float elevation,float zoom)
        {
            if(!Enabled || ticket!=GunnerHud.Ticket) return;
            if(lastTicket!=ticket)
            {
                lastTicket=ticket;
                nextRange=0;
                noPhysicsQuery=false;
                grids.Reset();
            }
            long now=Environment.TickCount64;
            var forward=RelativeTransform.TransformDirection(new Vector3(0,0,-1),muzzle);
            var goal=RelativeTransform.TransformDirection(new Vector3(0,0,-1),desired);
            if(now>=nextRange)
            {
                nextRange=now+125;
                range=Measure(block,muzzle.Position,forward);
            }
            var ammo=WeaponLink.Readings.AmmoHud(block);
            var local=RelativeTransform.TransformDirectionInv(muzzle.Position-camera.Position,camera);
            var relative=RelativeTransform.TransformDirection(new Vector3(outlet.X,outlet.Y,outlet.Z),muzzle);
            var vent=local+RelativeTransform.TransformDirectionInv(relative,camera);
            var bore=RelativeTransform.TransformDirectionInv(forward,camera);
            var distance=(float)(range ?? Math.Min(Reach,ammo.Valid ? ammo.Range : Reach));
            var request=local+RelativeTransform.TransformDirectionInv(goal,camera)*distance;
            var point=local+bore*distance;
            // Only the light follows recoil. Keep the range ray, pip and ports fixed.
            var light=local-bore*retraction;
            var contacts=grids.Sample(block,GunnerCamera.View,ammo.Range,now,zoom);
            GunnerHud.Stage(new(ticket,new(point.X,point.Y,point.Z),new(request.X,request.Y,request.Z),
                yaw,elevation,zoom,range,ammo,contacts,new(light.X,light.Y,light.Z),new(vent.X,vent.Y,vent.Z)));
        }

        // Probe only a live local client physics service. Never cross into server physics.
        private static double? Measure(CubeBlockComponent block, Vector3 start, Vector3 forward)
        {
            if (noPhysicsQuery || Sessions.Client is not { } client || client.Scene != block.Entity.Scene) return null;
            try
            {
                if (block.Grid.Entity.TryGet<WorldTransformComponent>() is not { } transform) return null;
                foreach (var component in client.SessionComponents.Components)
                {
                    if (component is not IPhysics physics) continue;
                    var world = transform.WorldTransform;
                    var origin = WorldTransform.Transform(new Vector3D(start), world);
                    var direction = WorldTransform.TransformDirection(forward, world);
                    using var args = RayCastArgs.CreateFromDirection(origin, direction, Reach);
                    var hits = HitBuffer.Inline1<SweepQueryHit>(Allocator.Heap);
                    try
                    {
                        physics.CastRay(hits.GetReference(), in args, CollisionPreset.Closest);
                        if (hits.Count == 0) return null;
                        double distance = (hits[0].Position - origin).Length();
                        return double.IsFinite(distance) && distance <= Reach ? distance : null;
                    }
                    finally { hits.Dispose(); }
                }
            }
            catch (Exception e)
            {
                noPhysicsQuery = true;
                Log.Write($"T100 client range unavailable: {e.Message}");
            }
            return null;
        }

    }
}

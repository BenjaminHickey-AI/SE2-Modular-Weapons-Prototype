using System.Collections.Concurrent;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Gravity;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Data;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    private sealed partial class Simulation : IImpactWorld
    {

        private readonly Projectiles flight=new();
        private ShotQuery? query;
        private readonly BallisticTable ballistics=LoadTable();
        private sealed record Anchor(int Gauge,double Speed,double Range);
        private static BallisticTable LoadTable()
        {
            var path=Path.Combine(Path.GetDirectoryName(typeof(WeaponServer).Assembly.Location)!,"msw-ballistics.json");
            if(File.Exists(path))
            {
                try
                {
                    using var json=System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
                    var rows=System.Text.Json.JsonSerializer.Deserialize<Anchor[]>(json.RootElement)!;
                    foreach(var row in json.RootElement.EnumerateArray())
                        OverrideKeys.Check<Anchor>(row,message=>Log.Write(message));
                    var table=new BallisticTable(rows.Select(r=>(r.Gauge,r.Speed,r.Range)).ToArray());
                    _=table.At(25);
                    _=table.At(400);
                    return table;
                }
                catch(Exception e){Log.Write($"MSW invalid ballistics, using defaults: {e.Message}");}
            }
            return Ballistics.Standard;
        }
        private GravitySessionComponent? gravity;
        private double tail;
        private bool warned;
        internal bool Flying=>flight.Count>0 || tail>0 || blasts.Count>0;
        private static Point3 Point(Vector3D v)=>new(v.X,v.Y,v.Z);
        private static Vector3D World(Point3 p)=>new(p.X,p.Y,p.Z);

        internal Simulation()
        {
            flight.Impacted+=OnImpact;
            Log.Write($"MSW 3B.3 server dispersion active. Per-shot diagnostics={TraceCone} Core={typeof(Accuracy).Assembly.ManifestModule.ModuleVersionId}");
        }
        private static void OnImpact(Impact hit)=>Log.Write(
            $"MSW impact grid={hit.Source.Grid} weapon={hit.Source.Weapon} n={hit.Source.Shot.Number} target={hit.Hit.Target} block={hit.Hit.Block} position={hit.Hit.Position}");

        private FirePermit Prepare(Piece piece,Config config,Accuracy aim,out Launch launch)
        {
            launch=default;
            try
            {
                var b=piece.Block;
                var grid=b.Grid.Entity;
                query??=ShotQuery.TryCreate();
                if(query==null || grid.TryGet<WorldTransformComponent>() is not {} transform)return FirePermit.Unavailable;
                var world=transform.WorldTransform;
                var start=WorldTransform.Transform(new Vector3D(config.Base),world);
                var muzzle=WorldTransform.Transform(new Vector3D(config.Muzzle),world);
                piece.Intended=Point(Vector3D.Normalize(muzzle-start));
                var at=piece.At;
                var seed=Accuracy.Weapon(at.Grid,at.Min.X,at.Min.Y,at.Min.Z);
                var dispersed=aim.Sample(Point(new Vector3D(config.Muzzle)-new Vector3D(config.Base)),seed,piece.Data.Cycle.Shots+1);
                var tip=WorldTransform.Transform(new Vector3D(config.Muzzle)+World(dispersed),world);
                var direction=Vector3D.Normalize(tip-muzzle);
                var profile=ballistics.At(config.Gauge);
                if(!double.IsFinite(direction.Length()))return FirePermit.Unavailable;
                if(query.Cast(start,muzzle,b,out _,true))return FirePermit.Obstructed;
                // Use local occupied bounds plus one cell margin for edge contacts.
                var bounds=CubeGridCoords.GridToLocal(b.Grid.CubeBlockStorage.Boundary);
                var margin=new Vector3D(.25);
                var local=new Vector3D(config.Muzzle);
                double clearance=Clearance.Distance(Point(local),dispersed,
                    Point(new Vector3D(bounds.Min)-margin),Point(new Vector3D(bounds.Max)+margin),profile.Range);
                int? first=clearance>0 && query.Forward(muzzle,direction,clearance,b,out var hit)
                    ? hit.Grid : null;
                if(FirePath.Obstructed(piece.At.Grid,false,first))return FirePermit.Obstructed;

                Vector3 velocity=default;
                if(grid.Data.TryGet<RigidBodyData>(out var body))
                    velocity=grid.Data.TryGet<RigidBodyMassProperties>(out var mass)
                        ? body.GetLinearVelocityAtPoint(mass,world,muzzle) : body.LinearVelocity;
                if(!float.IsFinite(velocity.Length()))return FirePermit.Unavailable;
                launch=new(piece.At.Grid,ShotQuery.Id(b.Entity.DEntity),config.Gauge,default,
                    config.Color,Point(muzzle),Point(direction),Point(new Vector3D(velocity)),profile,
                    ShotQuery.Id(grid.DEntity));
                return FirePermit.Clear;
            }
            catch(Exception e){Warn(e);return FirePermit.Unavailable;}
        }
        private void Warn(Exception e)
        {
            if(!warned)Log.Write($"MSW projectile query failed: {e}");
            warned=true;
        }
        private void Fly(Session server,double seconds)
        {
            if(!Flying)return;
            DrainBlasts();
            ProjectileLink.Advance(seconds);
            tail-=seconds;
            if(flight.Count==0)return;
            try
            {
                gravity??=server.SessionComponents.TryGet<GravitySessionComponent>();
                flight.Step(seconds,this);
            }
            catch(Exception e)
            {
                Warn(e);
                flight.Clear();
                flight.Impacted+=OnImpact;
            }
        }

        public Point3 Gravity(Point3 position,long probe)
        {
            if(gravity==null)return default;
            var id=ShotQuery.Probe(probe);
            try
            {
                // Native gravity data can be absent outside a generator or after grid removal.
                if(Sessions.Server is not {} server || !server.Scene.IsEntityAlive(id) ||
                   !gravity.TryGetClosestGravityGeneratorInfo(id,World(position)).HasValue)return default;
                var g=gravity.GetGravityAtPoint(id,World(position)).GravitySum;
                return float.IsFinite(g.Length()) ? new(g.X,g.Y,g.Z) : default;
            }
            catch(Exception e){Warn(e);return default;}
        }
        public void QueryFailed(Exception error)=>Warn(error);
        public void Trace(Point3 from,Point3 to,ContactPath path)
        {
            armorPass=default;
            armorEvents.Clear();
            query!.Cast(World(from),World(to),null,out _,path:path);
        }
        public Contact? Sweep(Point3 from,Point3 to)
        {
            if(!query!.Cast(World(from),World(to),null,out var h))return null;
            return new(Point(h.Position),new(h.Normal.X,h.Normal.Y,h.Normal.Z),h.Target,h.Block,h.Grid);
        }
        public void Segment(long id,in Launch source,Point3 from,Point3 to,double seconds)
        {
            if(source.Shot.Type==RoundKind.AP)FinishArmor((to-from).Length);
            tail=1.1;
            ProjectileLink.Segment(id,World(from),World(to),source.IsTracer,source.Color,seconds);
        }
    }
}

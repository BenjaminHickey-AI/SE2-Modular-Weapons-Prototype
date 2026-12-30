using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Inventories;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    private sealed partial class Simulation
    {
        private void Advance(Piece piece,Bank bank,double now,double seconds,WeaponHeat.Reading reading,bool publish,CycleStore store)
        {
            var config=Link.Configs.GetValueOrDefault(piece.At);
            int gauge=config?.Gauge??100;
            bool authorized=config!=null && config.Until>=Environment.TickCount64;
            bool enabled=authorized && config!.Enabled && Connections.Live(piece.Block);
            var cycle=piece.Data.Cycle;
            bool held=enabled && Link.Triggers.TryGetValue(piece.At,out var until) && until>=Environment.TickCount64;
            bool demo=Link.Bursts.TryGetValue(piece.At,out var lease);
            if(demo)held = enabled && lease.Allowed(Environment.TickCount64,cycle.State==Recovery.Ready,piece.Heat.Overheated);
            piece.Data.Recoil.Settle(bank.Recoil.Buffer,seconds);
            SyncFeeds(piece,bank,now,authorized);
            var controls=ReadControl(piece,bank,held,gauge,publish,out var demand);
            double preHeat=piece.Heat.Heat;
            var aim=Accuracy.Evaluate(config?.Length??TurretProfile.Standard.Barrel.Standard,preHeat,bank.Capacity,controls,piece.Tracer,now);
            Launch launch=default;
            if(enabled && (held || publish))
                piece.Permit=Prepare(piece,config!,aim,out launch);
            var shot=cycle.Step(now,seconds,held,gauge,bank.Capacity,piece.Heat,reading.Rpm(gauge),bank.Feeds,bank.Available,piece.Permit==FirePermit.Clear,held && lease.Demo);
            if(lease.Finished(cycle.Firing,piece.Heat.Overheated))
            {
                Link.Bursts.TryRemove(piece.At,out _);
                Log.Write($"MSW burst demo stopped grid={piece.At.Grid} shot={cycle.Shots} overheated={piece.Heat.Overheated} permit={piece.Permit}");
            }
            if(shot is {} s)
            {
                var source=bank.Supplies[s.Loader];
                source.MarkShot();
                if(source.Feed.Prepared==0)piece.Check=now;
                double overflow=0;
                bool applied=false;
                if(flight.Spawn(launch with {Shot=s}))
                {
                    Link.Effects.Push(new(CueKind.Muzzle,launch.Weapon,s.Number,0,now,
                        launch.Muzzle,piece.Intended,launch.Inherited,gauge));
                    piece.Tracer.Commit(s);
                    overflow=piece.Data.Recoil.Commit(s.Number,bank.Recoil.Shot(gauge),bank.Recoil.Buffer);
                    piece.Contributor=source;
                    piece.Committed=s;
                    piece.Overflow=overflow;
                    Link.Motion[piece.At]=new(now,RecoilInterval(cycle),gauge);
                    if(!publish && store.Update(Key(piece.Block),piece.Data))store.Flush();
                    if(overflow>0)applied=RecoilImpulse.Apply(piece.Block,config!.Base,config.Muzzle,overflow);
                    if(TraceCone)
                    {
                        var chord=(launch.Direction-piece.Intended).Length;
                        var radians=2*Math.Asin(Math.Min(1,chord/2));
                        Log.Write($"MSW cone grid={piece.At.Grid} head={piece.At.Min} shot={s.Number} type={s.Type} barrelM={aim.Length:F2} preHeat={preHeat:F2} capacity={bank.Capacity:F2} baseDeg={aim.Base:F6} heatFactor={aim.HeatFactor:F6} computerFactor={controls.Factor:F6} traced={aim.Traced} limitDeg={aim.Degrees:F6} actualDeg={radians*180/Math.PI:F6} radial1000m={1000*Math.Tan(radians):F4}");
                    }
                }
                Log.Write($"MSW shot grid={piece.At.Grid} head={piece.At.Min} n={s.Number} t={now:F4} loader={s.Loader+1} type={s.Type} units={s.Units} cargo={source.Feed.Stock} ready={source.Feed.Prepared} storedRU={piece.Data.Recoil.Stored:F2} overflowRU={overflow:F2} impulseApplied={applied}");
            }
            else if (Link.Motion.TryGetValue(piece.At,out var stroke))
            {
                double interval=RecoilInterval(cycle);
                if(now>=stroke.Start+stroke.Interval) Link.Motion.TryRemove(piece.At,out _);
                else if(cycle.Firing && interval>0 && interval<stroke.Interval)
                    Link.Motion[piece.At]=stroke with { Interval=interval };
            }
            // Attach new sinks only for an accepted interval or shot. A blocked
            // trigger must not create/destroy DCS entities every simulation tick.
            bool active=shot.HasValue || cycle.Firing;
            if(bank.Computers.Length!=0 && (active || demand))
            {
                if(active!=demand)controls=FireControl.Empty;
                foreach(var (computer,rated,amount) in bank.Computers)
                {
                    if(computer.Grid!=piece.Block.Grid || !Connections.Live(computer))continue;
                    if(active)
                    {
                        current.Add(computer);
                        if(!PumpPower.Requested(computer))
                            PumpPower.DeliveredKw(computer,true,rated);
                    }
                    else if(publish)pendingPower.Remove(Address(computer));
                    if(active!=demand)controls=controls.AddRated(true,active,0,rated,amount);
                }
            }
            PublishThermal(piece,bank.Capacity,now);
            if(Link.Hud.Watching(piece.At))
                PublishGunner(piece,bank,now,gauge,enabled,held,aim.Length,controls);
            // Bound checkpoint and snapshot work independently of firing RPM.
            if(!publish)return;
            PublishStatus(piece,bank,now,store,aim,controls,gauge,enabled);
        }

        private static double RecoilInterval(FiringCycle cycle)
        {
            var rpm=cycle.Available.Active(cycle.Mode);
            return rpm>0 ? Math.Max(cycle.Delay,60/rpm) : cycle.Delay;
        }

        private static void SyncFeeds(Piece piece,Bank bank,double now,bool authorized)
        {
            if(now>=piece.Check || bank!=piece.Previous)
            {
                foreach(var supply in bank.Supplies)supply.Sync(now,authorized);
                piece.Check=now+.25;
                piece.Previous=bank;
            }
        }

        private FireControl ReadControl(Piece piece,Bank bank,bool held,int gauge,bool publish,out bool demand)
        {
            var cycle=piece.Data.Cycle;
            var controls=FireControl.Empty;
            demand=bank.Computers.Length!=0 && cycle.NeedsControl(held,gauge,piece.Heat.Heat,bank.Capacity,bank.Feeds,bank.Available);
            foreach(var (computer,rated,amount) in bank.Computers)
            {
                if(computer.Grid!=piece.Block.Grid || !Connections.Live(computer))continue;
                double flow=0;
                if(demand && PumpPower.Requested(computer))
                {
                    flow=PumpPower.DeliveredKw(computer,true,rated);
                    if(publish)pendingPower[Address(computer)]=flow;
                }
                controls=controls.AddRated(true,demand,flow,rated,amount);
            }
            return controls;
        }
    }
}

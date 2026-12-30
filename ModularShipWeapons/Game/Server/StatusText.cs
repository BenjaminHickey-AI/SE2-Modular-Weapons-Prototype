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
        private void PublishStatus(Piece piece,Bank bank,double now,CycleStore store,Accuracy aim,
            FireControl controls,int gauge,bool enabled)
        {
            var cycle=piece.Data.Cycle;
            var snapshot=Accuracy.Evaluate(aim.Length,piece.Heat.Heat,bank.Capacity,controls,piece.Tracer,now);
            Link.AccuracyReadings[piece.At]=(snapshot,ballistics.At(gauge).Range);
            Link.Modes[piece.At]=cycle.Mode;
            bool changed=store.Update(Key(piece.Block),piece.Data);
            var rates=cycle.Nominal;
            var lines=new System.Text.StringBuilder();
            string? denial=!enabled?"Disabled or offline":piece.Permit switch
            {
                FirePermit.Clear=>null,
                FirePermit.Obstructed=>"Obstructed",
                _=>"Fire check unavailable"
            };
            int shots=InspectorReading.ReadyShots(bank.Feeds,cycle.Cost);
            var overview=InspectorReading.Overview(cycle.Available,piece.Data.Recoil.Stored,bank.Recoil.Buffer.Capacity,
                piece.Heat.Heat,bank.Capacity,shots,bank.Feeds.Sum(f=>f.Prepared),bank.Feeds.Sum(f=>f.Capacity));
            var condition=piece.Heat.Overheated ? "Overheated" : InspectorReading.Condition(cycle.State,denial,cycle.Waiting,bank.Feeds.Length>0,
                shots>0,bank.Feeds.Any(f=>f.CanLoad));
            lines.AppendLine($"{cycle.Mode} mode   {condition}");
            if(piece.Heat.CoolingHold>0)lines.AppendLine($"Heat hold   {piece.Heat.CoolingHold:0.0} s");
            if(cycle.ReloadHold>0)lines.AppendLine($"Reload delay   {cycle.ReloadHold:0.0} s");
            lines.AppendLine($"Nominal {rates.Mechanical:0.#} RPM   Available {cycle.Available.Mechanical:0.#} RPM");
            lines.AppendLine($"Cooling limit {rates.Thermal:0.#} RPM   {cycle.Cost} units/shot");
            lines.AppendLine();
            lines.AppendLine("Recoil");
            lines.AppendLine(piece.Data.Recoil.Describe(bank.Recoil,gauge,
                cycle.Firing && piece.Permit==FirePermit.Clear ? 60/RecoilInterval(cycle) : 0));
            if(bank.Feeds.Length>0)
            {
                lines.AppendLine();
                lines.AppendLine("Ammunition (units)");
                foreach(var type in Enum.GetValues<RoundKind>())
                {
                    int loaded=bank.Feeds.Sum(f=>f.Type==type?f.Prepared:0);
                    int cargo=bank.Supplies.Sum(x=>x.Counts[(int)type]);
                    int reserve=bank.Feeds.Sum(f=>f.Loaded[type])-loaded;
                    if(loaded+cargo+reserve>0)
                        lines.AppendLine($"{type}   {loaded} loaded   {cargo} in cargo"+
                            (reserve>0 ? $"   {reserve} waiting for capacity" : ""));
                }
            }
            foreach(var supply in bank.Supplies)
            {
                var f=supply.Feed;
                supply.Report(piece.At.Grid,cycle.Cost);
                var progress=!supply.Available?"Inventory unavailable":f.Prepared==f.Capacity?"Full":
                    f.Stock>0 ? (cycle.Firing?"Feeding":$"Loading   {f.Seconds(Math.Min(f.Stock,f.Room)):0.#} s remaining") :
                    f.Incoming?"Awaiting conveyor":"No more ammo in cargo";
                var ammo=f.Prepared+f.Stock>0 ? f.Type.ToString() : "No ammo selected";
                Link.Status[Address(supply.Block)]=new(
                    $"{ammo}   {f.Prepared/cycle.Cost} shots ready\nAmmo loaded   {f.Prepared} / {f.Capacity} units",
                    $"{progress}\nReload {f.ReloadRpm(cycle.Cost):0.#} RPM   {f.Seconds(cycle.Cost):0.##} s/shot\n"+
                    $"Cargo (units)   AP {supply.Counts[0]}   HE {supply.Counts[1]}   Tracer {supply.Counts[2]}\n");
                changed|=store.Update(Key(supply.Block),f);
            }
            Link.Status[piece.At]=new(overview,lines.ToString());
            if(changed)store.Flush();
        }
    }
}

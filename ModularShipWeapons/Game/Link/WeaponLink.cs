using Keen.Game2.Simulation.GameSystems.GridId;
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

// Stateless access to the one local session. Game member calls remain nested
// under the declaring server feature so compatibility failures stay isolated.
internal static class WeaponLink
{
    internal static IWeaponIntents Intents => WeaponServer.Intents;
    internal static IWeaponReadings Readings => WeaponServer.Readings;
}

internal interface IWeaponIntents
{
    void Trigger(CubeBlockComponent block,bool held);
    bool DemoBurst(CubeBlockComponent block,bool start);
    void ReleaseTrigger();
    void Track(CubeBlockComponent block,int gauge,float length,bool enabled,Vector3 origin,Vector3 muzzle,uint color);
    void Configure(CubeBlockComponent block,string action);
}



internal interface IWeaponReadings
{
    bool Thermal(CubeBlockComponent block,out ThermalSample sample);
    int TakeEffects(Span<CombatCue> target,out double now);
    float Travel(CubeBlockComponent block,float limit);
    FireMode? Mode(CubeBlockComponent block);
    AmmoReading AmmoHud(CubeBlockComponent block);
    InspectorReading Status(CubeBlockComponent block);
    string AccuracyInfo(CubeBlockComponent block,int installed,WeaponStats stats);
    string ComputerInfo(CubeBlockComponent block,bool connected);
    string Describe(CubeBlockComponent head,int gauge,int installed);
}

internal static partial class WeaponServer
{
    private sealed record Config(int Gauge,float Length,bool Enabled,long Until,Vector3 Base,Vector3 Muzzle,uint Color);
    private sealed record Edit(Location At,Guid Definition,string Action,long Until);
    private static Mailbox? Local()=>Sessions.Server is {IsUnloading:false} server &&
        OfflineWorld.Allows(server)
        ? Worlds.GetValue(server,static _=>new()).Link : null;
    private static Location Address(CubeBlockComponent block) =>
        new(block.Grid.Entity.Data.TryGet<GridIdData>(out var grid) ? grid.Id : -1,block.AABB.Min);

    internal static readonly IWeaponIntents Intents = new WeaponLink();
    internal static readonly IWeaponReadings Readings = (IWeaponReadings)Intents;

    private sealed class WeaponLink : IWeaponIntents, IWeaponReadings
    {
        public void Trigger(CubeBlockComponent block,bool held)
        {
            if(Local() is not {} sim)return;
            var at=Address(block);
            if(!held){sim.Triggers.TryRemove(at,out _);return;}
            var now=Environment.TickCount64;
            if(!sim.Triggers.TryGetValue(at,out var until) || until-now<175)
                sim.Triggers[at]=now+250;
        }
        public bool DemoBurst(CubeBlockComponent block,bool start)
        {
            if(Local() is not {} sim || Address(block) is not {Grid:>=0} at)return false;
            long now=Environment.TickCount64;
            if(start)return sim.Bursts.TryAdd(at,TriggerLease.Start(now));
            if(!sim.Bursts.TryGetValue(at,out var lease) || !lease.Demo || !lease.Live(now))return false;
            var next=lease.Renew(now);
            return next==lease || sim.Bursts.TryUpdate(at,next,lease);
        }
        public void ReleaseTrigger(){if(Sessions.Server is {} server && Worlds.TryGetValue(server,out var sim)){sim.Link.Triggers.Clear();sim.Link.Bursts.Clear();}}
        public void Track(CubeBlockComponent block,int gauge,float length,bool enabled,Vector3 origin,Vector3 muzzle,uint color)
        {
            if(Local() is not {} sim || Address(block) is not {Grid:>=0} at)return;
            var config=new Config(gauge,length,enabled,Environment.TickCount64+1500,origin,muzzle,color);
            if(sim.Configs.TryAdd(at,config))sim.New.Enqueue(at);
            else sim.Configs[at]=config;
        }
        public void Configure(CubeBlockComponent block,string action)
        {
            if(Local() is {} sim && GunnerInput.CanInspect(block))
                sim.Edits.Enqueue(new(Address(block),block.Definition.Guid,action,Environment.TickCount64+1500));
        }
        public bool Thermal(CubeBlockComponent block,out ThermalSample sample)
        {
            sample=default;
            return Local() is {} link && link.Effects.Read(Address(block),out sample);
        }
        public int TakeEffects(Span<CombatCue> target,out double now)
        {
            now=0;
            if(Local() is not {} link)return 0;
            now=Volatile.Read(ref link.Seconds);
            return link.Effects.Take(target);
        }
        public float Travel(CubeBlockComponent block,float limit) =>
            Local() is {} sim && sim.Motion.TryGetValue(Address(block),out var motion)
                ? motion.Travel(Volatile.Read(ref sim.Seconds),limit) : 0;
        public FireMode? Mode(CubeBlockComponent block)=>
            Local() is {} sim && sim.Modes.TryGetValue(Address(block),out var mode)?mode:null;
        public AmmoReading AmmoHud(CubeBlockComponent block)=>Local()?.Hud.Read(Address(block),GunnerHud.Ticket) ?? default;
        public InspectorReading Status(CubeBlockComponent block)=>
            Local() is {} sim && sim.Status.TryGetValue(Address(block),out var reading) ? reading : new("Updating...", "");
        public string AccuracyInfo(CubeBlockComponent block,int installed,WeaponStats stats)
        {
            if(Local() is {} sim && sim.AccuracyReadings.TryGetValue(Address(block),out var r))
                return r.Value.Describe(installed,r.Range);
            return Accuracy.Evaluate(stats.Geometry.Length,0,Rates.BaseCapacity,FireControl.Empty,default,0)
                .Describe(installed,Ballistics.Standard.At(stats.Geometry.Gauge).Range);
        }
        public string ComputerInfo(CubeBlockComponent block,bool connected)
        {
            double kw=connected ? Local()?.ComputerPower.GetValueOrDefault(Address(block))??0 : 0;
            return (connected?"Connected":"Inactive")+" | "+$"{kw:F1}/{Accuracy.ComputerKw} kW current/max\n"+
                $"Dispersion reduction {Accuracy.ComputerBonus*kw/Accuracy.ComputerKw:P2} | rated {Accuracy.ComputerBonus:P0}";
        }
        public string Describe(CubeBlockComponent head,int gauge,int installed)
        {
            var r = new WeaponHeat.Reading(0,WeaponHeat.T100Passive,0,0,0);
            if (Sessions.Server is {} server && Worlds.TryGetValue(server,out var sim) &&
                sim.Link.Readings.TryGetValue(Address(head),out var live)) r=live;
            var rated = r with { Active=installed*WeaponHeat.PumpRate };
            return (r.Passive==0 ? "Overheated   Heat hold   0 HU/s\n" :
                $"Cooling {r.Active+r.Passive:0.#} HU/s   {WeaponHeat.Shot(gauge):0.#} HU/shot\n")+
                (installed>0 ? $"Pumps {installed}   {r.Delivered:0} / {r.Demand:0} kW supplied / requested\n"+
                    $"Full cooling limit {rated.Rpm(gauge):0.#} RPM\n" : "");
        }

    }

    private sealed class Mailbox
    {
        internal readonly ConcurrentDictionary<Location,TriggerLease> Bursts=new();
        internal readonly ConcurrentDictionary<Location,long> Triggers=new();
        internal readonly ConcurrentDictionary<Location,Config> Configs=new();
        internal readonly ConcurrentDictionary<Location,FireMode> Modes=new();
        internal readonly VisualMailbox Effects=new();
        internal double Seconds;
        internal readonly ConcurrentDictionary<Location,BarrelMotion> Motion=new();
        internal readonly ConcurrentDictionary<Location,InspectorReading> Status=new();
        internal readonly ConcurrentQueue<Location> New=new();
        internal readonly ConcurrentQueue<Edit> Edits=new();
        internal readonly ConcurrentDictionary<Location,(Accuracy Value,double Range)> AccuracyReadings=new();
        internal volatile Dictionary<Location,double> ComputerPower=new();
        internal readonly ConcurrentDictionary<Location,WeaponHeat.Reading> Readings=new();
        internal readonly GunnerChannel Hud=new();
    }
}

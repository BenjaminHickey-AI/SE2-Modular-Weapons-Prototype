using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.Utils;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using SE2Core;
using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    private sealed partial class Simulation
    {
        internal readonly Mailbox Link = new();
        internal Request? Pending;

        internal readonly List<Piece> Hot=new();
        internal readonly ConditionalWeakTable<CubeGridComponent,Connections> Grids=new();
        private HashSet<CubeBlockComponent> previous=new(), current=new();
        private TimeSpan last;

        private WeaponHeat.Reading Cool(Piece piece,double seconds,Connections.Group[] groups)
        {
            Span<WeaponHeat.CoolingGroup> totals=groups.Length<=16 ?
                stackalloc WeaponHeat.CoolingGroup[groups.Length] : new WeaponHeat.CoolingGroup[groups.Length];
            for(int i=0;i<groups.Length;i++)
            {
                var group=groups[i];
                double kw=0;
                if(piece.Heat.Heat>0)foreach(var pump in group.Blocks)
                {
                    current.Add(pump);
                    kw+=PumpPower.DeliveredKw(pump,true,group.Kw);
                }
                totals[i]=new(group.Rate,group.Kw,group.Blocks.Length,kw);
            }
            return piece.Heat.StepGrouped(seconds,totals);
        }

        private void Fire(Session server,Request request)
        {
            if (request.Until<Environment.TickCount64 || server.SessionComponents.TryGet<GameModeSessionComponent>()?.CreativeGlobal!=true) return;
            foreach(var entity in server.GetEntitiesOfType<CubeGridComponent>())
            {
                if (!entity.Data.TryGet<GridIdData>(out var grid) || grid.Id!=request.At.Grid) continue;
                var block=entity.TryGet<CubeGridComponent>()?.CubeBlockStorage.TryGetCubeBlock(request.At.Min);
                if (block==null || block.IsDestroyed || ComponentCatalog.Current.ById.GetValueOrDefault(block.Definition.Guid)?.Turret == null ||
                    block.AABB.Min!=request.At.Min || block is FunctionalBlockComponent { Functional:false }) return;
                var piece=Hot.Find(p=>p.Block==block);
                if (piece==null) Hot.Add(piece=new(block){At=request.At,Data=CycleStore.For(server).Read<Timing>(Key(block))});
                piece.Heat.Pulse(request.Gauge,WeaponHeat.TestShots);
                Log.Write($"MSW cooling burst grid={grid.Id} at={request.At.Min} gauge={request.Gauge} heat={piece.Heat.Heat}");
                return;
            }
        }

        internal void Update(Session server)
        {
            var now=server.Get<IGameTime>().FrameTime;
            var store=CycleStore.For(server);
            if(!store.Ready || server.SessionComponents.TryGet<GameModeSessionComponent>()?.CreativeGlobal!=true)return;
            if (Hot.Count==0 && !Flying) last=now;
            Register(server,store);
            if (Interlocked.Exchange(ref Pending,null) is {} request) Fire(server,request);
            var seconds=(now-last).TotalSeconds;
            if (seconds<=0) return;
            last=now;
            Volatile.Write(ref Link.Seconds,now.TotalSeconds);
            Fly(server,seconds);
            bool publish=now.TotalSeconds>=report;
            if(publish)report=now.TotalSeconds+.35;
            if(publish)pendingPower.Clear();
            current.Clear();
            for(int i=Hot.Count-1;i>=0;i--)
            {
                var piece=Hot[i];
                var b=piece.Block;
                if (b.IsDestroyed || b.Grid==null)
                {
                    Link.Readings.TryRemove(piece.At,out _);
                    Link.AccuracyReadings.TryRemove(piece.At,out _);
                    Link.Configs.TryRemove(piece.At,out _);
                    Link.Motion.TryRemove(piece.At,out _);
                    Link.Status.TryRemove(piece.At,out _);
                    Link.Effects.Remove(piece.At);
                    Link.Hud.Forget(piece.At);
                    Link.Modes.TryRemove(piece.At,out _);
                    Link.Triggers.TryRemove(piece.At,out _);
                    Link.Bursts.TryRemove(piece.At,out _);
                    Hot.RemoveAt(i);
                    continue;
                }
                var at=Address(b);
                if (at!=piece.At)
                {
                    Link.Readings.TryRemove(piece.At,out _);
                    Link.AccuracyReadings.TryRemove(piece.At,out _);
                    Link.Motion.TryRemove(piece.At,out _);
                    Link.Status.TryRemove(piece.At,out _);
                    Link.Effects.Remove(piece.At);
                    Link.Hud.Forget(piece.At);
                    Link.Modes.TryRemove(piece.At,out _);
                    Link.Triggers.TryRemove(piece.At,out _);
                    Link.Bursts.TryRemove(piece.At,out _);
                    Link.Configs.TryRemove(piece.At,out _);
                }
                piece.At=at;
                if(!piece.Data.Cycle.Firing && piece.Data.Cycle.ReloadHold==0 && piece.Heat.Heat==0 && piece.Data.Recoil.Stored==0 && (!Link.Configs.TryGetValue(at,out var active) || active.Until<Environment.TickCount64))
                {
                    Link.AccuracyReadings.TryRemove(at,out _);
                    Link.Configs.TryRemove(at,out _);
                    Link.Motion.TryRemove(at,out _);
                    if(store.Update(Key(b),piece.Data))store.Flush();
                    Link.Status.TryRemove(at,out _);
                    Link.Effects.Remove(at);
                    Link.Hud.Forget(at);
                    Link.Modes.TryRemove(at,out _);
                    Link.Triggers.TryRemove(at,out _);
                    Link.Bursts.TryRemove(at,out _);
                    Hot.RemoveAt(i);
                    continue;
                }
                if(!Grids.TryGetValue(b.Grid,out var cache))Grids.Add(b.Grid,cache=new(x=>GetSupply(x,store)));
                cache.Refresh(b.Grid,now,piece.Data.Recoil.Stored>0 || Link.Triggers.ContainsKey(at) || Link.Bursts.ContainsKey(at));
                var groups=cache.Pumps.GetValueOrDefault(b) ?? Array.Empty<Connections.Group>();
                var bank=cache.Banks.GetValueOrDefault(b)??Bank.Empty;
                piece.Heat.CheckCapacity(bank.Capacity);
                var reading=Cool(piece,seconds,groups);
                Advance(piece,bank,now.TotalSeconds,seconds,reading,publish,store);
                if (piece.Heat.Heat>0) Link.Readings[at]=piece.Heat.CoolingHold>0
                    ? new(piece.Heat.Heat,0,0,reading.Demand,reading.Delivered) : reading with {Heat=piece.Heat.Heat};
                else
                {
                    foreach(var group in groups)
                    foreach(var pump in group.Blocks)
                    {
                        if(!current.Remove(pump))continue;
                        PumpPower.DeliveredKw(pump,false);
                    }
                    Link.Readings.TryRemove(at,out _);
                }
            }
            if(publish)Link.ComputerPower=new(pendingPower);
            foreach(var old in previous)
                if (!current.Contains(old)) PumpPower.DeliveredKw(old,false);
            (current,previous)=(previous,current);
            current.Clear();
        }

        internal void Release()
        {
            Link.Effects.Clear();
            pendingPower.Clear(); Link.ComputerPower=new(); Link.AccuracyReadings.Clear();
            flight.Clear();
            blasts.Clear(); targets.Clear(); excluded.Clear();
            flight.Impacted+=OnImpact;
            tail=0;
            ProjectileLink.Clear();
            foreach(var pump in current.Union(previous)) PumpPower.DeliveredKw(pump,false);
            previous.Clear();
            current.Clear();
        }
    }
}

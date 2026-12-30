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
    private sealed class Connections(Func<CubeBlockComponent,Supply> getSupply)
    {
        internal volatile bool Dirty=true;
        internal readonly Dictionary<CubeBlockComponent,(Supply Loader,int Index,int Capacity)> Slots=new();
        internal readonly Dictionary<CubeBlockComponent,Bank> Banks=new();
        internal sealed record Group(double Rate,double Kw,CubeBlockComponent[] Blocks);
        internal readonly Dictionary<CubeBlockComponent,Group[]> Pumps=new();
        private readonly List<(CubeBlockComponent Block,bool Online)> parts=new();
        private bool warned;
        private TimeSpan retry, nextSample, checkedAt;

        internal void Refresh(CubeGridComponent grid,TimeSpan now,bool immediate=false)
        {
            if (now<retry || (!Dirty && checkedAt==now)) return;
            if (!Dirty && now<nextSample)
            {
                if (!immediate) return;
                checkedAt=now;
                if (!RecoilChanged(grid)) return;
            }
            checkedAt=now;
            nextSample=now+TimeSpan.FromSeconds(.1);
            try { Resolve(grid); }
            catch(Exception ex)
            {
                Dirty=true;
                Pumps.Clear(); Banks.Clear(); Slots.Clear();
                retry=now+TimeSpan.FromSeconds(1);
                if (!warned) Log.Write($"MSW cooling topology unavailable, passive cooling only, firing unavailable: {ex.Message}");
                warned=true;
            }
        }

        private readonly List<(CubeBlockComponent Block,bool Online)> supports=new();
        private bool RecoilChanged(CubeGridComponent grid)
        {
            foreach (var (block,online) in supports)
                if (block.IsDestroyed || block.Grid!=grid || Live(block)!=online) return Dirty=true;
            return false;
        }

        private void Resolve(CubeGridComponent grid)
        {
            if (!Dirty)
            {
                foreach(var (b,online) in parts)
                    if (b.IsDestroyed || b.Grid!=grid || Live(b)!=online) { Dirty=true; break; }
                if (!Dirty) return;
            }
            Dirty=false;
            // Active slots have first claim. Disconnected same-grid survivors can
            // still hold excess prepared units, but cannot feed the firing cycle.
            var previousSlots=Slots.ToArray();
            Pumps.Clear(); Banks.Clear(); Slots.Clear();
            parts.Clear(); supports.Clear();
            // Bound synchronous native enumeration and graph construction in the prototype.
            if (grid.CubeBlockStorage.CubeBlockCount>8192)
                throw new InvalidOperationException("Grid exceeds 8192 blocks");
            var network = new Network(ModuleCatalog.ById.Values.Select(m=>m.Part).Append(ProductionCatalog.Primary));
            var blocks = new Dictionary<string,CubeBlockComponent>();
            grid.VisitAllBlocksWithComponent<CubeBlockComponent>(b=>
            {
                var guid=b.Definition.Guid;
                var def=guid==Primary.Id ? Primary : ModuleCatalog.ById.GetValueOrDefault(guid);
                if (def==null || b.IsDestroyed || blocks.Count>512) return;
                var id=blocks.Count.ToString();
                var part=BlockReader.Observe(b,def,id);
                network.Put(part);
                blocks.Add(id,b);
                parts.Add((b,part.Functional));
                if (def.Part.TwoSupports || def.Part.Type is Kind.Primary or Kind.Secondary or Kind.Upgrade)
                    supports.Add((b,part.Functional));
            },false);
            if (blocks.Count>512) throw new InvalidOperationException("Grid exceeds 512 MSW parts");
            network.Flush();
            foreach(var g in network.Graphs.Values)
                if (g.Safe)
                {
                    var head=blocks[g.Root];
                    Pumps.Add(head,g.Coolers.Select(id=>blocks[id])
                        .Select(b=>(Block:b,Part:ComponentCatalog.Current.ById[b.Definition.Guid]))
                        .Where(x=>x.Part.Cooler!=null)
                        .GroupBy(x=>(x.Part.Cooler!.HeatPerSecond,x.Part.Power!.RatedKw))
                        .Select(group=>new Group(group.Key.HeatPerSecond,group.Key.RatedKw,
                            group.Select(x=>x.Block).ToArray())).ToArray());
                    var feeds=g.Feeds.Where(x=>x.Value.Length>0).OrderBy(x=>blocks[x.Key].AABB.Min.X)
                        .ThenBy(x=>blocks[x.Key].AABB.Min.Y).ThenBy(x=>blocks[x.Key].AABB.Min.Z)
                        .Take(Rates.MaxLoaders).Select(x=>
                        {
                            var supply=getSupply(blocks[x.Key]);
                            supply.Feed.Configure(ComponentCatalog.Current.ById[supply.Block.Definition.Guid].Loader!.Profile);
                            int index=0;
                            foreach(var mag in x.Value.Select(id=>blocks[id]).OrderBy(b=>b.AABB.Min.X)
                                .ThenBy(b=>b.AABB.Min.Y).ThenBy(b=>b.AABB.Min.Z))
                            {
                                int capacity=ComponentCatalog.Current.ById[mag.Definition.Guid].Magazine!.CapacityUnits;
                                Slots[mag]=(supply,index,capacity);
                                index=checked(index+capacity);
                            }
                            supply.Capacity=index;
                            return supply;
                        }).ToArray();
                    var upgrades=g.Upgrades.Select(id=>(Upgrade)ComponentCatalog.Current.ById[blocks[id].Definition.Guid].Upgrade!.DisplayOrder).ToImmutableArray();
                    var profile=TurretProfile.For(head.Definition.Guid);
                    var stats=WeaponStats.CalculateFor(profile,new(profile.Barrel.MaxGauge,profile.Barrel.Standard),upgrades,profile.Limits);
                    var computers=g.Upgrades.Select(id=>blocks[id])
                        .Select(b=>(Block:b,Part:ComponentCatalog.Current.ById[b.Definition.Guid]))
                        .Where(x=>x.Part.Power?.Demand==PowerDemand.WhileFiring)
                        .Select(x=>new PoweredComputer(x.Block,x.Part.Power!.RatedKw,
                            x.Part.Upgrade!.Effects.Single(e=>e.Stat==WeaponStat.Dispersion).Amount)).ToArray();
                    var recoil=new RecoilLoad(profile.Recoil,stats.Recoil);
                    foreach (var mount in g.Absorbers)
                        if (ComponentCatalog.Current.ById[blocks[mount.Box].Definition.Guid].Absorber is {} extra)
                            recoil=recoil.Add(extra);
                    Banks.Add(head,new(feeds,profile.HeatCapacity*stats.Heat,computers){Recoil=recoil});
                }
            if(previousSlots.Length==0)return;
            var present=blocks.Values.ToHashSet();
            var next=Slots.Values.GroupBy(x=>x.Loader).ToDictionary(x=>x.Key,x=>x.Sum(slot=>slot.Capacity));
            foreach(var (mag,old) in previousSlots.OrderBy(x=>x.Value.Index))
            {
                if(Slots.ContainsKey(mag) || !present.Contains(mag) || !present.Contains(old.Loader.Block))continue;
                int index=next.GetValueOrDefault(old.Loader);
                Slots[mag]=(old.Loader,index,old.Capacity);
                next[old.Loader]=checked(index+old.Capacity);
            }
        }

        internal static bool Live(CubeBlockComponent b) => !b.IsDestroyed && (b is FunctionalBlockComponent f ?
            f.Functional : b.EffectiveBuildProgress>=b.Definition.MinFunctionalBuildProgress);
    }
}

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
    private sealed class Supply(CubeBlockComponent block,Feed feed)
    {
        internal readonly CubeBlockComponent Block=block;
        internal readonly Feed Feed=feed;
        internal int Capacity;
        internal readonly int[] Counts=new int[3];
        private InventoryComponent? inventory;
        internal bool Available=>inventory!=null;
        private ItemDefinition? item;
        private Func<int,int>? withdraw;
        private double nextPull;
        private int previousStock=-1;
        private bool awaitingTransfer;
        private (RoundKind Type,int Capacity,int Stage)? lastReport;
        private bool fired;
        internal long ObservedUnits,CompletedLoads;
        internal int BeforeLoad,LastMoved;
        internal double ObservedWork;
        internal long LoadedUnits { get; private set; }

        internal void Report(int grid,int cost)
        {
            // Log changes in readiness, not every unit or every inventory poll.
            int stage=inventory==null ? -1 : Feed.Stock==0 && Feed.Prepared==0 ? 0 :
                Feed.Room==0 || Feed.Stock==0 ? 3 : Feed.Prepared>=cost ? 2 : 1;
            var report=(Feed.Type,Feed.Capacity,stage);
            if(lastReport==report && !fired)return;
            fired=false;
            lastReport=report;
            Log.Write($"MSW loader grid={grid} min={Block.AABB.Min} inventory={(inventory==null?"unavailable":"bound")} type={Mode} stock={Feed.Stock} ready={Feed.Prepared}/{Feed.Capacity} units");
        }
        internal void MarkShot()=>fired=true;
        internal string Mode=>Feed.Loaded.Locked(Feed.Type) is {} kind ? kind.ToString() : "Neutral";

        private static ItemDefinition? Ammo(RoundKind kind)=>
            Singleton<DefinitionManager>.Instance.TryGetDefinition(AmmoDefinition.Ids[(int)kind],out Definition? d)
                && d is ItemDefinition {IsDivisible:true} item ? item : null;

        private void Unavailable()
        {
            inventory=null;
            Feed.Sync(0,0,Feed.Loaded,withdraw??=Withdraw);
        }

        internal void Sync(double now,bool authorized)
        {
            Array.Clear(Counts);
            inventory=Connections.Live(Block)?LoaderInventory.Cargo(Block):null;
            Feed.Incoming=false;
            if(inventory==null || MagazineSave.Balance(inventory) is not {} balance)
            {
                Unavailable();
                return;
            }
            foreach(var stack in inventory.Items)
            {
                int index=Array.IndexOf(AmmoDefinition.Ids,stack.Definition.Guid);
                if(index>=0)Counts[index]+=Units(stack.Amount);
            }
            var selected=balance.Choose(Feed.Type,Counts);
            if(selected is {} kind && Feed.Type!=kind)
            {
                Feed.Select(kind);
                previousStock=-1;
                awaitingTransfer=false;
            }
            item=selected.HasValue ? Ammo(Feed.Type) : null;
            if(selected.HasValue && (item==null || MagazineSave.Bind(inventory,Feed.Type)==null))
            {
                Unavailable();
                return;
            }
            Feed.SyncUnits(Capacity,Counts[(int)Feed.Type],balance,withdraw??=Withdraw);
            if(!authorized || Feed.Stock>=Feed.Room || inventory.ConveyorSystem==null)return;
            if(now<nextPull){Feed.Incoming=awaitingTransfer;return;}
            nextPull=now+.5;
            awaitingTransfer=false;
            // With no balance or local stock, probe all types. Request at most one
            // transfer per poll. Only actual cargo observed on a later poll can load.
            for(int i=0;i<Counts.Length;i++)
            {
                if(selected.HasValue && i!=(int)selected.Value)continue;
                var def=selected.HasValue ? item : Ammo((RoundKind)i);
                if(def==null)continue;
                foreach(var source in ConveyorSystemComponent.IterateReachableInventories(inventory,def,false,true))
                {
                    if(source==inventory || LoaderInventory.IsLoader(source.Entity.TryGet<CubeBlockComponent>()?.Definition.Guid))continue;
                    var units=Math.Min(1000,Math.Min(Feed.Room-Feed.Stock,Units(source.CountItem(def))));
                    if(units<=0)continue;
                    _=InventorySystemComponent.TransferByDefAsync(source,inventory,def,null,(FixedPoint)(units/1000m),true);
                    Feed.Incoming=awaitingTransfer=previousStock!=Feed.Stock;
                    previousStock=Feed.Stock;
                    return;
                }
            }
        }
        private static int Units(FixedPoint n)=>(int)Math.Clamp(n.RawValue/1000,0,int.MaxValue);
        private int Withdraw(int units)
        {
            if(!Connections.Live(Block) || inventory==null || item==null || item.Guid!=AmmoDefinition.Ids[(int)Feed.Type] ||
                Units(inventory.CountItem(item))<units)return 0;
            var removed=inventory.RemoveItemByDef(item,(FixedPoint)(units/1000m));
            if(removed.Amount.RawValue!=units*1000L)
            {
                if(removed.Amount.RawValue>0)inventory.AddItem(removed,allowPartial:false);
                return 0;
            }
            // Feed.Load applies this returned amount after Withdraw succeeds.
            // Capture the boundary here, before a same-tick debit can hide it.
            BeforeLoad=Feed.Prepared;
            LastMoved=units;
            LoadedUnits+=units;
            Counts[(int)Feed.Type]-=units;
            return units;
        }
    }
    private readonly record struct PoweredComputer(CubeBlockComponent Block,double Rated,double Amount);
    private sealed class Bank(Supply[] supplies,double capacity,PoweredComputer[] computers)
    {
        // Slot numbers can be reused after a topology rebuild. A new layout
        // must never replay another supply's completion history.
        private static long sequence;
        internal readonly long Layout=Interlocked.Increment(ref sequence);
        internal RecoilLoad Recoil {get;init;}=new(TurretProfile.Standard.Recoil,1);
        internal readonly PoweredComputer[] Computers=computers;
        internal readonly Supply[] Supplies=supplies;
        internal readonly Feed[] Feeds=supplies.Select(x=>x.Feed).ToArray();
        internal readonly double Capacity=capacity;
        internal readonly Func<int,bool> Available=i=>supplies[i].Available && Connections.Live(supplies[i].Block);
        internal static readonly Bank Empty=new([],Rates.BaseCapacity,[]);
    }
}

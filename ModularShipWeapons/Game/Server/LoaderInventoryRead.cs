using System.Runtime.CompilerServices;
using System.Collections.Concurrent;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class LoaderInventory
{

    private const string Missing = "Native inventory unavailable";

    // Loader100 binds its server cargo explicitly. InventoryComponent has no default tag.
    internal static StringId CargoTag => StringId.Get("Inventory");
    internal static InventoryComponent? Cargo(CubeBlockComponent block) =>
        block.Entity.TryGet<InventoryComponent>(CargoTag);
    private static readonly ConditionalWeakTable<CubeBlockComponent,Mailbox> Boxes = new();
    private sealed class Mailbox
    {
        internal Result? Latest;
        internal long Next;
    }
    private sealed record Result(long Until, string Text);
    private sealed record Query(int Grid, Vector3I Min, Mailbox Box, long Until);
    private static readonly ConditionalWeakTable<Session,ConcurrentQueue<Query>> Jobs = new();
    private static bool requested;

    public static void Declare()
    {
        requested = Flags.LoaderInventory;
        if (!Feature.Offline && !requested) return;
        Feature.Define("MSW local cargo inspector", f =>
            f.Postfix(typeof(Scene),"Tick",typeof(LoaderInventory),nameof(AfterTick),args:[typeof(bool)]));
    }

    // Only called for accessible blocks from the client panel. No inventory or entity crosses scenes.
    internal static string Describe(CubeBlockComponent block)
    {
        try
        {
            if (!requested || block.IsDestroyed || !IsLoader(block.Definition.Guid) ||
                Sessions.Server is not { IsUnloading:false } server ||
                Sessions.Client is not { IsUnloading:false } client ||
                !ReferenceEquals(client.Scene,block.Entity.Scene) || !client.Scene.IsCurrentThreadDCS() ||
                !OfflineWorld.Allows(server) ||
                block.Grid == null || !block.Grid.Entity.Data.TryGet<GridIdData>(out var grid) || grid.Id<0) return Missing;
            var box=Boxes.GetValue(block,static _=>new Mailbox());
            var now=Environment.TickCount64;
            if (now>=box.Next)
            {
                var jobs=Jobs.GetValue(server,static _=>new());
                if(jobs.Count<32)
                {
                    jobs.Enqueue(new(grid.Id,block.AABB.Min,box,now+1000));
                    box.Next=now+300;
                }
            }
            var info=Volatile.Read(ref box.Latest);
            return info!=null && info.Until>=now ? info.Text : Missing;
        }
        catch { return Missing; }
    }

    private static void AfterTick(Scene __instance)
    {
        if (Sessions.Server is not { IsUnloading:false } server || !ReferenceEquals(server.Scene,__instance) ||
            !__instance.IsCurrentThreadDCS() || !Jobs.TryGetValue(server,out var jobs) ||
            !jobs.TryDequeue(out var query) || query.Until<Environment.TickCount64) return;
        string status=Missing;
        try
        {
            if(!OfflineWorld.Allows(server) || server.SessionComponents.TryGet<GameModeSessionComponent>()?.CreativeGlobal!=true) return;
            int count=0;
            foreach(var entity in server.GetEntitiesOfType<CubeGridComponent>())
            {
                if(++count>100) break;
                if(!entity.Data.TryGet<GridIdData>(out var id) || id.Id!=query.Grid) continue;
                var block=entity.TryGet<CubeGridComponent>()?.CubeBlockStorage.TryGetCubeBlock(query.Min);
                if(block==null || block.IsDestroyed || !IsLoader(block.Definition.Guid) || block.AABB.Min!=query.Min ||
                   Cargo(block) is not {} inventory) break;
                var mass=inventory.Mass;
                status=$"Native mass {mass.Current} / {mass.Max}";
                break;
            }
        }
        catch { status=Missing; }
        finally { Volatile.Write(ref query.Box.Latest,new(Environment.TickCount64+900,status)); }
    }
}

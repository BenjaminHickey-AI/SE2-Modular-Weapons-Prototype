using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Resources;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using ModularShipWeapons.Core;
using SE2Core;

namespace ModularShipWeapons.Game;

// Runtime DCS children only. The host calls this from its server scene tick.
// Keep a single node per hot pump, including while the grid has no supply.
internal static class PumpPower
{
    private sealed class Sink(Session server, DEntityContext node)
    {
        public readonly Session Server = server;
        public DEntityContext Node = node;
        public bool? Supplied;
    }

    private static readonly ConditionalWeakTable<CubeBlockComponent, Sink> Active = new();
    private static bool warned;

    internal static void Declare(Feature f) =>
        f.Prefix(typeof(CubeBlockComponent), "Keen.VRage.Core.Game.Systems.IInSceneListener.OnBeforeRemovedFromScene",
            typeof(PumpPower), nameof(Removing));

    private static void Removing(CubeBlockComponent __instance)
    {
        if (Active.TryGetValue(__instance, out var sink)) Release(__instance, sink);
    }

    private static void Release(CubeBlockComponent block, Sink sink)
    {
        try
        {
            if (sink.Node.Scene.IsEntityAlive(sink.Node.Entity))
            {
                sink.Node.TryRemove<ResourceNode>();
                sink.Server.MarkEntityForClose(sink.Node.Entity);
            }
            Active.Remove(block);
            Log.Write("MSW module electricity demand released.");
        }
        catch (Exception ex) { Warn(ex); }
    }

    // Diagnostic aggregate only. Other loads and connected grids can change this
    // independently, so only the node flow determines cooling.
    private static string GridDraw(CubeBlockComponent block)
    {
        try
        {
            var stats = block.Grid.Entity.TryGet<ResourceDistributorComponent>()?
                .TryGetResourceStats(StringId.Get("ResourceElectricity"));
            if (stats is { } grid) return $"Grid consumption {(double)grid.ConsumedResources:0.##} kW.";
        }
        catch (Exception ex) { return $"Grid statistics unavailable ({ex.GetType().Name})."; }
        return "Grid statistics unavailable.";
    }

    private static void Warn(Exception error)
    {
        if (warned) return;
        warned = true;
        Log.Write($"MSW module power unavailable, withholding powered effect. {error.Message}");
    }

    internal static bool Requested(CubeBlockComponent block)=>Active.TryGetValue(block,out _);

    internal static double DeliveredKw(CubeBlockComponent block, bool demand, double ratedKw = WeaponHeat.PumpKw)
    {
        Active.TryGetValue(block, out var sink);
        try
        {
            if (!demand || block.IsDestroyed || block is FunctionalBlockComponent { Functional: false })
            {
                if (sink != null) Release(block, sink);
                return 0;
            }
            if (Sessions.Server is not { } server || server.Scene != block.Entity.Scene ||
                !server.Scene.IsCurrentThreadDCS()) return 0;
            if (sink == null)
            {
                // Electricity.def uses kilowatts. Use the ore detector priority and
                // adaptive allocation so a brownout can yield fractional cooling.
                var consumer = ResourceNode.CreateConsumer(StringId.Get("ResourceElectricity"),
                    (FixedPoint)ratedKw, 8, ResourceFlowType.Adaptive);
                sink = new Sink(server, consumer.AttachTo(block));
                Active.Add(block, sink);
                Log.Write($"MSW module requested {ratedKw} kW. {GridDraw(block)}");
                return 0; // Wait for the distributor to actually allocate power.
            }
            if (!sink.Node.TryGet<ResourceFlow>(out var flow)) return 0;
            double kw = Math.Clamp((double)flow.CurrentFlow, 0, ratedKw);
            if (sink.Supplied != (kw > 0))
            {
                sink.Supplied = kw > 0;
                Log.Write($"MSW module native delivery {kw:0.##} kW. {GridDraw(block)}");
            }
            return kw;
        }
        catch (Exception ex)
        {
            Warn(ex);
            if (sink != null) Release(block, sink);
            return 0;
        }
    }
}

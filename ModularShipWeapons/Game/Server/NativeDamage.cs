using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Damage;
using Keen.Game2.Simulation.WorldObjects.Tools.ToolDamage;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static class NativeDamage
{
    internal static Func<CubeBlockComponent, Action?>? Capture;

    // Vanilla grinder tools can enter the same damage receiver. Exclude the
    // synchronous tool call, including nested damage, on its own thread only.
    [ThreadStatic] private static int toolDepth;

    internal static void Declare() => Feature.Define("MSW damage destruction", f =>
    {
        f.Prefix(typeof(GridToolDamageAdapterComponent), "TryDamage", typeof(NativeDamage), nameof(EnterTool));
        f.Postfix(typeof(GridToolDamageAdapterComponent), "TryDamage", typeof(NativeDamage), nameof(LeaveTool));
        f.Prefix(typeof(CubeBlockComponent), "DealDamage", typeof(NativeDamage), nameof(BeforeDamage));
        f.Postfix(typeof(CubeBlockComponent), "DealDamage", typeof(NativeDamage), nameof(AfterDamage));
    });

    private static void EnterTool(out int __state) => __state = toolDepth++;
    private static void LeaveTool(int __state) => toolDepth = __state;

    private static bool Authoritative(CubeBlockComponent block) =>
        Sessions.Server is { IsUnloading: false } server && ReferenceEquals(block.Entity.Scene, server.Scene);

    private static void BeforeDamage(CubeBlockComponent __instance, out Action? __state)
    {
        __state = null;
        if (toolDepth != 0 || __instance.IsDestroyed || !Authoritative(__instance)) return;
        // A failure reading optional magazine state must never cancel a native hit.
        try { __state = Capture?.Invoke(__instance); }
        catch (Exception e) { Log.Write($"MSW damage snapshot failed: {e.Message}"); }
    }

    private static void AfterDamage(CubeBlockComponent __instance, Action? __state)
    {
        if (__state != null && __instance.IsDestroyed && Sessions.Server is { IsUnloading: false })
            __state();
    }

    // This is the shared vanilla projectile/explosion grid receiver. It checks
    // gameplay permissions and owns synced health, destruction and grid changes.
    // 4.1.1.97 has no attacker field here. Don't fabricate an impulse or a second hit.
    internal static (double Before, double After, bool Destroyed, bool Breakable, float Build, bool UsedLine) Apply(
        CubeBlockComponent block, double amount, LineD? trajectory)
    {
        if (!(amount > 0) || !double.IsFinite(amount) || block.IsDestroyed || !Authoritative(block) ||
            block.Grid?.Entity.TryGet<GridDamageReceiverComponent>() is not {} receiver) return default;

        double before = block.AbsoluteHealth;
        float build=block.BuildProgress;
        bool breakable=block.Entity.TryGet<BreakableBlockComponent>()!=null;
        FracturingParameters? fracture=null;
        if(breakable && trajectory is {} path)
        {
            // Like GridHitReceiverComponent.HitBlock, let the native fracture
            // system identify the pieces crossed by this projectile. No impulse.
            var local=WorldTransform.TransformInv(path,block.Entity.Data.GetWorldTransform());
            var from=(Vector3)local.From;
            var to=(Vector3)local.To;
            if(from!=to)fracture=new FracturingParameters { LineRelativeToBlock=new Line(from,to) };
        }
        receiver.DealDamage(block, (float)Math.Min(amount, float.MaxValue),fracturingParameters:fracture);
        // As in vanilla, a threshold kill can leave positive AbsoluteHealth.
        return (before, block.AbsoluteHealth, block.IsDestroyed,breakable,build,fracture.HasValue);
    }
}

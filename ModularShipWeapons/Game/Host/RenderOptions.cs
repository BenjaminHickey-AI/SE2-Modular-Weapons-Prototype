using SE2Core;

namespace ModularShipWeapons.Game;

// Local isolation switches are sampled once at startup. They never affect firing.
internal static class RenderOptions
{
    internal static readonly bool Hud=Flags.RenderEnabled("hud");
    internal static readonly bool Heads=Flags.RenderEnabled("heads");
    internal static readonly bool Trails=Flags.RenderEnabled("trails");

    internal static void Report()=>Log.Write($"MSW rendering hud={Hud} heads={Heads} trails={Trails}");
}

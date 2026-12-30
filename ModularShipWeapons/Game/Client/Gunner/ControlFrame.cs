using Keen.VRage.DCS.Scenes;

namespace ModularShipWeapons.Game;

internal static partial class WeaponClient
{
    // Input and permission checks stay on the client DCS thread. A late Tick
    // postfix would have to reuse the previous input sample for every frame.
    internal static void BeforeGunner(Scene __instance)
    {
        if (closed || !turretEnabled || client != __instance ||
            !Worlds.TryGetValue(__instance,out var world)) return;
        lock (world) world.SampleGunner();
    }

    private sealed partial class World
    {
        internal void SampleGunner()
        {
            if (!Disposed) rigs?.SampleGunner();
        }
    }

    private sealed partial class RigSet
    {
        private long lastInput;
        internal void SampleGunner()
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            var dt = lastInput == 0 ? 0 : Math.Min(.1f,(float)System.Diagnostics.Stopwatch.GetElapsedTime(lastInput,now).TotalSeconds);
            lastInput = now;
            if (gunner == null) return;
            try { Drive(dt); }
            catch (Exception ex) { ReleaseControl("control failure: " + ex.Message); }
        }
    }
}

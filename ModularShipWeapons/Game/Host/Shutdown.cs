using SE2Core;

namespace ModularShipWeapons.Game;

internal static class Shutdown
{
    internal static void Unpatch()
    {
        try { new HarmonyLib.Harmony("se2.modularshipweapons").UnpatchAll("se2.modularshipweapons"); }
        catch (Exception e) { Log.Write($"Stage A cleanup failed: {e.Message}"); }
    }
}

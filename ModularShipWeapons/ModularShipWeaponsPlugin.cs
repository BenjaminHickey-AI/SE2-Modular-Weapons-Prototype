using System.Reflection;
using Keen.VRage.Core;
using Keen.VRage.Core.Plugins;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace ModularShipWeapons;

public class ModularShipWeaponsPlugin : IPlugin, IDisposable
{
    private readonly Timer _timer;
    private readonly Game.WorldNotice _notice = new();
    private bool _installed;
    private int _tickQueued;
    private volatile bool _disposed;
    private int _closing;

    public ModularShipWeaponsPlugin(PluginHost host)
    {
        // Keep the constructor tiny. The game relaunches itself once at startup, so this runs in
        // a bootstrapper process too, long before the engine or Avalonia exist. Never patch,
        // bind ports or touch game/Avalonia types here.
        Log.Init("ModularShipWeapons");
        var plugin=typeof(ModularShipWeaponsPlugin).Assembly;
        Log.Write($"Plugin loaded. MSW build={plugin.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version} path={plugin.Location} module={plugin.ManifestModule.ModuleVersionId}");
        _timer = new Timer(_ => Pump(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1));
    }

    private void Pump()
    {
        try
        {
            // Only the process that brings up the engine gets past this check.
            if (!_disposed && VRageCore.HasValue)
            {
                if (!_installed)
                {
                    _installed = true;
                    // Declares every feature, checks all its game hooks/members exist, then patches
                    // only the features that are complete. Logs one ON/OFF line per feature.
                    try { Feature.InstallAll(new HarmonyLib.Harmony("se2.ModularShipWeapons".ToLowerInvariant())); }
                    catch (Exception ex) { Log.Write($"Install failed: {ex}"); }
                }

                // Game state is only safe to touch on the engine thread: queue a 1 Hz tick there.
                if (Interlocked.CompareExchange(ref _tickQueued, 1, 0) == 0)
                {
                    Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
                    {
                        Interlocked.Exchange(ref _tickQueued, 0);
                        if (_disposed)
                            return;
                        var previous = Sessions.Client;
                        try { Sessions.Refresh(); }
                        catch (Exception ex) { Game.OfflineWorld.Clear(); Log.Write($"Session refresh failed: {ex.Message}"); return; }
                        if(!ReferenceEquals(previous,Sessions.Client))
                        {
                            Game.ShotVisuals.Clear();
                            if(previous!=null) Game.GunnerHud.Clear(detach:true);
                        }
                        Game.OfflineWorld.Refresh();
                        if (Game.ContentRegistration.TurretRequested) Game.BarrelStore.RefreshWorld();
                        Game.LiveGrid.Publish();
                        Game.WeaponClient.Publish();
                        if (!_notice.Initialized || !ReferenceEquals(previous, Sessions.Client))
                            Game.Hooks.Main?.Run(_notice.OnSessionChanged);
                    });
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write($"Pump error: {ex.Message}");
        }
        Game.LiveGrid.Poll();
        if (Game.ContentRegistration.TurretRequested) Game.TurretCommands.ReadRequest();
        Log.Flush();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _closing, 1) != 0) return;
        _disposed = true;
        _timer.DisposeAsync().AsTask().GetAwaiter().GetResult();
        Game.OfflineWorld.Clear();
        Game.ShotVisuals.Clear();
        Game.WeaponClient.Close();
        if (Game.LiveGrid.Close()) Game.Shutdown.Unpatch();
        try { _notice.Close(); }
        finally { Log.Close(); }
    }
}



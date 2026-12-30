namespace ModularShipWeapons.Game;

// Read on demand. Each caller retains its original sampling point and any cached value.
internal static class Flags
{
    private static string Local(string name) =>
        Path.Combine(Path.GetDirectoryName(typeof(Flags).Assembly.Location)!, name);

    internal static bool StageA => File.Exists(Local("msw-stage-a.enabled"));
    internal static bool Spine => File.Exists(Local("msw-spine.enabled"));
    internal static bool Modules => Spine && File.Exists(Local("msw-modules.enabled"));
    internal static bool Turret => Modules && File.Exists(Local("msw-t100.enabled"));
    internal static bool Ammo => File.Exists(Local("msw-ammo.enabled"));
    internal static bool LoaderInventory => File.Exists(Local("msw-loader-inventory.enabled"));
    internal static bool NativePanel => File.Exists(Local("msw-native-panel.enabled"));
    internal static bool Mesh => File.Exists(Local("msw-mesh.enabled"));
    internal static bool Preview => File.Exists(Local("msw-preview.enabled"));
    internal static bool TraceCone => Environment.GetEnvironmentVariable("MSW_TRACE_CONE") == "1" ||
        File.Exists(Local("msw-trace-cone.enabled"));

    internal static bool RenderEnabled(string name) => !File.Exists(Local($"msw-no-{name}.flag"));

    internal static string? TrailSeconds
    {
        get
        {
            var path = Local("msw-trail-seconds.txt");
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
    }
}

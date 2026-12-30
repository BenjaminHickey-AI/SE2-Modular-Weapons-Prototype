using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

// The existing timer reads one process-specific mailbox. Only the client scene
// consumes requests and mutates instance controls. IDs are process-local.
internal static class TurretCommands
{
    private static int reading;
    private static string? pending;
    private static string? last;

    internal static void ReadRequest()
    {
        if (Log.Path == null || Volatile.Read(ref pending) != null || Interlocked.Exchange(ref reading, 1) != 0) return;
        try
        {
            var path = Log.Path + ".t100";
            if (!File.Exists(path)) return;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length is <= 0 or > 256) return;
            using var reader = new StreamReader(file);
            var text = reader.ReadToEnd();
            if (text == last) return;
            last = text;
            if (text.Length > 37 && Guid.TryParseExact(text[..36], "D", out _) && text[36] == ' ')
                {
                    var command = text[37..];
                    if (command == "exit")
                    {
                        // Release even while the client scene is paused. No entity reads here.
                        GunnerInput.Release();
                        GunnerCamera.Clear();
                        GunnerHud.Clear();
                    }
                    Volatile.Write(ref pending, command is "ammo" or "ammo AP" or "ammo HE" or "ammo Tracer" ? "ammo "+text[..36]+command[4..] : command);
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"T100 command read failed: {ex.Message}");
        }
        finally { Volatile.Write(ref reading, 0); }
    }

    internal static void Poll(Dictionary<int, TurretControl> controls, IGunnerSession? session = null)
    {
        if (Volatile.Read(ref pending) == null || Interlocked.Exchange(ref pending, null) is not { } text) return;
        if (text == "exit")
        {
            session?.ReleaseControl("manual exit");
            return;
        }
        if (text.StartsWith("ammo ",StringComparison.Ordinal)) { AmmoDefinition.RequestOne(text[5..]); return; }
        if (text == "list")
        {
            Log.Write($"T100 client instances={controls.Count}");
            foreach (var (id, control) in controls) Log.Write($"T100 id={id} {control}");
            return;
        }
        int split = text.IndexOf(' ');
        if (split < 1 || !int.TryParse(text[..split], out int target) || !controls.TryGetValue(target, out var selected))
        {
            Log.Write("T100 unknown instance. Request List after placement.");
            return;
        }
        var command = text[(split + 1)..];
        if(command.StartsWith("burst ",StringComparison.Ordinal))
        {
            if(long.TryParse(command[6..],out var start) && Environment.TickCount64-start is >=0 and <10000)
                session?.Burst(target);
            else Log.Write("T100 expired burst request");
            return;
        }
        if(command.StartsWith("barrel ",StringComparison.Ordinal) && session?.Active==target)
            session.ReleaseControl("geometry change");
        if (command=="stats" || command.StartsWith("barrel ",StringComparison.Ordinal))
        {
            session?.Configure(target,command);
            return;
        }
        if (command.StartsWith("control ", StringComparison.Ordinal))
        {
            session?.Enter(target,command);
            return;
        }
        if (session?.Active == target && command is not ("ray on" or "ray off"))
            session.ReleaseControl("development override");
        if (!selected.Apply(command))
        {
            Log.Write($"T100 id={target} rejected command. Stop demo before switching barrels.");
            return;
        }
        Log.Write($"T100 id={target} {selected}");
    }
}

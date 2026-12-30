using System.Security.Cryptography;
using System.Text;
using ModularShipWeapons.Core.Adapter;
using System.Text.Json;

namespace MSW.Turrets;

// Slot identity only. Never serialize client instance IDs or a pointer to a game entity.
public readonly record struct BarrelSlot(int Grid, Guid Definition, int X, int Y, int Z, int Right, int Up);

public sealed class BarrelArchive
{
    private sealed record Entry(int Schema, string World, BarrelSlot Slot, int Gauge, float Length, PanelSettings? Settings=null);
    private readonly string world;
    private readonly string directory;

    public BarrelArchive(string root, string container)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(container);
        // No display names or game-provided strings enter a filesystem path.
        world = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(container)));
        directory = Path.Combine(root, world);
    }

    private string Location(BarrelSlot s)
    {
        if (s.Grid < 0 || s.Definition == Guid.Empty)
            throw new ArgumentException("Missing grid or turret definition.");
        return Path.Combine(directory, FormattableString.Invariant(
            $"{s.Grid}_{s.Definition:N}_{s.X}_{s.Y}_{s.Z}_{s.Right}_{s.Up}.json"));
    }

    public static bool Valid(BarrelSpec spec) => ValidFor(TurretProfile.Standard,spec);
    public static bool ValidFor(TurretProfile profile,BarrelSpec spec) =>
        profile.Barrel.Accepts(spec,profile.AbsoluteLimit);

    public BarrelSpec? Read(BarrelSlot slot) => ReadSettings(slot)?.Geometry;
    public PanelSettings? ReadSettings(BarrelSlot slot)=>ReadSettings(slot,null);
    public PanelSettings? ReadSettings(BarrelSlot slot,Action<string>? warn)
    {
        var settings=ReadRecord(slot);
        if(settings==null && warn!=null && File.Exists(Location(slot)))
            warn($"T100 ignored incompatible or invalid settings for {slot}. Original will be backed up on edit.");
        return settings;
    }

    private PanelSettings? ReadRecord(BarrelSlot slot)
    {
        var path = Location(slot);
        if (!File.Exists(path)) return null;
        using var source = File.OpenRead(path);
        if (source.Length is <= 0 or > 4096) return null;
        try
        {
            var entry = JsonSerializer.Deserialize<Entry>(source);
            if (entry is not { Schema: 1 } || entry.World != world || entry.Slot != slot) return null;
            var spec = new BarrelSpec(entry.Gauge, entry.Length);
            var settings=entry.Settings??(PanelSettings.Standard with {Gauge=spec.Gauge,Length=spec.Length});
            return settings.ValidFor(TurretProfile.For(slot.Definition)) && settings.Geometry==spec ? settings : null;
        }
        catch (JsonException) { return null; }
    }

    public void Write(BarrelSlot slot, BarrelSpec spec) => WriteSettings(slot,PanelSettings.Standard with {Gauge=spec.Gauge,Length=spec.Length});
    public void WriteSettings(BarrelSlot slot,PanelSettings settings)
    {
        if(!settings.ValidFor(TurretProfile.For(slot.Definition))) throw new ArgumentOutOfRangeException(nameof(settings));
        var spec=settings.Geometry;
        if (!ValidFor(TurretProfile.For(slot.Definition),spec)) throw new ArgumentOutOfRangeException(nameof(spec));
        var path = Location(slot);
        Directory.CreateDirectory(directory);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, new Entry(1, world, slot, spec.Gauge, spec.Length, settings));
                output.Flush(true);
            }
            // Serialized by BarrelStore. Never discard a record this build cannot read.
            if(File.Exists(path) && ReadRecord(slot)==null)
                File.Replace(temporary,path,path+"."+Guid.NewGuid().ToString("N")+".bak");
            else File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

using System.Security.Cryptography;
using System.Text;
using Keen.VRage.Library.Filesystem;
using Keen.VRage.Library.Filesystem.StorageManagers;
using Keen.VRage.Library.Utils;
using ModularShipWeapons.Core.Adapter;
using SE2Core;

namespace ModularShipWeapons.Game;

// GUIAsset references in definitions and toolbar tiles resolve through ContentCache.
// As with native runtime bitmaps the backing files are PNGs in engine temp storage.
// Keep the mapping for the whole engine lifetime, including UI after scene teardown.
internal static class MenuIcons
{
    private static readonly object Gate = new();
    internal static volatile bool CategoryReady;

    // Only the stable model key enters the ID. Labels, PNG revisions and load order
    // are deliberately excluded so a toolbar reference survives icon regeneration.
    internal static Guid Id(string part) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("MSW.Icons." + part)).AsSpan(0, 16));

    internal static string Handle(string part) => "{G}" + Id(part).ToString("D");

    internal static void Register()
    {
        lock (Gate)
        {
            CategoryReady = false;
            int count = 0;
            foreach (var part in ModuleCatalog.RegistrationIds.Select(id => ComponentCatalog.Current.ById[id].Identity.AssetKey)
                         .Append("Category").Concat(AmmoDefinition.Icons))
            {
                try
                {
                    RegisterImage(part);
                    if (part == "Category") CategoryReady = true;
                    count++;
                }
                catch (Exception ex)
                {
                    // A missing thumbnail must not prevent saved block definitions loading.
                    Log.Write($"MSW icon {part} unavailable: {ex.Message}");
                }
            }
            Log.Write($"MSW icons ready: {count} native GUI resources.");
        }
    }

    private static void RegisterImage(string part)
    {
        var cache = Singleton<FileSystem>.Instance.ContentCache;
        var temp = TempStorageManager.Instance;
        var handle = new ResourceHandle(Id(part));
        var path = $@"MSW\Icons\{part}.png";
        var file = temp.GetFileHandle(path);
        bool mapped = cache.TryTranslateResourceHandle(handle, out var existing);
        if (mapped && !existing.Equals(file))
            throw new InvalidDataException("Resource ID already used by another file.");
        if (cache.TryTranslateFileHandle(file, out var owner) && !owner.Equals(handle))
            throw new InvalidDataException("File already registered to another resource.");
        if (mapped && file.Exists()) return;

        using var png = typeof(MenuIcons).Assembly.GetManifestResourceStream($"MSW.Icons.{part}.png")
            ?? throw new InvalidDataException("Missing embedded PNG.");
        var target = temp.GetFileHandleWritable(path);
        target.CreateDirectories();
        using (var output = target.Open(FileMode.Create, FileAccess.Write, FileShare.Read))
            png.CopyTo(output);

        if (!mapped) cache.SetMapping(handle, file);
        if (!cache.TryTranslateResourceHandle(handle, out var resolved) || !resolved.Equals(file) || !resolved.Exists())
            throw new InvalidDataException("Resource did not resolve after registration.");
    }
}


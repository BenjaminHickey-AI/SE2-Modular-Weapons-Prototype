using System.Text.Json;
using System.Text.Json.Nodes;
using Keen.VRage.Library.Localization;
using ModularShipWeapons.Core.Adapter;
using SE2Core;

namespace ModularShipWeapons.Game;

// LocKey fields require registered keys. Functional prefab RawText stays human-readable.
internal static class DefinitionTexts
{
    private static byte[]? english;

    internal static Dictionary<string,string> Prepare(Dictionary<Guid,BlockRecipe.Item> package)
    {
        var texts = new Dictionary<string,string>();
        foreach (var id in ModuleCatalog.RegistrationIds)
        {
            if (!package.ContainsKey(id)) continue;
            var slots = BlockRecipe.Slots(id);
            var prefix = $"MSW.{id:N}";
            Replace(slots[2], "Name", prefix + ".Name", ui: true);
            Replace(slots[6], "Name", prefix + ".Name");
            Replace(slots[7], "Name", prefix + ".Name");
            if (ComponentCatalog.Current.ById[id].View.Description.Length != 0)
                Replace(slots[7], "Description", prefix + ".Description");
        }
        foreach(var ammo in AmmoDefinition.Ids.Concat(AmmoDefinition.LoadedIds).Where(package.ContainsKey))
        {
            Replace(ammo, "DisplayName", $"MSW.{ammo:N}.Name");
            Replace(ammo, "Description", $"MSW.{ammo:N}.Description");
        }
        MenuCategories.Localize(package, texts);
        english = JsonSerializer.SerializeToUtf8Bytes(texts);
        return texts;

        void Replace(Guid id, string member, string key, bool ui = false)
        {
            var item = package[id];
            var doc = JsonNode.Parse(item.Bytes)!;
            var value = doc["$Value"]!;
            if (ui) value = value["UIData"]!;
            var text = value[member]!.GetValue<string>();
            if (!texts.TryAdd(key, text) && texts[key] != text)
                throw new InvalidDataException($"Conflicting text for {key}");
            value[member] = key;
            package[id] = item with { Bytes = JsonSerializer.SerializeToUtf8Bytes(doc) };
        }
    }

    // Use the same native string dictionary reader as the engine's embedded translations.
    // Supply English fallback for each culture load, including language changes.
    internal static void LoadBase(LocalizationPackage __instance)
    {
        if (english is null) return;
        using var input = new MemoryStream(english, writable: false);
        __instance.EarlyInitializeBase(input);
        Log.Write("MSW localization loaded into base culture.");
    }

    internal static void LoadLocalized(LocalizationPackage __instance, bool __result)
    {
        if (!__result || english is null) return;
        using var input = new MemoryStream(english, writable: false);
        __instance.EarlyInitializeLocalized(input);
    }
}

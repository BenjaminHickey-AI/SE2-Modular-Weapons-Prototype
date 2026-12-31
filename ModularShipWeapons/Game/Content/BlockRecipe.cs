using ModularShipWeapons.Core.Adapter;
using System.Text;
using System.Text.Json.Nodes;
using System.Security.Cryptography;

namespace ModularShipWeapons.Game;

// The package contains identifiers and checksums only. No copied vanilla content on disk.
internal static class BlockRecipe
{
    private sealed record Entry(string File, string Id, string Hash);
    internal sealed record Item(Guid Template, byte[] Bytes);
    internal static readonly Guid Spine = new("934e2bbc-529f-4429-a469-206936d764d1");
    internal const string CubeModel = "{G}3765ea48-b456-45f5-a251-7041c6102370";
    private const string NonBreakable = "Blocks/Windows/Flat/125/WindowFlat125";
    private const string Structural = "Blocks/Sink/100/Sink100";
    private const string Interior = "UI/Screens/GScreen/Decor/Interior/Sink";
    private static readonly Entry[] SpineEntries = [
        new(NonBreakable+"_Client", "5559dee2-24cd-447d-8556-0836344fbb46", "0EC65053C46609EF857DD7966A9362471CF814A3B7B445284AE28534403254DA"),
        new(NonBreakable+"_ClientComposition", "eedd2cfb-4e0e-435e-ae65-3fe1c091ed57", "E93760B319CA091AF7CC50D7E063C305FBAD04D90E48EBB4C4297BC1689D5841"),
        new(Structural+"_StructuralCubeBlockDefinition", Spine.ToString(), "2AC0C22C0C49CA807BF41CD575CE4DFFE6BB58A7689A9AC7602FF881114453DA"),
        new(NonBreakable+"_Server", "de9980cb-e39c-45db-81eb-99a094d51e52", "DFA461B8F4DBA3807B2EDCAFC23B0D01DA71CB797E67773D9E40585A7870F949"),
        new(NonBreakable+"_ServerComposition", "2d2d91a9-249e-4669-9e68-09fa23710560", "02742B4DCBF1D20101B6BC0F0234D5F0104631E228B6AED185598B75F483B297"),
        new(NonBreakable, "981fb7fe-d79e-423b-990e-f605e82c12aa", "38C97C20BC0EF2C103863C0FB0D4FFBD4C4857893E732A90CB9D791F576829FF"),
        new(Interior+"BlockGroupDefinition", "619bcec3-8de2-4a6b-ac7b-0fe2332d48da", "4B365F966731AD14534D687798FB08BA466D005EE5775483E840C63C97EAAA5C"),
        new(Interior+"/SinkBlockKindDefinition", "9027a64b-941d-441a-ac30-e515e2681ad7", "EC70B0D92F8DD06FC83CA428F166379475858F03467D102955BB589244076727"),
        new(Structural+"_BlockModelDefinition", "10fea53b-3d7d-46a1-9510-08e710a1da83", "AF891BCB1A5FF59DB631B30F2E21496008E4A8EF65A4D0C787DCCF6D5E477193")
    ];

    internal static Dictionary<Guid, Item> BuildWithSpine(string gameDir) =>
        BuildSet(gameDir, SpineEntries, PrimaryName);

    // IDs 0-8 are stable record slots within each independently assigned module prefix.
    // Slot 2 is the persistent block identity. Never reuse or reorder the slots.
    private static Entry[] ModuleEntries(Module module) => SpineEntries
        .Select((entry, slot) => entry with { Id = ComponentCatalog.Current.ById[module.Id].Identity.DefinitionSlots[slot].ToString("D") })
        .ToArray();

    internal static Guid[] Slots(Guid id) => ComponentCatalog.Current.ById[id].Identity.DefinitionSlots.ToArray();

    internal static Dictionary<Guid, Item> BuildModules(string gameDir)
    {
        var result = BuildWithSpine(gameDir);
        foreach (var module in ModuleCatalog.All)
            foreach (var pair in BuildSet(gameDir, ModuleEntries(module), module.Name, "{G}" + module.ModelId))
                result.Add(pair.Key, pair.Value);
        return result;
    }

    internal static Dictionary<Guid, Item> BuildTurret(string gameDir)
    {
        var result = BuildModules(gameDir);
        foreach (var t in ModuleCatalog.Turrets.AddRange(ModuleCatalog.Upgrades))
            foreach (var pair in BuildSet(gameDir, ModuleEntries(t), t.Name, "{G}" + t.ModelId))
                result.Add(pair.Key, pair.Value);
        ContentRegistration.SteamContent.Append(gameDir,result);
        ContentRegistration.MuzzleContent.Append(result);
        return result;
    }

    internal static string PrimaryName => ModuleCatalog.Primary.Name;
    internal const string PrimaryKey = ProductionCatalog.Spine;

    internal static string ModelKey(Guid id) => ComponentCatalog.Current.ById[id].Identity.AssetKey;

    private static string Description(Guid id) => ComponentCatalog.Current.ById[id].View.Description;

    private static Dictionary<Guid, Item> BuildSet(string gameDir, Entry[] entries, string name, string model = CubeModel)
    {
        string root = Path.Combine(gameDir, "..", "GameData", "Vanilla", "Content");
        var docs = new Dictionary<Guid, string>();
        var ids = new Dictionary<Guid, Guid>();
        foreach (var entry in entries)
        {
            var bytes = File.ReadAllBytes(Path.Combine(root, entry.File + ".def"));
            if (Convert.ToHexString(SHA256.HashData(bytes)) != entry.Hash)
                throw new InvalidDataException($"Recheck installed version: {entry.File}");
            var text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
            var original = Guid.Parse(JsonNode.Parse(text)!["$Value"]!["Guid"]!.GetValue<string>());
            docs.Add(original, text);
            ids.Add(original, Guid.Parse(entry.Id));
        }
        // The non-breakable prefab family references its own cube definition.
        // Keep the existing MSW identity, UI and placement data on both sides.
        ids.Add(new Guid("18389f6e-51c2-4734-90f3-8a4590162fe3"), Guid.Parse(entries[2].Id));
        ids.Add(new Guid("1f67dcb5-d5e8-4ec8-95dd-4d829b70ae1f"), Guid.Parse(entries[8].Id));
        var package = new Dictionary<Guid, Item>();
        foreach (var (source, template) in docs)
        {
            string text = template;
            foreach (var (before, after) in ids)
                text = text.Replace(before.ToString(), after.ToString(), StringComparison.OrdinalIgnoreCase);
            var json = JsonNode.Parse(text)!;
            var value = json["$Value"]!;
            if (ids[source] == Guid.Parse(entries[2].Id))
            {
                value["UIData"]!["Name"] = name;
                value["UIData"]!["Icon"] = MenuIcons.Handle(ModelKey(ids[source]));
            }
            if (ids[source].ToString() == entries[8].Id)
            {
                // Use the inherited empty model defaults instead of the source furniture's
                // dummies, damage variants and part-specific construction stages.
                value = new JsonObject { ["Guid"] = entries[8].Id, ["Model"] = model };
                json["$Value"] = value;
            }
            if (value["BlockGroups"] is JsonArray groups)
            {
                // Use one new tile only. Keep the inherited group isolated.
                var group = groups.Single(x => x!["Value"]!.GetValue<string>() == entries[6].Id)!;
                value["BlockGroups"] = new JsonArray(group.DeepClone());
                value["Name"] = name;
                value["Description"] = Description(Guid.Parse(entries[2].Id));
            }
            if (value["Subcategories"] != null) value["Name"] = name;
            package.Add(ids[source], new(source, Encoding.UTF8.GetBytes(json.ToJsonString())));
        }
        return package;
    }
}

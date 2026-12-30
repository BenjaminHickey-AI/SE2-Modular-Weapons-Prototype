using ModularShipWeapons.Core.Adapter;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using SE2Core;

namespace ModularShipWeapons.Game;

// Disposable-world experiment. Only transform private MSW prefab records.
// The game owns all contents, permissions and persistence. Never mint or mirror items.
internal static partial class LoaderInventory
{
    private static IEnumerable<ComponentDef> Loaders =>
        ComponentCatalog.Current.All.Where(c => c.Loader != null);

    internal static bool IsLoader(Guid? id) => id.HasValue &&
        ComponentCatalog.Current.ById.GetValueOrDefault(id.Value)?.Loader != null;

    // PowerShell cannot read Span<Guid> directly. Expose resolved keys for the offline dependency check.
    internal static Guid[] ResolvedKeys(Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder builder)
        => builder.Components.Keys.ToArray();

    internal static bool NativePanel => Flags.NativePanel;

    internal static void Apply(string directory, Dictionary<Guid,BlockRecipe.Item> package)
    {
        bool inventory = Loaders.Any(c => package.ContainsKey(c.Identity.Id)) && Flags.LoaderInventory;
        if (NativePanel)
        {
            int count = PreparePanel(directory, package, inventory);
            Log.Write($"MSW functional prefabs prepared for native Control Panel, blocks={count}, Loader100 inventory={inventory}.");
        }
        else if (inventory)
        {
            Prepare(directory, package);
            Log.Write("MSW experimental autoloader inventory prefab prepared. Native access pending verification.");
        }
    }

    internal static void Prepare(string directory, Dictionary<Guid,BlockRecipe.Item> package)
    {
        foreach (var loader in Loaders)
            if (package.ContainsKey(loader.Identity.Id))
                Transform(directory,package,loader.Identity.DefinitionSlots.ToArray(),true,false);
    }

    internal static int PreparePanel(string directory, Dictionary<Guid,BlockRecipe.Item> package,bool inventory)
    {
        int count=0;
        foreach(var id in ModuleCatalog.RegistrationIds)
        {
            if(!package.ContainsKey(id)) continue;
            Transform(directory,package,BlockRecipe.Slots(id),inventory && IsLoader(id),true);
            count++;
        }
        return count;
    }

    private static void Transform(string directory, Dictionary<Guid,BlockRecipe.Item> package,
        Guid[] slots,bool withInventory,bool setName)
    {
        JsonNode Read(string filename, string hash)
        {
            var data = File.ReadAllBytes(Path.Combine(directory, "..", "GameData", "Vanilla", "Content", filename+".def"));
            if (Convert.ToHexString(SHA256.HashData(data)) != hash)
                throw new InvalidDataException($"Unverified functional block source {filename}");
            return JsonNode.Parse(System.Text.Encoding.UTF8.GetString(data).TrimStart('\uFEFF'))!;
        }

        var docs = Enumerable.Range(0,5).Select(i=>JsonNode.Parse(package[slots[i]].Bytes)!).ToArray();
        var original = docs[2]["$Value"]!;
        var cube = Read("Blocks/Crate/100/Crate100_CargoContainersFunctionalBlockDefinition",
            "68CCE4C76E50B28A44A6813DC2F6A42804A2A61237A592F75DB30D160C145B49");
        var value = cube["$Value"]!;
        var template = Guid.Parse(value["Guid"]!.GetValue<string>());
        foreach (var key in new[]{"Guid","UIData","BlockKind","PlacerDefinition","Recipe","PCU"})
            if (original[key] != null) value[key] = original[key]!.DeepClone();
        docs[2] = cube;

        const string cargo = "Templates/Blocks/Breakable/CargoContainers_";
        var server = Read(cargo+"Server", "A8DEFE79B8826B1896D272F9FD1CED4C3F671CA699F7A4D56E405B2D9401713A");
        var serverComponents = Read(cargo+"ServerComposition", "78D6B4183392931620F66F67D8FB2CDD6A772DEA6DF85B258B85A5632A7259ED");
        var inventory = Read("Blocks/Crate/100/Crate100_Client_InventoryDefinition","28CF53E41EA9B19BBAACF1DE66D9B5EC136FF1D1ED0330405F0A90C305A4E8C3");
        // Use the native auto-generated subgraph and cargo slots on both peers.
        // The private model definition owns the dummy. Never mutate the bed asset.
        var clientCargo = withInventory ? Read(cargo+"Client",
            "C818C0BA3DC5CF5709783F775B7ED576CFF3282ECF6D347D93F81EEEC93E57EB") : null;
        var clientComponents = withInventory ? Read(cargo+"ClientComposition",
            "653FE7F1996CA7FB1D340DD3D7A7438ECA581E95FDA265F3143DB506095716EA") : null;
        if (withInventory)
        {
            var port = ComponentCatalog.Current.ById[slots[2]].Loader!.Cargo;
            var model = JsonNode.Parse(package[slots[8]].Bytes)!;
            var pipe = Read("Blocks/Conveyors/ConveyorStraight/50/ConveyorStraight50_BlockModelDefinition",
                "5B8354047090624648CD46DFB0A8FB5B89FA348379218222085C41B5A66CD2B6");
            var dummies = pipe["$Value"]!["Dummies"]!;
            var row = dummies["Changed"]![0]!.DeepClone();
            var dummy = row["Value"]!;
            dummy["Name"] = "MSW_Loader_Rear";
            dummy.AsObject().Remove("SupportingFracture"); dummy.AsObject().Remove("HighlightSection");
            // Logical +Z is native +X. Body [-3..4,0..3,-1..2] in 25 cm cells.
            // Keep the 5 cm deep detection volume flush to the face at x=1.125.
            var transform = dummy["Transform"]!;
            transform["Transform"]!["Position"] = new JsonObject { ["X"]=port.Position.X, ["Y"]=port.Position.Y, ["Z"]=port.Position.Z };
            var q = port.Orientation;
            transform["Transform"]!["Orientation"] = new JsonObject { ["X"]=q.X, ["Y"]=q.Y, ["Z"]=q.Z, ["W"]=q.W };
            transform["EulerHint"]!["Y"] = -90;
            model["$Value"]!["Dummies"] = new JsonObject {
                ["$DeltaEncoded"]=true, ["Keys"]=new JsonArray(port.DummyKey.ToString("D")),
                ["Changed"]=new JsonArray(row), ["Removed"]=new JsonArray()
            };
            package[slots[8]] = new(package[slots[8]].Template, JsonSerializer.SerializeToUtf8Bytes(model));
        }
        foreach (var side in new[]{0,3})
        {
            bool client = side == 0;
            var functional = client ?
                Read("Templates/BaseFunctionalBlockBreakable _Client","E9F12519CFA0C54B1E3C24CA117F73A47AB2762C7F6799152B6EFFAE7926C930") :
                Read("Templates/BaseFunctionalBlockBreakable _Server","65A074435D0E55CF8DACFA093FB57314E111E8BB52B45241D725AD341BB05FA3");
            docs[side]["$Bundles"]!["Game2"] = functional["$Bundles"]!["Game2"]!.DeepClone();
            var components = docs[side+1]["$Value"]!["Components"]!;
            var entity = docs[side]["$Value"]!["_entity"]!;
            var builders = entity["ObjectBuilders"] ??= new JsonObject {
                ["$DeltaEncoded"]=true, ["Keys"]=components["Keys"]!.DeepClone(),
                ["Changed"]=new JsonArray(), ["Removed"]=new JsonArray()
            };
            // Replace both matching keys as a pair. Keep non-fracturing model/renderer and placement.
            var block = components["Changed"]!.AsArray().Single(x=>x!["Value"]!["Definition"]?.ToString()==slots[2].ToString())!;
            var idx = block["Index"]!.GetValue<int>();
            var oldKey = components["Keys"]![idx]!.ToString();
            var native = functional["$Value"]!["_entity"]!["ObjectBuilders"]!;
            var replacement = native["Changed"]!.AsArray().Single(x=>x!["Value"]?["$Type"]?.ToString().EndsWith(".FunctionalBlockObjectBuilder")==true)!;
            var newKey = native["Keys"]![replacement["Index"]!.GetValue<int>()]!.ToString();
            foreach(var delta in new[]{components,builders})
            {
                if(delta["Keys"]![idx]!.ToString()!=oldKey) throw new InvalidDataException("Functional prefab slot mismatch");
                delta["Removed"]!.AsArray().Add(oldKey);
                delta["Keys"]![idx]=newKey;
            }
            block["Kind"]="Insert";
            block["Value"]!["Type"]="Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.FunctionalBlockComponent";
            var inserted = replacement.DeepClone();
            inserted["Index"]=idx;
            if(setName) inserted["Value"]!["DisplayName"]!["RawText"]=original["UIData"]!["Name"]!.GetValue<string>();
            builders["Changed"]!.AsArray().Add(inserted);
            // Inherited tags point at the removed structural key. Override just
            // those bindings, retaining the renderer and all other inherited tags.
            var bindings = new JsonArray();
            docs[side+1]["$Value"]!["TagSlots"] = new JsonObject {
                ["$DeltaEncoded"]=true, ["RemovedKeys"]=new JsonArray(), ["ModifiedKeys"]=bindings
            };
            foreach(var tag in new[]{"GridBlockComponent","MaxHealthComponent","IBoundsProvider"})
                bindings.Add(new JsonObject { ["$Key"]=tag, ["$Value"]=newKey });
            if (client && !withInventory) continue;
            foreach (var slot in client ? new[]{8} : withInventory ? new[]{5,6,7} : new[]{5})
            {
                var peer = client ? clientComponents! : serverComponents;
                var source=peer["$Value"]!["Components"]!;
                var ob=(client ? clientCargo! : server)["$Value"]!["_entity"]!["ObjectBuilders"]!;
                int target=components["Keys"]!.AsArray().Count;
                void Append(JsonNode from, JsonNode to)
                {
                    var node=from["Changed"]!.AsArray().Single(x=>x!["Index"]!.GetValue<int>()==slot)!.DeepClone();
                    node["Index"]=target;
                    if (slot==6 && to==components) node["Value"]!["Definition"]=inventory["$Value"]!["Guid"]!.DeepClone();
                    to["Keys"]!.AsArray().Add(from["Keys"]![slot]!.DeepClone());
                    to["Changed"]!.AsArray().Add(node);
                }
                var sourceKey=source["Keys"]![slot]!.ToString();
                var binding=peer["$Value"]!["TagSlots"]!["ModifiedKeys"]!.AsArray()
                    .Single(t=>t!["$Value"]!.ToString()==sourceKey)!;
                bindings.Add(binding.DeepClone());
                Append(source,components);
                Append(ob,builders);
            }
        }
        for(int i=0;i<5;i++)
            package[slots[i]] = new(i==2 ? template : package[slots[i]].Template, JsonSerializer.SerializeToUtf8Bytes(docs[i]));
    }
}

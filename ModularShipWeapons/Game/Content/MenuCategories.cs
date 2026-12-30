using Keen.Game2.Simulation.StreamedUI.Categories;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Keen.Game2.Client.UI.TerminalScreen.GScreen.LeftPanel;
using Keen.VRage.Core.Render;
using Keen.VRage.Library.Utils;
using Keen.VRage.UI.AvaloniaInterface.Bitmaps;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static class MenuCategories
{
    // Stable definitions, even when a feature flag changes which sections are present.
    private static readonly string[] Labels = ["MSW", "Weapons", "Weapon Spines", "Ammunition Systems", "Cooling", "Upgrades"];
    private static Guid Id(int index) => new($"73096dca-67f8-40b4-9f69-29e61e600ba{index}");

    internal static void Append(string gameDir, Dictionary<Guid, BlockRecipe.Item> package)
    {
        if (!package.ContainsKey(BlockRecipe.Spine)) return;

        var root = Path.Combine(gameDir, "..", "GameData", "Vanilla", "Content", "UI", "Screens", "GScreen");
        var category = Template("DecorCategory.def", "9142F399D2A8CB123B1D919FA4A306E1469A1102D81760B20CE34A9651E4DDF3");
        var section = Template("Decor/InteriorSubcategoryDefinition.def", "615E4C2D8ACD2B4A97BF6CA26F5B8AECD3EE6BCD06DF2FA7542410ED27C73AB9");
        Add(category, 0);
        Assign(BlockRecipe.Spine, (int)ComponentCatalog.Current.ById[BlockRecipe.Spine].View.Section);
        foreach (var module in ModuleCatalog.ById.Values)
        {
            if (!package.ContainsKey(module.Id)) continue;
            Assign(module.Id, (int)ComponentCatalog.Current.ById[module.Id].View.Section);
        }

        JsonNode Template(string file, string checksum)
        {
            var bytes = File.ReadAllBytes(Path.Combine(root, file));
            if (Convert.ToHexString(SHA256.HashData(bytes)) != checksum)
                throw new InvalidDataException($"Recheck installed version: {file}");
            return JsonNode.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'))!;
        }

        void Add(JsonNode template, int index)
        {
            var doc = template.DeepClone();
            var value = doc["$Value"]!;
            var source = Guid.Parse(value["Guid"]!.GetValue<string>());
            value["Guid"] = Id(index).ToString();
            value["Order"] = index == 0 ? 100 : index;
            value["Name"] = $"MSW.Menu.{index}.Name";
            value["Tooltip"] = $"MSW.Menu.{index}.Tooltip";
            if (index != 0) Link(value, "Categories", Id(0));
            package.Add(Id(index), new(source, JsonSerializer.SerializeToUtf8Bytes(doc)));
        }

        void Assign(Guid cube, int index)
        {
            var group = BlockRecipe.Slots(cube)[6];
            var item = package[group];
            var doc = JsonNode.Parse(item.Bytes)!;
            var value = doc["$Value"]!;
            if (!package.ContainsKey(Id(index))) Add(section, index);
            Link(value, "Subcategories", Id(index));
            package[group] = item with { Bytes = JsonSerializer.SerializeToUtf8Bytes(doc) };
        }
    }

    private static void Link(JsonNode value, string member, Guid parent)
    {
        var link = value[member]![0]!.DeepClone();
        link["Value"] = parent.ToString();
        value[member] = new JsonArray(link);
    }

    internal static IEnumerable<Guid> ActiveIds(Dictionary<Guid, BlockRecipe.Item> package) =>
        Enumerable.Range(0, Labels.Length).Select(Id).Where(package.ContainsKey);

    internal static void Localize(Dictionary<Guid, BlockRecipe.Item> package, Dictionary<string, string> texts)
    {
        for (var i = 0; i < Labels.Length; i++)
        {
            if (!package.ContainsKey(Id(i))) continue;
            texts.Add($"MSW.Menu.{i}.Name", Labels[i]);
            texts.Add($"MSW.Menu.{i}.Tooltip", i == 0 ? "Modular Ship Weapons" : "MSW " + Labels[i]);
        }
    }
}

// Retail category definitions have no icon member. Keep the native template for
// every row, decorating only our own label. No pinned panels or static UI state.
internal static class MenuCategoryIcon
{
    public static void Declare()
    {
        if (!Feature.Offline && !ContentRegistration.SpineRequested) return;
        Feature.Define("MSW construction category icon", f =>
            f.Postfix(typeof(CategoriesPanel), ".ctor", typeof(MenuCategoryIcon), nameof(Decorate), args: []));
    }

    private static void Decorate(CategoriesPanel __instance)
    {
        if (!MenuIcons.CategoryReady) return;
        var lists = __instance.GetLogicalDescendants().OfType<ListBox>().Take(2).ToArray();
        if (lists.Length != 1 || lists[0].ItemTemplate is not { } native || native is IconTemplate)
        {
            Log.Write("MSW category uses text only. Unexpected category list layout.");
            return;
        }
        lists[0].ItemTemplate = new IconTemplate(native);
    }

    private sealed class IconTemplate(IDataTemplate native) : IDataTemplate
    {
        public bool Match(object? data) => native.Match(data);

        public Control? Build(object? data)
        {
            var row = native.Build(data);
            if (row == null || data is not CategoryModel category ||
                !category.Name.TextId.Equals(StringId.Get("MSW.Menu.0.Name"))) return row;
            try
            {
                var icon = new ResourceHandle<GUIAsset>(MenuIcons.Id("Category"));
                if (MarkupImageConvert.Convert(icon) is not Avalonia.Media.IImage source) return row;
                var image = new Image
                {
                    Source = source, Width = 28, Height = 28, IsHitTestVisible = false,
                    Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(image, Dock.Left);
                return new DockPanel { Children = { image, row } };
            }
            catch (Exception ex)
            {
                Log.Write($"MSW category uses text only. {ex.Message}");
                return row;
            }
        }
    }
}

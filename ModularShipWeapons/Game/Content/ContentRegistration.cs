using ModularShipWeapons.Core.Adapter;
using Keen.VRage.Core.EngineComponents;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Serialization;
using Keen.VRage.Library.Localization;
using Keen.VRage.Library.Utils;
using SE2Core;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Index = Keen.VRage.Library.Collections.Readers.DictionaryReader<System.Guid, Keen.VRage.Library.Definitions.DefinitionLoadingData>;
using IndexTask = Keen.VRage.Library.Threading.Task<Keen.VRage.Library.Collections.Readers.DictionaryReader<System.Guid, Keen.VRage.Library.Definitions.DefinitionLoadingData>>;

namespace ModularShipWeapons.Game;

// Experimental, single-player development only. Never write into an existing set.
internal static partial class ContentRegistration
{
    private static Dictionary<Guid, BlockRecipe.Item>? package;
    internal static bool SpineRequested => Flags.Spine;
    internal static bool ModulesRequested => Flags.Modules;
    internal static bool TurretRequested => Flags.Turret;

    internal static string CheckRegistration()
    {
        if (package == null) return "";
        var manager = Singleton<DefinitionManager>.Instance;
        var status = "";
        foreach(var id in AmmoDefinition.Ids.Where(package.ContainsKey))
            status+=$"{AmmoDefinition.Names[Array.IndexOf(AmmoDefinition.Ids,id)]} registered={manager.TryGetDefinition(id,out Definition? item) && item is Keen.Game2.Simulation.WorldObjects.Items.ItemDefinition {IsDivisible:true}} ";
        if (!package.ContainsKey(BlockRecipe.Spine)) return status;
        var sections = MenuCategories.ActiveIds(package).ToArray();
        var registered = sections.Count(id => manager.TryGetDefinition(id, out Definition? entry) && entry != null);
        status += $"MSW menu registered={registered}/{sections.Length} ";
        foreach (var m in ModuleCatalog.ById.Values.Where(m => package.ContainsKey(m.Id)))
                status += manager.TryGetDefinition(m.Id, out Definition? d) && d is CubeBlockDefinition foundBlock
                    ? $"{m.Part.Key} registered=True bounds={foundBlock.BoundingBox} "
                    : $"{m.Part.Key} registered=False ";
        if (manager.TryGetDefinition(BlockRecipe.Spine, out Definition? spine) && spine is CubeBlockDefinition cube)
            return status + $"{BlockRecipe.PrimaryKey} registered=True id={cube.Guid} bounds={cube.BoundingBox} groups={cube.OccupiedGridCellsGroups.Length}. ";
        return status + BlockRecipe.PrimaryKey + " registered=False. ";
    }

    public static void Declare()
    {
        if (!Feature.Offline)
        {
            if (!SpineRequested) return;
            var game = typeof(ProjectBasedDefinitionSetManagerComponent).Assembly;
            if (game.GetName().Version?.ToString() != "4.1.1.97")
            {
                Log.Write("MSW_Content skipped: unverified game version.");
                return;
            }
            var directory = Path.GetDirectoryName(game.Location)!;
            if(TurretRequested)WeaponMaterials.FindComputerMaterials(directory);
            package = TurretRequested ? BlockRecipe.BuildTurret(directory) : ModulesRequested ? BlockRecipe.BuildModules(directory) : BlockRecipe.BuildWithSpine(directory);
            if (TurretRequested && Flags.Ammo)
                AmmoDefinition.Append(directory,package);
            LoaderInventory.Apply(directory,package);
            MenuCategories.Append(directory, package);
            DefinitionTexts.Prepare(package);
            Log.Write("MSW_Content prepared in memory. Awaiting World locator.");
        }
        Feature.Define("MSW content registration", f =>
        {
            f.Postfix(typeof(LocalizationPackage), nameof(LocalizationPackage.LoadBaseCultureAssets),
                typeof(DefinitionTexts), nameof(DefinitionTexts.LoadBase), args: []);
            f.Postfix(typeof(LocalizationPackage), nameof(LocalizationPackage.LoadCulture),
                typeof(DefinitionTexts), nameof(DefinitionTexts.LoadLocalized), args: [typeof(StringId)]);
            f.Postfix(typeof(ProjectBasedDefinitionSetManagerComponent),
                "GetDefinitionLocator", typeof(ContentRegistration), nameof(Extend), args: [typeof(string)]);
        });
    }

    private static void Extend(string setName, ref IDefinitionObjectBuilderLocator __result)
    {
        if (package == null || setName != "World" || __result == null || __result is Locator) return;
        MenuIcons.Register();
        __result = new Locator(__result, MuzzleContent.Register(SteamContent.Register(package)));
        Log.Write("MSW_Content observed World locator.");
    }

    private sealed class Locator(IDefinitionObjectBuilderLocator original,
        Dictionary<Guid, BlockRecipe.Item> content) : IDefinitionObjectBuilderLocator
    {
        private IDefinitionLoader? loader;
        private volatile bool included;

        public void BeforeLoading(IDefinitionLoader value)
        {
            loader = value;
            original.BeforeLoading(value);
        }

        public async IndexTask GetDefinitionsAsync()
        {
            var vanilla = await original.GetDefinitionsAsync();
            // Optional visual definitions must not prevent the block catalog loading.
            if(content.ContainsKey(MuzzleContent.Definitions[0]))
            {
                foreach(var key in MuzzleContent.Definitions)
                {
                    var template=content[key].Template;
                    if(!vanilla.ContainsKey(key) && vanilla.ContainsKey(template) &&
                        !vanilla[template].HasPartials && !vanilla[template].IsPartial &&
                        vanilla[template].Flags==DefinitionFlags.None)continue;
                    content=new Dictionary<Guid,BlockRecipe.Item>(content);
                    foreach(var id in MuzzleContent.Definitions)content.Remove(id);
                    MuzzleContent.Ready=false;
                    Log.Write("MSW optional muzzle definitions unavailable");
                    break;
                }
            }
            if(content.ContainsKey(SteamContent.Effect))
            {
                foreach(var key in SteamContent.Definitions)
                {
                    var template=content[key].Template;
                    if(!vanilla.ContainsKey(key) && vanilla.ContainsKey(template) &&
                        !vanilla[template].HasPartials && !vanilla[template].IsPartial &&
                        vanilla[template].Flags==DefinitionFlags.None)continue;
                    content=new Dictionary<Guid,BlockRecipe.Item>(content);
                    foreach(var id in SteamContent.Definitions)content.Remove(id);
                    SteamContent.Ready=false;
                    Log.Write("MSW optional steam definitions unavailable, using native gas");
                    break;
                }
            }
            if (content.Any(p => vanilla.ContainsKey(p.Key) || !vanilla.ContainsKey(p.Value.Template) || vanilla[p.Value.Template].HasPartials || vanilla[p.Value.Template].Flags != DefinitionFlags.None))
            {
                Log.Write("MSW_Content skipped: missing World templates or duplicate ID.");
                return vanilla;
            }
            var combined = new Dictionary<Guid, DefinitionLoadingData>(vanilla.Count + content.Count);
            foreach (var pair in vanilla) combined.Add(pair.Key, pair.Value);
            // HasPartials describes children. IsPartial describes this row's own inheritance.
            // Copy leaves contain deltas, so preserve both sides of the loading graph.
            foreach (var (id, item) in content)
            {
                var leaf = vanilla[item.Template];
                if (leaf.IsPartial)
                {
                    if (leaf.PartialKind != PartialDefinitionKind.Copy ||
                        !vanilla.ContainsKey(leaf.BaseGuid) ||
                        !vanilla[leaf.BaseGuid].PartialDefinitions.Contains(item.Template))
                    {
                        Log.Write("MSW_Content skipped: unexpected template inheritance.");
                        return vanilla;
                    }

                    // Only the wrapper's private index gains a reverse edge.
                    var parent = combined[leaf.BaseGuid];
                    combined[leaf.BaseGuid] = new DefinitionLoadingData(parent.Guid, parent.Type,
                        parent.PriorityOverrides, parent.PartialDefinitions.Add(id),
                        parent.PartialKind, parent.BaseGuid, parent.Flags);
                }
                combined.Add(id, new DefinitionLoadingData(id, leaf.Type, leaf.PartialKind, leaf.BaseGuid, leaf.Flags));
            }
            included = true;
            Log.Write($"MSW_Content offered {content.Count} entries. Registration not yet confirmed.");
            return combined;
        }

        public SerializationContext GetDefinitionContext(Guid id)
        {
            if (!included || !content.TryGetValue(id, out var item)) return original.GetDefinitionContext(id);
            ServiceLocatorContext.Builder services = default;
            loader!.ConfigureServices(id, ref services);
            return new SerializationContext(new MemoryStream(item.Bytes, false), GetDebugName(id), services);
        }

        public string GetDebugName(Guid id) => included && content.ContainsKey(id)
            ? $"MSW_Content/{id:D}.def" : original.GetDebugName(id);

        public bool TryGetInstance(Guid id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Definition? instance)
        {
            if (!included || !content.ContainsKey(id)) return original.TryGetInstance(id, out instance);
            instance = null!;
            return false;
        }
    }
}

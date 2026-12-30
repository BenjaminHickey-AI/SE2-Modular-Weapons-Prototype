using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using Xunit;

public class ContentBoundaryTests
{
    [Fact]
    public void ReadersDoNotIdentifyPartsByLiteral()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../.."));
        var forbidden = ComponentCatalog.Current.All
            .Where(c => c.Part.Type != Kind.Passive)
            .SelectMany(c => new[]{c.Identity.Key, c.Identity.AssetKey, c.Identity.Id.ToString(),
                c.View.MeshResource, c.View.Name})
            .Select(value => "\""+value+"\"").Distinct().ToArray();
        foreach (var project in new[]{"MSW.Core","ModularShipWeapons/Game"})
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root,project),"*.cs",SearchOption.AllDirectories))
        {
            var path = Path.GetRelativePath(root,file).Replace('\\','/');
            if (path.Contains("/obj/") || path.Contains("/bin/") ||
                path.StartsWith("MSW.Core/Catalog/Content/") || path=="MSW.Core/Catalog/CompoundGeometry.cs" ||
                path=="ModularShipWeapons/Game/Content/BlockRecipe.cs") continue;
            var source = File.ReadAllText(file);
            foreach (var value in forbidden)
                Assert.False(source.Contains(value,StringComparison.OrdinalIgnoreCase),path+" uses "+value);
        }
    }
}

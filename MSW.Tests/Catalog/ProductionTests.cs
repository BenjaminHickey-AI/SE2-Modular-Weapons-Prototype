using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;

public class ProductionTests
{
    // This synthetic ID never goes into a deployment or authoring file.
    private static readonly Guid Id = Guid.NewGuid();
    private static string Json(Guid id) => $"{{\"{ProductionCatalog.Spine}\":\"{id}\"}}";
    private static Observation Spine => new("grid", "one", Id, X, Y, Z, CompoundGeometry.Boxes[ProductionCatalog.Spine], true);

    [Fact]
    public void AllOrientationsPreserveVolumeAndSixFaces()
    {
        var def = ProductionCatalog.Bind(Json(Id))[Id];
        Assert.Equal(48, def.Cells.Length);
        Assert.Equal(6, def.Ports.Length);
        Assert.Equal(24, Rotation.All.Count());
        foreach (var r in Rotation.All)
        {
            var zero = new Cell(-2, 5, -10);
            var item = Spine with
            {
                Right = r.Apply(X),
                Up = r.Apply(Y),
                Rear = r.Apply(Z),
                Groups = [..Spine.Groups.Select(b=>Bounds.Of(b.Expand(64).Select(c=>r.Apply(c)+zero)))]
            };
            var p = item.Convert(def);
            Assert.Equal(zero, p.At);
            var ports = def.Ports.Select(p.WorldPort).ToDictionary(x => x.Normal, x => x.Role);
            Assert.Equal(Role.MainIn, ports[r.Apply(Y)]);
            Assert.Equal(Role.MainOut, ports[r.Apply(-Y)]);
            foreach (var n in new[] { X, -X, Z, -Z }) Assert.Equal(Role.PrimarySide, ports[r.Apply(n)]);
        }
    }

    [Fact]
    public void CoexistWithoutImplicitSizeConversion()
    {
        var mixed = ProductionCatalog.Bind(Json(Id)).AddRange(VanillaFixture.Parts);
        var small = VanillaFixture.Parts.Single(p => p.Value.Key == "P");
        var report = new SnapshotAdapter(mixed).Apply("grid", [Spine,Spine with {Id="two",Definition=small.Key,
            Groups=[new(new(4,0,0),new(5,1,1))]}]);
        Assert.Equal(2, report.Parts.Length);
        Assert.Empty(report.Roots);
        Assert.Equal(8, small.Value.Cells.Length);
        Assert.Throws<ArgumentException>(() => Spine.Convert(small.Value));
        Assert.Throws<ArgumentException>(() => (Spine with { Groups = [new(default, new(1, 1, 1))] }).Convert(mixed[Id]));
        foreach (var a in mixed[Id].Ports)
            foreach (var b in VanillaFixture.Parts.Values.SelectMany(d => d.Ports))
                Assert.False(a.Accepts(b) || b.Accepts(a));
    }

    [Fact]
    public void RejectNamesCollisionsAndPlaceholders()
    {
        foreach (var json in new[]{Json(Guid.Empty),Json(VanillaFixture.Parts.Keys.First()),
            Json(Id).Replace(ProductionCatalog.Spine,"Primary Weapon Spine"),"{}",
            Json(Id).Replace(Id.ToString(),"pending"),Json(Id)[..^1]+","+Json(Id)[1..]})
            Assert.Throws<ArgumentException>(() => ProductionCatalog.Bind(json));
    }

    [Fact]
    public void DefinitionSurvivesInstanceChangeAndRemoval()
    {
        var adapter = new SnapshotAdapter(ProductionCatalog.Bind(Json(Id)));
        Assert.Empty(adapter.Apply("grid", [Spine with { Definition = Guid.NewGuid() }]).Parts);
        Assert.Equal(ProductionCatalog.Spine, Assert.Single(adapter.Apply("grid", [Spine]).Parts).Key);
        Assert.Equal("one", Assert.Single(adapter.Apply("grid", []).Removed));
        var restored = adapter.Apply("new", [Spine with { Grid = "new", Id = "copy" }]);
        Assert.Equal(ProductionCatalog.Spine, Assert.Single(restored.Parts).Key);
    }
}

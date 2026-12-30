using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;

public class PrototypeContentTests
{
    [Fact]
    public void OnlyPassivePartsCanOmitSockets()
    {
        var part = PassiveBlock.Create("Fixture_Passive");
        part.Validate();
        Assert.Empty(part.Ports);
        Assert.Throws<ArgumentException>(() => (part with { Type = Kind.Primary }).Validate());
    }

    [Fact]
    public void DistinctBlockDoesNotImpersonateVanillaSpine()
    {
        var guid = Guid.NewGuid();
        var map = VanillaFixture.Parts.Add(guid, PassiveBlock.Create("Fixture_Passive"));
        var head = map.Single(pair => pair.Value.Key == "H").Key;
        var adapter = new SnapshotAdapter(map);
        var test = new Observation("grid", "1", guid, X, Y, Z, [new(default, new(1, 1, 1))], true);
        var h = test with { Id = "2", Definition = head, Groups = [new(new(0, 0, -2), new(1, 1, -1))] };
        var report = adapter.Apply("grid", [test, h]);
        Assert.Equal("Fixture_Passive", report.Parts[0].Key);
        Assert.Empty(Assert.Single(report.Roots).Edges);
        Assert.Equal("1", Assert.Single(adapter.Apply("grid", [h]).Removed));
        var restored = adapter.Apply("new", [test with { Grid = "new", Id = "3" }]);
        Assert.Equal("Fixture_Passive", Assert.Single(restored.Parts).Key);
        Assert.Empty(restored.Roots);
    }
}

using System.Collections.Immutable;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;
using Xunit;

public class T100NetworkTests
{
    private static readonly Module T = ModuleCatalog.Turret;
    private static readonly Guid Primary = new("934e2bbc-529f-4429-a469-206936d764d1");

    [Fact]
    public void RealRootTracksMachineryAndRemovalAtAllRotations()
    {
        var catalog = ModuleCatalog.ById.ToDictionary(m => m.Key, m => m.Value.Part);
        catalog.Add(Primary, ProductionCatalog.Primary);
        Assert.Equal(128, T.Part.Cells.Length);
        Assert.Equal(Kind.Head, T.Part.Type);
        Assert.Equal(100, T.Part.GaugeClass);
        foreach (var r in Rotation.All)
        {
            var adapter = new SnapshotAdapter(catalog);
            Observation At(string id, Guid def, Cell at)
            {
                if (id=="Loader100")
                    return new("g",id,def,r.Apply(Y),r.Apply(-X),r.Apply(Z),
                        [..CompoundGeometry.Boxes[id].Select(b=>Bounds.Of(b.Expand(128).Select(c=>r.Apply(at+new Rotation(Y,-X,Z).Apply(c)))))],true);
                var groups = CompoundGeometry.Boxes.GetValueOrDefault(catalog[def].Model,[Bounds.Of(catalog[def].Cells)]);
                return new("g", id, def, r.Apply(X), r.Apply(Y), r.Apply(Z), [..groups.Select(b=>Bounds.Of(b.Expand(128).Select(c=>r.Apply(at+c))))], true);
            }
            Observation Unit(string model, Cell at) => At(model, ModuleCatalog.ByKey["MSW_" + model].Id, at);
            Observation[] all = [
                At("root", T.Id, new(-2,4,-2)), At("primary", Primary, default),
                Unit("SecondarySpine", new(4,0,0)), Unit("Loader100", new(7,0,3)),
                Unit("MagazineDeep", new(5,-4,4)), Unit("Pump", new(0,0,3))];
            var graph = Assert.Single(adapter.Apply("g", all).Roots);
            Assert.True(graph.Safe);
            Assert.Equal(6, graph.Active.Length);
            Assert.Equal(5, graph.Edges.Length);
            Assert.Equal("MagazineDeep", Assert.Single(graph.Feeds["Loader100"]));
            Assert.Equal("Pump", Assert.Single(graph.Coolers));
            Assert.Equal(0, adapter.Apply("g", all).Rebuilt);
            Assert.Single(Assert.Single(adapter.Apply("g", all.Where(p => p.Id != "primary")).Roots).Active);
            Assert.Empty(adapter.Apply("g", all.Skip(1)).Roots);
        }
    }

    [Fact]
    public void FourUpgradePatchesAreIndependentOfCentralSpine()
    {
        var upgrade = new PartDef("test", Kind.Upgrade, [..new Bounds(default,new(1,1,1)).Expand(8)],
            [new("plug",new(0,1,0),Y,Role.UpgradeIn,"msw.ring.50")], null,"test",ImmutableDictionary<string,double>.Empty);
        var network = new Network([T.Part, upgrade, ProductionCatalog.Primary]);
        network.Put(new("g","turret",T.Part.Key,default));
        network.Put(new("g","primary",ProductionCatalog.Spine,new(2,-4,2)));
        Cell[] starts = [new(0,-2,3), new(6,-2,3), new(3,-2,0), new(3,-2,6)];
        for(int i=0; i<4; i++) network.Put(new("g","u"+i,upgrade.Key,starts[i]));
        network.Flush();
        var graph = network.Graphs["turret"];
        Assert.True(graph.Safe);
        Assert.Equal(4,graph.Upgrades.Length);
        Assert.Single(graph.Primary);
        Assert.Equal(5,graph.Edges.Length);
        network.Remove("u0");
        network.Flush();
        Assert.Equal(3,network.Graphs["turret"].Upgrades.Length);
    }
}

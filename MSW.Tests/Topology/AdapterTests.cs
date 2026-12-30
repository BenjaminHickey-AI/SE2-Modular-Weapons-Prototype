using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;

public class AdapterTests
{
    static SnapshotAdapter New() => new(VanillaFixture.Parts);
    static Observation Block(string key, Cell min) =>
        new("g", key, VanillaFixture.Parts.Single(p => p.Value.Key == key).Key, X, Y, Z,
            [new(min, min + new Cell(1, 1, 1))], true);
    static Observation[] Layout() => [
        Block("H",-Z*2),Block("P",default),Block("S",X*2),Block("L",X*2+Z*2),
        Block("M",X*2+Z*4),Block("C",-Y*2)
    ];

    [Fact]
    public void CanonicalEquivalentAndDuplicateEvents()
    {
        var a = New();
        var first = a.Apply("g", Layout().Concat(Layout()));
        Assert.Equal(6, first.Added.Length);
        Assert.Equal(5, Assert.Single(first.Roots).Edges.Length);
        Assert.Empty(first.Disconnected);
        var next = a.Apply("g", Layout().Reverse());
        Assert.Equal(0, next.Rebuilt);
        Assert.Equal(1, next.Total);
        Assert.Same(first.Roots[0], next.Roots[0]);
    }

    [Theory]
    [InlineData("S", "CHP")]
    [InlineData("M", "CHLPS")]
    [InlineData("P", "H")]
    public void RemoveAndRestore(string key, string remaining)
    {
        var a = New();
        var first = a.Apply("g", Layout());
        var cut = a.Apply("g", Layout().Where(o => o.Id != key));
        Assert.Equal(key, Assert.Single(cut.Removed));
        Assert.Equal(remaining, string.Concat(cut.Roots[0].Active));
        Assert.Equal(key, Assert.Single(a.Apply("g", Layout()).Added));
        Assert.Equal(6, first.Roots[0].Active.Length);
    }

    [Fact]
    public void PivotsAndNegativeCells()
    {
        var d = Sample.Definitions.Single(d => d.Key == "flat");
        foreach (var r in Rotation.All)
        {
            Cell at = new(-23, -42, -75);
            var bounds = Bounds.Of(d.Cells.Select(c => r.Apply(c) + at));
            var o = Block("M", default) with { Groups = [bounds], Right = r.Apply(X), Up = r.Apply(Y), Rear = r.Apply(Z) };
            var p = o.Convert(d);
            Assert.Equal(at, p.At);
            Assert.Equal(r, p.R);
            Assert.Equal(at + r.Apply(new(5, 0, 1)), p.WorldPort(d.Ports.Single(q => q.Id == "supply")).Cell);
        }
    }

    [Fact]
    public void RotationAndFunctionalState()
    {
        var a = New();
        a.Apply("g", Layout());
        foreach (var turned in new[] { true, false })
        {
            var layout = Layout();
            layout[3] = turned ? layout[3] with { Right = -X, Rear = -Z } : layout[3] with { Functional = false };
            var report = a.Apply("g", layout);
            Assert.Equal("L", Assert.Single(report.Changed));
            Assert.Equal("CHPS", string.Concat(report.Roots[0].Active));
            Assert.Equal(new[] { "L", "M" }, report.Disconnected);
            Assert.NotEmpty(report.Roots[0].Issues);
        }
    }

    [Fact]
    public void RejectPartialOrConflictingSnapshotAtomically()
    {
        var a = New();
        var h = Layout()[0];
        a.Apply("g", Layout());
        foreach (var bad in new[]{h with {Right=-X},h with {Grid="other"},h with {Groups=[]},
            h with {Groups=[new(default,default),new(new(1,1,1),new(1,1,1))]},h with {Functional=false}})
            Assert.Throws<ArgumentException>(() => a.Apply("g", Layout().Append(bad)));
        Assert.Equal(0, a.Apply("g", Layout()).Rebuilt);
    }

    [Fact]
    public void NewGridDoesNotInheritOwnership()
    {
        var a = New();
        a.Apply("g", Layout());
        var changed = a.Apply("copy", Layout().Select(p => p with { Grid = "copy" }));
        Assert.Equal(6, changed.Removed.Length);
        Assert.Equal(6, changed.Added.Length);
        Assert.Equal(1, changed.Rebuilt);
        Assert.All(changed.Parts, p => Assert.Equal("copy", p.Grid));
        Assert.Empty(a.Apply("copy", []).Roots);
    }

    [Fact]
    public void AllGridRotationsPreserveG01()
    {
        foreach (var r in Rotation.All)
        {
            var snapshot = Layout().Select(o => o with
            {
                Right = r.Apply(X),
                Up = r.Apply(Y),
                Rear = r.Apply(Z),
                Groups = [Bounds.Of(o.Groups[0].Expand(8).Select(c => r.Apply(c) + new Cell(-9, 6, -14)))]
            });
            var g = Assert.Single(New().Apply("g", snapshot).Roots);
            Assert.Equal(5, g.Edges.Length);
            Assert.True(g.Safe);
        }
    }

    [Fact]
    public void SparseGroupsPreserveHoles()
    {
        var d = VanillaFixture.Parts.Values.Single(p => p.Key == "H") with { Cells = [default, X, Z] };
        var at = new Cell(-14, 3, -9);
        var block = Block("H", at) with { Groups = [new(at, at + X), new(at + Z, at + Z)] };
        Assert.Equal(at, block.Convert(d).At);
        Assert.Throws<ArgumentException>(() => Block("H", at).Convert(d));
    }

    [Fact]
    public void UnmappedScaffoldAndSixtyIdleSnapshots()
    {
        var adapter = New();
        var layout = Layout().Append(Block("C", new(0, 2, 0)) with { Definition = Guid.Empty, Id = "support" }).ToArray();
        var first = adapter.Apply("g", layout);
        Assert.Equal(6, first.Parts.Length);
        for (int i = 0; i < 60; i++)
        {
            var idle = adapter.Apply("g", layout);
            Assert.Equal(0, idle.Rebuilt);
            Assert.Equal(first.Total, idle.Total);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ManualRoofCoordinates(bool quarterTurn)
    {
        var rows = new[]{
            Block("H",new(4,0,2)),Block("P",new(4,0,4)),Block("S",new(6,0,4)),
            Block("L",new(6,0,6)),Block("M",new(6,0,8)),Block("C",new(4,-2,4))
        };
        if (quarterTurn)
            rows = rows.Select(o =>
            {
                var c = o.Groups[0].Min;
                return Block(o.Id, new(c.C, c.B, 8 - c.A)) with { Right = -Z, Rear = X };
            }).ToArray();
        var graph = Assert.Single(New().Apply("g", rows).Roots);
        Assert.Equal("CHLMPS", string.Concat(graph.Active));
        Assert.Equal(5, graph.Edges.Length);
        Assert.Empty(graph.Issues);
    }
}

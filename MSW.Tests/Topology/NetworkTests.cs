using System.Collections.Immutable;
using ModularShipWeapons.Core;
using static ModularShipWeapons.Core.Sample;
using static ModularShipWeapons.Core.Cell;

public class NetworkTests
{
    static Network Load(IEnumerable<PlacedPart> parts, params PartDef[] extra)
    {
        var n = new Network(Definitions.Concat(extra));
        foreach (var p in parts) n.Put(p);
        n.Flush();
        return n;
    }

    static WeaponGraph Resolve(IEnumerable<PlacedPart> parts, params PartDef[] extra)
        => Assert.Single(Load(parts, extra).Graphs.Values);

    [Theory]
    [InlineData(3)]
    [InlineData(71)]
    public void G01(int seed)
    {
        var random = new Random(seed);
        var g = Resolve(Layout.OrderBy(_ => random.Next()));
        Assert.True(g.Safe);
        Assert.Equal(5, g.Edges.Length);
        Assert.Equal("P", Assert.Single(g.Primary));
        Assert.Equal("S", Assert.Single(Assert.Single(g.Branches)));
        Assert.Equal("M", Assert.Single(g.Feeds["L"]));
        Assert.Equal("C", Assert.Single(g.Coolers));
        Assert.Empty(g.Issues);
    }

    [Fact]
    public void G02()
    {
        Assert.Equal(24, Rotation.All.Distinct().Count());
        foreach (var r in Rotation.All)
        {
            var g = Resolve(Layout.Select(p => p with { R = r, At = r.Apply(p.At) + new Cell(-80,-60,-40) }));
            Assert.Equal("CHLMPS", string.Concat(g.Active));
            Assert.Equal(5, g.Edges.Length);
        }
        Assert.Throws<ArgumentException>(() => new Rotation(X,Y,-Z));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void G03(bool reverse)
    {
        var g = Resolve(Layout.Select(p => p.Id != "L" ? p : reverse
            ? p with { R = new(-X,Y,-Z), At = new(6,0,11) } : p with { At = p.At + X }));
        Assert.Equal("CHPS", string.Concat(g.Active));
        Assert.Contains(g.Issues, i => i.Part == "S" && i.Port == "machine");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void G04(bool flat)
    {
        var g = Resolve(Layout.Select(p => flat && p.Id == "M" ? p with { Key="flat", At=new(4,1,12) } : p));
        Assert.Equal("M", Assert.Single(g.Feeds["L"]));
        var supply = g.Supply["M"];
        Assert.True(supply.Faces("A", flat ? new(10,1,13) : new(5,1,16), flat ? -X : -Z));
        Assert.False(supply.Faces("A", flat ? new(5,1,16) : new(10,1,13), flat ? -Z : -X));
    }

    [Fact]
    public void G05()
    {
        var g = Resolve(Layout.Concat(Enumerable.Range(1,20).Select(i =>
            new PlacedPart("A","s"+i,"S",new(4+4*i,0,0)))));
        Assert.Equal(21, Assert.Single(g.Branches).Length);
        var s = Definitions.Single(d => d.Key=="S");
        foreach (var role in new[]{Role.BranchStart, Role.BranchContinue})
        {
            var bad = s with { Ports = s.Ports.Select(p => p.Role==Role.BranchContinue
                ? p with { Role=role, Cell=new(1,3,1), Normal=Y } : p).ToImmutableArray() };
            Assert.Contains("continue", Assert.Throws<ArgumentException>(() => bad.Validate()).Message);
        }
        var mismatch = Resolve(Layout.Where(p=>p.Id!="M").Append(new("A","bad","slim",new(5,0,12))));
        Assert.Contains(mismatch.Issues,i=>i.Part=="L" && i.Port=="feed");
        Assert.DoesNotContain("bad",mismatch.Active);
    }

    [Fact]
    public void G06()
    {
        var n = Load(Layout);
        var s = Layout.Single(p=>p.Id=="S");
        n.Remove("S");
        Assert.Empty(n.Graphs);
        Assert.Equal(1,n.Flush());
        Assert.Equal("CHP",string.Concat(n.Graphs["H"].Active));
        n.Put(s with { Functional=false });
        n.Put(s);
        Assert.Equal(1,n.Flush());
        Assert.Equal(6,n.Graphs["H"].Active.Length);
        Assert.Equal(0,n.Flush());
        n.Remove("P");
        n.Flush();
        Assert.Single(n.Graphs["H"].Active);
        Assert.Equal(100,n.Graphs["H"].Gauge);
    }

    [Fact]
    public void G07()
    {
        var other = Layout.Select(p=>p with { Grid="B",Id="2"+p.Id });
        var n = Load(Layout.Concat(other));
        Assert.Equal(2,n.Graphs.Count);
        Assert.All(n.Graphs.Values,g=>Assert.True(g.Safe && g.Active.Length==6));
        var unchanged = n.Graphs["2H"];
        n.Put(Layout.First(p=>p.Id=="L") with {Id="duplicate"});
        n.Flush();
        Assert.False(n.Graphs["H"].Safe);
        Assert.Same(unchanged,n.Graphs["2H"]);
        Assert.Contains(n.Graphs["H"].Issues,i=>i.Port=="machine");
    }

    [Fact]
    public void G08()
    {
        var g = Resolve(Layout.Append(new("A","S2","S",new(8,0,0)))
            .Append(new("A","big","large",new(8,0,4))).Append(new("A","m2","M",new(8,0,12))));
        Assert.Contains("big",g.Rejected);
        Assert.DoesNotContain("m2",g.Active);
        Assert.Equal(1,g.Ready(new HashSet<string>{"M","m2"}));
        Assert.Equal(0,g.Ready(new HashSet<string>{"m2"}));
        Assert.Equal(100,g.Gauge);
    }

    [Fact]
    public void G09()
    {
        var g = Resolve(Layout.Where(p=>p.Id!="L" && p.Id!="M")
            .Append(new("A","wrong","drive",new(5,1,4),new(X,-Z,Y)))
            .Append(new("A","right","drive",new(1,-1,-3))));
        Assert.Equal("right",Assert.Single(g.Upgrades));
        Assert.DoesNotContain("wrong",g.Active);
        Assert.False(PortDef.Pair(Role.MachineIn,Role.MachineIn));
    }

    [Fact]
    public void SharedClaimAcrossBatchesDisablesBothAndRecovers()
    {
        var loader=Definitions.Single(d=>d.Key=="L");
        var dual=loader with { Key="dual", Ports=loader.Ports.Add(new("top",new(1,3,0),Y,Role.MachineIn,"machine")) };
        var n=Load(Layout.Select(p=>p.Id=="L"? p with {Key="dual"}:p),dual);
        n.Put(new("A","P2","P",new(4,4,3)));
        n.Flush();
        n.Put(new("A","H2","H",new(4,4,-1)));
        n.Flush();
        Assert.Equal(2,n.Graphs.Count);
        Assert.All(n.Graphs.Values,g=>{
            Assert.False(g.Safe);
            Assert.Equal(0,g.Ready(new HashSet<string>{"M"}));
            Assert.Contains(g.Issues,i=>i.Part=="L"&&i.Reason=="shared ownership");
        });
        n.Remove("H2");
        n.Flush();
        Assert.True(Assert.Single(n.Graphs.Values).Safe);
    }

    [Theory]
    [InlineData("key")]
    [InlineData("family")]
    [InlineData("normal")]
    [InlineData("grid")]
    public void RejectBadFeed(string reason)
    {
        var m=Definitions.Single(d=>d.Key=="M");
        var port=m.Ports[0];
        var alt=m with { Key="bad",Ports=m.Ports.SetItem(0,reason switch{
            "key"=>port with { Key=-Y },
            "family"=>port with { Family="wrong" },
            "normal"=>port with { Normal=Z },
            _=>port })};
        var parts=Layout.Select(p=>p.Id=="M"?p with {Key="bad",Grid=reason=="grid"?"B":"A"}:p);
        if(reason=="normal") Assert.Throws<ArgumentException>(()=>Load(parts,alt));
        else Assert.Empty(Resolve(parts,alt).Feeds["L"]);
    }

    [Fact]
    public void SplitMergeRepairAndReorientation()
    {
        var n=Load(Layout);
        var s=Layout.Single(p=>p.Id=="S");
        foreach(var broken in new[]{s with {Grid="B"},s with {Functional=false},s with {At=new(4,3,3),R=new(X,-Y,-Z)}})
        {
            n.Put(broken);
            Assert.Empty(n.Graphs);
            n.Flush();
            Assert.DoesNotContain("L",n.Graphs["H"].Active);
            n.Put(s);
            n.Flush();
            Assert.Equal(6,n.Graphs["H"].Active.Length);
        }
    }

    [Fact]
    public void RejectDuplicateFace()
    {
        var p=Definitions.Single(d=>d.Key=="P");
        Assert.Throws<ArgumentException>(()=>(p with {Ports=p.Ports.Add(p.Ports[0] with {Id="copy"})}).Validate());
    }

    [Fact]
    public void TwoFacingCoolerInputsDoNotConnect()
    {
        var a=Layout.Single(p=>p.Id=="C");
        var b=a with { Id="other", At=new(0,1,2), R=new(X,-Y,-Z) };
        var port=Definitions.Single(d=>d.Key=="C").Ports.Single();
        var first=a.WorldPort(port);
        var second=b.WorldPort(port);
        Assert.True(new Face(a.Grid,first.Cell,first.Normal).Faces(b.Grid,second.Cell,second.Normal));
        Assert.False(first.Accepts(second));
        Assert.Empty(Load([a,b]).Graphs);
    }

    [Fact]
    public void OverlapAwayFromSocketInvalidatesWholeFootprint()
    {
        var n=Load(Layout);
        n.Put(new("A","overlap","drive",new(7,3,9)));
        Assert.True(n.Pending);
        n.Flush();
        Assert.False(n.Graphs["H"].Safe);
        Assert.Contains(n.Graphs["H"].Issues,i=>i.Part=="L"&&i.Port=="machine");
        n.Remove("overlap");
        n.Flush();
        Assert.True(n.Graphs["H"].Safe);
    }

    [Fact]
    public void RepeatedClaimInsideOneRoot()
    {
        var s=Definitions.Single(d=>d.Key=="S");
        var l=Definitions.Single(d=>d.Key=="L");
        var two=s with { Key="two", Ports=s.Ports.Add(new("second",new(2,1,3),Z,Role.MachineOut,"machine")) };
        var dual=l with { Key="dual", Ports=l.Ports.Add(new("second",new(2,1,0),-Z,Role.MachineIn,"machine")) };
        var g=Resolve(Layout.Select(p=>p.Id switch{
            "S"=>p with { Key="two" },"L"=>p with { Key="dual" },_=>p }),two,dual);
        Assert.False(g.Safe);
        Assert.Contains(g.Issues,i=>i.Part=="L"&&i.Port=="second");
        Assert.Single(g.Feeds);
    }

    [Fact]
    public void MainRunAndDisconnectedNeighbor()
    {
        var n=Load(Layout.Append(new("A","P2","P",new(0,0,4))));
        Assert.Equal(new[]{"P","P2"},n.Graphs["H"].Primary.ToArray());
        n.Put(new("A","far","C",new(800,0,0)));
        Assert.Equal(0,n.Flush());
    }
}

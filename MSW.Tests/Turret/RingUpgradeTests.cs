using System.Text.Json;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;
using Xunit;

public class RingUpgradeTests
{
    private static readonly Module Head = ModuleCatalog.Turret;
    private static Network Resolver() => new(ModuleCatalog.ById.Values.Select(m => m.Part)
        .Append(ProductionCatalog.Primary));

    [Fact]
    public void UpgradeIdentitiesAndGeometryAgreeWithSuppliedFiles()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "Modules");
        using var ports = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "ports.json")));
        var ring = ports.RootElement.EnumerateArray().Where(p => p.GetProperty("ports")[0]
            .GetProperty("role").GetString() == "RingIn").ToArray();
        Assert.Equal(7, ring.Length);
        Assert.Equal(ring.Length + 1, ModuleCatalog.Upgrades.Length);
        foreach (var row in ring)
        {
            string stem = row.GetProperty("name").GetString()!;
            var module = Assert.Single(ModuleCatalog.Upgrades.Where(m => m.Part.Model == stem));
            Assert.Same(module, ModuleCatalog.ByKey["MSW_" + stem]);
            Assert.Same(module, ModuleCatalog.ById[module.Id]);
            Assert.Equal(Kind.Upgrade, module.Part.Type);
            Assert.Equal(Rotation.Identity, module.Basis);
            var size = row.GetProperty("cells");
            Assert.Equal(new Cell(size[0].GetInt32(), size[1].GetInt32(), size[2].GetInt32()), module.Size);
            Assert.Equal(4 * module.Size.B, module.Part.Cells.Length);
            var port = Assert.Single(module.Part.Ports);
            var spec = Assert.Single(row.GetProperty("ports").EnumerateArray());
            Assert.Equal("+Y", spec.GetProperty("face").GetString());
            var anchor = spec.GetProperty("cell");
            Assert.Equal(new Cell(anchor[0].GetInt32(), anchor[1].GetInt32(), anchor[2].GetInt32()), port.Cell);
            Assert.Equal(Y, port.Normal);
            Assert.Equal(Role.UpgradeIn, port.Role);
            Assert.False(port.Output);
            var mesh = module.Read(File.ReadAllBytes(Path.Combine(directory, stem + ".mswm")));
            Assert.Equal(new System.Numerics.Vector3(.25f, module.Size.B / 8f, .25f), mesh.Max);
        }
    }

    [Fact]
    public void ComputerUsesCenteredStandardUpgradeWithUniqueSlotFamily()
    {
        var m=ModuleCatalog.ByKey["MSW_FireControlComputer"];
        Assert.Equal(new Cell(2,2,2),m.Size);
        Assert.Equal(8,m.Part.Cells.Length);
        Assert.Equal(Rotation.Identity,m.Basis);
        var port=Assert.Single(m.Part.Ports);
        Assert.Equal(Role.UpgradeIn,port.Role);
        Assert.Equal(Y,port.Normal);
        Assert.Equal(new Cell(0,1,0),port.Cell);
        Assert.Single(ModuleCatalog.ById.Keys.Where(x=>x.ToString()[..^1]==m.Id.ToString()[..^1]));
    }

    [Fact]
    public void ComputerArtMatchesBothConnectionConventions()
    {
        var module=ModuleCatalog.ByKey["MSW_FireControlComputer"];
        string FileFor(string file)=>Path.Combine(AppContext.BaseDirectory,"FireControl",file);
        using var geo=JsonDocument.Parse(File.ReadAllText(FileFor("geometry.json")));
        using var ports=JsonDocument.Parse(File.ReadAllText(FileFor("ports.json")));
        var geometry=geo.RootElement.GetProperty(module.Part.Model);
        var spec=ports.RootElement[0];
        Assert.Equal(module.Part.Model,spec.GetProperty("name").GetString());
        int[] Values(JsonElement row)=>row.EnumerateArray().Select(x=>x.GetInt32()).ToArray();
        Assert.Equal(new[]{2,2,2},Values(geometry.GetProperty("size")));
        Assert.Equal(new[]{2,2,2},Values(spec.GetProperty("cells")));
        Assert.Equal(new[]{0,0,0,2,2,2},Values(Assert.Single(geometry.GetProperty("boxes").EnumerateArray())));
        var anchor=spec.GetProperty("ports")[0];
        var center=geometry.GetProperty("ports")[0];
        foreach(var p in new[]{anchor,center})
        {
            Assert.Equal("+Y",p.GetProperty("face").GetString());
            Assert.Equal("RingIn",p.GetProperty("role").GetString());
        }
        Assert.Equal(new[]{0,1,0},Values(anchor.GetProperty("cell")));
        Assert.Equal(new[]{2,4,2},Values(center.GetProperty("center2")));
        var mesh=module.Read(File.ReadAllBytes(FileFor("FireControlComputer.mswm")));
        Assert.True(mesh.Palette);
        Assert.Equal(new[]{0,1,2,3,4,8,10,11,12},mesh.Parts.Select(p=>p.Slot));
        Assert.Equal(6204,mesh.Indices.Length/3);
        Assert.Equal(new System.Numerics.Vector3(.25f),mesh.Max);
        Assert.Equal(-mesh.Max,mesh.Min);
        Assert.Equal("89504E470D0A1A0A0000000D4948445200000100000001000806",
            Convert.ToHexString(File.ReadAllBytes(FileFor("FireControlComputer.png")).AsSpan(0,26)));
    }

    [Fact]
    public void EveryModuleConnectsForEveryMountAndIndependentRoll()
    {
        foreach (var m in ModuleCatalog.Upgrades)
        foreach (var r in Rotation.All)
        foreach (var roll in Rotation.All.Where(turn => turn.Apply(Y) == Y))
        {
            Cell Turn(Cell p) => r.Apply(roll.Apply(p));
            var offset = new Cell(0, -m.Size.B, 3) + -Bounds.Of(m.Part.Cells.Select(roll.Apply)).Min;
            var head = new PlacedPart("g", "t", Head.Part.Key, default, r);
            var plug = new PlacedPart("g", "u", m.Part.Key, r.Apply(offset), new(Turn(X), Turn(Y), Turn(Z)));
            Assert.Equal("left", Assert.Single(ModuleContacts.Inspect([head, plug])).Port);
            Assert.Empty(ModuleContacts.Inspect([head, plug with { At = plug.At + r.Apply(X) }]));
        }
    }

    [Theory]
    [InlineData("MSW_TraverseDrive")]
    [InlineData("MSW_FireControlComputer")]
    public void FourIdenticalDirectUpgradesOnlyAndFunctionalChanges(string model)
    {
        var n = Resolver();
        var key = ModuleCatalog.ByKey[model].Part.Key;
        n.Put(new("g", "t", Head.Part.Key, default));
        Cell[] positions = [new(0,-2,3), new(6,-2,3), new(3,-2,0), new(3,-2,6)];
        for (int i = 0; i < positions.Length; i++) n.Put(new("g", "u"+i, key, positions[i]));
        n.Put(new("g", "stacked", key, new(0,-4,5)));
        n.Put(new("g", "wrong", key, new(3,-2,3)));
        n.Flush();
        var graph = n.Graphs["t"];
        Assert.Equal(4, graph.Upgrades.Length);
        Assert.DoesNotContain("stacked", graph.Active);
        Assert.DoesNotContain("wrong", graph.Active);
        var part = new PlacedPart("g", "u0", key, positions[0]);
        n.Put(part with { Functional = false });
        n.Flush();
        Assert.Equal(3, n.Graphs["t"].Upgrades.Length);
        n.Put(part);
        n.Flush();
        Assert.Equal(4, n.Graphs["t"].Upgrades.Length);
        n.Remove("u0");
        n.Flush();
        Assert.Equal(3, n.Graphs["t"].Upgrades.Length);
    }

    [Fact]
    public void ObstructionIsSilentButReplacingItWithAnOffsetPlugReportsTheSocket()
    {
        var n = Resolver();
        n.Put(new("g","t",Head.Part.Key,default));
        n.Put(new("g","block","MSW_Pump",new(0,-4,5)));
        n.Flush();
        Assert.Empty(n.Graphs["t"].Issues);
        var plug = new PlacedPart("g","block","MSW_Stabilizer",new(0,-2,2));
        n.Put(plug);
        n.Flush();
        var issue = Assert.Single(n.Graphs["t"].Issues);
        Assert.Equal("left",issue.Port);
        Assert.Equal("misaligned or incompatible",issue.Reason);
        n.Put(plug with { At=new(0,-2,3) });
        n.Flush();
        Assert.Empty(n.Graphs["t"].Issues);
        Assert.Equal("block",Assert.Single(n.Graphs["t"].Upgrades));
    }

    [Fact]
    public void MachineryAndSpinesCannotExtendUpgradeRange()
    {
        var plug = new PlacedPart("g","u","MSW_Stabilizer", default);
        foreach (var key in new[] { ProductionCatalog.Spine, "MSW_SecondarySpine", "MSW_Loader100", "MSW_Pump", "MSW_Reinforcement" })
            Assert.Empty(ModuleContacts.Inspect([new("g","other",key,new(-1,2,-1)),plug]));
    }
}

using System.Text.Json;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;
using static ModularShipWeapons.Core.Role;
using Xunit;

public class ModuleTests
{
    private static string FilePath(string file) => file switch {
        "Loader100.mswm" => Path.Combine(AppContext.BaseDirectory,"2F","Loader.mswm"),
        "SecondarySpine.mswm" => Path.Combine(AppContext.BaseDirectory,"2F","Secondary.mswm"),
        "MagazineDeep.mswm" => Path.Combine(AppContext.BaseDirectory,"2F","Magazine.mswm"),
        _ => Path.Combine(AppContext.BaseDirectory,"Modules",file)
    };
    private static Cell Triple(JsonElement a) => new(a[0].GetInt32(), a[1].GetInt32(), a[2].GetInt32());
    private static Cell FaceAxis(string? s) => s switch
    {
        "+X" => X,
        "-X" => -X,
        "+Y" => Y,
        "-Y" => -Y,
        "+Z" => Z,
        "-Z" => -Z,
        _ => throw new InvalidDataException()
    };

    [Fact]
    public void LegacyPackPortsRemainCompatibleAlongsidePump()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(FilePath("ports.json")));
        Assert.Equal(5, ModuleCatalog.ById.Values.Count(m => m.Part.Type is not (Kind.Head or Kind.Upgrade)));
        Assert.Equal(5, ModuleCatalog.ByKey.Values.Count(m => m.Part.Type is not (Kind.Head or Kind.Upgrade)));
        foreach (var row in json.RootElement.EnumerateArray())
        {
            var stem = row.GetProperty("name").GetString()!;
            if (row.GetProperty("ports")[0].GetProperty("role").GetString() == "RingIn")
            {
                Assert.DoesNotContain(ModuleCatalog.All, m => m.Part.Model == stem);
                continue;
            }
            var m = ModuleCatalog.ByKey["MSW_" + stem];
            Assert.Equal(stem, m.Part.Model);
            var shift = stem=="Loader100" ? Z : default;
            Assert.Equal(Triple(row.GetProperty("cells")) + shift, m.Size);
            var ports = row.GetProperty("ports");
            Assert.Equal(ports.GetArrayLength(), m.Part.Ports.Length);
            foreach (var port in ports.EnumerateArray())
                Assert.Single(m.Part.Ports.Where(p => p.Cell == Triple(port.GetProperty("cell")) + shift &&
                    p.Normal == FaceAxis(port.GetProperty("face").GetString()) &&
                    p.Role.ToString() == port.GetProperty("role").GetString()));
        }
    }

    [Fact]
    public void PumpUsesMarineAndStatusPaletteAndPreservesJawClearance()
    {
        var bytes = File.ReadAllBytes(FilePath("Pump.mswm"));
        var source = ModularShipWeapons.Mswm.Read(bytes);
        Assert.True(source.Palette);
        Assert.Equal(new[] { 0, 2, 3, 4, 5, 9, 10 }, source.Parts.Select(p => p.Slot));
        var placed = ModuleCatalog.ByKey["MSW_Pump"].Read(bytes);
        Assert.Equal(source.Vertices, placed.Vertices);
        Assert.Equal(-.371f, source.Min.Z);
        Assert.Equal(-.125f, source.Vertices.Where(v => Math.Abs(v.Position.X) < .25f).Min(v => v.Position.Z));
    }

    [Theory]
    [InlineData("SecondarySpine", 48, "3e71d701-fc59-487a-81d4-6b3526b30b02")]
    [InlineData("Pump", 40, "3e71d710-fc59-487a-81d4-6b3526b30b02")]
    [InlineData("Loader100", 136, "3e71d702-fc59-487a-81d4-6b3526b30b02")]
    [InlineData("MagazineDeep", 64, "3e71d703-fc59-487a-81d4-6b3526b30b02")]
    public void NativeCellAndPortTransforms(string stem, int count, string id)
    {
        var m = ModuleCatalog.ById[Guid.Parse(id)];
        Assert.Equal(stem, m.Part.Model);
        Assert.Equal(count, m.Part.Cells.Length);
        var mesh = m.Read(File.ReadAllBytes(FilePath(stem + ".mswm")));
        var s = m.NativeSize;
        var half = new System.Numerics.Vector3(s.A, s.B, s.C) / 8;
        Assert.Equal(-half, mesh.Min);
        Assert.Equal(half, mesh.Max);
        foreach (var v in mesh.Vertices)
            Assert.Equal(v.Position, System.Numerics.Vector3.Clamp(v.Position, -half, half));
        foreach (var rotation in Rotation.All)
        {
            Cell origin = new(-8, 1, -11);
            Cell Turn(Cell p) => rotation.Apply(m.Basis.Apply(p));
            var occupied = m.Part.Cells.Select(p => origin + Turn(p)).ToHashSet();
            var raw = new Observation("g", "i", m.Id, rotation.Apply(X), rotation.Apply(Y), rotation.Apply(Z), [..CompoundGeometry.Boxes.GetValueOrDefault(stem,[new(default,m.Size + new Cell(-1,-1,-1))]).Select(b=>Bounds.Of(b.Expand(128).Select(c=>origin+Turn(c))))], true);
            var actual = m.Logical(raw).Convert(m.Part);
            Assert.Equal(origin, actual.At);
            foreach (var port in m.Part.Ports)
            {
                var p = actual.WorldPort(port);
                Assert.Equal(origin + Turn(port.Cell), p.Cell);
                Assert.Equal(Turn(port.Normal), p.Normal);
                Assert.DoesNotContain(p.Cell + p.Normal, occupied);
                if (port.Key != null) Assert.Equal(Turn(Y), p.Key);
            }
        }
    }

    // Reuse the synthetic test head solely to drive the existing traversal.
    private static PartDef Root => Sample.Definitions[0] with
    {
        Ports = [Sample.Definitions[0].Ports[0] with { Family = "msw.main.100" }]
    };
    private static Network Resolver() => new(ModuleCatalog.All.Select(m => m.Part).Append(ProductionCatalog.Primary).Append(Root));
    private static PlacedPart[] Layout() => [
        new("g","H","H",new(0,7,0),new Rotation(X,Z,-Y)),
        new("g","P",ProductionCatalog.Spine,default),
        new("g","S","MSW_SecondarySpine",new(4,0,0)),
        new("g","S2","MSW_SecondarySpine",new(8,0,0)),
        new("g","L","MSW_Loader100",new(7,0,3),new(Y,-X,Z)),
        new("g","M","MSW_MagazineDeep",new(5,4,4)),
        new("g","Pump","MSW_Pump",new(0,0,3)),
        new("g","BranchPump","MSW_Pump",new(8,0,0),new(Y,X,-Z))
    ];

    [Fact]
    public void AssemblyRotatesWithSideFeedAndIndependentPumps()
    {
        foreach (var r in Rotation.All)
        {
            var n = Resolver();
            var all = Layout().Select(p => p with
            {
                At = r.Apply(p.At),
                R = new Rotation(r.Apply(p.Turn(X)), r.Apply(p.Turn(Y)), r.Apply(p.Turn(Z)))
            }).ToArray();
            foreach (var p in all) n.Put(p);
            n.Flush();
            var g = n.Graphs["H"];
            Assert.True(g.Safe,string.Join(", ",g.Issues));
            Assert.Empty(g.Issues);
            Assert.Equal(8, g.Active.Length);
            Assert.Equal(7, g.Edges.Length);
            Assert.Equal(6, ModuleContacts.Inspect(all).Count());
            Assert.Equal(2, g.Coolers.Length);
            Assert.Equal("M", Assert.Single(g.Feeds["L"]));
            Assert.Empty(g.Supply);
            n.Remove("S"); n.Flush();
            Assert.Empty(n.Graphs["H"].Feeds);
            Assert.Equal("Pump", Assert.Single(n.Graphs["H"].Coolers));
            n.Put(all[2]); n.Flush();
            Assert.Equal(8, n.Graphs["H"].Active.Length);
        }
    }

    [Fact]
    public void PumpSocketFacesTheSpine()
    {
        var port = ModuleCatalog.ByKey["MSW_Pump"].Part.Ports.Single(p => p.Role == MachineIn);
        Assert.Equal((new Cell(1, 1, 1), -Z), (port.Cell, port.Normal));
    }

    [Fact]
    public void RejectsWrongSocketOffsetRolledFeedAndOtherGrid()
    {
        var a = Layout();
        var offsetPump = a[6] with { At = new(0, -2, 0) };
        Assert.Empty(ModuleContacts.Inspect([a[1], offsetPump]));
        Assert.Empty(ModuleContacts.Inspect([a[2], a[5] with { At = new(4, 0, 4) }]));
        Assert.Empty(ModuleContacts.Inspect([a[4], a[5] with { Grid = "other" }]));
        var rolled = a[5] with { R = new Rotation(-X, -Y, Z), At = new(6, 2, 12) };
        Assert.Empty(ModuleContacts.Inspect([a[4], rolled]));
        var n = Resolver();
        foreach (var p in a) n.Put(p);
        n.Put(rolled); n.Flush();
        Assert.Empty(n.Graphs["H"].Feeds["L"]);
        Assert.DoesNotContain(ModuleCatalog.ByKey["MSW_SecondarySpine"].Part.Ports, p => p.Role == BranchStart);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void SquareLoaderSocketAcceptsEveryRollButRejectsOffsets(int quarterTurns)
    {
        var parts = Layout();
        var (right, up, shift) = quarterTurns switch
        {
            0 => (X, Y, default(Cell)),
            1 => (Y, -X, X * 3),
            2 => (-X, -Y, (X + Y) * 3),
            _ => (-Y, X, Y * 3)
        };
        var network = Resolver();
        foreach (var r in Rotation.All)
        {
            PlacedPart Rotate(PlacedPart p) => p with
            {
                At = r.Apply(p.At),
                R = new Rotation(r.Apply(p.Turn(X)), r.Apply(p.Turn(Y)), r.Apply(p.Turn(Z)))
            };
            var spine = Rotate(parts[2]);
            var loader = Rotate(parts[4] with { At = new Cell(4,0,3) + shift, R = new(right, up, Z) });
            foreach (var part in parts.Take(4)) network.Put(Rotate(part));
            network.Put(loader);
            network.Flush();
            Assert.Single(ModuleContacts.Inspect([spine, loader]));
            if (quarterTurns%2==1) Assert.Contains("L", network.Graphs["H"].Active);
            else Assert.False(network.Graphs["H"].Safe);
            var offset = loader with { At = loader.At + r.Apply(X) };
            Assert.Empty(ModuleContacts.Inspect([spine, offset]));
            network.Put(offset);
            network.Flush();
            Assert.DoesNotContain("L", network.Graphs["H"].Active);
        }
    }

    [Fact]
    public void RotatedBranchAndPumpStayCenteredButBackwardsLoaderFails()
    {
        var parts = Layout();
        var spine = parts[2] with { R = new(X, Z, -Y), At = new(4,3,0) };
        Assert.Single(ModuleContacts.Inspect([parts[1], spine]));
        Assert.Single(ModuleContacts.Inspect([spine, parts[3]]));
        var pump = parts[7] with { R = new(-X,-Y,Z), At = new(11,3,3) };
        Assert.Single(ModuleContacts.Inspect([parts[3], pump]));
        var reversed = parts[4] with { R = new(-X,Y,-Z), At = new(7,0,11) };
        Assert.Empty(ModuleContacts.Inspect([spine, reversed]));
    }

    [Theory]
    [InlineData("Pump", -1, -1, -1)]
    [InlineData("Loader100", -4, 0, -1)]
    [InlineData("SecondarySpine", -1, -1, -1)]
    [InlineData("MagazineDeep", -3, 0, -1)]
    public void PreviewMatchesNativeCellEnvelopeAtEveryRotation(string stem, int x, int y, int z)
    {
        var module = ModuleCatalog.ByKey["MSW_" + stem];
        var mesh = module.Read(File.ReadAllBytes(FilePath(stem + ".mswm")));
        var original = mesh.Vertices[0];
        var min = new Cell(x,y,z);
        var max = min + module.NativeSize + new Cell(-1,-1,-1);
        static System.Numerics.Vector3 V(Cell c) => new(c.A, c.B, c.C);
        var center = V(min + max) / 8;
        var preview = ModularShipWeapons.Mswm.ForPreview(mesh, center);
        Assert.Equal(original, mesh.Vertices[0]);
        for (int i = 0; i < mesh.Vertices.Length; i++)
            Assert.Equal(mesh.Vertices[i] with { Position = mesh.Vertices[i].Position + center }, preview.Vertices[i]);
        foreach (var rotation in Rotation.All)
        {
            var cells = Bounds.Of(new Bounds(min,max).Expand(144).Select(rotation.Apply));
            System.Numerics.Vector3 Turn(System.Numerics.Vector3 p) =>
                V(rotation.Apply(X))*p.X + V(rotation.Apply(Y))*p.Y + V(rotation.Apply(Z))*p.Z;
            var a = Turn(preview.Min);
            var b = Turn(preview.Max);
            Assert.Equal(V(cells.Min)/4 - new System.Numerics.Vector3(.125f), System.Numerics.Vector3.Min(a,b));
            Assert.Equal(V(cells.Max)/4 + new System.Numerics.Vector3(.125f), System.Numerics.Vector3.Max(a,b));
        }
    }

    [Fact]
    public void FourCenteredStacksWithClearanceAndMiddleRemoval()
    {
        foreach (var r in Rotation.All)
        {
            var n = Resolver();
            var parts = Layout().Take(5).ToList();
            for (int tier=1; tier<=3; tier++)
            {
                int near=-4*tier, far=4*tier;
                parts.Add(new("g","top"+tier,"MSW_MagazineDeep",new(5,far,4)));
                parts.Add(new("g","bottom"+tier,"MSW_MagazineDeep",new(5,near,4)));
                parts.Add(new("g","right"+tier,"MSW_MagazineDeep",new(4+far,2,4),new(-Y,X,Z)));
                parts.Add(new("g","left"+tier,"MSW_MagazineDeep",new(4+near,2,4),new(-Y,X,Z)));
            }
            PlacedPart Turn(PlacedPart p) => p with { At=r.Apply(p.At),
                R=new(r.Apply(p.Turn(X)),r.Apply(p.Turn(Y)),r.Apply(p.Turn(Z))) };
            foreach(var p in parts) n.Put(Turn(p));
            n.Flush();
            Assert.True(n.Graphs["H"].Safe);
            Assert.Equal(12,n.Graphs["H"].Feeds["L"].Length);
            Assert.Equal(12,ModuleContacts.Inspect(parts.Skip(4).Select(Turn)).Count());
            n.Remove("top2"); n.Flush();
            Assert.Equal(10,n.Graphs["H"].Feeds["L"].Length);
            Assert.DoesNotContain("top3",n.Graphs["H"].Active);
            n.Put(Turn(parts.Single(p=>p.Id=="top2"))); n.Flush();
            Assert.Equal(12,n.Graphs["H"].Feeds["L"].Length);
        }
    }

    [Fact]
    public void EitherNarrowFaceFeedsLoaderAndNextMagazine()
    {
        foreach(var r in Rotation.All)
        foreach(var inner in Rotation.All.Where(q=>Math.Abs(q.Apply(Y).B)==1 && Math.Abs(q.Apply(Z).C)==1))
        foreach(var outer in Rotation.All.Where(q=>Math.Abs(q.Apply(Y).B)==1 && Math.Abs(q.Apply(Z).C)==1))
        {
            var n=Resolver();
            PlacedPart Turn(PlacedPart p)=>p with {At=r.Apply(p.At),
                R=new(r.Apply(p.Turn(X)),r.Apply(p.Turn(Y)),r.Apply(p.Turn(Z)))};
            PlacedPart Magazine(string id,string key,int y,Rotation local)
            {
                var min=Bounds.Of(ModuleCatalog.ByKey[key].Part.Cells.Select(local.Apply)).Min;
                return Turn(new("g",id,key,new Cell(5,y,4)+ -min,local));
            }
            var loader=Layout().Take(5).Select(Turn).ToArray();
            foreach(var p in loader)n.Put(p);
            var m=Magazine("first","MSW_MagazineDeep",4,inner);
            var next=Magazine("second","MSW_MagazineDeep",8,outer);
            n.Put(next); n.Put(m); n.Flush();
            Assert.True(n.Graphs["H"].Safe);
            Assert.Equal(new[]{"first","second"},n.Graphs["H"].Feeds["L"]);
            Assert.Equal(2,ModuleContacts.Inspect([loader[^1],m,next]).Count());
        }
    }

    [Fact]
    public void OpposedLoadersCannotShareAStack()
    {
        var n=Resolver();
        foreach(var p in Layout().Take(5))
        {
            n.Put(p);
            n.Put(p with { Id=p.Id+"-other", At=p.At+Y*12 });
        }
        n.Put(Layout()[5]);
        n.Put(new("g","M2","MSW_MagazineDeep",new(5,8,4)));
        n.Flush();
        foreach(var g in n.Graphs.Values)
        {
            Assert.False(g.Safe);
            Assert.Empty(Assert.Single(g.Feeds).Value);
            Assert.Contains(g.Issues,i=>i.Reason=="shared ownership");
        }
        n.Remove("L-other"); n.Flush();
        Assert.True(n.Graphs["H"].Safe);
        Assert.Equal(2,n.Graphs["H"].Feeds["L"].Length);
    }
}

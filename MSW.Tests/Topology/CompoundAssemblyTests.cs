using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;

public class CompoundAssemblyTests
{
    [Fact]
    public void AuthoredHalfCellCentersMatchFunctionalSockets()
    {
        using var json = System.Text.Json.JsonDocument.Parse(typeof(CompoundGeometry).Assembly
            .GetManifestResourceStream("MSW.geometry.json")!);
        foreach (var (name,def) in new[] {
            ("Primary",ProductionCatalog.Primary),
            ("Secondary",ModuleCatalog.ByKey["MSW_SecondarySpine"].Part),
            ("Loader",ModuleCatalog.ByKey["MSW_Loader100"].Part),
            ("Magazine",ModuleCatalog.ByKey["MSW_MagazineDeep"].Part) })
        {
            var ports = json.RootElement.GetProperty(name).GetProperty("ports");
            Assert.Equal(def.Ports.Length+(name=="Loader"?1:0),ports.GetArrayLength());
            foreach(var port in ports.EnumerateArray())
            {
                var face=port.GetProperty("face").GetString()!;
                var normal=face switch { "+X"=>X,"-X"=>-X,"+Y"=>Y,"-Y"=>-Y,"+Z"=>Z,"-Z"=>-Z,
                    _=>throw new InvalidDataException() };
                var v=port.GetProperty("center2");
                var expected=new Cell(v[0].GetInt32(),v[1].GetInt32(),v[2].GetInt32());
                if(port.GetProperty("role").GetString()=="Supply")
                {
                    Assert.Equal(("Loader",Z,new Cell(4,4,18)),(name,normal,expected));
                    Assert.DoesNotContain(def.Ports,p=>p.Normal==Z);
                    continue;
                }
                var socket=Assert.Single(def.Ports.Where(p=>p.Normal==normal));
                var tangents=new Cell(1-Math.Abs(normal.A),1-Math.Abs(normal.B),1-Math.Abs(normal.C));
                Assert.Equal(expected,socket.Cell*2+new Cell(1,1,1)+normal+tangents);
            }
        }
    }

    [Fact]
    public void FlatBranchesOpposedLoadersAndStackRoundTrip()
    {
        var defs = ModuleCatalog.ById.Values.Select(m=>m.Part).Append(ProductionCatalog.Primary).ToDictionary(d=>d.Key);
        foreach (var r in Rotation.All)
        {
            var n = new Network(defs.Values);
            var occupied = new HashSet<Cell>();
            PlacedPart Place(string id,string key,Cell at,Rotation? local=null)
            {
                Cell Turn(Cell c) => r.Apply((local??Rotation.Identity).Apply(c));
                var part = new PlacedPart("g",id,key,new Cell(-20,-30,-40)+r.Apply(at),new(Turn(X),Turn(Y),Turn(Z)));
                foreach(var c in defs[key].Cells) Assert.True(occupied.Add(part.World(c)));
                n.Put(part);
                return part;
            }
            Place("t","MSW_T100",new(-2,12,-2));
            // Keep the test head clear of both top magazines.
            Place("upper",ProductionCatalog.Spine,new(0,8,0));
            Place("lower",ProductionCatalog.Spine,new(0,4,0));
            Place("p",ProductionCatalog.Spine,default);
            Place("a","MSW_SecondarySpine",new(4,0,0));
            Place("b","MSW_SecondarySpine",new(-1,0,3),new(-X,Y,-Z));
            Place("pump1","MSW_Pump",new(7,0,3),new(Y,-X,Z));
            Place("pump2","MSW_Pump",new(4,0,0),new(Y,X,-Z));
            var loader = Place("l","MSW_Loader100",new(0,0,3));
            Place("r","MSW_Loader100",new(3,0,0),new(-X,Y,-Z));
            var middle = Place("m","MSW_MagazineDeep",new(1,4,4));
            Place("outer","MSW_MagazineDeep",new(1,8,4));
            n.Flush();
            Assert.True(n.Graphs["t"].Safe);
            Assert.Equal(2,n.Graphs["t"].Coolers.Length);
            Assert.Equal(12,n.Graphs["t"].Active.Length);
            Assert.Equal(2,n.Graphs["t"].Feeds["l"].Length);
            n.Remove("m"); n.Flush();
            Assert.Empty(n.Graphs["t"].Feeds["l"]);
            n.Put(middle); n.Flush();
            Assert.Equal(2,n.Graphs["t"].Feeds["l"].Length);

            var cells = defs[loader.Key].Cells;
            var perpendicular = cells.Select(c=>loader.World(new Cell(c.C+3,c.B,-c.A)));
            Assert.Equal(4,cells.Select(loader.World).Intersect(perpendicular).Count());
        }
    }
}

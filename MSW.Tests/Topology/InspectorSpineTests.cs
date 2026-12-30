using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;

public class InspectorSpineTests
{
    [Fact]
    public void CenteredSideFacesAndOffsetEndsCannotFeedTurret()
    {
        var n=new Network([ModuleCatalog.Turret.Part,ProductionCatalog.Primary]);
        var t=new PlacedPart("g","4","MSW_T100",new(-2,4,-2));
        n.Put(t);
        foreach(var r in Rotation.All)
        {
            var min=Bounds.Of(ProductionCatalog.Primary.Cells.Select(r.Apply)).Min;
            var end=Math.Abs(r.Apply(Y).B)==1;
            var p=new PlacedPart("g","5",ProductionCatalog.Spine,-min+(end?X:default),r);
            n.Put(p); n.Flush();
            var g=n.Graphs["4"];
            Assert.Empty(g.Primary);
            Assert.Contains(g.Issues,i=>i.Part=="4" && i.Port=="main" && i.Other=="5");
            Assert.Empty(ModuleContacts.Inspect([t,p]));
        }
    }

    [Fact]
    public void Concordia10572RecognizesBothSpineEndsAndTwoStackedMagazines()
    {
        var defs = ModuleCatalog.ById.Values.Select(m=>m.Part).Append(ProductionCatalog.Primary).ToDictionary(d=>d.Key);
        // Reconstruct the logged block centers in half-cell units. Orientations were not logged.
        foreach (var head in Rotation.All.Where(r=>r.Apply(Y)==Y))
        foreach (var upper in Rotation.All.Where(r=>Math.Abs(r.Apply(Y).B)==1))
        foreach (var lower in Rotation.All.Where(r=>Math.Abs(r.Apply(Y).B)==1 && Math.Abs(r.Apply(Z).A)==1))
        foreach (var loader in Rotation.All.Where(r=>r.Apply(Z)==X && Math.Abs(r.Apply(Y).B)==1))
        {
            var graph = new Network(defs.Values);
            var parts = new List<PlacedPart>();
            void Add(string id,string key,Cell center2,Rotation r)
            {
                var bounds=Bounds.Of(defs[key].Cells.Select(r.Apply));
                var twice=center2 + -bounds.Min + -bounds.Max;
                var at=new Cell(twice.A/2,twice.B/2,twice.C/2);
                Assert.Equal(twice,at*2);
                var part=new PlacedPart("8365",id,key,at,r);
                parts.Add(part);
                graph.Put(part);
            }
            Add("T","MSW_T100",new(99,-11,303),head);
            Add("A",ProductionCatalog.Spine,new(99,-17,303),upper);
            Add("B",ProductionCatalog.Spine,new(99,-25,303),lower);
            Add("L","MSW_Loader100",new(110,-25,303),loader);
            Add("M","MSW_MagazineDeep",new(111,-25,295),new(Y,Z,X));
            Add("N","MSW_MagazineDeep",new(111,-25,287),new(-Y,-Z,X));
            graph.Flush();
            var g=graph.Graphs["T"];
            Assert.Equal(new[]{"A","B"},g.Primary.ToArray());
            Assert.True(g.Safe);
            Assert.Empty(g.Issues);
            Assert.Equal(2,g.Feeds["L"].Length);
            Assert.Equal(5,ModuleContacts.Inspect(parts).Count());
            graph.Remove("A"); graph.Flush();
            Assert.Single(graph.Graphs["T"].Active);
            graph.Put(parts[1]); graph.Flush();
            Assert.Equal(6,graph.Graphs["T"].Active.Length);
        }
    }
}

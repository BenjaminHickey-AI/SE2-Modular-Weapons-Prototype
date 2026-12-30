using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;

public class SpineSideTests
{
    [Fact]
    public void Grid8372ConnectsAllEighteenPartsWithoutMovingThem()
    {
        foreach (var r in Rotation.All)
        {
            var n = new Network(ModuleCatalog.ById.Values.Select(m=>m.Part).Append(ProductionCatalog.Primary));
            var parts = new List<PlacedPart>();
            void Add(string id,string key,Cell at,Rotation local)
            {
                Cell Turn(Cell c)=>r.Apply(local.Apply(c));
                var p=new PlacedPart("8372",id,key,r.Apply(at),new(Turn(X),Turn(Y),Turn(Z)));
                parts.Add(p);
                n.Put(p);
            }
            // Stage A 26212. Logical origins and axes already include the module basis.
            Add("17","MSW_T100",new(83,-6,163),new(new(-1,0,0),new(0,1,0),new(0,0,-1)));
            Add("18","MSW_PrimarySpine_100",new(78,-7,158),new(new(0,0,1),new(0,-1,0),new(1,0,0)));
            Add("19","MSW_PrimarySpine_100",new(78,-11,158),new(new(0,0,1),new(0,-1,0),new(1,0,0)));
            Add("20","MSW_PrimarySpine_100",new(78,-15,158),new(new(0,0,1),new(0,-1,0),new(1,0,0)));
            Add("21","MSW_PrimarySpine_100",new(78,-19,158),new(new(0,0,1),new(0,-1,0),new(1,0,0)));
            Add("22","MSW_PrimarySpine_100",new(78,-23,158),new(new(0,0,1),new(0,-1,0),new(1,0,0)));
            Add("23","MSW_PrimarySpine_100",new(78,-27,158),new(new(0,0,1),new(0,-1,0),new(1,0,0)));
            Add("24","MSW_Loader100",new(78,-23,161),new(new(0,0,-1),new(0,-1,0),new(-1,0,0)));
            Add("25","MSW_Loader100",new(81,-26,161),new(new(0,0,-1),new(0,1,0),new(1,0,0)));
            Add("26","MSW_Loader100",new(81,-27,161),new(new(-1,0,0),new(0,-1,0),new(0,0,1)));
            Add("27","MSW_Pump",new(81,-22,158),new(new(-1,0,0),new(0,1,0),new(0,0,-1)));
            Add("28","MSW_Pump",new(81,-30,158),new(new(-1,0,0),new(0,1,0),new(0,0,-1)));
            Add("29","MSW_SecondarySpine",new(81,-23,157),new(new(0,0,-1),new(0,-1,0),new(-1,0,0)));
            Add("30","MSW_SecondarySpine",new(81,-23,153),new(new(0,0,-1),new(0,-1,0),new(-1,0,0)));
            Add("31","MSW_Pump",new(81,-26,153),new(new(-1,0,0),new(0,0,-1),new(0,-1,0)));
            Add("32","MSW_Pump",new(78,-23,153),new(new(1,0,0),new(0,0,-1),new(0,1,0)));
            Add("34","MSW_MagazineDeep",new(77,-29,162),new(new(0,1,0),new(-1,0,0),new(0,0,1)));
            Add("35","MSW_MagazineDeep",new(80,-31,162),new(new(-1,0,0),new(0,-1,0),new(0,0,1)));
            n.Flush();
            var g=n.Graphs["17"];
            Assert.True(g.Safe);
            Assert.Empty(g.Issues);
            Assert.Equal(18,g.Active.Length);
            Assert.Equal(6,g.Primary.Length);
            Assert.Equal(new[]{"29","30"},Assert.Single(g.Branches).ToArray());
            Assert.Equal(3,g.Feeds.Count);
            Assert.Equal(new[]{"34","35"},g.Feeds["26"].ToArray());
            Assert.Equal(4,g.Coolers.Length);
            Assert.Equal(17,ModuleContacts.Inspect(parts).Count());
            n.Remove("26");
            n.Flush();
            Assert.Equal(15,n.Graphs["17"].Active.Length);
            n.Put(parts.Single(p=>p.Id=="26"));
            n.Flush();
            Assert.Equal(18,n.Graphs["17"].Active.Length);
        }
    }

    [Fact]
    public void EverySideSupportsPhysicalPlacementAndRemoval()
    {
        var defs=ModuleCatalog.ById.Values.Select(m=>m.Part).Append(ProductionCatalog.Primary).ToDictionary(p=>p.Key);
        foreach(var primary in new[]{true,false})
        foreach(var normal in primary ? new[]{X,-X,Z,-Z} : new[]{Y,-Y,Z,-Z})
        foreach(var key in new[]{"MSW_Pump","MSW_Loader100","MSW_SecondarySpine"})
        {
            if(!primary && key=="MSW_SecondarySpine") continue;
            var network=new Network(defs.Values);
            var head=new PlacedPart("g","t","MSW_T100",new(-2,12,-2));
            var spine=new PlacedPart("g","p",ProductionCatalog.Spine,default);
            network.Put(head);
            network.Put(spine with {Id="upper",At=Y*8});
            network.Put(spine with {Id="middle",At=Y*4});
            network.Put(spine);
            if(!primary)
            {
                spine=new("g","s","MSW_SecondarySpine",X*4);
                network.Put(spine);
            }
            var axis=primary ? Y : X;
            var branch=key=="MSW_SecondarySpine";
            var orientation=branch ? new Rotation(normal,axis,normal.Cross(axis))
                                   : new Rotation(axis.Cross(normal),axis,normal);
            var min=Bounds.Of(defs[key].Cells.Select(orientation.Apply)).Min;
            var distance=branch ? 4 : 3;
            var origin=spine.At+normal*(normal.A+normal.B+normal.C>0 ? distance : (branch?4:defs[key].Cells.Max(c=>c.C)));
            var module=new PlacedPart("g","m",key,origin + -min,orientation);
            network.Put(module);
            network.Flush();
            var graph=network.Graphs["t"];
            Assert.True(graph.Safe,$"{key} {normal} primary={primary} {string.Join(",",graph.Issues)}");
            Assert.Contains("m",graph.Active);
            Assert.Single(ModuleContacts.Inspect([spine,module]));
            if(branch) Assert.Equal("m",Assert.Single(Assert.Single(graph.Branches)));
            network.Remove("m");
            network.Flush();
            Assert.DoesNotContain("m",network.Graphs["t"].Active);
        }
    }

    [Fact]
    public void AllLateralSocketsAcceptMachineryButOnlyPrimaryStartsBranches()
    {
        var secondary=ModuleCatalog.ByKey["MSW_SecondarySpine"].Part;
        var branch=secondary.Ports.Single(p=>p.Role==Role.BranchIn);
        foreach(var spine in new[]{ProductionCatalog.Primary,secondary})
        {
            var primary=spine.Type==Kind.Primary;
            var sides=spine.Ports.Where(p=>p.Normal.Cross(primary?Y:X)!=default).ToArray();
            Assert.Equal(4,sides.Length);
            foreach(var side in sides)
            {
                Assert.Equal(primary,side.Accepts(branch));
                foreach(var key in new[]{"MSW_Pump","MSW_Loader100"})
                {
                    var input=ModuleCatalog.ByKey[key].Part.Ports.Single(p=>p.Role==Role.MachineIn);
                    Assert.True(side.Accepts(input));
                    Assert.False(side.Accepts(input with {Family="msw.machine.200"}));
                    Assert.False(side.Accepts(input with {Family="msw.branch.100"}));
                }
            }
        }
    }
}

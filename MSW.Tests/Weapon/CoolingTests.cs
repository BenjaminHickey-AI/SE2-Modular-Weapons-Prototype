using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;

public class CoolingTests
{
    [Theory]
    [InlineData(0,60)]
    [InlineData(1,240)]
    [InlineData(2,420)]
    public void PoweredRate(int pumps,int expected)
    {
        var piece = new WeaponHeat();
        piece.Pulse(100,10);
        var reading = piece.Step(1,pumps,1200);
        Assert.Equal(expected,reading.Rpm(100));
        Assert.Equal(1000-expected*100/60,reading.Heat);
        Assert.Equal(600*pumps,reading.Demand);
        Assert.Equal(0,piece.Step(20,pumps,1200).Demand);
    }

    [Fact]
    public void IndependentHeatSurvivesBrownoutAndRemoval()
    {
        var a = new WeaponHeat();
        var b = new WeaponHeat();
        a.Pulse(100,20);
        b.Pulse(50);
        Assert.Equal(55,b.Heat);
        Assert.Equal(200,new WeaponHeat(WeaponHeat.LargestPassive).Passive);
        Assert.Equal(1750,a.Step(1,1,300).Heat);
        Assert.Equal(1650,a.Step(1,1,0).Heat);
        Assert.Equal(1450,a.Step(.5,1,600).Heat);
        Assert.Equal(new WeaponHeat.Reading(1350,100,0,0,0),a.Step(1,0,600));
        Assert.Equal(55,b.Heat);
        Assert.Equal(100,b.Step(.1,0,0).Passive);
    }

    [Fact]
    public void PumpManifestAndPrimaryJawFit()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(typeof(CompoundGeometry).Assembly.GetManifestResourceStream("MSW.pump.json")!);
        var pump = ModuleCatalog.ByKey["MSW_Pump"];
        var manifest = doc.RootElement.GetProperty("Pump");
        int[] Values(System.Text.Json.JsonElement row) => row.EnumerateArray().Select(x=>x.GetInt32()).ToArray();
        Assert.Equal(new[]{pump.Size.A,pump.Size.B,pump.Size.C},Values(manifest.GetProperty("size")));
        var port = manifest.GetProperty("ports")[0];
        var input = Assert.Single(pump.Part.Ports);
        Assert.Equal(("-Z","MachineIn"),(port.GetProperty("face").GetString(),port.GetProperty("role").GetString()));
        Assert.Equal((-Z,Role.MachineIn),(input.Normal,input.Role));
        var c = input.Cell*2+new Cell(2,2,0);
        Assert.Equal(new[]{c.A,c.B,c.C},Values(port.GetProperty("center2")));
        foreach(var r in Rotation.All)
        {
            var n = new Network(ModuleCatalog.ById.Values.Select(m=>m.Part).Append(ProductionCatalog.Primary));
            PlacedPart Part(string key,Cell at,Rotation local) => new("g",key,key,r.Apply(at),
                new(r.Apply(local.Apply(X)),r.Apply(local.Apply(Y)),r.Apply(local.Apply(Z))));
            n.Put(Part("MSW_T100",new(-2,4,-2),Rotation.Identity));
            n.Put(Part(ProductionCatalog.Spine,default,Rotation.Identity));
            void Check(PlacedPart p,int count)
            {
                n.Put(p);
                n.Flush();
                Assert.Equal(count,n.Graphs["MSW_T100"].Coolers.Length);
            }
            var good = Part("MSW_Pump",Z*3,Rotation.Identity);
            Check(good,1);
            n.Put(good with {Id="stack",At=r.Apply(Z*6)});
            Check(good,1);
            n.Remove("stack");
            Check(good with {Functional=false},0);
            Check(Part("MSW_Pump",new(3,0,3),new(Y,-X,Z)),0);
            Check(Part("MSW_Pump",new(1,0,3),Rotation.Identity),0);
            Check(Part("MSW_Pump",new(3,0,6),new(-X,Y,-Z)),0);
            Check(good,1);
        }
    }
}

using MSW.Proof;
using MSW.Turrets;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using Xunit;

public class ExtensionProofTests
{
    [Fact]
    public void TestOnlyFamilyRejectsWrongSocketsAndUsesTwoUpgrades()
    {
        var production=ComponentCatalog.Current;
        var catalog=new ComponentCatalog(DevelopmentContent.Include(production.All));
        Assert.Equal(15,production.All.Length);
        Assert.Equal(19,catalog.All.Length);
        Assert.False(production.ByKey.ContainsKey("Proof_ProofHead"));
        var head=catalog.ByKey["Proof_ProofHead"];
        var spine=catalog.ByKey["Proof_ProofSpine"];
        var loader=catalog.ByKey["Proof_ProofBelt"];
        var magazine=catalog.ByKey["Proof_ProofSmall"];
        foreach(var part in catalog.Parts)part.Validate();
        var main=head.Part.Ports[0];
        Assert.True(main.Accepts(spine.Part.Ports[0]));
        Assert.False(main.Accepts(ProductionCatalog.Primary.Ports[0]));
        Assert.False(ModuleCatalog.Turret.Part.Ports[0].Accepts(spine.Part.Ports[0]));
        Assert.True(loader.Part.Ports[1].Accepts(magazine.Part.Ports[0]));
        Assert.False(loader.Part.Ports[1].Accepts(production.ByKey["MSW_MagazineDeep"].Part.Ports[0]));
        var net=new Network(catalog.Parts);
        net.Put(new("g","head",head.Identity.Key,new(-2,4,-2),Gauge:50));
        net.Put(new("g","spine",spine.Identity.Key,default));
        net.Flush();
        Assert.Contains("spine",net.Graphs["head"].Active);
        var t=head.Turret!;
        Assert.Equal(2,t.SocketCount);
        Assert.Equal(4,t.AbsoluteLimit);
        Assert.Throws<ArgumentException>(()=>WeaponStats.CalculateFor(t,new(50,3),[Upgrade.Stabilizer,Upgrade.Stabilizer,Upgrade.Stabilizer],t.Limits));
        Assert.True(PanelSettings.DefaultFor(t,"fixture").ValidFor(t));
        var balance=new MagazineBalance();
        balance.Restore(RoundKind.AP,50);
        var feed=new Feed();
        feed.Configure(loader.Loader!.Profile);
        feed.SyncUnits(magazine.Magazine!.CapacityUnits,10,balance,n=>n);
        Assert.Equal(1000,feed.Capacity);
        var cycle=new FiringCycle();
        Assert.NotNull(cycle.Step(0,.1,true,50,2000,new WeaponHeat(),60,[feed],_=>true));
        Assert.Equal(41,feed.Prepared);
        Assert.Equal(9,feed.Stock);
    }
}

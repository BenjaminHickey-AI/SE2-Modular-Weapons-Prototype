using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using Xunit;

public class RepairTests
{
    private static Feed Ready(int amount,RoundKind type=RoundKind.AP)
    {
        var feed=new Feed{Type=type};
        feed.Loaded.Restore(type,amount);
        feed.Sync(1,0,feed.Loaded,n=>n);
        return feed;
    }

    [Theory]
    [InlineData(FireMode.Burst)]
    [InlineData(FireMode.Sustained)]
    public void D1OnlyUsableFeedsSetTiming(FireMode mode)
    {
        var cycle=new FiringCycle{Mode=mode};
        var heat=new WeaponHeat();
        var feeds=Enumerable.Range(0,8).Select(i=>Ready(i==0?50:i==1?25:i==2?24:0)).ToArray();
        ShotEvent? Tick(double dt)=>cycle.Step(0,dt,true,100,2000,heat,500,feeds,i=>i!=1);
        Assert.Equal(0,Tick(.1)!.Value.Loader);
        Assert.Equal(240,cycle.Nominal.Mechanical);
        Assert.Equal(2,cycle.Delay);
        Assert.Equal(30,cycle.Available.Mechanical);
        Assert.Null(Tick(1.99));
        Assert.Equal(0,Tick(.01)!.Value.Loader);
        Assert.Equal(0,cycle.Available.Mechanical);
        Assert.Equal(25,feeds[1].Prepared);
        Assert.Equal(24,feeds[2].Prepared);
    }

    [Fact] public void D1MixedOrderAtAvailableIntervals()
    {
        Feed[] feeds=[Ready(50),Ready(2),Ready(100,RoundKind.Tracer),Ready(100,RoundKind.HE)];
        var cycle=new FiringCycle();
        var heat=new WeaponHeat();
        int[] order=[0,2,3,0,2,3];
        foreach(var index in order)
            Assert.Equal(index,cycle.Step(0,1,true,100,2000,heat,500,feeds,_=>true)!.Value.Loader);
        Assert.Equal(5,cycle.LastTracerShot);
        Assert.Equal(102,feeds.Sum(x=>x.Prepared));
    }

    [Fact] public void D2RetainedUnitsReappearWhenResynced()
    {
        var feed=Ready(4000);
        var cycle=new FiringCycle();
        var heat=new WeaponHeat();
        for(int i=0;i<161;i++){
            feed.Sync(1,0,feed.Loaded,n=>n);
            cycle.Step(0,2,true,100,1e9,heat,500,[feed],_=>true);
        }
        Assert.Equal(160,cycle.Shots);
    }

    [Theory]
    [InlineData(RoundKind.AP,24)]
    [InlineData(RoundKind.HE,18)]
    [InlineData(RoundKind.Tracer,12)]
    public void D3ReloadRateUsesActualAmmoWork(RoundKind kind,double rpm)
    {
        var feed=Ready(0,kind);
        Assert.Equal(rpm,feed.ReloadRpm(25),8);
        feed.Sync(1,100,feed.Loaded,n=>n);
        feed.Load(60/rpm);
        Assert.Equal(25,feed.Prepared);
    }

    [Fact] public void D4BlockedTriggerStillDefersRecovery()
    {
        var cycle=new FiringCycle{State=Recovery.Cooling};
        var heat=new WeaponHeat();
        Feed[] feeds=[Ready(25)];
        cycle.Step(0,.1,true,100,2000,heat,500,feeds,_=>true,false);
        Assert.Equal(Recovery.Cooling,cycle.State);
        cycle.Step(0,.1,false,100,2000,heat,500,feeds,_=>true,false);
        Assert.Equal(Recovery.Ready,cycle.State);
    }

    [Fact] public void D5LiveLeasesCanOverflowUntilReleased()
    {
        using var cache=new BarrelCache<MemoryStream>(32,allowLiveOverflow:true);
        var keys=Enumerable.Range(25,33).Select(i=>new BarrelKey(new(i,2.5f),1,"test")).ToArray();
        var models=keys.Select(k=>cache.Acquire(k,_=>new())).ToArray();
        Assert.Equal(33,cache.InUse);
        cache.Release(keys[3]);
        Assert.False(models[3].CanRead);
        Assert.Equal(32,cache.Count);
        Assert.True(models[0].CanRead);
    }

    [Fact] public void D7CountAttachedMagazinesAndOccupiedCells()
    {
        Assert.Equal(48,ProductionCatalog.Primary.Cells.Length);
        var net=new Network(ComponentCatalog.Current.Parts);
        net.Put(new("g","t","MSW_T100",new(-2,8,-2)));
        net.Put(new("g","s",ProductionCatalog.Spine,new(0,4,0)));
        net.Put(new("g","p",ProductionCatalog.Spine,default));
        net.Put(new("g","l","MSW_Loader100",new(0,0,3)));
        net.Put(new("g","m","MSW_MagazineDeep",new(1,4,4)));
        net.Flush();
        var graph=net.Graphs["t"];
        Assert.Empty(graph.Supply);
        Assert.Equal(1,graph.Feeds.Sum(x=>x.Value.Length));
    }

    [Fact] public void D10LegacyGeometryUsesProfileDefaults()
    {
        var dir=Directory.CreateTempSubdirectory();
        try {
            var archive=new BarrelArchive(dir.FullName,"world");
            var slot=new BarrelSlot(1,ModuleCatalog.Turret.Id,0,0,0,0,0);
            archive.Write(slot,new(50,2.5f));
            var path=dir.GetFiles("*.json",SearchOption.AllDirectories).Single().FullName;
            var doc=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            Assert.True(doc.Remove("Settings"));
            File.WriteAllText(path,doc.ToJsonString());
            Assert.Equal(PanelSettings.Standard with {Gauge=50,Length=2.5f},archive.ReadSettings(slot));
        } finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData("\"Schema\":1","\"Schema\":2")]
    [InlineData("\"Gauge\":50","\"Gauge\":101")]
    public void D10RejectedRecordSurvivesLaterEdit(string from,string to)
    {
        var dir=Directory.CreateTempSubdirectory();
        try {
            var archive=new BarrelArchive(dir.FullName,"world");
            var slot=new BarrelSlot(1,Guid.NewGuid(),0,0,0,0,0);
            archive.Write(slot,new(50,2.5f));
            var path=dir.GetFiles("*.json",SearchOption.AllDirectories).Single().FullName;
            var bad=File.ReadAllText(path).Replace(from,to);
            File.WriteAllText(path,bad);
            var messages=new List<string>();
            Assert.Null(archive.ReadSettings(slot,messages.Add));
            Assert.Single(messages);
            Assert.Equal(bad,File.ReadAllText(path));
            archive.Write(slot,new(60,2.5f));
            Assert.Contains(Directory.GetFiles(Path.GetDirectoryName(path)!),p=>File.ReadAllText(p)==bad);
            Assert.Equal(new BarrelSpec(60,2.5f),archive.Read(slot));
        } finally { dir.Delete(true); }
    }

    [Fact] public void D11UnknownKeyWarnsWithoutDiscardingValidValues()
    {
        var path=Path.GetTempFileName();
        try {
            File.WriteAllText(path,"""{"BaseDamage100":120,"heFactor":0.9}""");
            var warnings=new List<string>();
            var rules=DamageRules.Load(path,warnings.Add);
            Assert.Equal(120,rules.BaseDamage100);
            Assert.Equal(new DamageRules().HeFactor,rules.HeFactor);
            Assert.Contains("heFactor",Assert.Single(warnings));
        } finally { File.Delete(path); }
    }

    [Fact] public void D14DescriptionsFollowRuntime()
    {
        var all=ComponentCatalog.Current.All;
        Assert.Contains("Automatically",all.Single(c=>c.Loader!=null).View.Description);
        Assert.DoesNotContain("projected",all.Single(c=>c.Identity.AssetKey=="ThermalJacket").View.Description);
        var game=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../ModularShipWeapons"));
        Assert.DoesNotContain("Simulated fire only",File.ReadAllText(Directory.GetFiles(game,"AmmoDefinition.cs",SearchOption.AllDirectories).Single()));
    }

    [Fact] public void D12PackagedReadmeExplainsOptIn()
    {
        var text=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"../../../../ModularShipWeapons/README.md"));
        foreach(var name in new[]{"spine","modules","t100","ammo","loader-inventory","native-panel","mesh","preview"})
            Assert.Contains($"msw-{name}.enabled",text);
        Assert.DoesNotContain("0.1.0",text);
    }

    [Fact] public void D15RejectMixedIdentitiesAndSlotCollisions()
    {
        var all=ComponentCatalog.Current.All;
        var c=all.First(x=>x.Loader!=null);
        void Reject(ComponentIdentity id)=>Assert.Throws<ArgumentException>(()=>new ComponentCatalog([all[0],c with {Identity=id}]));
        Reject(c.Identity with { Key="mixed" });
        Reject(c.Identity with { Id=Guid.Parse(c.Identity.Id.ToString()[..^1]+"f") });
        Reject(c.Identity with { DefinitionSlots=c.Identity.DefinitionSlots.SetItem(1,all[0].Identity.Id) });
    }
}

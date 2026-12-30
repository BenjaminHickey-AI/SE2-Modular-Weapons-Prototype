using MSW.Turrets;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using Xunit;

public sealed class PanelAndAmmoTests
{
    private const string Type=AmmoAccounting.Standard;
    private static readonly PanelSettings Standard=PanelSettings.Standard;

    [Fact] public void RapidEditsKeepLatestSettingsModeAndImmediateControl()
    {
        var changes=new PanelChanges();
        var binding=new PanelBinding(1,Standard);
        var color=Standard with {TracerRgb=0x335577};
        var final=color with {Gauge=55,Length=2.25f};
        changes.Queue(new(binding,"apply",color,FireMode.Sustained,10));
        changes.Queue(new(binding,"apply",color with {Gauge=45},null,11));
        changes.Queue(new(binding,"control",final,null,12));
        changes.Queue(new(binding,"apply",final, null,13));
        var item=Assert.Single(changes.Take());
        Assert.Equal("control",item.Action);
        Assert.Equal(final,item.Settings);
        Assert.Equal(FireMode.Sustained,item.Mode);
        Assert.True(item.Matches(1,Standard,20));
        Assert.Empty(changes.Take());
    }

    [Fact] public void PendingChangesFollowAcknowledgementAndRejectStaleSelection()
    {
        var changes=new PanelChanges();
        var a=new PanelBinding(1,Standard);
        var b=new PanelBinding(2,Standard);
        var first=Standard with {Name="Forward"};
        changes.Queue(new(a,"apply",first,null,1));
        var applying=Assert.Single(changes.Take());
        changes.Queue(new(a,"apply",first with {Name="Forward gun"},null,2));
        changes.Queue(new(b,"rest",Standard,FireMode.Sustained,3));
        changes.Queue(new(b,"apply",Standard,FireMode.Burst,4));
        applying.Binding.Accepted=applying.Settings;
        var batch=changes.Take();
        Assert.Equal(2,batch.Length);
        Assert.True(batch[0].Matches(1,first,50));
        Assert.False(batch[0].Matches(1,Standard,50));
        Assert.False(batch[0].Matches(2,first,50));
        Assert.False(batch[0].Matches(1,first,6000));
        Assert.Equal("rest",batch[1].Action);
        Assert.Equal(FireMode.Burst,batch[1].Mode);
        Assert.True(batch[1].Matches(2,Standard,50));
    }

    [Fact] public void PlayerNamesAreDistinctAndTurretDefaultsMatch()
    {
        Assert.Equal("MSW T100 Turret",Standard.Name);
        Assert.Equal(ModuleCatalog.Turret.Name,Standard.Name);
        var names=ModuleCatalog.ById.Values.Select(m=>m.Name).ToArray();
        Assert.All(names,n=>Assert.StartsWith("MSW ",n));
        Assert.Contains("MSW Fire Control Computer",names);
        Assert.Equal(14,names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact] public void ValidateDraft()
    {
        Assert.True(Standard.Valid);
        foreach(var invalid in new[]{Standard with {Name=" "},Standard with {Arc=0},
            Standard with {Arc=40,RestYaw=21},Standard with {MinPitch=4},Standard with {MaxPitch=66},
            Standard with {Traverse=double.NaN},Standard with {Elevation=31},Standard with {Length=2.3f},
            Standard with {Gauge=101}}) Assert.False(invalid.Valid);
    }

    [Fact] public void PreserveButCannotRequestUnsupportedLength()
    {
        var draft=Standard with {Length=3.5f};
        var baseline=WeaponStats.Calculate(Standard.Geometry,[],Standard.Limits);
        Assert.False(draft.Allowed(baseline));
        Assert.True(draft.Allowed(WeaponStats.Calculate(Standard.Geometry,[Upgrade.BarrelExtension],Standard.Limits)));
        var lost=WeaponStats.Calculate(draft.Geometry,[],draft.Limits);
        Assert.True((draft with {Name="A"}).Allowed(lost));
        Assert.False((draft with {Length=3.25f}).Allowed(lost));
        Assert.Contains("Insufficient",InspectorText.Stats(lost));
    }

    [Fact] public void SelectionAndRevisionMustMatch()
    {
        Assert.True(InspectorSelection.Accept(1,1,Standard,Standard,1));
        Assert.False(InspectorSelection.Accept(1,2,Standard,Standard,1));
        Assert.False(InspectorSelection.Accept(1,1,Standard,Standard with { Gauge=80 },1));
        Assert.False(InspectorSelection.Accept(1,1,Standard,Standard,5001));
    }

    [Fact] public void InstalledOfflineUpgradeIsDistinctFromActiveOrMisaligned()
    {
        var head=new PlacedPart("g","t",ModuleCatalog.Turret.Part.Key,default);
        var plug=new PlacedPart("g","p","MSW_TraverseDrive",new(0,-2,3),Functional:false);
        Assert.True(InspectorSelection.Attached(head,plug));
        Assert.False(InspectorSelection.Attached(head,plug with {Grid="other"}));
        Assert.False(InspectorSelection.Attached(head,plug with {At=new(1,-2,3)}));
        Assert.Empty(WeaponStats.Resolve(head,[plug]));
        Assert.Contains("Inactive",InspectorText.UpgradeInfo(Upgrade.TraverseDrive,null,false));
    }

    [Fact] public void LimitedYawAvoidsForbiddenSector()
    {
        var a=new AimController(Standard.Limits);
        a.Reset(145,0,TurretAxes.Dual);
        a.SetArc(300);
        a.SetTarget(-179,0);
        a.Advance(.2);
        Assert.True(a.Yaw<145);
        a.Advance(20);
        Assert.Equal(-150,a.Yaw,5);
    }

    [Fact] public void IndependentPersistentPanelSettings()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try
        {
            var k=new BarrelSlot(5,ModuleCatalog.Turret.Id,1,2,3,1,2);
            var a=new BarrelArchive(dir,"w");
            var one=Standard with {Name="Port",Length=4,Enabled=false,Stabilized=true,Arc=95,TracerRgb=0x0099EE};
            a.WriteSettings(k,one);
            a.WriteSettings(k with {X=17},Standard);
            var reload=new BarrelArchive(dir,"w");
            Assert.Equal(one,reload.ReadSettings(k));
            Assert.Equal(Standard,reload.ReadSettings(k with {X=17}));
            Assert.Null(new BarrelArchive(dir,"w2").ReadSettings(k));
        }
        finally { if(Directory.Exists(dir))Directory.Delete(dir,true); }
    }

    [Theory]
    [InlineData(20,5)]
    [InlineData(100,25)]
    [InlineData(400,1000)]
    public void Cost(int gauge,int units)=>Assert.Equal(units,new AmmoBalance().Cost(gauge));

    [Fact] public void PoolOnlyEligibleStock()
    {
        MagazineStock m=new("a",Type,10000,10000);
        var t=AmmoAccounting.Inspect("a",Type,100,true,2,664,
            [m,m,m with {Loader="b"},m with {Type="other"},m with {Eligible=false}]);
        Assert.Equal(20000,t.Prepared);
        Assert.Equal(100d,t.FillPercent);
        Assert.Equal(800,t.Ready);
        Assert.Equal(826,t.BeforeNextPackage);
        Assert.Equal(906,t.Potential);
        Assert.Equal(2,t.Packages);
        Assert.Equal(664,t.Open);
    }

    [Fact] public void EmptyAndDisconnected()
    {
        var t=AmmoAccounting.Inspect("a",Type,100,true,0,0,[]);
        Assert.Null(t.FillPercent);
        Assert.Equal(0,t.Potential);
        Assert.Equal(0,AmmoAccounting.Inspect("a",Type,100,false,1,900,[new("a",Type,500,500)]).Potential);
        Assert.Equal(0,AmmoAccounting.Inspect("a","other",100,true,1,0,[]).Potential);
        Assert.Throws<ArgumentOutOfRangeException>(()=>AmmoAccounting.Inspect("a",Type,100,true,0,10000,[]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>AmmoAccounting.Inspect("a",Type,100,true,0,0,[new("a",Type,2,1)]));
    }

    [Fact] public void CapacityUsesWholePackages()
    {
        Assert.Equal(30,AmmoAccounting.FreeSlots(1050,0,35));
        Assert.Equal(29,AmmoAccounting.FreeSlots(1050,1,35));
        Assert.Equal(0,AmmoAccounting.FreeSlots(1050,1100,35));
        Assert.Throws<ArgumentOutOfRangeException>(()=>AmmoAccounting.FreeSlots(10,0,0));
    }
}


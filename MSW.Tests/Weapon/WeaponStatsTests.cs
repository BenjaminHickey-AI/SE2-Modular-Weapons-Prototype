using MSW.Turrets;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using System.Numerics;
using static ModularShipWeapons.Core.Cell;
using Xunit;

public class WeaponStatsTests
{
    static WeaponStats Stats(BarrelSpec s, params Upgrade[] u) => WeaponStats.Calculate(s,[..u],AimLimits.T100);
    static BarrelSpec Standard => new(100,2.5f);

    [Fact]
    public void CapacityGatesRequestsWithoutShorteningSavedGeometry()
    {
        var rules=Tuning.T100;
        Assert.True(rules.Accepts(new(25,1),3));
        Assert.True(rules.Accepts(new(76,2.75f),3));
        Assert.False(rules.Accepts(new(24,1),3));
        Assert.False(rules.Accepts(new(101,1),3));
        Assert.False(rules.Accepts(new(76,2.51f),3));
        Assert.False(rules.Accepts(new(76,float.NaN),3));
        var s=new BarrelSpec(82,4);
        var strong=Stats(s,Upgrade.BarrelExtension,Upgrade.BarrelExtension);
        var weak=Stats(s,Upgrade.BarrelExtension);
        Assert.True(rules.Accepts(s,strong.SupportedLength));
        Assert.False(rules.Accepts(s,weak.SupportedLength));
        Assert.True(weak.Unsupported);
        Assert.Equal(s,weak.Geometry);
        Assert.Equal(weak.Requested,strong.Requested);
        Assert.Equal(strong.Effective.TraverseSpeed*.5,weak.Effective.TraverseSpeed,8);
        Assert.Equal(strong.Effective,Stats(s,Upgrade.BarrelExtension,Upgrade.BarrelExtension).Effective);
        Assert.Equal(5,Stats(new(100,5),Enumerable.Repeat(Upgrade.BarrelExtension,4).ToArray()).SupportedLength);
    }

    [Fact]
    public void ImmutableBaselineAndStacking()
    {
        Assert.Equal(AimLimits.T100,Stats(Standard).Effective);
        Assert.True(Stats(new(100,3)).Handling<1);
        Assert.True(Stats(new(100,1)).Handling>1);
        Assert.True(Stats(new(25,2.5f)).Handling>1);
        var four=Enumerable.Repeat(Upgrade.TraverseDrive,4).ToArray();
        for(int i=0;i<200;i++)
        {
            var s=Stats(Standard,four);
            Assert.Equal(45*(1+.25*Math.Pow(4,.75)),s.Effective.TraverseSpeed,7);
            Assert.Equal(30,s.Effective.ElevationSpeed);
            Assert.Equal(AimLimits.T100,s.Base);
        }
        var mixed=Stats(Standard,Upgrade.ElevationDrive,Upgrade.ThermalJacket,Upgrade.Stabilizer,Upgrade.Reinforcement);
        Assert.Equal(37.5,mixed.Effective.ElevationSpeed);
        Assert.Equal(156,mixed.Effective.TraverseAcceleration);
        Assert.Equal(117,mixed.Effective.ElevationAcceleration);
        Assert.Equal(1.15,mixed.Durability);
        Assert.Equal(1.25,mixed.Heat);
        Assert.Throws<ArgumentException>(()=>Stats(Standard,[..four,Upgrade.ElevationDrive]));
    }

    [Fact]
    public void RecoilAndAimFollowLiveStatsWithoutCrossTalk()
    {
        var control=new TurretControl();
        var other=new TurretControl();
        var aim=new AimController(AimLimits.T100);
        var s=Stats(new(44,3),Upgrade.RecoilDamper,Upgrade.RecoilDamper,Upgrade.TraverseDrive);
        control.Configure(s);
        aim.Configure(s);
        aim.SetTarget(80,30);
        aim.Advance(.25);
        var target=aim.Target;
        aim.Configure(Stats(new(44,3)));
        Assert.Equal(target,aim.Target);
        Assert.Equal(.81,s.Recoil,8);
        Assert.True(control.Apply("pose 0 0 .14"));
        Assert.Equal(-3.3+.14*.81,control.Pose.Muzzle.Z,5);
        Assert.Equal(-2.8,other.Pose.Muzzle.Z,5);
        control.Apply("demo");
        control.Tick(1.7f);
        Assert.True(Vector3.Distance(control.Pose.Cradle.Translation,control.Pose.Tube.Translation)>.001);
        control.Tick(.12f); // Diagnostic demo recovers at 1 + 0.9^2 seconds.
        Assert.True(Vector3.Distance(control.Pose.Cradle.Translation,control.Pose.Tube.Translation)<.00001);
    }

    [Fact]
    public void DirectSocketsOnlyAndRepairAcrossAllMounts()
    {
        var head=new PlacedPart("grid","T","MSW_T100",default);
        PlacedPart[] installed=[
            new("grid","1","MSW_TraverseDrive",new(0,-2,3)),
            new("grid","2","MSW_TraverseDrive",new(6,-2,3)),
            new("grid","3","MSW_BarrelExtension",new(3,-3,0)),
            new("grid","4","MSW_Stabilizer",new(3,-2,6)),
            new("grid","chain","MSW_Reinforcement",new(0,-4,3))];
        foreach(var r in Rotation.All)
        {
            PlacedPart Turn(PlacedPart p)=>p with { At=r.Apply(p.At),R=r };
            var connected=WeaponStats.Resolve(Turn(head),installed.Select(Turn));
            Assert.Equal(4,connected.Length);
            Assert.Equal(2,connected.Count(u=>u==Upgrade.TraverseDrive));
            Assert.DoesNotContain(Upgrade.Reinforcement,connected);
        }
        Assert.Empty(WeaponStats.Resolve(head, [installed[0] with {Grid="other"}]));
        Assert.Empty(WeaponStats.Resolve(head, [installed[0] with {At=new(1,-2,3)}]));
        Assert.Empty(WeaponStats.Resolve(head, [installed[0] with {Functional=false}]));
        Assert.Empty(WeaponStats.Resolve(head with {Functional=false}, installed));
        Assert.Equal(Upgrade.TraverseDrive,Assert.Single(WeaponStats.Resolve(head,[installed[0]])));
        Assert.Empty(WeaponStats.Resolve(head,[]));
    }

    private sealed class Resource:IDisposable
    {
        public int Releases;
        public void Dispose()=>Releases++;
    }

    [Fact]
    public void CacheNeverEvictsLiveModelsAndReleasesExactlyOnce()
    {
        var a=new BarrelKey(Standard,1,"first");
        var b=a with {Materials="second"};
        var c=a with {Geometry=new(50,2.5f)};
        var cache=new BarrelCache<Resource>(2);
        var first=cache.Acquire(a,_=>new());
        Assert.Same(first,cache.Acquire(a,_=>new()));
        var second=cache.Acquire(b,_=>new());
        cache.Release(a);
        Assert.Throws<InvalidOperationException>(()=>cache.Acquire(c,_=>new()));
        cache.Release(b);
        var third=cache.Acquire(c,_=>new());
        Assert.Equal(1,second.Releases);
        Assert.Equal(0,first.Releases);
        Assert.Equal(2,cache.InUse);
        cache.Release(a);cache.Release(c);
        for(int i=25;i<=100;i++)
        {
            var k=a with {Geometry=new(i,1)};
            cache.Acquire(k,_=>new());
            cache.Release(k);
            Assert.True(cache.Count<=2);
        }
        cache.Dispose();cache.Dispose();
        Assert.Equal(1,first.Releases);
        Assert.Equal(1,third.Releases);
        Assert.Equal(0,cache.Count);
    }
}

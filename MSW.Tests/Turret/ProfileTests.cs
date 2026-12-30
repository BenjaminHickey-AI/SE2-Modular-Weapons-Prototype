using System.Numerics;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using Xunit;

public class ProfileTests
{
    [Fact]
    public void AlternateLimitsReachControlsAndValidation()
    {
        var legacy=TurretProfile.Standard;
        var profile=legacy with {
            SocketCount=1, ReferenceGauge=50,
            Panel=new(20,15,-2,35), Limits=new(20,15,100,80,-2,35),
            Rig=legacy.Rig with { MaxRecoil=.05f, YawPivot=Vector3.UnitX, BarrelStyle="proof" }
        };
        var settings=PanelSettings.DefaultFor(profile,"Proof");
        Assert.True(settings.ValidFor(profile));
        Assert.False((settings with { Traverse=21 }).ValidFor(profile));
        Assert.False(BarrelArchive.ValidFor(profile,new(100,4)));
        var stats=WeaponStats.CalculateFor(profile,new(50,2.5f),[],profile.Limits);
        Assert.Equal(1,stats.Handling);
        var control=new TurretControl(profile);
        control.Configure(stats);
        Assert.Equal(Vector3.UnitX,control.Pose.Housing.Translation);
        Assert.Throws<ArgumentException>(()=>WeaponStats.CalculateFor(profile,settings.Geometry,
            [Upgrade.ThermalJacket,Upgrade.Reinforcement],profile.Limits));
        var key=new BarrelKey(stats.Geometry,stats.Revision,"m");
        Assert.NotEqual(key,key with { BarrelStyle=profile.Rig.BarrelStyle });
    }
}

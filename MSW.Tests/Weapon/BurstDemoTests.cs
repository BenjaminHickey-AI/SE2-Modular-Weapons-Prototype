using ModularShipWeapons.Core;
using MSW.Turrets;
using Xunit;

public sealed class BurstDemoTests
{
    [Fact] public void NineLoadersStopAtFirstOverheatWithoutSwitchingMode()
    {
        var cycle=new FiringCycle{Mode=FireMode.Sustained};
        var heat=new WeaponHeat();
        var feeds=Enumerable.Range(0,9).Select(i=>{
            var f=new Feed{Type=i==8 ? RoundKind.Tracer : RoundKind.AP};
            f.Loaded.Restore(f.Type,200);
            f.SyncUnits(200,0,f.Loaded,n=>n);
            return f;
        }).ToArray();
        var lease=TriggerLease.Start(0);
        for(int ms=0;ms<40000;ms+=10)
        {
            var reading=heat.Step(.01,0,0);
            bool held=lease.Allowed(ms,cycle.State==Recovery.Ready,heat.Overheated);
            cycle.Step(ms*.001,.01,held,100,2000,heat,reading.Rpm(100),feeds,_=>true,true,held);
            if(lease.Finished(cycle.Firing,heat.Overheated))
            {
                Assert.True(heat.Overheated);
                Assert.Equal(2,heat.CoolingHold);
                Assert.Equal(2,cycle.ReloadHold);
                lease=default;
            }
            else lease=lease.Renew(ms);
        }
        // 9 loaders give ~268 RPM. Shot 26 arrives after 5.6 s, net ~2040 HU.
        Assert.Equal(26,cycle.Shots);
        Assert.Equal(FireMode.Sustained,cycle.Mode);
        Assert.Equal(0,heat.Heat);
        Assert.Equal(1800-cycle.Shots*cycle.Cost,feeds.Sum(f=>f.Prepared));
    }

    [Fact] public void CannotRenewAfterExpiryOrFireThroughLock()
    {
        var lease=TriggerLease.Start(100);
        Assert.False(lease.Renew(350).Live(350));
        Assert.False(lease.Allowed(110,true,true));
        Assert.False(lease.Allowed(110,false,false));
        Assert.True(lease.Finished(false,false));
        for(int ms=100;ms<=30100;ms+=50)lease=lease.Renew(ms);
        Assert.False(lease.Live(30100));
    }
}

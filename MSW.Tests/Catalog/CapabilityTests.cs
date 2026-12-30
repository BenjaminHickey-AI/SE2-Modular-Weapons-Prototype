using System.Text.Json;
using MSW.Turrets;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using Xunit;

public class CapabilityTests
{
    private sealed class Delayed : ILoaderBehavior
    {
        public bool CanPresent(in LoaderState state)=>state.Timer<=0;
        public void Advance(ref LoaderState state,double dt)=>state.Timer=Math.Max(0,state.Timer-dt);
        public void Fired(ref LoaderState state)=>state.Timer=2;
    }

    [Fact]
    public void DelayedPresentationDoesNotGoDryOrConsumeExtraUnits()
    {
        var cycle=new FiringCycle();
        var feed=new Feed();
        var stock=new MagazineBalance();
        stock.Restore(RoundKind.AP,100);
        Assert.DoesNotContain("State",JsonSerializer.Serialize(feed));
        feed.Configure(new LoaderProfile { Behavior=new Delayed() });
        feed.SyncUnits(100,0,stock,_=>0);
        var heat=new WeaponHeat();
        ShotEvent? Step(double t,double dt)=>cycle.Step(t,dt,true,100,2000,heat,60,[feed],_=>true);
        Assert.NotNull(Step(0,.01));
        Assert.Null(Step(1,1));
        Assert.True(cycle.Waiting);
        Assert.Equal(Recovery.Ready,cycle.State);
        Assert.Equal(75,stock[RoundKind.AP]);
        Assert.Equal(feed.State,JsonSerializer.Deserialize<Feed>(JsonSerializer.Serialize(feed))!.State);
        Assert.NotNull(Step(2,1));
        Assert.Equal(50,stock[RoundKind.AP]);
    }

    [Fact]
    public void MixedSlotOffsetsAndGroupPower()
    {
        var balance=new MagazineBalance();
        balance.Restore(RoundKind.AP,2300);
        Assert.Equal(1300,MagazineCharge.CaptureUnits(balance,RoundKind.AP,1000,2000)!.Value.Units);
        var a=new WeaponHeat();
        var b=new WeaponHeat();
        a.Pulse(100,10);
        b.Pulse(100,10);
        Assert.Equal(a.Step(.01,2,437.89),b.StepGrouped(.01,[new(300,600,2,437.89)]));
        var mixed=b.StepGrouped(.01,[new(300,600,1,300),new(100,100,1,75)]);
        Assert.Equal(225,mixed.Active);
        Assert.Equal(700,mixed.Demand);
    }
}

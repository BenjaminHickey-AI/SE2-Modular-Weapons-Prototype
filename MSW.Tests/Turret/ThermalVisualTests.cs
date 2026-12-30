using ModularShipWeapons.Core;
using MSW.Turrets;
using Xunit;

public class ThermalVisualTests
{
    [Fact] public void RampAndIndependence()
    {
        var cold=new ThermalSample(0,0,60,100,0,false);
        Assert.Equal(0,cold.Glow);
        Assert.Equal(0,(cold with {Capacity=0}).Glow);
        Assert.Equal(0,(cold with {Heat=double.NaN}).Glow);
        double last=0;
        for(int i=60;i<=100;i++)
        {
            var hot=cold with {Heat=i};
            Assert.InRange(hot.Glow,last,1);
            Assert.Equal(hot.Glow,(hot with {Heat=i*2,Capacity=200}).Glow);
            Assert.True(hot.Finish(11)>=hot.Finish(0));
            last=hot.Glow;
        }
        Assert.Equal(1,last,6);
        Assert.Equal(0,cold.Finish(11));
    }

    [Fact] public void PressureJetStartsTightThenSlowsSpreadsAndDisperses()
    {
        var sample=new ThermalSample(7,16,2040,2000,2040,true);
        foreach(int side in new[]{-1,1})
        foreach(float scale in new[]{.655f,1f})
        {
            var flow=VentStream.Release(sample,scale,side,false);
            var burst=VentStream.Release(sample,scale,side,true);
            var root=flow.At(0);
            Assert.Equal(0,root.Reach);
            Assert.Equal(0,root.Lift);
            Assert.Equal(0,root.Spread);
            Assert.Equal(32,root.Alpha);
            Assert.Equal(32,burst.At(0).Alpha);
            Assert.InRange(root.Size,.02f,.04f);
            var early=flow.At(.04);
            var mid=flow.At(.1);
            var tail=flow.At(.18);
            Assert.True(early.Reach>tail.Reach-flow.At(.14).Reach);
            Assert.True(burst.At(.04).Reach>early.Reach);
            Assert.True(tail.Lift>early.Lift && tail.Size>early.Size*3);
            Assert.True(tail.Alpha<mid.Alpha && mid.Alpha<early.Alpha);
            Assert.Equal(default,flow.At(VentStream.Life));
            Assert.Equal(default,flow.At(-.01));
            var cool=VentStream.Release(sample with {Heat=1600},scale,side,false).At(.1);
            Assert.True(cool.Reach<mid.Reach && cool.Size<mid.Size && cool.Alpha<mid.Alpha);
            Assert.Equal(default,VentStream.Release(sample with {Locked=false},scale,side,false));
            Assert.Equal(default,VentStream.Release(sample with {Heat=0},scale,side,false));
        }
    }

    [Fact] public void SteamEndsWithTheFinalEmissiveBandWhileAlarmStaysLocked()
    {
        var hot=new ThermalSample(1,1,2000,2000,2000,true);
        var cycle=new VentCycle();
        double duration=1,speed=100;
        var bar=new OverheatBar();
        int changes=0;
        for(int i=2000;i>=1200;i-=5)
        {
            var sample=hot with {Heat=i,Time=2001-i};
            var gauge=new Gauge(i,2000);
            var fill=bar.Sample(gauge,true,i==2000);
            Assert.True(fill>0);
            var vapor=ThermalSample.SightVapor(gauge,true,fill);
            bool lit=sample.Finish(ThermalSample.Bands-1)>=2;
            Assert.Equal(lit,vapor>0);
            Assert.Equal(lit,cycle.Observe(sample,true)!=VentCycle.Pulse.None);
            var jet=VentStream.Release(sample,1,1,false);
            if(!lit){Assert.Equal(default,jet);continue;}
            double rate=jet.At(jet.Lifetime*.1).Reach/(jet.Lifetime*.1);
            Assert.True(jet.Lifetime<=duration && rate<=speed+.00001);
            if(sample.LitFraction<1){Assert.True(jet.Lifetime<duration && rate<speed);changes++;}
            Assert.Equal(default,jet.At(jet.Lifetime));
            duration=jet.Lifetime;
            speed=rate;
        }
        Assert.True(changes>10);
        Assert.True(duration<VentStream.Life*.5);
        Assert.Equal(0,ThermalSample.SightVapor(new Gauge(2000,2000),false,1));
    }

    [Fact] public void CoreHoldsPeakAlphaThroughFirstHalfOfTravel()
    {
        var jet=VentStream.Release(new(1,1,2040,2000,2040,true),1,1,false);
        Assert.Equal(32,jet.At(jet.Lifetime*.5).Alpha);
        Assert.InRange(jet.At(jet.Lifetime*.75).Alpha,15,17);
        Assert.InRange(jet.At(jet.Lifetime*.99).Alpha,0,1);
    }

    [Fact] public void ExternalSteamEmitsOncePerFullPressureTickAndTapers()
    {
        Assert.Equal(1d/60,VentStream.Interval(1),9);
        Assert.Equal(1d/60+.0235,VentStream.Interval(.5),9);
        Assert.Equal(1d/60+.047,VentStream.Interval(0),9);
        var cycle=new VentCycle();
        int pulses=0;
        for(int frame=0;frame<60;frame++)
        {
            var sample=new ThermalSample(1,frame/60d,2040,2000,2040,true);
            if(cycle.Observe(sample,true)!=VentCycle.Pulse.None)pulses++;
        }
        Assert.Equal(60,pulses);
    }

    [Fact] public void ExternalJetBudgetAndGating()
    {
        Assert.True(Math.Ceiling(VentStream.Life/VentStream.Interval(1))<=VisualLimits.Pairs);
        Assert.True(VentStream.Interval(.25)>VentStream.Interval(1));
        var cycle=new VentCycle();
        var heat=new ThermalSample(1,1,2040,2000,2040,true);
        Assert.Equal(VentCycle.Pulse.None,cycle.Observe(heat with {Episode=0,Locked=false},true));
        Assert.Equal(VentCycle.Pulse.Pressure,cycle.Observe(heat,true));
        Assert.Equal(VentCycle.Pulse.None,cycle.Observe(heat,true));
        Assert.Equal(VentCycle.Pulse.None,cycle.Observe(heat with {Time=1.016},true));
        Assert.Equal(VentCycle.Pulse.None,cycle.Observe(heat with {Time=1.0166},true));
        Assert.Equal(VentCycle.Pulse.Flow,cycle.Observe(heat with {Time=1.017},true));
        var later=heat with {Time=12};
        Assert.Equal(VentCycle.Pulse.Flow,cycle.Observe(later,true));
        Assert.Equal(VentCycle.Pulse.None,cycle.Observe(later,true));
        Assert.Equal(VentCycle.Pulse.None,cycle.Observe(later with {Locked=false},true));
        Assert.NotEqual(VentStream.Release(heat,1,1,false).At(.15),
            VentStream.Release(heat,1,-1,false).At(.15));
    }

    [Fact] public void EpisodeOnlyAndMidEpisodeJoin()
    {
        VentCycle vents=default,other=default;
        var warm=new ThermalSample(0,0,99,100,0,false);
        Assert.Equal(VentCycle.Pulse.None,vents.Observe(warm));
        Assert.Equal(VentCycle.Pulse.None,other.Observe(warm));
        var hot=new ThermalSample(1,1,105,100,105,true);
        Assert.Equal(VentCycle.Pulse.Pressure,vents.Observe(hot));
        Assert.Equal(VentCycle.Pulse.None,vents.Observe(hot));
        Assert.Equal(VentCycle.Pulse.Flow,new VentCycle().Observe(hot));
        for(int i=1;i<=20;i++)
            Assert.Equal(VentCycle.Pulse.Flow,vents.Observe(hot with {Time=1+i*.1}));
        var cooling=hot with {Time=4,Heat=42,Capacity=200};
        Assert.Equal(.4,cooling.Density);
        Assert.Equal(VentCycle.Pulse.None,vents.Observe(cooling));
        Assert.Equal(VentCycle.Pulse.None,other.Observe(warm with {Time=4}));
        Assert.Equal(VentCycle.Pulse.None,vents.Observe(cooling with {Locked=false,Heat=0}));
        Assert.Equal(VentCycle.Pulse.Pressure,vents.Observe(hot with {Episode=2,Time=5}));
    }

    [Fact] public void ReleaseObstructionAndSupplyLossDoNotVent()
    {
        var cycle=new FiringCycle();
        var heat=new WeaponHeat();
        Feed feed=new();feed.Loaded.Restore(RoundKind.AP,50);feed.Sync(1,0,feed.Loaded,n=>n);
        VentCycle vents=default;
        for(int i=0;i<4;i++)
        {
            cycle.Step(i,.1,i!=1,100,2000,heat,60,[feed],_=>i!=3,i!=2);
            Assert.Equal(VentCycle.Pulse.None,vents.Observe(new(0,i,heat.Heat,2000,0,heat.Overheated)));
        }
        Assert.True(cycle.ReloadHold>0);
    }
}

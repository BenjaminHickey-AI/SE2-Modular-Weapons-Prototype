using ModularShipWeapons.Core;
using MSW.Turrets;
using Xunit;

public class AccuracyTests
{
    private static Accuracy Cold(double length)=>Accuracy.Evaluate(length,0,100,FireControl.Empty,default,0);

    [Theory]
    [InlineData(.5,.430)]
    [InlineData(1,.330)]
    [InlineData(2,.230)]
    [InlineData(4,.150)]
    [InlineData(8,.097)]
    [InlineData(12,.076)]
    public void Barrel(double length,double expected)=>Assert.Equal(expected,Cold(length).Degrees,3);

    [Fact]
    public void OnlyConfiguredGeometryMatters()
    {
        foreach(int gauge in new[]{25,100})
        foreach(var rules in new[]{Tuning.T100,new Tuning(MaxGauge:400,BaseLimit:8)})
        {
            var s=WeaponStats.Calculate(new(gauge,3.5f),[Upgrade.BarrelExtension],PanelSettings.Standard.Limits,rules);
            Assert.Equal(Cold(3.5).Base,Cold(s.Geometry.LocalMuzzle.Length()).Base);
            var shorter=WeaponStats.Calculate(new(gauge,1),s.Installed,s.Base,rules);
            Assert.True(Cold(shorter.Geometry.Length).Base>Cold(s.Geometry.Length).Base);
        }
    }

    [Theory]
    [InlineData(-1,1)]
    [InlineData(0,1)]
    [InlineData(.5,1.03125)]
    [InlineData(.75,1.10546875)]
    [InlineData(1,1.25)]
    [InlineData(2,1.25)]
    public void RelativeHeat(double fraction,double expected)
    {
        foreach(double capacity in new[]{2000d,2500})
            Assert.Equal(expected,Accuracy.Evaluate(1,capacity*fraction,capacity,FireControl.Empty,default,0).HeatFactor);
    }

    [Fact]
    public void TracerOnlyOnCommitAndInclusiveRefresh()
    {
        TracerWindow a=default,b=default;
        var shot=new ShotEvent(1,0,0,RoundKind.Tracer,25);
        Assert.False(a.Active(0));
        a.Commit(shot);
        Assert.True(a.Active(.5));
        Assert.False(a.Active(Math.BitIncrement(.5)));
        Assert.False(b.Active(.25));
        a.Commit(shot with {Time=.25});
        a.Commit(shot with {Time=.5,Type=RoundKind.AP});
        Assert.Equal(.25,a.Remaining(.5));
        var aim=Accuracy.Evaluate(1,50,100,FireControl.Empty.Add(true,true,250),a,.75);
        Assert.Equal(.33*1.03125*.8*.7,aim.Degrees,12);
        Assert.False(a.Active(.750001));
        Assert.Equal(Math.Tan(aim.Degrees*Math.PI/180)*2500,aim.Radius(2500),10);
        Assert.Contains("Max radius",aim.Describe(1,2500));
    }

    [Fact]
    public void DeliveredPerComputer()
    {
        var power=FireControl.Empty;
        foreach(var expected in new[]{.8,.64,.512,.4096,.32768,.262144})
        {
            power=power.Add(true,true,250);
            Assert.Equal(expected,power.Factor,10);
        }
        Assert.Equal(1500,power.Demand);
        var idle=FireControl.Empty.Add(true,false,250);
        Assert.Equal(0,idle.Demand);
        Assert.Equal(.8,idle.Potential);
        Assert.Equal(1,idle.Factor);
        var dark=FireControl.Empty.Add(true,true,0);
        Assert.Equal(1,dark.Factor);
        Assert.Equal(250,dark.Demand);
        Assert.Equal(dark,dark.Add(false,true,250));
        var partial=dark.Add(true,true,125).Add(true,true,250);
        Assert.Equal(.72,partial.Factor,12);
        Assert.Equal(375,partial.Delivered);
        Assert.Equal(2,partial.Powered);
    }

    [Fact]
    public void DemandIncludesIntervalsButNotRecovery()
    {
        var cycle=new FiringCycle();
        var feed=new Feed();
        feed.Loaded.Restore(RoundKind.AP,100);
        feed.Sync(1,0,feed.Loaded,n=>n);
        bool Demand(bool held=true)=>cycle.NeedsControl(held,100,0,2000,[feed],_=>true);
        Assert.False(Demand(false));
        Assert.True(Demand());
        Assert.NotNull(cycle.Step(1,.01,true,100,2000,new(),60,[feed],_=>true));
        Assert.True(Demand());
        Assert.False(cycle.NeedsControl(true,100,2000,2000,[feed],_=>true));
        foreach(var state in new[]{Recovery.FullReload,Recovery.OneShot,Recovery.Cooling})
        {
            cycle.State=state;
            Assert.False(Demand());
        }
    }

    [Fact]
    public void DispersedRayCanHitOwnArmorWithoutCommitting()
    {
        var feed=new Feed();
        feed.Select(RoundKind.Tracer);
        feed.Loaded.Restore(RoundKind.Tracer,100);
        feed.Sync(1,0,feed.Loaded,n=>n);
        var cycle=new FiringCycle{Elapsed=.15,Delay=.1};
        var heat=new WeaponHeat();
        var aim=Cold(1);
        Point3 axis=new(1,0,0);
        var ray=aim.Sample(axis,42,cycle.Shots+1);
        var armor=ray*10;
        bool Blocked(Point3 d)=>FirePath.Obstructed(7,false,(d*10-armor).Length<.001?7:null);
        Assert.False(Blocked(axis));
        Assert.True(Blocked(ray));
        for(int i=0;i<100;i++)
        {
            var retry=aim.Sample(axis,42,cycle.Shots+1);
            Assert.Equal(ray,retry);
            Assert.Null(cycle.Step(i*.01,.01,true,100,2000,heat,60,[feed],_=>true,!Blocked(retry)));
        }
        Assert.Equal(.15,cycle.Elapsed);
        Assert.Equal(.1,cycle.Delay);
        Assert.Equal(0,cycle.Shots);
        Assert.Equal(0,cycle.LastTracerShot);
        Assert.Equal(0,heat.Heat);
        Assert.Equal(100,feed.Prepared);
    }

    [Fact]
    public void ReloadKeepsNextSampleWithoutCarryingSessionPowerOrTime()
    {
        var cycle=new FiringCycle{Shots=123,LastTracerShot=123,Mode=FireMode.Sustained};
        var saved=System.Text.Json.JsonSerializer.Serialize(cycle);
        var restored=System.Text.Json.JsonSerializer.Deserialize<FiringCycle>(saved)!;
        var aim=Cold(2);
        Point3 axis=new(-3,1,.5);
        Assert.Equal(aim.Sample(axis,922,124),aim.Sample(axis,922,restored.Shots+1));
        Assert.Equal(cycle.Mode,restored.Mode);
        Assert.False(aim.Traced);
        Assert.Equal(0,aim.Computers.Demand);
    }

    [Fact]
    public void StableAndUniformInSolidAngle()
    {
        var aim=Cold(.5);
        var id=Accuracy.Weapon(7,1,-2,3);
        Point3 n=new(0,1,0);
        Assert.Equal(aim.Sample(n,id,1),aim.Sample(n,id,1));
        Assert.NotEqual(aim.Sample(n,id,1),aim.Sample(n,Accuracy.Weapon(7,1,-2,4),1));
        int[] cells=new int[32];
        double width=1-Math.Cos(aim.Degrees*Math.PI/180);
        for(int i=1;i<=64000;i++)
        {
            var p=aim.Sample(n,id,i);
            Assert.Equal(1,p.Length,12);
            double u=(1-p.Y)/width;
            Assert.InRange(u,0,1);
            int sector=(int)((Math.Atan2(p.X,p.Z)+Math.PI)*8/Math.Tau)%8;
            cells[Math.Min(3,(int)(4*u))*8+sector]++;
        }
        Assert.All(cells,count=>Assert.InRange(count,1800,2200));
    }
}

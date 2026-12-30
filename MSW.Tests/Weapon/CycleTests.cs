using System.Text.Json;
using ModularShipWeapons.Core;
using MSW.Turrets;
using Xunit;

public sealed class CycleTests
{
    private FiringCycle cycle=new();
    private WeaponHeat heat=new();
    private double time;
    private static Feed Loader(int stock=1000,int ready=0,RoundKind type=RoundKind.AP,int magazines=1)
    {
        var f=new Feed{Type=type};
        f.Loaded.Restore(type,ready);
        f.Sync(magazines,stock-ready,f.Loaded,Take);
        return f;
    }
    private static int Take(int units)=>units;
    private static int Total(Feed feed)=>feed.Stock+feed.Loaded[feed.Type];
    private ShotEvent? Tick(Feed[] feeds,double dt=.1,bool held=true,double capacity=2000,double power=0,
        int gauge=100,Func<int,bool>? available=null)
    {
        var reading=heat.Step(dt,1,power);
        return cycle.Step(time+=dt,dt,held,gauge,capacity,heat,reading.Rpm(gauge),feeds,available??(_=>true));
    }

    [Fact] public void LoadingDebitsCargoAndFiringNeverChargesTwice()
    {
        int cargo=1000,calls=0;
        var f=new Feed();
        f.Sync(2,cargo,f.Loaded,n=>{calls++;cargo-=n;return n;});
        Tick([f],2.5,false);
        Assert.Equal(975,cargo);
        Assert.Equal(25,f.Prepared);
        Tick([f],97.5,false);
        Assert.Equal(0,cargo);
        Assert.Equal(1000,f.Prepared);
        for(int i=0;i<11;i++)Assert.NotNull(Tick([f],2));
        Assert.Equal(725,f.Prepared);
        Assert.Equal(725,f.Loaded[RoundKind.AP]);
        Assert.Equal(0,cargo);
        Assert.Equal(2,calls);
    }

    [Fact] public void FailedAndPartialWithdrawalsDoNotManufactureReadyRounds()
    {
        var f=new Feed();
        f.Sync(1,1000,f.Loaded,_=>0);
        Tick([f],10,false);
        Assert.Equal(0,f.Prepared);
        f.Sync(1,1000,f.Loaded,_=>7);
        Tick([f],10,false);
        Assert.Equal(7,f.Prepared);
        Assert.Null(Tick([f]));
        f.Sync(1,18,f.Loaded,Take);
        Assert.NotNull(Tick([f],1.8));
        Assert.Equal(0,Total(f));
    }

    [Fact] public void LegacyReservationIsNotRestoredOnTopOfCargo()
    {
        var f=JsonSerializer.Deserialize<Feed>("""{"Prepared":725,"Type":0,"Work":0}""")!;
        Assert.Equal(0,f.Prepared);
        f.Sync(2,725,f.Loaded,Take);
        Tick([f],72.5,false);
        Assert.Equal(725,f.Prepared);
        Assert.Equal(0,f.Stock);
        var checkpoint=JsonSerializer.Deserialize<Feed>(JsonSerializer.Serialize(f))!;
        Assert.Equal(0,checkpoint.Prepared);
        Assert.Equal(0,checkpoint.Loaded[RoundKind.AP]);
    }

    [Fact] public void StoredAmmunitionStaysTypedThroughDisconnectAndSwitch()
    {
        var f=Loader(1000);
        Tick([f],10,false);
        f.Select(RoundKind.HE);
        f.Sync(1,1000,f.Loaded,Take);
        Tick([f],10,false);
        Assert.Equal(75,f.Prepared);
        Assert.Equal(100,f.Loaded[RoundKind.AP]);
        f.Select(RoundKind.AP);
        f.Sync(0,900,f.Loaded,Take);
        Tick([f],1,false);
        Assert.Equal(0,f.Prepared);
        f.Sync(1,900,f.Loaded,Take);
        Assert.Equal(100,f.Prepared);
        Assert.Equal(75,f.Loaded[RoundKind.HE]);
        Assert.Equal(1000,Total(f));
    }

    [Theory]
    [InlineData(RoundKind.AP)]
    [InlineData(RoundKind.HE)]
    [InlineData(RoundKind.Tracer)]
    public void AutomaticLoaderLocksOnPartialBalanceAndReleasesAtZero(RoundKind kind)
    {
        var feed=Loader(25,0,kind);
        var next=(RoundKind)(((int)kind+1)%3);
        int[] cargo=new int[3];
        Assert.Null(feed.Loaded.Choose(kind,cargo));
        cargo[(int)kind]=25;
        Assert.Equal(kind,feed.Loaded.Choose(next,cargo));
        feed.Load(feed.Seconds(1));
        Assert.Equal(1,feed.Prepared);
        cargo[(int)kind]=0;
        cargo[(int)next]=100;
        Assert.Equal(kind,feed.Loaded.Choose(next,cargo));
        feed.Sync(0,0,feed.Loaded,Take);
        Assert.Equal(0,feed.Prepared);
        Assert.Equal(kind,feed.Loaded.Choose(next,cargo));
        feed.Sync(1,24,feed.Loaded,Take);
        feed.Load(10);
        Assert.Equal(kind,Tick([feed])!.Value.Type);
        Assert.Null(feed.Loaded.Locked(kind));
        Assert.Equal(next,feed.Loaded.Choose(kind,cargo));
        feed.Select(next);
        feed.Sync(1,100,feed.Loaded,Take);
        feed.Load(10);
        Assert.True(feed.Prepared>0);
        Assert.Equal(next,feed.Loaded.Locked(kind));
        Assert.Equal(0,feed.Loaded[kind]);
    }

    [Fact] public void AutomaticLoaderRespectsLegacyBalancesBeforeMixedCargo()
    {
        var f=Loader(25,25,RoundKind.HE);
        f.Loaded.Restore(RoundKind.Tracer,50);
        int[] cargo=[100,100,100];
        Assert.Equal(RoundKind.HE,f.Loaded.Choose(f.Type,cargo));
        Tick([f]);
        Assert.Equal(RoundKind.Tracer,f.Loaded.Choose(f.Type,cargo));
        Assert.Equal(50,f.Loaded[RoundKind.Tracer]);
        Assert.Equal(RoundKind.AP,new MagazineBalance().Choose(RoundKind.Tracer,cargo));
    }

    [Fact] public void TableAndIntermediate()
    {
        var table=new AmmoBalance();
        Assert.Equal(new[]{5,10,25,50,100,200,250,1000},new[]{25,50,100,150,200,250,300,400}.Select(table.Cost));
        Assert.Equal(18,table.Cost(75));
        Assert.Equal(8,new AmmoBalance((25,5),(35,10)).Cost(30));
        Assert.Throws<ArgumentException>(()=>new AmmoBalance((10,15),(11,10)));
        for(int i=26;i<=400;i++)Assert.True(table.Cost(i)>=table.Cost(i-1));
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(64)]
    [InlineData(65)]
    public void Scaling(int count)
    {
        var expected=count<=8?count:8+8*Math.Log(Math.Min(count,64)/8d);
        Assert.Equal(expected,Rates.Scale(count),8);
        Assert.Equal(30*expected,Rates.For(100,60,count).Mechanical,8);
        var feeds=Enumerable.Range(0,count).Select(_=>Loader(0)).ToArray();
        Tick(feeds);
        Assert.Equal(Rates.For(100,60,count),cycle.Nominal);
        if(count>64)
        {
            feeds[64]=Loader(1000,1000);
            Assert.Null(Tick(feeds));
            Assert.Equal(1000,feeds[64].Prepared);
        }
    }

    [Fact] public void ParallelLoadCapacityOnly()
    {
        Feed[] f=[Loader(5000),Loader(5000,magazines:3),Loader(type:RoundKind.HE),Loader(type:RoundKind.Tracer)];
        Tick(f,10,false);
        Assert.Equal(new[]{100,100,75,50},f.Select(x=>x.Prepared));
        Assert.Equal(6000,f[1].Capacity);
        Assert.Equal(2.5,f[0].Seconds(25));
        Assert.Equal(5,f[3].Seconds(25));
        var rates=cycle.Nominal;
        f[0].Select(RoundKind.Tracer);
        Tick(f,.1,false);
        Assert.Equal(rates,cycle.Nominal);
    }
    [Fact] public void DeterministicMixedAndMissing()
    {
        Feed[] f=[Loader(50,50),Loader(2,2),Loader(100,100,RoundKind.Tracer),Loader(100,100,RoundKind.HE)];
        var seq=Enumerable.Range(0,6).Select(_=>Tick(f,1)!.Value.Type).ToArray();
        Assert.Equal(new[]{RoundKind.AP,RoundKind.Tracer,RoundKind.HE,RoundKind.AP,RoundKind.Tracer,RoundKind.HE},seq);
        Assert.Equal(5,cycle.LastTracerShot);
        Assert.Equal(102,f.Sum(Total));
    }
    [Fact] public void FullCycleConservationWithIntermediateGauges()
    {
        Feed[] f=[Loader(1000,1000),Loader(1000,1000,RoundKind.HE),Loader(1000,1000,RoundKind.Tracer)];
        int spent=0;
        for(int i=0;i<2000;i++)
        {
            int gauge=25+i%76;
            cycle.Mode=i%2==0?FireMode.Burst:FireMode.Sustained;
            if(Tick(f,.3,i%7!=0,gauge:gauge) is {} shot)spent+=shot.Units;
            Assert.Equal(3000,spent+f.Sum(Total));
            Assert.All(f,x=>Assert.InRange(x.Prepared,0,x.Capacity));
        }
        Assert.True(spent>2985);
    }

    [Fact] public void ModeToggleCannotShortenSustainedInterval()
    {
        cycle.Mode=FireMode.Sustained;
        Feed[] f=[Loader(1000,1000),Loader(1000,1000),Loader(1000,1000),Loader(1000,1000)];
        Tick(f);
        cycle.Mode=FireMode.Burst;
        Assert.Null(Tick(f,.5));
        Assert.NotNull(Tick(f,.5));
    }

    [Fact] public void UnavailableFeedsAreSkipped()
    {
        Feed[] f=[Loader(100,100),Loader(100,100)];
        Assert.Equal(1,Tick(f,available:i=>i==1)!.Value.Loader);
        Assert.Null(Tick(f,1,available:_=>false));
        Assert.Equal(1,cycle.Shots);
        Assert.Equal(175,f.Sum(Total));
    }
    [Fact] public void RepeatedThermalBurstsRequireZeroEvenAfterToggle()
    {
        Feed[] f=[Loader(1000,500),Loader(500,500),Loader(500,500),Loader(500,500)];
        for(int i=0;i<3;i++)
        {
            Assert.NotNull(Tick(f,.5,capacity:150));
            Assert.NotNull(Tick(f,.5,capacity:150));
            Assert.Equal(Recovery.Cooling,cycle.State);
            cycle.Mode=FireMode.Sustained;
            Assert.Null(Tick(f,2,false,150));
            Assert.Equal(150,heat.Heat);
            Assert.Null(Tick(f,1,false,150));
            cycle.Mode=FireMode.Burst;
            Assert.Null(Tick(f,.49,capacity:150));
            Assert.True(heat.Heat>0);
            Assert.Equal(Recovery.Cooling,cycle.State);
        }
        Assert.Equal(6,cycle.Shots);
    }
    [Fact] public void DepletionWinsAndWaitsForFullOrExhausted()
    {
        Feed[] f=[Loader(2500,25),Loader(12,12)];
        Tick(f,capacity:100);
        Assert.Equal(Recovery.FullReload,cycle.State);
        cycle.Mode=FireMode.Sustained;
        Assert.Null(Tick(f,102,false));
        Assert.NotNull(Tick(f,100));
        Assert.Equal(1975,f[0].Prepared);
        Assert.Equal(12,f[1].Prepared);
    }
    [Fact] public void PartialSupplyDoesNotDeadlock()
    {
        Feed[] f=[Loader(60,25),Loader(0)];
        Tick(f);
        Assert.Null(Tick(f,5));
        Assert.NotNull(Tick(f,.5));
        Assert.Equal(10,f[0].Prepared);
        Assert.Null(Tick(f,60));
        f[0].Sync(1,15,f[0].Loaded,Take);
        Assert.NotNull(Tick(f,1.5));
    }
    [Fact] public void SustainedSingleShotAndPowerChanges()
    {
        cycle.Mode=FireMode.Sustained;
        Feed[] f=[Loader(1000,25),Loader(0),Loader(0),Loader(0)];
        Tick(f);
        Assert.Equal(Recovery.OneShot,cycle.State);
        // Supply all four before the recovery shot sets the next delay.
        f[1]=Loader(900,900); f[2]=Loader(900,900); f[3]=Loader(900,900);
        Assert.NotNull(Tick(f,4.5));
        f[0]=Loader(900,900);
        Assert.Null(Tick(f,.49,power:600));
        Assert.NotNull(Tick(f,.01,power:600));
        Assert.Null(Tick(f,.5));
        Assert.NotNull(Tick(f,.5));
    }
    [Fact] public void TriggerInterruptionUsesOnlyIdleTime()
    {
        Feed[] f=[Loader(1000,100)];
        Tick(f);
        Assert.Null(Tick(f,.2));
        Assert.Equal(75,f[0].Prepared);
        Tick(f,.2,false);
        Assert.Equal(75,f[0].Prepared);
        Assert.Equal(1.8,cycle.ReloadHold,6);
        Assert.Null(Tick(f,1.59));
        Assert.NotNull(Tick(f,.01));
    }
    [Theory]
    [InlineData(25)]
    [InlineData(100)]
    public void OverheatLocksBothCoolingPathsAndReloadEvenOnLastShot(int ready)
    {
        Feed[] feeds=[Loader(500,ready)];
        Assert.NotNull(Tick(feeds,capacity:100));
        Assert.True(heat.Overheated);
        Assert.Equal(2,cycle.ReloadHold);
        for(int i=0;i<120;i++)Assert.Null(Tick(feeds,1d/60,true,100,600));
        Assert.Equal(100,heat.Heat,6);
        Assert.Equal(ready-25,feeds[0].Prepared);
        Assert.Equal(0,feeds[0].Work,6);
        Assert.Null(Tick(feeds,.1,false,100,600));
        Assert.Equal(60,heat.Heat,6);
        Assert.Equal(ready-24,feeds[0].Prepared);
        Assert.True(heat.Overheated);
        Tick(feeds,.16,false,100,600);
        Assert.False(heat.Overheated);
    }

    [Fact] public void RestoreAndLargeStepUseOnlyTimeBeyondHeatHold()
    {
        heat.Pulse(100,2);
        heat.CheckCapacity(150);
        heat.Step(.5,0,0);
        heat=JsonSerializer.Deserialize<WeaponHeat>(JsonSerializer.Serialize(heat))!;
        heat.CheckCapacity(150);
        Assert.Equal(1.5,heat.CoolingHold);
        heat.StepGrouped(1.75,[new(300,600,1,600)]);
        Assert.Equal(100,heat.Heat);
        Assert.True(heat.Overheated);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InterruptionStopsAllLoadersOnce(bool obstruction)
    {
        Feed[] feeds=[Loader(500,100),Loader(500,100)];
        Assert.NotNull(Tick(feeds));
        cycle.Step(time+=.1,.1,true,100,2000,heat,60,feeds,_=>obstruction,!obstruction);
        Assert.False(cycle.Firing);
        Assert.Equal(1.9,cycle.ReloadHold,6);
        Tick(feeds,cycle.ReloadHold,false);
        Assert.Equal(175,feeds.Sum(f=>f.Prepared));
        Tick(feeds,.2,false);
        Assert.Equal(77,feeds[0].Prepared);
        Assert.Equal(102,feeds[1].Prepared);
    }

    [Fact] public void DisconnectAndRestoreOnlyNativeBalance()
    {
        var f=Loader(4000,3500,magazines:2);
        f.Sync(1,500,f.Loaded,Take);
        Assert.Equal(2000,f.Prepared);
        Tick([f]);
        Tick([],2);
        Assert.Equal(3975,Total(f));
        f.Sync(2,500,f.Loaded,Take);
        Tick([f],3,false);
        Assert.Equal(3505,f.Prepared);
        f.Sync(2,0,f.Loaded,Take);
        Assert.Equal(3505,f.Prepared);
        Assert.NotNull(Tick([f]));
    }
    [Fact] public void SaveRoundTripAndTypeChangesCannotMintStock()
    {
        var f=Loader(1000,25,RoundKind.HE);
        Tick([f]);
        Tick([f],.1,false);
        T Copy<T>(T v)=>JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v))!;
        f=Copy(f);
        heat=Copy(heat);
        cycle=Copy(cycle);
        Assert.Equal(0,f.Stock);
        Assert.Equal(0,f.Work);
        Assert.Equal(1.9,cycle.ReloadHold,6);
        Assert.Equal(90,heat.Heat);
        Assert.Equal(Recovery.FullReload,cycle.State);
        f.Sync(1,975,f.Loaded,Take);
        Tick([f],2,false);
        Assert.Equal(.75,f.Work,6);
        Tick([f],.1,false);
        Assert.Equal(1,f.Prepared);
        f.Select(RoundKind.AP);
        f.Sync(1,0,f.Loaded,Take);
        Assert.Equal(0,f.Prepared);
        f.Select(RoundKind.HE);
        f.Sync(1,974,f.Loaded,Take);
        Tick([f],200,false);
        Assert.Equal(975,f.Prepared);
        Assert.Equal(1000,25+Total(f));
    }
}

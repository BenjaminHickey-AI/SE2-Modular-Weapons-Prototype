using System.Diagnostics;
using ModularShipWeapons.Core;
using MSW.Turrets;
using Xunit;
using Xunit.Abstractions;

public class ProjectileTests(ITestOutputHelper output)
{
    private sealed class Scene : IFlightWorld
    {
        public Point3 Acceleration,End;
        public int Queries,Failures;
        public bool FailNext;
        public void QueryFailed(Exception error)=>Failures++;
        public double[] Walls=[];
        public Point3 Gravity(Point3 p,long probe)=>Acceleration;
        public Contact? Sweep(Point3 a,Point3 b)
        {
            Queries++;
            if(FailNext){FailNext=false;throw new InvalidOperationException();}
            double best=double.PositiveInfinity;
            foreach(double x in Walls)
                if(x>=a.X && x<=b.X && FirePath.Closer((x-a.X)/(b.X-a.X),(best-a.X)/(b.X-a.X)))best=x;
            return double.IsFinite(best)?new(new(best,0,0),new(-1,0,0),12,34,7):null;
        }
        public void Segment(long id,in Launch source,Point3 a,Point3 b,double seconds)=>End=b;
    }
    private static Launch Round(long weapon=1,long number=1)=>new(7,weapon,25,
        new(number,1,0,RoundKind.Tracer,5),0xff7700,default,new(1,0,0),default,Ballistics.Standard.At(25));

    [Theory]
    [InlineData(RoundKind.AP,false)]
    [InlineData(RoundKind.HE,false)]
    [InlineData(RoundKind.Tracer,true)]
    public void OnlyTracerShotsUseTrailsRegardlessOfTurretColor(RoundKind kind,bool trail)
    {
        var shot=Round();
        var round=shot with {Shot=shot.Shot with {Type=kind},Color=0xFF5500};
        Assert.Equal(trail,round.IsTracer);
        Assert.Equal(trail,(round with {Color=0x00FF55}).IsTracer);
    }

    [Fact] public void AnchorsAndInterpolation()
    {
        Assert.Equal(new Ballistics(1300,2250),Ballistics.Standard.At(75));
        Assert.Equal(new Ballistics(575,4750),Ballistics.Standard.At(350));
        Assert.Equal(new Ballistics(500,5000),Ballistics.Standard.At(400));
        Assert.Equal(new Ballistics(700,750),new BallisticTable((25,800,500),(75,600,1000)).At(50));
    }
    [Fact] public void SweepsThinTargetAndPreservesSourceOnReentry()
    {
        var sim=new Projectiles();
        var scene=new Scene();
        var round=Round();
        Impact? hit=null;
        sim.Impacted+=i=>hit=i;
        sim.Spawn(round);
        sim.Step(.01,scene);
        scene.Walls=[31,17.001,17];
        sim.Step(.01,scene);
        Assert.Equal(0,sim.Count);
        Assert.Equal(round,hit!.Value.Source);
        Assert.Equal(new Contact(new(17,0,0),new(-1,0,0),12,34,7),hit.Value.Hit);
        Assert.Equal(1+17d/1600,hit.Value.Time,8);
        Assert.Equal(1600,hit.Value.Incoming.X);
    }
    [Theory]
    [InlineData(200)]
    [InlineData(-200)]
    public void MovingPlatformClipsBeforeQuery(double speed)
    {
        var sim=new Projectiles();
        var scene=new Scene{Walls=[1500+speed*.9375+.01]};
        sim.Impacted+=_=>Assert.Fail("Hit beyond range");
        sim.Spawn(Round() with {Inherited=new(speed,12,0)});
        sim.Step(1,scene);
        Assert.Equal(new Point3(1500+speed*.9375,11.25,0),scene.End);
        Assert.Equal(0,sim.Count);
    }
    [Fact] public void DispersedVelocityBeforeInheritance()
    {
        var scene=new Scene();
        var sim=new Projectiles();
        var launch=Round();
        var aim=Accuracy.Evaluate(1,0,100,FireControl.Empty,default,0);
        var direction=aim.Sample(launch.Direction,12,1);
        var ship=new Point3(-50,21,4);
        sim.Spawn(launch with {Direction=direction,Inherited=ship});
        sim.Step(.01,scene);
        var relative=scene.End*100-ship;
        Assert.Equal(launch.Profile.Speed,relative.Length,9);
        Assert.Equal(0,(relative-direction*launch.Profile.Speed).Length,9);
    }

    [Fact] public void GravityAndLifetime()
    {
        var sim=new Projectiles();
        var scene=new Scene{Acceleration=new(0,-10,0)};
        sim.Spawn(Round() with {Profile=new(1,100000)});
        sim.Step(2,scene);
        Assert.Equal(new Point3(2,-20,0),scene.End);
        sim.Step(25,scene);
        Assert.Equal(20,scene.End.X);
        Assert.Equal(0,sim.Count);
    }
    [Fact] public void IndependentWeaponsAndUnload()
    {
        var sim=new Projectiles();
        Assert.True(sim.Spawn(Round()));
        Assert.True(sim.Spawn(Round(2)));
        Assert.False(sim.Spawn(Round()));
        Assert.Equal(2,sim.Count);
        var scene=new Scene{FailNext=true};
        sim.Step(.01,scene);
        Assert.Equal(1,scene.Failures);
        Assert.Equal(1,sim.Count);
        Assert.Equal(16,scene.End.X);
        sim.Clear();
        Assert.Equal(0,sim.Count);
        Assert.True(sim.Spawn(Round()));
    }
    [Fact] public void DeniedFireDoesNotCommitOrBankShots()
    {
        Assert.True(FirePath.Obstructed(7,true,8));
        Assert.True(FirePath.Obstructed(7,false,7));
        Assert.False(FirePath.Obstructed(7,false,8));
        Assert.False(FirePath.Obstructed(7,false,null));
        var heat=new WeaponHeat();
        var feed=new Feed();
        feed.Loaded.Restore(RoundKind.AP,100);
        feed.Sync(1,0,feed.Loaded,n=>n);
        var cycle=new FiringCycle();
        ShotEvent? Step(bool allowed)=>cycle.Step(1,.01,true,100,2000,heat,60,[feed],_=>true,allowed);
        for(int i=0;i<500;i++)Assert.Null(Step(false));
        Assert.Equal(100,feed.Prepared);
        Assert.Equal(0,heat.Heat);
        Assert.Equal(0,cycle.Delay);
        Assert.NotNull(Step(true));
        Assert.Null(Step(true));
        Assert.Equal(75,feed.Prepared);
    }
    [Fact] public void MechanicalCadenceAtSixtyTicks()
    {
        var feeds=Enumerable.Range(0,64).Select(_=>{
            var f=new Feed();
            f.Loaded.Restore(RoundKind.AP,1000);
            f.Sync(1,0,f.Loaded,n=>n);
            return f;
        }).ToArray();
        var cycle=new FiringCycle();
        var heat=new WeaponHeat();
        for(int i=0;i<3600;i++)
            cycle.Step(i/60d,1d/60,true,25,1e9,heat,1e9,feeds,_=>true);
        Assert.InRange(Math.Abs(cycle.Shots-Rates.For(25,0,64).Mechanical),0,1);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(64)]
    public void FlightBenchmark(int loaders)
    {
        const int guns=8,ticks=3600;
        var sim=new Projectiles();
        var scene=new Scene();
        double rpm=Rates.For(25,0,loaders).Mechanical;
        long fired=0;
        int peak=0;
        var watch=Stopwatch.StartNew();
        for(int tick=0;tick<ticks;tick++)
        {
            sim.Step(1d/60,scene);
            if(fired<=(long)(tick*rpm/3600))
            {
                fired++;
                for(int i=0;i<guns;i++)sim.Spawn(Round(i,fired));
            }
            peak=Math.Max(peak,sim.Count);
        }
        watch.Stop();
        output.WriteLine($"{guns} x {loaders} loaders, {rpm:F1} RPM, {guns*fired} launches, peak {peak}, {scene.Queries} sweeps in {watch.Elapsed.TotalMilliseconds:F2} ms");
        Assert.InRange(peak,100,400);
    }
}

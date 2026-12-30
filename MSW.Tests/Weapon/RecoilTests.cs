using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using System.Text.Json;
using Xunit;
using static ModularShipWeapons.Core.Cell;

public sealed class RecoilTests
{
    static readonly ComponentDef Box=ComponentCatalog.Current.ByKey["MSW_RecoilAbsorber"];
    static readonly RecoilLoad Base=new(TurretProfile.Standard.Recoil,1);

    [Theory]
    [InlineData(0,2,87.5)]
    [InlineData(1,10,6.25)]
    [InlineData(2,42,25)]
    [InlineData(3,0,0)]
    public void ContinuousBurst(int count,int first,double expected)
    {
        var load=Base;
        for(int i=0;i<count;i++)load=load.Add(Box.Absorber!.Value);
        var state=new RecoilState();
        for(int n=1;n<=10000;n++)
        {
            state.Settle(load.Buffer,n==1?0:.25);
            double overflow=state.Commit(n,load.Shot(100),load.Buffer);
            if(n==first){Assert.Equal(expected,overflow);return;}
            Assert.Equal(0,overflow);
        }
        Assert.Equal(0,first);
    }

    [Fact]
    public void DampersAndTiming()
    {
        var stats=WeaponStats.Calculate(new(100,2.5f),[Upgrade.RecoilDamper,Upgrade.RecoilDamper],AimLimits.T100);
        Assert.Equal(81,(Base with { Factor=stats.Recoil }).Shot(100),9);
        Assert.Equal(90,Base.Shot(100)*Tuning.T100.Damper,8);
        Assert.Equal(new RecoilSpec(500,125),Box.Absorber!.Value);
        Assert.Equal(30,Base.FreeRpm(100));
        Assert.Equal(0,Base.FreeRpm(200));
        Assert.True(double.IsPositiveInfinity((Base with { Factor=0 }).FreeRpm(100)));
        var load=Base.Add(Box.Absorber!.Value);
        var a=new RecoilState{Stored=1000};
        var b=JsonSerializer.Deserialize<RecoilState>("{}")!;
        Assert.Equal(0,b.Stored);
        b.Commit(1,1000,load.Buffer);
        for(int i=0;i<60;i++)a.Settle(load.Buffer,1d/60);
        b.Settle(load.Buffer,1);
        Assert.Equal(a.Stored,b.Stored,8);
        b=JsonSerializer.Deserialize<RecoilState>(JsonSerializer.Serialize(b))!;
        Assert.Equal(425,b.Stored);
        Assert.Equal(0,b.Commit(1,1000,load.Buffer));
        Assert.Equal(425,b.Stored);
        b.Settle(Base.Buffer,0);
        Assert.Equal(100,b.Stored);
        Assert.Equal(425,a.Stored,8);
        b.Settle(Base.Buffer,5);
        Assert.Equal(0,b.Stored);
    }

    [Fact]
    public void IndependentShotsAndOffsetMount()
    {
        var left=new RecoilState();
        var right=new RecoilState();
        left.Commit(1,100,Base.Buffer);
        left.Settle(Base.Buffer,.25);
        Assert.Equal(0,right.Commit(1,100,Base.Buffer));
        Assert.Equal(87.5,left.Commit(2,100,Base.Buffer));
        Assert.Equal(0,left.Commit(2,100,Base.Buffer));
        var mount=new Point3(30,2,5);
        var bore=new Point3(0,0,2);
        Assert.Null(RecoilKick.Create(false,mount,bore,100));
        Assert.Null(RecoilKick.Create(true,mount,bore,0));
        Assert.Null(RecoilKick.Create(true,mount,default,100));
        var kick=RecoilKick.Create(true,mount,bore,100)!.Value;
        Assert.Equal(mount,kick.Point);
        Assert.Equal(new Point3(0,0,-1000),kick.Impulse);
        Assert.Equal(.01,kick.Impulse.Length/100000,9);
    }

    [Fact]
    public void BlockedShotCannotCommit()
    {
        var cycle=new FiringCycle();
        var balance=new MagazineBalance();
        balance.Restore(RoundKind.AP,2000);
        var feed=new Feed();
        feed.Sync(1,0,balance,_=>0);
        Assert.Null(cycle.Step(1,.25,true,100,1000,new(),240,[feed],_=>true,false));
        Assert.Equal(0,cycle.Shots);
        Assert.Equal(2000,feed.Prepared);
    }

    [Theory]
    [InlineData(25,.020)]
    [InlineData(50,.040)]
    [InlineData(75,.070)]
    [InlineData(100,.100)]
    [InlineData(200,.200)]
    [InlineData(400,.400)]
    public void BarrelReturns(int gauge,double stroke)
    {
        foreach(var seconds in new[]{.025,.25,2})
        {
            var motion=new BarrelMotion(0,seconds,gauge);
            double peak=Math.Min(.1,.15*seconds);
            Assert.Equal(0,motion.Travel(0,1));
            Assert.Equal(stroke,motion.Travel(peak,1),6);
            Assert.Equal(Math.Min(.14,stroke),motion.Travel(peak,.14f),6);
            Assert.Equal(0,motion.Travel(seconds,.14f));
            Assert.Equal(0,motion.Travel(10,.14f));
        }
    }

    [Fact]
    public void TwoRunsCannotShareOrBridgeThroughAnAbsorber()
    {
        var n=new Network(ComponentCatalog.Current.Parts);
        void AddRun(string id,int z,int length)
        {
            n.Put(new("g",id,ModuleCatalog.Turret.Part.Key,new(-2,4*(length-1),z-2)));
            for (int i=0;i<length;i++)
                n.Put(new("g",id+i,ProductionCatalog.Spine,new(0,4*(i-1),z)));
        }
        AddRun("first",0,3);
        n.Put(new("g","box",Box.Part.Key,new(0,3,4),new(-Y,X,Z)));
        n.Flush();
        Assert.Single(n.Graphs["first"].Absorbers);
        AddRun("second",6,4);
        n.Flush();
        Assert.All(n.Graphs.Values,g=>Assert.Empty(g.Absorbers));
        n.Remove("second");
        n.Flush();
        Assert.Single(n.Graphs["first"].Absorbers);
    }

    [Fact]
    public void RepairSplitOverlapAndRemoval()
    {
        foreach(var r in Rotation.All)
        foreach(bool fin in new[]{true,false})
        {
            var network=new Network(ComponentCatalog.Current.Parts);
            var a=new PlacedPart("g","a",ProductionCatalog.Spine,default,r);
            var b=a with {Id="b",At=r.Apply(-Y*4)};
            var box=new PlacedPart("g","box",Box.Part.Key,r.Apply(new(fin?2:0,3,4)),
                new(r.Apply(-Y),r.Apply(fin?Z:X),r.Apply(fin?-X:Z)));
            network.Put(new("g","h",ModuleCatalog.Turret.Part.Key,r.Apply(new(-2,8,-2)),r));
            network.Put(a with {Id="upper",At=r.Apply(Y*4)});
            network.Put(a); network.Put(b); network.Put(box);
            void Verify(bool connected)
            {
                network.Flush();
                var g=network.Graphs["h"];
                Assert.True(g.Safe,string.Join(" ",g.Issues));
                Assert.Equal(connected?1:0,g.Absorbers.Length);
                Assert.Equal(connected,g.Active.Contains("box"));
                Assert.DoesNotContain(g.Edges,e=>e.To=="box");
            }
            Verify(true);
            network.Put(b with {Functional=false}); Verify(false);
            network.Put(b); Verify(true);
            network.Put(a with {Grid="split"}); Verify(false);
            network.Put(a); Verify(true);
            network.Put(box with {Id="other",At=box.World(fin?Y:Z)}); Verify(false);
            network.Remove("other"); Verify(true);
            network.Remove("b"); Verify(false);
        }
    }
}

using System.Numerics;
using MSW.Turrets;
using Xunit;
using ModularShipWeapons.Core;

public class GunnerTests
{
    private static readonly Viewport view=new(40,20,1600,900,.5625f,1,.1f);
    private static OpticalContact Target(long id,float x,float z=-10) =>
        new(id,"Grid",-z,new(x,0,z),Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
    private static Accuracy Aim(double heat,TracerWindow window=default,double now=0) =>
        Accuracy.Evaluate(5,heat,100,FireControl.Empty.Add(true,true,250),window,now);

    [Fact] public void OffsetRollZoomAndParallax()
    {
        Assert.Equal(new Vector2(840,470),view.Project(new(0,0,-10)));
        Assert.Equal(new Vector2(885,380),view.Project(new(1,2,-10)));
        var rolled=Vector3.Transform(new Vector3(1,0,-10),Quaternion.CreateFromAxisAngle(Vector3.UnitZ,MathF.PI/2));
        Assert.Equal(425,view.Project(rolled).Y,.001f);
        var zoom=view with {M11=1.125f,M22=2};
        Assert.Equal(930,zoom.Project(new(1,0,-10)).X,.001f);
        Assert.True(zoom.Project(new(1,0,-14)).X<930);
        var wide=view with { Width=3200,M11=.28125f };
        Assert.Equal(1,wide.Scale);
        Assert.Equal(1685,wide.Project(new(1,0,-10)).X,.001f);
        Assert.Equal(.5f,(view with {Width=800,Height=450}).Scale);
        Assert.True(float.IsNaN(view.Project(Vector3.UnitZ).X));
    }

    [Fact] public void BoundsClipCrossingsAndRejectBehindOrOffscreen()
    {
        Assert.False(view.Bounds(Target(1,0,2),out _));
        Assert.False(view.Bounds(Target(1,50),out _));
        Assert.True(view.Bounds(Target(1,0,-.3f),out var huge));
        Assert.Equal(new ScreenBox(40,20,1640,920),huge);
        Assert.True(view.Bounds(Target(1,1),out var a));
        Assert.True(view.Bounds(Target(1,2),out var b));
        Assert.True(a.Left<b.Left);
    }

    [Fact] public void StableFocusHysteresisSingleSweepAndImmediateLoss()
    {
        var t=new ContactTracker();
        var pip=new Vector2(840,470);
        var a=Target(1,0);
        var b=Target(2,0,-12);
        Assert.Equal(1,t.Update([b,a],view,pip,.1f,false)[0].Grid.Id);
        Assert.Equal(1,t.Update([b,a],view,pip,.2f,false)[0].Scan);
        Assert.Equal(1,t.Update([b,a],view,pip,.05f,false)[0].Scan);
        var edge=Target(1,5.5f);
        Assert.False(t.Update([edge],view,pip,.016f,false)[0].Leaving);
        var fade=t.Update([Target(1,7)],view,pip,.07f,false)[0];
        Assert.True(fade.Leaving);
        Assert.Equal(.5f,fade.Fade,.001f);
        Assert.Null(t.Update([],view,pip,.001f,false)[0].Grid.Name);
        t.Reset();
        Assert.Null(t.Update([edge],view,pip,.1f,false)[0].Grid.Name);
        Assert.Equal(1,t.Update([a],view,pip,0,true)[0].Fade);
    }

    [Theory]
    [InlineData(0,22)]
    [InlineData(75,37.1875)]
    [InlineData(100,58)]
    public void HeatIndependentOfPowerBarrelAndTracer(double heat,double expected)
    {
        var window=new TracerWindow();
        window.Commit(new(1,0,0,RoundKind.AP,25));
        window.Commit(new(2,0,0,RoundKind.HE,25));
        var plain=Aim(heat,window);
        Assert.Equal(expected,Instruments.Radius(plain),7);
        Assert.Equal(expected,Instruments.Radius(plain with {Length=11,Computers=FireControl.Empty}),7);
        window.Commit(new(3,0,0,RoundKind.Tracer,25));
        var traced=Aim(heat,window,.5);
        Assert.True(traced.Traced);
        Assert.Equal(0,traced.Remaining);
        Assert.Equal(plain.Degrees*.7,traced.Degrees,10);
        Assert.Equal(expected*.7,Instruments.Radius(traced),7);
        Assert.False(Aim(heat,window,.500001).Traced);
        Assert.False(Aim(heat).Traced);
    }

    [Fact] public void TracerThenApAtExactMechanicalBoundary()
    {
        Feed[] feeds=[Stock(100,RoundKind.Tracer),Stock(100,RoundKind.AP),Stock(100,RoundKind.HE),Stock(100,RoundKind.AP)];
        var cycle=new FiringCycle();
        var heat=new WeaponHeat();
        var window=new TracerWindow();
        Assert.False(Aim(0,window).Traced);
        var first=cycle.Step(0,0,true,100,2000,heat,120,feeds,_=>true);
        Assert.Equal(RoundKind.Tracer,first!.Value.Type);
        window.Commit(first.Value);
        Assert.Null(cycle.Step(.25,.25,true,100,2000,heat,120,feeds,_=>true));
        var effective=Aim(heat.Heat,window,.5);
        var second=cycle.Step(.5,.25,true,100,2000,heat,120,feeds,_=>true);
        Assert.Equal(RoundKind.AP,second!.Value.Type);
        Assert.True(effective.Traced);
        Assert.Equal(.5,second.Value.Time);
        window.Commit(second.Value);
        Assert.False(Aim(heat.Heat,window,.500001).Traced);
    }

    [Fact] public void RefreshPauseAndFrameRate()
    {
        var w=new TracerWindow();
        w.Commit(new(1,0,0,RoundKind.Tracer,25));
        var before=Aim(100,w,.4);
        w.Commit(new(2,.4,0,RoundKind.Tracer,25));
        var after=Aim(100,w,.4);
        Assert.Equal(.5,after.Remaining);
        Assert.Equal(Instruments.Radius(before),Instruments.Radius(after));
        Assert.Equal(after,Aim(100,w,.4));
        Assert.Equal(15.4,Instruments.Radius(Aim(0,w,.7)),6);
        Assert.Equal(22,Instruments.Radius(Aim(0,w,.91)),6);
        double radius=58;
        for(int i=0;i<12;i++) radius=Instruments.Ease(radius,after,.01,false);
        Assert.Equal(Instruments.Ease(58,after,.12,false),radius,7);
        Assert.InRange(radius,40.6,41.1);
        Assert.Equal(40.6,Instruments.Ease(58,after,0,true),6);
        Assert.Equal(58-17.4/Math.E,Instruments.Ease(40.6,Aim(100),.066,false),6);
    }

    [Fact] public void OverheatBarHoldsThenDrainsFromActualPeak()
    {
        OverheatBar bar=default;
        for(int i=0;i<120;i++)Assert.Equal(1f,bar.Sample(new(2072,2000),true,true));
        Assert.Equal(2070f/2072,bar.Sample(new(2070,2000),true,false));
        Assert.Equal(.5f,bar.Sample(new(1036,2000),true,false));
        Assert.Equal(0f,bar.Sample(new(0,2000),false,false));
        Assert.Equal(.25f,bar.Sample(new(500,2000),true,false));
        Assert.Equal(1f,bar.Sample(new(2500,2400),true,true));
        Assert.Equal(.8f,bar.Sample(new(2000,2400),true,false));
    }

    [Fact] public void GaugeCapacityMissingAndOverflow()
    {
        Assert.False(new Gauge(double.NaN,100).Known);
        Assert.Equal(0,new Gauge(10,0).Fill);
        Assert.Equal(.75,new Gauge(75,100).Fill);
        Assert.Equal(.375,new Gauge(75,200).Fill);
        Assert.False(new Gauge(100,100).Overflow);
        Assert.True(new Gauge(100,100,true).Overflow);
    }

    private static Feed Stock(int units,RoundKind kind)
    {
        var f=new Feed{Type=kind};
        f.Loaded.Restore(kind,units);
        f.Sync(1,0,f.Loaded,n=>n);
        return f;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(64)]
    public void GroupWholeShotsPerLoaderAndKeepPhysicalCursor(int count)
    {
        var feeds=Enumerable.Range(0,count).Select(i=>Stock(49,(RoundKind)(i%3))).ToArray();
        int next=LoaderBank.Next(feeds,1,25,i=>true);
        var rows=feeds.Select((f,i)=>LoaderRow.Read(i+1,f,25,true,i==next,false,0,0)).ToArray();
        var bank=LoaderBank.Collect(rows);
        Assert.Equal(count,bank.Shots);
        Assert.Equal(count*80,bank.Maximum);
        Assert.Equal(count,Enumerable.Range(0,bank.RowCount).Sum(i=>bank[i].Count));
        Assert.InRange(bank.RowCount,0,8);
        Assert.Equal(count>8,bank.Grouped);
        if(count<=8)
        {
            Assert.Equal(count,bank.RowCount);
            for(int i=0;i<count;i++) Assert.Equal(rows[i],bank[i]);
        }
        else Assert.Equal(8,bank.RowCount);
        Assert.Equal(count==0 ? -1 : 1%count,next);
        Assert.Equal(count==0 ? 0 : 1,rows.Count(r=>r.Action==LoaderAction.Feeding));
    }

    [Fact] public void DisconnectedReserveStallAndPartialUnits()
    {
        var f=Stock(2060,RoundKind.HE);
        Assert.Equal(80,LoaderRow.Read(1,f,25,true,false,false,0,0).Shots);
        f.Sync(0,0,f.Loaded,n=>0);
        Assert.Equal(LoaderAction.Disabled,LoaderRow.Read(1,f,25,true,false,false,0,0).Action);
        f=Stock(24,RoundKind.AP);
        Assert.Equal(LoaderAction.NoSupply,LoaderRow.Read(1,f,25,true,false,false,0,0).Action);
        f.Sync(1,250,f.Loaded,n=>n);
        f.Load(.1);
        var ready=LoaderRow.Read(1,f,25,true,false,false,3,1);
        Assert.Equal(LoaderAction.Ready,ready.Action);
        Assert.Equal(LoaderAction.Refilling,LoaderRow.Read(1,f,25,true,false,true,3,1).Action);
        Assert.Equal(ready,LoaderRow.Read(1,f,25,true,false,false,3,1));
        Assert.Equal(0,LoaderRow.Read(1,f,25,false,false,false,0,0).Shots);
    }

    [Fact] public void OverflowSummaryRetainsContributorAndStableTotals()
    {
        var f=Stock(125,RoundKind.AP);
        var rows=Enumerable.Range(0,12).Select(i=>LoaderRow.Read(i+1,f,25,true,false,false,i==11 ? 42 : 0,1)
            with {Action=(LoaderAction)(i%6),Kind=(RoundKind)(i/6)}).ToArray();
        var b=LoaderBank.Collect(rows);
        Assert.Equal(8,b.RowCount);
        Assert.Equal(LoaderAction.Mixed,b.H.Action);
        Assert.Equal(2,b.H.Count);
        Assert.Equal(42,b.H.Shot);
        Assert.Equal(60,b.Shots);
        Assert.Equal(b.Shots,Enumerable.Range(0,b.RowCount).Sum(i=>b[i].Shots));
        Assert.Equal(b,LoaderBank.Collect(rows.Reverse().ToArray()));
    }

    [Theory]
    [InlineData(25,36,400)]
    [InlineData(50,31,200)]
    [InlineData(100,20,80)]
    public void GaugeChangesCartridgesWithoutRoundingShotCounts(int gauge,int slots,int maximum)
    {
        var row=LoaderRow.Read(1,Stock(1000,RoundKind.AP),new AmmoBalance().Cost(gauge),true,false,false,0,0);
        var strip=MagazineStrip.For(gauge,row);
        Assert.Equal(slots,strip.Slots);
        Assert.Equal(maximum,row.Maximum);
        Assert.Equal(maximum/2,row.Shots);
        Assert.Equal(.5f,strip.Fill);
        Assert.Equal(slots*.5f,Enumerable.Range(0,slots).Sum(strip.Cartridge));
        Assert.True(MagazineStrip.For(25,row).Height<MagazineStrip.For(100,row).Height);
        Assert.Equal(0,MagazineStrip.For(gauge,row with {Capacity=0}).Fill);
        Assert.Equal(1,MagazineStrip.For(gauge,row with {Progress=2050}).Fill);
    }

    [Fact] public void TickMotionRequiresANewCommittedShotAndSettlesWithoutReplay()
    {
        var shot=new ShotEvent(5,10,1,RoundKind.AP,25);
        Assert.Equal(7,Instruments.TickKick(shot,10,9,false));
        float half=Instruments.TickKick(shot,10.07,9,false);
        Assert.InRange(half,1,3);
        Assert.Equal(half,Instruments.TickKick(shot,10.07,9,false));
        Assert.Equal(0,Instruments.TickKick(shot,10.15,9,false));
        Assert.Equal(0,Instruments.TickKick(shot,10,10,false));
        Assert.Equal(0,Instruments.TickKick(shot,10,9,true));
        Assert.Equal(0,Instruments.TickKick(default,0,-1,false));
        Assert.Equal(7,Instruments.TickKick(shot with {Number=6,Time=10.08},10.08,9,false));
    }

    [Fact] public void ReadingsDoNotAffectCommittedShotsOrAmmo()
    {
        static List<(ShotEvent?,int,double)> Run(bool observe)
        {
            var cycle=new FiringCycle();
            var heat=new WeaponHeat();
            var feeds=Enumerable.Range(0,8).Select(i=>Stock(1000,(RoundKind)(i%3))).ToArray();
            var result=new List<(ShotEvent?,int,double)>();
            var window=new TracerWindow();
            for(int i=0;i<240;i++)
            {
                double now=i/60d;
                var shot=cycle.Step(now,1d/60,true,100,2000,heat,100,feeds,_=>true,i>20);
                if(i<=20) Assert.Null(shot);
                if(shot is {} s) window.Commit(s);
                if(observe)
                {
                    int next=LoaderBank.Next(feeds,cycle.Cursor,cycle.Cost,_=>true);
                    var bank=LoaderBank.Collect(feeds.Select((f,j)=>LoaderRow.Read(j+1,f,25,true,j==next,false,0,0)).ToArray());
                    Assert.Equal(320-cycle.Shots,bank.Shots);
                    _=Instruments.Radius(Aim(heat.Heat,window,now));
                }
                result.Add((shot,feeds.Sum(f=>f.Prepared),heat.Heat));
            }
            return result;
        }
        Assert.Equal(Run(false),Run(true));
    }
}

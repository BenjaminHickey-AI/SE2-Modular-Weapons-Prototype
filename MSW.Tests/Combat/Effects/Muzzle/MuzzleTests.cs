using MSW.Turrets;
using Xunit;

public class MuzzleTests
{
    private static CombatCue Cue(int gun=1,int shot=1,double t=0,double gauge=100)=>
        new(CueKind.Muzzle,gun,shot,0,t,new(250685,100,-30),new(0,.6,.8),new(-8,4,1),gauge);

    [Theory]
    [InlineData(25,.35,.16,65)]
    [InlineData(50,.65,.28,100)]
    [InlineData(75,1.125,.465,140)]
    [InlineData(100,1.6,.65,180)]
    [InlineData(150,2.2,.9,210)]
    [InlineData(200,2.9,1.2,250)]
    [InlineData(250,3.55,1.5,275)]
    [InlineData(300,4.2,1.8,300)]
    [InlineData(400,5.5,2.4,350)]
    public void CalibreFixtures(int gauge,double length,double width,int ms)
    {
        var p=MuzzleProfile.For(gauge,true);
        Assert.Equal(length,p.Length,5);
        Assert.Equal(width,p.Width,5);
        Assert.Equal(ms*.75,p.Flame*1000,3);
        Assert.True(p.End>MuzzleProfile.For(gauge).End);
        Assert.True(p.Tail<p.End);
        Assert.InRange(p.Sparks,1,MuzzleProfile.MaxSparks);
        Assert.Equal(default,MuzzleEnvelope.At(p,p.End));
        var shot=MuzzleShot.Create(Cue(gauge:gauge),1,1,true,false);
        for(int i=0;i<shot.Count;i++)
            for(int j=0;j<=30;j++)
            {
                float age=p.End*j/30;
                var sprite=shot.Part(i,age,MuzzleEnvelope.At(p,age));
                Assert.True(float.IsFinite(sprite.Along+sprite.Right+sprite.Up+sprite.Height+sprite.Power));
                Assert.True(sprite.Diameter>0 || (age>=p.End && sprite.Power==0));
            }
    }

    [Fact] public void BannerPhasesOverlapAndExpireInSeconds()
    {
        var p=MuzzleProfile.For(100,true);
        MuzzleEnvelope At(double t)=>MuzzleEnvelope.At(p,t);
        Assert.Equal(1,At(0).White);
        Assert.Equal(.89,At(.0075).Light,5);
        Assert.True(At(.04).Fire>.9 && At(.04).White>.8);
        Assert.True(At(.08).Gas>.9);
        Assert.True(At(.12).White<.04 && At(.12).Fire>0);
        Assert.True(At(.12).Smoke>0 && At(.12).Fire>0);
        Assert.True(At(.145).Sparks>0 && At(.145).Fire==0);
        Assert.Equal(0,At(.23).Gas);
        Assert.True(At(.6).Smoke>0);
        Assert.Equal(.6375,p.End,5);
        Assert.Equal(default,At(.638));
        Assert.Equal(default,At(-.001));
        Assert.Equal(At(3/30d),At(12/120d));
    }

    [Fact] public void FrozenApertureIncludesVelocityAtPoint()
    {
        var cue=Cue();
        var s=MuzzleShot.Create(cue,1,1,false,false);
        Assert.Equal(cue.Position,s.Origin(0));
        Assert.Equal(new Point3(250684,100.5,-29.875),s.Origin(.125));
        Assert.True((s.Center(.125,2)-new Point3(250684,101.7,-28.275)).Length<1e-8);
        Assert.Equal(cue,s.Cue);
    }

    [Fact] public void CosmeticStreamsIndependentAndBounded()
    {
        var first=MuzzleShot.Create(Cue(),1,1,true,false);
        for(int i=2;i<500;i++)
        {
            var s=MuzzleShot.Create(Cue(shot:i),1,1,true,true);
            Assert.InRange(s.Length/s.Profile.Length,.8999f,1.1001f);
            Assert.InRange(s.Width/s.Profile.Width,.8799f,1.1201f);
            Assert.InRange(s.Brightness,.9f,1.1f);
            Assert.True(s.SmokeGain<first.SmokeGain);
            Assert.NotEqual(s.Seed,first.Seed);
            _=s.Seed.Signed(20);
        }
        Assert.Equal(first,MuzzleShot.Create(Cue(),1,1,true,false));
        Assert.NotEqual(first.Roll,MuzzleShot.Create(Cue(2),2,1,true,false).Roll);
    }

    [Fact] public void RejectDuplicateInvalidStaleAndCoalescedShots()
    {
        var p=new MuzzlePool();
        int Add(CombatCue c,double now=0)=>p.Admit(c,1,now,10,false,false);
        Assert.Equal(-1,Add(Cue() with {Kind=CueKind.Exit}));
        Assert.Equal(-1,Add(Cue() with {Direction=default}));
        Assert.Equal(-1,Add(Cue() with {Size=double.NaN}));
        Assert.Equal(-1,Add(Cue(),.25));
        Assert.Equal(0,Add(Cue()));
        Assert.Equal(-1,Add(Cue()));
        Assert.Equal(-1,Add(Cue(1,2,.02),.02));
        Assert.Equal(1,Add(Cue(1,3,.05),.05));
        Assert.Equal(2,Add(Cue(2)));
        Assert.True(p.Expired(0,.55,10));
        Assert.True(p.Expired(0,.01,651));
        Assert.False(p.Expired(1,.1,10));
    }

    [Fact] public void ConcurrentLimitsPriorityAndCleanup()
    {
        var p=new MuzzlePool();
        for(int i=1;i<=MuzzlePool.StartsPerFrame;i++)Assert.True(p.Admit(Cue(i),i,0,300,false,false)>=0);
        Assert.Equal(-1,p.Admit(Cue(7),7,0,300,false,false));
        p.BeginFrame();
        for(int i=7;i<=8;i++)Assert.True(p.Admit(Cue(i),i,0,300,false,false)>=0);
        Assert.Equal(-1,p.Admit(Cue(9),9,0,300,false,false));
        int controlled=p.Admit(Cue(10),10,0,1,true,false);
        Assert.True(p[controlled].Sight);
        Assert.Equal(VisualLimits.Flashes,p.Count);
        p.Forget(10);
        Assert.Equal(0,p[controlled].Owner);
        p.Clear();
        Assert.Equal(0,p.Count);
        for(int i=1;i<=80;i++)
        {
            p.BeginFrame();
            Assert.True(p.Admit(Cue(i,1,i*.04,25),i,i*.04,1,false,true)>=0);
            Assert.InRange(p.Count,1,MuzzlePool.Capacity);
        }
        Assert.Equal(MuzzlePool.Capacity,p.Count);
        Assert.False(MuzzlePool.CanStart(MuzzlePool.MaxParticles,0));
        Assert.True(MuzzlePool.CanStart(MuzzlePool.MaxParticles-1,0));
        Assert.False(MuzzlePool.CanStart(MuzzlePool.MaxParticles-1,1));
        p.Clear();
        Assert.Equal(0,p.Admit(Cue(),1,0,1,false,false));
    }
}

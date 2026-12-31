using MSW.Turrets;
using Xunit;

public class MuzzleDepthTests
{
    private static MuzzleShot Shot(long number,int priority=0,int gun=1,int gauge=100)=>
        MuzzleShot.Create(new(CueKind.Muzzle,gun,number,0,0,default,new(1,0,0),default,gauge),
            gun,priority,false,false);

    private static MuzzleSprite At(in MuzzleShot shot,int part,float seconds)=>
        shot.Part(part,seconds,MuzzleEnvelope.At(shot.Profile,seconds));

    [Fact] public void ConsecutiveRoundsDoNotRepeatEvenAfterSkippedFrames()
    {
        foreach(int gun in new[]{1,2,8347})
        {
            var variants=new HashSet<MuzzleLayer>();
            for(int i=1;i<=512;i++)
            {
                var shot=Shot(i,0,gun);
                variants.Add(shot.Plume);
                Assert.NotEqual(shot.Plume,Shot(i+1,0,gun).Plume);
                Assert.Equal(shot.Plume,Shot(i,3,gun).Plume);
                Assert.Equal(At(shot,0,.07f),At(Shot(i,0,gun),0,.07f));
                Assert.NotEqual(At(shot,7,.07f).Bank,At(Shot(i+1,0,gun),7,.07f).Bank);
            }
            Assert.Equal(3,variants.Count);
        }
    }

    [Fact] public void TiltPreservesLipAndCoreOverEntireFlame()
    {
        foreach(int gauge in new[]{25,50,100,150,200,300,400})
        for(int n=1;n<=20;n++)
        {
            var shot=Shot(n,0,1,gauge);
            for(int i=0;i<10;i++)
            {
                float t=i*.1f*shot.Profile.Flame;
                foreach(int part in new[]{0,2,3})
                {
                    var p=At(shot,part,t);
                    double x=MuzzleArt.Tile(p.Layer).Center(p.Diameter)/
                        Math.Sqrt(1+p.Yaw*p.Yaw+p.Pitch*p.Pitch);
                    Assert.InRange(Math.Abs(p.Along-x)+Math.Abs(p.Right-x*p.Yaw)+Math.Abs(p.Up-x*p.Pitch),0,1e-5);
                    if(part==2)Assert.Equal(0,Math.Abs(p.Pitch)+Math.Abs(p.Yaw)+Math.Abs(p.Bank));
                }
            }
        }
    }

    [Fact] public void SightHasDepthAndMovingEdgesWithoutAdditionalPlumes()
    {
        var s=Shot(15);
        Assert.Equal(0,s.SparkCount);
        Assert.Equal(10,s.Count);
        var a=At(s,MuzzleShot.OuterGas,.06f);
        var b=At(s,MuzzleShot.InnerGas,.06f);
        Assert.True(a.Power>0 && b.Power>0);
        Assert.True(Math.Abs(a.Right*b.Up-a.Up*b.Right)>.001f);
        Assert.NotEqual(a.Along,b.Along);
        Assert.True(a.Bank*b.Bank<0);
        Assert.True(At(s,7,.015f).Diameter<a.Diameter);
        Assert.True(At(s,5,.01f).Along<At(s,5,.06f).Along);
        var smoke=At(s,6,.22f);
        var curl=At(s,9,.22f);
        Assert.True(smoke.Power>0 && curl.Power>0 && smoke.Power+curl.Power<.16f);
        Assert.NotEqual(smoke.Along,curl.Along);
        Assert.NotEqual(smoke.Bank,curl.Bank);
        Assert.Equal(5,Shot(15,2).Count);
        Assert.Equal(3,Shot(15,3).Count);
        Assert.True(Shot(15,1).Count<=MuzzleShot.Parts && MuzzleShot.Parts<32);
    }

    [Fact] public void RapidBurstsReduceSmokeAtMeasuredT100Cadence()
    {
        var p=new MuzzlePool();
        int Add(long n,double t)=>p.Admit(Shot(n).Cue with {Time=t},1,t,4,true,false);
        var isolated=p[Add(1,0)];
        var rapid=p[Add(2,.25)];
        var rested=p[Add(3,.8)];
        Assert.True(rapid.SmokeGain<isolated.SmokeGain);
        Assert.Equal(isolated.SmokeGain,rested.SmokeGain);
    }
}

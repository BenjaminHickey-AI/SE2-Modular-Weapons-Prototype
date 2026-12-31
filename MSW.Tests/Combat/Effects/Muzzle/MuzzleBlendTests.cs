using MSW.Turrets;
using Xunit;

public class MuzzleBlendTests
{
    private static MuzzleShot Shot(bool air=true,int n=1)=>MuzzleShot.Create(
        new(CueKind.Muzzle,19,n,0,0,default,new(1,0,0),new(11,-2,1),100),1,1,air,false);
    private static MuzzleSprite At(in MuzzleShot s,int i,float t)=>s.Part(i,t,MuzzleEnvelope.At(s.Profile,t));

    [Fact] public void SideTexturesAndAxialDepthShareTheSameLayer()
    {
        foreach(var layer in Enum.GetValues<MuzzleLayer>().Where(MuzzleVolume.HasSurface))
        {
            var side=MuzzleBlend.For(layer,0,1);
            Assert.InRange(side.Texture,.6f,1);
            Assert.InRange(side.Surface,.08f,.25f);
            var prev=side;
            for(int i=1;i<=200;i++)
            {
                float dot=i/200f;
                var b=MuzzleBlend.For(layer,dot,1);
                Assert.Equal(b,MuzzleBlend.For(layer,-dot,1));
                Assert.InRange(prev.Texture-b.Texture,0,.04f);
                Assert.InRange(b.Surface-prev.Surface,0,.03f);
                prev=b;
            }
            Assert.Equal(0,prev.Texture);
            Assert.True(prev.Surface>side.Surface);
            Assert.Equal(prev,MuzzleBlend.For(layer,0,0));
            Assert.Equal(prev.Surface,MuzzleBlend.Fallback(layer));
        }
        Assert.Equal(default,MuzzleBlend.For(MuzzleLayer.Front,1,1));
        Assert.Equal(new MuzzleBlend(1,0),MuzzleBlend.For(MuzzleLayer.Spark,0,1));
        Assert.True(MuzzleBlend.For(MuzzleLayer.Gas,-.94f,1).Texture>
                    MuzzleBlend.For(MuzzleLayer.Core,-.94f,1).Texture);
    }

    [Fact] public void SmokeDetachesWidensAndLosesDensity()
    {
        foreach(bool air in new[]{true,false})
        {
            var s=Shot(air);
            var p=s.Profile;
            var a=At(s,6,p.Delay+.10f*p.SmokeLife);
            var b=At(s,6,p.Delay+.62f*p.SmokeLife);
            var curl=At(s,MuzzleShot.TrailingSmoke,p.Delay+.62f*p.SmokeLife);
            Assert.True(b.Height>a.Height && b.Diameter<a.Diameter);
            Assert.True(b.Power<a.Power && b.Along>a.Along);
            Assert.True(Math.Abs(b.Up*curl.Right-b.Right*curl.Up)>.001f);
            Assert.Equal(0,At(s,6,p.End).Power);
        }
    }

    [Fact] public void StreaksFollowVelocityAndCool()
    {
        for(int n=1;n<=12;n++)
        {
            var shot=Shot(true,n);
            for(int i=MuzzleShot.FirstSpark;i<shot.Count;i++)
            {
                var a=At(shot,i,.059f);
                var b=At(shot,i,.061f);
                var mid=At(shot,i,.06f);
                Assert.InRange(Math.Abs(mid.Yaw-(b.Right-a.Right)/(b.Along-a.Along)),0,.0001f);
                Assert.InRange(Math.Abs(mid.Pitch-(b.Up-a.Up)/(b.Along-a.Along)),0,.0001f);
                var late=At(shot,i,.124f);
                Assert.True(late.Diameter<mid.Diameter && late.Along>mid.Along);
                Assert.True(At(Shot(false,n),i,.124f).Along>late.Along);
                Assert.Equal(0,At(shot,i,shot.Profile.Tail).Power);
            }
        }
    }
}

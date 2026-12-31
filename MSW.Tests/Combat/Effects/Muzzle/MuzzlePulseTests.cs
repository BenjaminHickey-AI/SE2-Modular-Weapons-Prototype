using MSW.Turrets;
using Xunit;

public class MuzzlePulseTests
{
    private static MuzzleShot Shot(bool sight=false,int gauge=100,int owner=1)=>MuzzleShot.Create(
        new(CueKind.Muzzle,owner,15,0,0,default,new(1,0,0),new(9,0,0),gauge),owner,sight ? 0 : 1,false,false);
    private static MuzzleSprite Part(in MuzzleShot s,int j,float age)=>
        MuzzlePulse.Part(s,j,age,MuzzleEnvelope.At(s.Profile,age),0);

    [Fact] public void OnlyActiveSightOwnsGeometry()
    {
        var ext=Shot();
        var sight=Shot(true);
        Assert.True(MuzzlePulse.MatchesView(ext,0));
        Assert.False(MuzzlePulse.UseMesh(ext,0,4));
        Assert.False(MuzzlePulse.UseMesh(ext,1,4));
        Assert.True(MuzzlePulse.UseMesh(sight,1,4));
        Assert.False(MuzzlePulse.UseMesh(sight,1,.25));
        Assert.False(MuzzlePulse.UseMesh(sight,0,4));
        Assert.False(MuzzlePulse.UseMesh(sight,2,4));
        Assert.False(MuzzlePulse.MatchesView(sight,0));
        Assert.False(MuzzlePulse.MatchesView(ext,1));
        Assert.True(MuzzlePulse.MatchesView(Shot(owner:2),1));
        Assert.False(MuzzlePulse.UseMesh(Shot(owner:2),1,4));
    }

    [Fact] public void GunnerKeepsExistingLayersAndTiming()
    {
        var s=Shot(true);
        foreach(float t in new[]{0,.03f,.09f,.17f,.30f})
        for(int i=0;i<s.Count;i++)
        {
            var p=s.Part(i,t,MuzzleEnvelope.At(s.Profile,t));
            Assert.Equal(p,Part(s,i,t));
            Assert.Equal(s.Profile.Duration(p.Layer),MuzzlePulse.Duration(s,p.Layer));
            Assert.Equal(1,MuzzlePulse.Light(s,t));
        }
        Assert.Equal(s.Profile.End,MuzzlePulse.End(s));
    }

    [Fact] public void ShortPulseYieldsToSparks()
    {
        var s=Shot();
        Assert.Equal(.079f,MuzzlePulse.Duration(s,s.Plume));
        Assert.True(Part(s,2,.05f).Power>.65f);
        Assert.True(Part(s,0,.05f).Power>.65f);
        Assert.Equal(0,Part(s,0,.08f).Power);
        Assert.Equal(0,Part(s,2,.08f).Power);
        Assert.True(Part(s,MuzzleShot.FirstSpark,.09f).Power>0);
        Assert.InRange(Part(s,6,.12f).Power,0,.06f);
        Assert.Equal(0,MuzzlePulse.Light(s,.1f));
        Assert.True(MuzzlePulse.End(s)<.18f);
        for(int i=0;i<s.Count;i++)Assert.Equal(0,Part(s,i,.18f).Power);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(400)]
    public void TaperStaysAnchoredAndScales(int gauge)
    {
        var s=Shot(false,gauge);
        float t=s.Profile.Flame*.27f;
        var tip=Part(s,MuzzleShot.OuterGas,t);
        var root=Part(s,2,t);
        Assert.Equal(MuzzleLayer.Core,tip.Layer);
        Assert.True(tip.Diameter>root.Diameter && tip.Height<root.Height*.5f);
        foreach(var p in new[]{root,tip,Part(s,0,t)})
        {
            float x=MuzzleArt.Tile(p.Layer).Center(p.Diameter)/MathF.Sqrt(1+p.Pitch*p.Pitch+p.Yaw*p.Yaw);
            Assert.Equal(x,p.Along,1e-5f);
            Assert.Equal(x*p.Pitch,p.Up,1e-5f);
            Assert.Equal(x*p.Yaw,p.Right,1e-5f);
        }
    }
}

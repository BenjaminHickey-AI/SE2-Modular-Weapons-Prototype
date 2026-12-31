using MSW.Turrets;
using Xunit;

public class MuzzleDetailTests
{
    private static MuzzleShot Shot(int gauge=100,int rank=1,int id=81,bool air=true)=>
        MuzzleShot.Create(new(CueKind.Muzzle,19,id,0,0,default,new(1,0,0),default,gauge),1,rank,air,false);

    [Theory]
    [InlineData(25)]
    [InlineData(100)]
    [InlineData(400)]
    public void BoundedIndependentShells(int gauge)
    {
        var s=Shot(gauge);
        var v=new FlameVertex[MuzzleDetail.Vertices];
        Assert.Equal(1,MuzzleDetail.Ignition(s.Profile,0));
        Assert.Equal(0,MuzzleDetail.Ignition(s.Profile,s.Profile.Flame*.22f));
        for(int i=0;i<MuzzleDetail.Count(s);i++)
        {
            Assert.False(MuzzleDetail.Build(s,i,0,v));
            Assert.False(MuzzleDetail.Build(s,i,s.Profile.End,v));
            bool visible=false;
            for(int j=1;j<100;j++)
            {
                if(!MuzzleDetail.Build(s,i,j*s.Profile.End/100,v))continue;
                Assert.All(v,x=>Assert.True(float.IsFinite(x.Position.Length()) && x.Position.X>=0));
                visible|=v.Any(x=>x.A>0);
            }
            Assert.True(visible);
        }
        Assert.Equal(0,MuzzleDetail.Count(Shot(gauge,2)));
        Assert.True(MuzzleVolume.Faces(true).Length>2*304);
        Assert.True(MuzzleVolume.Faces(false).Length<MuzzleVolume.Faces(true).Length/3);
    }

    [Fact] public void CoarseVerticesMatchDenseSurface()
    {
        var a=new FlameVertex[MuzzleVolume.Vertices];
        var b=new FlameVertex[a.Length];
        var shot=Shot();
        var gas=shot.Part(3,.05f,MuzzleEnvelope.At(shot.Profile,.05f));
        Assert.True(MuzzleVolume.Build(shot,gas,.05f,a));
        Assert.True(MuzzleVolume.Build(shot,gas,.05f,b,false));
        foreach(int i in MuzzleVolume.SparseIndices)Assert.Equal(a[i],b[i]);
        Assert.True(MuzzleVolume.SparseIndices.Length<a.Length/3);
    }

    [Fact] public void PressureExpandsAndSightAttenuates()
    {
        var v=new FlameVertex[MuzzleDetail.Vertices];
        float Radius()=>v.Max(x=>MathF.Sqrt(x.Position.Y*x.Position.Y+x.Position.Z*x.Position.Z));
        Assert.True(MuzzleDetail.Build(Shot(),0,.012f,v));
        float r=Radius();
        Assert.True(MuzzleDetail.Build(Shot(),0,.032f,v));
        Assert.True(Radius()>r*1.5f);
        int peak=v.Max(x=>x.A);
        Assert.True(MuzzleDetail.Build(Shot(rank:0),0,.032f,v));
        Assert.InRange(v.Max(x=>x.A),1,peak-1);
        Assert.False(MuzzleDetail.Build(Shot(),0,.08f,v));
    }

    [Fact] public void CoolingAndDeterministicBreakup()
    {
        var a=new FlameVertex[MuzzleDetail.Vertices];
        var b=new FlameVertex[a.Length];
        var s=Shot();
        Assert.True(MuzzleDetail.Build(s,MuzzleDetail.Ember,.025f,a));
        Assert.True(MuzzleDetail.Build(s,MuzzleDetail.Ember,.105f,b));
        Assert.True(a[36].G>b[36].G && a[36].Position.X<b[36].Position.X);
        Assert.True(MuzzleDetail.Build(s,MuzzleDetail.Fire,.07f,a));
        Assert.True(MuzzleDetail.Build(Shot(id:82),MuzzleDetail.Fire,.07f,b));
        Assert.NotEqual(a[36],b[36]);
        Assert.True(MuzzleDetail.Build(s,MuzzleDetail.Fire,.07f,b));
        Assert.Equal(a,b);
        Assert.True(MuzzleDetail.Build(s,MuzzleDetail.Wisp,.32f,a));
        Assert.False(MuzzleDetail.Build(Shot(air:false),MuzzleDetail.Wisp,.41f,a));
    }
}

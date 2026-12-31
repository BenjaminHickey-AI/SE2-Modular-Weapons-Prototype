using System.Numerics;
using MSW.Turrets;
using Xunit;

public class MuzzleVolumeTests
{
    private static MuzzleShot Shot(int gauge,int n=1)=>MuzzleShot.Create(
        new(CueKind.Muzzle,11,n,0,0,new(200000,100,5),new(1,0,0),new(8,4,-1),gauge),1,0,true,false);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClosedOrientedSurface(bool detail)
    {
        var edges=new Dictionary<(int,int),int>();
        void Edge(int a,int b)
        {
            Assert.InRange(a,0,MuzzleVolume.Vertices-1);
            Assert.NotEqual(a,b);
            edges[(a,b)]=edges.GetValueOrDefault((a,b))+1;
        }
        foreach(var f in MuzzleVolume.Faces(detail))
        {
            Edge(f.A,f.B);Edge(f.B,f.C);Edge(f.C,f.A);
            if(f.C!=f.D){Edge(f.A,f.C);Edge(f.C,f.D);Edge(f.D,f.A);}
        }
        foreach(var pair in edges)
        {
            Assert.Equal(1,pair.Value);
            Assert.Equal(1,edges[(pair.Key.Item2,pair.Key.Item1)]);
        }
    }

    [Fact] public void EveryGaugeHasDepthFromTheRearAndSide()
    {
        var v=new FlameVertex[MuzzleVolume.Vertices];
        foreach(int gauge in new[]{25,50,75,100,150,200,300,400})
        for(int n=1;n<=6;n++)
        {
            var shot=Shot(gauge,n);
            float t=shot.Profile.Flame*.30f;
            var sprite=shot.Part(0,t,MuzzleEnvelope.At(shot.Profile,t));
            Assert.True(MuzzleVolume.Build(shot,sprite,t,v));
            Assert.True(v[^2].Position.Length()<1e-5f);
            var visible=v.Where(x=>x.A>8).ToArray();
            Assert.True(visible.Length>20);
            Assert.True(visible.Max(x=>x.Position.X)>shot.Length*.5f);
            Assert.True(visible.Max(x=>x.Position.Y)-visible.Min(x=>x.Position.Y)>shot.Width*.35f);
            Assert.True(visible.Max(x=>x.Position.Z)-visible.Min(x=>x.Position.Z)>shot.Width*.35f);
            double volume=0;
            double T(int a,int b,int c)=>Vector3.Dot(v[a].Position,Vector3.Cross(v[b].Position,v[c].Position))/6;
            foreach(var f in MuzzleVolume.Faces(true))
                volume+=T(f.A,f.B,f.C)+T(f.A,f.C,f.D);
            Assert.True(volume>.01*shot.Length*shot.Width*shot.Width);
            Assert.False(MuzzleVolume.Build(shot,sprite,shot.Profile.Flame,v));
            Assert.Equal(shot.Cue.Position+shot.Cue.Velocity*t,shot.Origin(t));
        }
    }

    [Fact] public void AllSamplesEvolveWithoutWrappingOrAllocating()
    {
        var shot=Shot(100);
        var buffer=new FlameVertex[MuzzleVolume.Vertices];
        Assert.Equal(32,MuzzleVolume.Frames);
        double energy=0;
        for(int pass=0;pass<2;pass++)
        {
            int changes=0;
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<32;i++)
            {
                float age=shot.Profile.Flame*i/31;
                var sprite=shot.Part(0,age,MuzzleEnvelope.At(shot.Profile,age));
                double next=0;
                if(MuzzleVolume.Build(shot,sprite,age,buffer))
                    foreach(var v in buffer)next+=v.A*v.Position.Length();
                if(next!=energy)changes++;
                energy=next;
            }
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.Equal(0,energy);
            Assert.True(changes>=29);
            if(pass!=0)Assert.Equal(0,allocated);
        }
    }

    [Fact] public void SmokeAndCoreExpireIndependently()
    {
        var shot=Shot(100);
        var v=new FlameVertex[MuzzleVolume.Vertices];
        bool Sample(int part,float t)=>MuzzleVolume.Build(shot,shot.Part(part,t,MuzzleEnvelope.At(shot.Profile,t)),t,v);
        Assert.True(Sample(2,.03f));
        Assert.False(Sample(6,.03f));
        Assert.False(Sample(2,.08f));
        Assert.True(Sample(6,.14f));
        Assert.True(Sample(3,.10f));
        Assert.False(Sample(0,.14f));
        Assert.False(Sample(6,.64f));
        Assert.False(Sample(4,.02f));
    }
}

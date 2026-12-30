using System.Numerics;
using ModularShipWeapons;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using Xunit;

public class TelescopingTests
{
    [Fact] public void EnvelopeAndTravelAcrossEverySetting()
    {
        var profile=TurretProfile.Standard;
        for(int gauge=25;gauge<=100;gauge++)
        for(int step=4;step<=20;step++)
        {
            var spec=new BarrelSpec(gauge,step*.25f);
            var layout=BarrelLayout.For(profile,spec);
            var fixedPart=BarrelMesh.BuildFor(profile,gauge,spec.Length,BarrelSection.Sleeve);
            var sliding=BarrelMesh.BuildFor(profile,gauge,spec.Length,BarrelSection.Front);
            Assert.Equal(-layout.Shoulder,fixedPart.Min.Z);
            Assert.Equal(-spec.Length,sliding.Min.Z);
            Assert.True(-sliding.Max.Z-layout.Limit>.48f);
            Assert.True(layout.Tip-layout.Limit>layout.Shoulder);
            Assert.True(sliding.Max.Z>fixedPart.Min.Z);
            Assert.Equal(ThermalSample.Bands,sliding.Parts.Count(p=>p.Slot>=16));
            Assert.DoesNotContain(fixedPart.Parts,p=>p.Slot>=16);
            foreach(var mesh in new[]{fixedPart,sliding})
            {
                for(int i=0;i<mesh.Indices.Length;i+=3)
                {
                    var a=mesh.Vertices[mesh.Indices[i]];
                    var b=mesh.Vertices[mesh.Indices[i+1]];
                    var c=mesh.Vertices[mesh.Indices[i+2]];
                    if(!(Vector3.Dot(Vector3.Cross(b.Position-a.Position,c.Position-a.Position),a.Normal)>0))
                        Assert.Fail($"Invalid winding {gauge}/{step} triangle {i/3}");
                }
            }
            var pose=spec.Pose(137,54,0);
            var grid=Matrix4x4.CreateRotationZ(1.4f)*Matrix4x4.CreateTranslation(32,0,7);
            var extended=Vector3.Transform(spec.LocalMuzzle,layout.Front(pose,0)*grid);
            Assert.True(Vector3.Distance(extended,Vector3.Transform(pose.Muzzle,grid))<1e-5f);
            var tip=Vector3.Transform(spec.LocalMuzzle,layout.Front(pose,1)*grid);
            Assert.True(Vector3.Distance(extended-tip,Vector3.TransformNormal(pose.Forward*layout.Limit,grid))<1e-5f);
            foreach(float travel in new[]{0f,.02f,.07f,.1f,1f})
            {
                var socket=layout.Socket(pose,travel);
                var aperture=Vector3.Transform(new Vector3(0,0,sliding.Min.Z),layout.Front(pose,travel)*grid);
                Assert.True(Vector3.Distance(aperture,(socket*grid).Translation)<1e-5f);
                Assert.True(Vector3.Distance(Vector3.TransformNormal(-Vector3.UnitZ,socket),pose.Forward)<1e-5f);
                Assert.True(Vector3.Distance(pose.Muzzle-pose.Forward*layout.Retraction(pose,travel),socket.Translation)<1e-5f);
            }
            Assert.Equal(pose.Cradle,spec.Pose(137,54,.1f).Cradle);
            foreach(int side in new[]{-1,1})
                Assert.Equal(new Vector3(side*.148f*layout.Scale,0,fixedPart.Min.Z),layout.Vent(side));
        }
    }

    [Fact] public void MovingMountTracksRecoilWithoutChangingGaugeScale()
    {
        float previous=0;
        for(int gauge=25;gauge<=100;gauge++)
        {
            float size=VisualLimits.Flash(gauge)*DischargeProfile.For(false).FlashScale;
            Assert.True(size>previous);
            previous=size;
            foreach(float length in new[]{1f,2.5f,5f})
            {
                var spec=new BarrelSpec(gauge,length);
                var layout=BarrelLayout.For(TurretProfile.Standard,spec);
                var stroke=new BarrelMotion(1,.25,gauge);
                for(int frame=0;frame<=30;frame++)
                {
                    var pose=spec.Pose(-175+frame*11,-4+frame*2,0);
                    float travel=stroke.Travel(1+frame/120d,layout.Limit);
                    var socket=layout.Socket(pose,travel);
                    Assert.True(Vector3.Distance(pose.Cradle.Translation+pose.Forward*(length-travel),
                        socket.Translation)<1e-5f);
                }
            }
        }
        Assert.Equal(3.85f,previous,.0001f);
    }

    [Fact] public void IndependentMotionAndSharedGeometry()
    {
        var layout=BarrelLayout.For(TurretProfile.Standard,new(100,2.5f));
        var a=new BarrelMotion(2,.05,100);
        Assert.Equal(.1f,a.Travel(2.0075,layout.Limit),.00001f);
        Assert.Equal(0,a.Travel(2.051,layout.Limit));
        Assert.Equal(0,new BarrelMotion(3,.1,100).Travel(2.0075,layout.Limit));
        var cache=new BarrelCache<MemoryStream>(2);
        var key=new BarrelKey(new(100,2.5f),1,"p","style",BarrelSection.Front);
        var front=cache.Acquire(key,_=>new());
        var rear=cache.Acquire(key with {Section=BarrelSection.Sleeve},_=>new());
        Assert.NotSame(rear,front);
        Assert.Same(front,cache.Acquire(key,_=>new()));
        cache.Dispose();
        Assert.False(front.CanRead || rear.CanRead);
    }
}

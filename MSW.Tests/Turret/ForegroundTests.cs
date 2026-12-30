using MSW.Turrets;
using ModularShipWeapons.Core.Adapter;
using System.Numerics;
using Xunit;

public class ForegroundTests
{
    private static readonly ShotEvent shot=new(18,10,1,RoundKind.AP,25);
    private static Foreground Sample(double t,float vapor=0,bool reduced=false,double entered=8)=>
        Foreground.Sample(new(0,0,1600,900,1,1.73f,.01f),new(0,-.32f,-1.55f),new(.18f,-.32f,-.365f),
            new(800,450),shot,t,entered,100,vapor,reduced);

    [Fact] public void FlashPrecedesGasAndDoesNotReplay()
    {
        var start=Sample(10);
        Assert.Equal(1,start.Flash);
        Assert.Equal(0,start.Gas);
        var tail=Sample(10.22);
        Assert.Equal(0,tail.Flash);
        Assert.True(tail.Gas>.7f);
        Assert.Equal(0,Sample(10.6).Gas);
        Assert.Equal(0,Sample(10.03,entered:10.01).Flash);
        Assert.Equal(0,Sample(10.2,entered:10.01).Gas);
        Assert.Equal(0,Sample(9.99).Flash);
        Assert.True(Sample(10,reduced:true).Flash<start.Flash);
        Assert.Equal(Sample(10.1),Sample(10.1));
    }

    [Fact] public void OnlyThermalLockDrivesPairedVapor()
    {
        Assert.Equal(0,Sample(10).Vapor);
        Assert.Equal(1,Sample(12,1).Vapor);
        Assert.Equal(.35f,Sample(14,.35f).Vapor);
        Assert.Equal(0,Sample(16).Vapor);
        Assert.Equal(Sample(11,1,true).Phase,Sample(12,1,true).Phase);
        Assert.NotEqual(Sample(11,1).Phase,Sample(12,1).Phase);
    }

    [Fact] public void ShortAndLongBarrelsKeepExhaustInViewAndProtectTarget()
    {
        foreach(float width in new float[]{1024,1600,3440})
        foreach(int zoom in new[]{1,2,4,8})
        foreach(int gauge in new[]{25,50,100})
        foreach(float length in new[]{1f,2.5f,5f})
        {
            var profile=TurretProfile.Standard;
            var layout=BarrelLayout.For(profile,new(gauge,length));
            var view=new Viewport(0,0,width,900,1.73f*zoom*900/width,1.73f*zoom,.1f);
            var pip=new Vector2(width/2,450)/view.Scale;
            var f=Foreground.Sample(view,layout.Muzzle-profile.Rig.CameraOffset,
                layout.Vent(1)-profile.Rig.CameraOffset,pip,shot,10.03,9,gauge,1,false);
            Assert.Equal(0,f.SafeRadius(pip,100));
            for(int step=0;step<20;step++)
            foreach(int side in new[]{-1,1})
            for(int i=0;i<4;i++)
            {
                float t=i*.25f;
                var at=(f with {Phase=step*.05f}).Stream(side,t,0,true,0);
                if(i==0)Assert.Equal(f.Outlet(side),at);
                Assert.InRange(at.X,0,width/view.Scale);
                Assert.InRange(at.Y,0,900/view.Scale);
                Assert.True(side*(at.X-pip.X)>0);
                Assert.True(f.SafeRadius(at,28+72*t)>0);
                Assert.Equal(0,(f with {Pip=at}).SafeRadius(at,90));
            }
        }
    }

    [Fact] public void SpillTouchesMovingFrontRimOrDisappearsWhenCropped()
    {
        var profile=TurretProfile.Standard;
        foreach(int gauge in new[]{25,50,100})
        foreach(float length in new[]{1f,2.5f,5f})
        foreach(float travel in new[]{0f,1f})
        foreach(int zoom in new[]{1,2,8})
        foreach(float width in new[]{1024,1600,3440})
        {
            var layout=BarrelLayout.For(profile,new(gauge,length));
            var view=new Viewport(0,0,width,900,1.73f*zoom*900/width,1.73f*zoom,.1f);
            var tip=layout.Muzzle-profile.Rig.CameraOffset+Vector3.UnitZ*layout.Limit*travel;
            var f=Foreground.Sample(view,tip,layout.Vent(1)-profile.Rig.CameraOffset,
                new(width/2,450),shot,10.03,9,gauge,0,false);
            float rim=.149f*layout.Scale;
            float depth=-tip.Z-.053f;
            float height=-tip.Y;
            float y=(450+450*view.M22*(height-rim*rim/height)/depth)/view.Scale;
            if(depth<view.Near || y>=900/view.Scale)
            {
                Assert.Equal(0,f.Flash);
                Assert.Equal(0,f.Gas);
                continue;
            }
            Assert.True(f.Flash>0);
            Assert.InRange(MathF.Abs(f.Muzzle.Y-y),0,.01f);
            float x=width*.5f*view.M11*rim*MathF.Sqrt(1-rim*rim/(height*height))/depth/view.Scale;
            Assert.InRange(f.Spill(1,f.Muzzle).X-f.Center.X-x,.99f,7f);
            foreach(int side in new[]{-1,1})
            foreach(float dy in new[]{-42f,0,42})
            {
                var root=f.Spill(side,f.Muzzle+new Vector2(0,dy));
                Assert.InRange(root.X,0,width/view.Scale);
                for(int i=0;i<=90;i++)
                {
                    float angle=i*MathF.PI/180;
                    float r=.15f*layout.Scale;
                    float edge=(root.Y-f.Center.Y)*r*MathF.Cos(angle)/(-tip.Y-r*MathF.Sin(angle));
                    if(f.VisibleSpill(root))Assert.True(side*(root.X-f.Center.X)>edge);
                }
            }
        }
    }

    [Fact] public void StandardSightHugsRimAndLeavesRoomForTheTarget()
    {
        var f=Sample(10);
        foreach(int side in new[]{-1,1})
        {
            var root=f.Spill(side,f.Muzzle);
            Assert.InRange(MathF.Abs(root.X-f.Center.X),72,72.2f);
            Assert.True(f.Clear(root,root,side));
            Assert.True(f.VisibleSpill(root));
        }
    }

    [Fact] public void WideFieldRimCanFlashInsideSmokeMarginWithoutCoveringSight()
    {
        var f=Foreground.Sample(new(0,0,1600,900,.75f,1.3333f,.01f),
            new(0,-.32f,-1.55f),new(.148f,-.32f,-.43f),new(800,450),shot,10.02,8,100,0,false);
        Assert.True(f.Flash>0);
        foreach(int side in new[]{-1,1})
        {
            var root=f.Spill(side,f.Muzzle);
            Assert.False(f.Clear(root,root,side));
            Assert.True(f.ClearFlash(root,root,side));
            Assert.False(f.ClearFlash(root,f.Center,side));
            Assert.False((f with {Pip=root}).ClearFlash(root,root,side));
            foreach(int x in new[]{0,62})
            foreach(int y in new[]{0,44})
            {
                var point=f.Spill(side,f.Muzzle+new Vector2(side*x,y));
                Assert.True(f.VisibleSpill(point) && f.ClearFlash(root,point,side));
            }
        }
    }

    [Fact] public void SightSteamLayersTogetherPeakNearHalfOpacity()
    {
        var f=Sample(12,1);
        float transmission=1;
        for(int i=0;i<5;i++)
        {
            transmission*=1-f.SteamAlpha(i)/255f;
            Assert.Equal(0,Sample(12).SteamAlpha(i));
            Assert.True(Sample(12,.25f).SteamAlpha(i)<f.SteamAlpha(i));
        }
        Assert.InRange(1-transmission,.48f,.51f);
    }

    [Fact] public void JoinedJetHasFixedRootAndMovingTail()
    {
        var a=Sample(11,1);
        var b=Sample(11.1,1);
        foreach(int side in new[]{-1,1})
        {
            Assert.Equal(a.Outlet(side),b.Stream(side,0,.86f,true,0));
            Assert.Equal(a.Muzzle,b.Stream(side,0,-.86f,false,1));
            var tail=b.Stream(side,1,0,true,0);
            Assert.NotEqual(a.Stream(side,1,0,true,0),tail);
            Assert.True(b.Clear(b.Outlet(side),tail));
            Assert.False(b.Clear(b.Outlet(side),b.Center));
            Assert.False((b with {Pip=tail}).Clear(b.Outlet(side),tail));
        }
    }
}

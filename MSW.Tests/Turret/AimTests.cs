using MSW.Turrets;
using System.Numerics;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using static ModularShipWeapons.Core.Cell;
using Xunit;

public class AimTests
{
    static AimController New() => new(AimLimits.T100);
    [Theory]
    [InlineData(179,-179,1)]
    [InlineData(-179,179,-1)]
    public void AcrossSeam(double from,double to,int sign)
    {
        var a=New();
        a.Reset(from,0,TurretAxes.Dual);
        a.SetTarget(to,99);
        a.Advance(.05);
        Assert.Equal(sign*6,a.YawRate,6);
        Assert.Equal(65,a.DesiredElevation);
        a.Advance(3);
        Assert.Equal(to,a.Yaw,6);
        Assert.Equal(65,a.Elevation);
        a.SetTarget(0,-12);
        Assert.Equal(-5,a.DesiredElevation);
    }

    [Theory]
    [InlineData(24)]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void ExactMotionAndStopping(int rate)
    {
        var a=New();
        a.SetTarget(90,60);
        for(int i=1;i<=4*rate;i++)
        {
            var previous=a.YawRate;
            var last=a.ElevationRate;
            a.Advance(1d/rate);
            Assert.InRange(Math.Abs(a.YawRate-previous),0,120d/rate+1e-6);
            Assert.InRange(Math.Abs(a.ElevationRate-last),0,90d/rate+1e-6);
            Assert.InRange(a.YawRate,0,45.000001);
            Assert.InRange(a.ElevationRate,0,30.000001);
            Assert.InRange(a.Yaw,0,90);
            Assert.InRange(a.Elevation,0,60);
            if(i==rate)
            {
                Assert.Equal(36.5625,a.Yaw,6);
                Assert.Equal(25,a.Elevation,6);
            }
        }
        Assert.Equal(90,a.Yaw,6);
        Assert.Equal(60,a.Elevation,6);
        Assert.Equal(0,a.YawRate);
        Assert.Equal(0,a.ElevationRate);
    }

    [Theory]
    [InlineData(TurretAxes.Fixed,0,0)]
    [InlineData(TurretAxes.Yaw,30,0)]
    [InlineData(TurretAxes.Elevation,0,20)]
    [InlineData(TurretAxes.Dual,30,20)]
    public void LimitsAndIndependence(TurretAxes axes,int yaw,int pitch)
    {
        var a=New(); var b=New();
        a.Reset(0,0,axes);
        a.SetTarget(390,20);
        a.Advance(4);
        Assert.Equal(yaw,a.Yaw,6);
        Assert.Equal(pitch,a.Elevation,6);
        Assert.Equal(0,b.Yaw);
        Assert.Equal(0,b.Elevation);
        var optics=a.Optics(new(0,.3f,-.95f));
        Assert.True(Vector3.Distance(Vector3.TransformNormal(-Vector3.UnitZ,optics),a.Actual.Forward)<.00001f);
        Assert.True(Vector3.Distance(Vector3.Transform(new(0,0,-2.5f),a.Actual.Tube),a.Actual.Muzzle)<.00001f);
    }

    [Fact]
    public void WorldAndGridTargetsOnEveryMount()
    {
        foreach(var r in Rotation.All)
        {
            var x=r.Apply(X);var y=r.Apply(Y);var z=r.Apply(Z);
            var q=Quaternion.CreateFromRotationMatrix(new(x.A,x.B,x.C,0,y.A,y.B,y.C,0,z.A,z.B,z.C,0,0,0,0,1));
            var next=q*Quaternion.CreateFromAxisAngle(Vector3.UnitY,.35f);
            var a=New();var b=New();
            a.Direct(q,true,25,13);
            b.Direct(q,false,25,13);
            var initial=Vector3.Transform(a.Target.Forward,q);
            a.Direct(next,true,0,0);
            b.Direct(next,false,0,0);
            a.Advance(4);b.Advance(4);
            Assert.True(Vector3.Distance(initial,Vector3.Transform(a.Actual.Forward,next))<.00001);
            Assert.True(Vector3.Distance(initial,Vector3.Transform(b.Actual.Forward,next))>.1);
        }
    }

    [Fact]
    public void CenteredFeedCompatibleRolls()
    {
        var loader=new PlacedPart("g","l","MSW_Loader100",default);
        foreach(var r in Rotation.All.Where(r=>r.Apply(Y)==Y || r.Apply(Y)==-Y))
        {
            var patch=new Bounds(new(0,0,3),new(1,0,4));
            var min=Bounds.Of(patch.Expand(4).Select(r.Apply)).Min;
            var mag=new PlacedPart("g","m","MSW_MagazineDeep",new Cell(1,r.Apply(Y)==Y?4:7,4)+ -min,r);
            Assert.Equal(r.Apply(Z)==Z || r.Apply(Z)==-Z,ModuleContacts.Inspect([loader,mag]).Any());
            Assert.Empty(ModuleContacts.Inspect([loader,mag with { At=mag.At+X }]));
        }
    }

    [Fact]
    public void AcquisitionStopsDemoAndCameraDoesNotRecoil()
    {
        var turret = new TurretControl();
        turret.Apply("pose 15 20 .14");
        var old = turret.Pose;
        turret.Apply("demo");
        var a = New();
        turret.TakeControl(a);
        Assert.False(turret.Demo);
        Assert.Equal(old.Cradle, a.Optics(Vector3.Zero));
        Assert.NotEqual(old.Muzzle, turret.Pose.Muzzle);
        a.SetTarget(-120, 55);
        a.Advance(.2);
        turret.Follow(a);
        Assert.Equal(a.Actual.Muzzle, turret.Pose.Muzzle);
        Assert.Equal(a.Actual.Forward, turret.Pose.Forward);
        Assert.NotEqual(a.Target.Forward, a.Actual.Forward);
    }

    [Fact]
    public void CustomLimitsAndReversalBrakeSmoothly()
    {
        var a=new AimController(new(10,5,20,10,0,25));
        a.SetTarget(100,90);
        a.Advance(2);
        Assert.Equal(10,a.YawRate);
        Assert.Equal(5,a.ElevationRate);
        Assert.Equal(25,a.DesiredElevation);
        a.SetTarget(-50,-30);
        a.Advance(.25);
        Assert.Equal(5,a.YawRate,6);
        Assert.Equal(2.5,a.ElevationRate,6);
        a.Advance(10);
        Assert.Equal(-50,a.Yaw,6);
        Assert.Equal(0,a.Elevation,6);
        Assert.Throws<ArgumentOutOfRangeException>(()=>new AimController(new(0,5,20,10,0,25)));
    }

    [Fact]
    public void StabilizationRetainsWorldDirectionOutsideElevationLimits()
    {
        var a=New();
        a.Direct(Quaternion.Identity,true,0,20);
        a.Direct(Quaternion.CreateFromAxisAngle(Vector3.UnitX,1.2f),true,0,0);
        Assert.Equal(-5,a.DesiredElevation);
        a.Direct(Quaternion.Identity,true,0,0);
        Assert.Equal(20,a.DesiredElevation,4);
    }

    [Fact]
    public void RearMagazineStaysDisconnectedAndUpgradeObstructionIsSilent()
    {
        var n=new Network(ModuleCatalog.ById.Values.Select(m=>m.Part).Append(ProductionCatalog.Primary));
        n.Put(new("g","t","MSW_T100",new(-3,0,-3)));
        n.Put(new("g","p",ProductionCatalog.Spine,new(-1,-4,2),new(-Z,Y,X)));
        n.Put(new("g","l","MSW_Loader100",new(-1,-4,-1),new(Z,Y,-X)));
        n.Put(new("g","m","MSW_MagazineDeep",new(-10,-1,2),new(-Z,-Y,-X)));
        n.Flush();
        var graph=n.Graphs["t"];
        Assert.Empty(graph.Feeds["l"]);
        Assert.Equal(3,graph.Active.Length);
        Assert.Empty(graph.Issues);
    }

    [Fact]
    public void ConcordiaSideFeedWorksDespiteOccupiedRingSocket()
    {
        // Relative centers from session 36612, in 25 cm cells from the primary.
        foreach(var ring in Rotation.All.Where(r=>r.Apply(Y)==Y))
        foreach(var loader in Rotation.All.Where(r=>r.Apply(Z)==-Z))
        foreach(var mag in Rotation.All.Where(r=>Math.Abs(r.Apply(Y).A)==1 && Math.Abs(r.Apply(Z).C)==1))
        {
            var n=new Network(ModuleCatalog.ById.Values.Select(m=>m.Part).Append(ProductionCatalog.Primary));
            void Place(string id,string key,Cell min,Rotation r)
            {
                var cells=ModuleCatalog.ByKey[key].Part.Cells;
                n.Put(new("g",id,key,min + -Bounds.Of(cells.Select(r.Apply)).Min,r));
            }
            n.Put(new("g","p",ProductionCatalog.Spine,default));
            Place("t","MSW_T100",new(-2,4,-2),ring);
            Place("l","MSW_Loader100",new(0,0,-8),loader);
            Place("m","MSW_MagazineDeep",new(-4,1,-8),mag);
            n.Flush();
            var g=n.Graphs["t"];
            if (loader.Apply(Y).A!=0) { Assert.False(g.Safe); continue; }
            Assert.True(g.Safe);
            Assert.Equal("m",Assert.Single(g.Feeds["l"]));
            Assert.Empty(g.Issues);
        }
    }
}

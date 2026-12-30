using MSW.Turrets;
using Xunit;

public class DamageTests
{
    private readonly DamageRules rules=new();

    [Fact]
    public void QuadraticBudgetsAndAreaLimit()
    {
        Assert.Equal(6.875,rules.Shot(25,RoundKind.AP));
        Assert.Equal(110,rules.Shot(100,RoundKind.AP));
        Assert.Equal(71.5,rules.Shot(100,RoundKind.Tracer));
        Assert.Equal(1760,rules.Shot(400,RoundKind.AP));
        var blast=rules.Shell(100);
        Assert.Equal(33,blast.At(0));
        Assert.Equal(16.5,blast.At(1));
        Assert.Equal(0,blast.At(2));
        Assert.Equal(0,blast.At(3));
        Assert.Equal(132,blast.Total);
        Assert.Equal(16*blast.Total,rules.Shell(400).Total);
        Assert.Equal(0,DamageRules.Remaining(80,40,40,true));
        Assert.Equal(0,DamageRules.Remaining(80,40,1,false));
        Assert.Equal(41,DamageRules.Remaining(80,40,1,true));
    }

    [Theory]
    [InlineData(RoundKind.AP,105,1.5)]
    [InlineData(RoundKind.HE,140,2)]
    [InlineData(RoundKind.Tracer,70,1.5)]
    public void SnapshotAndConfirmedDebit(RoundKind type,double peak,double radius)
    {
        MagazineBalance b=new();
        Assert.Null(MagazineCharge.Capture(b,type,0));
        b.Restore(type,2500);
        var full=MagazineCharge.Capture(b,type,0)!.Value;
        var partial=MagazineCharge.Capture(b,type,1)!.Value;
        Assert.Null(MagazineCharge.Capture(b,type,2));
        Assert.Equal(peak,rules.Magazine(full).Peak);
        Assert.Equal(radius,rules.Magazine(full).Radius);
        Assert.Equal(peak/4,rules.Magazine(partial).Peak);
        Assert.Equal(2500,b[type]); // removal without damage never commits
        Assert.True(full.Consume(b));
        Assert.Equal(500,b[type]);
        Assert.True(partial.Consume(b));
        Assert.False(partial.Consume(b));
        Assert.Equal(0,b[type]);
    }

    [Fact]
    public void ChainReactionsDeferAndDeduplicate()
    {
        BlastQueue<int> queue=new();
        Assert.True(queue.Add(1,100));
        Assert.False(queue.Add(1,100));
        queue.Add(2,50);
        List<long> fired=[];
        void Fire(long id,int value)
        {
            fired.Add(id);
            Assert.False(queue.Add(id,value));
            if(id==1)queue.Add(3,value/2);
        }
        queue.Drain(4,Fire);
        Assert.Equal(new long[]{1,2},fired);
        queue.Add(4,50);
        queue.Drain(1,Fire);
        Assert.Equal(new long[]{1,2,3},fired);
        queue.Clear();
        queue.Drain(4,Fire);
        Assert.Equal(3,fired.Count);
    }

    [Fact]
    public void VehicleTracerUsesIntactContactSnapshot()
    {
        Projectiles p=new();
        var scene=new Plates(18.30,100){Repeat=true};
        p.Spawn(Shot(56,RoundKind.Tracer));
        p.Step(.3,scene);
        Assert.Equal(1,scene.Sweeps);
        Assert.Equal(2,scene.Calls);
        Assert.Equal(46.8,scene.Hp[1],6);
        Assert.Equal(0,p.Count);
    }

    [Fact]
    public void PreflightEndsAtFarGridFaceWithoutClippingProjectile()
    {
        Point3 min=new(-4,-2,-3),max=new(7,2,3);
        double Ray(Point3 start,Point3 aim,double range=2500)=>Clearance.Distance(start,aim,min,max,range);
        Assert.Equal(7,Ray(default,new(2,0,0)));
        Assert.Equal(0,Ray(new(8,0,0),new(1,0,0)));
        Assert.Equal(0,Ray(new(0,3,0),new(1,0,0)));
        Assert.Equal(12,Ray(new(8,0,0),new(-1,0,0)));
        Assert.Equal(2*Math.Sqrt(2),Ray(default,new(1,1,0)),6);
        Assert.Equal(1,Ray(default,new(1,0,0),1));
        Assert.Throws<ArgumentException>(()=>Ray(default,default));
        Assert.Equal(2500,Ballistics.Standard.At(100).Range);
    }

    [Theory]
    [InlineData(109.999999)]
    [InlineData(109.999)]
    [InlineData(109.9951)]
    public void SubCentResidueCannotHitAnotherBlock(double first)
    {
        var plates=new Plates(first,100);
        Projectiles sim=new();
        sim.Spawn(Shot(1));
        sim.Step(.3,plates);
        Assert.Equal(1,plates.Calls);
        Assert.Equal(100,plates.Hp[1]);
        Assert.Equal(0,sim.Count);
    }

    [Fact]
    public void NativeHealthChangeControlsPenetration()
    {
        Assert.Equal(0,DamageRules.Remaining(110,524.66,137.50,true));
        Assert.Equal(0,DamageRules.Remaining(110,350.51,172.46,false));
        Assert.Equal(0,DamageRules.Remaining(24.15,524.66,223.35,false));
        Assert.Equal(0,DamageRules.Remaining(51.61,52.96,1.34,true));
        Assert.Equal(.01,DamageRules.Remaining(110,109.99,0,true),6);
        Assert.Equal(102,DamageRules.Remaining(110,8,0,true));
        Assert.Equal(0,DamageRules.Remaining(110,double.NaN,0,true));
    }

    [Fact]
    public void GeometryRecoversFractionOnlyOnTheSweptSegment()
    {
        var start=new Point3(250616,8862,-12747);
        var end=start+new Point3(12,16,0);
        Assert.Equal(.25,FirePath.RecoverFraction(start,end,start+new Point3(3,4,0)),8);
        Assert.Equal(1,FirePath.RecoverFraction(start,end,end+new Point3(.0003,.0004,0)));
        Assert.Equal(0,FirePath.RecoverFraction(start,end,start-new Point3(.0003,.0004,0)));
        Assert.Throws<InvalidOperationException>(()=>FirePath.RecoverFraction(start,end,end+new Point3(.02,0,0)));
        Assert.Throws<InvalidOperationException>(()=>FirePath.RecoverFraction(start,end,new(double.NaN,0,0)));
        Assert.Throws<InvalidOperationException>(()=>FirePath.RecoverFraction(start,start,start));
    }

    [Fact]
    public void ThinPaneAndBackstopRetainOrderAndSweepGeometry()
    {
        var plates=new Plates(8,200){X=[1,1.0131],Repeat=true};
        Projectiles sim=new();
        List<Impact> hits=[];
        sim.Impacted+=hits.Add;
        sim.Spawn(Shot(1));
        sim.Step(.3,plates);
        Assert.Equal(2,hits.Count);
        Assert.Equal(new[]{0,1},hits.Select(h=>h.Ordinal));
        Assert.Equal(98,plates.Hp[1]);
        Assert.All(hits,h=>{ Assert.Equal(default(Point3),h.From);Assert.Equal(new Point3(3,0,0),h.To); });
        Assert.Equal(.0131,hits[1].Hit.Position.X-hits[0].Hit.Position.X,6);
    }

    private sealed class Plates(params double[] health) : IImpactWorld
    {
        public readonly double[] Hp=health;
        public double[] X=[1,1.5,4,5,11];
        public int Calls;
        public bool Repeat;
        public Point3 End;
        private readonly DamageRules rules=new();
        public double Budget(in Launch s)=>rules.Shot(s.Gauge,s.Shot.Type);
        public Point3 Gravity(Point3 p,long id)=>default;
        public int Sweeps;
        public Contact? Sweep(Point3 a,Point3 b)=>throw new NotSupportedException();
        public void Trace(Point3 a,Point3 b,ContactPath path)
        {
            Sweeps++;
            for(int i=Hp.Length-1;i>=0;i--)
            {
                if(X[i]<a.X || X[i]>b.X || Hp[i]<=0)continue;
                var contact=new Contact(new(X[i],0,0),default,1,i,1);
                path.Add((X[i]-a.X)/(b.X-a.X),contact);
                if(Repeat)path.Add((X[i]-a.X)/(b.X-a.X),contact);
            }
        }
        public double Resolve(in Impact h,double amount)
        {
            Calls++;
            int i=(int)h.Hit.Block;
            double before=Hp[i];
            Hp[i]=Math.Max(0,before-amount);
            return DamageRules.Remaining(amount,before,Hp[i],Hp[i]==0);
        }
        public int Failures;
        public void QueryFailed(Exception e)=>Failures++;
        public void Segment(long id,in Launch s,Point3 a,Point3 b,double dt)=>End=b;
    }

    private static Launch Shot(long n,RoundKind kind=RoundKind.AP)=>new(1,1,100,
        new(n,0,1,kind,25),0,default,new(1,0,0),default,new(10,10));

    [Theory]
    [InlineData(RoundKind.AP,40)]
    [InlineData(RoundKind.Tracer,78.5)]
    public void DamagedAdjacentThenSeparatedAcrossTicks(RoundKind type,double expected)
    {
        var scene=new Plates(10,40,100);
        Projectiles p=new();
        p.Spawn(Shot(1,type));
        p.Step(.2,scene);
        Assert.Equal(1,p.Count);
        Assert.Equal(2,scene.End.X);
        p.Step(.4,scene);
        Assert.Equal(0,p.Count);
        Assert.Equal(3,scene.Calls);
        Assert.Equal(expected,scene.Hp[2]);
        Assert.Equal(4,scene.End.X);
    }

    [Fact]
    public void ConcurrentOverkillStopsAtRangeAndDuplicateShapesAreIgnored()
    {
        Projectiles p=new();
        var scene=new Plates(110,1,1,1,1);
        for(int i=1;i<=1000;i++)p.Spawn(Shot(i));
        p.Step(2,scene);
        Assert.Equal(0,p.Count);
        Assert.Equal(4,scene.Calls);
        Assert.Equal(1,scene.Hp[4]);
        Assert.Equal(10,scene.End.X);
        scene=new Plates(10){Repeat=true};
        p.Spawn(Shot(1001));
        p.Step(1,scene);
        Assert.Equal(1,scene.Calls);
        Assert.Equal(0,scene.Failures);
        Assert.Equal(1,scene.Sweeps);
        Assert.Equal(0,p.Count);
    }
}

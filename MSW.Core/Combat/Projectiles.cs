namespace MSW.Turrets;

public readonly record struct Ballistics(double Speed,double Range)
{
    public static readonly BallisticTable Standard=new((25,1600,1500),(50,1400,2000),
        (100,1200,2500),(150,1000,3000),(200,850,3500),(250,750,4000),(300,650,4500),(400,500,5000));
}

public sealed class BallisticTable
{
    private readonly (int Gauge,double Speed,double Range)[] rows;
    public BallisticTable(params (int Gauge,double Speed,double Range)[] values)
    {
        rows=values.ToArray();
        int last=0;
        foreach(var row in rows)
        {
            if(row.Gauge<=last || !(row.Speed>0 && row.Range>0) || !double.IsFinite(row.Speed+row.Range))
                throw new ArgumentException("Invalid ballistic anchors");
            last=row.Gauge;
        }
        if(last==0)throw new ArgumentException("Missing ballistic anchors");
    }
    public Ballistics At(int gauge)
    {
        var a=rows[0];
        if(gauge<a.Gauge)throw new ArgumentOutOfRangeException(nameof(gauge));
        foreach(var b in rows)
        {
            if(gauge==b.Gauge)return new(b.Speed,b.Range);
            if(gauge<b.Gauge)
            {
                double t=(double)(gauge-a.Gauge)/(b.Gauge-a.Gauge);
                return new(a.Speed+t*(b.Speed-a.Speed),a.Range+t*(b.Range-a.Range));
            }
            a=b;
        }
        throw new ArgumentOutOfRangeException(nameof(gauge));
    }
}

// Keep world coordinates in double precision even far from the origin.
public readonly record struct Point3(double X,double Y,double Z)
{
    public double Length=>Math.Sqrt(X*X+Y*Y+Z*Z);
    public static Point3 operator +(Point3 a,Point3 b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
    public static Point3 operator -(Point3 a,Point3 b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    public static Point3 operator *(Point3 a,double b)=>new(a.X*b,a.Y*b,a.Z*b);
}

public readonly record struct Launch(int Grid,long Weapon,int Gauge,ShotEvent Shot,uint Color,
    Point3 Muzzle,Point3 Direction,Point3 Inherited,Ballistics Profile,long Probe=0)
{
    public bool IsTracer=>Shot.Type==RoundKind.Tracer;
}
public static class FirePath
{
    // A native shape may report a fraction outside [0,1]. Recover only
    // from a finite contact on the swept chord, including 1 mm endpoint drift.
    public static double RecoverFraction(Point3 from,Point3 to,Point3 position)
    {
        var d=to-from;
        var p=position-from;
        double lengthSquared=d.X*d.X+d.Y*d.Y+d.Z*d.Z;
        if(!(lengthSquared>0 && double.IsFinite(lengthSquared)))
            throw new InvalidOperationException("Degenerate collision segment");
        double t=Math.Clamp((p.X*d.X+p.Y*d.Y+p.Z*d.Z)/lengthSquared,0,1);
        if(!((p-d*t).Length<=.001))
            throw new InvalidOperationException("Invalid collision point outside sweep");
        return t;
    }

    // Candidate order is unspecified. Commit the fraction only after native solid and owner tests.
    public static bool Closer(double fraction,double nearest)
    {
        if(!double.IsFinite(fraction) || fraction<0 || fraction>1)
            throw new InvalidOperationException("Invalid collision fraction");
        return fraction<nearest;
    }
    public static bool Obstructed(int sourceGrid,bool ownBarrelHit,int? firstForwardGrid)=>
        ownBarrelHit || firstForwardGrid==sourceGrid;
}

public readonly record struct Contact(Point3 Position,Point3 Normal,long Target,long Block,int Grid);
public readonly record struct Impact(Launch Source,Contact Hit,Point3 Incoming,double Time)
{
    public int Ordinal {get;init;}
    public Point3 From {get;init;}
    public Point3 To {get;init;}
}
public interface IFlightWorld
{
    Point3 Gravity(Point3 position,long probe);
    Contact? Sweep(Point3 from,Point3 to);
    void QueryFailed(Exception error);
    void Segment(long id,in Launch source,Point3 from,Point3 to,double seconds);
}

public interface IImpactWorld : IFlightWorld
{
    double Budget(in Launch source);
    void Trace(Point3 from,Point3 to,ContactPath path);
    double Resolve(in Impact impact,double remaining);
}

public sealed class Projectiles
{
    public const double Lifetime=20;
    private struct Shell(long id,Launch start)
    {
        internal readonly long Id=id;
        internal readonly Launch Start=start;
        internal Point3 Position=start.Muzzle, Relative=start.Direction*start.Profile.Speed;
        internal double? Budget;
        internal HashSet<long>? Destroyed;
        internal double Remaining=start.Profile.Range,Age;
    }
    private readonly List<Shell> live=new();
    private readonly Dictionary<(int,long),long> latest=new();
    private readonly ContactPath path=new();
    private long serial;
    public int Count=>live.Count;
    public event Action<Impact>? Impacted;
    public void Clear(){ live.Clear(); latest.Clear(); Impacted=null; }

    public bool Spawn(in Launch source)
    {
        var key=(source.Grid,source.Weapon);
        if(latest.TryGetValue(key,out long n) && n>=source.Shot.Number)return false;
        latest[key]=source.Shot.Number;
        live.Add(new(++serial,source));
        return true;
    }

    public void Step(double seconds,IFlightWorld world)
    {
        if(!(seconds>0) || !double.IsFinite(seconds))return;
        for(int i=live.Count-1;i>=0;i--)
        {
            var s=live[i];
            var source=s.Start;
            double dt=Math.Min(seconds,Lifetime-s.Age);
            var gravity=world.Gravity(s.Position,source.Probe);
            var relative=(s.Relative+gravity*(dt*.5))*dt;
            double distance=relative.Length;
            if(!double.IsFinite(distance))throw new InvalidOperationException("Nonfinite trajectory");
            // Clip the swept chord and its inherited displacement by the same time fraction.
            double fraction=distance>s.Remaining ? s.Remaining/distance : 1;
            var end=s.Position+(relative+source.Inherited*dt)*fraction;
            var sweepEnd=end;
            dt*=fraction;
            Contact? hit;
            try
            {
                var combat=world as IImpactWorld;
                if(combat!=null)
                {
                    path.Clear();
                    if(end!=s.Position)combat.Trace(s.Position,end,path);
                }
                while(true)
                {
                    hit=end==s.Position ? null : combat==null ? world.Sweep(s.Position,end)
                        : path.Next(s.Destroyed);
                    if(combat==null || hit is not {} h0)break;
                    double elapsed=dt*Math.Clamp((h0.Position-s.Position).Length/(end-s.Position).Length,0,1);
                    var impact=new Impact(source,h0,s.Relative+gravity*elapsed+source.Inherited,source.Shot.Time+s.Age+elapsed){From=s.Position,To=end,Ordinal=s.Destroyed?.Count??0};
                    double budget=s.Budget??combat.Budget(source);
                    double left=combat.Resolve(impact,budget);
                    if(!(left>=DamageRules.MinimumCarry && left<budget) || h0.Block==-1 || s.Destroyed?.Count>=127)break;
                    Impacted?.Invoke(impact);
                    (s.Destroyed??=new()).Add(h0.Block);
                    s.Budget=left;
                }
            }
            catch(Exception e)
            {
                // Discard only this shell. Never let an unchecked segment pass through a target.
                live[i]=live[^1];
                live.RemoveAt(live.Count-1);
                world.QueryFailed(e);
                continue;
            }
            if(hit is {} contact)
            {
                dt*=Math.Clamp((contact.Position-s.Position).Length/(end-s.Position).Length,0,1);
                end=contact.Position;
            }
            var from=s.Position;
            s.Position=end;
            s.Age+=dt;
            s.Relative+=gravity*dt;
            s.Remaining-=distance;
            if(hit.HasValue || s.Remaining<=0 || s.Age>=Lifetime)
            {
                live[i]=live[^1];
                live.RemoveAt(live.Count-1);
            }
            else live[i]=s;
            if(hit is {} h)Impacted?.Invoke(new(source,h,s.Relative+source.Inherited,source.Shot.Time+s.Age){From=from,To=sweepEnd,Ordinal=s.Destroyed?.Count??0});
            world.Segment(s.Id,in source,from,end,dt);
        }
    }
}

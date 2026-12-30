namespace MSW.Turrets;

// Transient simulation state. A world restart cannot reuse a previous session's clock.
public struct TracerWindow
{
    private double? until;
    public void Commit(ShotEvent shot)
    {
        if(shot.Type==RoundKind.Tracer)until=shot.Time+Accuracy.TracerSeconds;
    }
    public bool Active(double now)=>now<=until;
    public double Remaining(double now)=>Math.Max(0,until.GetValueOrDefault(now)-now);
}

public readonly record struct FireControl(int Online,int Powered,double Demand,double Delivered,double Factor)
{
    public static FireControl Empty=>new(0,0,0,0,1);
    public double Potential=>Math.Pow(1-Accuracy.ComputerBonus,Online);
    public FireControl Add(bool connectedAndLive,bool firing,double kw) =>
        AddRated(connectedAndLive,firing,kw,Accuracy.ComputerKw,Accuracy.ComputerBonus);

    public FireControl AddRated(bool connectedAndLive,bool firing,double kw,double rated,double amount)
    {
        if(!connectedAndLive)return this;
        var demand=firing?rated:0;
        var flow=double.IsFinite(kw)?Math.Clamp(kw,0,demand):0;
        return new(Online+1,Powered+(flow>0?1:0),Demand+demand,Delivered+flow,
            Factor*(1-amount*flow/rated));
    }
}

public readonly record struct Accuracy(double Length,double HeatFactor,FireControl Computers,bool Traced,double Remaining)
{
    public const double FloorDegrees=.03,LengthScale=.6,LengthOffset=1,MaxHeatPenalty=.25,
        ComputerKw=250,ComputerBonus=.2,TracerSeconds=.5,TracerFactor=.7;
    public static Accuracy Evaluate(double length,double heat,double capacity,FireControl computers,TracerWindow window,double now)
    {
        double f=Math.Clamp(heat/capacity,0,1);
        return new(length,1+MaxHeatPenalty*f*f*f,computers,window.Active(now),window.Remaining(now));
    }
    public double Base=>FloorDegrees+LengthScale/(Length+LengthOffset);
    public double Degrees=>Base*HeatFactor*Computers.Factor*(Traced?TracerFactor:1);
    public double Radius(double distance)=>distance*Math.Tan(Degrees*Math.PI/180);
    public string Describe(int installed,double range)=>
        $"Max radius {Radius(1000):0.00} m at 1,000 m\n"+
        $"Range {range:N0} m   Spread radius {Radius(range):0.00} m\n"+
        (installed>0 ? $"Fire control {Computers.Powered}/{installed} powered   {1-Computers.Factor:P1} less spread\n" : "")+
        (Traced ? $"Tracer bonus {Remaining:0.0} s remaining\n" : "");

    private static Point3 Cross(Point3 a,Point3 b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    // SplitMix64, stateless across attempts. Use grid-local axes for stable roll.
    private static ulong Mix(ulong x)
    {
        unchecked
        {
            x=(x^(x>>30))*0xbf58476d1ce4e5b9UL;
            x=(x^(x>>27))*0x94d049bb133111ebUL;
            return x^(x>>31);
        }
    }
    public static ulong Weapon(int grid,int x,int y,int z)=>
        Mix(((ulong)(uint)grid<<32)|(uint)x)^Mix((((ulong)(uint)y<<32)|(uint)z)+0x9e3779b97f4a7c15UL);
    public Point3 Sample(Point3 axis,ulong weapon,long nextShot)
    {
        var seed=Mix(weapon) + (ulong)nextShot*0x9e3779b97f4a7c15UL;
        const double unit=1.0/(1UL<<53);
        double u=(Mix(seed)>>11)*unit, v=(Mix(seed+0xd1b54a32d192ed03UL)>>11)*unit;
        var n=axis*(1/axis.Length);
        var right=Cross(n,Math.Abs(n.Y)<.9?new(0,1,0):new(1,0,0));
        right*=1/right.Length;
        // Uniform cos(theta), using the half-angle identity for narrow cones.
        double h=Math.Sin(Degrees*Math.PI/360);
        double d=2*h*h*u;
        var (sin,cos)=Math.SinCos(Math.Tau*v);
        return n*(1-d)+(right*cos+Cross(n,right)*sin)*Math.Sqrt(d*(2-d));
    }
}

namespace MSW.Turrets;

public readonly record struct Gauge(double Stored,double Capacity,bool Overflow=false)
{
    public bool Known => double.IsFinite(Stored) && double.IsFinite(Capacity) && Stored>=0 && Capacity>=0;
    public double Fill => Known && Capacity>0 ? Math.Clamp(Stored/Capacity,0,1) : 0;
}

// The last shot can overshoot capacity. Remember the held value so the
// warning bar starts moving on the first cooling tick, even above capacity.
public struct OverheatBar
{
    private double peak;
    public float Sample(Gauge heat,bool overheated,bool holding)
    {
        if(!overheated || !heat.Known || heat.Stored<=0)
        {
            peak=0;
            return 0;
        }
        if(holding)peak=heat.Stored;
        // Entering mid-cooldown has no peak sample. Use the heat gauge.
        return peak>0 ? (float)Math.Min(1,heat.Stored/peak) : (float)heat.Fill;
    }
}

public static class Instruments
{
    // Sample the committed shot directly. Repeated frames, pause and dry
    // trigger input cannot restart the kick. No displacement of the bore.
    public static float TickKick(ShotEvent shot,double time,double entered,bool reduced)
    {
        double age=time-shot.Time;
        if(reduced || shot.Number<=0 || !(shot.Time>entered) || age<0 || age>=.145) return 0;
        double left=1-age/.145;
        return (float)(7*left*left);
    }

    public static double Penalty(Accuracy aim)
    {
        var cold = (aim with { HeatFactor=1 }).Degrees;
        return cold>0 ? Math.Clamp(aim.Degrees/cold-1,0,Accuracy.MaxHeatPenalty) : 0;
    }

    public static double Radius(Accuracy aim) =>
        (22+144*Penalty(aim))*(aim.Traced ? Accuracy.TracerFactor : 1);

    public static double Ease(double radius, Accuracy aim,double seconds,bool reduced)
    {
        double target=Radius(aim);
        if (reduced || radius<=0) return target;
        double tau=aim.Traced && radius>target ? .032 : .066;
        return target+(radius-target)*Math.Exp(-Math.Max(0,seconds)/tau);
    }
}

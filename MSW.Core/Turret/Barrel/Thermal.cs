namespace MSW.Turrets;

public readonly record struct ThermalSample(long Episode,double Time,double Heat,double Capacity,double Peak,bool Locked)
{
    public long Source {get;init;}
    public double Fraction=>double.IsFinite(Heat+Capacity) && Capacity>0 ? Math.Clamp(Heat/Capacity,0,1) : 0;
    public double Density=>Locked && Peak>0 && double.IsFinite(Peak+Heat) ? Math.Clamp(Heat/Peak,0,1) : 0;
    public double Glow
    {
        get
        {
            double x=Fraction;
            static double Ease(double t)=>t*t*(3-2*t);
            return x<=.60 ? 0 : x<.8 ? .25*Ease((x-.6)/.2) :
                x<.95 ? .25+.45*Ease((x-.8)/.15) : .7+.3*Ease((x-.95)/.05);
        }
    }

    public const int Bands=12;
    private const double Red=.19;
    // Interpolate the final four emissive bands without stepping the jet
    // on every material change. EmissiveRedOff is already visually cold.
    public double LitFraction
    {
        get
        {
            double glow=Glow;
            if(glow<=Red)return 0;
            double bands=Bands*(1-Red/glow);
            return Math.Min(1,bands/4);
        }
    }
    public double Vapor=>Density*LitFraction;
    public static float SightVapor(Gauge heat,bool locked,float remaining)=>
        locked ? (float)(new ThermalSample(0,0,heat.Stored,heat.Capacity,0,true).LitFraction*remaining) : 0;

    // Material states are discrete. Stagger transitions from the tip back.
    public int Finish(int band)
    {
        double x=Glow, u=(band+1d)/Bands;
        double level=x*u;
        return level>.76 ? 3 : level>Red ? 2 : level>.26-.23*u ? 1 : 0;
    }
}

public struct VentCycle
{
    private long episode;
    private bool attached;
    private double next;
    public enum Pulse { None, Pressure, Flow }
    public Pulse Observe(in ThermalSample sample,bool external=false)
    {
        bool onset=attached && episode!=sample.Episode && sample.Locked;
        bool changed=!attached || episode!=sample.Episode;
        attached=true;
        episode=sample.Episode;
        if(!(sample.Vapor>0)) { next=0;return Pulse.None; }
        // Allow roundoff when a 60 Hz sample lands on the external deadline.
        if(!changed && sample.Time+(external ? 1e-8 : 0)<next)return Pulse.None;
        double gap=external ? VentStream.Interval(sample.Vapor) : .065+.075*(1-sample.Vapor);
        next=sample.Time+gap;
        return onset ? Pulse.Pressure : Pulse.Flow;
    }
}

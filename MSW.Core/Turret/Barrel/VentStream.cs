namespace MSW.Turrets;

// One parcel of expanding vapor. Keep a narrow throat through the
// first part of travel, then let entrained gas spread and slow the jet.
public readonly record struct VentStream(float Scale,float Pressure,float Phase,bool Onset)
{
    public const int PeakAlpha=32;
    public const double Life=.195;
    public double Lifetime=>Life*(.24+.76*Pressure);
    public static double Interval(double density)=>1d/60+.047*(1-Math.Clamp(density,0,1));
    public static VentStream Release(in ThermalSample sample,float scale,int side,bool onset)
    {
        if(!(sample.Vapor>0) || !double.IsFinite(sample.Time))return default;
        float phase=(float)((sample.Time*43+side*1.9+sample.Episode*.63)%Math.Tau);
        return new(scale,(float)Math.Sqrt(sample.Vapor),phase,onset);
    }

    public readonly record struct State(float Reach,float Lift,float Spread,float Size,int Alpha);
    public State At(double age)
    {
        if(Pressure<=0 || !double.IsFinite(age) || age<0 || age>=Lifetime)return default;
        float t=(float)(age/Lifetime),tail=t*t;
        float growth=(float)(age/Life);
        float wave=MathF.Sin(Phase+3*growth);
        float twist=MathF.Sin(Phase*2-5*t);
        float thrust=(Onset ? 1.27f : 1)*(.3f+.7f*Pressure)*Scale;
        // Scale distance by lifetime too. Otherwise a shorter puff would
        // cross the same distance faster as the tube cooled.
        thrust*=(float)(Lifetime/Life);
        float reach=thrust*t*(1.88f-.72f*t);
        float lift=tail*thrust*(.23f+.13f*wave);
        float spread=tail*thrust*.11f*twist;
        float size=Scale*(Onset ? 1.2f : 1)*(.7f+.3f*Pressure)*
            (.039f+.036f*growth+growth*growth*(.22f+.044f*wave));
        float end=Math.Clamp((t-.5f)*2,0,1);
        float fade=1-end*end*(3-2*end);
        return new(reach,lift,spread,size,(int)(PeakAlpha*Pressure*fade));
    }
}

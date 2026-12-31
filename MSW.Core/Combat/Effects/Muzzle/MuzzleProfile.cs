namespace MSW.Turrets;

public readonly record struct MuzzleProfile(float Length,float Width,float Flame,float Radius,
    float Intensity,float SmokeLife,int Sparks)
{
    public const float SightLight=.18f,SightColor=.32f,SightSmoke=.22f;
    public const int MaxSparks=9;
    public const float DurationScale=.75f;
    public static MuzzleProfile For(double mm,bool air=false)
    {
        float gauge=double.IsFinite(mm) ? Math.Clamp((float)mm,25,400) : 25;
        var target=MuzzleArt.Gauge(gauge);
        float k=MathF.Sqrt(gauge/100);
        float radius=4.6f*k;
        var smoke=MuzzleArt.Tile(MuzzleLayer.Smoke);
        return new(target.Length,target.Width,target.Flame*DurationScale,radius,3.8f*radius*radius,
            (smoke.End-smoke.Start)*DurationScale*(air ? 1 : .55f)*(.42f+.58f*k),
            Math.Clamp((int)MathF.Round(k*5),2,MaxSparks));
    }
    public float SpeedScale=>Flame/MuzzleArt.Tile(MuzzleLayer.PlumeA).End;
    public float Delay=>MuzzleArt.Tile(MuzzleLayer.Smoke).Start*SpeedScale;
    public float Tail=>MuzzleArt.Tile(MuzzleLayer.Gas).End*SpeedScale;
    public float End=>Delay+SmokeLife;
    public float Duration(MuzzleLayer layer)=>layer switch
    {
        MuzzleLayer.Glow=>MuzzleArt.LightEnd*SpeedScale,
        MuzzleLayer.Smoke=>SmokeLife,MuzzleLayer.Spark=>Tail,
        _=>MuzzleArt.Tile(layer).End*SpeedScale
    };
}

// Stateless keyed samples. There is no mutable sequence shared with firing,
// dispersion or another layer. Changing spark count cannot change the plume.
public readonly record struct MuzzleSeed(long Source,long Shot)
{
    public float Signed(int stream)
    {
        unchecked
        {
            ulong z=(ulong)Source*0x9e3779b97f4a7c15UL+(ulong)Shot*0xd1342543de82ef95UL+
                    (ulong)stream*0xa0761d6478bd642fUL;
            z=(z^(z>>30))*0xbf58476d1ce4e5b9UL;
            z=(z^(z>>27))*0x94d049bb133111ebUL;
            return ((z^(z>>31))>>40)*(2f/16777216)-1;
        }
    }
}

// The supplied flipbooks already include expansion, breakup and fading.
// These gates only select active layers. Do not apply a second flame curve.
public readonly record struct MuzzleEnvelope(float White,float Fire,float Gas,float Light,float Smoke,float Sparks)
{
    public static MuzzleEnvelope At(in MuzzleProfile p,double seconds)
    {
        if(!(seconds>=0 && seconds<p.End))return default;
        float age=(float)seconds;
        float t=Math.Clamp(age/p.Tail,0,1);
        return new(age<p.Duration(MuzzleLayer.Core) ? 1 : 0,age<p.Flame ? 1 : 0,
            age<p.Tail ? 1 : 0,MuzzleArt.Light(age/p.SpeedScale),
            age>=p.Delay ? Math.Clamp((age-p.Delay)/.024f,0,1) : 0,
            Math.Clamp(t*6,0,1)*(1-t*t));
    }
}

using System.Text.Json;

namespace MSW.Turrets;

public enum MuzzleLayer { Core, PlumeA, PlumeB, PlumeC, Gas, Front, Smoke, Glow, Spark }

public readonly record struct MuzzleTile(float Width,float Height,float Anchor,float Start,float End,
    int Frames,bool Additive)
{
    public float Center(float width)=>width*(.5f-Anchor);
    public float Phase(float elapsed,float duration)=>Math.Clamp(elapsed/duration,0,1)*(Frames-1);
}

// Parse the embedded authoring manifest once. The installation does not
// depend on the location of source PNGs or the authoring environment.
public static class MuzzleArt
{
    private static readonly MuzzleTile[] tiles=new MuzzleTile[Enum.GetValues<MuzzleLayer>().Length];
    private static readonly (float Gauge,float Length,float Width,float Seconds)[] gauges;
    private static readonly (float Time,float Power)[] light;
    static MuzzleArt()
    {
        using var file=typeof(MuzzleArt).Assembly.GetManifestResourceStream("MSW.Muzzle.json")
            ?? throw new InvalidDataException("Missing muzzle manifest");
        using var doc=JsonDocument.Parse(file);
        var root=doc.RootElement;
        int pixels=root.GetProperty("framePixels").GetInt32();
        foreach(var layer in Enum.GetValues<MuzzleLayer>())
        {
            var item=root.GetProperty("layers").GetProperty(layer.ToString());
            var size=item.GetProperty("quadMeters100");
            var anchor=item.GetProperty("anchorPx");
            bool timed=item.TryGetProperty("timeMs100",out var time);
            if(anchor[1].GetSingle()!=pixels/2f)throw new InvalidDataException("Unexpected vertical anchor");
            tiles[(int)layer]=new(size[0].GetSingle(),size[1].GetSingle(),anchor[0].GetSingle()/pixels,
                timed ? time[0].GetSingle()/1000 : 0,timed ? time[1].GetSingle()/1000 : 0,
                item.GetProperty("frames").GetInt32()==16 ? MuzzleVolume.Frames : 1,item.GetProperty("blend").GetString()=="add");
        }
        gauges=root.GetProperty("gaugeMm_lengthM_widthM_flameMs").EnumerateArray()
            .Select(x=>(x[0].GetSingle(),x[1].GetSingle(),x[2].GetSingle(),x[3].GetSingle()/1000)).ToArray();
        light=root.GetProperty("light_ms_relative").EnumerateArray()
            .Select(x=>(x[0].GetSingle()/1000,x[1].GetSingle())).ToArray();
    }

    public static MuzzleTile Tile(MuzzleLayer layer)=>tiles[(int)layer];
    public static (float Length,float Width,float Flame) Gauge(float mm)
    {
        int i=1;
        while(i<gauges.Length-1 && gauges[i].Gauge<mm)i++;
        var a=gauges[i-1];var b=gauges[i];
        float t=Math.Clamp((mm-a.Gauge)/(b.Gauge-a.Gauge),0,1);
        return (a.Length+(b.Length-a.Length)*t,a.Width+(b.Width-a.Width)*t,a.Seconds+(b.Seconds-a.Seconds)*t);
    }
    public static float LightEnd=>light[^1].Time;
    public static float Light(float time)
    {
        for(int i=1;i<light.Length;i++)
        {
            var a=light[i-1];var b=light[i];
            if(time<=b.Time)return a.Power+(b.Power-a.Power)*Math.Clamp((time-a.Time)/(b.Time-a.Time),0,1);
        }
        return 0;
    }
    public static float FrontWeight(double dot)
    {
        float t=Math.Clamp(((float)dot-.72f)/.26f,0,1);
        return t*t*(3-2*t);
    }
}

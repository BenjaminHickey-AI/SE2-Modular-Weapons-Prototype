namespace MSW.Turrets;

public enum CueKind { Muzzle, Entry, Exit, ShellBlast, MagazineBlast }
public readonly record struct CombatCue(CueKind Kind,long Source,long Shot,int Ordinal,double Time,
    Point3 Position,Point3 Direction,Point3 Velocity,double Size)
{
    public long Published {get;init;}
    public bool Fresh(double now,long ticks)=>now-Time<=VisualLimits.Stale && Time-now<=.1 &&
        ticks-Published<=VisualLimits.Stale*1000;
    public bool Same(in CombatCue other)=>Kind==other.Kind && Source==other.Source &&
        Shot==other.Shot && Ordinal==other.Ordinal;
}

// Scale existing native emitters only. The magnified sight has its own optical spill.
public readonly record struct DischargeProfile(float FlashScale)
{
    public static DischargeProfile For(bool gunner)=>new(gunner ? 1 : 3.5f);
    public static int SightVapor(bool onset,float density)=>
        (int)((onset ? 128 : 94)*MathF.Sqrt(Math.Clamp(density,0,1)));
}

public static class VisualLimits
{
    public const int Pending=128,Transient=48,Flashes=8,Lights=20,Pairs=12,PerFrame=16;
    public const double Stale=.18,Distance=1100,VentDistance=220,Nearby=120;
    public static bool Retire(double clock,double end,double distance,bool vent)=>
        clock>=end || !double.IsFinite(distance) || distance>(vent ? VentDistance : Distance);
    public static float Flash(double gauge)=>(float)(.38+.72*Math.Sqrt(Math.Clamp((gauge-25)/75,0,1)));
}

// Session-scoped single-consumer ring. Replace stale work instead of catching up.
public sealed class CueBuffer
{
    private readonly CombatCue[] ring=new CombatCue[VisualLimits.Pending];
    private int start,count;
    public void Push(in CombatCue cue)
    {
        if(!double.IsFinite(cue.Position.Length+cue.Direction.Length+cue.Velocity.Length+cue.Size+cue.Time))return;
        for(int i=count-1;i>=0;i--)
            if(ring[(start+i)%ring.Length].Same(cue))return;
        if(count==ring.Length){start=(start+1)%ring.Length;count--;}
        ring[(start+count++)%ring.Length]=cue;
    }
    public int Take(Span<CombatCue> output)
    {
        int n=Math.Min(count,output.Length);
        for(int i=0;i<n;i++)output[i]=ring[(start+count-n+i)%ring.Length];
        Clear();
        return n;
    }
    public void Clear()=>start=count=0;
}

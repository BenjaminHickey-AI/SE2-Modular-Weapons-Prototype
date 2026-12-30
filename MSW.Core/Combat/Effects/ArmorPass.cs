namespace MSW.Turrets;

// The distance is measured from the start of this sweep in the box frame.
// A positive carry alone says nothing about where the back face is.
public readonly record struct ArmorSurface(bool Metal,double Back=0,bool Exposed=false)
{
    public static double BackFace(Point3 from,Point3 to,Point3 half,double confirmed)
    {
        double length=(to-from).Length;
        if(!(length>0 && half.X>0 && half.Y>0 && half.Z>0) ||
           !double.IsFinite(length+half.Length+confirmed))return 0;
        double near=double.NegativeInfinity,far=double.PositiveInfinity;
        bool Slab(double a,double b,double h)
        {
            double d=(b-a)/length;
            if(Math.Abs(d)<1e-10)return Math.Abs(a)<h;
            double p=(-h-a)/d,q=(h-a)/d;
            near=Math.Max(near,Math.Min(p,q));
            far=Math.Min(far,Math.Max(p,q));
            return far>near;
        }
        return Slab(from.X,to.X,half.X) && Slab(from.Y,to.Y,half.Y) && Slab(from.Z,to.Z,half.Z) &&
            Math.Abs(near-confirmed)<.004 && far>confirmed+.001 && far<length-.002 ? far : 0;
    }
}

// One ordered, confirmed sweep. Delay the back face until the next real
// contact (or the clear end) proves that the projectile crossed free space.
public struct ArmorPass
{
    private double back;
    private bool exposed;
    private CombatCue exit;
    private int ordinal;
    private double previous;
    public void Contact(in Impact impact,ArmorSurface surface,bool continued,CueBuffer output)
    {
        var source=impact.Source;
        var hit=impact.Hit;
        double at=(hit.Position-impact.From).Length;
        if(ordinal>0 && Math.Abs(at-previous)<.001)
        {
            if(!continued)exposed=false;
            return;
        }
        bool seam=back>0 && at<=back+.004;
        if(!seam)Finish(at,output);
        previous=at;
        ordinal=impact.Ordinal+1;
        if(!seam && surface.Metal && hit.Normal.Length>.01)
            output.Push(new(CueKind.Entry,source.Weapon,source.Shot.Number,ordinal,impact.Time,
                hit.Position,hit.Normal,default,source.Gauge));
        if(!continued || !surface.Metal || !(surface.Back>at))
        {
            back=0;exposed=false;return;
        }
        if(surface.Back<back)return;
        back=surface.Back;
        exposed=surface.Exposed;
        var delta=impact.To-impact.From;
        var axis=delta*(1/delta.Length);
        exit=new(CueKind.Exit,source.Weapon,source.Shot.Number,ordinal,
            impact.Time+(back-at)/Math.Max(1,impact.Incoming.Length),impact.From+axis*back,
            impact.Incoming,default,source.Gauge);
    }
    public void Finish(double distance,CueBuffer output)
    {
        if(exposed && distance>back+.001)output.Push(exit);
        exposed=false;back=0;
    }
}

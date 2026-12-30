namespace MSW.Turrets;

// A clearance check can only deny fire up to the last possible point on the
// firing grid. Keep the entire prefix so a nearer external target still wins.
public static class Clearance
{
    public static double Distance(Point3 muzzle,Point3 barrel,Point3 min,Point3 max,double range)
    {
        double length=barrel.Length;
        if(!(range>0 && length>0) || !double.IsFinite(length+range))
            throw new ArgumentException("Invalid firing ray");
        double enter=0,exit=range;
        void Clip(double x,double d,double low,double high)
        {
            if(!double.IsFinite(x+low+high) || low>high)throw new ArgumentException("Invalid grid bounds");
            if(d==0)
            {
                if(x<low || x>high)exit=-1;
                return;
            }
            double a=(low-x)/d,b=(high-x)/d;
            enter=Math.Max(enter,Math.Min(a,b));
            exit=Math.Min(exit,Math.Max(a,b));
        }
        Clip(muzzle.X,barrel.X/length,min.X,max.X);
        Clip(muzzle.Y,barrel.Y/length,min.Y,max.Y);
        Clip(muzzle.Z,barrel.Z/length,min.Z,max.Z);
        return exit>=enter ? exit : 0;
    }
}

// Copy resolved IDs and contact geometry while the compound collider is intact.
// Only one chord is being resolved at a time on the server simulation thread.
public sealed class ContactPath
{
    private readonly List<(double Fraction,Contact Hit)> contacts=new();
    private int cursor;
    public void Clear(){contacts.Clear();cursor=0;}
    public void Add(double fraction,Contact hit)
    {
        FirePath.Closer(fraction,double.PositiveInfinity);
        contacts.Add((fraction,hit));
    }
    public Contact? Next(HashSet<long>? destroyed)
    {
        if(cursor==0 && contacts.Count>1)
            contacts.Sort(static (a,b)=>a.Fraction.CompareTo(b.Fraction));
        while(cursor<contacts.Count)
        {
            var h=contacts[cursor++].Hit;
            if(destroyed?.Contains(h.Block)!=true)return h;
        }
        return null;
    }
}

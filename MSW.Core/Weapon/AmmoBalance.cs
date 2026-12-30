namespace MSW.Turrets;

public sealed class AmmoBalance
{
    public int PackageUnits => 1000;
    public const int MagazineUnits=2000;
    private readonly (int Gauge,int Units)[] points;
    public AmmoBalance(params (int Gauge,int Units)[] curve)
    {
        points=curve.Length==0 ? [(25,5),(50,10),(100,25),(150,50),(200,100),(250,200),(300,250),(400,1000)] : curve.ToArray();
        int g=0,u=0;
        foreach(var p in points)
        {
            if(p.Gauge<=g || p.Units<u || p.Units is <1 or >1000) throw new ArgumentException(nameof(curve));
            (g,u)=p;
        }
    }
    public int Cost(int gauge)
    {
        if(gauge<=0) throw new ArgumentOutOfRangeException(nameof(gauge));
        var a=points[0];
        if(gauge<=a.Gauge)return a.Units;
        foreach(var b in points)
        {
            if(gauge<=b.Gauge)return a.Units+(int)Math.Round((double)(gauge-a.Gauge)*(b.Units-a.Units)/(b.Gauge-a.Gauge),MidpointRounding.AwayFromZero);
            a=b;
        }
        return a.Units;
    }
}

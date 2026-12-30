namespace MSW.Turrets;

public readonly record struct BarrelMotion(double Start,double Interval,int Gauge)
{
    public float Travel(double now,float limit)
    {
        double t=now-Start;
        if (t<=0 || t>=Interval) return 0;
        double stroke=Gauge<=50 ? Math.Max(25,Gauge)*.8 : Gauge<100 ? 40+(Gauge-50)*1.2 : Math.Min(400,Gauge);
        double peak=Math.Min(.1,.15*Interval);
        double x=t<peak ? t/peak : (Interval-t)/(Interval-peak);
        return (float)(Math.Min(limit,stroke/1000)*x*x*(3-2*x));
    }
}

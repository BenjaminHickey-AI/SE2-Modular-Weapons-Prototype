using ModularShipWeapons.Core.Adapter;

namespace MSW.Turrets;

public readonly record struct RecoilLoad(RecoilSpec Buffer, double Factor)
{
    public double Shot(int gauge) => gauge * (double)gauge / 100 * Factor;
    public double FreeRpm(int gauge)
    {
        var shot=Shot(gauge);
        return shot<=0 ? double.PositiveInfinity : shot>Buffer.Capacity ? 0 : 60*Buffer.Rate/shot;
    }

    public RecoilLoad Add(RecoilSpec extra) =>
        new(new(Buffer.Capacity+extra.Capacity,Buffer.Rate+extra.Rate),Factor);
}

public readonly record struct RecoilKick(Point3 Point,Point3 Impulse)
{
    public const double NewtonSecondsPerRU=10;
    public static RecoilKick? Create(bool dynamicGrid,Point3 mount,Point3 bore,double overflow)
    {
        double length=bore.Length;
        double magnitude=overflow*NewtonSecondsPerRU;
        if (!dynamicGrid || !(length>0) || !(magnitude>0) ||
            !double.IsFinite(length+mount.Length) || magnitude>float.MaxValue) return null;
        return new(mount,bore*(-magnitude/length));
    }
}

// Only the reservoir and sequence survive a checkpoint. No wall clock or
// session timestamp crosses a save boundary.
public sealed class RecoilState
{
    public double Stored { get; set; }
    public long LastShot { get; set; }

    public void Settle(RecoilSpec buffer,double seconds)
    {
        Stored=Math.Max(0,Math.Min(Stored,buffer.Capacity)-buffer.Rate*Math.Max(0,seconds));
    }

    public double Commit(long number,double generated,RecoilSpec buffer)
    {
        if (number<=LastShot) return 0;
        LastShot=number;
        double total=Stored+generated;
        Stored=Math.Min(buffer.Capacity,total);
        return Math.Max(0,total-buffer.Capacity);
    }

    public string Describe(RecoilLoad load,int gauge,double rpm)
    {
        var shot=load.Shot(gauge);
        var active=rpm*shot/60;
        var free=load.FreeRpm(gauge);
        var state=shot>load.Buffer.Capacity ? "Shot exceeds capacity" :
            active>load.Buffer.Rate ? (Stored>=load.Buffer.Capacity ? "Saturated" : "Buffering") :
            Stored+shot>load.Buffer.Capacity ? "Recovering" : "Compensated";
        return $"{state}   {shot:0.##} RU/shot\n"+
            $"Generated {active:0.#} RU/s   Passive {load.Buffer.Rate:0.#} RU/s\n"+
            $"Damper reduction {1-load.Factor:P1}\n"+
            $"Recoil-free RPM {(double.IsInfinity(free) ? "unlimited" : free.ToString("0.#"))}";
    }
}

namespace ModularShipWeapons.Core;

// Dissipation is a housing property. Storage upgrades do not change steady-state RPM.
public sealed class WeaponHeat
{
    public const double T100Passive = 100, LargestPassive = 200, PumpRate = 300, PumpKw = 600;
    public const int TestShots = 60;
    [System.Text.Json.Serialization.JsonInclude] public double Heat { get; private set; }
    public double Passive { get; }
    public const double HoldSeconds=2;
    [System.Text.Json.Serialization.JsonInclude]
    public bool Overheated { get; private set; }
    [System.Text.Json.Serialization.JsonInclude]
    public double CoolingHold { get; private set; }

    // Latch once, including when the last round also empties the magazine.
    public void CheckCapacity(double capacity)
    {
        if(Overheated || Heat<=0 || Heat<capacity)return;
        Overheated=true;
        CoolingHold=HoldSeconds;
    }

    public WeaponHeat():this(T100Passive) { }
    public WeaponHeat(double housingRate)
    {
        if (!double.IsFinite(housingRate) || housingRate <= 0) throw new ArgumentOutOfRangeException(nameof(housingRate));
        Passive = housingRate;
    }

    public static double Shot(int gaugeMm)
    {
        if (gaugeMm <= 0) throw new ArgumentOutOfRangeException(nameof(gaugeMm));
        double ratio = gaugeMm / 100.0;
        return 40 + 60 * ratio * ratio;
    }

    public void Pulse(int gaugeMm, int shots = 1)
    {
        if (shots < 0) throw new ArgumentOutOfRangeException(nameof(shots));
        Heat += shots * Shot(gaugeMm);
    }

    public readonly record struct Reading(double Heat, double Passive, double Active, double Demand, double Delivered)
    {
        public double Rpm(int gaugeMm) => 60 * (Passive + Active) / Shot(gaugeMm);
    }

    public Reading Step(double seconds, int pumps, double deliveredKw)
    {
        if (!double.IsFinite(seconds) || seconds < 0 || pumps < 0) throw new ArgumentOutOfRangeException();
        var demand = pumps * PumpKw;
        var power = double.IsFinite(deliveredKw) ? Math.Clamp(deliveredKw, 0, demand) : 0;
        var active = PumpRate * power / PumpKw;
        return Dissipate(seconds,active,demand,power);
    }

    public readonly record struct CoolingGroup(double Rate,double RatedKw,int Count,double DeliveredKw);
    public Reading StepGrouped(double seconds,ReadOnlySpan<CoolingGroup> groups)
    {
        if(!double.IsFinite(seconds) || seconds<0)throw new ArgumentOutOfRangeException(nameof(seconds));
        double active=0,demand=0,power=0;
        foreach(var group in groups)
        {
            if(group.RatedKw<=0 || group.Count<0 || group.Rate<0 || !double.IsFinite(group.Rate+group.RatedKw))
                throw new ArgumentOutOfRangeException(nameof(groups));
            var requested=group.Count*group.RatedKw;
            var delivered=double.IsFinite(group.DeliveredKw)?Math.Clamp(group.DeliveredKw,0,requested):0;
            demand+=requested;
            power+=delivered;
            active+=group.Rate*delivered/group.RatedKw;
        }
        return Dissipate(seconds,active,demand,power);
    }

    private Reading Dissipate(double seconds,double active,double demand,double power)
    {
        double held=Math.Min(seconds,CoolingHold);
        CoolingHold-=held;
        if(CoolingHold<1e-9)CoolingHold=0;
        Heat = Math.Max(0, Heat - (seconds-held) * (Passive + active));
        if(Heat==0)Overheated=false;
        if(CoolingHold>0)return new(Heat,0,0,demand,power);
        return Heat == 0 ? new(0, Passive, 0, 0, 0) : new(Heat, Passive, active, demand, power);
    }
}


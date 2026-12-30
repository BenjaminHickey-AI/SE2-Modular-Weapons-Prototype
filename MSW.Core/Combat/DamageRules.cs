using System.Text.Json;

namespace MSW.Turrets;

// Keep System.Text.Json binding rules, including exact case and ignored extras.
public static class OverrideKeys
{
    public static void Check<T>(JsonElement row,Action<string> warn)
    {
        var properties=JsonSerializerOptions.Default.GetTypeInfo(typeof(T)).Properties;
        foreach(var key in row.EnumerateObject())
            if(!properties.Any(p=>p.Name==key.Name))
                warn($"MSW ignored unknown {typeof(T).Name} key {key.Name}");
    }
}

public readonly record struct Blast(double Radius,double Peak,double Total)
{
    public double At(double distance)=>Peak*Math.Clamp(1-distance/Radius,0,1);
}

// Prepared units are packed into stable grid-coordinate slots. No cargo or
// isolated overflow participates. Capture is read-only until damage commits.
public readonly record struct MagazineCharge(RoundKind Type,int Units)
{
    public static MagazineCharge? Capture(MagazineBalance balance,RoundKind active,int slot)
    {
        return slot<0 ? null : CaptureUnits(balance,active,checked(slot*AmmoBalance.MagazineUnits),AmmoBalance.MagazineUnits);
    }
    public static MagazineCharge? CaptureUnits(MagazineBalance balance,RoundKind active,int preceding,int capacity)
    {
        if(preceding<0 || capacity<=0 || balance.Locked(active) is not {} kind)return null;
        int units=Math.Clamp(balance[kind]-preceding,0,capacity);
        return units==0 ? null : new(kind,units);
    }
    public bool Consume(MagazineBalance balance)
    {
        if(Units<=0 || balance[Type]<Units)return false;
        balance.Change(Type,-Units);
        return true;
    }
}

public sealed record DamageRules(double BaseDamage100=110,double TracerFactor=.65,
    double HeFactor=.30,double RadiusDivisor=50,double AreaCap=4,
    double FullMagazine=140,double ApMagazine=.75,double HeMagazine=1,double TracerMagazine=.50,
    double MagazineRadius=1.5,double HeMagazineRadius=2,int BlastsPerTick=4)
{
    public static DamageRules Load(string path,Action<string> warn)
    {
        if(!File.Exists(path))return new();
        try
        {
            using var json=JsonDocument.Parse(File.ReadAllText(path));
            var r=json.RootElement.Deserialize<DamageRules>()!;
            OverrideKeys.Check<DamageRules>(json.RootElement,warn);
            double[] values=[r.BaseDamage100,r.TracerFactor,r.HeFactor,r.RadiusDivisor,r.AreaCap,
                r.FullMagazine,r.ApMagazine,r.HeMagazine,r.TracerMagazine,r.MagazineRadius,r.HeMagazineRadius];
            if(values.All(x=>x is >0 and <=100000) && r.AreaCap is >=1 and <=64 &&
                r.HeFactor<1 && r.TracerFactor<=1 && r.RadiusDivisor>=25 &&
                r.MagazineRadius<=16 && r.HeMagazineRadius<=16 && r.BlastsPerTick is >=1 and <=32)return r;
            throw new ArgumentException("Out of range");
        }
        catch(Exception e){warn($"MSW invalid damage configuration, using defaults: {e.Message}");return new();}
    }
    public double Shot(int gauge,RoundKind kind)
    {
        double scale=gauge/100d;
        return BaseDamage100*scale*scale*(kind switch {RoundKind.Tracer=>TracerFactor,RoundKind.HE=>HeFactor,_=>1});
    }
    // AbsoluteHealth is single precision. Never send a follow-up hit
    // below half a displayed cent of HP or the health reading resolution.
    public const double MinimumCarry=.005;
    public static double Remaining(double budget,double before,double after,bool destroyed)
    {
        double consumed=before-after;
        if(!destroyed || !(consumed>0 && after>=0) || !double.IsFinite(budget+before))return 0;
        double left=budget-consumed;
        double resolution=MathF.BitIncrement((float)before)-(float)before;
        return left>=MinimumCarry && left>resolution ? left : 0;
    }
    public Blast Shell(int gauge)
    {
        double peak=Shot(gauge,RoundKind.HE);
        return new(gauge/RadiusDivisor,peak,peak*AreaCap);
    }
    public Blast Magazine(MagazineCharge charge)
    {
        double peak=FullMagazine*charge.Units/AmmoBalance.MagazineUnits*
            (charge.Type switch {RoundKind.AP=>ApMagazine,RoundKind.HE=>HeMagazine,_=>TracerMagazine});
        return new(charge.Type==RoundKind.HE ? HeMagazineRadius : MagazineRadius,peak,peak*AreaCap);
    }
}

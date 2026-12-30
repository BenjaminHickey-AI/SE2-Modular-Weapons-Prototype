using ModularShipWeapons.Core.Adapter;

namespace MSW.Turrets;

public sealed record PanelSettings(string Name,bool Enabled,int Gauge,float Length,double Traverse,double Elevation,
    double MinPitch,double MaxPitch,double Arc,double RestYaw,double RestPitch,bool Stabilized)
{
    public uint TracerRgb { get; init; } = 0xFF5700;
    public static PanelSettings Standard => DefaultFor(TurretProfile.Standard,ModuleCatalog.Turret.Name);
    public static PanelSettings DefaultFor(TurretProfile profile,string name) => new(name,true,
        profile.Barrel.MaxGauge,profile.Barrel.Standard,profile.Limits.TraverseSpeed,profile.Limits.ElevationSpeed,
        profile.Limits.Minimum,profile.Limits.Maximum,360,0,0,false);
    public BarrelSpec Geometry => new(Gauge,Length);
    public AimLimits Limits => LimitsFor(TurretProfile.Standard);
    public AimLimits LimitsFor(TurretProfile profile) => profile.Limits with
        { TraverseSpeed=Traverse, ElevationSpeed=Elevation, Minimum=MinPitch, Maximum=MaxPitch };
    public bool Valid => ValidFor(TurretProfile.Standard);
    public bool ValidFor(TurretProfile profile) => TracerRgb <= 0xFFFFFF && Name is { Length: >0 and <=48 } && !string.IsNullOrWhiteSpace(Name) &&
        !Name.Any(char.IsControl) && BarrelArchive.ValidFor(profile,Geometry) && Traverse>=1 && Traverse<=profile.Panel.MaxTraverse &&
        Elevation>=1 && Elevation<=profile.Panel.MaxElevation && MinPitch>=profile.Panel.MinPitch && MaxPitch<=profile.Panel.MaxPitch && MinPitch<=RestPitch && RestPitch<=MaxPitch &&
        Arc is >=1 and <=360 && Math.Abs(RestYaw)<=Arc/2;
    public bool Allowed(WeaponStats current) => ValidFor(current.Profile) && (Geometry==current.Requested ||
        current.Rules.Accepts(Geometry,current.SupportedLength));
}

public readonly record struct MagazineStock(string Loader,string Type,long Prepared,long Capacity,bool Eligible=true);
public readonly record struct AmmoTotals(long Prepared,long Capacity,long Open,long Packages,int ShotCost,int PackageUnits)
{
    public double? FillPercent => Capacity==0 ? null : 100d*Prepared/Capacity;
    public long Ready => Prepared/ShotCost;
    public long BeforeNextPackage => checked(Prepared+Open)/ShotCost;
    public long Potential => checked(Prepared+Open+Packages*PackageUnits)/ShotCost;
}

public static class AmmoAccounting
{
    public const string Standard="MSW_Ammo_Standard";
    public static long FreeSlots(decimal capacity,decimal used,decimal itemVolume)
    {
        if(capacity<0 || used<0 || itemVolume<=0) throw new ArgumentOutOfRangeException();
        return checked((long)decimal.Floor(Math.Max(0,capacity-used)/itemVolume));
    }
    // Packages and the single open remainder must come from this loader's selected item stack.
    public static AmmoTotals Inspect(string loader,string type,int gauge,bool functional,long packages,long open,
        IEnumerable<MagazineStock> magazines,AmmoBalance? rules=null)
    {
        var b=rules??new();
        int cost=b.Cost(gauge);
        if(packages<0 || open<0 || open>=b.PackageUnits) throw new ArgumentOutOfRangeException();
        if(!functional || string.IsNullOrWhiteSpace(loader) || type is not (Standard or "AP" or "HE" or "Tracer")) return new(0,0,0,0,cost,b.PackageUnits);
        long units=0,capacity=0;
        foreach(var m in magazines)
        {
            if(!m.Eligible || m.Loader!=loader || m.Type!=type) continue;
            if(m.Prepared<0 || m.Prepared>m.Capacity) throw new ArgumentOutOfRangeException();
            checked { units+=m.Prepared; capacity+=m.Capacity; }
        }
        return new(units,capacity,open,packages,cost,b.PackageUnits);
    }
}


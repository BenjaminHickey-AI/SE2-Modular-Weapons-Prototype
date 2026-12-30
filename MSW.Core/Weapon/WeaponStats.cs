using System.Collections.Immutable;
using System.Numerics;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;

namespace MSW.Turrets;

public enum Upgrade { Reinforcement, TraverseDrive, ElevationDrive, Stabilizer, RecoilDamper, BarrelExtension, ThermalJacket, FireControlComputer }

public sealed record Tuning(int MinGauge=25, int MaxGauge=100, int GaugeStep=1,
    float MinLength=1, float Standard=2.5f, float BaseLimit=3, float Step=.25f,
    double Reinforcement=.15, double Traverse=.25, double Elevation=.25, double Stabilizer=.30,
    double Damper=.9, float Extension=.5f, double Thermal=.25, double Exponent=.75,
    double LengthExponent=.65, double GaugeExponent=.25, double Unsupported=.5,
    double MinHandling=.15, double MaxHandling=3)
{
    public static readonly Tuning T100 = new();
    public bool Accepts(BarrelSpec spec, float capacity) =>
        spec.Gauge >= MinGauge && spec.Gauge <= MaxGauge && (spec.Gauge-MinGauge)%GaugeStep==0 &&
        float.IsFinite(spec.Length) && spec.Length>=MinLength && spec.Length<=capacity &&
        (spec.Length-MinLength)%Step==0;
}

public readonly record struct BarrelSpec(int Gauge, float Length)
{
    public Vector3 LocalMuzzle => new(0,0,-Length);
    public T100Pose Pose(float yaw,float elevation,float recoil)
    {
        return Pose(TurretProfile.Standard,yaw,elevation,recoil);
    }
    public T100Pose Pose(TurretProfile profile,float yaw,float elevation,float recoil)
    {
        var pose=RigPose.Evaluate(profile,yaw,elevation,recoil);
        return pose with { Muzzle=Vector3.Transform(LocalMuzzle,pose.Tube) };
    }
}

public readonly record struct BarrelKey(BarrelSpec Geometry, int Revision, string Materials, string BarrelStyle = "Tube100", BarrelSection Section=BarrelSection.Complete);
public sealed record WeaponStats(BarrelSpec Requested, BarrelSpec Geometry, int Revision,
    Tuning Rules, ImmutableArray<Upgrade> Installed, float SupportedLength, bool Unsupported,
    double Handling, AimLimits Base, AimLimits Effective, double Recoil, double Durability, double Heat)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public TurretProfile Profile { get; init; } = TurretProfile.Standard;
    public const int ModelRevision=1;
    internal static readonly ImmutableArray<UpgradeSpec> Upgrades =
        [.. ComponentCatalog.Current.All.Where(c=>c.Upgrade!=null).Select(c=>c.Upgrade!).OrderBy(u=>u.DisplayOrder)];

    // The optional legacy tuning override remains supported by the public calculator.
    internal static double Amount(StatEffect effect,Tuning? tuning)
    {
        if(tuning==null)return effect.Amount;
        return effect.Stat switch {
            WeaponStat.Traverse=>tuning.Traverse, WeaponStat.Elevation=>tuning.Elevation,
            WeaponStat.Acceleration=>tuning.Stabilizer, WeaponStat.Durability=>tuning.Reinforcement,
            WeaponStat.HeatCapacity=>tuning.Thermal, WeaponStat.BarrelSupport=>tuning.Extension,
            WeaponStat.Recoil=>tuning.Damper, _=>effect.Amount
        };
    }
    public static WeaponStats Calculate(BarrelSpec requested, ImmutableArray<Upgrade> installed,
        AimLimits baseline, Tuning? tuning=null)
    {
        return CalculateFor(TurretProfile.Standard,requested,installed,baseline,tuning);
    }
    public static WeaponStats CalculateFor(TurretProfile profile, BarrelSpec requested, ImmutableArray<Upgrade> installed,
        AimLimits baseline, Tuning? tuning=null)
    {
        var t=tuning ?? profile.Barrel;
        baseline.Validate(profile.Panel);
        if (installed.IsDefault || installed.Length>profile.SocketCount || installed.Any(u=>!Enum.IsDefined(u)))
            throw new ArgumentException("Invalid turret sockets");
        if (!t.Accepts(requested,t.BaseLimit+profile.SocketCount*t.Extension)) throw new ArgumentOutOfRangeException(nameof(requested));
        var effects=installed.SelectMany(u=>Upgrades[(int)u].Effects).GroupBy(e=>e);
        double traverse=1,elevation=1,acceleration=1,recoil=1,durability=1,heat=1;
        float limit=t.BaseLimit;
        foreach(var group in effects)
        {
            var effect=group.Key;
            var n=group.Count();
            var amount=Amount(effect,tuning);
            var value=effect.Stacking switch {
                Stacking.DiminishingBonus=>1+amount*Math.Pow(n,t.Exponent),
                Stacking.Multiplicative=>Math.Pow(amount,n),
                Stacking.Additive=>amount*n,
                Stacking.PoweredMultiplicative=>1, // live flow is applied by FireControl
                _=>throw new ArgumentOutOfRangeException()
            };
            switch(effect.Stat)
            {
                case WeaponStat.Traverse: traverse*=value; break;
                case WeaponStat.Elevation: elevation*=value; break;
                case WeaponStat.Acceleration: acceleration*=value; break;
                case WeaponStat.Recoil: recoil*=value; break;
                case WeaponStat.Durability: durability*=value; break;
                case WeaponStat.HeatCapacity: heat*=value; break;
                case WeaponStat.BarrelSupport: limit+=(float)value; break;
            }
        }
        var unsupported=requested.Length>limit;
        var handling=Math.Pow((double)t.Standard/requested.Length,t.LengthExponent)*
            Math.Pow((double)(tuning?.MaxGauge ?? profile.ReferenceGauge)/requested.Gauge,t.GaugeExponent);
        double Factor(double upgrade) => Math.Clamp(handling*upgrade*(unsupported?t.Unsupported:1),t.MinHandling,t.MaxHandling);
        var accel=Factor(acceleration);
        var effective=baseline with {
            TraverseSpeed=baseline.TraverseSpeed*Factor(traverse),
            ElevationSpeed=baseline.ElevationSpeed*Factor(elevation),
            TraverseAcceleration=baseline.TraverseAcceleration*accel,
            ElevationAcceleration=baseline.ElevationAcceleration*accel };
        return new(requested,requested,ModelRevision,t,installed,limit,unsupported,handling,baseline,effective,
            recoil,durability,heat) { Profile=profile };
    }

    public static ImmutableArray<Upgrade> Resolve(PlacedPart head, IEnumerable<PlacedPart> nearby)
    {
        if (ComponentCatalog.Current.ByKey.GetValueOrDefault(head.Key)?.Turret == null || !head.Functional) return [];
        var network=new Network(ModuleCatalog.ById.Values.Select(m=>m.Part).Append(ProductionCatalog.Primary));
        network.Put(head);
        var kinds=new Dictionary<string,Upgrade>();
        foreach(var part in nearby)
        {
            if (!ModuleCatalog.ByKey.TryGetValue(part.Key,out var module) || module.Part.Type!=Kind.Upgrade) continue;
            network.Put(part);
            kinds[part.Id]=(Upgrade)ComponentCatalog.Current.ById[module.Id].Upgrade!.DisplayOrder;
        }
        network.Flush();
        var graph=network.Graphs[head.Id];
        return graph.Safe ? [..graph.Upgrades.Select(id=>kinds[id]).Order()] : [];
    }
}

// Scene-owned, hard bounded. Never dispose a resource still held by a visual.
public sealed class BarrelCache<T>(int capacity,bool allowLiveOverflow=false) : IDisposable where T:IDisposable
{
    private sealed class Entry(T value)
    {
        public readonly T Value=value;
        public int Users;
        public long Stamp;
    }
    private readonly Dictionary<BarrelKey,Entry> entries=new();
    private long counter;
    private bool disposed;
    public int Count=>entries.Count;
    public int InUse=>entries.Values.Count(e=>e.Users>0);
    public T Acquire(BarrelKey key, Func<BarrelKey,T> create)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if(!entries.TryGetValue(key,out var entry))
        {
            if(entries.Count>=capacity)
            {
                var victim=entries.Where(kv=>kv.Value.Users==0).OrderBy(kv=>kv.Value.Stamp).FirstOrDefault();
                if(victim.Value!=null)
                {
                    entries.Remove(victim.Key);
                    victim.Value.Value.Dispose();
                }
                else if(!allowLiveOverflow)throw new InvalidOperationException("All barrel cache entries are in use");
            }
            entries.Add(key,entry=new(create(key)));
        }
        entry.Users++;
        entry.Stamp=++counter;
        return entry.Value;
    }
    public void Release(BarrelKey key)
    {
        if(!entries.TryGetValue(key,out var entry) || entry.Users<=0) throw new InvalidOperationException("Invalid barrel lease");
        entry.Users--;
        // The render cache can exceed its idle budget while every model is leased.
        if(entry.Users==0 && entries.Count>capacity)
        {
            entries.Remove(key);
            entry.Value.Dispose();
            return;
        }
        entry.Stamp=++counter;
    }
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        foreach(var e in entries.Values)e.Value.Dispose();
        entries.Clear();
    }
}

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Numerics;
using MSW.Turrets;

namespace ModularShipWeapons.Core.Adapter;

public enum ContentStage { Spine = 1, Modules, Turret }
public enum MenuSection { Weapons = 1, Spines, Ammunition, Cooling, Upgrades }

public readonly record struct RecoilSpec(double Capacity, double Rate);

public sealed record ComponentDef(
    ComponentIdentity Identity,
    PartDef Part,
    NativeShape Native,
    Presentation View,
    ContentStage Stage)
{
    public TurretProfile? Turret { get; init; }
    public LoaderSpec? Loader { get; init; }
    public MagazineSpec? Magazine { get; init; }
    public RecoilSpec? Absorber { get; init; }
    public CoolerSpec? Cooler { get; init; }
    public UpgradeSpec? Upgrade { get; init; }
    public PowerSpec? Power { get; init; }
}

// AssetKey is permanent: the icon GUID is a hash of it.
public sealed record ComponentIdentity(
    Guid Id, string Key, string AssetKey, ImmutableArray<Guid> DefinitionSlots);

// Everything ModuleMounts and CompoundPhysics switch on by name today.
public sealed record NativeShape(
    Guid? ProxyModel, Cell Size, Rotation Basis, Cell NativeMin,
    bool ReplacesOccupancy, MountStyle Mounts, Cell? ProbeAxis = null)
{
    public Cell NativeSize
    {
        get
        {
            var size = Basis.Apply(Size);
            return new(Math.Abs(size.A),Math.Abs(size.B),Math.Abs(size.C));
        }
    }
}

public enum MountStyle { SixRectangles, ExposedCells }

public sealed record Presentation(
    string Name, string Description, MenuSection Section,
    string MeshResource, string? InspectorNote = null);

public sealed record TurretProfile(
    int BoreClass, Tuning Barrel, AimLimits Limits, double PassiveCooling,
    double HeatCapacity, RigGeometry Rig, PanelRanges Panel)
{
    public RecoilSpec Recoil { get; init; } = new(100,50);
    public int SocketCount { get; init; }
    public int ReferenceGauge { get; init; } = BoreClass;
    public float AbsoluteLimit => Barrel.BaseLimit + SocketCount * Barrel.Extension;
    public static TurretProfile Standard => ComponentCatalog.Current.All.First(c => c.Turret != null).Turret!;
    public static TurretProfile For(Guid id) => ComponentCatalog.Current.ById.GetValueOrDefault(id)?.Turret ?? Standard;
}

public sealed record RigGeometry(
    Vector3 YawPivot, Vector3 PitchPivot, float MaxRecoil, Vector3 CameraOffset,
    string Ring, string Housing, string Cradle, string BarrelStyle);

public sealed record PanelRanges(
    double MaxTraverse, double MaxElevation, double MinPitch, double MaxPitch);

public sealed record LoaderSpec(LoaderProfile Profile, CargoPort Cargo);
public sealed record CargoPort(Vector3 Position, Quaternion Orientation, Guid DummyKey);
public sealed record MagazineSpec(int CapacityUnits);
public sealed record CoolerSpec(double HeatPerSecond);
public sealed record PowerSpec(double RatedKw, PowerDemand Demand);
public enum PowerDemand { WhileHot, WhileFiring }

public enum WeaponStat
{
    Traverse, Elevation, Acceleration, Recoil, BarrelSupport, Durability, HeatCapacity, Dispersion
}
public enum Stacking { DiminishingBonus, Multiplicative, Additive, PoweredMultiplicative }
public sealed record StatEffect(WeaponStat Stat, Stacking Stacking, double Amount);
public sealed record UpgradeSpec(int DisplayOrder, ImmutableArray<StatEffect> Effects);

public sealed record LoaderProfile(double RateWeight = 1, double SecondsPerUnit = .2)
{
    public ILoaderBehavior Behavior { get; init; } = StandardLoader.Instance;
    public static LoaderProfile Standard { get; } = new();
}

public sealed class ComponentCatalog
{
    public static ComponentCatalog Current { get; } = new(ComponentContent.Create());

    public ImmutableArray<ComponentDef> All { get; }
    public FrozenDictionary<Guid, ComponentDef> ById { get; }
    public FrozenDictionary<string, ComponentDef> ByKey { get; }
    public ImmutableArray<PartDef> Parts { get; }

    public ComponentCatalog(IEnumerable<ComponentDef> content)
    {
        All = [.. content.Select(c => c.Turret is { } t
            ? c with { Turret = t with { SocketCount = c.Part.Ports.Count(p => p.Role == Role.Ring) } }
            : c)];
        var reserved=new HashSet<Guid>{ Guid.Empty };
        var assets=new HashSet<string>(StringComparer.Ordinal);
        foreach(var component in All)
        {
            var id=component.Identity;
            if(id.Key!=component.Part.Key || !assets.Add(id.AssetKey) ||
                id.DefinitionSlots.IsDefault || id.DefinitionSlots.Length!=9 ||
                id.DefinitionSlots[2]!=id.Id)
                throw new ArgumentException($"Inconsistent identity for {id.Key}",nameof(content));
            foreach(var slot in id.DefinitionSlots)
                if(!reserved.Add(slot))throw new ArgumentException($"Duplicate or empty slot {slot}",nameof(content));
            if(component.Loader is {} loader && !reserved.Add(loader.Cargo.DummyKey))
                throw new ArgumentException($"Duplicate or empty loader dummy for {id.Key}",nameof(content));
        }
        ById = All.ToDictionary(c => c.Identity.Id).ToFrozenDictionary();
        ByKey = All.ToDictionary(c => c.Identity.Key).ToFrozenDictionary(StringComparer.Ordinal);
        Parts = [.. All.Select(c => c.Part)];
    }
}

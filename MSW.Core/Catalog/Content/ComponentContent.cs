using System.Collections.Immutable;
using MSW.Turrets;
using static ModularShipWeapons.Core.Adapter.ProductionCatalog;
using static ModularShipWeapons.Core.Cell;
using static ModularShipWeapons.Core.Role;

namespace ModularShipWeapons.Core.Adapter;

internal static partial class ComponentContent
{
    private static readonly Rotation Identity = Rotation.Identity, Yaw = new(-Z, Y, X);
    private const string Branch = "msw.branch.100", Machine = "msw.machine.100", Feed = "msw.feed.100";

    private static ImmutableArray<Guid> LegacySlots(Guid id) =>
        [.. Enumerable.Range(0, 9).Select(n => Guid.Parse(id.ToString("D")[..^1] + (char)('0' + n)))];

    private static ComponentDef Define(string id, string stem, Kind kind, NativeShape native,
        Presentation view, ContentStage stage, params PortDef[] ports)
    {
        var guid = Guid.Parse(id);
        var part = new PartDef("MSW_" + stem, kind, CompoundGeometry.Cells(stem,native.Size),
            [.. ports], kind is Kind.Loader or Kind.Head ? 100 : null, stem, ImmutableDictionary<string, double>.Empty) {
            MainAxis = kind == Kind.Head ? -Y : Z,
            CasingMayCoverSockets = stem is "Loader100" or "Pump"
        };
        part.Validate();
        return new(new(guid, part.Key, stem, LegacySlots(guid)), part, native, view, stage);
    }

    private static ComponentDef Upgrade(string id, string stem, int height, Presentation view, int order, StatEffect effect) =>
        Define(id, stem, Kind.Upgrade,
            new(new(height == 2 ? "7214cca2-9d83-46a3-abe6-6677c2b9a10b" : "cc35a8a2-08f9-439a-952b-dc491963ff13"),
                new(2,height,2), Identity, height == 2 ? default : -Y, false, MountStyle.SixRectangles),
            view, ContentStage.Turret, new PortDef("plug",new(0,height-1,0),Y,UpgradeIn,"msw.ring.50"))
        with { Upgrade = new(order, [effect]) };

    // Registration and localization depend on this order. Append new families here.
    public static IEnumerable<ComponentDef> Create() =>
    [
        Primary(), Secondary(),
        Loader(), Magazine(),
        Pump(),
        T100(), .. Upgrades(), RecoilAbsorber()
    ];
}

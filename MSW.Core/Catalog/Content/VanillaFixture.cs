using System.Collections.Immutable;
using static ModularShipWeapons.Core.Cell;
using static ModularShipWeapons.Core.Role;

namespace ModularShipWeapons.Core.Adapter;

// Development only. Virtual ports on the lower corner of each 50 cm face.
public static class VanillaFixture
{
    private static readonly ImmutableArray<Cell> Cube =
        [.. new Bounds(default, new(1, 1, 1)).Expand(8)];

    static PartDef Box(string key, Kind kind, params PortDef[] ports) =>
        new(key, kind, Cube, [.. ports.Select(p => p.Role == Supply ? p : p with { Family = "fixture." + p.Family })], kind == Kind.Loader ? 100 : null, "dev/" + key, ImmutableDictionary<string, double>.Empty);

    public static ImmutableDictionary<Guid, PartDef> Parts { get; } = new Dictionary<Guid, PartDef>
    {
        [new("fc52836e-82c5-4372-b28b-71bdce244e42")] = Box("H", Kind.Head,
            new PortDef("main", Z, Z, MainOut, "main")),
        [new("e7f8da13-3742-4d19-bb83-5e8900e819a8")] = Box("P", Kind.Primary,
            new("in", default, -Z, MainIn, "main"), new("main", Z, Z, MainOut, "main"),
            new("branch", X, X, BranchStart, "branch"), new("machine", default, -Y, MachineOut, "machine")),
        [new("ecc1353f-fc40-4de7-bf30-3a6322ba5d4b")] = Box("S", Kind.Secondary,
            new("in", default, -X, BranchIn, "branch"), new("continue", X, X, BranchContinue, "branch"),
            new("machine", Z, Z, MachineOut, "machine")),
        [new("d43f2bae-477f-4e4a-b40a-bad8ffa3f2ab")] = Box("L", Kind.Loader,
            new("machine", default, -Z, MachineIn, "machine"), new("feed", Z, Z, FeedOut, "ammo")),
        [new("1c7e6ec1-051b-4670-989a-9ce43f60362e")] = Box("M", Kind.Magazine,
            new("feed", default, -Z, FeedIn, "ammo"), new("supply", Z, Z, Supply, "vanilla")),
        [new("6e253201-64fa-4394-b012-ce4fd3b41d5d")] = Box("C", Kind.Cooler,
            new PortDef("machine", Y, Y, MachineIn, "machine"))
    }.ToImmutableDictionary();
}

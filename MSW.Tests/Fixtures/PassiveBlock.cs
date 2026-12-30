using System.Collections.Immutable;

namespace ModularShipWeapons.Core.Adapter;

public static class PassiveBlock
{
    // No ports or traversal role. Only explicit GUID bindings can produce this observation.
    public static PartDef Create(string key) => new(key, Kind.Passive,
        [.. new Bounds(default, new Cell(1, 1, 1)).Expand(8)], [], null,
        key, ImmutableDictionary<string, double>.Empty);
}

using System.Collections.Frozen;
using System.Collections.Immutable;

namespace ModularShipWeapons.Core;

public sealed record SocketType(string Id, bool Centered = true, bool SelfMating = false, Cell? LengthAxis = null)
{
    public ImmutableArray<(Role Role,string Family)> Mates { get; init; } = [];

    public static IEnumerable<SocketType> Bore(int mm)
    {
        yield return new($"msw.main.{mm}", SelfMating:true);
        yield return new($"msw.side.{mm}") {
            Mates = [(Role.BranchIn,$"msw.branch.{mm}"),(Role.MachineIn,$"msw.machine.{mm}")]
        };
        yield return new($"msw.branch.{mm}");
        yield return new($"msw.machine.{mm}");
        yield return new($"msw.feed.{mm}", SelfMating:true, LengthAxis:Cell.Z);
    }

    public static SocketType Ring(int cm) => new($"msw.ring.{cm}");
    public static readonly FrozenDictionary<string,SocketType> Registered =
        Adapter.ComponentCatalog.Current.All.Where(c=>c.Turret!=null)
            .Select(c=>c.Turret!.BoreClass).Distinct().SelectMany(Bore)
            .Append(Ring(50)).ToFrozenDictionary(s => s.Id,StringComparer.Ordinal);

    public static SocketType? Find(string family) => Registered.GetValueOrDefault(family);
    public static bool CenteredPatch(string family) =>
        Find(family)?.Centered ?? family.StartsWith("fixture.",StringComparison.Ordinal);
}

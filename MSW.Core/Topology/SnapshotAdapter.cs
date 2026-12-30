using System.Collections.Immutable;
using System.Diagnostics;

namespace ModularShipWeapons.Core.Adapter;

// Integer coordinates in grid space. No floating-point scene transforms.
public readonly record struct Bounds(Cell Min, Cell Max)
{
    public static Bounds Of(IEnumerable<Cell> cells)
    {
        using var e = cells.GetEnumerator();
        if (!e.MoveNext()) throw new ArgumentException("Empty occupancy");
        var lo = e.Current;
        var hi = lo;
        while (e.MoveNext())
        {
            var c = e.Current;
            lo = new(Math.Min(lo.A, c.A), Math.Min(lo.B, c.B), Math.Min(lo.C, c.C));
            hi = new(Math.Max(hi.A, c.A), Math.Max(hi.B, c.B), Math.Max(hi.C, c.C));
        }
        return new(lo, hi);
    }

    public IEnumerable<Cell> Expand(int limit)
    {
        long w = (long)Max.A - Min.A + 1, h = (long)Max.B - Min.B + 1, d = (long)Max.C - Min.C + 1;
        if (w <= 0 || h <= 0 || d <= 0 || w > limit || h > limit || d > limit || w * h * d > limit)
            throw new ArgumentException("Invalid occupancy bounds");
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
                for (int z = 0; z < d; z++)
                    yield return Min + new Cell(x, y, z);
    }
}

public sealed record Observation(string Grid, string Id, Guid Definition, Cell Right, Cell Up, Cell Rear,
    ImmutableArray<Bounds> Groups, bool Functional)
{
    public PlacedPart Convert(PartDef definition)
    {
        var rotation = new Rotation(Right, Up, Rear);
        if (Groups.IsDefaultOrEmpty || Groups.Length > 128) throw new ArgumentException($"{Id}: missing or excessive groups");
        var occupied = Groups.SelectMany(b => b.Expand(definition.Cells.Length)).ToHashSet();
        var rotated = definition.Cells.Select(rotation.Apply).ToArray();
        // Neither the model origin nor the grid AABB is a reliable port anchor.
        var zero = Bounds.Of(occupied).Min + -Bounds.Of(rotated).Min;
        if (occupied.Count != rotated.Length || !occupied.SetEquals(rotated.Select(c => c + zero)))
            throw new ArgumentException($"{Id}: mismatched transformed occupancy for {definition.Key}");
        return new(Grid, Id, definition.Key, zero, rotation, Functional,
            definition.Type == Kind.Head ? definition.GaugeClass ?? 100 : 100);
    }
}

public sealed record Report(string Grid, ImmutableArray<PlacedPart> Parts, ImmutableArray<WeaponGraph> Roots,
    ImmutableArray<string> Added, ImmutableArray<string> Removed, ImmutableArray<string> Changed,
    int Rebuilt, long Total, TimeSpan Resolution)
{
    public IEnumerable<string> Disconnected => Parts.Select(p => p.Id).Except(Roots.SelectMany(r => r.Active));
}

// One writer. Reconcile only complete, single-grid observations. Retained reports are immutable.
public sealed class SnapshotAdapter
{
    private readonly ImmutableDictionary<Guid, PartDef> mappings;
    private Network network;
    private Dictionary<string, PlacedPart> previous = new();
    private string? grid;
    private long total;

    public SnapshotAdapter(IReadOnlyDictionary<Guid, PartDef> definitions)
    {
        mappings = definitions.ToImmutableDictionary();
        network = new(mappings.Values);
    }

    public Report Apply(string target, IEnumerable<Observation> snapshot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        var next = new Dictionary<string, PlacedPart>();
        foreach (var item in snapshot)
        {
            if (item.Grid != target || string.IsNullOrWhiteSpace(item.Id))
                throw new ArgumentException("Mixed grid or missing block identity");
            if (!mappings.TryGetValue(item.Definition, out var def)) continue;
            var part = item.Convert(def);
            if (!next.TryAdd(item.Id, part) && next[item.Id] != part)
                throw new ArgumentException($"Inconsistent observations for {item.Id}");
        }

        bool reset = target != grid;
        var added = next.Keys.Where(id => reset || !previous.ContainsKey(id)).Order(StringComparer.Ordinal).ToImmutableArray();
        var removed = previous.Keys.Where(id => reset || !next.ContainsKey(id)).Order(StringComparer.Ordinal).ToImmutableArray();
        var changed = next.Keys.Where(id => !reset && previous.TryGetValue(id, out var old) && old != next[id])
            .Order(StringComparer.Ordinal).ToImmutableArray();
        var start = Stopwatch.GetTimestamp();
        if (reset)
        {
            network = new(mappings.Values);
            total = 0;
        }
        else foreach (var id in removed) network.Remove(id);
        foreach (var id in added) network.Put(next[id]);
        foreach (var id in changed) network.Put(next[id]);
        int rebuilt = network.Flush();
        var elapsed = Stopwatch.GetElapsedTime(start);
        total += rebuilt;
        grid = target;
        previous = next;
        return new(target, [.. next.Values.OrderBy(p => p.Id, StringComparer.Ordinal)],
            [.. network.Graphs.Values.OrderBy(g => g.Root, StringComparer.Ordinal)],
            added, removed, changed, rebuilt, total, elapsed);
    }
}

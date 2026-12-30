using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class LiveGrid
{
    // Only identity comparisons and an atomic mailbox cross the engine/server boundary.
    private sealed record World(Session Server, Scene Scene)
    {
        // Accessed on this server scene only. Tokens cannot opt in another world.
        public HashSet<string> Listed { get; } = new();
    }
    private static volatile World? current;
    private static volatile bool enabled;
    private static Request? pending;
    private static Capture? completed;
    private static Feature? feature;
    private static readonly ConditionalWeakTable<object, Tag> tags = new();
    private static long serial;
    private sealed record Tag(long Value);
    private static long TagOf(object entity) => tags.GetValue(entity, static _ => new(Interlocked.Increment(ref serial))).Value;

    private static ImmutableDictionary<Guid, PartDef> mappings = ImmutableDictionary<Guid, PartDef>.Empty;

    public static void Declare()
    {
        if (!Feature.Offline)
        {
            if (Flags.StageA)
                mappings = VanillaFixture.Parts;
            if (ContentRegistration.SpineRequested)
                mappings = mappings.Add(BlockRecipe.Spine, ProductionCatalog.Primary);
            if (ContentRegistration.TurretRequested)
            {
                foreach (var m in ModuleCatalog.Turrets) mappings = mappings.Add(m.Id, m.Part);
                foreach (var m in ModuleCatalog.Upgrades) mappings = mappings.Add(m.Id, m.Part);
            }
            if (ContentRegistration.ModulesRequested)
                foreach (var m in ModuleCatalog.All) mappings = mappings.Add(m.Id, m.Part);
            if (mappings.IsEmpty) return;
        }
        feature = Feature.Define("MSW read-only grid", f =>
        {
            f.Postfix(typeof(Scene), "Tick", typeof(LiveGrid), nameof(AfterTick), args: [typeof(bool)]);
            f.Need("MSW.Core fixture", () => VanillaFixture.Parts.Count == 6);
            f.Need("25 cm grid", () => typeof(CubeGridComponent).GetField(nameof(CubeGridComponent.CELL_SIZE))?.GetRawConstantValue() is 0.25f);
        });
        Feature.Define("MSW construction events", f =>
        {
            f.Postfix(typeof(CubeGridComponent), "BlocksChanged", typeof(LiveGrid), nameof(Edited));
            f.Postfix(typeof(CubeGridSplitterComponent), "SplitGridSpawned", typeof(LiveGrid), nameof(Split));
        }, feature);
        enabled = !Feature.Offline;
    }

    internal static void Publish()
    {
        if (!enabled) return;
        var server = Sessions.Server;
        if (ReferenceEquals(current?.Server, server)) return;
        watch = null;
        current = server == null ? null : new(server, server.Scene);
    }
    private static void ClearRequests()
    {
        Interlocked.Exchange(ref outstanding, null);
        Interlocked.Exchange(ref pending, null);
        Interlocked.Exchange(ref completed, null);
    }

    // Return the actual activation state. Flags may have changed since declaration.
    internal static bool Close()
    {
        bool wasEnabled = enabled;
        enabled = false;
        watch = null;
        current = null;
        ClearRequests();
        return wasEnabled;
    }

    private sealed record Request(World World, string Target, bool Explicit);
    private sealed record Capture(Request Request, string? Info, Observation[]? Blocks = null, string? Details = null, int Events = 0);
    private static volatile Watch? watch;
    // Changes can arrive on job threads. Compare identities only and let the
    // next server snapshot reconcile the authoritative state.
    private sealed class Watch(CubeGridComponent grid)
    {
        public readonly WeakReference<CubeGridComponent> Grid = new(grid);
        public readonly WeakReference<Entity> Owner = new(grid.Entity);
        public int Edits, Splits, Added, Removed, Clears;
        public int Events => Volatile.Read(ref Edits) + Volatile.Read(ref Splits);
        public string Counts => $"editEvents={Volatile.Read(ref Edits)} splitEvents={Volatile.Read(ref Splits)} " +
            $"nativeAdded={Volatile.Read(ref Added)} nativeRemoved={Volatile.Read(ref Removed)} clearEvents={Volatile.Read(ref Clears)}";
    }

    private static void Edited(CubeGridComponent __instance, CubeGridComponent.BlocksChangedArgs blockData)
    {
        var scope = watch;
        if (enabled && scope != null && scope.Grid.TryGetTarget(out var grid) && ReferenceEquals(grid, __instance))
        {
            Interlocked.Add(ref scope.Added, blockData.AddedBlocks?.Count ?? 0);
            Interlocked.Add(ref scope.Removed, blockData.RemovedBlocks?.Count ?? 0);
            if (blockData.AllBlocksRemoved) Interlocked.Increment(ref scope.Clears);
            Interlocked.Increment(ref scope.Edits);
        }
    }

    private static void Split(CubeGridSplitterComponent __instance)
    {
        var scope = watch;
        if (enabled && scope != null && scope.Owner.TryGetTarget(out var owner) && ReferenceEquals(owner, __instance.Entity))
            Interlocked.Increment(ref scope.Splits);
    }

    private static void Observe(CubeGridComponent? grid)
    {
        if (grid == null) { watch = null; return; }
        if (watch is { } old && old.Grid.TryGetTarget(out var prior) && ReferenceEquals(prior, grid)) return;
        watch = new Watch(grid);
    }

    private static void AfterTick(Scene __instance)
    {
        if (!enabled) return;
        var job = Volatile.Read(ref pending);
        if (job == null || !ReferenceEquals(job.World.Scene, __instance) || !__instance.IsCurrentThreadDCS()) return;
        if (!ReferenceEquals(Interlocked.CompareExchange(ref pending, null, job), job)) return;
        if (!enabled || !ReferenceEquals(current, job.World)) return;
        Capture result;
        try { result = Read(job); }
        catch (Exception e) { result = new(job, $"Capture rejected: {e.GetType().Name} {e.Message}"); }
        if (enabled && ReferenceEquals(current, job.World)) Volatile.Write(ref completed, result);
        else watch = null;
    }

    private static Cell V(Vector3I v) => new(v.X, v.Y, v.Z);
    private static Capture Read(Request job)
    {
        if (job.Target == "stop") { Observe(null); return new(job, "Stopped"); }
        bool list = job.Target == "list";
        if (list)
        {
            Observe(null);
            job.World.Listed.Clear();
        }
        else if (!job.World.Listed.Contains(job.Target))
        {
            Observe(null);
            return new(job, "Unknown token for this session. List again.");
        }
        var lines = new List<string>();
        int scanned = 0;
        var begin = Stopwatch.GetTimestamp();
        foreach (var entity in job.World.Server.GetEntitiesOfType<CubeGridComponent>())
        {
            if (++scanned > 100 || (scanned > 1 && Stopwatch.GetElapsedTime(begin).TotalMilliseconds > 6))
            {
                if (list) { lines.Add("List truncated. Use a smaller world."); break; }
                Observe(null);
                return new(job, "Selection search budget reached. Stopped. Use a small test world.");
            }
            var grid = entity.TryGet<CubeGridComponent>();
            if (grid == null) continue;
            string id = $"{GridHelper.GetGridId(entity.Data)}:{TagOf(grid)}";
            if (list)
            {
                job.World.Listed.Add(id);
                lines.Add($"grid={id} blocks={grid.CubeBlockStorage.CubeBlockCount} split={grid.SpawnedFromSplit} name={grid.DisplayName}");
                continue;
            }
            if (id != job.Target) continue;
            int count = grid.CubeBlockStorage.CubeBlockCount;
            if (count > 64) { Observe(null); return new(job, "Grid exceeds 64 blocks. Stopped."); }
            Observe(grid);
            var selected = watch!;
            var blocks = new List<Observation>();
            // A manual report also identifies an unmapped test asset, without
            // treating it as a component or consulting its inventory.
            var unknown = job.Explicit ? new List<string>() : null;
            int visited = 0;
            grid.VisitAllBlocksWithComponent<CubeBlockComponent>(b =>
            {
                visited++;
                var guid = b.Definition.Guid;
                if (!mappings.TryGetValue(guid, out var def))
                {
                    unknown?.Add($"unmapped={TagOf(b.Entity)} def={guid} bounds={C(V(b.AABB.Min))}..{C(V(b.AABB.Max))}");
                    return;
                }
                var o = b.BlockOrientation;
                var groups = ImmutableArray.CreateBuilder<Bounds>();
                foreach (var box in b.GetTransformedOccupiedCellGroups())
                    groups.Add(new(V(box.Min), V(box.Max)));
                bool functional = !b.IsDestroyed && (b is FunctionalBlockComponent f
                    ? f.Functional : b.EffectiveBuildProgress >= b.Definition.MinFunctionalBuildProgress);
                var block = new Observation(id, $"{def.Key}:{TagOf(b.Entity)}", guid,
                    V(Base6Directions.GetIntVector(o.Right)), V(Base6Directions.GetIntVector(o.Up)),
                    V(Base6Directions.GetIntVector(o.Backward)), groups.ToImmutable(), functional);
                blocks.Add(ModuleCatalog.ById.TryGetValue(guid, out var module) ? module.Logical(block) : block);
            }, false);
            if (visited != count || count != grid.CubeBlockStorage.CubeBlockCount)
                return new(job, $"Incomplete snapshot {visited}/{count}. Retry after streaming.");
            var extra = unknown == null ? "" : string.Join(" | ", unknown);
            return new(job, null, blocks.ToArray(), $"visited={visited} splitOrigin={grid.SpawnedFromSplit} {selected.Counts} {extra}", selected.Events);
        }
        Observe(null);
        return new(job, list ? ContentRegistration.CheckRegistration() + "Available grids (first 100): " + string.Join(" | ", lines) : "Grid lost or identity changed. Stopped. List again.");
    }
}

using System.Diagnostics;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class LiveGrid
{
    // Timer-thread side. Coalesce overlapping timers and hand the server only one request at a time.
    private static int busy;
    private static Request? outstanding;
    private static long started;
    private static string? lastCommand, target;
    private static WeakReference<object>? lastWorld;
    private static SnapshotAdapter? adapter;
    private static bool stopRequested;
    private static int lastEvents;

    internal static void Poll()
    {
        if (!enabled || feature?.On != true || Interlocked.Exchange(ref busy, 1) != 0) return;
        try { feature.Run(Process); }
        finally { Volatile.Write(ref busy, 0); }
    }

    private static void Process()
    {
        var world = current;
        if (world == null || lastWorld == null || !lastWorld.TryGetTarget(out var prior) || !ReferenceEquals(prior, world))
        {
            target = null;
            outstanding = null;
            adapter = null;
            stopRequested = false;
            Interlocked.Exchange(ref pending, null);
            Interlocked.Exchange(ref completed, null);
            lastWorld = world == null ? null : new(world);
            if (world == null) return;
            Log.Write("Stage A ready. Request List to select one test grid. Core=" + typeof(Network).Assembly.GetName().Name);
        }
        var active = Volatile.Read(ref outstanding);
        if (active != null)
        {
            var result = Interlocked.Exchange(ref completed, null);
            if (result != null && ReferenceEquals(result.Request, active))
            {
                outstanding = null;
                if (result.Info != null)
                {
                    Log.Write(result.Info);
                    stopRequested = result.Request.Target is not ("list" or "stop");
                    target = null;
                    adapter = null;
                }
                else
                {
                    try { Resolve(result); }
                    catch (Exception e)
                    {
                        Log.Write($"Rejected snapshot: {e.Message}. Check GUID, axes and occupied bounds. Stopping.");
                        foreach (var b in result.Blocks!) Log.Write(Describe(b));
                        target = null;
                        adapter = null;
                        stopRequested = true;
                    }
                }
            }
            else if (Stopwatch.GetElapsedTime(started).TotalSeconds > 10)
            {
                Interlocked.CompareExchange(ref pending, null, active);
                watch = null;
                Log.Write("Server capture timed out. Stopped. Check DCS thread and request List.");
                outstanding = null;
                target = null;
                adapter = null;
            }
            else return;
        }
        string? action = target;
        bool requested = false;
        var path = Log.Path + ".request";
        if (stopRequested)
        {
            action = "stop";
            stopRequested = false;
        }
        else if (File.Exists(path))
        {
            string command;
            try { command = File.ReadAllText(path).Trim(); }
            catch (IOException) { return; }
            if (command != lastCommand)
            {
                lastCommand = command;
                var fields = command.Split(' ');
                if (fields.Length != 2 || !Guid.TryParse(fields[0], out _)) { Log.Write("Invalid diagnostic request."); return; }
                action = fields[1];
                requested = true;
                if (action == "report")
                {
                    action = target;
                    if (action == null) Log.Write("No active grid. Request List, then Select.");
                }
                else
                {
                    target = action is "list" or "stop" ? null : action;
                    adapter = null;
                    lastEvents = 0;
                }
            }
        }
        if (action == null || !enabled || !ReferenceEquals(current, world)) return;
        started = Stopwatch.GetTimestamp();
        var next = new Request(world, action, requested);
        outstanding = next;
        Volatile.Write(ref pending, next);
        if (!enabled || !ReferenceEquals(current, world))
        {
            Interlocked.CompareExchange(ref pending, null, next);
            Interlocked.CompareExchange(ref outstanding, null, next);
        }
    }

    private static string C(Cell c) => $"({c.A},{c.B},{c.C})";
    private static string Describe(Observation b) => $"block={b.Id} def={b.Definition} functional={b.Functional} " +
        $"R/U/B={C(b.Right)}/{C(b.Up)}/{C(b.Rear)} cells={string.Join(";", b.Groups.Select(g => C(g.Min) + ".." + C(g.Max)))}";

    private static void Resolve(Capture result)
    {
        bool first = adapter == null;
        adapter ??= new(mappings);
        var r = adapter.Apply(result.Request.Target, result.Blocks!);
        int delta = r.Added.Length + r.Removed.Length + r.Changed.Length;
        if (!first && !result.Request.Explicit && delta == 0 && lastEvents == result.Events) return;
        lastEvents = result.Events;
        Log.Write($"MSW grid={r.Grid} {result.Details} mapped={r.Parts.Length} roots={r.Roots.Length} " +
            $"rebuilt={r.Rebuilt} total={r.Total} resolveMs={r.Resolution.TotalMilliseconds:F3} " +
            $"added=[{string.Join(',', r.Added)}] removed=[{string.Join(',', r.Removed)}] changed=[{string.Join(',', r.Changed)}]");
        foreach (var b in result.Blocks!) Log.Write(Describe(b));
        foreach (var p in r.Parts.Where(p => p.Key == ProductionCatalog.Spine))
            Log.Write($"recognized={p.Key} instance={p.Id} localZero={C(p.At)} verifiedCells={ProductionCatalog.Primary.Cells.Length}");
        foreach (var p in r.Parts)
        {
            if (!ModuleCatalog.ByKey.TryGetValue(p.Key, out var m)) continue;
            var ports = m.Part.Ports.Select(p.WorldSocket).Select(port => $"{port.Id}={C(port.Cell)}->{C(port.Normal)}");
            Log.Write($"recognized={p.Key} instance={p.Id} localZero={C(p.At)} verifiedCells={m.Part.Cells.Length} {string.Join(" ", ports)}");
        }
        if (r.Parts.Any(p => ModuleCatalog.ByKey.ContainsKey(p.Key)))
        {
            foreach (var edge in ModuleContacts.Inspect(r.Parts))
                Log.Write($"Stage D contact {edge.From}.{edge.Port} -> {edge.To}.{edge.Input}");
        }
        foreach (var g in r.Roots)
        {
            Log.Write($"root={g.Root} safe={g.Safe} active={g.Active.Length} primary={g.Primary.Length} " +
                $"branches={g.Branches.Length} secondary={g.Branches.Sum(b => b.Length)} loaders={g.Feeds.Count} " +
                $"magazines={g.Feeds.Sum(x=>x.Value.Length)} coolers={g.Coolers.Length} upgrades={g.Upgrades.Length} " +
                $"edges={g.Edges.Length} issues={g.Issues.Length}");
            foreach (var e in g.Edges) Log.Write($"edge {e.From}.{e.Port} -> {e.To}.{e.Input}");
            foreach (var i in g.Issues) Log.Write($"invalid {i.Part}.{i.Port} other={i.Other} reason={i.Reason}");
        }
        Log.Write($"Disconnected or excluded=[{string.Join(',', r.Disconnected)}]");
    }
}

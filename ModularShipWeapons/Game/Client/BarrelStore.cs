using System.Runtime.CompilerServices;
using Keen.Game2.Game.SessionComponents;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.Game2.Simulation.RuntimeSystems.CoreScenes;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Utils;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

// Scene identity scopes pending edits. No access to save paths, server entities or game code on IO workers.
internal static class BarrelStore
{
    private sealed class State
    {
        public string? Container;
        public BarrelArchive? Archive;
        public readonly Dictionary<BarrelSlot, PanelSettings?> Known = new();
        public readonly HashSet<BarrelSlot> Loading = new();
    }

    private static readonly ConditionalWeakTable<Scene, State> Worlds = new();
    private static readonly object Gate = new();
    private static Task tail = Task.CompletedTask;

    // Serialized worker keeps reads behind older writes across a quick world reload.
    private static void Queue(Action work) =>
        tail = tail.ContinueWith(_ =>
        {
            try { work(); }
            catch (Exception ex) { Log.Write($"T100 persistence unavailable: {ex.GetType().Name}"); }
        }, TaskScheduler.Default);

    // Engine thread only, alongside Sessions.Refresh. Match the loaded session, never its display name.
    internal static void RefreshWorld()
    {
        try
        {
            if (!ContentRegistration.TurretRequested || Sessions.Client is not { } client || Sessions.Server is not { } server ||
                Singleton<VRageCore>.Instance.Engine?.Scene?.UserObject is not GameCoreScene core) return;
            string? name = null;
            foreach (Entity entity in core.Entities)
            {
                var world = entity.TryGet<WorldSessionComponent>();
                if (world != null && ReferenceEquals(world.OwnedSession, server))
                {
                    name = world.SaveContainerId?.ToString();
                    break;
                }
            }
            if (string.IsNullOrWhiteSpace(name))
                name = core.GameClient?.TryGet<WorldSessionComponent>()?.SaveContainerId?.ToString();
            if (string.IsNullOrWhiteSpace(name)) return;
            lock (Gate)
            {
                var state = Worlds.GetOrCreateValue(client.Scene);
                if (name == state.Container) return;
                CycleStore.Bind(server,name);
                var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "SpaceEngineers2", "ModularShipWeapons", "Barrels");
                var archive = new BarrelArchive(root, name);
                state.Container = name;
                state.Archive = archive;
                state.Loading.Clear();
                // Before first save keep explicit requests in memory, then flush under the new container.
                foreach (var (slot, spec) in state.Known)
                    if (spec!=null) Persist(archive, slot, spec);
                Log.Write("T100 local barrel archive bound to save container.");
            }
        }
        catch (Exception ex) { Log.Write($"T100 archive binding unavailable: {ex.GetType().Name}"); }
    }

    private static bool Locate(CubeBlockComponent block, out State state, out BarrelSlot slot)
    {
        state = null!;
        slot = default;
        if (block.IsDestroyed || block.Entity.Scene is not { } scene || !scene.IsCurrentThreadDCS() ||
            block.Grid == null || !block.Grid.Entity.Data.TryGet<GridIdData>(out var grid) || grid.Id < 0) return false;
        var p = block.AABB.Min;
        var r = block.BlockOrientation;
        slot = new(grid.Id, block.Definition.Guid, p.X, p.Y, p.Z, (int)r.Right, (int)r.Up);
        state = Worlds.GetOrCreateValue(scene);
        return true;
    }

    internal static bool Ready(CubeBlockComponent block)
    {
        if (!Locate(block, out var state, out var slot)) return false;
        lock (Gate)
        {
            if (state.Known.ContainsKey(slot)) return true;
            if (state.Archive is not { } archive || !state.Loading.Add(slot)) return false;
            Queue(() =>
            {
                PanelSettings? value = null;
                try { value = archive.ReadSettings(slot,message=>Log.Write(message)); }
                finally
                {
                    lock (Gate)
                    {
                        if (ReferenceEquals(archive, state.Archive))
                        {
                            state.Loading.Remove(slot);
                            state.Known.TryAdd(slot, value); // a concurrent manual edit wins
                        }
                    }
                }
            });
            return false;
        }
    }

    internal static bool TryLoad(CubeBlockComponent block, out PanelSettings settings)
    {
        settings = null!;
        
        if (!Locate(block, out var state, out var slot)) return false;
        lock (Gate)
        {
            if (state.Known.GetValueOrDefault(slot) is not { } spec) return false;
            settings = spec;
            return true;
        }
    }

    private static void Persist(BarrelArchive archive, BarrelSlot slot, PanelSettings spec) => Queue(() =>
    {
        archive.WriteSettings(slot, spec);
        Log.Write($"T100 barrel stored grid={slot.Grid} min=({slot.X},{slot.Y},{slot.Z}) gauge={spec.Gauge} length={spec.Length}");
    });

    internal static bool Save(CubeBlockComponent block, PanelSettings spec)
    {
        
        if (!spec.Valid || !Locate(block, out var state, out var slot)) return false;
        lock (Gate)
        {
            state.Known[slot] = spec;
            if (state.Archive != null) Persist(state.Archive, slot, spec);
            else Log.Write("T100 barrel pending first world save. Wait for archive confirmation before leaving.");
            return true;
        }
    }
}

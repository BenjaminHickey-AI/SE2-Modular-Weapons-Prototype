using Keen.Game2.Client.GameSystems.Render;
using Keen.VRage.DCS.ObjectBuilders;
using System.Runtime.CompilerServices;
using ModularShipWeapons.Core.Adapter;
using Keen.Game2.Client.WorldObjects.CubeBlocks.Render;
using Keen.Game2.Client.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Game.Client.Render;
using Keen.VRage.Core.Render;
using Keen.VRage.Core.Render.Materials.Templates;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.Data;
using Keen.VRage.Render.Data.VertexFormat;
using Keen.VRage.Render.EngineComponents;
using SE2Core;
using System.Collections.Concurrent;
using Mesh = Keen.VRage.Render.Data.RuntimeMeshData<Keen.VRage.Render.Data.VertexFormat.VertexFormatPositionUV0Packed, Keen.VRage.Render.Data.VertexFormat.VertexFormatNormalTangentPacked, Keen.VRage.Core.Render.Data.VertexFormatNull>;

namespace ModularShipWeapons.Game;

internal static partial class WeaponClient
{
    private static readonly ConcurrentDictionary<Scene, World> Worlds = new();
    private static readonly ConditionalWeakTable<Scene, object> Retired = new();
    private static readonly ConditionalWeakTable<GridRenderComponent, World> Owners = new();
    private static readonly object Lifecycle = new();
    private static World? Acquire(Scene scene)
    {
        lock (Lifecycle)
            return closed || Retired.TryGetValue(scene, out _) ? null : Worlds.GetOrAdd(scene, static _ => new());
    }
    private static volatile Scene? client;
    private static volatile RenderContracts? render;
    private static Feature? feature;
    private static volatile bool closed;

    private static bool spineEnabled, modulesEnabled, turretEnabled;
    private static bool IsModule(Guid id) => modulesEnabled && ModuleCatalog.ById.ContainsKey(id) &&
        (turretEnabled || ModuleCatalog.ById[id].Part.Type is not (Core.Kind.Head or Core.Kind.Upgrade));
    private static System.Reflection.FieldInfo? rendererField;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BlockModelRenderer, object> Hidden = new();

    private static void Suppress(BlockModelRenderer renderer)
    {
        var full = renderer.FullRenderModel;
        if (full.IsValid) full.SetRenderFlagsState(RenderFlags.Visible, false);
        var damaged = renderer.DamagedRenderModel;
        if (damaged.IsValid) damaged.SetRenderFlagsState(RenderFlags.Visible, false);
    }

    private static void Refreshed(BlockModelRenderer __instance)
    {
        if (Hidden.TryGetValue(__instance, out _)) Suppress(__instance);
    }

    private static bool MatchesOccupancy(CubeBlockComponent block, Module? module)
    {
        var bounds = block.AABB;
        var dimensions = module?.NativeSize ?? new Core.Cell(4, 4, 4);
        var orientation = block.BlockOrientation;
        var diagonal = Base6Directions.GetIntVector(orientation.Right) * dimensions.A +
            Base6Directions.GetIntVector(orientation.Up) * dimensions.B +
            Base6Directions.GetIntVector(orientation.Backward) * dimensions.C;
        if (bounds.GetSizeIncludingMax() != new Vector3I(Math.Abs(diagonal.X), Math.Abs(diagonal.Y), Math.Abs(diagonal.Z))) return false;
        // A valid compound envelope contains deliberate voids. Validate the exact
        // transformed union once on attachment, just as the network adapter does.
        static Core.Cell CellOf(Vector3I v) => new(v.X,v.Y,v.Z);
        var definition = module?.Part ?? ProductionCatalog.Primary;
        var groups = System.Collections.Immutable.ImmutableArray.CreateBuilder<Bounds>();
        foreach (var box in block.GetTransformedOccupiedCellGroups())
            groups.Add(new(CellOf(box.Min),CellOf(box.Max)));
        var observed = new Observation("render",definition.Key,block.Definition.Guid,
            CellOf(Base6Directions.GetIntVector(orientation.Right)),
            CellOf(Base6Directions.GetIntVector(orientation.Up)),
            CellOf(Base6Directions.GetIntVector(orientation.Backward)),groups.ToImmutable(),true);
        try { (module?.Logical(observed) ?? observed).Convert(definition); return true; }
        catch (ArgumentException) { return false; }
    }

    public static void Declare()
    {
        if (!Feature.Offline && (!ContentRegistration.SpineRequested ||
            !Flags.Mesh ||
            typeof(CubeBlockComponent).Assembly.GetName().Version?.ToString() != "4.1.1.97")) return;
        turretEnabled = Feature.Offline || ContentRegistration.TurretRequested;
        modulesEnabled = Feature.Offline || ContentRegistration.ModulesRequested;
        spineEnabled = Feature.Offline || ContentRegistration.SpineRequested;
        const string listener = "Keen.VRage.Core.Game.Systems.IInSceneListener.";
        feature = Feature.Define("MSW runtime mesh", f =>
        {
            if (spineEnabled)
            {
                rendererField = f.NeedField(typeof(BlockRenderComponent), "_renderer");
                f.Postfix(typeof(BlockModelRenderer), "UpdateRenderModels", typeof(WeaponClient), nameof(Refreshed), args: [typeof(float), typeof(bool)]);
            }
            f.Postfix(typeof(CubeBlockComponent), listener + "OnAddedToScene", typeof(WeaponClient), nameof(Added));
            f.Prefix(typeof(CubeBlockComponent), listener + "OnBeforeRemovedFromScene", typeof(WeaponClient), nameof(Removing));
            f.Postfix(typeof(Scene), "Tick", typeof(WeaponClient), nameof(Tick), args: [typeof(bool)]);
            f.Prefix(typeof(GridRenderComponent), "OnBeforeRemovedFromScene", typeof(WeaponClient), nameof(BeforeRootDestroyed), args: []);
            f.Prefix(typeof(RootEntityRenderComponent), "Destroy", typeof(WeaponClient), nameof(BeforeRootDestroyed), args: []);
            f.Prefix(typeof(Scene), "Dispose", typeof(WeaponClient), nameof(Leaving), args: []);
        });
        if (spineEnabled && (Feature.Offline || Flags.Preview))
            Feature.Define("MSW render-only preview", f =>
            {
                f.Postfix(typeof(PreviewHostComponent), "CollectBlockRenderState", typeof(WeaponClient),
                    nameof(TrackPreview), args: [typeof(EntityObjectBuilder)]);
                f.Postfix(typeof(BlockPreviewComponent), "Init", typeof(WeaponClient), nameof(TrackComponent));
                f.Postfix(typeof(BlockPreviewComponent), "AllocateResources", typeof(WeaponClient),
                    nameof(PreviewReady), args: []);
            }, feature);
    }

    internal static void Publish() => feature?.Run(Refresh);
    private static void Refresh()
    {
        lock (Lifecycle) RefreshClient();
    }

    private static void RefreshClient()
    {
        if (closed) return;
        var next = Sessions.Client?.Scene;
        if (next != null && Retired.TryGetValue(next, out _)) next = null;
        render = next == null ? null : RenderEngineComponent.Instance?.RenderContracts;
        if (next != null && client != next)
            Log.Write($"Stage C client ready. Render contracts available={render != null}.");
        if(client!=next) PanelBridge.Clear();
        client = next;
    }

    private static void Added(CubeBlockComponent __instance) => Change(__instance, true);
    private static void Removing(CubeBlockComponent __instance) => Change(__instance, false);
    private static void Change(CubeBlockComponent block, bool add)
    {
        if (closed || block.Definition is not { } definition ||
            (!(spineEnabled && definition.Guid == BlockRecipe.Spine) &&
            !IsModule(definition.Guid)) || block.Entity.Scene is not { } scene) return;
        if (Sessions.Server?.Scene == scene) return;
        if (Acquire(scene) is not { } world) return;
        lock (world)
        {
            if (world.Disposed) return;
            var batch = world.For(definition.Guid);
            batch.Pending[block] = add;
            batch.Dirty = true;
            world.Dirty = true;
        }
    }

    private static void Tick(Scene __instance)
    {
        if (closed || __instance != client || !Worlds.TryGetValue(__instance, out var world) || (!world.Dirty && !turretEnabled) ||
            !__instance.IsCurrentThreadDCS()) return;
        lock (world)
        {
            if (!world.Disposed && render is { } contracts)
            {
                if (world.Dirty) world.Apply(contracts);
                if (turretEnabled) { world.Animate(contracts); world.PanelTick(); }
            }
        }
    }

    private static void Leaving(Scene __instance)
    {
        World? world;
        lock (Lifecycle)
        {
            Retired.GetOrCreateValue(__instance);
            Worlds.TryRemove(__instance, out world);
            if (__instance == client)
            {
                client = null;
                render = null;
                PanelBridge.Clear();
            }
        }
        world?.Dispose();
    }

    // RootEntity children have explicit lifetime. Queue their destruction on the
    // same engine path BEFORE removal of the root, even with no further Scene.Tick.
    private static void BeforeRootDestroyed(RootEntityRenderComponent __instance)
    {
        if (__instance is not GridRenderComponent grid || !Owners.TryGetValue(grid, out var world)) return;
        lock (world)
        {
            Owners.Remove(grid);
            if (!world.Disposed)
            {
                world.Detach(grid);
                Log.Write("MSW detached grid visuals before root teardown.");
            }
        }
    }

    internal static void Close()
    {
        lock (Lifecycle)
        {
            if (closed) return;
            closed = true;
        }
        GunnerCamera.Clear();
        GunnerHud.Clear(detach:true);
        GunnerInput.Shutdown();
        // Scene.Dispose owns model releases. Never issue late renderer commands
        // from plugin disposal if the host shuts plugins down before the scene.
        if (!Worlds.IsEmpty) Log.Write($"MSW awaiting disposal of {Worlds.Count} scene(s).");
        client = null;
        render = null;
    }

    private sealed partial class World
    {
        public readonly Batch Spine = new();
        private readonly Dictionary<Guid, Batch> modules = new();
        private RigSet? rigs;
        public Batch For(Guid id)
        {
            if (id == BlockRecipe.Spine) return Spine;
            if (!modules.TryGetValue(id, out var batch))
            {
                var set = ComponentCatalog.Current.ById[id].Turret == null ? null : rigs ??= new();
                modules.Add(id, batch = new(ModuleCatalog.ById[id], set));
            }
            return batch;
        }
        public void Detach(GridRenderComponent grid)
        {
            Spine.Detach(grid);
            foreach (var batch in modules.Values) batch.Detach(grid);
        }

        public void Animate(RenderContracts contracts)
        {
            if (rigs != null) rigs.Tick(contracts);
            else TurretCommands.Poll(empty);
        }
        private readonly Dictionary<int, MSW.Turrets.TurretControl> empty = new();
        public volatile bool Dirty;
        public bool Disposed;

        public void Apply(RenderContracts contracts)
        {
            if (Spine.Dirty) Spine.Apply(contracts, this);
            Dirty = Spine.Dirty;
            foreach (var batch in modules.Values)
            {
                if (batch.Dirty) batch.Apply(contracts, this);
                Dirty |= batch.Dirty;
            }
        }

        public void Dispose()
        {
            lock (this)
            {
                if (Disposed) return;
                Disposed = true;
                Spine.Dispose();
                foreach (var batch in modules.Values)
                {
                    if (batch.HasRig && rigs != null)
                    {
                        rigs.Dispose();
                        rigs = null;
                    }
                    batch.Dispose();
                }
                modules.Clear();
            }
        }
    }


}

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
    private sealed class Batch(Module? module = null, RigSet? turrets = null)
    {
        public bool HasRig => turrets != null;
        private readonly Guid expected = module?.Id ?? BlockRecipe.Spine;
        private readonly string key = module?.Part.Key ?? ProductionCatalog.Spine;
        private readonly Dictionary<CubeBlockComponent, BlockModelRenderer> suppressed = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<CubeBlockComponent, bool> Pending = new(ReferenceEqualityComparer.Instance);
        internal readonly Dictionary<CubeBlockComponent, (GridRenderComponent Grid, ModelEntity Model)> visuals = new(ReferenceEqualityComparer.Instance);
        public volatile bool Dirty;
        public bool Disposed;
        private readonly Dictionary<CubeBlockComponent, int> waiting = new(ReferenceEqualityComparer.Instance);
        private RuntimeModel model;
        private bool uploaded, failed;
        private RuntimeModel previewModel;
        private bool previewUploaded;
        public void ShowPreview(RenderContracts contracts, ModelEntity entity, Vector3 center)
        {
            if (failed) return;
            if (!previewUploaded)
            {
                previewModel = Upload(contracts, module, new System.Numerics.Vector3(center.X, center.Y, center.Z));
                if (!previewModel.IsValid) throw new InvalidOperationException("Invalid preview model handle.");
                previewUploaded = true;
                Log.Write($"Stage D preview {key} local center={center}");
            }
            entity.UpdateModel(previewModel);
        }
        private RuntimeModel GetModel(RenderContracts contracts)
        {
            if (!uploaded)
            {
                model = Upload(contracts, module);
                uploaded = model.IsValid;
                if (!uploaded) throw new InvalidOperationException("Invalid runtime model handle.");
                Log.Write($"Stage C runtime model submitted. {key}");
            }
            return model;
        }

        public void Detach(GridRenderComponent grid)
        {
            foreach (var (block, visual) in visuals)
            {
                if (!ReferenceEquals(visual.Grid, grid)) continue;
                Pending.Remove(block);
                waiting.Remove(block);
                RemoveVisual(block);
            }
        }

        private void RemoveVisual(CubeBlockComponent block)
        {
            if (!visuals.Remove(block, out var prior)) return;
            if (suppressed.Remove(block, out var old)) Hidden.Remove(old);
            turrets?.Remove(block);
            prior.Model.Dispose();
            Log.Write($"Stage C detached active={visuals.Count} {key}");
        }

        public void Apply(RenderContracts contracts, World owner)
        {
            Dirty = false;
            foreach (var block in waiting.Keys) Pending.TryAdd(block, true);
            try
            {
                foreach (var (block, add) in Pending)
                {
                    try
                    {
                        int retries = waiting.GetValueOrDefault(block);
                        waiting.Remove(block);
                        RemoveVisual(block);
                        if (!add || failed || block.IsDestroyed || block.Definition.Guid != expected) continue;
                        BlockModelRenderer? native = null;
                        {
                            if (!MatchesOccupancy(block, module))
                            {
                                Log.Write($"{key} visual skipped: unexpected occupancy {block.AABB}");
                                continue;
                            }
                            if (block.Entity.TryGet<BlockRenderComponent>() is { } component)
                                native = rendererField?.GetValue(component) as BlockModelRenderer;
                        }
                        var grid = block.Grid.Entity.TryGet<GridRenderComponent>();
                        if (native == null || grid == null || !grid.RenderRootEntity.IsValid)
                        {
                            if (retries < 60)
                            {
                                waiting[block] = retries + 1;
                                Dirty = true;
                            }
                            else Log.Write("Stage C missing client renderer or grid root after 60 retries.");
                            continue;
                        }
                        GetModel(contracts);
                        var local = new RelativeTransform(CubeGridCoords.GridToLocal(block.AABB).Center,
                            block.BlockOrientation.GetQuaternion());
                        var visual = contracts.CreateModelEntity(key, model, local, grid.RenderRootEntity);
                        if (!visual.IsValid) throw new InvalidOperationException("Invalid model entity handle.");
                        try { turrets?.Add(block, contracts, grid.RenderRootEntity, local, module!); }
                        catch { visual.Dispose(); throw; }
                        Owners.AddOrUpdate(grid, owner);
                        visuals.Add(block, (grid, visual));
                        if (native != null)
                        {
                            suppressed[block] = native;
                            Hidden.GetValue(native, static _ => new object());
                            Suppress(native);
                        }
                        Log.Write($"Stage C attached {key} active={visuals.Count} local={local.Position}");
                    }
                    catch (Exception ex)
                    {
                        failed = true;
                        Log.Write($"Stage C stopped creating visuals: {ex}");
                    }
                }
            }
            finally { Pending.Clear(); }
        }

        public void Dispose()
        {
            lock (this)
            {
                if (Disposed) return;
                Disposed = true;
                Pending.Clear();
                waiting.Clear();
                foreach (var renderer in suppressed.Values) Hidden.Remove(renderer);
                suppressed.Clear();

                foreach (var visual in visuals.Values)
                {
                    Owners.Remove(visual.Grid);
                    visual.Model.Dispose();
                }
                visuals.Clear();
                if (previewUploaded)
                {
                    previewModel.Dispose();
                }
                if (uploaded)
                {
                    model.Dispose();
                    Log.Write("Stage C released runtime model.");
                }
            }
        }
    }
}

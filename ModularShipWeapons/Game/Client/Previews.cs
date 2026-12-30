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
    // The native builder must retain its installed GUID through allocation.
    // Link the private copy to its component by identity, never by the shared bed model.
    private sealed record PreviewTag(Guid Id, Vector3 Center);
    private static readonly ConcurrentDictionary<(Guid, string), byte> PreviewStages = new();
    private static void TracePreview(Guid id, string stage)
    {
        if (PreviewStages.TryAdd((id, stage), 0))
            Log.Write($"Stage D render-only preview {id} {stage}");
    }
    private static readonly ConditionalWeakTable<object, PreviewTag> PreviewParts = new();
    private static readonly ConditionalWeakTable<BlockPreviewComponent, PreviewTag> PreviewComponents = new();

    private static void TrackPreview(PreviewHostComponent __instance, EntityObjectBuilder block,
        ref EntityObjectBuilder __result)
    {
        if (closed || client is not { } scene || __instance.Entity.Scene != scene ||
            block?.Definition is not { } definition || __result?.ObjectBuilders == null) return;
        foreach (var component in definition.Definitions)
        {
            if (component is not CubeBlockDefinition cube) continue;
            var id = cube.Guid;
            if (id != BlockRecipe.Spine && !IsModule(id)) continue;
            var copy = __result.DeepClone();
            var tag = new PreviewTag(id, CubeGridCoords.GridToLocal(cube.BoundingBox).Center);
            for (int i = 0; i < copy.ObjectBuilders.Count; i++)
            {
                var part = copy.ObjectBuilders[i];
                if (part != null && !ReferenceEquals(part, __result.ObjectBuilders[i]))
                    PreviewParts.AddOrUpdate(part, tag);
            }
            TracePreview(id, "collected");
            __result = copy;
            return;
        }
    }

    private static void TrackComponent(BlockPreviewComponent __instance, object __0)
    {
        PreviewComponents.Remove(__instance);
        if (__0 != null && PreviewParts.TryGetValue(__0, out var tag))
        {
            PreviewComponents.AddOrUpdate(__instance, tag);
            TracePreview(tag.Id, "initialized");
        }
    }

    private static void PreviewReady(BlockPreviewComponent __instance)
    {
        if (closed || !PreviewComponents.TryGetValue(__instance, out var tag)) return;
        TracePreview(tag.Id, "allocated");
        if (client is not { } scene || scene != __instance.Entity.Scene ||
            render is not { } contracts || !scene.IsCurrentThreadDCS()) return;
        var entity = __instance.RenderModelEntity;
        if (!entity.IsValid) return;
        if (Acquire(scene) is not { } world) return;
        lock (world)
        {
            if (world.Disposed || closed || scene != client) return;
            world.For(tag.Id).ShowPreview(contracts, entity, tag.Center);
        }
    }

    // The existing engine queue publishes the client identity. Scene events can arrive earlier.
}

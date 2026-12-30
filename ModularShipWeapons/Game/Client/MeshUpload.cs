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
    internal static PBRMaterialDefinition Material(string id)
    {
        if (Singleton<DefinitionManager>.Instance.TryGetDefinition(Guid.Parse(id), out Definition? d)
            && d is PBRMaterialDefinition pbr) return pbr;
        throw new InvalidOperationException($"Missing PBR material {id}");
    }

    private static Vector3 V(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    private static RuntimeModel Upload(RenderContracts contracts, Module? module, System.Numerics.Vector3? previewCenter = null)
    {
        Mswm.Mesh Align(Mswm.Mesh data) => previewCenter is { } center ? Mswm.ForPreview(data, center) : data;
        var body = Material("cb933a73-bce4-4224-a7d8-c5083935dac8");
        var accent = Material("d74fe97a-dbf1-4b0f-8e1b-90f6fa3b1b27");
        Mesh mesh;
        if (module != null && ComponentCatalog.Current.ById[module.Id].Turret is { } turret)
        {
            var data = previewCenter.HasValue ? TurretMeshes.PreviewFor(turret,LoadPiece) : LoadPiece(turret.Rig.Ring);
            mesh = Pack(Align(data), body, accent, reverseWinding: true);
        }
        else if (module != null)
        {
            mesh = Pack(Align(EmbeddedModule(module)), body, accent, reverseWinding: true);
            Log.Write($"Stage D packed {module.Part.Model}.mswm. {module.Part.Cells.Length} cells verified.");
        }
        else
        {
            mesh = Pack(Align(EmbeddedSpine()), body, accent, reverseWinding: true);
            Log.Write(ProductionCatalog.Spine + " packed Primary.mswm.");
        }
        // Never resubmit after giving an upload command to the renderer.
        try { return contracts.CreateRuntimeModel(mesh, RenderRuntimeDataType.Debug); }
        catch { mesh.Dispose(); throw; }
    }

    private static Mswm.Mesh EmbeddedModule(Module module) => module.Read(Resource(ComponentCatalog.Current.ById[module.Id].View.MeshResource));
    private static Mswm.Mesh EmbeddedSpine() => Mswm.Read(Resource(ComponentCatalog.Current.ById[BlockRecipe.Spine].View.MeshResource));

    private static byte[] Resource(string name)
    {
        using var source = typeof(WeaponClient).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Missing embedded mesh.");
        if (source.Length is < 44 or > 3932168) throw new InvalidDataException("Mesh length outside v1 limits.");
        var bytes = new byte[(int)source.Length];
        source.ReadExactly(bytes);
        return bytes;
    }

    private static Mesh Pack(Mswm.Mesh data, PBRMaterialDefinition body, PBRMaterialDefinition accent, bool reverseWinding = false, Func<int, PBRMaterialDefinition>? resolve = null)
    {
        var mesh = new Mesh("MSW component", data.Vertices.Length, data.Indices.Length, data.Vertices.Length);
        try
        {
            foreach (var v in data.Vertices)
            {
                mesh.VertexStream0.Add(new VertexFormatPositionUV0Packed(V(v.Position), new Vector2(v.UV.X, v.UV.Y)));
                var t = v.Tangent;
                mesh.VertexStream1.Add(new VertexFormatNormalTangentPacked(V(v.Normal), new Vector4(t.X, t.Y, t.Z, t.W)));
            }
            // MSWM stores outward cross products. SE2 draws the opposite triangle order.
            // Convert only on upload so the validated asset and winding probe remain intact.
            if (reverseWinding)
            {
                var indices = mesh.Indices;
                for (int i = 0; i < data.Indices.Length; i += 3)
                {
                    indices.Add(data.Indices[i]);
                    indices.Add(data.Indices[i + 2]);
                    indices.Add(data.Indices[i + 1]);
                }
            }
            else mesh.Indices.AddRange(data.Indices);
            mesh.AABB = new BoundingBox(V(data.Min), V(data.Max));
            foreach (var part in data.Parts)
            {
                mesh.SubParts.Add(new IRuntimeMeshData.SubPart
                {
                    Name = data.Palette ? $"MSWPalette{part.Slot}" : part.Slot == 0 ? "MSWBody" : "MSWArrow",
                    IndexStart = part.Start,
                    IndicesCount = part.Count,
                    Material = data.Palette ? (resolve ?? WeaponMaterials.Resolve)(part.Slot>=16 ? 3 : part.Slot) : part.Slot == 0 ? body : accent,
                    CullingCone = BackfaceCullingCone.CullNone
                });
            }
            return mesh;
        }
        catch { mesh.Dispose(); throw; }
    }
}

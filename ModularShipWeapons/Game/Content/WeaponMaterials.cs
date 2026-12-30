using System.Text.Json;
using Keen.VRage.Core.Render.Materials.Templates;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Utils;

namespace ModularShipWeapons.Game;

internal static class WeaponMaterials
{
    // MSWM v2 slot order. All share the installed non-skinned PBR state.
    // Keep IDs only. The definition manager owns the materials across scene changes.
    private static readonly Guid[] Palette =
    [
        new("37d1248f-e8e7-4932-8bcd-68fe5492fff3"), // PlasticWhite
        new("0e9e7d42-9533-47ed-b814-cf4be55b6aa8"), // MetalDull
        new("ea603341-6e46-42f7-afae-ce60b8848ec5"), // Rubber
        new("9db1117a-b2a1-4fa1-a536-19a35139c3fc"), // PaintedMetalGrey
        new("0c3be477-8bff-4e2c-8a0e-d7d842905ae9"), // BrushedMetal
        new("87b4f3bd-8eb2-4a46-bf00-4662bed27260"), // Copper
        new("0615f6e1-d461-4aec-8d98-3aa3b2b6e48f"), // EmissiveRedOff
        new("d74fe97a-dbf1-4b0f-8e1b-90f6fa3b1b27"), // PaintedMetalYellow
        new("8d9809b8-f9ba-4649-957e-8891bc3ef96f"), // SolarPanel
        new("6431a845-ebf5-45b2-bbfb-a0a689ceee2b"), // Display01_LessEmissive
        new("78f2cbaa-112e-4068-99e7-c146d4da58f2"), // EmissiveGreen
        new("6431a845-ebf5-45b2-bbfb-a0a689ceee2b"), // Electronics fallback: display
        new("8ffced10-c911-4a5a-921f-075ee31ca2cc"), // Reticle fallback: EmissiveWhite
    ];

    // Resolve optional color matches once at content setup. Do not patch shared
    // materials or retain scene-owned PBR objects across worlds.
    private static readonly Guid[] ComputerColors=new Guid[2];
    private static bool searched;
    internal static void FindComputerMaterials(string gameDir)
    {
        if(searched)return;
        searched=true;
        var root=Path.Combine(gameDir,"..","GameData","Vanilla","Content");
        try
        {
            foreach(var path in Directory.EnumerateFiles(root,"*.def",SearchOption.AllDirectories))
            {
                var name=Path.GetFileNameWithoutExtension(path);
                int index=name switch
                {
                    "PaintedMetalTeal" or "Teal" or "PlasticTeal" => 0,
                    "EmissiveCyan" or "CyanEmissive" => 1,
                    _ => -1
                };
                if(index<0)continue;
                using var doc=JsonDocument.Parse(File.ReadAllText(path));
                if(doc.RootElement.TryGetProperty("$Value",out var value) &&
                    value.TryGetProperty("Guid",out var key) && key.TryGetGuid(out var id))
                    ComputerColors[index]=id;
                if(ComputerColors[0]!=Guid.Empty && ComputerColors[1]!=Guid.Empty)break;
            }
        }
        catch(Exception ex) { SE2Core.Log.Write($"MSW optional computer palette lookup: {ex.Message}"); }
        SE2Core.Log.Write($"MSW computer palette candidates teal={ComputerColors[0]} cyan={ComputerColors[1]}");
    }

    internal static PBRMaterialDefinition Resolve(int slot)
    {
        if ((uint)slot >= Palette.Length) throw new ArgumentOutOfRangeException(nameof(slot));
        if(slot>=11 && ComputerColors[slot-11]!=Guid.Empty &&
            Singleton<DefinitionManager>.Instance.TryGetDefinition(ComputerColors[slot-11],out Definition? candidate)
            && candidate is PBRMaterialDefinition color)return color;
        var id = Palette[slot];
        if (Singleton<DefinitionManager>.Instance.TryGetDefinition(id, out Definition? definition)
            && definition is PBRMaterialDefinition material) return material;
        throw new InvalidOperationException($"Missing installed PBR material {id} for MSWM slot {slot}.");
    }
}

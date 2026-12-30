using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.GameSystems.BlockDataGenerators;
using Keen.VRage.Library.Collections;
using Keen.VRage.Library.Collections.Readers;
using Keen.VRage.Library.Mathematics;
using ModularShipWeapons.Core.Adapter;
using SE2Core;
using Keen.VRage.Core.Game.Definitions;
using System.Reflection;
using Direction = Keen.VRage.Library.Mathematics.Base6Directions.Direction;

namespace ModularShipWeapons.Game;

// Physical construction surfaces are independent of the narrower logical MSW ports.
// Replace only the incoming reader for our definitions. Never edit the model cache.
internal static class ModuleMounts
{
    public static void Declare()
    {
        if (!Feature.Offline && !ContentRegistration.SpineRequested) return;
        Feature.Define("MSW module mount faces", f => f.Prefix(typeof(CubeBlockDefinition),
            "SetMountPoints", typeof(ModuleMounts), nameof(Replace)));

        Feature.Define("MSW compound occupancy", f =>
        {
            occupancy = f.NeedMethod(typeof(CubeBlockDefinition), "SetOccupancy") as MethodInfo;
            mountsSetter = f.NeedMethod(typeof(CubeBlockDefinition), "SetMountPoints") as MethodInfo;
            f.Prefix(typeof(CubeBlockDefinition), "SetOccupancy", typeof(ModuleMounts), nameof(ReplaceOccupancy));
            f.Postfix(typeof(CubeBlockDefinition), "PostProcessPrefabs", typeof(ModuleMounts), nameof(CheckPrefabs));
        });
    }

    private static MethodInfo? occupancy, mountsSetter;

    // Some loader paths may populate definition data without entering the setter hooks.
    // Reconcile custom reservations after native prefab processing, before placement.
    private static void CheckPrefabs(IEnumerable<PrefabDefinition> prefabs)
    {
        foreach (var prefab in prefabs)
        {
            if (prefab?.Composition is not { } composition) continue;
            foreach (var definition in composition.Definitions)
            {
                if (definition is not CubeBlockDefinition cube) continue;
                if (ModuleCatalog.ById.TryGetValue(cube.Guid, out var module) && module.Part.Type == Core.Kind.Upgrade)
                {
                    ListDictionaryReader<Direction, MountPointsGroupData> upgradeFaces = Build(cube.Guid);
                    mountsSetter!.Invoke(cube, [upgradeFaces]);
                    continue;
                }
                if (!Custom(cube.Guid)) continue;
                var data = Geometry(cube.Guid);
                occupancy!.Invoke(cube, [data]);
                ListDictionaryReader<Direction, MountPointsGroupData> faces = Build(cube.Guid);
                mountsSetter!.Invoke(cube, [faces]);
                Log.Write($"MSW prefab checked bounds={cube.BoundingBox} groups={cube.OccupiedGridCellsGroups.Length}");
            }
        }
    }
    internal static BlockOccupancyData Magazine()
    {
        var bounds = new BoundingBoxI(new Vector3I(-3,0,-1),new Vector3I(4,1,2));
        return new BlockOccupancyData { Bounds = bounds, CellGroups = [bounds] };
    }

    internal static bool Custom(Guid id) => ComponentCatalog.Current.ById.TryGetValue(id,out var c) && c.Native.ReplacesOccupancy;

    internal static BlockOccupancyData Geometry(Guid id)
    {
        var component = ComponentCatalog.Current.ById[id];
        var native = component.Native;
        var model = component.Part.Model;
        var basis = native.Basis;
        var min = new Vector3I(native.NativeMin.A,native.NativeMin.B,native.NativeMin.C);
        var size = native.NativeSize;
        var max = min + new Vector3I(size.A-1,size.B-1,size.C-1);
        Vector3I Turn(Core.Cell c)
        {
            var v = basis.Apply(c);
            return new(v.A,v.B,v.C);
        }
        var far = Turn(native.Size + new Core.Cell(-1,-1,-1));
        if (native.Mounts == MountStyle.SixRectangles)
        {
            var bounds = new BoundingBoxI(min,max);
            return new BlockOccupancyData { Bounds = bounds, CellGroups = [bounds] };
        }
        var origin = min - Vector3I.Min(Vector3I.Zero,far);
        var groups = CompoundGeometry.Boxes[model].Select(b => {
            var a = Turn(b.Min); var z = Turn(b.Max);
            return new BoundingBoxI(origin + Vector3I.Min(a,z), origin + Vector3I.Max(a,z));
        }).ToArray();
        return new BlockOccupancyData { Bounds = new(min,max), CellGroups = [..groups] };
    }

    internal static BlockOccupancyData Foundation()
    {
        var bounds = new BoundingBoxI(new Vector3I(-3, 0, -3), new Vector3I(4, 1, 4));
        return new BlockOccupancyData { Bounds = bounds, CellGroups = [bounds] };
    }

    private static void ReplaceOccupancy(CubeBlockDefinition __instance, ref BlockOccupancyData occupancyData)
    {
        if (Custom(__instance.Guid)) occupancyData = Geometry(__instance.Guid);
    }

    private static void Replace(CubeBlockDefinition __instance,
        ref ListDictionaryReader<Direction, MountPointsGroupData> data)
    {
        if (!Custom(__instance.Guid) && !ModuleCatalog.ById.ContainsKey(__instance.Guid)) return;
        var mounts = Build(__instance.Guid);
        data = mounts;
        Log.Write($"MSW exposed mounts {__instance.Guid}.");
    }

    internal static ListDictionary<Direction, MountPointsGroupData> Build(Guid id)
    {
        // Give both narrow magazine faces the same per-cell mounts as their loader.
        if (ComponentCatalog.Current.ById[id].Native.Mounts == MountStyle.ExposedCells)
        {
            var cells = new HashSet<Vector3I>();
            foreach (var box in Geometry(id).CellGroups)
                for (int x=box.Min.X;x<=box.Max.X;x++)
                for (int y=box.Min.Y;y<=box.Max.Y;y++)
                for (int z=box.Min.Z;z<=box.Max.Z;z++) cells.Add(new(x,y,z));
            var faces = new ListDictionary<Direction, MountPointsGroupData>();
            foreach (var direction in new[] { Direction.Forward, Direction.Backward, Direction.Left,
                         Direction.Right, Direction.Up, Direction.Down })
            {
                var normal = Base6Directions.GetIntVector(direction);
                if (normal.X != 0 && ComponentCatalog.Current.ById[id].Part.TwoSupports) continue;
                foreach (var cell in cells)
                    if (!cells.Contains(cell+normal))
                        faces.Add(direction,new MountPointsGroupData { GroupBoundingBox = new(cell,cell) });
            }
            return faces;
        }
        var module = ModuleCatalog.ById[id];
        var size = module.NativeSize;
        // Native bounds use the model pivot, which can differ from its geometric
        // center. These minima are verified against contentcache in check-content.
        var pivot = ComponentCatalog.Current.ById[id].Native.NativeMin;
        Vector3I min = new(pivot.A,pivot.B,pivot.C);
        Vector3I max = min + new Vector3I(size.A - 1, size.B - 1, size.C - 1);
        var mounts = new ListDictionary<Direction, MountPointsGroupData>();
        foreach (var direction in new[] { Direction.Forward, Direction.Backward, Direction.Left,
                     Direction.Right, Direction.Up, Direction.Down })
        {
            var n = Base6Directions.GetIntVector(direction);
            var a = min;
            var b = max;
            if (n.X < 0) b.X = a.X;
            if (n.X > 0) a.X = b.X;
            if (n.Y < 0) b.Y = a.Y;
            if (n.Y > 0) a.Y = b.Y;
            if (n.Z < 0) b.Z = a.Z;
            if (n.Z > 0) a.Z = b.Z;
            mounts.Add(direction, new MountPointsGroupData { GroupBoundingBox = new(a, b) });
        }
        return mounts;
    }
}

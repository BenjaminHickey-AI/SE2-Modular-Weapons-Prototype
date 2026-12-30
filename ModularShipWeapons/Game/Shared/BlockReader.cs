using System.Collections.Immutable;
using System.Globalization;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.Render;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Contracts;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static class BlockReader
{
    private static Cell CellOf(Vector3I v)=>new(v.X,v.Y,v.Z);
    internal static bool Live(CubeBlockComponent b)=> !b.IsDestroyed && (b is FunctionalBlockComponent f ?
        f.Functional : b.EffectiveBuildProgress>=b.Definition.MinFunctionalBuildProgress);

    internal static PlacedPart Observe(CubeBlockComponent b, Module m,string id)
    {
        var o=b.BlockOrientation;
        var groups=ImmutableArray.CreateBuilder<Bounds>();
        foreach (var box in b.GetTransformedOccupiedCellGroups())
            groups.Add(new(CellOf(box.Min),CellOf(box.Max)));
        var obs=new Observation("local",id,m.Id,CellOf(Base6Directions.GetIntVector(o.Right)),
            CellOf(Base6Directions.GetIntVector(o.Up)),CellOf(Base6Directions.GetIntVector(o.Backward)),
            groups.ToImmutable(),Live(b));
        return m.Logical(obs).Convert(m.Part);
    }
}

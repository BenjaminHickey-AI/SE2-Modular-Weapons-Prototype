using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Core.Render;
using MSW.Turrets;
using ModularShipWeapons.Core.Adapter;
using SE2Core;
using N = System.Numerics;

namespace ModularShipWeapons.Game;

internal static partial class WeaponClient
{
    private static Mswm.Mesh LoadPiece(string name) =>
        TurretMeshes.Read(name, Resource($"MSW.T100.{name}.mswm"));

    internal static RelativeTransform Local(N.Matrix4x4 matrix)
    {
        var q = N.Quaternion.Normalize(N.Quaternion.CreateFromRotationMatrix(matrix));
        return new(V(matrix.Translation), new Quaternion(q.X, q.Y, q.Z, q.W));
    }



}

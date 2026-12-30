using System.Numerics;

namespace ModularShipWeapons;

// Convert the Blender spine's branch axis (+/-Z) to the resolver's +/-X.
// A proper +90 degree Y rotation leaves handedness and winding intact.
public static class SpineMesh
{
    public static Mswm.Mesh Read(byte[] bytes)
    {
        var mesh = Mswm.Read(bytes);
        if (mesh.Min != new Vector3(-.5f) || mesh.Max != new Vector3(.5f))
            throw new InvalidDataException("Expected the centred one metre spine.");
        for (int i = 0; i < mesh.Vertices.Length; i++)
        {
            var v = mesh.Vertices[i];
            var t = v.Tangent;
            mesh.Vertices[i] = v with
            {
                Position = Rotate(v.Position),
                Normal = Rotate(v.Normal),
                Tangent = new(t.Z, t.Y, -t.X, t.W)
            };
        }
        return mesh;
    }

    private static Vector3 Rotate(Vector3 v) => new(v.Z, v.Y, -v.X);
}

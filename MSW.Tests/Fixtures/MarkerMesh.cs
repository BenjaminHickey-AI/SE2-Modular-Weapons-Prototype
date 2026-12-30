using System.Numerics;

namespace ModularShipWeapons;

// Pure geometry in metres. Model space is right, up, backward.
public static class MarkerMesh
{
    public readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector4 Tangent, Vector2 UV);
    public sealed record Data(Vertex[] Vertices, int[] Indices, int AccentStart, Vector3 Min, Vector3 Max);

    public static Mswm.Mesh ReadMarker(byte[] bytes)
    {
        var mesh = Mswm.Read(bytes);
        var lower = new Vector3(-.26f);
        var upper = new Vector3(.26f, .32f, .26f);
        if (Vector3.Min(lower, mesh.Min) != lower || Vector3.Max(upper, mesh.Max) != upper)
            throw new InvalidDataException("Asset outside the 50 cm marker envelope.");
        return mesh;
    }

    public static Data Build()
    {
        List<Vertex> vertices = [];
        List<int> indices = [];
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
        {
            int i = vertices.Count;
            var t = Vector3.Normalize(b - a);
            var n = Vector3.Normalize(Vector3.Cross(t, c - a));
            var v = Vector3.Cross(n, t);
            void Point(Vector3 p)
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
                vertices.Add(new(p, n, new(t, 1), new(Vector3.Dot(p - a, t), Vector3.Dot(p - a, v))));
            }
            Point(a); Point(b); Point(c);
            indices.AddRange([i, i + 1, i + 2]);
            if (d.HasValue)
            {
                Point(d.Value);
                indices.AddRange([i, i + 2, i + 3]);
            }
        }

        // Convex outlines in X,Z. A positive signed area faces down.
        void Extrude(Vector2[] ring, float low, float high)
        {
            Vector3 At(int i, float y) => new(ring[i].X, y, ring[i].Y);
            for (int i = 0; i < ring.Length; i++)
            {
                int next = (i + 1) % ring.Length;
                Face(At(i, low), At(i, high), At(next, high), At(next, low));
                if (i > 0 && next != 0)
                {
                    Face(At(0, low), At(i, low), At(next, low));
                    Face(At(0, high), At(next, high), At(i, high));
                }
            }
        }

        // Slightly proud of the inherited 50 cm cube. No collision changes.
        const float r = .254f, bevel = .214f;
        Extrude([new(-bevel, -r), new(bevel, -r), new(r, -bevel), new(r, bevel),
                 new(bevel, r), new(-bevel, r), new(-r, bevel), new(-r, -bevel)], -r, r);
        int accent = indices.Count;
        Extrude([new(0, -.225f), new(.155f, -.012f), new(-.155f, -.012f)], r, .305f);
        Extrude([new(-.048f, -.012f), new(.048f, -.012f), new(.048f, .175f), new(-.048f, .175f)], r, .29f);
        return new(vertices.ToArray(), indices.ToArray(), accent, min, max);
    }
}

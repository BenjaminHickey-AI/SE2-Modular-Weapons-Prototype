using System.Numerics;

namespace ModularShipWeapons;

// Diagnostic only, after normal MSWM validation. Never change source arrays or the asset.
public static class WindingProbe
{
    public static Mswm.Mesh Build(Mswm.Mesh source)
    {
        if (source.Parts.Length != 2 || source.Parts[0] != new Mswm.Part(0, 0, 36) ||
            source.Parts[1].Slot != 1 || source.Parts[1].Start != 36)
            throw new InvalidDataException("Expected the imported marker's twelve-triangle body.");

        var vertices = new List<MeshVertex>(source.Vertices);
        var indices = new List<int>(source.Indices.Length + 12);
        int reversed = 0;
        for (int i = 0; i < 36; i += 3)
        {
            int a = source.Indices[i], b = source.Indices[i + 1], c = source.Indices[i + 2];
            var va = vertices[a];
            var sum = va.Position + vertices[b].Position + vertices[c].Position;
            // On each vertical side the triangle touching the bottom edge is reversed.
            if (Math.Abs(va.Normal.Y) < .01f && sum.Y < 0)
            {
                (b, c) = (c, b);
                reversed++;
            }
            indices.AddRange([a, b, c]);
        }
        if (reversed != 4) throw new InvalidDataException("Unexpected marker side topology.");

        // A small double-sided swatch above the rear left corner tests slot 0 independently
        // of the inherited cube. Keep the original arrow and square in slot 1.
        int k = vertices.Count;
        void Point(float x, float z, float u, float v) =>
            vertices.Add(new(new(x, .31f, z), Vector3.UnitY, new(1, 0, 0, 1), new(u, v)));
        Point(-.21f, .21f, 0, 0);
        Point(-.11f, .21f, 1, 0);
        Point(-.11f, .11f, 1, 1);
        Point(-.21f, .11f, 0, 1);
        indices.AddRange([k, k + 1, k + 2, k, k + 2, k + 3, k, k + 2, k + 1, k, k + 3, k + 2]);
        indices.AddRange(source.Indices.AsSpan(36));
        return new(vertices.ToArray(), indices.ToArray(),
            [new(0, 0, 48), new(1, 48, source.Parts[1].Count)],
            source.Min, Vector3.Max(source.Max, new Vector3(0, .31f, 0)));
    }
}

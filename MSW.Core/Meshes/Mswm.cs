using System.Numerics;
using static System.Buffers.Binary.BinaryPrimitives;

namespace ModularShipWeapons;

public static class Mswm
{
    public readonly record struct Part(int Slot, int Start, int Count);
    public sealed record Mesh(MeshVertex[] Vertices, int[] Indices, Part[] Parts, Vector3 Min, Vector3 Max, bool Palette = false);
    // Only the preview host anchors at the native model pivot. Placed entities
    // already use the occupied volume center. Keep their vertex data untouched.
    public static Mesh ForPreview(Mesh source, Vector3 center)
    {
        var vertices = (MeshVertex[])source.Vertices.Clone();
        for (int i = 0; i < vertices.Length; i++)
            vertices[i] = vertices[i] with { Position = vertices[i].Position + center };
        return source with { Vertices = vertices, Min = source.Min + center, Max = source.Max + center };
    }

    private const int Header = 44, Stride = 48;

    private static int I(ReadOnlySpan<byte> data, int offset) => ReadInt32LittleEndian(data[offset..]);
    private static float F(ReadOnlySpan<byte> data, int offset) => ReadSingleLittleEndian(data[offset..]);
    private static Vector3 V(ReadOnlySpan<byte> data, int offset) =>
        new(F(data, offset), F(data, offset + 4), F(data, offset + 8));

    private static MeshVertex Vertex(ReadOnlySpan<byte> data, int index)
    {
        var row = data.Slice(Header + index * Stride, Stride);
        return new(V(row, 0), V(row, 12), new(V(row, 24), F(row, 36)), new(F(row, 40), F(row, 44)));
    }

    // Double intermediates keep small bevels and large finite coordinates distinguishable.
    private static double Facing(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
    {
        double x = (double)b.X - a.X, y = (double)b.Y - a.Y, z = (double)b.Z - a.Z;
        double u = (double)c.X - a.X, v = (double)c.Y - a.Y, w = (double)c.Z - a.Z;
        return (y * w - z * v) * normal.X + (z * u - x * w) * normal.Y + (x * v - y * u) * normal.Z;
    }

    public static Mesh Read(byte[] bytes) => Read(bytes.AsSpan());

    public static Mesh Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < Header || !data[..4].SequenceEqual("MSWM"u8) ||
            ReadUInt16LittleEndian(data[4..]) is not (1 or 2) || ReadUInt16LittleEndian(data[6..]) != 0)
            throw new InvalidDataException("Unsupported MSWM header.");
        // High-bit unsigned values become negative and fail the limits before arithmetic.
        bool palette = data[4] == 2;
        int limit = palette ? 13 : 2;
        int nv = I(data, 8), ni = I(data, 12), np = I(data, 16);
        if (nv is < 1 or > 65535 || ni is < 3 or > 196605 || ni % 3 != 0 || np < 1 || np > limit)
            throw new InvalidDataException("Invalid MSWM counts.");
        int index = checked(Header + nv * Stride), parts = checked(index + ni * 4);
        if (data.Length != checked(parts + np * 12)) throw new InvalidDataException("Incorrect MSWM size.");

        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        for (int i = 0; i < nv; i++)
        {
            var v = Vertex(data, i);
            var t = new Vector3(v.Tangent.X, v.Tangent.Y, v.Tangent.Z);
            if (!float.IsFinite(v.Position.X) || !float.IsFinite(v.Position.Y) || !float.IsFinite(v.Position.Z) ||
                !(Math.Abs(v.Normal.Length() - 1) < .0001f && Math.Abs(t.Length() - 1) < .0001f &&
                  Math.Abs(Vector3.Dot(t, v.Normal)) < .0001f && Math.Abs(v.Tangent.W) == 1 &&
                  Math.Abs(v.UV.X) <= 65504 && Math.Abs(v.UV.Y) <= 65504))
                throw new InvalidDataException($"Invalid MSWM vertex {i}.");
            min = Vector3.Min(min, v.Position);
            max = Vector3.Max(max, v.Position);
        }
        if (min != V(data, 20) || max != V(data, 32)) throw new InvalidDataException("MSWM bounds mismatch.");
        for (int p = index; p < parts; p += 12)
        {
            int a = I(data, p), b = I(data, p + 4), c = I(data, p + 8);
            if ((uint)a >= nv || (uint)b >= nv || (uint)c >= nv)
                throw new InvalidDataException("Invalid MSWM index.");
            var first = Vertex(data, a);
            if (Facing(first.Position, Vertex(data, b).Position, Vertex(data, c).Position, first.Normal) <= 0)
                throw new InvalidDataException("Collapsed or reversed MSWM triangle.");
        }
        int end = 0, slots = 0;
        for (int p = parts; p < data.Length; p += 12)
        {
            int slot = I(data, p), count = I(data, p + 8);
            if ((uint)slot >= limit || (slots & (1 << slot)) != 0 || I(data, p + 4) != end ||
                count <= 0 || count % 3 != 0 || count > ni - end)
                throw new InvalidDataException("Invalid MSWM material range.");
            slots |= 1 << slot;
            end += count;
        }
        if (end != ni) throw new InvalidDataException("Incomplete MSWM material coverage.");

        // Only allocate output arrays once all bytes have passed validation.
        var vertices = new MeshVertex[nv];
        var indices = new int[ni];
        var ranges = new Part[np];
        for (int i = 0; i < nv; i++) vertices[i] = Vertex(data, i);
        for (int i = 0; i < ni; i++) indices[i] = I(data, index + i * 4);
        for (int i = 0, p = parts; i < np; i++, p += 12)
            ranges[i] = new(I(data, p), I(data, p + 4), I(data, p + 8));
        return new(vertices, indices, ranges, min, max, palette);
    }
}

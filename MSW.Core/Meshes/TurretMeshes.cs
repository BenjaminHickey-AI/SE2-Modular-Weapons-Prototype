using System.Collections.Immutable;
using System.Numerics;
using MSW.Turrets;
using ModularShipWeapons.Core.Adapter;

namespace ModularShipWeapons;

public static class TurretMeshes
{
    public static ImmutableArray<string> All { get; } = ["Ring", "Housing", "Cradle", "Tube100", "Tube50"];

    // Bounds are measured in metres relative to each authored pivot, including all offsets.
    public static Mswm.Mesh Read(string stem, byte[] data)
    {
        (Vector3 min, Vector3 max) = stem switch
        {
            "Ring" => (new Vector3(-1, -.25f, -1), new Vector3(1, .25f, 1)),
            "Housing" => (new Vector3(-.961f, .0025f, -.922f), new Vector3(.961f, 1.1305f, .922f)),
            "Cradle" => (new Vector3(-.335f, -.353f, -.770f), new Vector3(.335f, .353f, .353f)),
            "Tube100" => (new Vector3(-.178f, -.178f, -2.5f), new Vector3(.178f, .178f, -.44f)),
            "Tube50" => (new Vector3(-.13706f, -.13706f, -2.5f), new Vector3(.13706f, .13706f, -.44f)),
            _ => throw new InvalidDataException($"Unknown turret part {stem}")
        };
        var mesh = Mswm.Read(data);
        if (Vector3.Distance(mesh.Min, min) > .0001f || Vector3.Distance(mesh.Max, max) > .0001f ||
            (!mesh.Palette && (mesh.Parts.Length != 2 || mesh.Parts[0].Slot != 0 || mesh.Parts[1].Slot != 1)))
            throw new InvalidDataException($"Check T100 {stem} pivot, envelope and material slots.");
        return mesh;
    }

    // Neutral housing, cradle and tube transforms are translations only. Merge into one
    // preview without changing source vertices or disturbing material assignments.
    public static Mswm.Mesh Preview(Func<string, Mswm.Mesh> load)
    {
        return PreviewFor(TurretProfile.Standard,load);
    }

    public static Mswm.Mesh PreviewFor(TurretProfile profile,Func<string, Mswm.Mesh> load)
    {
        var pose = RigPose.Evaluate(profile,0,0,0);
        (Mswm.Mesh Mesh, Vector3 Offset)[] parts =
        [
            (load(profile.Rig.Ring), Vector3.Zero), (load(profile.Rig.Housing), pose.Housing.Translation),
            (load(profile.Rig.Cradle), pose.Cradle.Translation), (load(profile.Rig.BarrelStyle), pose.Tube.Translation)
        ];
        int size = parts.Sum(p => p.Mesh.Vertices.Length);
        int count = parts.Sum(p => p.Mesh.Indices.Length);
        if (size > 65535 || count > 196605) throw new InvalidDataException("T100 preview exceeds mesh limits.");
        var vertices = new MeshVertex[size];
        var indices = new int[count];
        bool palette = parts.Any(p => p.Mesh.Palette);
        int Slot(Mswm.Mesh mesh, int slot) => palette && !mesh.Palette ? (slot == 0 ? 3 : 7) : slot;
        var offsets = new int[11];
        foreach (var (mesh, _) in parts)
            foreach (var section in mesh.Parts)
                offsets[Slot(mesh, section.Slot)] += section.Count;
        var ranges = new List<Mswm.Part>();
        int start = 0, cursor = 0;
        for (int slot = 0; slot < offsets.Length; slot++)
        {
            int length = offsets[slot];
            if (length == 0) continue;
            ranges.Add(new(slot, cursor, length));
            offsets[slot] = cursor;
            cursor += length;
        }
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        foreach (var (mesh, offset) in parts)
        {
            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                var vertex = mesh.Vertices[i];
                vertices[start + i] = vertex with { Position = vertex.Position + offset };
            }
            foreach (var section in mesh.Parts)
                foreach (var index in mesh.Indices.AsSpan(section.Start, section.Count))
                    indices[offsets[Slot(mesh, section.Slot)]++] = start + index;
            min = Vector3.Min(min, mesh.Min + offset);
            max = Vector3.Max(max, mesh.Max + offset);
            start += mesh.Vertices.Length;
        }
        return new(vertices, indices, [..ranges], min, max, palette);
    }

    // Closed square beam, local origin at the muzzle. Pack with the MSWM winding conversion.
    public static Mswm.Mesh Ray()
    {
        const float radius = .0125f;
        var center = new Vector3(0, 0, -4);
        var x = Vector3.UnitX * radius;
        var y = Vector3.UnitY * radius;
        var z = Vector3.UnitZ * 4;
        var vertices = new MeshVertex[24];
        var indices = new int[36];
        int v = 0, i = 0;
        void Face(Vector3 n, Vector3 u, Vector3 w)
        {
            var normal = Vector3.Normalize(n);
            var tangent = new Vector4(Vector3.Normalize(u), 1);
            var c = center + n;
            int a = v;
            vertices[v++] = new(c - u - w, normal, tangent, Vector2.Zero);
            vertices[v++] = new(c + u - w, normal, tangent, Vector2.UnitX);
            vertices[v++] = new(c + u + w, normal, tangent, Vector2.One);
            vertices[v++] = new(c - u + w, normal, tangent, Vector2.UnitY);
            indices[i++] = a; indices[i++] = a + 1; indices[i++] = a + 2;
            indices[i++] = a; indices[i++] = a + 2; indices[i++] = a + 3;
        }
        Face(x, y, z); Face(-x, -y, z);
        Face(y, z, x); Face(-y, -z, x);
        Face(z, x, y); Face(-z, -x, y);
        return new(vertices, indices, [new(1, 0, indices.Length)], new(-radius, -radius, -8), new(radius, radius, 0));
    }
}

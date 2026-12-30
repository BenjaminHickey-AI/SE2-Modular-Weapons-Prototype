using System.Numerics;
using ModularShipWeapons;
using MSW.Turrets;
using Xunit;

public class TurretMeshTests
{
    private static byte[] Data(string stem) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "T100", stem + ".mswm"));
    private static Mswm.Mesh Load(string stem) => TurretMeshes.Read(stem, Data(stem));

    [Theory]
    [InlineData("Ring")]
    [InlineData("Housing")]
    [InlineData("Cradle")]
    [InlineData("Tube100")]
    [InlineData("Tube50")]
    public void KeepsAuthoredVerticesAndRejectsSwaps(string stem)
    {
        var raw = Data(stem);
        var expected = Mswm.Read(raw);
        var mesh = TurretMeshes.Read(stem, raw);
        Assert.True(expected.Vertices.AsSpan().SequenceEqual(mesh.Vertices));
        foreach (var other in TurretMeshes.All.Where(k => k != stem))
            Assert.Throws<InvalidDataException>(() => TurretMeshes.Read(other, raw));
    }

    [Fact]
    public void PreviewPreservesNeutralPivotsAndRebasesAllMaterials()
    {
        var assets = TurretMeshes.All.ToDictionary(name => name, Load);
        var pose = T100Pose.Evaluate(0, 0, 0);
        var preview = TurretMeshes.Preview(name => assets[name]);
        Assert.True(preview.Palette);
        Assert.Contains(preview.Parts, p => p.Slot == 8);
        Assert.Contains(preview.Parts, p => p.Slot == 10);
        int vertex = 0;
        var next = preview.Parts.ToDictionary(p => p.Slot, p => p.Start);
        foreach (var (stem, offset) in new[] { ("Ring", Vector3.Zero), ("Housing", pose.Housing.Translation),
            ("Cradle", pose.Cradle.Translation), ("Tube100", pose.Tube.Translation) })
        {
            var mesh = assets[stem];
            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                var v = mesh.Vertices[i];
                Assert.Equal(v with { Position = v.Position + offset }, preview.Vertices[vertex + i]);
            }
            foreach (var part in mesh.Parts)
                foreach (var index in mesh.Indices.AsSpan(part.Start, part.Count))
                    Assert.Equal(vertex + index, preview.Indices[next[part.Slot]++]);
            vertex += mesh.Vertices.Length;
        }
        Assert.Equal(vertex, preview.Vertices.Length);
        foreach (var p in preview.Parts) Assert.Equal(p.Start + p.Count, next[p.Slot]);
        Assert.Equal(pose.Muzzle.Z, preview.Min.Z);
        Assert.Equal(preview.Min, preview.Vertices.Select(v => v.Position).Aggregate(Vector3.Min));
        Assert.Equal(preview.Max, preview.Vertices.Select(v => v.Position).Aggregate(Vector3.Max));
    }

    [Fact]
    public void RayMatchesTheBoreOfBothTubesThroughoutMotion()
    {
        var beam = TurretMeshes.Ray();
        Assert.Equal(1, Assert.Single(beam.Parts).Slot);
        Assert.Equal(0f, beam.Max.Z);
        Assert.Equal(-8f, beam.Min.Z);
        for (int i = 0; i < beam.Indices.Length; i += 3)
        {
            var a = beam.Vertices[beam.Indices[i]];
            var b = beam.Vertices[beam.Indices[i + 1]];
            var c = beam.Vertices[beam.Indices[i + 2]];
            Assert.True(Vector3.Dot(Vector3.Cross(b.Position - a.Position, c.Position - a.Position), a.Normal) > 0);
        }
        foreach (var stem in new[]{"Tube50","Tube100"})
        {
            var tube = Load(stem);
            for (int i = 0; i < 96; i++)
            {
                var pose = T100Pose.Evaluate(3.75f * i, -5 + 70f * i / 95, .14f * i / 95);
                var tip = Vector3.Transform(new Vector3(0,0,tube.Min.Z), pose.Tube);
                Assert.Equal(pose.Muzzle, tip);
                var end = Vector3.Transform(new Vector3(0,0,tube.Min.Z + beam.Min.Z), pose.Tube);
                Assert.True(Vector3.Distance(end, pose.Muzzle + pose.Forward * 8) < .00001f);
            }
        }
    }
}

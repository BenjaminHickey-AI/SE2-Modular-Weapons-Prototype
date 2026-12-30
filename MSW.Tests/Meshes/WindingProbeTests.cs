using System.Numerics;
using Xunit;

namespace ModularShipWeapons.Tests;

public class WindingProbeTests
{
    private static Mswm.Mesh Marker() => MarkerMesh.ReadMarker(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Marker.mswm")));

    [Fact]
    public void EveryVerticalFaceHasOpposingWindingsAndOriginalNormals()
    {
        var marker = Marker();
        var probe = WindingProbe.Build(marker);
        var halves = new HashSet<(Vector3, bool)>();
        for (int i = 0; i < 36; i += 3)
        {
            var a = probe.Vertices[probe.Indices[i]];
            var b = probe.Vertices[probe.Indices[i + 1]];
            var c = probe.Vertices[probe.Indices[i + 2]];
            var outward = Vector3.Dot(a.Normal, Vector3.Cross(b.Position - a.Position, c.Position - a.Position)) > 0;
            if (a.Normal.Y != 0) { Assert.True(outward); continue; }
            Assert.Equal(a.Position.Y + b.Position.Y + c.Position.Y > 0, outward);
            Assert.True(halves.Add((a.Normal, outward)));
        }
        Assert.Equal(8, halves.Count);
        Assert.Equal(marker.Vertices, probe.Vertices[..94]);
        Assert.Equal(Marker().Indices, marker.Indices);
    }

    [Fact]
    public void ControlIsAboveCubeAndAccentsAreUnchanged()
    {
        var marker = Marker();
        var probe = WindingProbe.Build(marker);
        Assert.Equal(new Mswm.Part(0, 0, 48), probe.Parts[0]);
        Assert.Equal(new Mswm.Part(1, 48, 96), probe.Parts[1]);
        Assert.Equal(marker.Indices[36..], probe.Indices[48..]);
        Assert.All(probe.Indices[36..48], i =>
        {
            Assert.InRange(i, 94, 97);
            Assert.True(probe.Vertices[i].Position.Y > marker.Max.Y);
            Assert.Equal(probe.Max.Y, probe.Vertices[i].Position.Y);
        });
    }
}

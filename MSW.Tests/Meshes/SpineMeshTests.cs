using System.Numerics;
using Xunit;

namespace ModularShipWeapons.Tests;

public class SpineMeshTests
{
    [Fact]
    public void SpineRotatesAllFramesButPreservesIndicesAndMaterials()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "MSW-Spine.mswm"));
        var raw = Mswm.Read(bytes);
        var aligned = SpineMesh.Read(bytes);
        Assert.Equal(raw.Indices, aligned.Indices);
        Assert.Equal(raw.Parts, aligned.Parts);
        for (int i = 0; i < raw.Vertices.Length; i++)
        {
            var a = raw.Vertices[i];
            var b = aligned.Vertices[i];
            Assert.Equal(new Vector3(a.Position.Z, a.Position.Y, -a.Position.X), b.Position);
            Assert.Equal(new Vector3(a.Normal.Z, a.Normal.Y, -a.Normal.X), b.Normal);
            Assert.Equal(new Vector4(a.Tangent.Z, a.Tangent.Y, -a.Tangent.X, a.Tangent.W), b.Tangent);
            Assert.Equal(a.UV, b.UV);
        }
    }

    [Fact]
    public void SpineCannotLoadMarkerGeometry() =>
        Assert.Throws<InvalidDataException>(() => SpineMesh.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Marker.mswm"))));
}

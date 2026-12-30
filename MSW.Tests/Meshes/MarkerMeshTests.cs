using System.Numerics;
using Xunit;

namespace ModularShipWeapons.Tests;

public class MarkerMeshTests
{
    [Fact]
    public void SectionsAreCompleteAndIndicesInRange()
    {
        var mesh = MarkerMesh.Build();
        Assert.Equal(84, mesh.AccentStart);
        Assert.Equal(144, mesh.Indices.Length);
        Assert.All(mesh.Indices, i => Assert.InRange(i, 0, mesh.Vertices.Length - 1));
    }

    [Fact]
    public void TrianglesHaveNondegenerateOutwardFrames()
    {
        var mesh = MarkerMesh.Build();
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var cross = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            Assert.True(Vector3.Dot(cross, a.Normal) > 0);
            Assert.Equal(a.Normal, b.Normal);
            Assert.Equal(a.Normal, c.Normal);
            if (i < mesh.AccentStart) Assert.True(Vector3.Dot(a.Position, a.Normal) > 0);
            var uv = b.UV - a.UV;
            var v = c.UV - a.UV;
            Assert.True(uv.X * v.Y - uv.Y * v.X > 0);
            Assert.InRange(a.Normal.Length(), .9999f, 1.0001f);
            Assert.InRange(Math.Abs(Vector4.Dot(a.Tangent, new Vector4(a.Normal, 0))), 0, .0001f);
            Assert.Equal(1, a.Tangent.W);
        }
    }

    [Fact]
    public void MarkerPointsForwardAboveCubeAndBoundsContainEveryVertex()
    {
        var mesh = MarkerMesh.Build();
        Assert.Equal(new Vector3(-.254f), mesh.Min);
        Assert.Equal(new Vector3(.254f, .305f, .254f), mesh.Max);
        Assert.All(mesh.Vertices, v => Assert.Equal(v.Position, Vector3.Clamp(v.Position, mesh.Min, mesh.Max)));
        var points = mesh.Indices.Skip(mesh.AccentStart).Select(i => mesh.Vertices[i].Position).ToArray();
        Assert.All(points, p => Assert.True(p.Y >= .254f));
        Assert.Contains(new Vector3(0, .305f, -.225f), points);
        Assert.True(points.Max(p => p.Z) < .225f);
    }
}

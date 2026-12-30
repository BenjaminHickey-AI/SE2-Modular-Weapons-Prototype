using System.Numerics;
using ModularShipWeapons;
using Xunit;

public class BarrelMeshTests
{
    [Fact]
    public void EverySupportedPairHasAnExactBoreAndSupportedWinding()
    {
        for (int gauge = 25; gauge <= 100; gauge++)
        for (int steps = 4; steps <= 20; steps++)
        {
            float length = steps / 4f;
            var mesh = BarrelMesh.Build(gauge, length);
            Assert.Equal(-length, mesh.Min.Z);
            Assert.Equal(-.44f, mesh.Max.Z);
            Assert.InRange(mesh.Vertices.Length, 1, 65535);
            Assert.InRange(mesh.Indices.Length, 3, 196605);
            Assert.True(mesh.Palette);
            Assert.Equal(length == 1 ? new[] { 3, 4, 5 } : new[] { 1, 3, 4, 5 }, mesh.Parts.Select(p => p.Slot));
            int cursor = 0;
            foreach (var p in mesh.Parts)
            {
                Assert.Equal(cursor, p.Start);
                Assert.True(p.Count > 0 && p.Count % 3 == 0);
                cursor += p.Count;
            }
            Assert.Equal(mesh.Indices.Length, cursor);
            float bore = float.PositiveInfinity;
            Vector3 lo = new(float.PositiveInfinity), hi = new(float.NegativeInfinity);
            foreach (var v in mesh.Vertices)
            {
                var p = v.Position;
                lo = Vector3.Min(lo,p);
                hi = Vector3.Max(hi,p);
                if (p.Z == -length) bore = Math.Min(bore, new Vector2(p.X,p.Y).Length());
                Vector3 t = new(v.Tangent.X,v.Tangent.Y,v.Tangent.Z);
                if (!(Math.Abs(Vector3.Dot(v.Normal,t)) < 1e-4f && Math.Abs(v.Normal.Length()-1) < 1e-4f &&
                      Math.Abs(t.Length()-1) < 1e-4f && Math.Abs(v.Tangent.W) == 1 &&
                      float.IsFinite(v.UV.LengthSquared())))
                    Assert.Fail($"Invalid basis at {gauge} mm, {length} m");
            }
            Assert.Equal(lo,mesh.Min);
            Assert.Equal(hi,mesh.Max);
            Assert.Equal(gauge / 2000f,bore,1e-6f);
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                var a = mesh.Vertices[mesh.Indices[i]];
                var b = mesh.Vertices[mesh.Indices[i+1]];
                var c = mesh.Vertices[mesh.Indices[i+2]];
                var cross = Vector3.Cross(b.Position-a.Position,c.Position-a.Position);
                var u = b.UV-a.UV;
                var v = c.UV-a.UV;
                if (!(Vector3.Dot(cross,a.Normal)>0 && Vector3.Dot(cross,b.Normal)>0 &&
                      Vector3.Dot(cross,c.Normal)>0 && (u.X*v.Y-u.Y*v.X)*a.Tangent.W>0))
                    Assert.Fail($"Invalid triangle or UV winding {i/3} at {gauge} mm, {length} m");
            }
        }
    }

    [Theory]
    [InlineData(50)]
    [InlineData(100)]
    public void AuthoredBoundsAndFixedDetailsStayConsistent(int gauge)
    {
        var name = "Tube"+gauge;
        var authored = TurretMeshes.Read(name,File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"T100",name+".mswm")));
        var standard = BarrelMesh.Build(gauge,2.5f);
        Assert.True(Vector3.Distance(authored.Min,standard.Min)<1e-5);
        Assert.True(Vector3.Distance(authored.Max,standard.Max)<1e-5);
        var longest = BarrelMesh.Build(gauge,5);
        for (int i=0;i<standard.Vertices.Length;i++)
        {
            var point=standard.Vertices[i].Position;
            if (point.Z >= -1.38f) Assert.Equal(point,longest.Vertices[i].Position);
            if (point.Z <= -2.21f)
                Assert.True(Vector3.Distance(point-Vector3.UnitZ*2.5f,longest.Vertices[i].Position)<1e-5f);
        }
    }

    [Theory]
    [InlineData(24,2.5f)]
    [InlineData(101,2.5f)]
    [InlineData(100,.75f)]
    [InlineData(100,1.1f)]
    [InlineData(50,5.25f)]
    [InlineData(50,float.NaN)]
    public void InvalidParametersAreRejected(int gauge,float length) =>
        Assert.Throws<ArgumentOutOfRangeException>(()=>BarrelMesh.Build(gauge,length));
}

using System.Buffers.Binary;
using System.Numerics;
using Xunit;

namespace ModularShipWeapons.Tests;

public sealed class MswmTests
{
    private static byte[] Asset(string file = "Marker") =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, file + ".mswm"));

    [Fact]
    public void ImportedMarkerHasTailSquareAndForwardTip()
    {
        var mesh = MarkerMesh.ReadMarker(Asset());
        Assert.Equal(94, mesh.Vertices.Length);
        Assert.Equal(new Mswm.Part(0, 0, 36), mesh.Parts[0]);
        Assert.Equal(new Mswm.Part(1, 36, 96), mesh.Parts[1]);
        var accent = mesh.Indices.Skip(36).Select(i => mesh.Vertices[i].Position).ToArray();
        Assert.Contains(accent, p => p.X > .08f && p.Z > .08f && p.Y > .254f);
        Assert.Contains(accent, p => Math.Abs(p.X) < .001f && p.Z < -.15f);
    }

    [Fact]
    public void SpineIsValidButCannotBeUsedAsMarker()
    {
        var bytes = Asset("MSW-Spine");
        var mesh = Mswm.Read(bytes);
        Assert.Equal(33243, mesh.Vertices.Length);
        Assert.Equal(36156, mesh.Indices.Length);
        Assert.Equal(new Vector3(-.5f), mesh.Min);
        Assert.Equal(new Vector3(.5f), mesh.Max);
        Assert.Equal(new Mswm.Part(1, 29988, 6168), mesh.Parts[1]);
        Assert.Throws<InvalidDataException>(() => MarkerMesh.ReadMarker(bytes));
    }

    [Fact]
    public void PaletteVersionControlsSlotLimits()
    {
        var bytes = Asset();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(bytes.Length - 12), 10);
        Assert.Throws<InvalidDataException>(() => Mswm.Read(bytes));
        bytes[4] = 2;
        var mesh = Mswm.Read(bytes);
        Assert.True(mesh.Palette);
        Assert.Equal(10, mesh.Parts[1].Slot);
        bytes[^12] = 12;
        Assert.Equal(12, Mswm.Read(bytes).Parts[1].Slot);
        bytes[^12] = 13;
        Assert.Throws<InvalidDataException>(() => Mswm.Read(bytes));
        bytes[^12] = 0;
        Assert.Throws<InvalidDataException>(() => Mswm.Read(bytes));
    }

    [Theory]
    [InlineData(0, 0)] // magic
    [InlineData(4, 3)] // version
    [InlineData(4, 65537)] // reserved flag
    [InlineData(8, -1)]
    [InlineData(8, 65536)]
    [InlineData(12, int.MaxValue)]
    [InlineData(12, 131)]
    [InlineData(16, 3)]
    [InlineData(20, 0)] // bounds
    [InlineData(32, 0x7f800000)]
    [InlineData(44, 0x7fc00000)] // position
    [InlineData(56, 0x7fc00000)] // normal
    [InlineData(68, 0x7f800000)] // tangent
    [InlineData(80, 0)] // handedness
    [InlineData(84, 0x47800000)] // UV beyond half precision
    [InlineData(88, 0x7fc00000)]
    [InlineData(4556, 94)] // index
    [InlineData(4556, -1)]
    [InlineData(5084, 2)] // slot
    [InlineData(5088, 3)] // gap
    [InlineData(5092, 35)] // partial triangle
    [InlineData(5096, 0)] // duplicate slot
    [InlineData(5100, 33)] // overlap
    [InlineData(5104, 93)] // incomplete
    [InlineData(5104, 0)]
    [InlineData(5104, 2147483646)]
    public void RejectsCorruption(int offset, int value)
    {
        var bytes = Asset();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
        Assert.Throws<InvalidDataException>(() => Mswm.Read(bytes));
    }

    [Fact]
    public void RejectsParallelFrameAndCollapsedOrReversedTriangles()
    {
        var data = Asset();
        Array.Copy(data, 56, data, 68, 12);
        Assert.Throws<InvalidDataException>(() => Mswm.Read(data));
        data = Asset();
        var indices = 44 + 94 * 48;
        Array.Copy(data, indices, data, indices + 4, 4);
        Assert.Throws<InvalidDataException>(() => Mswm.Read(data));
        data = Asset();
        var tmp = data[(indices + 4)..(indices + 8)];
        Array.Copy(data, indices + 8, data, indices + 4, 4);
        tmp.CopyTo(data, indices + 8);
        Assert.Throws<InvalidDataException>(() => Mswm.Read(data));
    }

    [Fact]
    public void RejectsAnyLengthMismatch()
    {
        var data = Asset();
        foreach (int size in new[] { 0, 43, 44, data.Length - 1, data.Length + 1 })
        {
            var changed = new byte[size];
            Array.Copy(data, changed, Math.Min(size, data.Length));
            Assert.Throws<InvalidDataException>(() => Mswm.Read(changed));
        }
    }
}

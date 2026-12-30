using MSW.Turrets;
using Xunit;

public sealed class BarrelArchiveTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "msw-" + Guid.NewGuid().ToString("N"));
    private static readonly BarrelSlot Slot = new(0, Guid.Parse("3e71d708-fc59-487a-81d4-6b3526b30b02"), -4, 2, 1, 2, 4);

    [Fact]
    public void ReloadPreservesIndependentRequestsAndUnsupportedLengths()
    {
        var archive = new BarrelArchive(root, "test/../world");
        var second = Slot with { Z = -7 };
        archive.Write(Slot, new(100, 2.5f));
        archive.Write(second, new(25, 1));
        archive.Write(Slot, new(87, 5));
        var reload = new BarrelArchive(root, "test/../world");
        Assert.Equal(new BarrelSpec(87, 5), reload.Read(Slot));
        Assert.Equal(new BarrelSpec(25, 1), reload.Read(second));
        Assert.Null(reload.Read(Slot with { Grid = 1 }));
        Assert.Null(reload.Read(Slot with { Right = 3 }));
        Assert.Null(reload.Read(Slot with { Definition = Guid.NewGuid() }));
        Assert.Null(new BarrelArchive(root, "other").Read(Slot));
        Assert.Empty(Directory.GetFiles(root, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void InvalidRequestCannotReplaceRecordedSettings()
    {
        var archive = new BarrelArchive(root, "test");
        archive.Write(Slot, new(51, 2.75f));
        foreach (var request in new BarrelSpec[] {new(24, 1),new(101, 2),new(50, 3.1f),new(35,float.NaN),new(33, 5.25f)})
            Assert.Throws<ArgumentOutOfRangeException>(() => archive.Write(Slot, request));
        Assert.Equal(new BarrelSpec(51, 2.75f), archive.Read(Slot));
    }

    [Fact]
    public void ForeignAndCorruptRecordsDoNotApply()
    {
        var archive = new BarrelArchive(root, "test");
        archive.Write(Slot, new(50, 2.5f));
        var path = Assert.Single(Directory.GetFiles(root, "*.json", SearchOption.AllDirectories));
        var original = File.ReadAllText(path);
        foreach (var bad in new[] { original.Replace("\"X\":-4", "\"X\":42"),
            original.Replace("\"Schema\":1", "\"Schema\":2"),original.Replace("\"Gauge\":50", "\"Gauge\":500"),
            "{",new string('x',4097) })
        {
            Assert.NotEqual(original, bad);
            File.WriteAllText(path, bad);
            Assert.Null(archive.Read(Slot));
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }
}

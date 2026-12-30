using MSW.Turrets;
using Xunit;

namespace MSW.Tests;

public class BlastTests
{
    // A continuous armor plane at x=.5 covers a magazine at x=1.
    private sealed class Layers : BlastVisibility.IRays
    {
        public bool Armor = true;
        public int Casts;
        public Contact? First(Point3 start, Point3 end)
        {
            Casts++;
            var x = Armor ? .5 : 1;
            if (end.X < x) return null;
            return new(end * (x / end.X), default, 42, Armor ? 10 : 20, 1);
        }
    }

    [Fact]
    public void ShieldedMagazineOnlyExposedToSubsequentBlast()
    {
        var layers = new Layers();
        var hits = new BlastVisibility.Hit[BlastVisibility.RayLimit];
        var candidates = Enumerable.Repeat(new Point3(1,.1,.2), 2000).ToArray();
        Assert.Equal(1, BlastVisibility.Collect(layers, default, 2, candidates, hits));
        Assert.Equal(BlastVisibility.RayLimit, layers.Casts);
        layers.Armor = false;
        Assert.Equal(10, hits[0].Block);
        Assert.Equal(.5, hits[0].Distance);
        Assert.Equal(1, BlastVisibility.Collect(layers, default, 2, candidates, hits));
        Assert.Equal(20, hits[0].Block);
        Assert.Equal(1d, hits[0].Distance);
        Assert.Equal(0, BlastVisibility.Collect(layers, default, 1, candidates, hits));
    }
}

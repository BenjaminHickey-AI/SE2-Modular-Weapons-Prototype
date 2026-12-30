using MSW.Turrets;
using System.Numerics;
using Xunit;

public class TurretControlTests
{
    [Theory]
    [InlineData("pose 0 0 0", 0, .93f, -2.8f)]
    [InlineData("pose 450 0 0", -2.8f, .93f, 0)]
    [InlineData("pose 0 30 0", 0, 2.18f, -2.465064f)]
    [InlineData("pose 0 0 1", 0, .93f, -2.66f)]
    public void SuppliedMuzzlePositionsAndRayDirection(string command, float x, float y, float z)
    {
        var c = new TurretControl();
        Assert.True(c.Apply(command));
        Assert.True(c.Tick(0));
        Assert.False(c.Tick(.1f));
        Assert.InRange(Vector3.Distance(new(x,y,z), c.Pose.Muzzle), 0f, 1e-5f);
        Assert.InRange(Vector3.Distance(c.Pose.Muzzle + c.Pose.Forward,
            Vector3.Transform(new Vector3(0,0,-3.5f), c.Pose.Tube)), 0f, 1e-5f);
    }

    [Fact]
    public void IndependentStateAndAxisLocks()
    {
        var a = new TurretControl();
        var b = new TurretControl();
        Assert.True(a.Apply("pose 42 29 .03"));
        Assert.True(a.Apply("mode fixed"));
        Assert.True(a.Apply("pose 0 0 0"));
        Assert.Equal(T100Pose.Evaluate(42,29,0), a.Pose);
        Assert.True(a.Apply("mode yaw"));
        Assert.True(a.Apply("pose 730 15 0"));
        Assert.Equal(T100Pose.Evaluate(10,29,0), a.Pose);
        Assert.True(a.Apply("mode elevation"));
        Assert.True(a.Apply("pose 0 100 0"));
        Assert.Equal(T100Pose.Evaluate(10,65,0), a.Pose);
        Assert.True(a.Apply("pose 0 -100 -4"));
        Assert.Equal(T100Pose.Evaluate(10,-5,0), a.Pose);
        Assert.True(a.Apply("ray on"));
        Assert.True(a.Ray);
        Assert.False(b.Ray);
        Assert.Equal(T100Pose.Evaluate(0,0,0), b.Pose);
        Assert.True(a.Apply("reset"));
        Assert.Equal(a.Pose,b.Pose);
        Assert.False(a.Ray);
    }

    [Fact]
    public void VisualSwapRequiresStoppedDemoAndKeepsMuzzle()
    {
        var c = new TurretControl();
        Assert.True(c.Apply("demo"));
        Assert.True(c.Tick(4));
        Assert.InRange(Vector3.Distance(T100Pose.Evaluate(120,65,0).Muzzle,c.Pose.Muzzle),0f,1e-5f);
        Assert.False(c.Apply("barrel 50"));
        Assert.False(c.Small);
        Assert.True(c.Apply("stop"));
        var previous = c.Pose;
        Assert.True(c.Apply("barrel 50"));
        Assert.True(c.Tick(1));
        Assert.True(c.Small);
        Assert.Equal(previous,c.Pose);
        Assert.False(c.Tick(1));
        Assert.True(c.Apply("barrel 100"));
        Assert.False(c.Small);
        Assert.Equal(previous,c.Pose);
    }

    [Theory]
    [InlineData("pose NaN 3 0")]
    [InlineData("pose 4 Infinity 0")]
    [InlineData("pose 4 4 -Infinity")]
    [InlineData("barrel 200")]
    [InlineData("mode bad")]
    [InlineData("ray maybe")]
    public void InvalidCommandsDoNotChangePose(string command)
    {
        var c = new TurretControl();
        Assert.True(c.Apply("pose 30 40 .1"));
        var prior = c.Pose;
        Assert.False(c.Apply(command));
        Assert.Equal(prior,c.Pose);
    }
}

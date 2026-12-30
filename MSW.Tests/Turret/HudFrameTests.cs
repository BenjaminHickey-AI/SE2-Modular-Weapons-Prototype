using MSW.Turrets;
using Xunit;

public class HudFrameTests
{
    [Fact]
    public void ExitBeforeDispatchCancelsFrameAndRejectsLateProducer()
    {
        var frames=new HudFrames<int>();
        long ticket=frames.Generation;
        Assert.True(frames.Publish(ticket,1));
        Assert.False(frames.Clear());
        Assert.False(frames.Publish(ticket,2));
        Assert.Null(frames.Take(out bool detach));
        Assert.False(detach);
        Assert.False(frames.Clear());
    }

    [Fact]
    public void ExitAfterDisplaySchedulesOneHideAndReentryUsesFreshFrame()
    {
        var frames=new HudFrames<int>();
        long ticket=frames.Generation;
        Assert.True(frames.Publish(ticket,1));
        Assert.False(frames.Publish(ticket,2));
        Assert.Equal(2,frames.Take(out _));
        Assert.True(frames.Clear());
        Assert.False(frames.Clear());
        Assert.False(frames.Publish(frames.Generation,3));
        Assert.False(frames.Publish(ticket,4));
        Assert.Equal(3,frames.Take(out _));
    }

    [Fact]
    public void SessionChangeDetachesEvenWhenNextSessionPublishesBeforeDispatch()
    {
        var frames=new HudFrames<int>();
        Assert.False(frames.Clear(true)); // bootstrap or no gunner
        Assert.True(frames.Publish(frames.Generation,1));
        Assert.Equal(1,frames.Take(out _));
        Assert.True(frames.Clear(true));
        Assert.False(frames.Publish(frames.Generation,5));
        Assert.Equal(5,frames.Take(out bool detach));
        Assert.True(detach);
        Assert.True(frames.Clear());
        Assert.Null(frames.Take(out detach));
        Assert.False(detach);
        Assert.True(frames.Clear(true));
        Assert.Null(frames.Take(out detach));
        Assert.True(detach);
        Assert.False(frames.Clear(true));
    }
}

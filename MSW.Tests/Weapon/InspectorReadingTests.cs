using MSW.Turrets;
using Xunit;

public class InspectorReadingTests
{
    [Theory]
    [InlineData(8,60,60)]
    [InlineData(1,240,30)]
    [InlineData(0,240,0)]
    public void SummaryUsesCurrentSustainedRate(int loaders,int thermal,int rpm)
    {
        string text=InspectorReading.Overview(Rates.For(100,thermal,loaders),80,600,100,2000,2,50,2000);
        Assert.Equal(new[]{
            $"Sustained RPM   {rpm}",
            "Recoil   80 / 600 RU",
            "Heat   100 / 2000 HU",
            "Ammo loaded   50 / 2000 units",
            "2 shots ready"
        },text.Split('\n'));
    }

    [Fact]
    public void PartialLoadsStaySeparate()
    {
        Feed Loader(int units)
        {
            var f=new Feed();
            var balance=new MagazineBalance();
            balance.Restore(RoundKind.AP,units);
            f.Sync(1,0,balance,_=>0);
            return f;
        }
        Assert.Equal(1,InspectorReading.ReadyShots([Loader(40),Loader(15)],25));
        Assert.Equal(80,InspectorReading.ReadyShots([Loader(4000)],25));
    }

    [Fact]
    public void GuidanceIsActionable()
    {
        Assert.Equal("Obstructed",InspectorReading.Condition(Recovery.Ready,"Obstructed",false,true,true,false));
        Assert.Equal("Overheated",InspectorReading.Condition(Recovery.Cooling,null,false,true,true,false));
        Assert.Equal("Reloading",InspectorReading.Condition(Recovery.OneShot,null,false,true,false,true));
        Assert.Equal("Out of ammo",InspectorReading.Condition(Recovery.Ready,null,false,true,false,false));
        Assert.Contains("magazine",InspectorReading.Condition(Recovery.Ready,null,false,false,false,false));
    }
}

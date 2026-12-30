using MSW.Turrets;
using Xunit;

public class SurfaceTests
{
    private readonly CueBuffer events=new();
    private ArmorPass pass;
    private void Cross(double at,double back,bool continued=true,bool clear=true,int ordinal=0)
    {
        var launch=new Launch(1,2,100,new(9,0,0,RoundKind.AP,25),0,default,new(1,0,0),default,new(100,1000));
        var hit=new Impact(launch,new(new(at,0,0),new(-1,0,0),1,2,3),new(100,0,0),at/100)
            {To=new(10,0,0),Ordinal=ordinal};
        pass.Contact(hit,new(true,back,clear),continued,events);
    }
    private CombatCue[] Finish(double at=10)
    {
        pass.Finish(at,events);
        CombatCue[] output=new CombatCue[16];
        return output[..events.Take(output)];
    }
    [Fact] public void IntactObliqueBoxRequiresMatchingEntryAndFreeEnd()
    {
        var half=new Point3(1,1,1);
        Assert.Equal(Math.Sqrt(10),ArmorSurface.BackFace(new(-2,-1,0),new(4,1,0),half,Math.Sqrt(10)/3),6);
        Assert.Equal(0,ArmorSurface.BackFace(new(-2,0,0),new(1,0,0),half,1));
        Assert.Equal(0,ArmorSurface.BackFace(new(-2,2,0),new(3,2,0),half,1));
        Assert.Equal(0,ArmorSurface.BackFace(new(-2,0,0),new(3,0,0),half,1.1));
    }
    [Theory]
    [InlineData(false,2,true,10)]
    [InlineData(true,0,true,10)]
    [InlineData(true,2,true,1.9)]
    [InlineData(true,2,false,10)]
    public void StopUnknownOrOccludedOnlyHasEntry(bool continued,double back,bool clear,double end)
    {
        Cross(1,back,continued,clear);
        Assert.Equal(CueKind.Entry,Assert.Single(Finish(end)).Kind);
    }
    [Fact] public void SeamsDuplicatesGapsAndOrder()
    {
        Cross(1,2,true,false);
        Cross(1,2,true,false);
        Cross(2,3,ordinal:1);
        Cross(4,5,ordinal:2);
        var hits=Finish();
        Assert.Equal(new double[]{1,3,4,5},hits.Select(h=>h.Position.X));
        Assert.Equal(new[]{CueKind.Entry,CueKind.Exit,CueKind.Entry,CueKind.Exit},hits.Select(h=>h.Kind));
        Assert.Equal(new double[]{.01,.03,.04,.05},hits.Select(h=>Math.Round(h.Time,4)));
        Assert.True(hits[0].Direction.X<0 && hits[1].Direction.X>0);
        Assert.Empty(Finish());
    }
    [Fact] public void ThroughHitUsesTrueBackFace()
    {
        Cross(1,2);
        var hits=Finish();
        Assert.Equal(2,hits.Length);
        Assert.Equal(2,hits[1].Position.X);
    }
    [Fact] public void DispersalDistanceAndExpiryAreBounded()
    {
        Assert.True(VisualLimits.Retire(1,1,0,false));
        Assert.False(VisualLimits.Retire(.9,1,100,true));
        Assert.True(VisualLimits.Retire(.9,1,300,true));
        Assert.False(VisualLimits.Retire(.9,1,300,false));
        Assert.True(VisualLimits.Retire(0,1,double.NaN,false));
        Assert.True(VisualLimits.Flash(25)<VisualLimits.Flash(100));
    }

    [Fact] public void ExternalDischargeBoostLeavesSightAtUnity()
    {
        var sight=DischargeProfile.For(true);
        var world=DischargeProfile.For(false);
        Assert.Equal(1,sight.FlashScale);
        Assert.Equal(3.85f,VisualLimits.Flash(100)*world.FlashScale,.0001f);
        Assert.Equal(94,DischargeProfile.SightVapor(false,1));
        Assert.Equal(128,DischargeProfile.SightVapor(true,1));
        Assert.Equal(0,DischargeProfile.SightVapor(true,0));
    }

    [Fact] public void SceneQueueBoundsExpiryAndKinds()
    {
        var shell=new CombatCue(CueKind.ShellBlast,1,1,0,1,default,default,default,1);
        events.Push(shell);events.Push(shell);
        events.Push(shell with {Kind=CueKind.MagazineBlast});
        events.Push(shell with {Kind=CueKind.Muzzle});
        Assert.Equal(3,Finish().Length);
        Assert.False(shell.Fresh(2,0));
        Assert.False(shell.Fresh(1,200));
        Assert.True(shell.Fresh(1.05,50));
        for(int i=0;i<1000;i++)events.Push(shell with {Shot=i});
        var all=new CombatCue[256];
        Assert.Equal(VisualLimits.Pending,events.Take(all));
        Assert.Equal(1000-VisualLimits.Pending,all[0].Shot);
        events.Push(shell);events.Clear();
        Assert.Empty(Finish());
    }
}

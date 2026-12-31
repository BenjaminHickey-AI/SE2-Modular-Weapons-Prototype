using MSW.Turrets;
using Xunit;

public class MuzzleArtTests
{
    [Fact] public void SuppliedTimesAndLightAreIndependent()
    {
        var p=MuzzleProfile.For(100,true);
        Assert.Equal(.06375,p.Delay,5);
        Assert.Equal(.6375,p.End,5);
        Assert.Equal(.06375,p.Duration(MuzzleLayer.Core),5);
        Assert.Equal(.1155,p.Duration(MuzzleLayer.Front),5);
        Assert.Equal(.135,p.Duration(MuzzleLayer.PlumeB),5);
        Assert.Equal(.165,p.Duration(MuzzleLayer.Gas),5);
        Assert.Equal(.12,p.Duration(MuzzleLayer.Glow),5);
        Assert.Equal(.56,MuzzleArt.Light(.04f),5);
        Assert.Equal(.21,MuzzleArt.Light(.08f),5);
        Assert.Equal(.06,MuzzleArt.Light(.12f),5);
        Assert.Equal(0,MuzzleArt.Light(.16f));
        foreach(var layer in Enum.GetValues<MuzzleLayer>())
        {
            var tile=MuzzleArt.Tile(layer);
            Assert.Equal(layer!=MuzzleLayer.Smoke,tile.Additive);
            Assert.Equal(layer is MuzzleLayer.Spark or MuzzleLayer.Glow ? 1 : 32,tile.Frames);
            Assert.Equal((tile.Frames-1)*.5f,tile.Phase(.5f,1));
            Assert.Equal(tile.Frames-1,tile.Phase(2,1));
        }
    }

    [Fact] public void OneStableVariantWithSharedLipAcrossGauges()
    {
        var variants=new HashSet<MuzzleLayer>();
        for(int i=1;i<=100;i++)
        {
            var cue=new CombatCue(CueKind.Muzzle,5,i,0,0,default,new(1,0,0),default,i*4);
            var shot=MuzzleShot.Create(cue,1,1,true,false);
            var env=MuzzleEnvelope.At(shot.Profile,0);
            variants.Add(shot.Plume);
            Assert.Equal(shot.Plume,MuzzleShot.Create(cue,1,0,false,true).Plume);
            int plumes=0;
            for(int j=0;j<shot.Count;j++)
            {
                var s=shot.Part(j,0,env);
                if(s.Layer is MuzzleLayer.PlumeA or MuzzleLayer.PlumeB or MuzzleLayer.PlumeC)plumes++;
                if(j>=MuzzleShot.OuterGas || s.Layer is MuzzleLayer.Front or MuzzleLayer.Glow or MuzzleLayer.Spark)continue;
                Assert.Equal(0d,s.Along-s.Diameter*(.5-24d/256),5);
                Assert.InRange(Math.Abs(MuzzleArt.Tile(s.Layer).Height*shot.Width/.65-s.Height),0,1e-6);
            }
            Assert.Equal(1,plumes);
            Assert.Equal(0,shot.Part(1,0,env).Power);
            Assert.True(shot.Part(1,0,env,1).Power>0);
            Assert.Equal(0,shot.Part(0,0,env,1).Power);
        }
        Assert.Equal(3,variants.Count);
    }

    [Fact] public void FrontDoesNotLeakIntoRearOrSide()
    {
        Assert.Equal(0,MuzzleArt.FrontWeight(-1));
        Assert.Equal(0,MuzzleArt.FrontWeight(0));
        Assert.InRange(MuzzleArt.FrontWeight(.85),.49f,.51f);
        Assert.Equal(1,MuzzleArt.FrontWeight(1));
        Assert.Equal(MuzzleProfile.For(25),MuzzleProfile.For(1));
        Assert.Equal(MuzzleProfile.For(400),MuzzleProfile.For(999));
    }
}

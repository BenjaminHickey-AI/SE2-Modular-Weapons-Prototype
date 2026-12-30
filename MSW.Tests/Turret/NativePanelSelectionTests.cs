using MSW.Turrets;
using Xunit;

public class NativePanelSelectionTests
{
    private static readonly Guid Turret=Guid.NewGuid(),Spine=Guid.NewGuid();
    private record Row(Guid Type,(int,int,int,int) Position);
    private static readonly Row[] Rows=[new(Turret,(1,-1,2,3)),new(Turret,(2,-1,2,3)),new(Spine,(1,0,0,0))];
    private static int Find(Guid id,(int,int,int,int)? position,int count=1)=>
        InspectorSelection.NativeIndex(Rows,id,position,count,r=>r.Type,r=>r.Position);

    [Fact] public void IdenticalBlocksRequireExactGridAndCell()
    {
        Assert.Equal(1,Find(Turret,(2,-1,2,3),2));
        Assert.Equal(0,Find(Turret,(1,-1,2,3),2));
        Assert.Equal(-1,Find(Turret,(3,-1,2,3)));
        Assert.Equal(-1,Find(Turret,(1,0,0,0)));
    }

    [Fact] public void MissingIdentityNeverGuessesBetweenDuplicates()
    {
        Assert.Equal(-1,Find(Turret,null));
        Assert.Equal(-1,Find(Spine,null,2));
        Assert.Equal(-1,Find(Guid.Empty,null));
        Assert.Equal(2,Find(Spine,null));
    }

    [Fact] public void UnrelatedOrRemovedBlockClearsSelection()
    {
        Assert.Equal(-1,Find(Guid.NewGuid(),(2,-1,2,3)));
        Assert.Equal(-1,Find(Spine,(1,0,0,1)));
        Assert.Equal(-1,Find(Spine,null,0));
    }
}

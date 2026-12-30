using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using Xunit;
using static ModularShipWeapons.Core.Cell;

public class SurfaceAttachmentTests
{
    [Fact]
    public void FixtureLimitDoesNotExpandRetailInputs()
    {
        Assert.Equal(4096,CompoundGeometry.FixtureCells(new(default,new(15,15,15))).Length);
        Assert.Throws<ArgumentException>(()=>CompoundGeometry.FixtureCells(new(default,new(16,15,15))));
        Assert.Throws<ArgumentException>(()=>CompoundGeometry.Cells("fixture",new(16,16,16)));
        Assert.Throws<ArgumentException>(()=>CompoundGeometry.FixtureCells(new(default,-X)));
        var head=ModuleCatalog.Turret.Part with { GaugeClass=200 };
        var observation=new Observation("grid","head",Guid.Empty,X,Y,Z,[Bounds.Of(head.Cells)],true);
        Assert.Equal(200,observation.Convert(head).Gauge);
    }

    [Fact]
    public void StripsAreAtomicInEveryFrame()
    {
        var empty=new HashSet<Cell>();
        foreach(var r in Rotation.All)
        foreach(var def in new[]{ProductionCatalog.Primary,ModuleCatalog.ByKey["MSW_SecondarySpine"].Part})
        foreach(var face in new[]{Y,-Y,Z,-Z})
        foreach(int offset in new[]{-1,0,1,2,3})
        {
            var box=new PlacedPart("g","box","fixture",default,r);
            bool broad=face==Z || face==-Z;
            var shift=broad ? Y*(offset-1)+(face==Z?Z*2:Z*-4) : Z*(offset-1)+(face==Y?Y*4:Y*-4);
            var primary=def.Type==Kind.Primary;
            var rotation=primary?new Rotation(r.Apply(Y),r.Apply(-X),r.Apply(Z)):r;
            SupportSegment Segment(int i) => new(new("g","s"+i,def.Key,
                r.Apply(shift+X*(i+(primary?3:0))),rotation),def,["a"]);
            var a=Segment(0);
            var b=Segment(4);
            SurfaceAttachment? Check(SupportSegment other) => SurfaceAttachment.Match(box,face,a,other,empty,empty);
            var match=Check(b);
            if(offset<0 || offset>(broad?2:0)){Assert.Null(match); continue;}
            Assert.NotNull(match);
            Assert.Equal(16,match!.Contacts.Count);
            Assert.True(match.Contacts.SetEquals(SurfaceAttachment.Match(box,face,b,a,empty,empty)!.Contacts));
            Assert.Null(SurfaceAttachment.Match(box,X,a,b,empty,empty));
            Assert.Null(SurfaceAttachment.Match(box,-X,a,b,empty,empty));
            Assert.Null(SurfaceAttachment.Match(box,face,a,b,new HashSet<Cell>{box.At},empty));
            Assert.Null(SurfaceAttachment.Match(box,face,a,b,empty,match.Contacts));
            Assert.Null(Check(a));
            Assert.Null(Check(Segment(3)));
            Assert.Null(Check(Segment(5)));
            Assert.Null(Check(b with { Owners=["b"] }));
            Assert.Null(Check(b with { Owners=["a","b"] }));
            Assert.Null(Check(b with { Block=b.Block with { Grid="split" } }));
            Assert.Null(Check(b with { Block=b.Block with { Functional=false } }));
            Assert.Null(Check(b with { Definition=def with { Type=Kind.Upgrade } }));
            Assert.Null(Check(b with { Definition=def with { Cells=[..def.Cells.Where(c=>!match.Contacts.Contains(b.Block.World(c)))] } }));
            Assert.Null(SurfaceAttachment.Match(box,face,a with { Block=a.Block with { Functional=false } },b,empty,empty));
            foreach(var delta in new[]{X,-X,face,-face})
                Assert.Null(SurfaceAttachment.Match(box with { At=r.Apply(delta) },face,a,b,empty,empty));
            var reversed=box with { At=box.World(X*7+(broad?Y*3:Z)),
                R=new Rotation(r.Apply(-X),r.Apply(broad?-Y:Y),r.Apply(broad?Z:-Z)) };
            Assert.NotNull(SurfaceAttachment.Match(reversed,face,a,b,empty,empty));
            var opposite=box with { At=r.Apply(face*(broad?6:8)) };
            Assert.NotNull(SurfaceAttachment.Match(opposite,-face,a,b,empty,match.Contacts));
            Assert.NotNull(Check(b));
        }
    }
}

using System.Collections.Immutable;
using static ModularShipWeapons.Core.Cell;
using static ModularShipWeapons.Core.Role;
using static ModularShipWeapons.Core.Kind;

namespace ModularShipWeapons.Core;

// Synthetic single-cell sockets, not game definitions or approved dimensions.
public static class Sample
{
    static PartDef Box(string id,Kind kind,int w,int h,int d,int? gauge,params PortDef[] ports)
        =>new(id,kind,(from x in Enumerable.Range(0,w) from y in Enumerable.Range(0,h)
            from z in Enumerable.Range(0,d) select new Cell(x,y,z)).ToImmutableArray(),
            [..ports],gauge,"sample/"+id,ImmutableDictionary<string,double>.Empty);

    static PartDef Load(string id,int gauge)=>Box(id,Loader,4,4,8,gauge,
        new("machine",new(1,1,0),-Z,MachineIn,"machine"),
        new("feed",new(1,1,7),Z,FeedOut,"ammo",Y));

    public static ImmutableArray<PartDef> Definitions {get;}=[
        Box("H",Head,4,4,4,null,new("main",new(1,1,3),Z,MainOut,"main"),
            new("ring",new(1,0,1),-Y,Ring,"upgrade")),
        Box("P",Primary,4,4,4,null,new("in",new(1,1,0),-Z,MainIn,"main"),
            new("main",new(1,1,3),Z,MainOut,"main"),new("branch",new(3,1,1),X,BranchStart,"branch"),
            new("machine",new(1,0,1),-Y,MachineOut,"machine")),
        Box("S",Secondary,4,4,4,null,new("in",new(0,1,1),-X,BranchIn,"branch"),
            new("continue",new(3,1,1),X,BranchContinue,"branch"),new("machine",new(1,1,3),Z,MachineOut,"machine")),
        Load("L",100),Load("large",200),
        Box("M",Magazine,4,4,4,null,new("feed",new(1,1,0),-Z,FeedIn,"ammo",Y),
            new("supply",new(1,1,3),Z,Supply,"vanilla")),
        Box("flat",Magazine,6,2,4,null,new("feed",new(1,0,0),-Z,FeedIn,"ammo",Y),
            new("supply",new(5,0,1),X,Supply,"vanilla")),
        Box("C",Cooler,4,2,4,null,new PortDef("machine",new(1,1,1),Y,MachineIn,"machine")),
        Box("slim",Cooler,2,4,4,null,new PortDef("machine",new(0,1,0),-Z,MachineIn,"machine")),
        ..new[]{"drive","stabilizer","reinforcement"}.Select(id=>Box(id,Upgrade,1,1,1,null,
            new PortDef("ring",default,Y,UpgradeIn,"upgrade")))
    ];
    public static ImmutableArray<PlacedPart> Layout {get;}=[
        new("A","H","H",new(0,0,-4)),new("A","P","P",default),new("A","S","S",new(4,0,0)),
        new("A","L","L",new(4,0,4)),new("A","M","M",new(4,0,12)),new("A","C","C",new(0,-2,0))
    ];
}

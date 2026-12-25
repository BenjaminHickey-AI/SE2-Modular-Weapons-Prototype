using System.Collections.Immutable;
using static ModularShipWeapons.Core.Cell;
using static ModularShipWeapons.Core.Role;

namespace ModularShipWeapons.Core;

public readonly record struct Cell(int A,int B,int C)
{
    public static readonly Cell X=new(1,0,0), Y=new(0,1,0), Z=new(0,0,1);
    public static Cell operator +(Cell a,Cell b)=>new(a.A+b.A,a.B+b.B,a.C+b.C);
    public static Cell operator -(Cell a)=>a * -1;
    public static Cell operator *(Cell a,int n)=>new(a.A*n,a.B*n,a.C*n);
    public Cell Cross(Cell b)=>new(B*b.C-C*b.B,C*b.A-A*b.C,A*b.B-B*b.A);
    public static IReadOnlyList<Cell> Axes { get; } = Array.AsReadOnly<Cell>([X,-X,Y,-Y,Z,-Z]);
}

public sealed record Rotation
{
    private readonly Cell x,y,z;
    public Rotation(Cell right,Cell up,Cell rear)
    {
        if (!Axes.Contains(right)||!Axes.Contains(up)||!Axes.Contains(rear)||right.Cross(up)!=rear)
            throw new ArgumentException("Expected a proper cube rotation");
        (x,y,z)=(right,up,rear);
    }
    public Cell Apply(Cell p)=>x*p.A+y*p.B+z*p.C;
    public static Rotation Identity {get;}=new(X,Y,Z);
    public static IEnumerable<Rotation> All => from x in Axes from y in Axes
        let z=x.Cross(y) where z!=default select new Rotation(x,y,z);
}

public enum Kind { Head, Primary, Secondary, Loader, Cooler, Magazine, Upgrade }
public enum Role { MainOut,MainIn,BranchStart,BranchContinue,BranchIn,MachineOut,MachineIn,FeedOut,FeedIn,Ring,UpgradeIn,Supply }

public sealed record PortDef(string Id, Cell Cell, Cell Normal, Role Role, string Family, Cell? Key=null)
{
    public static bool Pair(Role a,Role b)=>(a,b) is (MainOut,MainIn) or
        (BranchStart or BranchContinue,BranchIn) or (MachineOut,MachineIn) or
        (FeedOut,FeedIn) or (Ring,UpgradeIn);
    public bool Accepts(PortDef other)=>Pair(Role,other.Role)&&Family==other.Family&&Key==other.Key;
    public bool Output=>Role is MainOut or BranchStart or BranchContinue or MachineOut or FeedOut or Ring;
}

public sealed record PartDef(string Key,Kind Type,ImmutableArray<Cell> Cells,ImmutableArray<PortDef> Ports,
    int? GaugeClass,string Model,ImmutableDictionary<string,double> BaseStats)
{
    public void Validate()
    {
        if(string.IsNullOrWhiteSpace(Key)||string.IsNullOrWhiteSpace(Model)||Cells.IsDefaultOrEmpty||
            Ports.IsDefaultOrEmpty||GaugeClass is <=0||Type==Kind.Loader&&GaugeClass==null||
            BaseStats==null||BaseStats.Values.Any(v=>!double.IsFinite(v))) throw new ArgumentException(Key);
        var cells=Cells.ToHashSet();
        if(cells.Count!=Cells.Length) throw new ArgumentException(Key+" duplicate cell");
        var ids=new HashSet<string>();
        var faces=new HashSet<(Cell,Cell)>();
        foreach(var p in Ports)
        {
            var legal=Type switch {
                Kind.Head=>p.Role is MainOut or Ring,
                Kind.Primary=>p.Role is MainIn or MainOut or BranchStart or MachineOut,
                Kind.Secondary=>p.Role is BranchIn or BranchContinue or MachineOut,
                Kind.Loader=>p.Role is MachineIn or FeedOut,
                Kind.Magazine=>p.Role is FeedIn or Supply,
                Kind.Cooler=>p.Role==MachineIn,
                Kind.Upgrade=>p.Role==UpgradeIn,
                _=>false };
            if(!legal||!ids.Add(p.Id)||string.IsNullOrWhiteSpace(p.Id)||string.IsNullOrWhiteSpace(p.Family)||
                !faces.Add((p.Cell,p.Normal))||!cells.Contains(p.Cell)||!Axes.Contains(p.Normal)||
                cells.Contains(p.Cell+p.Normal)||p.Key is Cell k&&(!Axes.Contains(k)||k.Cross(p.Normal)==default))
                throw new ArgumentException($"{Key}/{p.Id}: invalid socket");
        }
        int Count(Role r)=>Ports.Count(p=>p.Role==r);
        Cell Axis(Role r)=>Ports.First(p=>p.Role==r).Normal;
        if(Type switch {
            Kind.Head=>Count(MainOut)!=1||Axis(MainOut)!=Z,
            Kind.Primary=>Count(MainIn)!=1||Count(MainOut)>1,
            Kind.Secondary=>Count(BranchIn)!=1||Count(BranchContinue)>1,
            Kind.Loader=>Count(MachineIn)==0||Count(FeedOut)==0,
            Kind.Magazine=>Count(FeedIn)==0||Count(Supply)!=1,
            _=>false }) throw new ArgumentException(Key+" missing or ambiguous socket");
        foreach(var p in Ports)
        {
            if(p.Role==BranchStart&&p.Normal.Cross(Axis(MainIn))==default)
                throw new ArgumentException($"{Key}/{p.Id}: branch must leave sideways");
            if(p.Role is not (MainOut or BranchContinue)||Type==Kind.Head) continue;
            var input=Ports.First(q=>q.Role==(p.Role==MainOut?MainIn:BranchIn));
            var delta=p.Cell + -input.Cell;
            if(p.Normal!=-input.Normal||delta.Cross(p.Normal)!=default)
                throw new ArgumentException($"{Key}/{p.Id}: bent spine");
        }
    }
}

public sealed record PlacedPart(string Grid,string Id,string Key,Cell At,Rotation? R=null,bool Functional=true,int Gauge=100)
{
    public Cell Turn(Cell p)=>(R??Rotation.Identity).Apply(p);
    public Cell World(Cell p)=>Turn(p)+At;
    public PortDef WorldPort(PortDef p)=>p with {Cell=World(p.Cell),Normal=Turn(p.Normal),Key=p.Key is Cell k?Turn(k):null};
}

public readonly record struct Face(string Grid,Cell At,Cell Normal)
{
    public bool Faces(string grid,Cell cell,Cell normal)=>Grid==grid&&cell==At+Normal&&normal==-Normal;
}

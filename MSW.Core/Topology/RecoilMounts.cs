using System.Collections.Immutable;

namespace ModularShipWeapons.Core;

public sealed record SupportPair(string Box, string First, string Second);

public sealed partial class Network
{
    // Socket cells lie within every legal strip. Walk already tracks occupants
    // there, so removal, repair and co-owner changes invalidate all claimants.
    private void ResolveSurfaces(IEnumerable<string> rebuilt)
    {
        var claims = new Dictionary<string,List<(string Root,SupportPair Pair,SurfaceAttachment Mount)>>();
        foreach (var root in rebuilt)
        {
            if (!graphs.TryGetValue(root,out var graph) || !graph.Safe) continue;
            foreach (var run in graph.Branches.Prepend(graph.Primary))
            for (int i=1;i<run.Length;i++)
            {
                var a=parts[run[i-1]];
                var b=parts[run[i]];
                foreach (var local in defs[a.Key].Ports)
                {
                    if (local.Role is not (Role.PrimarySide or Role.MachineOut)) continue;
                    var side=a.WorldSocket(local);
                    if (!occupied.TryGetValue((a.Grid,side.Cell+side.Normal),out var hits) || hits.Count!=1) continue;
                    var box=parts[hits.Single()];
                    var def=defs[box.Key];
                    if (!def.TwoSupports || def.Cells.Any(c=>occupied[(a.Grid,box.World(c))].Count!=1)) continue;
                    var face=Cell.Axes.Single(n=>box.Turn(n)==-side.Normal);
                    var match=SurfaceAttachment.Match(box,face,new(a,defs[a.Key],[root]),
                        new(b,defs[b.Key],[root]),ImmutableHashSet<Cell>.Empty,ImmutableHashSet<Cell>.Empty);
                    if (match==null) continue;
                    if (!claims.TryGetValue(box.Id,out var list)) claims.Add(box.Id,list=[]);
                    list.Add((root,new(box.Id,a.Id,b.Id),match));
                }
            }
        }
        // Resolve only after all walks. A box sandwiched between two valid
        // runs must never transfer ownership or contribute to either weapon.
        var reserved=new HashSet<(string,Cell)>();
        foreach (var list in claims.Values)
        {
            if (list.Count!=1) continue;
            var (root,pair,mount)=list[0];
            var grid=parts[root].Grid;
            if (mount.Contacts.Any(c=>reserved.Contains((grid,c)))) continue;
            foreach (var cell in mount.Contacts) reserved.Add((grid,cell));
            var g=graphs[root];
            graphs[root]=g with { Absorbers=g.Absorbers.Add(pair), Active=g.Active.Add(pair.Box) };
        }
    }
}

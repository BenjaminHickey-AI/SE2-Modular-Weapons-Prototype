using System.Collections.Immutable;
using System.Collections.ObjectModel;

namespace ModularShipWeapons.Core;

public record Issue(string Part,string Port,string Reason,string? Other=null);
public record Edge(string From,string Port,string To,string Input);
public record WeaponGraph(string Root,int Gauge,bool Safe,ImmutableArray<string> Active,
    ImmutableArray<Edge> Edges,ImmutableArray<string> Primary,ImmutableArray<ImmutableArray<string>> Branches,
    ImmutableDictionary<string,ImmutableArray<string>> Feeds,ImmutableArray<string> Coolers,
    ImmutableArray<string> Upgrades,ImmutableDictionary<string,Face> Supply,ImmutableArray<Issue> Issues)
{
    public IEnumerable<string> Rejected=>Issues.Select(i=>i.Other??i.Part).Except(Active).Order(StringComparer.Ordinal);
    // Caller supplies only powered, selected-ammo-ready magazine IDs.
    public int Ready(IReadOnlySet<string> supplied)=>Safe?Feeds.Values.Count(ids=>ids.Any(supplied.Contains)):0;
}

// One simulation owner. IDs are globally unique across the snapshot, including after a split.
public sealed class Network
{
    readonly Dictionary<string,PartDef> defs;
    readonly Dictionary<string,PlacedPart> parts=new();
    readonly Dictionary<(string,Cell),HashSet<string>> occupied=new();
    readonly Dictionary<Face,Dictionary<string,PortDef>> sockets=new();
    readonly Dictionary<string,WeaponGraph> graphs=new();
    readonly Dictionary<string,HashSet<string>> owners=new();
    readonly Dictionary<string,HashSet<string>> dependencies=new();
    readonly SortedSet<string> dirty=new(StringComparer.Ordinal);
    public ReadOnlyDictionary<string,WeaponGraph> Graphs {get;}

    public Network(IEnumerable<PartDef> definitions)
    {
        defs=definitions.ToDictionary(d=>d.Key);
        foreach(var d in defs.Values) d.Validate();
        Graphs=new(graphs);
    }

    public void Put(PlacedPart p)
    {
        if(!defs.ContainsKey(p.Key)||string.IsNullOrWhiteSpace(p.Id)||string.IsNullOrWhiteSpace(p.Grid)||p.Gauge<=0)
            throw new ArgumentException(p.Id);
        if(parts.TryGetValue(p.Id,out var old)&&old==p)return;
        Remove(p.Id);
        parts.Add(p.Id,p);
        Index(p,true);
    }

    public void Remove(string id)
    {
        if(parts.Remove(id,out var p)) Index(p,false);
    }

    void Invalidate(string id)
    {
        if(dirty.Add(id)) graphs.Remove(id);
    }

    void Touch(string id)
    {
        if(owners.TryGetValue(id,out var roots))
            foreach(var root in roots) Invalidate(root);
    }

    void Index(PlacedPart p,bool add)
    {
        var d=defs[p.Key];
        if(d.Type==Kind.Head) Invalidate(p.Id);
        Touch(p.Id);
        foreach(var local in d.Cells)
        {
            var cell=p.World(local);
            var key=(p.Grid,cell);
            if(!occupied.TryGetValue(key,out var ids)) occupied[key]=ids=new();
            foreach(var id in ids) Touch(id);
            // An existing output may point at a previously empty cell.
            foreach(var n in Cell.Axes)
                if(sockets.TryGetValue(new(p.Grid,cell + -n,n),out var near))
                    foreach(var id in near.Keys) Touch(id);
            if(add) ids.Add(p.Id);
            else if(ids.Remove(p.Id)&&ids.Count==0) occupied.Remove(key);
        }
        foreach(var port in d.Ports.Select(p.WorldPort))
        {
            var face=new Face(p.Grid,port.Cell,port.Normal);
            if(!sockets.TryGetValue(face,out var map)) sockets[face]=map=new();
            if(add) map.Add(p.Id,port);
            else if(map.Remove(p.Id)&&map.Count==0) sockets.Remove(face);
        }
    }

    // Consumers must finish the edit batch before reading any snapshot.
    public bool Pending => dirty.Count!=0;
    public int Flush()
    {
        if(!Pending)return 0;
        int count=0;
        var rebuilt=new SortedSet<string>(StringComparer.Ordinal);
        void IncludeCoOwners(string id)
        {
            if(owners.TryGetValue(id,out var roots))
                foreach(var other in roots)
                    if(!rebuilt.Contains(other)) Invalidate(other);
        }
        while(dirty.Count>0)
        {
            var root=dirty.Min!;
            dirty.Remove(root);
            if(!rebuilt.Add(root)) continue;
            if(dependencies.Remove(root,out var prior))
                foreach(var id in prior)
                    {
                    IncludeCoOwners(id);
                    if(owners[id].Remove(root)&&owners[id].Count==0) owners.Remove(id);
                }
            if(!parts.TryGetValue(root,out var head)||defs[head.Key].Type!=Kind.Head) continue;
            var tracked=dependencies[root]=new();
            var g=Walk(head,tracked);
            foreach(var id in tracked)
            {
                IncludeCoOwners(id);
                if(!owners.TryGetValue(id,out var roots))owners[id]=roots=new();
                roots.Add(root);
            }
            graphs[root]=g;
            count++;
        }
        if(count==0)return 0;
        foreach(var group in rebuilt.Where(graphs.ContainsKey).SelectMany(r=>graphs[r].Active.Select(id=>(r,id)))
            .GroupBy(x=>x.id).Where(g=>g.Count()>1).OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            foreach(var (root,id) in group)
            {
                var g=graphs[root];
                var edge=g.Edges.First(e=>e.To==id);
                graphs[root]=g with {Safe=false,Issues=g.Issues.Add(new(id,edge.Input,"shared ownership",group.First(x=>x.r!=root).r))};
            }
        }
        foreach(var root in rebuilt)
            if(graphs.TryGetValue(root,out var g)&&g.Issues.Length>1)
                graphs[root]=g with {Issues=[..g.Issues.OrderBy(i=>i.Part,StringComparer.Ordinal)
                    .ThenBy(i=>i.Port,StringComparer.Ordinal).ThenBy(i=>i.Other,StringComparer.Ordinal)]};
        return count;
    }

    WeaponGraph Walk(PlacedPart head,HashSet<string> tracked)
    {
        var active=new HashSet<string>();
        var edges=new List<Edge>();
        var issues=new List<Issue>();
        var main=new List<string>();
        var branches=new List<List<string>>();
        var feeds=new Dictionary<string,List<string>>();
        var supply=new Dictionary<string,Face>();
        var queue=new Queue<(PlacedPart part,List<string>? run)>();
        bool safe=true;

        bool Eligible(PlacedPart p,string port)
        {
            tracked.Add(p.Id);
            var d=defs[p.Key];
            foreach(var c in d.Cells)
            {
                var ids=occupied[(p.Grid,p.World(c))];
                if(ids.Count<=1)continue;
                tracked.UnionWith(ids);
                issues.Add(new(p.Id,port,"overlap",ids.Where(id=>id!=p.Id).Min(StringComparer.Ordinal)));
                safe=false;
                return false;
            }
            if(!p.Functional||d.GaugeClass is int gauge&&gauge!=head.Gauge)
            {
                issues.Add(new(p.Id,port,p.Functional?"wrong class":"offline"));
                return false;
            }
            if(active.Add(p.Id))return true;
            issues.Add(new(p.Id,port,"cycle or repeated claim"));
            safe=false;
            return false;
        }

        if(Eligible(head,defs[head.Key].Ports.Single(p=>p.Role==Role.MainOut).Id))queue.Enqueue((head,null));
        else safe=false;
        while(queue.TryDequeue(out var item))
        {
            var (p,run)=item;
            var d=defs[p.Key];
            if(d.Type==Kind.Loader) feeds[p.Id]=new();
            foreach(var a in d.Ports.Select(p.WorldPort).OrderBy(q=>q.Id,StringComparer.Ordinal))
            {
                if(a.Role==Role.Supply) supply.Add(p.Id,new(p.Grid,a.Cell,a.Normal));
                if(!a.Output)continue;
                var target=a.Cell+a.Normal;
                if(!occupied.TryGetValue((p.Grid,target),out var hits))continue;
                tracked.UnionWith(hits);
                var id=hits.Min(StringComparer.Ordinal)!;
                if(hits.Count>1)
                {
                    foreach(var duplicate in hits.Order(StringComparer.Ordinal)) issues.Add(new(p.Id,a.Id,"duplicate claim",duplicate));
                    safe=false;
                    continue;
                }
                if(!sockets.TryGetValue(new(p.Grid,target,-a.Normal),out var inputs)||
                    !inputs.TryGetValue(id,out var b)||!a.Accepts(b))
                {
                    issues.Add(new(p.Id,a.Id,"misaligned or incompatible",id));
                    continue;
                }
                var next=parts[id];
                if(!Eligible(next,b.Id))continue;
                edges.Add(new(p.Id,a.Id,id,b.Id));
                List<string>? branch=null;
                switch(a.Role)
                {
                    case Role.MainOut: main.Add(id); break;
                    case Role.BranchStart: branch=[id]; branches.Add(branch); break;
                    case Role.BranchContinue: branch=run!; branch.Add(id); break;
                    case Role.FeedOut: feeds[p.Id].Add(id); break;
                }
                queue.Enqueue((next,branch));
            }
        }
        IEnumerable<string> Of(Kind type)=>active.Where(id=>defs[parts[id].Key].Type==type).Order(StringComparer.Ordinal);
        return new(head.Id,head.Gauge,safe,[..active.Order(StringComparer.Ordinal)],[..edges],[..main],
            [..branches.Select(b=>b.ToImmutableArray())],feeds.ToImmutableDictionary(x=>x.Key,x=>x.Value.Order(StringComparer.Ordinal).ToImmutableArray()),
            [..Of(Kind.Cooler)],[..Of(Kind.Upgrade)],supply.ToImmutableDictionary(),
            [..issues]);
    }
}

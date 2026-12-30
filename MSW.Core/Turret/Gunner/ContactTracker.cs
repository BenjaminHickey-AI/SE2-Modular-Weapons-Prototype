using System.Numerics;

namespace MSW.Turrets;

public readonly record struct Bracket(OpticalContact Grid,ScreenBox Box,float Score,float Fade,float Scan,bool Leaving);

public sealed class ContactTracker
{
    private readonly Bracket[] active=new Bracket[3],scratch=new Bracket[3];
    public void Reset() => Array.Clear(active);

    public ReadOnlySpan<Bracket> Update(ReadOnlySpan<OpticalContact> visible,Viewport view,Vector2 pip,float dt,bool reduced)
    {
        Span<Bracket> next=scratch;
        next.Clear();
        foreach(ref readonly var grid in visible)
        {
            if(grid.Name==null || !view.Bounds(grid,out var box)) continue;
            int old=-1;
            for(int i=0;i<3;i++) if(active[i].Grid.Id==grid.Id && active[i].Grid.Name!=null) old=i;
            var prior=old>=0 ? active[old] : default;
            float score=box.Distance(pip)/view.Width;
            bool leaving=score>(old>=0 ? .13f : .1f);
            if(leaving && (old<0 || reduced)) continue;
            float fade=reduced ? 1 : Math.Clamp(prior.Fade+dt/(leaving ? -.14f : .19f),0,1);
            if(leaving && fade<=0) continue;
            var entry=new Bracket(grid,box,score-(old==0 ? .006f : 0),fade,prior.Scan,leaving);
            for(int i=0;i<3;i++)
            {
                var b=next[i];
                if(b.Grid.Name!=null && (entry.Score,entry.Grid.Range,entry.Grid.Id).CompareTo((b.Score,b.Grid.Range,b.Grid.Id))>=0) continue;
                next[i]=entry;
                entry=b;
                if(entry.Grid.Name==null) break;
            }
        }
        if(next[0].Grid.Name!=null && !next[0].Leaving)
            next[0]=next[0] with { Scan=reduced ? 1 : Math.Min(1,next[0].Scan+dt/.21f) };
        next.CopyTo(active);
        return active;
    }
}

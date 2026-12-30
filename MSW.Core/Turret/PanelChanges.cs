namespace MSW.Turrets;

// One binding per inspector selection. Only the simulation side advances Accepted.
// New input can arrive while the previous draft is being validated.
public sealed class PanelBinding(long id,PanelSettings initial)
{
    public long Id { get; }=id;
    public volatile PanelSettings Accepted=initial;
    public volatile string Message="";
}

public sealed record PanelChange(PanelBinding Binding,string Action,PanelSettings Settings,FireMode? Mode,long Time)
{
    public bool Matches(long id,PanelSettings live,long now)=>
        InspectorSelection.Accept(Binding.Id,id,Binding.Accepted,live,now-Time);
}

public sealed class PanelChanges
{
    private readonly List<PanelChange> pending=new();
    public void Queue(PanelChange next)
    {
        lock(pending)
        {
            for(int i=pending.Count-1;i>=0;i--)
            {
                var old=pending[i];
                if(old.Binding!=next.Binding)continue;
                pending[i]=next with {
                    Mode=next.Mode??old.Mode,
                    Action=next.Action=="apply"?old.Action:next.Action
                };
                return;
            }
            pending.Add(next);
        }
    }
    public PanelChange[] Take()
    {
        lock(pending)
        {
            if(pending.Count==0)return [];
            var batch=pending.ToArray();
            pending.Clear();
            return batch;
        }
    }
}

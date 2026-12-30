namespace MSW.Turrets;

// One local demonstration. A stopped lease cannot be renewed or replayed.
public readonly record struct TriggerLease(long Until,long Deadline=0)
{
    public bool Demo=>Deadline!=0;
    public static TriggerLease Start(long now)=>new(now+250,now+30000);
    public bool Live(long now)=>now<Until && (!Demo || now<Deadline);
    public TriggerLease Renew(long now)=>Live(now) && Until-now<175 ? this with {Until=now+250} : this;
    public bool Allowed(long now,bool ready,bool locked)=>Live(now) && (!Demo || ready && !locked);
    public bool Finished(bool firing,bool locked)=>Demo && (!firing || locked);
}

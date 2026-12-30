namespace MSW.Turrets;

// One dispatcher callback at a time. A producer can finish measuring after
// an input exit, so pair each frame with the generation sampled before Read.
public sealed class HudFrames<T> where T:struct
{
    private readonly object gate=new();
    private long generation;
    private T? latest;
    private bool pending,detach,displayed;

    public long Generation { get { lock(gate)return generation; } }

    public bool Publish(long ticket,T value)
    {
        lock(gate)
        {
            if(ticket!=generation)return false;
            latest=value;
            return Schedule();
        }
    }

    public bool Clear(bool remove=false)
    {
        lock(gate)
        {
            generation++;
            detach|=remove && displayed;
            if(!latest.HasValue && !detach)return false;
            latest=null;
            return Schedule();
        }
    }

    private bool Schedule()
    {
        if(pending)return false;
        pending=true;
        return true;
    }

    public T? Take(out bool remove)
    {
        lock(gate)
        {
            pending=false;
            remove=detach;
            detach=false;
            displayed=latest.HasValue || (displayed && !remove);
            return latest;
        }
    }
}

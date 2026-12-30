namespace MSW.Turrets;

// A secondary waits until the following server tick even if the current tick has room.
public sealed class BlastQueue<T>
{
    private readonly HashSet<long> queued=new();
    private readonly Queue<(long Id,T Value)> pending=new();
    public int Count=>pending.Count;
    public bool Add(long id,T value)
    {
        if(!queued.Add(id))return false;
        pending.Enqueue((id,value));
        return true;
    }
    public void Drain(int limit,Action<long,T> detonate)
    {
        int count=Math.Min(limit,pending.Count);
        while(count-->0)
        {
            var next=pending.Dequeue();
            try { detonate(next.Id,next.Value); }
            finally { queued.Remove(next.Id); }
        }
    }
    public void Clear(){queued.Clear();pending.Clear();}
}

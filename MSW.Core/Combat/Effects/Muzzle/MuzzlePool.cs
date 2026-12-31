namespace MSW.Turrets;

// Per scene, one consumer. Keep admission independent from the projectile
// schedule. Slots remain stable while smoke outlives the flash.
public sealed class MuzzlePool
{
    public const int MaxParticles=96, Capacity=24, MaxLights=4, StartsPerFrame=6;
    public const double Range=650, MergeSeconds=.043;
    private readonly MuzzleShot[] shots=new MuzzleShot[Capacity];
    private readonly (long Source,long Shot,int Owner,double Time)[] recent=new (long,long,int,double)[VisualLimits.Pending];
    private int cursor,starts;
    public int Count {get;private set;}
    public ref readonly MuzzleShot this[int i]=>ref shots[i];
    // Preserve room for a sight burst when several distant batteries are active.
    public static bool CanStart(int particles,int priority)=>particles<MaxParticles-
        (priority==0 ? 0 : priority==1 ? MuzzleShot.FirstSpark : MuzzleShot.FirstSpark+MuzzleShot.Parts);

    public void BeginFrame()=>starts=0;

    // A non-negative result transfers this slot. The client releases any
    // previous handles at the same index before creating its replacement.
    public int Admit(in CombatCue cue,int owner,double now,double distance,bool sight,bool air)
    {
        if(cue.Kind!=CueKind.Muzzle || owner<=0 || cue.Source==0 || cue.Shot<=0 || cue.Size<=0 ||
           !double.IsFinite(cue.Time+now+cue.Size+cue.Position.Length+cue.Velocity.Length) ||
           !(cue.Direction.Length is >.999 and <1.001) || !(distance>=0 && distance<=Range) ||
           now-cue.Time>=Math.Min(VisualLimits.Stale,MuzzleProfile.For(cue.Size).Flame) ||
           cue.Time-now>.1 || starts>=StartsPerFrame)return -1;
        int last=-1;
        for(int i=0;i<recent.Length;i++)
            if(recent[i].Source==cue.Source){last=i;break;}
        bool repeated=false;
        if(last>=0)
        {
            var prev=recent[last];
            if(cue.Shot<=prev.Shot || cue.Time-prev.Time<MergeSeconds)return -1;
            repeated=cue.Time-prev.Time<.32;
        }
        int rank=MuzzleShot.Rank(distance,sight);
        int empty=-1,tail=-1,replace=-1,flames=0;
        for(int i=0;i<shots.Length;i++)
        {
            ref readonly var active=ref shots[i];
            if(active.Owner==0){if(empty<0)empty=i;continue;}
            if(now-active.Cue.Time>=active.Profile.Tail)
            {
                if(tail<0 || active.Cue.Time<shots[tail].Cue.Time)tail=i;
                continue;
            }
            flames++;
            if(active.Priority>rank && (replace<0 || active.Priority>shots[replace].Priority))
                replace=i;
        }
        int slot=flames>=VisualLimits.Flashes ? replace : empty>=0 ? empty : tail;
        if(slot<0)return -1;
        if(shots[slot].Owner==0)Count++;
        shots[slot]=MuzzleShot.Create(cue,owner,rank,air,repeated);
        if(last<0){last=cursor;cursor=(cursor+1)%recent.Length;}
        recent[last]=(cue.Source,cue.Shot,owner,cue.Time);
        starts++;
        return slot;
    }

    public bool Expired(int i,double now,double distance)
    {
        ref readonly var shot=ref shots[i];
        return shot.Owner==0 || !(distance<=Range) || !double.IsFinite(now) ||
            now<shot.Cue.Time-.1 || now-shot.Cue.Time>=MuzzlePulse.End(shot);
    }

    public void Release(int i)
    {
        if(shots[i].Owner!=0){shots[i]=default;Count--;}
    }
    public void Forget(int owner)
    {
        for(int i=0;i<recent.Length;i++)if(recent[i].Owner==owner)recent[i]=default;
        for(int i=0;i<shots.Length;i++)if(shots[i].Owner==owner)Release(i);
    }
    public void Clear()
    {
        Array.Clear(shots);Array.Clear(recent);
        Count=cursor=starts=0;
    }
}

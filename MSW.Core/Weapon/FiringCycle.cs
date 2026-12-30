using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using System.Text.Json.Serialization;

namespace MSW.Turrets;

public enum RoundKind { AP, HE, Tracer }
public enum FireMode { Burst, Sustained }
public enum Recovery { Ready, Cooling, FullReload, OneShot }
public readonly record struct ShotEvent(long Number,double Time,int Loader,RoundKind Type,int Units);

// Only the loader's native save owns these balances. Never restore them from
// the timing checkpoint: older versions counted cargo as ready ammunition.
public sealed class MagazineBalance
{
    private readonly int[] amounts=new int[3];
    public int this[RoundKind type]=>amounts[(int)type];
    public void Restore(RoundKind type,int units)
    {
        if(units<0)throw new ArgumentOutOfRangeException(nameof(units));
        amounts[(int)type]=units;
    }
    // A partial balance also locks the feed. Old saves may contain more than
    // one kind. Drain the last active kind first, then expose the next balance.
    public RoundKind? Locked(RoundKind current)
    {
        if(this[current]>0)return current;
        for(int i=0;i<amounts.Length;i++)if(amounts[i]>0)return (RoundKind)i;
        return null;
    }

    public RoundKind? Choose(RoundKind current,ReadOnlySpan<int> cargo)
    {
        if(Locked(current) is {} type)return type;
        for(int i=0;i<amounts.Length;i++)if(cargo[i]>0)return (RoundKind)i;
        return null;
    }

    internal void Change(RoundKind type,int delta)=>Restore(type,checked(this[type]+delta));
}

public sealed class Feed
{
    private LoaderState state;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public LoaderState State { get=>state; set=>state=value; }
    [JsonIgnore] public LoaderProfile Profile { get; private set; } = LoaderProfile.Standard;
    internal bool Present(int cost)=>Prepared>=cost && Profile.Behavior.CanPresent(in state);
    internal void Advance(double dt)=>Profile.Behavior.Advance(ref state,dt);
    public void Configure(LoaderProfile profile)
    {
        if (!(profile.RateWeight>0 && profile.SecondsPerUnit>0 &&
            double.IsFinite(profile.RateWeight+profile.SecondsPerUnit)) || profile.Behavior==null)
            throw new ArgumentOutOfRangeException(nameof(profile));
        Profile=profile;
    }

    public RoundKind Type { get; set; }
    public double Work { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public MagazineBalance Loaded { get; private set; }=new();
    [System.Text.Json.Serialization.JsonIgnore] public int Prepared { get; private set; }
    [System.Text.Json.Serialization.JsonIgnore] public int Capacity { get; private set; }
    [System.Text.Json.Serialization.JsonIgnore] public int Stock { get; private set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool Incoming { get; set; }
    private Func<int,int>? withdraw;
    public double Multiplier => Type switch {RoundKind.AP=>2,RoundKind.HE=>1.5,_=>1};
    public double ReloadRpm(int units)=>60/Seconds(units);
    public double Seconds(int units)=>units*Profile.SecondsPerUnit/Multiplier;
    public int Room=>Capacity-Prepared;
    public bool CanLoad=>Room>0 && (Stock>0 || Incoming);

    public void Select(RoundKind type)
    {
        if(type==Type)return;
        Type=type;
        Prepared=Stock=0;
        Work=0;
        Incoming=false;
    }

    // Capacity limits this snapshot. A later sync exposes retained units again
    // as space opens. Changing that behavior requires the D2 owner decision.
    public void Sync(int magazines,int units,MagazineBalance balance,Func<int,int> take)
    {
        SyncUnits(checked(magazines*AmmoBalance.MagazineUnits),units,balance,take);
    }
    public void SyncUnits(int capacity,int units,MagazineBalance balance,Func<int,int> take)
    {
        if(capacity<0)throw new ArgumentOutOfRangeException(nameof(capacity));
        Capacity=capacity;
        Loaded=balance;
        withdraw=take;
        Stock=units;
        Prepared=Math.Min(Loaded[Type],Capacity);
    }

    public void Load(double dt)
    {
        int room=Math.Min(Room,Stock);
        if(room<=0 || withdraw==null)return;
        double total=Work+dt*Multiplier/Profile.SecondsPerUnit;
        int n=(int)Math.Min(room,Math.Floor(total+1e-9));
        Work=n==room ? 0 : Math.Max(0,total-n);
        if(n==0)return;
        int moved=withdraw(n);
        if(moved<0 || moved>n)throw new InvalidOperationException("Invalid inventory withdrawal");
        Loaded.Change(Type,moved);
        Prepared+=moved;
        Stock=moved==n ? Stock-moved : 0; // Re-read stale cargo on the next poll.
    }
    internal void Debit(int units)
    {
        Loaded.Change(Type,-units);
        Prepared-=units;
        Profile.Behavior.Fired(ref state);
    }
}

public readonly record struct Rates(double Mechanical,double Thermal,double Feeding,double Effective)
{
    public const int MaxLoaders=64;
    public const double BaseCapacity=2000;
    public const double FeedAt100=120;
    public static double Scale(int count)=>WeightedScale(count);
    private static double WeightedScale(double count)
    {
        count=Math.Clamp(count,0,MaxLoaders);
        return count<=8 ? count : 8+8*Math.Log(count/8d);
    }
    public static Rates For(int gauge,double thermal,int loaders)
    {
        return Weighted(gauge,thermal,loaders);
    }
    public static Rates Weighted(int gauge,double thermal,double loaders)
    {
        double scale=WeightedScale(loaders);
        double ratio=100d/gauge;
        double feeding=FeedAt100*ratio*scale;
        return new(3000d/gauge*scale,thermal,feeding,scale);
    }
    public double Active(FireMode mode)=>mode==FireMode.Burst ? Mechanical : Math.Min(Mechanical,Thermal);
}

public sealed class FiringCycle
{
    private static readonly AmmoBalance Balance=new();
    public FireMode Mode { get; set; }
    public Recovery State { get; set; }
    public int Cursor { get; set; }
    public long Shots { get; set; }
    public double Elapsed { get; set; }=60;
    public double Delay { get; set; }
    public bool ThermalDelay { get; set; }
    public long LastTracerShot { get; set; }
    [JsonIgnore] public bool Waiting { get; private set; }
    [JsonInclude] public bool Firing { get; private set; }
    public const double ReloadDelay=2;
    [JsonInclude] public double ReloadHold { get; private set; }

    private void StopFiring()
    {
        if(Firing)ReloadHold=ReloadDelay;
        Firing=false;
    }

    private double ReloadTime(double dt)
    {
        double held=Math.Min(dt,ReloadHold);
        ReloadHold-=held;
        if(ReloadHold<1e-9)ReloadHold=0;
        return dt-held;
    }
    public Rates Nominal { get; private set; }
    [JsonIgnore] public Rates Available { get; private set; }
    public int Cost { get; private set; }
    public string Limit => State==Recovery.Cooling ? "Overheated" : State!=Recovery.Ready ? State.ToString() :
        Available.Mechanical==0 ? "No feed" : Mode==FireMode.Sustained && Available.Thermal<Available.Mechanical ?
        "Thermal" : "Mechanical";

    // One availability snapshot per tick, shared by cadence and cursor selection.
    private ulong Measure(IReadOnlyList<Feed> feeds,int count,Func<int,bool> available,int gauge,double thermal)
    {
        ulong mask=0;
        double weight=0;
        for(int i=0;i<count;i++)
            if(feeds[i].Present(Cost) && available(i))
            {
                mask|=1UL<<i;
                weight+=feeds[i].Profile.RateWeight;
            }
        Available=Rates.Weighted(gauge,thermal,weight);
        return mask;
    }

    // Include scheduled shot intervals. Never infer delivered power from this request.
    public bool NeedsControl(bool held,int gauge,double heat,double capacity,IReadOnlyList<Feed> feeds,Func<int,bool> available)
    {
        if(!held || State!=Recovery.Ready || heat>=capacity)return false;
        int cost=Balance.Cost(gauge);
        for(int i=0;i<Math.Min(feeds.Count,Rates.MaxLoaders);i++)
            if(feeds[i].Present(cost) && available(i))return true;
        return false;
    }

    // The caller advances heat once before this step and supplies deterministic physical order.
    public ShotEvent? Step(double now,double dt,bool held,int gauge,double capacity,WeaponHeat heat,
        double thermal, IReadOnlyList<Feed> feeds,Func<int,bool> available,bool authorized=true,bool burstDemo=false)
    {
        var mode=burstDemo ? FireMode.Burst : Mode;
        int count=Math.Min(feeds.Count,Rates.MaxLoaders);
        Waiting=false;
        double weight=0;
        for(int i=0;i<count;i++)weight+=feeds[i].Profile.RateWeight;
        Nominal=Rates.Weighted(gauge,thermal,weight);
        Cost=Balance.Cost(gauge);
        heat.CheckCapacity(capacity);
        if(held && !authorized)
        {
            StopFiring();
            ReloadTime(dt);
            Measure(feeds,count,available,gauge,thermal);
            return null;
        }
        for(int i=0;i<count;i++)feeds[i].Advance(dt);
        Elapsed=Math.Min(60,Elapsed+dt);
        bool ready=false,loading=false;
        for(int i=0;i<count;i++)ready|=feeds[i].Prepared>=Cost;
        if(held && !ready && State==Recovery.Ready)Dry(mode);
        if(heat.Overheated && State!=Recovery.FullReload)State=Recovery.Cooling;
        bool refill=!held || State!=Recovery.Ready;
        if(refill)StopFiring();
        double reloadTime=ReloadTime(dt);
        ready=false;
        for(int i=0;i<count;i++)
        {
            if(reloadTime>0 && (refill || feeds[i].Profile.Behavior.LoadsWhileFiring))feeds[i].Load(reloadTime);
            ready|=feeds[i].Prepared>=Cost;
            loading|=feeds[i].CanLoad;
        }
        if(State==Recovery.Cooling && heat.Heat==0 ||
           State==Recovery.FullReload && heat.Heat==0 && !loading && ready ||
           State==Recovery.OneShot && ready)State=Recovery.Ready;
        if(held && !ready && State==Recovery.Ready)Dry(mode);
        ulong usable=Measure(feeds,count,available,gauge,thermal);
        bool present=usable!=0;
        bool continuous=Firing;
        Waiting=held && ready && !present && State==Recovery.Ready;
        if(!held || !present || State!=Recovery.Ready)
        {
            if(Firing)
            {
                StopFiring();
                ReloadTime(dt);
            }
            return null;
        }
        Firing=true;
        // Cold pumps release demand immediately. A fully dissipated shot has
        // already paid the thermal interval even if the cold reading is passive.
        double interval=60/(heat.Heat==0 ? Available.Mechanical : Available.Active(mode));
        if(ThermalDelay && heat.Heat>0)interval=Math.Max(interval,60/thermal);
        double due=Math.Max(Delay,interval);
        if(Elapsed+1e-9<due)return null;
        for(int n=0;n<count;n++)
        {
            int i=(Cursor+n)%count;
            var feed=feeds[i];
            if((usable & (1UL<<i))==0)continue;
            feed.Debit(Cost);
            Cursor=(i+1)%count;
            ThermalDelay=mode==FireMode.Sustained;
            Delay=60/Available.Mechanical;
            if(!feed.Present(Cost))
            {
                double remainingWeight=0;
                for(int j=0;j<count;j++)
                    if(j!=i && (usable & (1UL<<j))!=0)remainingWeight+=feeds[j].Profile.RateWeight;
                Available=Rates.Weighted(gauge,thermal,remainingWeight);
            }
            // Preserve sub-tick phase only under continuous fire. Never bank whole shots.
            Elapsed=continuous && dt<due ? Math.Clamp(Elapsed-due,0,dt) : 0;
            heat.Pulse(gauge);
            heat.CheckCapacity(capacity);
            Shots++;
            if(feed.Type==RoundKind.Tracer)LastTracerShot=Shots;
            bool remaining=false;
            for(int j=0;j<count;j++)remaining|=feeds[j].Prepared>=Cost;
            if(!remaining)Dry(mode);
            else if(heat.Overheated)State=Recovery.Cooling;
            if(State!=Recovery.Ready)StopFiring();
            return new(Shots,now,i,feed.Type,Cost);
        }
        StopFiring();
        return null;
    }
    private void Dry(FireMode mode)=>State=mode==FireMode.Burst ? Recovery.FullReload : Recovery.OneShot;
}


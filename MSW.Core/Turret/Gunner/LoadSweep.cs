namespace MSW.Turrets;

// Travel follows the current round's prepared units plus fractional work.
// Only the brief latch highlight uses elapsed simulation time.
public struct LoadSweep
{
    private ulong members;
    private RoundKind? kind;
    private int gauge;
    private long observed;
    private double latchedUntil;

    public static int Completions(int before,int moved,int cost) =>
        cost>0 && before>=0 && moved>0 ? (int)(((long)before%cost+moved)/cost) : 0;

    public (float Phase,bool Latched) Sample(in LoaderRow row,int currentGauge,double now,bool reduced)
    {
        if(reduced || members!=row.Members || kind!=row.Kind || gauge!=currentGauge ||
           row.Completed<observed)
        {
            this=new LoadSweep { members=row.Members,kind=row.Kind,gauge=currentGauge,observed=row.Completed };
        }
        if(row.Completed>observed)
        {
            latchedUntil=now+.12;
            observed=row.Completed;
        }
        return reduced ? (-1,false) : (row.LoadPhase,now<latchedUntil);
    }
}

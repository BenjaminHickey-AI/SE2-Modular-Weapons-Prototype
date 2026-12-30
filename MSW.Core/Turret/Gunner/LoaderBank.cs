namespace MSW.Turrets;

public enum LoaderAction { Ready, Feeding, Refilling, Empty, NoSupply, Disabled, Mixed }
public readonly record struct LoaderRow(int Id,RoundKind? Kind,LoaderAction Action,int Count,
    int Units,int Capacity,int Shots,int Maximum,double Progress,long Shot,double Fired,bool Starved,long Completed=0,ulong Members=0,float LoadPhase=-1)
{
    public static LoaderRow Read(int id,Feed feed,int cost,bool online,bool feeding,bool loading,
        long shot,double fired,long completed=0)
    {
        int shots=online ? feed.Prepared/cost : 0;
        bool starved=feed.Room>0 && feed.Stock==0 && !feed.Incoming;
        var action=!online || feed.Capacity==0 ? LoaderAction.Disabled :
            feeding ? LoaderAction.Feeding : loading ? LoaderAction.Refilling :
            shots>0 ? LoaderAction.Ready : starved ? LoaderAction.NoSupply : LoaderAction.Empty;
        return new(id,feed.Prepared+feed.Stock>0 ? feed.Type : null,action,1,
            feed.Prepared,feed.Capacity,shots,online ? feed.Capacity/cost : 0,
            feed.Prepared+(loading ? feed.Work : 0),shot,fired,starved,completed,1UL<<(id-1),
            online && loading && feed.Room>0 && feed.Stock>0
                ? (float)Math.Clamp(((feed.Prepared%cost)+feed.Work)/cost,0,1) : -1);
    }

    internal LoaderRow Merge(LoaderRow other) => this with
    {
        Id=Math.Min(Id,other.Id), Count=Count+other.Count, Units=Units+other.Units,Capacity=Capacity+other.Capacity,
        Shots=Shots+other.Shots,Maximum=Maximum+other.Maximum, Progress=Progress+other.Progress,
        Shot=Math.Max(Shot,other.Shot),Fired=other.Shot>Shot ? other.Fired : Fired,
        Starved=Starved || other.Starved, Completed=Completed+other.Completed, Members=Members|other.Members,
        // A shared lane follows the most advanced active round, never
        // pooling partial units across different physical loaders.
        LoadPhase=Math.Max(LoadPhase,other.LoadPhase),
        Action=Action==other.Action ? Action : LoaderAction.Mixed
    };
}

public readonly record struct LoaderBank(int Count,int Shots,int Maximum,int RowCount,LoaderAction State,
    LoaderRow A,LoaderRow B,LoaderRow C,LoaderRow D,LoaderRow E,LoaderRow F,LoaderRow G,LoaderRow H)
{
    public const int Limit=8;
    public long Layout { get; init; }
    public bool Grouped => Count>Limit;
    public LoaderRow this[int i] => i switch
    {
        0=>A,1=>B,2=>C,3=>D,4=>E,5=>F,6=>G,7=>H,_=>throw new ArgumentOutOfRangeException(nameof(i))
    };

    public static LoaderBank Collect(ReadOnlySpan<LoaderRow> rows)
    {
        if(rows.Length>Rates.MaxLoaders) throw new ArgumentOutOfRangeException(nameof(rows));
        Span<LoaderRow> groups=stackalloc LoaderRow[Limit];
        groups.Clear();
        int n=Math.Min(rows.Length,Limit),shots=0,max=0;
        bool firing=false,loading=false,waiting=false;
        foreach(ref readonly var r in rows)
        {
            shots+=r.Shots;
            max+=r.Maximum;
            firing|=r.Action==LoaderAction.Feeding;
            loading|=r.Action==LoaderAction.Refilling;
            waiting|=r.Action==LoaderAction.Empty;
        }
        if(rows.Length<=Limit) rows.CopyTo(groups);
        else Distribute(rows,groups);
        var state=firing ? LoaderAction.Feeding : loading ? LoaderAction.Refilling :
            shots>0 ? LoaderAction.Ready : max==0 ? LoaderAction.Disabled :
            waiting ? LoaderAction.Empty : LoaderAction.NoSupply;
        return new(rows.Length,shots,max,n,state,groups[0],groups[1],groups[2],groups[3],
            groups[4],groups[5],groups[6],groups[7]);
    }

    private static int Bucket(RoundKind? kind)=>kind.HasValue ? (int)kind.Value : 3;

    private static void Distribute(ReadOnlySpan<LoaderRow> rows,Span<LoaderRow> groups)
    {
        // Reserve one slot for each ammo type (including unselected). Give
        // remaining slots to the most crowded type, independent of activity.
        Span<int> sizes=stackalloc int[4];
        Span<int> slots=stackalloc int[4];
        Span<int> order=stackalloc int[Rates.MaxLoaders];
        sizes.Clear();
        slots.Clear();
        int used=0;
        for(int i=0;i<rows.Length;i++)
        {
            int k=Bucket(rows[i].Kind);
            if(sizes[k]++==0) { slots[k]=1; used++; }
            // Server input already follows physical loader order.
            int j=i;
            while(j>0 && rows[order[j-1]].Id>rows[i].Id) { order[j]=order[j-1]; j--; }
            order[j]=i;
        }
        for(;used<Limit;used++)
        {
            int best=-1;
            for(int k=0;k<sizes.Length;k++)
            {
                if(sizes[k]<=slots[k]) continue;
                if(best<0 || sizes[k]*slots[best]>sizes[best]*slots[k]) best=k;
            }
            slots[best]++;
        }

        // Build groups in first-loader order. Short groups come first, so
        // adding a single extra loader combines the last pair of that type.
        Span<int> index=stackalloc int[4],left=stackalloc int[4];
        left.Clear();
        int next=0;
        foreach(int i in order[..rows.Length])
        {
            ref readonly var row=ref rows[i];
            int k=Bucket(row.Kind);
            if(left[k]==0)
            {
                index[k]=next++;
                left[k]=sizes[k]/slots[k];
                sizes[k]-=left[k];
                slots[k]--;
                groups[index[k]]=row;
            }
            else groups[index[k]]=groups[index[k]].Merge(row);
            left[k]--;
        }
    }

    public static int Next(IReadOnlyList<Feed> feeds,int cursor,int cost,Func<int,bool> available)
    {
        int count=Math.Min(feeds.Count,Rates.MaxLoaders);
        for(int n=0;n<count;n++)
        {
            int i=(cursor+n)%count;
            if(feeds[i].Present(cost) && available(i)) return i;
        }
        return -1;
    }
}

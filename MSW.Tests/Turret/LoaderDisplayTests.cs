using MSW.Turrets;
using Xunit;

public class LoaderDisplayTests
{
    private static LoaderRow Loader(int id,RoundKind? kind)
    {
        var feed=new Feed { Type=kind??RoundKind.AP };
        if(kind.HasValue) feed.Loaded.Restore(kind.Value,23*id);
        feed.Sync(1,0,feed.Loaded,n=>n);
        return LoaderRow.Read(id,feed,25,true,false,false,0,0,id);
    }

    [Theory]
    [InlineData(0)] // one type
    [InlineData(1)] // one tracer
    [InlineData(2)] // even AP, HE, TR
    [InlineData(3)] // one of each minority and an empty loader
    [InlineData(4)] // all empty
    [InlineData(5)] // varied mixed banks
    public void AllBankSizesKeepEightStableRowsAndEveryLoader(int distribution)
    {
        var random=new Random(8387);
        for(int count=9;count<=64;count++)
        {
            var rows=Enumerable.Range(1,count).Select(id=>Loader(id,distribution switch
            {
                0=>RoundKind.AP,
                1=>id==1 ? RoundKind.Tracer : RoundKind.AP,
                2=>(RoundKind)(id%3),
                3=>id==1 ? null : id==2 ? RoundKind.Tracer : id==3 ? RoundKind.HE : RoundKind.AP,
                4=>null,
                _=>random.Next(4) is 3 ? null : (RoundKind)random.Next(3)
            })).ToArray();
            var bank=LoaderBank.Collect(rows);
            Assert.Equal(8,bank.RowCount);
            Assert.Equal(rows.Sum(r=>r.Shots),bank.Shots);
            Assert.Equal(rows.Sum(r=>r.Maximum),bank.Maximum);
            ulong seen=0;
            var busy=LoaderBank.Collect(rows.Select(r=>r with
            {
                Action=(LoaderAction)(r.Id%6),Shot=r.Id,Fired=r.Id
            }).ToArray());
            for(int i=0;i<8;i++)
            {
                var row=bank[i];
                Assert.True(row.Count>0);
                Assert.Equal(0UL,seen & row.Members);
                seen|=row.Members;
                Assert.Equal(row.Members,busy[i].Members);
                var members=rows.Where(r=>(r.Members & row.Members)!=0).ToArray();
                Assert.Equal(row.Count,members.Length);
                Assert.All(members,r=>Assert.Equal(row.Kind,r.Kind));
                Assert.Equal(members.Sum(r=>r.Shots),row.Shots);
                Assert.Equal(members.Sum(r=>r.Completed),row.Completed);
                Assert.Equal(members.Max(r=>r.Id),busy[i].Shot);
                if(distribution==0 && count==64) Assert.Equal(8,row.Count);
                if(distribution==1 && row.Kind==RoundKind.Tracer) Assert.Equal(1,row.Count);
            }
            Assert.Equal(count==64 ? ulong.MaxValue : (1UL<<count)-1,seen);
            Assert.Equal(bank,LoaderBank.Collect(rows.Reverse().ToArray()));
        }
    }

    [Theory]
    [InlineData(0,0,25,0)]
    [InlineData(0,24,25,0)]
    [InlineData(24,1,25,1)]
    [InlineData(25,1,25,0)]
    [InlineData(19,1,10,1)]
    [InlineData(4,11,5,3)]
    public void OnlyCompletedRoundsTrigger(int before,int moved,int cost,int expected) =>
        Assert.Equal(expected,LoadSweep.Completions(before,moved,cost));

    [Theory]
    [InlineData(RoundKind.Tracer,5)]
    [InlineData(RoundKind.AP,2.5)]
    [InlineData(RoundKind.HE,10d/3)]
    public void ArrowTravelsThroughoutOneRoundAndLatchesOnlyAtCompletion(RoundKind kind,double seconds)
    {
        var feed=new Feed {Type=kind};
        feed.Sync(1,100,feed.Loaded,n=>n);
        var sweep=new LoadSweep();
        for(int i=1;i<=100;i++)
        {
            feed.Load(seconds/100);
            var row=LoaderRow.Read(1,feed,25,true,false,true,0,0,feed.Prepared/25);
            double now=seconds*i/100;
            var state=sweep.Sample(row,100,now,false);
            Assert.Equal(i==100,state.Latched);
            Assert.InRange(Math.Abs(state.Phase-(i%100)/100f),0,.00001f);
            Assert.Equal(state,sweep.Sample(row,100,now,false));
        }
    }

    [Fact] public void LastRoundLatchesWithoutStartingAnotherSweep()
    {
        var feed=new Feed();
        feed.Sync(1,25,feed.Loaded,n=>n);
        var sweep=new LoadSweep();
        feed.Load(2.45);
        var moving=LoaderRow.Read(1,feed,25,true,false,true,0,0);
        Assert.InRange(sweep.Sample(moving,100,2.45,false).Phase,.97f,.99f);
        var stalled=LoaderRow.Read(1,feed,25,true,false,false,0,0);
        Assert.Equal((-1f,false),sweep.Sample(stalled,100,3,false));
        feed.Load(.05);
        var full=LoaderRow.Read(1,feed,25,true,false,true,0,0,1);
        Assert.Equal((-1f,true),sweep.Sample(full,100,3.05,false));
        Assert.Equal((-1f,false),sweep.Sample(full,100,3.18,false));
    }

    [Fact] public void GroupShowsMostAdvancedActiveRoundAndNeverInventsACompletion()
    {
        var rows=Enumerable.Range(1,9).Select(i=>Loader(i,RoundKind.AP)).ToArray();
        rows[7]=rows[7] with {LoadPhase=.72f};
        rows[8]=rows[8] with {LoadPhase=.55f};
        var pair=LoaderBank.Collect(rows).H;
        var sweep=new LoadSweep();
        Assert.Equal((.72f,false),sweep.Sample(pair,100,1,false));
        Assert.Equal((.72f,false),sweep.Sample(pair,100,3,false));
        Assert.Equal((.72f,true),sweep.Sample(pair with {Completed=19},100,3.1,false));
        Assert.Equal((.72f,false),sweep.Sample(pair with {Completed=20},50,3.11,false));
        Assert.Equal((-1f,false),sweep.Sample(pair,50,4,true));
    }
}

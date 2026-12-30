using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    private sealed partial class Simulation
    {
        private void PublishGunner(Piece piece,Bank bank,double now,int gauge,bool enabled,bool held,
            double length,FireControl controls)
        {
            var cycle=piece.Data.Cycle;
            var next=enabled ? LoaderBank.Next(bank.Feeds,cycle.Cursor,cycle.Cost,bank.Available) : -1;
            int count=Math.Min(bank.Feeds.Length,Rates.MaxLoaders);
            Span<LoaderRow> rows=stackalloc LoaderRow[count];
            var shot=piece.Committed;
            for(int i=0;i<count;i++)
            {
                var source=bank.Supplies[i];
                var feed=source.Feed;
                bool contributed=source==piece.Contributor;
                bool advancing=source.LoadedUnits!=source.ObservedUnits || feed.Work>source.ObservedWork;
                if(source.LoadedUnits!=source.ObservedUnits)
                    source.CompletedLoads+=LoadSweep.Completions(source.BeforeLoad,source.LastMoved,cycle.Cost);
                source.ObservedWork=feed.Work;
                source.ObservedUnits=source.LoadedUnits;
                bool loading=cycle.ReloadHold==0 && advancing && !(held && piece.Permit!=FirePermit.Clear);
                rows[i]=LoaderRow.Read(i+1,feed,cycle.Cost,bank.Available(i),cycle.Firing && i==next,
                    loading,contributed ? shot.Number : 0,contributed ? shot.Time : 0,source.CompletedLoads);
            }
            var summary=LoaderBank.Collect(rows) with { Layout=bank.Layout };
            string? warning=!enabled ? "DISABLED" : piece.Permit==FirePermit.Obstructed ? "OBSTRUCTED" :
                piece.Permit!=FirePermit.Clear ? "FIRE CHECK UNAVAILABLE" :
                piece.Heat.Overheated ? "OVERHEATED" :
                cycle.ReloadHold>0 && summary.Shots==0 ? "RELOAD DELAY" :
                cycle.State==Recovery.FullReload && summary.State!=LoaderAction.NoSupply ? "FULL RELOAD" :
                summary.Shots==0 ? (summary.State==LoaderAction.Refilling ? "RELOADING" : "NO READY SHOT") :
                cycle.Waiting ? "WAITING FOR FEED" : null;
            var aim=Accuracy.Evaluate(length,piece.Heat.Heat,bank.Capacity,controls,piece.Tracer,now);
            Link.Hud.Publish(piece.At,new(now,gauge,shot,aim,new(piece.Heat.Heat,bank.Capacity),
                new(piece.Data.Recoil.Stored,bank.Recoil.Buffer.Capacity,piece.Overflow>0 && now-shot.Time<.24),
                cycle.Mode,cycle.State,next>=0 ? bank.Feeds[next].Type : null,summary,warning,ballistics.At(gauge).Range,
                piece.Heat.Overheated,piece.Heat.CoolingHold,cycle.ReloadHold));
        }
    }
}

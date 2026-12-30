using MSW.Turrets;
namespace ModularShipWeapons.Game;

internal readonly record struct AmmoReading(double Time,int Gauge,ShotEvent Committed,Accuracy Aim,Gauge Heat,Gauge Recoil,
    FireMode Mode,Recovery Recovery,RoundKind? Next,LoaderBank Bank,string? Warning,double Range,bool Overheated,double CoolingHold,double ReloadHold)
{
    internal bool Valid => Range>0;
}

internal static partial class WeaponServer
{
    // One local operator. A short lease bounds work on input loss. Read and
    // write whole values under a lock, avoiding a dictionary node per tick.
    private sealed class GunnerChannel
    {
        private Location? requested;
        private long until,session;
        private AmmoReading value;

        internal AmmoReading Read(Location at,long ticket)
        {
            lock(this)
            {
                long now=Environment.TickCount64;
                if(requested!=at || now>until || session!=ticket) value=default;
                session=ticket;
                requested=at;
                until=now+250;
                return value;
            }
        }

        internal bool Watching(Location at)
        {
            lock(this) return requested==at && Environment.TickCount64<=until;
        }

        internal void Publish(Location at,in AmmoReading sample)
        {
            lock(this) if(requested==at) value=sample;
        }

        internal void Forget(Location at)
        {
            lock(this) if(requested==at) { requested=null; value=default; }
        }
    }
}

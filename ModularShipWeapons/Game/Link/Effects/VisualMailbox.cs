using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    // Owned by one server session. A stalled consumer loses old cosmetics.
    private sealed class VisualMailbox
    {
        private readonly Dictionary<Location,ThermalSample> samples=new();
        private readonly CueBuffer events=new();
        internal void Publish(Location at,in ThermalSample sample){lock(samples)samples[at]=sample;}
        internal void Remove(Location at){lock(samples)samples.Remove(at);}
        internal bool Read(Location at,out ThermalSample sample){lock(samples)return samples.TryGetValue(at,out sample);}
        internal void Push(in CombatCue cue){lock(events)events.Push(cue with {Published=Environment.TickCount64});}
        internal int Take(Span<CombatCue> target){lock(events)return events.Take(target);}
        internal void Clear(){lock(events)events.Clear();lock(samples)samples.Clear();}
    }
}

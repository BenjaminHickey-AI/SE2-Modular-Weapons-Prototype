using System.Globalization;
using Keen.Game2.Client.GameSystems.UI3D;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class ShotVisuals
{
    internal static void Advance(double dtSeconds)
    {
        lock (Gate)
        {
            Ordinary.Clear();
            time += dtSeconds;
            while (History.TryPeek(out var first) && time - first.Born >= trail)
                History.Dequeue();
        }
    }

    internal static void Segment(long shotId, Vector3D from, Vector3D to, bool tracer, uint rgb, double seconds)
    {
        if (!RenderOptions.Heads && !(tracer && RenderOptions.Trails)) return;
        if (!double.IsFinite(seconds) || seconds<0 || !double.IsFinite(from.LengthSquared()+to.LengthSquared())) return;
        lock (Gate)
        {
            if (tracer && RenderOptions.Trails) History.Enqueue(new(shotId, from, to, true, rgb, time, seconds));
            else Ordinary.Add(new(shotId, to, to, tracer, rgb, time, seconds));
        }
    }

    internal static void Clear()
    {
        lock (Gate)
        {
            Ordinary.Clear();
            Ordinary.TrimExcess();
            History.Clear();
            History.TrimExcess();
            time = 0;
        }
    }

}

internal static class ProjectileLink
{
    internal static void Advance(double seconds) => ShotVisuals.Advance(seconds);
    internal static void Segment(long id,Vector3D from,Vector3D to,bool tracer,uint rgb,double seconds) =>
        ShotVisuals.Segment(id,from,to,tracer,rgb,seconds);
    internal static void Clear() => ShotVisuals.Clear();
}

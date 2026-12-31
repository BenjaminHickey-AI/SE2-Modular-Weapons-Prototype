using System.Globalization;
using Keen.Game2.Client.GameSystems.UI3D;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace ModularShipWeapons.Game;

// The offline host passes only copied world coordinates across the scene boundary.
// Only tracers retain history. Ordinary heads are replaced every simulation tick.
internal static partial class ShotVisuals
{
    private readonly record struct Stroke(long Shot, Vector3D Start, Vector3D End,
        bool Tracer, uint Rgb, double Born, double Duration);

    private static readonly object Gate = new();
    private static readonly Queue<Stroke> History = new();
    private static readonly List<Stroke> Ordinary=new();
    private static readonly List<Stroke> Frame = new();
    private static readonly HashSet<long> Heads = new();
    private static double time, trail = 0.15;

    private static Feature? feature;
    internal static bool Enabled=>feature?.On==true;

    public static void Declare()
    {
        if (!Feature.Offline && !ContentRegistration.TurretRequested) return;
        RenderOptions.Report();
        if (Flags.TrailSeconds is string text && double.TryParse(text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var value) && double.IsFinite(value))
            trail = Math.Clamp(value, 0.03, 1);
        feature=Feature.Define("MSW projectile trails", f =>
            f.Postfix(typeof(UI3DSessionComponent), "UpdateTransform", typeof(ShotVisuals), nameof(Draw),
                args: Type.EmptyTypes));
    }

    private static void Draw(UI3DSessionComponent __instance)
    {
        geometryOwner?.DrawGeometry(__instance);
        double now;
        lock (Gate)
        {
            if (History.Count == 0 && Ordinary.Count == 0) return;
            now = time;
            Frame.Clear();
            Frame.AddRange(Ordinary);
            foreach (var stroke in History) Frame.Add(stroke);
        }

        var eye = __instance.CameraTransform;
        Heads.Clear();
        for (int i = Frame.Count - 1; i >= 0; i--)
        {
            var s = Frame[i];
            double age = now - s.Born;
            var view = s.End - eye;
            var distance = view.Length();
            if (!(distance > 0.05) || !double.IsFinite(distance)) continue;
            if (!s.Tracer)
            {
                // No minimum angular size or long-distance marker for AP / HE.
                if (distance < 250) Head(__instance, s, view, distance);
                continue;
            }
            double fade = 1 - age / trail;
            double startFade = fade - s.Duration / trail;
            var start = startFade >= 0 ? s.Start :
                Vector3D.Lerp(s.Start, s.End, -startFade / (fade - startFade));
            // Native line extrusion uses a normalized cross product. A perfectly
            // end-on shot has no projected length, so draw its head alone.
            if (RenderOptions.Trails && Vector3D.Cross(start - eye, view).Length() > distance * 1e-5)
            {
                var a = Tint(s.Rgb, Math.Max(0, startFade));
                var b = Tint(s.Rgb, fade);
                __instance.DrawLine(start, a, s.End, b, 2f);
            }
            if (RenderOptions.Heads && age <= Math.Min(trail, s.Duration + 0.001) && Heads.Add(s.Shot))
                Head(__instance, s, view, distance);
        }
        Frame.Clear();
        Heads.Clear();
    }

    private static ColorSRGB Tint(uint rgb, double opacity) =>
        new((int)(rgb >> 16 & 255), (int)(rgb >> 8 & 255), (int)(rgb & 255), (int)(255 * opacity));

    private static void Head(UI3DSessionComponent ui, Stroke s, Vector3D view, double distance)
    {
        // Angular minimum keeps axial shots visible even at kilometre ranges.
        var axis = Math.Abs(view.Y) < distance * 0.9 ? new Vector3D(0, 1, 0) : new Vector3D(1, 0, 0);
        var half = Vector3D.Normalize(Vector3D.Cross(view, axis)) * (s.Tracer ? distance * 0.002 : Math.Min(0.04, distance * 0.00038));
        var left = s.End - half;
        var right = s.End + half;
        if (!s.Tracer)
        {
            var grey = new ColorSRGB(145, 151, 157, (int)(125 * (1 - distance / 250)));
            ui.DrawLine(left, grey, right, grey, 0.75f);
            return;
        }

        var halo = Tint(s.Rgb, 0.32);
        var color = Tint(s.Rgb, 1);
        var core = new ColorSRGB(255, 255, 238);
        ui.DrawLine(left - half, halo, right + half, halo, 5f);
        ui.DrawLine(left, color, right, color, 3f);
        ui.DrawLine(left, core, right, core, 0.8f);
    }
}

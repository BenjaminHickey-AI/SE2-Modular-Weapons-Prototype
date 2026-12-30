using System.Globalization;
using ModularShipWeapons.Core.Adapter;

namespace MSW.Turrets;

public enum TurretAxes { Dual, Fixed, Yaw, Elevation }

// One client-only visual control per instance. Barrel selection never changes the network gauge.
public sealed class TurretControl
{
    private float yaw, elevation, recoil;
    private float startYaw, startElevation, startRecoil;
    private double elapsed;
    private bool dirty = true;
    public bool Demo { get; private set; }
    public bool Ray { get; private set; }
    public bool Small => Stats.Geometry.Gauge == 50;
    public WeaponStats Stats { get; private set; }
    public TurretControl() : this(TurretProfile.Standard) { }
    public TurretControl(TurretProfile profile)
    {
        Stats=WeaponStats.CalculateFor(profile,new(profile.Barrel.MaxGauge,profile.Barrel.Standard),[],profile.Limits);
        Pose=Stats.Geometry.Pose(profile,0,0,0);
    }
    public void Configure(WeaponStats stats)
    {
        Stats=stats;
        Aim(yaw,elevation,recoil);
        dirty=true;
    }
    public TurretAxes Axes { get; private set; }
    public T100Pose Pose { get; private set; }

    private void Aim(float y, float e, float r)
    {
        if (Axes is TurretAxes.Dual or TurretAxes.Yaw) yaw = MathF.IEEERemainder(y, 360);
        if (Axes is TurretAxes.Dual or TurretAxes.Elevation) elevation = Math.Clamp(e,(float)Stats.Profile.Panel.MinPitch,(float)Stats.Profile.Panel.MaxPitch);
        recoil = Math.Clamp(r, 0, Stats.Profile.Rig.MaxRecoil);
        Pose = Stats.Geometry.Pose(Stats.Profile,yaw, elevation, recoil * (float)Stats.Recoil);
    }

    public void TakeControl(AimController controller)
    {
        Demo = false;
        controller.Reset(yaw,elevation,Axes);
        Aim(yaw,elevation,0);
        dirty = true;
    }

    public void Follow(AimController controller)
    {
        if (yaw == (float)controller.Yaw && elevation == (float)controller.Elevation) return;
        Aim((float)controller.Yaw,(float)controller.Elevation,0);
        dirty = true;
    }

    public bool Tick(float deltaSeconds)
    {
        bool changed = dirty;
        dirty = false;
        if (!Demo || deltaSeconds <= 0 || !float.IsFinite(deltaSeconds)) return changed;
        elapsed += deltaSeconds;
        // Evaluate absolute time, easing from the current pose during the first second.
        float blend = Math.Min(1, (float)elapsed);
        blend *= blend * (3 - 2 * blend);
        float pitch = 30 - 35 * (float)Math.Cos(Math.Tau * elapsed / 8);
        double cycle = elapsed % 2;
        double phase = cycle <= 1 ? cycle : 1 + Math.Min(1,(cycle-1)/Stats.Recoil);
        float stroke = .07f * (1 - (float)Math.Cos(Math.PI * phase));
        Aim(startYaw + (float)(elapsed % 12) * 30,
            startElevation + (pitch - startElevation) * blend, startRecoil + (stroke - startRecoil) * blend);
        return true;
    }

    private static bool Number(string token, out float value) =>
        float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);

    public bool Apply(string command)
    {
        switch (command.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            case ["pose", var y, var e, var r] when Number(y, out var a) && Number(e, out var b) && Number(r, out var c):
                Demo = false;
                Aim(a, b, c);
                break;
            case ["reset"]:
                Demo = Ray = false;
                Axes = TurretAxes.Dual;
                Aim(0, 0, 0);
                break;
            case ["demo"]:
                (startYaw, startElevation, startRecoil) = (yaw, elevation, recoil);
                elapsed = 0;
                Demo = true;
                break;
            case ["stop"]:
                Demo = false;
                break;
            case ["mode", var mode] when Enum.TryParse<TurretAxes>(mode, true, out var axes) && Enum.IsDefined(axes):
                Axes = axes;
                Demo = false;
                break;
            case ["ray", var state] when state is "on" or "off":
                Ray = state == "on";
                break;
            case ["barrel", var gauge] when !Demo && gauge is "50" or "100":
                Configure(WeaponStats.CalculateFor(Stats.Profile,new(gauge=="50"?50:100, Stats.Requested.Length),Stats.Installed,Stats.Base,Stats.Rules));
                break;
            default: return false;
        }
        dirty = true;
        return true;
    }

    public override string ToString() => FormattableString.Invariant(
        $"axes={Axes} yaw={yaw:F2} elevation={elevation:F2} recoil={recoil:F3} demo={Demo} ray={Ray} tube={Stats.Geometry.Gauge} length={Stats.Geometry.Length} localMuzzle={Pose.Muzzle} localForward={Pose.Forward}");
}

using System.Numerics;
using ModularShipWeapons.Core.Adapter;

namespace MSW.Turrets;

public readonly record struct AimLimits(double TraverseSpeed, double ElevationSpeed,
    double TraverseAcceleration, double ElevationAcceleration, double Minimum, double Maximum)
{
    public static AimLimits T100 => new(45,30,120,90,-5,65);
    internal void Validate(PanelRanges? ranges=null)
    {
        if (!(TraverseSpeed > 0 && ElevationSpeed > 0 && TraverseAcceleration > 0 && ElevationAcceleration > 0 &&
              Minimum >= (ranges?.MinPitch ?? T100.Minimum) && Minimum <= Maximum && Maximum <= (ranges?.MaxPitch ?? T100.Maximum) &&
              double.IsFinite(TraverseSpeed + ElevationSpeed + TraverseAcceleration + ElevationAcceleration)))
            throw new ArgumentOutOfRangeException(nameof(AimLimits));
    }
}

// One controller per rig. A future pilot or tracker can feed SetTarget without touching input.
public sealed class AimController
{
    private TurretProfile profile = TurretProfile.Standard;
    public AimLimits Limits { get; private set; }
    public BarrelSpec Barrel { get; private set; } = new(100,2.5f);
    public void Configure(WeaponStats stats)
    {
        var limits=stats.Effective;
        limits.Validate(stats.Profile.Panel);
        profile=stats.Profile;
        Limits=limits;
        Barrel=stats.Geometry;
        yawRate=Math.Clamp(yawRate,-limits.TraverseSpeed,limits.TraverseSpeed);
        pitchRate=Math.Clamp(pitchRate,-limits.ElevationSpeed,limits.ElevationSpeed);
    }
    public double Arc {get; private set;}=360;
    public void SetArc(double span)
    {
        if(span is not (>=1 and <=360)) throw new ArgumentOutOfRangeException(nameof(span));
        Arc=span;
        SetTarget(DesiredYaw,DesiredElevation);
    }
    public double Yaw => yaw;
    public double Elevation => pitch;
    public double YawRate => yawRate;
    public double ElevationRate => pitchRate;
    public double DesiredYaw { get; private set; }
    public double DesiredElevation { get; private set; }
    public TurretAxes Axes { get; private set; }
    public bool Stabilized { get; private set; }
    private double yaw, pitch, yawRate, pitchRate;
    private Vector3 worldDirection;
    private const double Degrees = 180 / Math.PI;

    public AimController(AimLimits limits) : this(limits,TurretProfile.Standard) { }
    public AimController(AimLimits limits,TurretProfile turret)
    {
        limits.Validate(turret.Panel);
        profile=turret;
        Barrel=new(turret.Barrel.MaxGauge,turret.Barrel.Standard);
        Limits = limits;
        Reset(0,0,TurretAxes.Dual);
    }

    public static double Wrap(double angle) => Math.IEEERemainder(angle,360);
    public void Reset(double azimuth, double elevation, TurretAxes axes)
    {
        if (!double.IsFinite(azimuth) || !double.IsFinite(elevation)) throw new ArgumentOutOfRangeException();
        Axes = axes;
        DesiredYaw = yaw = Wrap(azimuth);
        DesiredElevation = pitch = Math.Clamp(elevation,Limits.Minimum,Limits.Maximum);
        yawRate = pitchRate = 0;
        Stabilized = false;
    }

    public void SetTarget(double azimuth, double elevation)
    {
        if (!double.IsFinite(azimuth) || !double.IsFinite(elevation)) throw new ArgumentOutOfRangeException();
        DesiredYaw = Axes is TurretAxes.Dual or TurretAxes.Yaw ? Arc==360 ? Wrap(azimuth) : Math.Clamp(azimuth,-Arc/2,Arc/2) : yaw;
        DesiredElevation = Axes is TurretAxes.Dual or TurretAxes.Elevation
            ? Math.Clamp(elevation,Limits.Minimum,Limits.Maximum) : pitch;
    }

    public T100Pose Target => Barrel.Pose(profile,(float)DesiredYaw,(float)DesiredElevation,0);
    public T100Pose Actual => Barrel.Pose(profile,(float)yaw,(float)pitch,0);
    public Matrix4x4 Optics(Vector3 offset) => Matrix4x4.CreateTranslation(offset) * Actual.Cradle;

    public void Direct(Quaternion blockToWorld, bool stabilize, double yawDelta, double elevationDelta)
    {
        if (stabilize && Stabilized)
        {
            var d = Vector3.Transform(worldDirection, Quaternion.Conjugate(blockToWorld));
            SetTarget(d.X*d.X + d.Z*d.Z < 1e-10 ? DesiredYaw : Math.Atan2(-d.X,-d.Z)*Degrees,
                Math.Asin(Math.Clamp(d.Y,-1,1))*Degrees);
        }
        if (yawDelta != 0 || elevationDelta != 0) SetTarget(DesiredYaw+yawDelta,DesiredElevation+elevationDelta);
        // Keep the unclipped world direction when the platform temporarily rolls past a stop.
        if (stabilize && (!Stabilized || yawDelta != 0 || elevationDelta != 0))
            worldDirection = Vector3.Transform(Target.Forward,blockToWorld);
        Stabilized = stabilize;
    }

    public void Advance(double dt)
    {
        if (!double.IsFinite(dt) || dt < 0) throw new ArgumentOutOfRangeException(nameof(dt));
        if (dt == 0) return;
        Step(ref yaw,ref yawRate,Arc==360 ? Wrap(DesiredYaw-yaw) : DesiredYaw-yaw,Limits.TraverseSpeed,Limits.TraverseAcceleration,dt);
        if(Arc==360) yaw=Wrap(yaw);
        else if(Math.Abs(yaw)>Arc/2) { yaw=Math.Clamp(yaw,-Arc/2,Arc/2); yawRate=0; }
        Step(ref pitch,ref pitchRate,DesiredElevation-pitch,Limits.ElevationSpeed,Limits.ElevationAcceleration,dt);
        if (pitch < Limits.Minimum || pitch > Limits.Maximum)
        {
            pitch = Math.Clamp(pitch,Limits.Minimum,Limits.Maximum);
            pitchRate = 0;
        }
    }

    // Integrate acceleration, cruise and braking intervals exactly, including partial frames.
    private static void Step(ref double angle, ref double velocity, double error, double max, double a, double dt)
    {
        double distance = Math.Abs(error), sign = Math.Sign(error);
        if (distance < 1e-9) { angle += error; velocity = 0; return; }
        double v = sign*velocity;
        double peak = Math.Min(max, Math.Sqrt(a*distance + v*v/2));
        double accel = Math.Max(0,(peak-v)/a);
        double cruise = Math.Max(0,(distance-(2*peak*peak-v*v)/(2*a))/peak);
        // A newly retargeted point inside the old braking distance takes priority over coasting past it.
        if (v > peak) cruise = 0;
        double t = Math.Min(dt,accel);
        double travelled = (v + .5*a*t)*t;
        v += a*t;
        dt -= t;
        t = Math.Min(dt,cruise);
        travelled += v*t;
        dt -= t;
        t = Math.Min(dt,Math.Max(0,v/a));
        travelled += (v-.5*a*t)*t;
        v -= a*t;
        if (travelled >= distance-1e-9) { angle += error; velocity = 0; }
        else { angle += sign*travelled; velocity = sign*v; }
    }
}

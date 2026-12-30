using System.Numerics;
using ModularShipWeapons.Core.Adapter;

namespace MSW.Turrets;

public enum BarrelSection { Complete, Sleeve, Front }

public readonly record struct BarrelLayout(float Scale,float Collar,float Shoulder,float Tip,float Limit,Vector3 Muzzle)
{
    public const float Lap=.025f;
    public static BarrelLayout For(TurretProfile profile,BarrelSpec spec)
    {
        if(!profile.Barrel.Accepts(spec,profile.AbsoluteLimit))throw new ArgumentOutOfRangeException(nameof(spec));
        float collar=MathF.Min(1.18f,.49f+.46f*(spec.Length-1));
        float shoulder=collar+.20f, tip=spec.Length-.29f;
        float clear=MathF.Min(shoulder-.48f-Lap-.005f,tip-shoulder-.007f);
        return new(.54f+.0046f*spec.Gauge,collar,shoulder,tip,
            Math.Clamp(clear,0,profile.Rig.MaxRecoil),spec.LocalMuzzle);
    }

    public Vector3 Vent(int side)=>new(side*.148f*Scale,0,-Shoulder);
    public float Retraction(T100Pose pose,float stroke)
    {
        float demo=Vector3.Dot(pose.Cradle.Translation-pose.Tube.Translation,pose.Forward);
        return Math.Clamp(Math.Max(demo,stroke),0,Limit);
    }
    public Matrix4x4 Front(T100Pose pose,float stroke)=>
        pose.Cradle with { Translation=pose.Cradle.Translation-pose.Forward*Retraction(pose,stroke) };

    public Matrix4x4 Socket(T100Pose pose,float stroke)
    {
        var front=Front(pose,stroke);
        return front with {Translation=Vector3.Transform(Muzzle,front)};
    }
}

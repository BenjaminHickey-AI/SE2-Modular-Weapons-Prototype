using System;
using System.Numerics;
using ModularShipWeapons.Core.Adapter;

namespace MSW.Turrets;

// Reference implementation. All matrices are block-local System.Numerics row transforms.
public readonly record struct T100Pose(Matrix4x4 Housing, Matrix4x4 Cradle,
    Matrix4x4 Tube, Vector3 Muzzle, Vector3 Forward)
{
    public static T100Pose Evaluate(float yawDegrees, float elevationDegrees, float recoilMetres) =>
        RigPose.Evaluate(TurretProfile.Standard,yawDegrees,elevationDegrees,recoilMetres);
}

public static class RigPose
{
    public static T100Pose Evaluate(TurretProfile profile,float yawDegrees,float elevationDegrees,float recoilMetres)
    {
        var rig=profile.Rig;
        if (!float.IsFinite(yawDegrees) || !float.IsFinite(elevationDegrees)
            || !float.IsFinite(recoilMetres)) throw new ArgumentException("Nonfinite pose");
        const float rad = MathF.PI / 180f;
        var yaw = Matrix4x4.CreateRotationY(MathF.IEEERemainder(yawDegrees, 360f)*rad)
            * Matrix4x4.CreateTranslation(rig.YawPivot);
        var pitch = Matrix4x4.CreateRotationX(Math.Clamp(elevationDegrees,(float)profile.Panel.MinPitch,(float)profile.Panel.MaxPitch)*rad)
            * Matrix4x4.CreateTranslation(rig.PitchPivot) * yaw;
        var tube = Matrix4x4.CreateTranslation(0,0,Math.Clamp(recoilMetres,0f,rig.MaxRecoil))*pitch;
        return new(yaw, pitch, tube, Vector3.Transform(new Vector3(0,0,-profile.Barrel.Standard),tube),
            Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ,tube)));
    }
}

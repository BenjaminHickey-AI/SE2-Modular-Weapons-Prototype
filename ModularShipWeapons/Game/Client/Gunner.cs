using System.Globalization;
using MSW.Turrets;
using SE2Core;
using N = System.Numerics;

namespace ModularShipWeapons.Game;

internal static partial class WeaponClient
{
    private sealed partial class RigSet
    {
        private Rig? gunner;
        private float zoom, sensitivity;
        private N.Vector3 cameraOffset;
        private bool stabilized, previousRay;
        public int Active => gunner?.Id ?? burst?.Id ?? 0;

        public void Enter(int target, string command)
        {
            var rig = rigs.Values.FirstOrDefault(r => r.Id == target);
            if (rig == null || !rig.Settings.Enabled || rig.Failed || !GunnerCamera.Ready || !Usable(rig))
            {
                Log.Write("T100 control unavailable. Check client camera, grid and build state.");
                return;
            }
            var tokens = command.Split(' ');
            if (tokens.Length != 13 || tokens[1] is not ("Grid" or "World"))
                throw new ArgumentException("Invalid T100 control settings");
            Span<float> v = stackalloc float[11];
            for (int i=0;i<v.Length;i++)
                if (!float.TryParse(tokens[i+2], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) ||
                    !float.IsFinite(v[i])) throw new ArgumentException("Nonfinite control settings");
            var offset = new N.Vector3(v[2],v[3],v[4]);
            if (offset.LengthSquared()>16 || v[0] is <1 or >8 || v[1] is <=0 or >2)
                throw new ArgumentException("Invalid camera offset, zoom or sensitivity");
            var aim = new AimController(new(v[5],v[6],v[7],v[8],v[9],v[10]),rig.Profile);
            ReleaseControl("switching turret");
            zoom = v[0];
            sensitivity = v[1];
            cameraOffset = offset;
            stabilized = tokens[1] == "World";
            previousRay = rig.Control.Ray;
            gunner = rig;
            if (!GunnerInput.TryEnter(rig.Block))
            {
                ReleaseControl("input or access unavailable");
                return;
            }
            rig.Baseline = aim.Limits;
            rig.Aim = aim;
            rig.Recalculate(rig.Control.Stats.Requested,rig.Control.Stats.Installed);
            rig.Control.TakeControl(aim);
            aim.SetArc(rig.Settings.Arc);
            // The debug bore ray looks like a continuous tracer in gunner view.
            rig.Control.Apply("ray off");
            Log.Write($"T100 gunner id={target} frame={tokens[1]} zoom={zoom} axes={aim.Axes}");
        }

        private static bool Usable(Rig rig) => !rig.Block.IsDestroyed &&
            rig.Block.Entity.Scene == client && rig.Block.Grid != null &&
            rig.Block.EffectiveBuildProgress >= rig.Block.Definition.MinFunctionalBuildProgress;

        public void ReleaseControl(string reason)
        {
            StopBurst(reason);
            var selected = gunner;
            if (selected == null) return;
            WeaponLink.Intents.ReleaseTrigger();
            gunner = null;
            try { GunnerInput.Release(); }
            finally
            {
                GunnerHud.GunnerProjection.Release();
                GunnerCamera.Clear();
                GunnerHud.Clear();
                selected.Control.Apply(previousRay ? "ray on" : "ray off");
                Log.Write($"T100 released id={selected.Id}: {reason}");
            }
        }

        private void Drive(float dt)
        {
            var rig = gunner!;
            var ticket=GunnerHud.Ticket;
            if (!Usable(rig) || !GunnerCamera.TryOrientation(rig.Block,out var orientation) ||
                !GunnerInput.Read(out var dx,out var dy,out var wheel,out var fire))
            {
                ReleaseControl("exit, loss of access or stale input");
                return;
            }

            var aim = rig.Aim;
            zoom = Math.Clamp(zoom * MathF.Pow(2,Math.Clamp(wheel,-8,8)/4),1,8);
            aim.Direct(orientation, stabilized, -dx*sensitivity/zoom, -dy*sensitivity/zoom);
            aim.Advance(dt);
            rig.Control.Follow(aim);
            var pose = rig.Control.Pose;
            var camera = rig.Basis * Local(aim.Optics(cameraOffset));
            if (!GunnerCamera.Update(ticket,rig.Block,camera,zoom))
            {
                ReleaseControl("camera unavailable");
                return;
            }
            var muzzle = rig.Basis * Local(pose.Tube with { Translation = pose.Muzzle });
            var desired = rig.Basis * Local(aim.Target.Cradle);
            GunnerHud.GunnerProjection.Sample(ticket,rig.Block,muzzle,camera,desired,rig.RightVent,rig.Retraction,(float)aim.Yaw,(float)aim.Elevation,zoom);
            rig.PublishPose();
            WeaponLink.Intents.Trigger(rig.Block,fire && rig.Settings.Enabled);
        }
    }
}

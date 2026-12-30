using System.Reflection;
using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using SE2Core;
using N = System.Numerics;

namespace ModularShipWeapons.Game;

// Submit during the render camera job, before render submission and native GPS.
internal static class GunnerCamera
{
    private delegate void SubmitView(CameraComponent camera, in WorldTransform view);
    private static SubmitView? submit;
    private static HarmonyLib.AccessTools.FieldRef<CameraComponent,float?>? customFov;
    private static Feature? feature;
    private static volatile CameraComponent? active;
    internal static WorldTransform View => pending;
    internal static CameraComponent? Active => active;
    private static WorldTransform pending;
    private static CubeBlockComponent? source;
    private static RelativeTransform localOptics;
    private static float magnification;
    private static long generation, stamp;
    private static volatile float verticalFov = MathF.PI / 3;
    internal static float VerticalFov => verticalFov;
    internal static bool Ready => feature?.On == true && submit != null && customFov != null;

    public static void Declare()
    {
        if (!Feature.Offline && !ContentRegistration.TurretRequested) return;
        GunnerHud.Declare();
        feature = Feature.Define("MSW gunner camera", f =>
        {
            f.Postfix(typeof(CameraComponent),"Update",typeof(GunnerCamera),nameof(Submit));
            f.Prefix(typeof(Keen.VRage.DCS.Scenes.Scene),"Tick",typeof(GunnerCamera),nameof(BeforeTick),args:[typeof(bool)]);
            var method = f.NeedMethod(typeof(CameraComponent), "UpdateRenderSettingsInternal",
                args: [typeof(WorldTransform).MakeByRefType()]) as MethodInfo;
            var field = f.NeedField(typeof(CameraComponent), "_customFov");
            f.Need("camera render delegate", () =>
            {
                if (method == null || field?.FieldType != typeof(float?)) return false;
                customFov = HarmonyLib.AccessTools.FieldRefAccess<CameraComponent,float?>(field);
                submit = method.CreateDelegate<SubmitView>();
                return true;
            });
        });
    }

    private static void BeforeTick(Keen.VRage.DCS.Scenes.Scene __instance)
    {
        if (__instance==Sessions.Client?.Scene && __instance.IsCurrentThreadDCS())
            WeaponClient.BeforeGunner(__instance);
    }

    private static bool Grid(CubeBlockComponent block, out WorldTransform world)
    {
        world = default;
        if (block.IsDestroyed || block.Entity.Scene is not { } current ||
            current != Sessions.Client?.Scene || !current.IsCurrentThreadDCS() ||
            block.Grid?.Entity.TryGet<WorldTransformComponent>() is not { } motion) return false;
        world = motion.WorldTransform;
        return world.IsValidAndRotationIsNormalized(.002f);
    }

    internal static bool TryOrientation(CubeBlockComponent block, out N.Quaternion rotation)
    {
        rotation = N.Quaternion.Identity;
        if (!Grid(block, out var grid)) return false;
        var local = new WorldTransform(block.BlockOrientation.GetQuaternion());
        var q = (grid * local).Orientation;
        rotation = N.Quaternion.Normalize(new(q.X, q.Y, q.Z, q.W));
        return float.IsFinite(rotation.W);
    }

    internal static bool Update(long ticket,CubeBlockComponent block, RelativeTransform optics, float zoom)
    {
        if (!Ready || !float.IsFinite(zoom) || !Grid(block, out var grid) ||
            Sessions.Client is not { } session) return false;
        var view = grid * (WorldTransform)optics;
        if (!view.IsValidAndRotationIsNormalized(.002f)) return false;

        var system = session.SessionComponents.TryGet<CameraSystemComponent>();
        var camera = system?.RenderCameraEntity?.TryGet<CameraComponent>();
        var previous = active;
        if (camera == null && system == null)
        {
            // Some hosts expose the camera only as an entity. Resolve once on entry.
            camera = previous;
            if (camera == null)
            {
                foreach (var entity in session.GetEntitiesOfType<CameraComponent>())
                {
                    if (entity.TryGet<CameraComponent>() is not { } candidate) continue;
                    if (camera != null)
                    {
                        Log.Write("T100 ambiguous render cameras. Refusing fallback.");
                        return false;
                    }
                    camera = candidate;
                }
            }
        }
        if (camera == null || !(camera.FieldOfView>0 && camera.FieldOfView<MathF.PI) || camera.Entity.Scene != session.Scene ||
            (previous != null && !ReferenceEquals(previous,camera)))
        {
            Log.Write($"T100 render camera unavailable or changed. system={system != null} camera={camera != null}");
            return false;
        }

        source = block;
        localOptics = optics;
        pending = view;
        magnification = Math.Clamp(zoom,1,8);
        generation = ticket;
        active = camera;
        return true;
    }

    private static void Submit(CameraComponent __instance)
    {
        var camera = active;
        if (camera == null || !ReferenceEquals(camera,__instance) || generation != GunnerHud.Ticket) return;
        // Resolve the host after native motion when the camera job owns DCS.
        // Never read a scene from a renderer worker that lacks that access.
        var block=source;
        if (block==null) return;
        if (camera.Entity.Scene.IsCurrentThreadDCS())
        {
            if (!Grid(block,out var current)) return;
            pending=current*(WorldTransform)localOptics;
            if (!pending.IsValidAndRotationIsNormalized(.002f)) return;
            GunnerHud.GunnerProjection.RefreshPose(generation,pending);
        }
        var native = camera.FieldOfView;
        if (!(native > 0 && native < MathF.PI)) { Clear(); return; }
        var saved = customFov!(camera);
        var sensitivity = camera.MouseSensitivityMultiplier;
        var fov = 2*MathF.Atan(MathF.Tan((saved ?? native)*.5f)/magnification);
        try
        {
            camera.SetCustomFOV(fov,sensitivity);
            verticalFov = fov;
            submit!(camera,in pending);
            GunnerHud.Submitted(generation,++stamp,camera,pending);
        }
        finally
        {
            if (saved.HasValue) camera.SetCustomFOV(saved.Value,sensitivity);
            else camera.ResetCustomFOV();
        }
    }

    internal static void Clear()
    {
        active = null;
        source = null;
        verticalFov = MathF.PI / 3;
    }
}

using System.Runtime.InteropServices;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Input;
using Keen.VRage.DCS.Components;
using Keen.VRage.Input;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace ModularShipWeapons.Game;

// One capture lease for the local client. Only the native input thread touches
// the input stack. No key binding, vanilla controller or possession is replaced.
internal static class GunnerInput
{
    private static readonly object Gate = new();
    private static Feature? feature;
    private static CubeBlockComponent? target;
    private static IControllable? owner;
    private static CharacterLifeComponent? life;
    private static InputContext? capture;
    private static long entry, heartbeat, sampled, released;
    private static bool active, focused, armed, left, click;
    private static float x, y, scroll;

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint handle, out uint process);

    public static void Declare()
    {
        if (!Feature.Offline && !ContentRegistration.TurretRequested) return;
        feature = Feature.Define("MSW local gunner input", f =>
        {
            f.Prefix(typeof(InputDeviceManager), "ProcessInput", typeof(GunnerInput), nameof(Before));
            f.Postfix(typeof(InputDeviceManager), "ProcessInput", typeof(GunnerInput), nameof(After));
        });
    }

    private static bool Denied(string detail)
    {
        Log.Write($"T100 control denied: {detail}");
        return false;
    }

    internal static bool CanInspect(CubeBlockComponent block)
    {
        if (Sessions.Client is not { IsUnloading: false } session || Sessions.Server==null ||
            block.IsDestroyed || block.Entity.Scene!=session.Scene || block.Grid==null) return false;
        var components=session.SessionComponents;
        var players=components.TryGet<ClientPlayersSessionComponent>();
        return players!=null && players.LocalPlayerIdentity.IsValid() &&
            components.TryGet<PermissionsSessionComponent>()?.IsOwner(block.Grid.Entity,players.LocalPlayerIdentity)==true;
    }

    private static bool Access(CubeBlockComponent block, bool start)
    {
        if (Sessions.Client is not { IsUnloading: false } session || Sessions.Server == null ||
            block.IsDestroyed || block.Entity.Scene != session.Scene || block.Grid == null ||
            block.Grid.Entity.Scene != session.Scene) return Denied("local session or grid unavailable");
        var components = session.SessionComponents;
        var players = components.TryGet<ClientPlayersSessionComponent>();
        var pc = players?.LocalPlayerController;
        if (players == null || pc == null || !players.LocalPlayerIdentity.IsValid() ||
            pc.GetTopControllable() is not { } top) return Denied("no active local controller or identity");
        if (start)
        {
            owner = top;
            life = pc.GetBottomControllable()?.Entity.TryGet<CharacterLifeComponent>();
            life ??= top.Entity.TryGet<CharacterLifeComponent>();
        }
        if (!ReferenceEquals(top, owner) || life is not { IsAlive: true } ||
            life.Entity.Scene != session.Scene) return Denied("player changed or living character unavailable");
        var permissions = components.TryGet<PermissionsSessionComponent>();
        if (permissions == null) return Denied("client permission service unavailable");
        return permissions.IsOwner(block.Grid.Entity, players.LocalPlayerIdentity) || Denied("grid ownership not confirmed");
    }

    private static bool watching;
    private static long watchSample;

    internal static bool ObserveBurst(CubeBlockComponent block,bool start)
    {
        lock(Gate)
        {
            if(active || feature?.On!=true || !Access(block,start))return false;
            if(start){watching=true;watchSample=0;}
            return watching;
        }
    }

    internal static long WatchSample { get { lock(Gate)return watchSample; } }

    internal static bool TryEnter(CubeBlockComponent block)
    {
        lock (Gate)
        {
            if (feature?.On != true || !Access(block, true))
            {
                Exit();
                Log.Write("Gunner unavailable: requires local single player, a living character and an owned grid.");
                return false;
            }
            target = block;
            entry = heartbeat = sampled = Environment.TickCount64;
            x = y = scroll = 0;
            active = true;
            click = focused = armed = left = false;
            return true;
        }
    }

    internal static bool Read(out float dx, out float dy, out float wheel, out bool fire)
    {
        lock (Gate)
        {
            dx = dy = wheel = 0; fire = false;
            long now = Environment.TickCount64;
            if (!active || feature?.On != true || now - sampled > 2000 ||
                target == null || !Access(target, false))
            {
                Exit();
                return false;
            }
            heartbeat = now;
            dx = x; dy = y; wheel = scroll; fire = click || (armed && left);
            x = y = scroll = 0;
            click = false;
            return true;
        }
    }

    private static void Exit()
    {
        if (active)
        {
            released = Environment.TickCount64;
            GunnerHud.Clear();
        }
        watching=false;
        active = false;
        owner = null;
        life = null;
        target = null;
    }

    internal static void Release()
    {
        lock (Gate)
        {
            Exit();
            if (capture == null || !VRageCore.HasValue) return;
            Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
            {
                lock (Gate) if (!active && capture != null &&
                    (!InputDeviceManager.HasValue || InputDeviceManager.Instance.Mouse is not { } mouse ||
                     !MouseInputs.Left.IsActive(mouse))) Drop();
            });
        }
    }

    internal static void Shutdown()
    {
        lock (Gate)
        {
            Exit();
            if (capture != null && VRageCore.HasValue)
                Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() => { lock (Gate) Drop(); });
        }
    }

    private static void Drop()
    {
        var prior = capture;
        capture = null;
        if (prior != null) prior.Deactivate();
    }

    private static void Before(InputDeviceManager __instance, IInputProcessor __0)
    {
        if (__0 is not GameInputProcessorComponent) return;
        lock (Gate)
        {
            if (active && (feature?.On != true || Environment.TickCount64 - heartbeat > 2000)) Exit();
            if (!active)
            {
                if (capture != null && (Environment.TickCount64 - released > 2000 ||
                    __instance.Mouse == null || !MouseInputs.Left.IsActive(__instance.Mouse))) Drop();
                return;
            }
            if (capture != null) return;
            try
            {
                capture = new InputContext(new InputContextDefinition("MainWindow", true,
                    Array.Empty<InputActionDefinition>()));
                capture.Activate();
                Log.Write("T100 input capture requested on MainWindow.");
            }
            catch (Exception ex)
            {
                Exit();
                Log.Write($"Gunner input capture failed: {ex.Message}");
                Drop();
            }
        }
    }

    private static void After(InputDeviceManager __instance, IInputProcessor __0)
    {
        if (__0 is not GameInputProcessorComponent) return;
        lock (Gate)
        {
            if(watching)
            {
                GetWindowThreadProcessId(GetForegroundWindow(),out uint foreground);
                if(__instance.Keyboard is not {} keys || KeyboardInputs.Escape.IsActive(keys) ||
                    (foreground!=Environment.ProcessId && watchSample!=0))watching=false;
                else if(foreground==Environment.ProcessId)watchSample=Environment.TickCount64;
            }
            if (!active) return;
            try
            {
                sampled = Environment.TickCount64;
                var mouse = __instance.Mouse;
                var keyboard = __instance.Keyboard;
                if (capture is not { IsActive: true, CapturesAll: true } || mouse == null || keyboard == null ||
                    KeyboardInputs.Escape.IsActive(keyboard))
                {
                    Exit();
                    return;
                }
                GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
                if (pid != Environment.ProcessId)
                {
                    if (focused || sampled - entry > 30000)
                    {
                        Exit();
                        Log.Write("T100 foreground lost, input and HUD released.");
                    }
                    return;
                }
                focused = true;
                bool down = MouseInputs.Left.IsActive(mouse);
                if (!armed)
                {
                    armed = !down;
                    if (armed) Log.Write("T100 mouse armed. Escape to release.");
                    return;
                }
                var delta = MouseInputs.Position.GetPosition(mouse, PointerStateKind.Relative);
                float steps = MouseInputs.VerticalWheel.GetValue(mouse);
                if (float.IsFinite(delta.X) && float.IsFinite(delta.Y) && float.IsFinite(steps))
                {
                    x += delta.X; y += delta.Y; scroll += Math.Sign(steps);
                    click |= down && !left;
                    left = down;
                }
            }
            catch (Exception ex)
            {
                Exit();
                Log.Write($"Gunner input released: {ex.Message}");
                Drop();
            }
        }
    }
}

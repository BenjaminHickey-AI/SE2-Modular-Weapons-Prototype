using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Utils;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal sealed record PanelRow(long Id,string Label,string Summary,string Info,string Diagnostic,long Parent,PanelSettings? Settings,float MaxLength,Guid Definition,(int Grid,int X,int Y,int Z) Location,FireMode? Mode)
{
    public TurretProfile Profile => TurretProfile.For(Definition);
}

internal static class PanelBridge
{
    private static volatile PanelRow[] rows=[];
    private static readonly PanelChanges pending=new();
    private static long lastRead,selected;
    public static void Select(long id)=>Interlocked.Exchange(ref selected,id);
    internal static long Selected=>Interlocked.Read(ref selected);
    internal static volatile string Status="";
    private static volatile WeakReference<Entity>? target;
    internal static PanelRow[] ForTerminal(Entity? entity)
    {
        var previous=target;
        if(previous==null && entity==null || previous!=null && previous.TryGetTarget(out var old) && ReferenceEquals(old,entity))
            return Read();
        rows=[];
        target=entity==null?null:new(entity);
        return Read();
    }
    internal static Entity? Interaction=>target?.TryGetTarget(out var e)==true?e:null;
    internal static PanelRow[] Read()
    {
        Interlocked.Exchange(ref lastRead,Environment.TickCount64);
        return rows;
    }
    internal static void Request(PanelChange change)
    {
        change.Binding.Message="Saving…";
        pending.Queue(change);
    }
    internal static bool Active => Environment.TickCount64-Interlocked.Read(ref lastRead)<1200;
    internal static PanelChange[] Take()=>pending.Take();
    internal static void Publish(PanelRow[] snapshot)=>rows=snapshot;
    internal static void Clear(){target=null;rows=[];Select(0);Take();Status="";}
}

internal static partial class WeaponClient
{
    private sealed partial class RigSet
    {
        internal sealed partial class Rig
        {
            public PanelSettings Settings=PanelSettings.DefaultFor(TurretProfile.For(module.Id),module.Name);
            public void Adopt(PanelSettings settings)
            {
                Settings=settings;
                Baseline=settings.LimitsFor(Profile);
                Recalculate(settings.Geometry,Control.Stats.Installed);
                Aim.SetArc(settings.Arc);
            }
        }
        internal Rig? Find(CubeBlockComponent b)=>rigs.GetValueOrDefault(b);
        internal void Execute(Rig r,PanelChange edit)
        {
            if(currentContracts==null || r.Failed || !GunnerInput.CanInspect(r.Block))
                throw new InvalidOperationException("Access unavailable");
            r.Refresh(this,currentContracts,true);
            var s=edit.Settings;
            if(r.Settings!=edit.Binding.Accepted || !s.Allowed(r.Control.Stats))
                throw new InvalidOperationException("Settings changed or outside supported limits. Check length, arc and rest.");
            if(s!=r.Settings)
            {
                if(s.Geometry!=r.Settings.Geometry)
                {
                    if(r.Control.Demo) throw new InvalidOperationException("Stop demo before changing geometry");
                    r.Change(this,currentContracts,s.Geometry);
                }
                if(gunner==r || burst==r)ReleaseControl("panel settings");
                r.Adopt(s);
                r.PublishPose();
                r.Restored=true;
                if(!s.Enabled)r.Control.Apply("stop");
                edit.Binding.Accepted=s;
                edit.Binding.Message=BarrelStore.Save(r.Block,s)?"Settings updated":"Updated for this session only";
            }
            else edit.Binding.Message="";
            if(edit.Mode is {} mode)WeaponLink.Intents.Configure(r.Block,mode.ToString());
            switch(edit.Action)
            {
                case "apply": break;
                case "control" when r.Settings.Enabled:
                    var frame=r.Settings.Stabilized?"World":"Grid";
                    Enter(r.Id,FormattableString.Invariant($"control {frame} 1 0.12 {r.Profile.Rig.CameraOffset.X} {r.Profile.Rig.CameraOffset.Y} {r.Profile.Rig.CameraOffset.Z} {s.Traverse} {s.Elevation} {r.Profile.Limits.TraverseAcceleration} {r.Profile.Limits.ElevationAcceleration} {s.MinPitch} {s.MaxPitch}"));
                    edit.Binding.Message=gunner==r?"Control active":"Control unavailable";
                    break;
                case "rest" when r.Settings.Enabled:
                    if(gunner==r || burst==r)ReleaseControl("return to rest");
                    r.Control.Apply(FormattableString.Invariant($"pose {s.RestYaw} {s.RestPitch} 0"));
                    edit.Binding.Message="Returned to rest";
                    break;
                default: throw new InvalidOperationException("Enable the turret first");
            }
        }
    }


}

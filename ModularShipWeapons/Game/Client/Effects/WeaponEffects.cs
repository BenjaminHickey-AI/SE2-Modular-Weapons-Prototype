using Keen.Game2.Client.GameSystems.UI3D;
using Keen.VRage.Core;
using Keen.VRage.Game.Client.Effects.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Render.Data;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class ShotVisuals
{
    // All native calls run on the existing client scene path. Non-pooled
    // handles cannot be reassigned to another effect behind our back.
    internal sealed partial class WeaponEffects : IDisposable
    {
        private enum Art { Muzzle, Strike, Spray, Blast, Steam, Puff }
        private static readonly Guid[] ids=[
            new("7e5569ac-4fe6-479f-959e-af2897802fb9"), // MuzzleFlash, includes light and smoke
            new("4568195d-6d2b-4011-b632-0850d452aee6"), // rifle armor
            new("177c0c54-6e81-43bf-ae8d-f90bbd97ba79"), // gatling armor
            new("21e2b44f-a116-4a47-84eb-7450f2ad989c"), // grid explosion, particle only
            new("d7039b2f-191e-49c7-bec2-ed7c4d28cd52"), // launcher gas
            new("2c50268e-170a-4412-8b3f-57258f98384b")]; // small unlit fallback
        private readonly ParticleEffectDefinition?[] library=new ParticleEffectDefinition?[ids.Length];
        private readonly bool[] loaded=new bool[ids.Length];
        private readonly HashSet<string> warnings=new();
        private ParticleEffectsSessionComponent? system;
        private Vector3D eye;
        private double clock;
        private int flashes,pairs,spawned,lit,active;
        private bool initialized;
        private ParticleEffectDefinition? sightMist,jetMist;
        private bool sightChecked,jetChecked;
        private ParticleEffectDefinition? VentArt(bool external)
        {
            ref var mist=ref (external ? ref jetMist : ref sightMist);
            ref var mistChecked=ref (external ? ref jetChecked : ref sightChecked);
            if(!mistChecked && ContentRegistration.SteamContent.Ready)
            {
                mistChecked=true;
                try
                {
                    if(Singleton<DefinitionManager>.Instance.TryGetDefinition(external ? ContentRegistration.SteamContent.JetEffect : ContentRegistration.SteamContent.Effect,out Definition? content)
                        && content is ParticleEffectDefinition fx && Safe(fx) && fx.ParticleLight.IsDefaultOrEmpty)
                        mist=fx;
                    Log.Write($"MSW custom steam resolved={mist!=null} external={external}");
                }
                catch(Exception e){Warn("custom steam",e);}
            }
            return mist ?? Resolve(Art.Steam);
        }
        private int reported,declined;
        private void Report(Art art,bool vent,bool accepted,float size,double distance)
        {
            if(art is not (Art.Muzzle or Art.Steam))return;
            int bit=vent ? 1<<8 : 1<<(int)art;
            ref int mask=ref (accepted ? ref reported : ref declined);
            if((mask&bit)!=0)return;
            mask|=bit;
            Log.Write($"MSW close effect {art} vent={vent} accepted={accepted} scale={size:F3} distance={distance:F1}m");
        }
        internal bool Available=>system!=null;
        private struct Instance
        {
            internal ParticleEffectHandle? Handle;
            internal int Owner;
            internal long Source;
            internal float Scale;
            internal Art Type;
            internal double Start,End;
            internal Vector3D Origin,Velocity;
            internal Quaternion Rotation,Frame;
            internal VentStream Flow;
            internal int Side;
        }
        private readonly Instance[] live=new Instance[VisualLimits.Transient+VisualLimits.Pairs*2];
        private readonly CombatCue[] pending=new CombatCue[VisualLimits.Pending];

        internal void Warn(string area,Exception error)
        {
            if(warnings.Add(area))Log.Write($"MSW optional {area} unavailable: {error.Message}");
        }
        internal static bool Safe(ParticleEffectDefinition? fx)=>fx!=null && !fx.IsLooping &&
            !fx.IsParameterDriven && string.IsNullOrEmpty(fx.ParticleAudio);

        private ParticleEffectDefinition? Resolve(Art art)
        {
            int i=(int)art;
            if(!loaded[i])
            {
                loaded[i]=true;
                try
                {
                    if(!Singleton<DefinitionManager>.Instance.TryGetDefinition(ids[i],out Definition? definition) ||
                        definition is not ParticleEffectDefinition fx || !Safe(fx))throw new InvalidOperationException($"Missing or unsafe particle {ids[i]}");
                    library[i]=fx;
                }
                catch(Exception e){Warn(art.ToString(),e);}
            }
            return library[i];
        }

        internal void Tick()
        {
            try
            {
                clock=System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency;
                spawned=0;
                if(Sessions.Client is not {IsUnloading:false} client){Dispose();return;}
                if(!initialized)
                {
                    for(int i=0;i<ids.Length;i++)Resolve((Art)i);
                    for(int i=1;i<metal.Length;i++)Metal(i);
                    initialized=true;
                }
                system??=client.SessionComponents.TryGet<ParticleEffectsSessionComponent>();
                int n=WeaponLink.Readings.TakeEffects(pending,out var now);
                if(client.SessionComponents.TryGet<UI3DSessionComponent>() is not {} ui || system==null)
                {
                    if(n>0)Warn("particle session",new InvalidOperationException("Missing particle or camera service"));
                    Dispose();return;
                }
                eye=ui.CameraTransform;
                flashes=pairs=lit=0;
                if(active!=0)UpdateActive();
                BeginFrame(n,now);
            }
            catch(Exception e){Warn("effects",e);Dispose();}
        }

        // Consume the same frame after the rigs have applied articulation and travel.
        internal void FinishFrame()
        {
            if(!Available)return;
            try
            {
                if(flashes>0)FollowFlashes();
                int n=waiting;
                waiting=0;
                double now=sampleTime;
                long ticks=Environment.TickCount64;
                // Keep order within each priority. Drain even when over budget.
                for(int priority=0;priority<2;priority++)
                for(int i=0;i<n && spawned<VisualLimits.PerFrame;i++)
                {
                    ref readonly var cue=ref pending[i];
                    if(!cue.Fresh(now,ticks))continue;
                    var origin=WorldPoint(cue.Position);
                    var distance=(origin-eye).Length();
                    if(!double.IsFinite(distance) || distance>VisualLimits.Distance ||
                        (distance<=VisualLimits.Nearby ? 0 : 1)!=priority)continue;
                    Present(cue,origin);
                }
            }
            catch(Exception e){Warn("effects",e);Dispose();}
        }

        private static Vector3D WorldPoint(Point3 p)=>new(p.X,p.Y,p.Z);
        private void UpdateActive()
        {
            for(int i=0;i<live.Length;i++)
            {
                ref var item=ref live[i];
                if(item.Handle is not {} h)continue;
                double age=clock-item.Start;
                if(h.IsDisposed || VisualLimits.Retire(clock,item.End,
                    (item.Origin+item.Velocity*age-eye).Length(),item.Owner!=0))
                { Release(ref item);continue; }
                if(item.Type==Art.Muzzle)flashes++;
                if(item.Type is Art.Muzzle or Art.Strike or Art.Spray)lit++;
                if(item.Owner!=0)pairs++;
                if(item.Side!=0)MoveVent(ref item,age);
                else if(item.Source==0 && item.Velocity.LengthSquared()>.0001)
                    h.UpdateParent(null,new WorldTransform(item.Origin+item.Velocity*age,item.Rotation));
            }
        }

        private void Spawn(Art art,Vector3D origin,Vector3D direction,Vector3D velocity,
            float scale,float speed,ColorSRGB tint,double life,int owner=0,long source=0,
            VentStream flow=default,Quaternion frame=default,int side=0)
        {
            if(system==null || !double.IsFinite(origin.LengthSquared()+direction.LengthSquared()+velocity.LengthSquared()) ||
                direction.LengthSquared()<1e-10)return;
            int first=owner==0 ? 0 : VisualLimits.Transient;
            int end=owner==0 ? VisualLimits.Transient : live.Length;
            if(owner==0 && spawned>=VisualLimits.PerFrame)return;
            bool luminous=art is Art.Muzzle or Art.Strike or Art.Spray;
            if(luminous && lit>=VisualLimits.Lights)return;
            int index=first;
            while(index<end && live[index].Handle!=null)index++;
            if(index==end)return;
            ref var mist=ref (side!=0 ? ref jetMist : ref sightMist);
            var fx=owner!=0 && art==Art.Steam ? VentArt(side!=0) : Resolve(art);
            if(fx==null)
            {
                if(art==Art.Puff || Resolve(Art.Puff) is not {} puff)return;
                fx=puff;scale*=.4f;life=Math.Min(life,.35);
            }
            try
            {
                var axis=art is Art.Strike or Art.Spray ? Vector3.UnitY : Vector3.UnitX;
                var target=(Vector3)Vector3D.Normalize(direction);
                var q=Vector3.Dot(axis,target)<-.99999f ? Quaternion.CreateFromAxisAngle(Vector3.UnitZ,MathF.PI)
                    : Quaternion.CreateFromTwoVectors(axis,target);
                if(art==Art.Muzzle && source!=0)
                {
                    if(!sockets.TryGetValue(source,out var socket))return;
                    q=socket.Orientation*axisToBore;
                    origin=FlashOrigin(socket.Position,q,scale);
                }
                var pose=new WorldTransform(origin,q);
                if(!pose.IsValidAndRotationIsNormalized(.002f))return;
                var parameters=new ParticleEffectUserParameters { EmitterScaleMultiplier=scale,
                    VelocityMultiplier=speed,ColorMultiplier=tint };
                // Native culling scales distance by emitter size and uses the
                // character observer. Small gas jets can vanish a few metres
                // from the turret. Use our active-camera limits for these only.
                bool close=art is Art.Muzzle or Art.Steam;
                var h=system.TrySpawnEffect(pose,fx,parameters,null,distanceCull:!close,isPooled:false);
                if((h==null || h.IsDisposed) && fx==mist)
                {
                    Log.Write("MSW custom steam declined, using native gas");
                    mist=null;
                    if(Resolve(Art.Steam) is {} fallback)
                        h=system.TrySpawnEffect(pose,fallback,parameters,null,distanceCull:false,isPooled:false);
                }
                if(close)Report(art,owner!=0,h!=null && !h.IsDisposed,scale,(origin-eye).Length());
                if(h==null || h.IsDisposed)return;
                if(side!=0)SoftenVent(h);
                live[index]=new(){Handle=h,Flow=flow,Frame=frame,Side=side,Type=art,Owner=owner,Source=source,Scale=scale,Origin=origin,Rotation=q,
                    Velocity=velocity,Start=clock,End=clock+life};
                active++;
                if(owner==0)spawned++;
                if(art==Art.Muzzle)flashes++;
                if(luminous)lit++;
            }
            catch(Exception e){if(fx==mist)mist=null;else library[(int)art]=null;Warn(art.ToString(),e);}
        }

        private void Release(ref Instance item)
        {
            try { if(item.Handle is {IsDisposed:false} h)h.Dispose(); }
            catch(Exception e){Warn("particle cleanup",e);}
            finally {if(item.Handle!=null)active--;item=default;}
        }
        internal void Remove(int owner)
        {
            foreach(ref var item in live.AsSpan())if(item.Owner==owner)Release(ref item);
        }
        public void Dispose()
        {
            foreach(ref var item in live.AsSpan())if(item.Handle!=null)Release(ref item);
            flashes=pairs=lit=active=0;
            ClearFrame();
            sightMist=jetMist=null;sightChecked=jetChecked=false;
            system=null;
        }
    }
}

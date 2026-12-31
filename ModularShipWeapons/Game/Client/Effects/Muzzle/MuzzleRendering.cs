using Keen.VRage.Core;
using Keen.VRage.Core.Render;
using Keen.VRage.Game.Client.Effects.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.Data;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class ShotVisuals
{
    internal sealed partial class WeaponEffects
    {
        private sealed class MuzzleSlot
        {
            internal readonly ParticleEffectHandle?[] Handles=new ParticleEffectHandle?[MuzzleShot.Parts];
            // Indexed by part, including the two independent gas and smoke lobes.
            internal readonly float[] Surface=new float[MuzzleShot.FirstSpark];
            internal int Started;
            internal RootEntity Root;
            internal PointLightEntity Light;
            internal bool Lit,Volume;
        }
        private readonly ParticleEffectDefinition?[] sheets=new ParticleEffectDefinition?[ContentRegistration.MuzzleContent.Layers.Length];
        private bool reportedDecline;
        private int checkedSheets,particles,reportedSheets;

        private ParticleEffectDefinition? Sheet(MuzzleLayer layer)
        {
            int i=(int)layer;
            if((checkedSheets&(1<<i))==0 && ContentRegistration.MuzzleContent.Ready)
            {
                checkedSheets|=1<<i;
                var id=ContentRegistration.MuzzleContent.Effect(layer);
                if(Singleton<DefinitionManager>.Instance.TryGetDefinition(id,out Definition? content)
                    && content is ParticleEffectDefinition fx && Safe(fx) && fx.ParticleLight.IsDefaultOrEmpty)
                    sheets[i]=fx;
                else Log.Write($"MSW invalid muzzle sheet {layer}");
            }
            return sheets[i];
        }

        private static Quaternion Bore(Vector3 axis)=>axis.X<-.999999f
            ? Quaternion.CreateFromAxisAngle(Vector3.UnitZ,MathF.PI)
            : Quaternion.CreateFromTwoVectors(Vector3.UnitX,axis);

        // Local +X is texture right. V increases towards local +Y, so the
        // second axis points down on the projected side of the barrel.
        private static Quaternion SheetBasis(Vector3 forward,Vector3 toEye)
        {
            var bore=Bore(forward);
            var down=Vector3.Cross(forward,toEye);
            if(down.LengthSquared()<1e-7f)return bore;
            float twist=MathF.Atan2(Vector3.Dot(down,bore*Vector3.UnitZ),
                Vector3.Dot(down,bore*Vector3.UnitY));
            return bore*Quaternion.CreateFromAxisAngle(Vector3.UnitX,twist);
        }

        private static ColorSRGB Tint(MuzzleLayer layer,float gain,float age)
        {
            int alpha=(int)Math.Clamp(gain*255+.5f,0,255);
            return layer switch
            {
                MuzzleLayer.Glow=>new ColorSRGB(255,149,68,alpha),
                MuzzleLayer.Spark=>new ColorSRGB(255,(int)(211-98*age),46,alpha),
                _=>new ColorSRGB(255,255,255,alpha)
            };
        }

        private void DrawMuzzle(MuzzleSlot slot,in MuzzleShot shot,float age,in MuzzleEnvelope curve,float gain)
        {
            var forward=Vector3.Normalize((Vector3)WorldPoint(shot.Cue.Direction));
            var axis=Bore(forward);
            var view=eye-WorldPoint(shot.Origin(age));
            var toEye=view.LengthSquared()<1e-9 ? -forward : (Vector3)Vector3D.Normalize(view);
            var side=SheetBasis(forward,toEye);
            float alignment=Vector3.Dot(forward,toEye);
            float front=slot.Volume ? 0 : MuzzleArt.FrontWeight(alignment);
            for(int j=0;j<shot.Count;j++)
            {
                var part=MuzzlePulse.Part(shot,j,age,curve,front);
                bool hybrid=slot.Volume && MuzzleVolume.HasSurface(part.Layer);
                if(slot.Volume && part.Layer==MuzzleLayer.Front)continue;
                // Until the handle accepts this frame, geometry owns the layer.
                if(hybrid)slot.Surface[j]=MuzzleBlend.Fallback(part.Layer);
                float start=part.Layer==MuzzleLayer.Smoke ? shot.Profile.Delay : 0;
                float duration=MuzzlePulse.Duration(shot,part.Layer);
                if(age<start || age>=start+duration){Drop(slot,j);continue;}
                ref var h=ref slot.Handles[j];
                if(h==null && (slot.Started&(1<<j))!=0)continue;
                var origin=WorldPoint(shot.Center(age,part.Along))+(Vector3D)(axis*new Vector3(0,part.Right,part.Up));
                float distance=(float)(origin-eye).Length();
                float fade=Math.Clamp((distance-.16f-part.Diameter*.45f)/.32f,0,1);
                // Gas and smoke peel off-axis. Evaluate their own projected
                // axes so the sight retains texture on the oblique lobes.
                var ray=forward;
                bool tilted=part.Yaw!=0 || part.Pitch!=0;
                if(tilted)ray=axis*Vector3.Normalize(new Vector3(1,part.Yaw,part.Pitch));
                var blend=hybrid ? MuzzleBlend.For(part.Layer,Vector3.Dot(ray,toEye),fade) : new MuzzleBlend(fade,0);
                float power=part.Power*gain*blend.Texture;
                if(power<=0 && h==null)
                {
                    // Never start a fresh ignition partway through a shot if
                    // a camera swings from an axial view to the side.
                    if(hybrid && blend.Texture==0 && age-start>.016f)slot.Started|=1<<j;
                    continue;
                }
                var q=side;
                if(part.Layer is MuzzleLayer.Glow or MuzzleLayer.Front)q=Quaternion.Identity;
                else
                {
                    if(tilted)q=SheetBasis(ray,toEye);
                    if(part.Bank!=0)q*=Quaternion.CreateFromAxisAngle(Vector3.UnitX,part.Bank);
                }
                var pose=new WorldTransform(origin,q);
                if(!pose.IsValidAndRotationIsNormalized(.002f)){Drop(slot,j);continue;}
                var tile=MuzzleArt.Tile(part.Layer);
                var parameters=new ParticleEffectUserParameters
                {
                    EmitterScaleMultiplier=part.Diameter,
                    ParticleAspectRatio=part.Height/part.Diameter,
                    SpreadsheetAnimationSpeedMultiplier=tile.Frames==1 ? 1 : (tile.Frames-1)/(tile.Frames*duration),
                    ColorMultiplier=Tint(part.Layer,power,age/duration)
                };
                try
                {
                    if(h!=null)
                    {
                        if(h.IsDisposed){Drop(slot,j);continue;}
                        h.UpdateParent(null,pose);
                        h.SetParameters(in parameters);
                        if(hybrid)slot.Surface[j]=blend.Surface;
                        continue;
                    }
                    slot.Started|=1<<j;
                    if(!MuzzlePool.CanStart(particles,shot.Priority) || Sheet(part.Layer) is not {} fx)continue;
                    h=system!.TrySpawnEffect(pose,fx,parameters,null,distanceCull:false,isPooled:false);
                    if(h==null || h.IsDisposed)
                    {
                        h=null;
                        if(!reportedDecline){reportedDecline=true;Log.Write("MSW muzzle particle declined");}
                        continue;
                    }
                    particles++;
                    h.SetSoftParticleScaleMultiplier(.045f);
                    if(hybrid)slot.Surface[j]=blend.Surface;
                    int bit=1<<(int)part.Layer;
                    if((reportedSheets&bit)==0)
                    {
                        reportedSheets|=bit;
                        Log.Write($"MSW muzzle layer {part.Layer} active");
                    }
                }
                catch(Exception e){Drop(slot,j);Warn("muzzle particle",e);}
            }
        }

        private void Drop(MuzzleSlot slot,int j)
        {
            if(slot.Handles[j] is not {} h)return;
            slot.Handles[j]=null;
            particles--;
            try{if(!h.IsDisposed)h.Dispose();}
            catch(Exception e){Warn("muzzle cleanup",e);}
        }
    }
}

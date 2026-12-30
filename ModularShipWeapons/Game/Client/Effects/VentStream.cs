using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Data;
using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static partial class ShotVisuals
{
    internal sealed partial class WeaponEffects
    {
        private bool softFailed,parametersFailed,reportedVent;
        private static ColorSRGB Vapor(int alpha)=>new(242,250,255,alpha);

        internal void Vent(int id,BarrelLayout layout,WorldTransform pose,in ThermalSample sample,
            bool external,bool onset,Vector3D velocity)
        {
            if((pose.Position-eye).Length()>VisualLimits.VentDistance || pairs+2>VisualLimits.Pairs*2)return;
            pairs+=2;
            float f=(float)sample.Vapor;
            for(int side=-1;side<=1;side+=2)
            {
                var p=layout.Vent(side);
                var start=WorldTransform.Transform(new Vector3D(p.X,p.Y,p.Z),pose);
                if(!external)
                {
                    var dir=WorldTransform.TransformDirection(new Vector3(side,.38f,-.18f),pose);
                    var drift=velocity+(Vector3D)dir*(1.7+1.6*f);
                    Spawn(Art.Steam,start,dir,drift,layout.Scale*(onset ? .098f : .042f+.031f*f),
                        onset ? 3.7f : 1.4f+1.35f*f,new ColorSRGB(211,236,249,
                        DischargeProfile.SightVapor(onset,f)),(onset ? .39 : .34)*(.24+.76*Math.Sqrt(f)),id);
                    continue;
                }

                // Accelerate across the annular gap, then shear outward. The
                // pressure path stays in the release frame as the gun turns.
                var flow=VentStream.Release(sample,layout.Scale,side,onset);
                var throat=flow.At(0);
                if(throat.Alpha==0)continue;
                var axis=WorldTransform.TransformDirection(new Vector3D(side,.16,-.32),pose);
                Spawn(Art.Steam,start,axis,velocity,throat.Size,1.6f*flow.Pressure,Vapor(throat.Alpha),
                    flow.Lifetime,id,flow:flow,frame:pose.Orientation,side:side);
            }
        }

        private void MoveVent(ref Instance item,double age)
        {
            var h=item.Handle!;
            var state=item.Flow.At(age);
            var d=new Vector3(item.Side*state.Reach,.16f*state.Reach+state.Lift,
                -.32f*state.Reach+state.Spread);
            var position=item.Origin+item.Velocity*age+new Vector3D(item.Frame*d);
            try {h.UpdateParent(null,new WorldTransform(position,item.Rotation));}
            catch(Exception e){Warn("steam motion",e);Release(ref item);return;}
            if(parametersFailed)return;
            try
            {
                var parameters=new ParticleEffectUserParameters {
                    EmitterScaleMultiplier=state.Size,VelocityMultiplier=1.6f*item.Flow.Pressure,
                    ColorMultiplier=Vapor(state.Alpha) };
                h.SetParameters(in parameters);
                if(!reportedVent)
                {
                    reportedVent=true;
                    SE2Core.Log.Write("MSW steam native pressure stream active");
                }
            }
            catch(Exception e){parametersFailed=true;Warn("steam expansion",e);}
        }

        private void SoftenVent(Keen.VRage.Game.Client.Effects.Components.ParticleEffectHandle handle)
        {
            if(softFailed)return;
            // Keep the small near-surface throat from fading into the sleeve.
            try {handle.SetSoftParticleScaleMultiplier(.045f);}
            catch(Exception e){softFailed=true;Warn("steam soft range",e);}
        }
    }
}

using Keen.VRage.Core;
using Keen.VRage.Core.Render;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Contracts;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class ShotVisuals
{
    internal sealed partial class WeaponEffects
    {
        private int lightCount;
        private bool reportedLight,lightFailed;
        private void Illuminate(RenderContracts contracts,MuzzleSlot slot,in MuzzleShot shot,float age,
            in MuzzleEnvelope curve,float gain)
        {
            if(!shot.Near || lightFailed || curve.Light<.01f || lit>=VisualLimits.Lights)
            { Darken(slot);return; }
            try
            {
                float pulse=MuzzleDetail.Ignition(shot.Profile,age);
                float power=shot.LightPower(curve)*gain*MuzzlePulse.Light(shot,age)*(1+pulse*(shot.Sight ? .12f : .48f));
                if(power<=0){Darken(slot);return;}
                var intensity=new ColorLinear(power,power*(.51f+.21f*pulse),power*(.18f+.26f*pulse),1);
                var position=WorldPoint(shot.Center(age,shot.Length*.18f));
                var pose=new WorldTransform(position,Quaternion.Identity);
                if(!slot.Lit)
                {
                    if(lightCount>=MuzzlePool.MaxLights || lit+lightCount>=VisualLimits.Lights)return;
                    slot.Root=contracts.CreateRootEntity("MSW muzzle",pose);
                    if(!slot.Root.IsValid)return;
                    slot.Light=contracts.CreatePointLightEntity("MSW ignition",intensity,
                        new RelativeTransform(Vector3.Zero),slot.Root,castShadows:true);
                    if(!slot.Light.IsValid){Darken(slot);return;}
                    slot.Lit=true;
                    lightCount++;
                    if(!reportedLight){reportedLight=true;Log.Write("MSW muzzle point light active");}
                }
                else
                {
                    slot.Root.UpdateTransform(pose);
                    slot.Light.SetParameters(intensity,null!);
                }
            }
            catch(Exception e){lightFailed=true;Warn("muzzle light",e);Darken(slot);}
        }

        private void Darken(MuzzleSlot slot)
        {
            if(slot.Lit)lightCount--;
            slot.Lit=false;
            try{if(slot.Light.IsValid)slot.Light.Dispose();}
            catch(Exception e){Warn("muzzle light cleanup",e);}
            try{if(slot.Root.IsValid)slot.Root.Dispose();}
            catch(Exception e){Warn("muzzle root cleanup",e);}
            slot.Light=default;
            slot.Root=default;
        }
    }
}

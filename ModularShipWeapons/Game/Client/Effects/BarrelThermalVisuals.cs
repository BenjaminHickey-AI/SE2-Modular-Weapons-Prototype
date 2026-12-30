using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Core.Render.Materials.Templates;
using MSW.Turrets;
using SE2Core;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Render.Contracts;
using WeaponEffects=ModularShipWeapons.Game.ShotVisuals.WeaponEffects;

namespace ModularShipWeapons.Game;

internal static partial class WeaponClient
{
    private sealed partial class RigSet
    {
        internal sealed partial class Rig
        {
            private readonly ShotVisuals.ThermalVisuals heat=new();
            private WeaponEffects? detached;
            private void ResetGlow()=>heat.ResetGlow();
            internal void Thermal(WeaponEffects effects)
            {
                detached=effects;
                heat.Update(effects,Block,Id,tube,layout,basis*Local(Control.Pose.Cradle),Control.Pose,travel,basis);
            }
        }
    }
}

internal static partial class ShotVisuals
{
    internal sealed class ThermalVisuals
    {
        private VentCycle vents;
        private readonly int[] finishes=new int[ThermalSample.Bands];
        private double lastGlow;
        private Vector3D priorOrigin;
        private double priorTime=double.NaN;
        private static readonly StringId[] slots=Enumerable.Range(16,ThermalSample.Bands)
            .Select(i=>StringId.Get($"MSWPalette{i}")).ToArray();
        internal void ResetGlow(){Array.Clear(finishes);lastGlow=0;}

        internal void Update(WeaponEffects effects,CubeBlockComponent block,int id,ModelEntity tube,BarrelLayout layout,RelativeTransform cradle,T100Pose control,float travel,RelativeTransform basis)
        {
            try
            {
                if(block.IsDestroyed || block.Grid==null || !WeaponLink.Readings.Thermal(block,out var sample))
                {
                    Glow(default,effects,tube);
                    vents=default;
                    priorTime=double.NaN;
                    return;
                }
                Glow(sample,effects,tube);
                bool external=GunnerCamera.Active==null;
                var pulse=vents.Observe(sample,external);
                bool track=effects.Wants(sample.Source);
                if(!effects.Available || (!track && pulse==VentCycle.Pulse.None) ||
                    block.Grid.Entity.TryGet<WorldTransformComponent>() is not {} motion)return;
                var grid=motion.WorldTransform;
                if(track)
                    effects.Attach(sample.Source,grid*(WorldTransform)(basis*WeaponClient.Local(layout.Socket(control,travel))));
                if(pulse==VentCycle.Pulse.None)return;
                var pose=grid*(WorldTransform)cradle;
                if(!pose.IsValidAndRotationIsNormalized(.002f))return;
                double dt=sample.Time-priorTime;
                var velocity=dt is >.001 and <.45 ? (pose.Position-priorOrigin)/dt : default;
                priorOrigin=pose.Position;
                priorTime=sample.Time;
                effects.Vent(id,layout,pose,sample,external,pulse==VentCycle.Pulse.Pressure,
                    velocity.LengthSquared()<250000 ? velocity : default);
            }
            catch(Exception e){effects.Warn("thermal",e);}
        }

        private void Glow(ThermalSample sample,WeaponEffects effects,ModelEntity tube)
        {
            double glow=sample.Glow;
            if(glow==lastGlow)return;
            lastGlow=glow;
            for(int i=0;i<finishes.Length;i++)
            {
                int state=sample.Finish(i);
                if(state==finishes[i])continue;
                if(state==0)tube.ResetMaterial(slots[i]);
                else if(effects.Metal(state) is {} material)tube.SetMaterial(slots[i],material);
                else continue;
                finishes[i]=state;
            }
        }
    }

    internal sealed partial class WeaponEffects
    {
        private readonly PBRMaterialDefinition?[] metal=new PBRMaterialDefinition?[4];
        private readonly bool[] lookedUp=new bool[4];
        internal PBRMaterialDefinition? Metal(int index)
        {
            if(!lookedUp[index])
            {
                lookedUp[index]=true;
                try
                {
                    metal[index]=index switch
                    {
                        1=>WeaponMaterials.Resolve(6),
                        2=>WeaponClient.Material("a68b9acc-bcaa-4023-9a26-10df67be55ca"),
                        _=>WeaponClient.Material("a74174f9-bd60-4bec-90cc-8e8287897727")
                    };
                }
                catch(Exception e){Warn("barrel material",e);}
            }
            return metal[index];
        }
    }
}

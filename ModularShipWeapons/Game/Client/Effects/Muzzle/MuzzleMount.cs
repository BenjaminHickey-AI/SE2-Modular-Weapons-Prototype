using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static partial class ShotVisuals
{
    internal sealed partial class WeaponEffects
    {
        private int waiting;
        private double sampleTime;
        private readonly (int Id,bool Sight)[] owners=new (int,bool)[VisualLimits.Pending];
        internal bool HasIgnition {get;private set;}

        private void BeginFrame(int count,double now)
        {
            waiting=count;
            sampleTime=now;
            HasIgnition=false;
            for(int i=0;i<count;i++)
            {
                owners[i]=default;
                if(pending[i].Kind==CueKind.Muzzle)HasIgnition=true;
            }
        }

        // Resolve ownership only. Never sample a barrel transform after recoil.
        internal void Identify(CubeBlockComponent block,int id,bool sight)
        {
            try
            {
                if(block.IsDestroyed || block.Grid==null || !WeaponLink.Readings.Thermal(block,out var sample))return;
                for(int i=0;i<waiting;i++)
                    if(pending[i].Source==sample.Source)owners[i]=(id,sight);
            }
            catch(Exception e){Warn("muzzle owner",e);}
        }

        private void ClearFrame()
        {
            waiting=0;
            HasIgnition=false;
            ClearMuzzles();
        }
    }
}

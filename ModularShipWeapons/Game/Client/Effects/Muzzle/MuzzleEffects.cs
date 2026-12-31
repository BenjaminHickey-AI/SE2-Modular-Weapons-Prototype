using Keen.VRage.Core;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Voxels.Components;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class ShotVisuals
{
    internal sealed partial class WeaponEffects
    {
        private readonly MuzzlePool muzzle=new();
        private readonly MuzzleSlot[] slots=Enumerable.Range(0,MuzzlePool.Capacity).Select(_=>new MuzzleSlot()).ToArray();
        private readonly bool quietSight=Environment.GetEnvironmentVariable("MSW_REDUCED_MOTION")=="1";

        private bool InAir(Point3 point)
        {
            try
            {
                var p=WorldPoint(point);
                if(Sessions.Client?.SessionComponents.TryGet<PlanetTrackerSessionComponent>()?.TryGetClosestPlanet(p) is {} match)
                {
                    var planet=match.Item1.Component;
                    return planet.AtmosphereRadius>planet.Radius &&
                        (match.Item1.Transform.Position-p).Length()<planet.AtmosphereRadius;
                }
            }
            catch(Exception e){Warn("muzzle atmosphere",e);}
            return false;
        }

        private int sightOwner;

        internal void RenderMuzzles(RenderContracts contracts,int sight)
        {
            sightOwner=sight;
            if(!HasIgnition && muzzle.Count==0)return;
            try
            {
                double now=sampleTime;
                muzzle.BeginFrame();
                for(int i=0;i<slots.Length;i++)
                {
                    ref readonly var shot=ref muzzle[i];
                    if(shot.Owner==0)continue;
                    double d=(WorldPoint(shot.Origin(now-shot.Cue.Time))-eye).Length();
                    if(!MuzzlePulse.MatchesView(shot,sight) || muzzle.Expired(i,now,d))
                    {
                        Retire(slots[i]);
                        muzzle.Release(i);
                    }
                }
                long ticks=Environment.TickCount64;
                int admitted=0;
                for(int rank=0;HasIgnition && rank<=3;rank++)
                for(int i=0;i<waiting && admitted<MuzzlePool.StartsPerFrame;i++)
                {
                    ref readonly var cue=ref pending[i];
                    var owner=owners[i];
                    if(cue.Kind!=CueKind.Muzzle || owner.Id==0 || !cue.Fresh(now,ticks))continue;
                    double d=(WorldPoint(cue.Position)-eye).Length();
                    if(d<.18 || d>MuzzlePool.Range || MuzzleShot.Rank(d,owner.Sight)!=rank)continue;
                    int index=muzzle.Admit(cue,owner.Id,now,d,owner.Sight,rank<=1 && InAir(cue.Position));
                    if(index<0)continue;
                    Retire(slots[index]);
                    ClaimSurface(index,d);
                    admitted++;
                }
                for(int rank=0;rank<=3;rank++)
                for(int i=0;i<slots.Length;i++)
                {
                    ref readonly var shot=ref muzzle[i];
                    if(shot.Owner==0 || shot.Priority!=rank)continue;
                    var slot=slots[i];
                    float age=(float)Math.Max(0,now-shot.Cue.Time);
                    var curve=MuzzleEnvelope.At(shot.Profile,age);
                    float gain=shot.Sight && quietSight ? .34f : 1;
                    DrawMuzzle(slot,shot,age,curve,gain);
                    Illuminate(contracts,slot,shot,age,curve,gain);
                }
                lit+=lightCount;
            }
            catch(Exception e){Warn("muzzle scene",e);ClearMuzzles();}
        }

        private void RemoveMuzzles(int owner)
        {
            for(int i=0;i<slots.Length;i++)if(muzzle[i].Owner==owner)Retire(slots[i]);
            muzzle.Forget(owner);
        }
        private void Retire(MuzzleSlot slot)
        {
            for(int j=0;j<slot.Handles.Length;j++)Drop(slot,j);
            ReleaseSurface(slot);
            slot.Started=0;
            Darken(slot);
        }
        private void ClearMuzzles()
        {
            if(muzzle.Count>0)foreach(var slot in slots)Retire(slot);
            muzzle.Clear();
            sightOwner=0;
            meshFailed=meshReported=false;
            Array.Clear(sheets);
            checkedSheets=reportedSheets=0;
            reportedDecline=lightFailed=reportedLight=false;
        }
    }
}

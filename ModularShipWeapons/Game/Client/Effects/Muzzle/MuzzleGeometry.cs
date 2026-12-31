using Keen.Game2.Client.GameSystems.UI3D;
using Keen.VRage.Library.Mathematics;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class ShotVisuals
{
    // UI3D consumes camera-relative triangles between UpdateTransform and
    // Draw. Reuse the existing projectile feature's draw callback.
    private static WeaponEffects? geometryOwner;

    internal sealed partial class WeaponEffects
    {
        private readonly FlameVertex[] vertices=new FlameVertex[MuzzleVolume.Vertices];
        private readonly Vector3[] positions=new Vector3[MuzzleVolume.Vertices];
        private readonly ColorSRGB[] colors=new ColorSRGB[MuzzleVolume.Vertices];
        private int surfaces;
        private bool meshFailed,meshReported;

        private void ClaimSurface(int index,double distance)
        {
            ref readonly var shot=ref muzzle[index];
            if(meshFailed || !MuzzlePulse.UseMesh(shot,sightOwner,distance))return;
            if(surfaces>=MuzzleVolume.MaxNear)
            {
                // Recycle residual smoke first. A fresh sight flash always
                // takes precedence over the oldest remaining surface.
                int victim=-1;
                bool smoke=false;
                for(int i=0;i<slots.Length;i++)
                {
                    if(!slots[i].Volume)continue;
                    ref readonly var active=ref muzzle[i];
                    bool tail=sampleTime-active.Cue.Time>=active.Profile.Tail;
                    if(victim<0 || (tail && !smoke) ||
                        (tail==smoke && active.Cue.Time<muzzle[victim].Cue.Time))
                    {
                        victim=i;
                        smoke=tail;
                    }
                }
                if(victim<0)return;
                Retire(slots[victim]);
                muzzle.Release(victim);
            }
            slots[index].Volume=true;
            surfaces++;
            geometryOwner=this;
        }

        private void ReleaseSurface(MuzzleSlot slot)
        {
            if(!slot.Volume)return;
            slot.Volume=false;
            if(--surfaces==0 && geometryOwner==this)geometryOwner=null;
        }

        internal void DrawGeometry(UI3DSessionComponent ui)
        {
            if(meshFailed || !Available || surfaces==0 || GunnerCamera.Active==null)return;
            try
            {
                for(int i=0;i<slots.Length;i++)
                {
                    if(!slots[i].Volume)continue;
                    ref readonly var shot=ref muzzle[i];
                    float age=(float)Math.Max(0,sampleTime-shot.Cue.Time);
                    var origin=WorldPoint(shot.Origin(age))-ui.CameraTransform;
                    double distance=origin.Length();
                    if(!MuzzlePulse.UseMesh(shot,sightOwner,distance) || !(distance<110))continue;
                    var rotation=Bore(Vector3.Normalize((Vector3)WorldPoint(shot.Cue.Direction)));
                    var curve=MuzzleEnvelope.At(shot.Profile,age);
                    float gain=(shot.Sight && quietSight ? .34f : 1)*(float)Math.Clamp((distance-.35)/.35,0,1);
                    // Core, primary envelope, outer gas and residual smoke.
                    ReadOnlySpan<int> layers=[2,0,3,7,8,6,9];
                    int extras=MuzzleDetail.Count(shot);
                    for(int layer=0;layer<layers.Length+extras;layer++)
                    {
                        bool detail=layer>=layers.Length;
                        float opacity=gain;
                        bool high=true;
                        ReadOnlySpan<FlameFace> faces;
                        if(detail)
                        {
                            if(!MuzzleDetail.Build(shot,layer-layers.Length,age,vertices))continue;
                            faces=MuzzleDetail.Faces;
                        }
                        else
                        {
                            int j=layers[layer];
                            var part=shot.Part(j,age,curve);
                            opacity*=slots[i].Surface[j];
                            high=j is 0 or 2;
                            if(!MuzzleVolume.Build(shot,part,age,vertices,high))continue;
                            faces=MuzzleVolume.Faces(high);
                        }
                        var sparse=MuzzleVolume.SparseIndices;
                        int count=detail ? MuzzleDetail.Vertices : high ? vertices.Length : sparse.Length;
                        for(int n=0;n<count;n++)
                        {
                            int k=high ? n : sparse[n];
                            ref readonly var v=ref vertices[k];
                            positions[k]=(Vector3)origin+rotation*new Vector3(v.Position.X,v.Position.Y,v.Position.Z);
                            colors[k]=new ColorSRGB(v.R,v.G,v.B,(int)(v.A*opacity));
                        }
                        foreach(var face in faces)
                            EmitFace(ui,face);
                        if(!meshReported)
                        {
                            meshReported=true;
                            Log.Write("MSW closed muzzle geometry submitted, 32 samples, 33x24 surface, gunner only");
                        }
                    }
                }
            }
            catch(Exception e)
            {
                meshFailed=true;
                Warn("muzzle geometry",e);
                foreach(var slot in slots)ReleaseSurface(slot);
            }
        }

        private void EmitFace(UI3DSessionComponent ui,in FlameFace face)
        {
            int a=face.A,b=face.B,c=face.C,d=face.D;
            if((colors[a].A|colors[b].A|colors[c].A|colors[d].A)==0)return;
            // The default 0..1 UVs antialias every internal edge separately.
            // Sample the solid interior instead to avoid a visible wire grid.
            ui.DrawQuad(positions[a],colors[a],new Vector2(.49f,.49f),Vector2.One,
                positions[b],colors[b],new Vector2(.51f,.49f),Vector2.One,
                positions[c],colors[c],new Vector2(.51f,.51f),Vector2.One,
                positions[d],colors[d],new Vector2(.49f,.51f),Vector2.One,1f);
        }
    }
}

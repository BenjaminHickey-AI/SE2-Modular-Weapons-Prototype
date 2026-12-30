using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static partial class ShotVisuals
{
    internal sealed partial class WeaponEffects
    {
        private static readonly Quaternion axisToBore=Quaternion.CreateFromTwoVectors(Vector3.UnitX,Vector3.Forward);
        private readonly HashSet<long> requested=new(VisualLimits.Pending+VisualLimits.Flashes);
        private readonly Dictionary<long,WorldTransform> sockets=new(VisualLimits.Pending+VisualLimits.Flashes);
        private int waiting;
        private double sampleTime;
        private bool reportedFollow;

        private void BeginFrame(int count,double now)
        {
            waiting=count;
            sampleTime=now;
            requested.Clear();
            sockets.Clear();
            for(int i=0;i<count;i++)
                if(pending[i].Kind==CueKind.Muzzle)requested.Add(pending[i].Source);
            if(flashes==0)return;
            foreach(ref readonly var item in live.AsSpan(0,VisualLimits.Transient))
                if(item.Source!=0)requested.Add(item.Source);
        }

        internal bool Wants(long source)=>source!=0 && requested.Contains(source);
        internal void Attach(long source,WorldTransform socket)
        {
            if(socket.IsValidAndRotationIsNormalized(.002f))sockets[source]=socket;
        }

        // Align the rear fire lobe with the aperture. The native flash uses
        // local X as its forward axis and has an off-axis gun mount offset.
        private static Vector3D FlashOrigin(Vector3D end,Quaternion rotation,float scale)=>
            end+new Vector3D(rotation*new Vector3(.06f*scale,0,-.04f*scale));

        private void FollowFlashes()
        {
            foreach(ref var item in live.AsSpan(0,VisualLimits.Transient))
            {
                if(item.Source==0 || item.Handle is not {} handle)continue;
                if(!sockets.TryGetValue(item.Source,out var tip)){Release(ref item);continue;}
                // The fire lasts 100 ms. Let the remaining smoke drift freely
                // from the last tracked position instead of dragging it back.
                double age=clock-item.Start;
                if(age>.1){item.Source=0;continue;}
                var q=tip.Orientation*axisToBore;
                var origin=FlashOrigin(tip.Position,q,item.Scale);
                handle.UpdateParent(null,new WorldTransform(origin,q));
                if(!reportedFollow)
                {
                    reportedFollow=true;
                    SE2Core.Log.Write($"MSW flash following barrel source={item.Source} scale={item.Scale:F3}");
                }
                item.Rotation=q;
                item.Origin=origin-item.Velocity*age;
            }
        }

        private void ClearFrame()
        {
            requested.Clear();
            sockets.Clear();
            waiting=0;
        }
    }
}

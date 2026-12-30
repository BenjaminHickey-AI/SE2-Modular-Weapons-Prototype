using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class WeaponClient
{
    private sealed partial class RigSet
    {
        private Rig? burst;
        private long requested,focusedAt;
        private bool running;

        public void Burst(int target)
        {
            var rig=rigs.Values.FirstOrDefault(r=>r.Id==target);
            if(Active!=0 || rig==null || rig.Control.Demo || rig.Failed || !rig.Settings.Enabled ||
                !Usable(rig) || !WeaponLink.Readings.Thermal(rig.Block,out var sample) || sample.Locked ||
                !GunnerInput.ObserveBurst(rig.Block,true))
            {
                Log.Write($"T100 burst denied id={target}. Check ownership, control and heat.");
                return;
            }
            burst=rig;
            requested=Environment.TickCount64;
            focusedAt=0;
            running=false;
            Log.Write($"T100 burst armed id={target}. Four seconds from focus. Escape cancels.");
        }

        private void AdvanceBurst(Rig rig)
        {
            long now=Environment.TickCount64;
            if(rig.Failed || rig.Control.Demo || !rig.Settings.Enabled || !Usable(rig) ||
                !GunnerInput.ObserveBurst(rig.Block,false) ||
                !WeaponLink.Readings.Thermal(rig.Block,out var sample) || sample.Locked)
            { StopBurst("thermal lock, cancellation or loss of access");return; }
            long input=GunnerInput.WatchSample;
            if(input==0)
            {
                if(now-requested>20000)StopBurst("focus timeout");
                return;
            }
            if(now-input>250 || (!running && focusedAt!=0 && now-focusedAt>5000)){StopBurst("stale input");return;}
            if(focusedAt==0)focusedAt=now;
            if(now-focusedAt<4000)return;
            if(!running)rig.PublishPose();
            if(!WeaponLink.Intents.DemoBurst(rig.Block,!running))
            { StopBurst("server stopped");return; }
            if(!running)Log.Write($"T100 burst firing id={rig.Id}");
            running=true;
        }

        private void StopBurst(string reason)
        {
            if(burst is not {} rig)return;
            burst=null;
            WeaponLink.Intents.ReleaseTrigger();
            GunnerInput.Release();
            Log.Write($"T100 burst released id={rig.Id} reason={reason}");
        }
    }
}

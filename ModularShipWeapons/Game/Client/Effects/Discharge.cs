using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static partial class ShotVisuals
{
    internal sealed partial class WeaponEffects
    {
        private void Present(in CombatCue cue,Vector3D origin)
        {
            var dir=WorldPoint(cue.Direction);
            var white=new ColorSRGB(255,255,255);
            float size=VisualLimits.Flash(cue.Size);
            switch(cue.Kind)
            {
                case CueKind.Muzzle:
                    if(flashes>=VisualLimits.Flashes || !sockets.TryGetValue(cue.Source,out var tip))return;
                    origin=tip.Position;
                    dir=WorldTransform.TransformDirection(Vector3.Forward,tip);
                    foreach(ref var shot in live.AsSpan(0,VisualLimits.Transient))
                        if(shot.Type==Art.Muzzle && shot.Handle!=null && clock-shot.Start<.045 &&
                            shot.Source==cue.Source)return;
                    // Native burst already includes its light and the first smoke.
                    // A small unlit gas pulse drifts forward after the flash.
                    var inherited=WorldPoint(cue.Velocity);
                    var profile=DischargeProfile.For(GunnerCamera.Active!=null);
                    Spawn(Art.Muzzle,origin,dir,inherited,size*profile.FlashScale,1,white,.15+.14*size,source:cue.Source);
                    Spawn(Art.Steam,origin,dir,inherited+dir*.7,.024f+.026f*size,
                        1.6f,new ColorSRGB(211,171,126,86),.32+.22*size);
                    break;
                case CueKind.Entry:
                    Spawn(Art.Strike,origin,dir,default,size*.58f,.65f,white,.32);
                    break;
                case CueKind.Exit:
                    Spawn(Art.Spray,origin,dir,default,size*.93f,1.25f,white,.48);
                    break;
                case CueKind.ShellBlast:
                case CueKind.MagazineBlast:
                    Spawn(Art.Blast,origin,dir,default,Math.Clamp((float)cue.Size*.32f,.16f,1.6f),1,white,2.1);
                    break;
            }
        }
    }
}

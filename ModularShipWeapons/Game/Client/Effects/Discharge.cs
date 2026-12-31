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

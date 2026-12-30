using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    private sealed partial class Simulation
    {
        private long episode;
        private void PublishThermal(Piece piece,double capacity,double now)
        {
            var heat=piece.Heat;
            if(!heat.Overheated)piece.EpisodePeak=0;
            else if(piece.EpisodePeak<=0)
            {
                piece.Episode=++episode;
                piece.EpisodePeak=heat.Heat;
            }
            Link.Effects.Publish(piece.At,new(piece.Episode,now,heat.Heat,capacity,piece.EpisodePeak,heat.Overheated){Source=piece.VisualSource});
        }
    }
}

using MSW.Turrets;
using System.Numerics;

namespace ModularShipWeapons.Game;

internal readonly record struct GunnerFrame(long Ticket,Vector3 Point,Vector3 Request,float Yaw,
    float Elevation,float Zoom,double? Range,AmmoReading Ammo,GridSet Contacts,Vector3 Muzzle,Vector3 Vent);

[System.Runtime.CompilerServices.InlineArray(6)]
internal struct GridSet
{
    private OpticalContact first;
}

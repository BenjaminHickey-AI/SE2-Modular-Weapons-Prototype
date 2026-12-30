using System.Globalization;
using MSW.Turrets;
using SE2Core;
using N = System.Numerics;

namespace ModularShipWeapons.Game;

internal interface IGunnerSession
{
    int Active { get; }
    void Burst(int target);
    void Enter(int target, string command);
    void Configure(int id, string command);
    void ReleaseControl(string reason);
}

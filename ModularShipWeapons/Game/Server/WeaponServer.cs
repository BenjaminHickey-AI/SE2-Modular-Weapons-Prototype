using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.Utils;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using SE2Core;
using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    private static readonly Module Primary = ModuleCatalog.Primary;
    private static readonly ConditionalWeakTable<Session,Simulation> Worlds = new();
    private readonly record struct Location(int Grid,Vector3I Min);
    private sealed record Request(Location At,int Gauge,long Until);
    private enum FirePermit { Unavailable, Clear, Obstructed }
    private sealed class Piece(CubeBlockComponent block)
    {
        internal readonly CubeBlockComponent Block = block;
        internal Timing Data=new();
        internal WeaponHeat Heat=>Data.Heat;
        internal Bank? Previous;
        internal double Check;
        internal FirePermit Permit;
        internal TracerWindow Tracer;
        internal Supply? Contributor;
        internal ShotEvent Committed;
        internal double Overflow;
        internal double EpisodePeak;
        internal long Episode;
        internal readonly long VisualSource=ShotQuery.Id(block.Entity.DEntity);
        internal Point3 Intended;
        internal Location At;
    }

    public static void Declare()
    {
        if (!Feature.Offline && !ContentRegistration.TurretRequested) return;
        Feature.Define("MSW powered cooling", f =>
        {
            PumpPower.Declare(f);
            f.Postfix(typeof(Scene),"Tick",typeof(WeaponServer),nameof(Tick),args:[typeof(bool)]);
            f.Postfix(typeof(CubeGridComponent),"BlocksChanged",typeof(WeaponServer),nameof(Changed));
        });
    }

    private static void Changed(CubeGridComponent __instance)
    {
        if (Sessions.Server is {} server && Worlds.TryGetValue(server,out var sim) &&
            sim.Grids.TryGetValue(__instance,out var cache)) cache.Dirty=true;
    }

    private static void Tick(Scene __instance)
    {
        if (Sessions.Server is not { IsUnloading:false } server || !ReferenceEquals(server.Scene,__instance) ||
            !__instance.IsCurrentThreadDCS() || !Worlds.TryGetValue(server,out var sim) ||
            (sim.Link.New.IsEmpty && sim.Link.Edits.IsEmpty && sim.Hot.Count==0 && !sim.Flying && Volatile.Read(ref sim.Pending)==null)) return;
        if(!OfflineWorld.Allows(server)){sim.Release();sim.Link.Triggers.Clear();sim.Link.Bursts.Clear();return;}
        try { sim.Update(server); }
        catch
        {
            sim.Release();
            throw;
        }
    }

    // Registered rigs share one topology per grid. Rebuild on edits or functional transitions.
}

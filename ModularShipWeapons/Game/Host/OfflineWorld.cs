using Keen.Game2.Simulation.RuntimeSystems.CoreScenes;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Services.GameSessions;
using Keen.VRage.Core.Services.Networking;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace ModularShipWeapons.Game;

// Refresh on the engine thread after Sessions.Refresh. World ticks only read the
// resulting pair. A hosted world can be offline, and a local server can be online.
internal static class OfflineWorld
{
    private sealed record Pair(Session Client,Session Server);
    private static volatile Pair? current;
    private static string reason="waiting for local world";
    internal static string Reason=>Volatile.Read(ref reason);

    internal static bool Allows(Session server)=>current is {} pair &&
        ReferenceEquals(pair.Server,server) && ReferenceEquals(Sessions.Server,server) &&
        ReferenceEquals(pair.Client,Sessions.Client) && !server.IsUnloading && !pair.Client.IsUnloading;

    internal static bool IsOffline(IGameSession? game)=>
        game is DummyGameSession {Communication:DummyPeerToPeerSession};

    internal static IGameSession? ReadHost(IHostedGameSessionProvider host)
    {
        var pending=host.HostedGameSession;
        return pending.IsCompleted && pending.TryGetResult(out var game) ? game : null;
    }

    internal static void Clear()=>current=null;

    internal static void Refresh()
    {
        try
        {
            if(Sessions.Client is not {IsUnloading:false} client ||
               Sessions.Server is not {IsUnloading:false} server || ReferenceEquals(client,server) ||
               Singleton<VRageCore>.Instance.Engine?.Scene?.UserObject is not GameCoreScene core)
            { Publish(null,"local world pair unavailable");return; }

            // Read the native hosted session, not the client wrapper or a secure-ID service.
            foreach(Entity entity in core.Entities)
            foreach(var component in entity.Components)
            {
                if(component is IGameSession {IsDedicated:true})
                { Publish(null,"dedicated server");return; }
                if(component is not IHostedGameSessionProvider host)continue;
                if(ReadHost(host) is not {} game)
                { Publish(null,"host session pending");return; }
                Resolve(client,server,game);
                return;
            }
            // Some builds expose the provider on the local client only.
            if(core.GameClient is {} local)
            foreach(var component in local.Components)
            {
                if(component is not IGameSessionProvider provider)continue;
                var pending=provider.GameSession;
                if(!pending.IsCompleted || !pending.TryGetResult(out var game) || game==null)
                { Publish(null,"client session pending");return; }
                Resolve(client,server,game);
                return;
            }
            Publish(null,"no game session provider");
        }
        catch(Exception e){Publish(null,$"session probe failed: {e.GetType().Name} {e.Message}");}
    }

    private static void Resolve(Session client,Session server,IGameSession game)
    {
        if(!IsOffline(game)){Publish(null,$"unsupported session {game.GetType().Name}");return;}
        if(!Allows(server))Publish(new(client,server),"offline (DummyGameSession, local transport)");
    }

    private static void Publish(Pair? pair,string status)
    {
        current=pair;
        if(Interlocked.Exchange(ref reason,status)!=status)Log.Write($"MSW session: {status}");
    }
}

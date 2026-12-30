using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Utils;
using Keen.VRage.Multiplayer.SecureIds;
using SE2Core;

namespace ModularShipWeapons.Game;

// Native IDs are scoped to a terminal interaction. Resolve only an already-issued
// ID in its original single-player context. No new binding or entity ID is created.
internal static class NativeSelection
{
    private sealed record Request(EntityId Id,long Until);
    private sealed record Answer(EntityId Id,long Until,(int Grid,int X,int Y,int Z) Position);
    private sealed class Mailbox
    {
        public Request? Pending;
        public Answer? Latest;
        public string? LastStatus;
    }
    private static readonly ConditionalWeakTable<Session,Mailbox> Mailboxes=new();

    public static void Declare() => Feature.Define("MSW native panel selection", f =>
        f.Postfix(typeof(Scene),"Tick",typeof(NativeSelection),nameof(AfterTick),args:[typeof(bool)]));

    // Called by the UI timer. A different selection never inherits the previous answer.
    internal static (int Grid,int X,int Y,int Z)? Resolve(EntityId id)
    {
        if(id.EntityGuid==Guid.Empty || Sessions.Server is not {IsUnloading:false} server ||
            Sessions.Client is not {IsUnloading:false}) return null;
        var box=Mailboxes.GetValue(server,static _=>new());
        long now=Environment.TickCount64;
        Interlocked.Exchange(ref box.Pending,new Request(id,now+750));
        var answer=Volatile.Read(ref box.Latest);
        return answer!=null && answer.Id.Equals(id) && now<answer.Until ? answer.Position : null;
    }

    private static void AfterTick(Scene __instance)
    {
        if(Sessions.Server is not {IsUnloading:false} server || !ReferenceEquals(__instance,server.Scene) ||
            !__instance.IsCurrentThreadDCS() || !Mailboxes.TryGetValue(server,out var box) ||
            Volatile.Read(ref box.Pending)==null || Interlocked.Exchange(ref box.Pending,null) is not {} query) return;
        Answer? answer=null;
        string status="context unavailable";
        try
        {
            if(query.Until<Environment.TickCount64 || !OfflineWorld.Allows(server))return;
            // Use only an existing context for the native ID. The service may
            // be registered under an interface slot on the hosted server.
            ISecureEntityIds? ids=null;
            foreach(var component in server.SessionComponents.Components)
                if(component is ISecureEntityIds service){ids=service;break;}
            if(ids==null){status="secure ID service unavailable";return;}
            if(ids.TryGetContextForEntityId(query.Id) is not {} context)return;
            status="block unavailable";
            var entity=ids.TryGetEntity(query.Id,context);
            if(entity==null || !ReferenceEquals(entity.Scene,__instance) ||
                entity.TryGet<CubeBlockComponent>() is not {IsDestroyed:false} block ||
                block.Grid==null || !block.Grid.Entity.Data.TryGet<GridIdData>(out var grid) || grid.Id<0) return;
            var p=block.AABB.Min;
            answer=new(query.Id,Environment.TickCount64+750,(grid.Id,p.X,p.Y,p.Z));
            status="resolved";
        }
        catch(Exception e){status=e.GetType().Name;}
        finally
        {
            Volatile.Write(ref box.Latest,answer);
            if(status!=box.LastStatus)
            {
                box.LastStatus=status;
                Log.Write("MSW native panel selection "+status);
            }
        }
    }
}

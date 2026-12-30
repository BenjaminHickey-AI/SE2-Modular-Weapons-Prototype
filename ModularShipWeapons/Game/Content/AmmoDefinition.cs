using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.WorldObjects.Shared;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static class AmmoDefinition
{
    internal static readonly Guid Id = new("7f245d06-1468-4144-a7c3-859fd3acdaba");
    internal static readonly Guid[] Ids=[Id,new("90279206-088a-4e70-afce-2b5b9d683dcc"),new("eca59b93-8b40-4a12-a625-976e13ecab15")];
    internal static readonly Guid[] LoadedIds=[
        new("e5a66c19-a880-462a-ae05-c05c510dbbe1"),
        new("e5a66c19-a880-462a-ae05-c05c510dbbe2"),
        new("e5a66c19-a880-462a-ae05-c05c510dbbe3")];
    internal static readonly string[] Icons=["AmmoAP","AmmoHE","AmmoTracer"];
    internal static readonly string[] Names=["MSW Armor Piercing","MSW High Explosive","MSW Tracer"];
    private static bool Enabled => Flags.Ammo;

    internal static void Append(string gameDir, Dictionary<Guid, BlockRecipe.Item> package)
    {
        var bytes = File.ReadAllBytes(Path.Combine(gameDir, "..", "GameData", "Vanilla", "Content",
            "Items", "Ammo", "GatlingAmmoItem", "ItemGatlingAmmo.def"));
        if (Convert.ToHexString(SHA256.HashData(bytes)) != "87D7A1DBFED85E705E57E201D70D58EA8F0A65C79E63BDED4580C04CC7D34B98")
            throw new InvalidDataException("Recheck MSW package template for this installation.");
        var doc = JsonNode.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'))!;
        var value = doc["$Value"]!;
        var template = Guid.Parse(value["Guid"]!.GetValue<string>());
        value["Flags"]="Stackable, Divisible";
        value["IsRareLoot"] = false;
        value["ExplosiveRisk"] = 0;
        string[] purpose=["Armor penetration","Explosive payload","Tracking fire"];
        for(int i=0;i<Ids.Length;i++)
        {
            value["Guid"]=Ids[i].ToString("D");
            value["Icon"]=MenuIcons.Handle(Icons[i]);
            value["DisplayName"]=Names[i];
            value["Description"]=$"{purpose[i]} • 1,000 units per package for MSW autoloaders. Live rounds can damage grids.";
            package.Add(Ids[i],new(template,Encoding.UTF8.GetBytes(doc.ToJsonString())));
            value["Guid"]=LoadedIds[i].ToString("D");
            value["DisplayName"]=Names[i]+" (loaded)";
            value["Description"]="Internal magazine balance for world saves.";
            package.Add(LoadedIds[i],new(template,Encoding.UTF8.GetBytes(doc.ToJsonString())));
        }
    }

    private sealed record Request(Session Client, Session Server, IdentityId Player, int Kind, long Until, string Ticket);
    private static Request? pending;
    public static void Declare()
    {
        if (!Feature.Offline && (!ContentRegistration.TurretRequested || !Enabled)) return;
        MagazineSave.Declare();
        NativeDamage.Capture=WeaponServer.CaptureMagazine;
        NativeDamage.Declare();
        Feature.Define("MSW Creative item test", f =>
            f.Postfix(typeof(Scene), "Tick", typeof(AmmoDefinition), nameof(AfterTick), args: [typeof(bool)]));
    }

    private static void Decline(string ticket,string reason) =>
        Log.Write($"MSW grant {ticket} declined: {reason}");

    // The controller stack can contain tools above the player. Test seating separately.
    internal static void RequestOne(string nonce)
    {
        var fields=nonce.Split(' ');
        if(!Guid.TryParseExact(fields[0],"D",out _) || fields.Length>2)return;
        var ticket=fields[0][..8];
        try
        {
            var kind=fields.Length==1 ? 0 : fields[1] switch { "AP"=>0,"HE"=>1,"Tracer"=>2,_=>-1 };
            var permit=Log.Path+".ammo-once";
            if(kind<0 || !File.Exists(permit) || File.ReadAllText(permit)!=nonce)
            { Decline(ticket,"invalid one-use permit");return; }
            var age=DateTime.UtcNow-File.GetLastWriteTimeUtc(permit);
            File.Delete(permit);
            if(!Enabled){Decline(ticket,"ammo flag missing");return;}
            if(age.TotalSeconds is <0 or >10){Decline(ticket,"permit expired");return;}
            if(Sessions.Client is not {IsUnloading:false} client || Sessions.Server is not {IsUnloading:false} server)
            { Decline(ticket,"local client/server pair unavailable");return; }

            var players=client.SessionComponents.TryGet<ClientPlayersSessionComponent>();
            if(players?.LocalPlayerController is not {} controller || !players.LocalPlayerIdentity.IsValid())
            { Decline(ticket,"local controller or player identity unavailable");return; }
            var life=controller.GetBottomControllable()?.Entity.TryGet<CharacterLifeComponent>()
                ?? controller.GetTopControllable()?.Entity.TryGet<CharacterLifeComponent>();
            if(life==null)
                foreach(var layer in controller.IterateControllables())
                    if(layer.Entity.TryGet<CharacterLifeComponent>() is {} character){life=character;break;}
            if(life==null || life.Entity.Scene!=client.Scene)
            { Decline(ticket,"no character in local control stack");return; }
            if(!life.IsAlive){Decline(ticket,"local character is dead");return;}
            if(life.Entity.TryGet<SeatableComponent>() is not {} seat)
            { Decline(ticket,"client seat state unavailable");return; }
            if(seat.CurrentSeat!=null){Decline(ticket,"leave the seat first");return;}
            if(Interlocked.CompareExchange(ref pending,new(client,server,players.LocalPlayerIdentity,
                kind,Environment.TickCount64+2000,ticket),null)!=null)Decline(ticket,"another request pending");
        }
        catch(Exception e){Decline(ticket,$"client validation {e.GetType().Name}: {e.Message}");}
    }

    private static void AfterTick(Scene __instance)
    {
        var job=Volatile.Read(ref pending);
        if(job==null)return;
        if(Environment.TickCount64>job.Until || !ReferenceEquals(job.Server,Sessions.Server) ||
            !ReferenceEquals(job.Client,Sessions.Client) || job.Client.IsUnloading || job.Server.IsUnloading)
        {
            if(ReferenceEquals(Interlocked.CompareExchange(ref pending,null,job),job))
                Decline(job.Ticket,"session changed or server tick timed out");
            return;
        }
        if(job.Server.Scene!=__instance || !__instance.IsCurrentThreadDCS() ||
            !ReferenceEquals(Interlocked.CompareExchange(ref pending,null,job),job))return;
        try { Grant(job); }
        catch(Exception e){Log.Write($"MSW grant {job.Ticket} error: {e.GetType().Name}: {e.Message}. Check inventory before retrying.");}
    }

    private static void Grant(Request job)
    {
        var components=job.Server.SessionComponents;
        if(!OfflineWorld.Allows(job.Server))
        { Decline(job.Ticket,$"offline single-player session required ({OfflineWorld.Reason})");return; }
        if(components.TryGet<GameModeSessionComponent>()?.CreativeGlobal!=true)
        { Decline(job.Ticket,"global Creative mode required");return; }
        if(!Singleton<DefinitionManager>.Instance.TryGetDefinition(Ids[job.Kind],out Definition? d) || d is not ItemDefinition item)
        { Decline(job.Ticket,$"{Names[job.Kind]} definition missing");return; }

        Entity? target=null;
        foreach(var entity in job.Server.GetEntitiesOfType<CharacterLifeComponent>())
        {
            if(entity.TryGet<CharacterLifeComponent>() is not {IsAlive:true} ||
               entity.TryGet<OwnershipComponent>() is not {} owner || !owner.Owner.Equals(job.Player))continue;
            if(target!=null){Decline(job.Ticket,"multiple living characters owned by local player");return;}
            target=entity;
        }
        if(target==null){Decline(job.Ticket,"no living server character owned by local player");return;}
        if(target.TryGet<SeatableComponent>() is not {CurrentSeat:null})
        { Decline(job.Ticket,"server character seated or seat state unavailable");return; }
        if(target.TryGet<InventoryComponent>(StringId.Get("Inventory")) is not {} inventory)
        { Decline(job.Ticket,"main character inventory unavailable");return; }
        var before=inventory.CountItem(item);
        var result=inventory.AddItem(new ItemStack(item,1),allowPartial:false);
        var after=inventory.CountItem(item);
        var outcome=after.RawValue-before.RawValue==1_000_000 ? "confirmed +1" : "unconfirmed; check capacity and inventory";
        Log.Write($"MSW grant {job.Ticket} {Names[job.Kind]} {outcome} (before={before}, after={after}, native={result})");
    }
}

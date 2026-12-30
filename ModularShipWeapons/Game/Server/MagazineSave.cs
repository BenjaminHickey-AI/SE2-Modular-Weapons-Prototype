using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

// Keep loaded balances in the same world snapshot as the loader cargo. Private
// stack definitions exist only in builders, never in selectable cargo or recipes.
internal static class MagazineSave
{
    private static Guid[] Ids=>AmmoDefinition.LoadedIds;
    private sealed class Entry
    {
        internal readonly MagazineBalance Balance=new();
        internal readonly ItemDefinition?[] Definitions=new ItemDefinition?[3];
    }
    private static readonly ConditionalWeakTable<InventoryComponent,Entry> Entries=new();
    private static Feature? feature;

    internal static void Declare()=>feature=Feature.Define("MSW magazine persistence",f=>
    {
        f.Prefix(typeof(InventoryComponent),"Init",typeof(MagazineSave),nameof(Read),args:[typeof(InventoryObjectBuilder)]);
        f.Postfix(typeof(InventoryComponent),"Serialize",typeof(MagazineSave),nameof(Write),args:[typeof(InventoryObjectBuilder)]);
    });

    internal static MagazineBalance? Balance(InventoryComponent inventory)=>
        feature?.On==true ? Entries.GetValue(inventory,static _=>new()).Balance : null;

    internal static MagazineBalance? Bind(InventoryComponent inventory,RoundKind type)
    {
        if(feature?.On!=true)return null;
        var entry=Entries.GetValue(inventory,static _=>new());
        int i=(int)type;
        if(entry.Definitions[i]==null)
        {
            if(!Singleton<DefinitionManager>.Instance.TryGetDefinition(Ids[i],out Definition? d) || d is not ItemDefinition item)
                return null;
            entry.Definitions[i]=item;
        }
        return entry.Balance;
    }

    private static void Read(InventoryComponent __instance,ref InventoryObjectBuilder __0)
    {
        Entries.Remove(__instance);
        if(__0?.Items is not {Count:>0} items)return;
        Entry? entry=null;
        foreach(var stack in items)
        {
            if(stack.Definition==null)continue;
            int i=Array.IndexOf(Ids,stack.Definition.Guid);
            if(i<0)continue;
            entry??=new();
            entry.Definitions[i]=stack.Definition;
            entry.Balance.Restore((RoundKind)i,checked(entry.Balance[(RoundKind)i]+(int)(stack.Amount.RawValue/1000)));
        }
        if(entry==null)return;
        // The caller may reuse its builder. Only the native Init argument loses the markers.
        var cargo=new InventoryObjectBuilder {Items=new(items),DynamicFilter=__0.DynamicFilter,IsLootGenerated=__0.IsLootGenerated};
        cargo.Items.RemoveAll(static s=>s.Definition!=null && Array.IndexOf(Ids,s.Definition.Guid)>=0);
        Entries.AddOrUpdate(__instance,entry);
        __0=cargo;
    }

    private static void Write(InventoryComponent __instance,InventoryObjectBuilder __0)
    {
        if(!Entries.TryGetValue(__instance,out var entry))return;
        __0.Items??=new();
        __0.Items.RemoveAll(static s=>s.Definition!=null && Array.IndexOf(Ids,s.Definition.Guid)>=0);
        for(int i=0;i<Ids.Length;i++)
        {
            int units=entry.Balance[(RoundKind)i];
            if(units>0)__0.Items.Add(new(){Definition=entry.Definitions[i]!,Amount=(FixedPoint)(units/1000m)});
        }
    }
}

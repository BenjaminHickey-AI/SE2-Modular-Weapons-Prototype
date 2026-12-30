using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;

namespace MSW.Turrets;

public static class InspectorSelection
{
    public static bool Accept(long expected,long current,PanelSettings before,PanelSettings live,long ageMs) =>
        expected>0 && expected==current && before==live && ageMs is >=0 and <=5000;

    // Never bind by display text or row index. A missing secure ID only permits
    // a unique definition on both sides of the same scoped snapshot.
    public static int NativeIndex<T>(T[] rows,Guid definition,(int Grid,int X,int Y,int Z)? location,
        int nativeMatches,Func<T,Guid> type,Func<T,(int Grid,int X,int Y,int Z)> position)
    {
        if(location==null && (definition==Guid.Empty || nativeMatches!=1))return -1;
        int match=-1;
        for(int i=0;i<rows.Length;i++)
        {
            if(location.HasValue && position(rows[i])!=location.Value)continue;
            if(definition!=Guid.Empty && type(rows[i])!=definition)continue;
            if(match>=0)return -1;
            match=i;
        }
        return match;
    }

    // Mechanical attachment is independent of functional state. The network decides activation.
    public static bool Attached(PlacedPart head,PlacedPart upgrade)
    {
        if(head.Grid!=upgrade.Grid || ComponentCatalog.Current.ByKey.GetValueOrDefault(head.Key) is not { Turret: not null } turret ||
            !ModuleCatalog.ByKey.TryGetValue(upgrade.Key,out var m) || m.Part.Type!=Kind.Upgrade)return false;
        var input=upgrade.WorldSocket(m.Part.Ports.Single());
        foreach(var socket in turret.Part.Ports)
        {
            if(socket.Role!=Role.Ring)continue;
            var output=head.WorldSocket(socket);
            if(output.Cell+output.Normal==input.Cell && output.Normal==-input.Normal && output.Accepts(input))return true;
        }
        return false;
    }
}

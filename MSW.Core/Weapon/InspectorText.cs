using ModularShipWeapons.Core.Adapter;

namespace MSW.Turrets;

public static class InspectorText
{
    public static string Stats(WeaponStats s)
    {
        var a=s.Effective;
        return $"Traverse {a.TraverseSpeed:0.#}°/s   Elevation {a.ElevationSpeed:0.#}°/s\n"+
            $"Durability {s.Durability:P0}   Active upgrades {s.Installed.Length}/{s.Profile.SocketCount}\n"+
            (s.Unsupported?"Insufficient barrel support. Shorten the barrel or add support.\n":"");
    }
    public static string UpgradeInfo(Upgrade u,WeaponStats? s,bool attached)
    {
        int n=s?.Installed.Count(x=>x==u)??0;
        var t=s?.Rules??Tuning.T100;
        var effect = WeaponStats.Upgrades[(int)u].Effects.Single();
        var amount = WeaponStats.Amount(effect,s?.Rules);
        string Effect(int k) => effect.Stacking switch
        {
            Stacking.PoweredMultiplicative=>$"{1-Math.Pow(1-amount,k):P2} powered reduction",
            Stacking.Additive=>$"+{(float)amount*k} m",
            Stacking.Multiplicative=>$"{1-Math.Pow(amount,k):P1} less recoil",
            _=>"+"+(amount*Math.Pow(k,t.Exponent)).ToString("P1")
        };
        return (attached && n>0 ? "Active" : "Inactive — check the ring connection and repair damage")+
            $"\nPer upgrade {Effect(1)}\nCombined effect ({n} active) {Effect(n)}";
    }
}

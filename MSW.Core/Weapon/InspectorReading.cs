namespace MSW.Turrets;

// Immutable text snapshot shared by the server and the selected block panel.
public readonly record struct InspectorReading(string Summary,string Details)
{
    public static int ReadyShots(IEnumerable<Feed> feeds,int cost) =>
        feeds.Sum(f=>f.Prepared/cost);

    public static string Overview(Rates available,double recoil,double recoilCapacity,
        double heat,double heatCapacity,int shots,int loaded,int capacity) =>
        $"Sustained RPM   {available.Active(FireMode.Sustained):0.#}\n"+
        $"Recoil   {recoil:0.#} / {recoilCapacity:0} RU\n"+
        $"Heat   {heat:0.#} / {heatCapacity:0} HU\n"+
        $"Ammo loaded   {loaded} / {capacity} units\n"+
        $"{shots} {(shots==1 ? "shot" : "shots")} ready";

    public static string Condition(Recovery state,string? denial,bool waiting,bool hasLoader,
        bool ready,bool loading)
    {
        if(denial!=null)return denial;
        if(!hasLoader)return "Connect a loader and magazine";
        if(waiting)return "Check loader availability";
        if(state==Recovery.Cooling)return "Overheated";
        if(!ready && !loading)return "Out of ammo";
        if(state==Recovery.FullReload)return "Waiting for reload and cooling";
        return ready ? "Ready" : "Reloading";
    }
}

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Keen.VRage.Core.Game.Systems;
using SE2Core;

namespace ModularShipWeapons.Game;

// Timing and selection only. Cargo and loaded balances belong to the native world snapshot.
// Serialize writes behind reads so a quick reconnect sees the previous session's final checkpoint.
internal sealed class CycleStore
{
    private static readonly ConditionalWeakTable<Session,CycleStore> Stores=new();
    private static readonly object Gate=new();
    private static Task tail=Task.CompletedTask;
    private readonly ConcurrentDictionary<string,string> records=new();
    private volatile string? path;
    private volatile bool loading;
    private int queued;
    internal static CycleStore For(Session server)=>Stores.GetValue(server,static _=>new());
    internal static void Bind(Session server,string name)
    {
        var store=For(server);
        var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
        var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceEngineers2","ModularShipWeapons","Cycles",key+".json");
        store.loading=true;
        lock(Gate)tail=tail.ContinueWith(_=>
        {
            try
            {
                if(File.Exists(file))
                    foreach(var entry in JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(file))??new())
                        store.records.TryAdd(entry.Key,entry.Value);
            }
            catch(Exception e){Log.Write($"MSW cycle read: {e.Message}");}
            finally {store.path=file;store.loading=false;}
        },TaskScheduler.Default);
    }
    internal bool Ready=>!loading;
    internal T Read<T>(string key) where T:class,new()
    {
        if(records.TryGetValue(key,out var data))
            try{return JsonSerializer.Deserialize<T>(data)??new();}
            catch(JsonException){Log.Write("MSW invalid timing record");}
        return new();
    }
    internal bool Update<T>(string key,T state)
    {
        var data=JsonSerializer.Serialize(state);
        if(records.GetValueOrDefault(key)==data)return false;
        records[key]=data;
        return true;
    }
    internal void Flush()
    {
        if(path is not {} file || Interlocked.Exchange(ref queued,1)!=0)return;
        lock(Gate)tail=tail.ContinueWith(_=>
        {
            try
            {
                Interlocked.Exchange(ref queued,0);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file+".tmp",JsonSerializer.Serialize(records));
                File.Move(file+".tmp",file,true);
            }
            catch(Exception e){Log.Write($"MSW cycle write: {e.Message}");}
        },TaskScheduler.Default);
    }
}

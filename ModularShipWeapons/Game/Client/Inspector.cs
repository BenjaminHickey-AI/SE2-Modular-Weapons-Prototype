using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Utils;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class WeaponClient
{
    private sealed partial class World
    {
        private static long serial;
        private sealed record Identity(long Id,string Grid,Cell At,Rotation? R);
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<CubeBlockComponent,Identity> identities=new();
        private static readonly Module Primary=ModuleCatalog.Primary;
        private readonly Network inspector=new(ModuleCatalog.ById.Values.Select(m=>m.Part).Append(ProductionCatalog.Primary));
        private sealed record View(long Id,Module Definition,PlacedPart Part,CubeBlockComponent Block,RigSet.Rig? Rig);
        private readonly Dictionary<CubeBlockComponent,View> views=new(ReferenceEqualityComparer.Instance);
        private long nextPanel;
        public void PanelTick()
        {
            long now=Environment.TickCount64;
            if(now<nextPanel)return;
            if(!PanelBridge.Active)
            {
                if(views.Count>0)
                {
                    foreach(var v in views.Values)inspector.Remove(v.Part.Id);
                    inspector.Flush();
                    views.Clear();
                    PanelBridge.Clear();
                }
                return;
            }
            nextPanel=now+350;
            var changes=PanelBridge.Take();
            try
            {
                var set=rigs;
                var terminal=PanelBridge.Interaction;
                var targetGrid=terminal?.Scene==client && terminal!=null ?
                    terminal.TryGet<CubeBlockComponent>()?.Grid?.Entity ?? terminal.TryGet<Keen.Game2.Simulation.WorldObjects.CubeGrids.CubeGridComponent>()?.Entity : null;
                var seen=new HashSet<CubeBlockComponent>(ReferenceEqualityComparer.Instance);
                foreach(var batch in modules.Values.Append(Spine))
                foreach(var b in batch.visuals.Keys)
                {
                    if(!GunnerInput.CanInspect(b) || !b.Grid.Entity.Data.TryGet<GridIdData>(out var grid) || grid.Id<0)continue;
                    if(targetGrid!=null && !ReferenceEquals(targetGrid,b.Grid.Entity))continue;
                    var def=b.Definition.Guid==Primary.Id?Primary:ModuleCatalog.ById[b.Definition.Guid];
                    var old=views.GetValueOrDefault(b);
                    identities.TryGetValue(b,out var identity);
                    var id=identity?.Id??Interlocked.Increment(ref serial);
                    var p=BlockReader.Observe(b,def,id.ToString()) with {Grid=grid.Id.ToString()};
                    if(identity!=null && (identity.Grid!=p.Grid || identity.At!=p.At || identity.R!=p.R))
                    {
                        if(old!=null)inspector.Remove(old.Part.Id);
                        id=Interlocked.Increment(ref serial);
                        p=p with {Id=id.ToString()};
                    }
                    if(identity?.Id!=id)identities.AddOrUpdate(b,new(id,p.Grid,p.At,p.R));
                    seen.Add(b);
                    inspector.Put(p);
                    views[b]=new(id,def,p,b,set?.Find(b));
                }
                foreach(var b in views.Keys.Where(b=>!seen.Contains(b)).ToArray())
                {
                    inspector.Remove(views[b].Part.Id);
                    views.Remove(b);
                }
                inspector.Flush();
                var index=views.Values.ToDictionary(v=>v.Part.Id);
                foreach(var edit in changes)
                {
                    try
                    {
                        if(set==null || !index.TryGetValue(edit.Binding.Id.ToString(),out var v) || v.Rig==null ||
                           !edit.Matches(v.Id,v.Rig.Settings,Environment.TickCount64))
                            throw new InvalidOperationException("Selection expired");
                        set.Execute(v.Rig,edit);
                    }
                    catch(Exception e){ Log.Write("MSW panel edit "+e.Message); edit.Binding.Message="Select the weapon again and retry."; }
                }
                var plugs=index.Values.Where(v=>v.Definition.Part.Type==Kind.Upgrade)
                    .ToLookup(v=>(v.Part.Grid,v.Part.WorldSocket(v.Definition.Part.Ports.Single()).Cell));
                var mounted=new Dictionary<long,View>();
                foreach(var root in index.Values.Where(v=>v.Rig!=null))
                foreach(var port in root.Definition.Part.Ports.Where(p=>p.Role==Role.Ring))
                {
                    var socket=root.Part.WorldSocket(port);
                    foreach(var plug in plugs[(root.Part.Grid,socket.Cell+socket.Normal)])
                        if(InspectorSelection.Attached(root.Part,plug.Part)) mounted[plug.Id]=root;
                }
                var installed=mounted.ToLookup(k=>k.Value.Id,k=>index[k.Key.ToString()]);
                var parents=inspector.Graphs.Values.SelectMany(g=>g.Active.Select(id=>(id,g))).ToLookup(x=>x.id,x=>x.g);
                PanelBridge.Publish(index.Values.OrderBy(v=>v.Id).Select(v=>
                {
                    var links=parents[v.Part.Id];
                    var g=inspector.Graphs.GetValueOrDefault(v.Part.Id)??(links.Count()==1?links.First():null);
                    var parent=g==null?mounted.GetValueOrDefault(v.Id):index[g.Root];
                    var s=parent?.Rig?.Control.Stats;
                    var component=ComponentCatalog.Current.ById[v.Definition.Id];
                    string label=Label(v);
                    string summary="";
                    string info="";
                    string diagnostic=$"cell={v.Part.At} functional={v.Part.Functional}";
                    if(g!=null)
                    {
                        diagnostic+=$" Primary {g.Primary.Length} Secondary {g.Branches.Sum(x=>x.Length)} Branches {g.Branches.Length} Loaders {g.Feeds.Count} Magazines {g.Feeds.Sum(x=>x.Value.Length)} Cooling {g.Coolers.Length} Absorbers {g.Absorbers.Length}";
                        foreach(var i in g.Issues.Take(6))diagnostic+=$" #{i.Part} {i.Port} {i.Reason} {i.Other}";
                    }
                    bool connected=g?.Safe==true && v.Part.Functional;
                    if(v.Rig!=null && s!=null)
                    {
                        var status=WeaponLink.Readings.Status(v.Block);
                        summary=status.Summary;
                        info=status.Details;
                        info+="\nCooling\n"+WeaponLink.Readings.Describe(v.Block,s.Geometry.Gauge,connected?g!.Coolers.Length:0);
                        info+=$"\nBarrel   {s.Geometry.Gauge} mm   {s.Geometry.Length:0.##} m\n";
                        info+=WeaponLink.Readings.AccuracyInfo(v.Block,installed[v.Id].Count(x=>ComponentCatalog.Current.ById[x.Definition.Id].Power?.Demand==PowerDemand.WhileFiring),s);
                        info+=InspectorText.Stats(s);
                        info+=$"Free sockets {Math.Max(0,s.Profile.SocketCount-installed[v.Id].Count())}\n";
                    }
                    else if(component.Absorber is {} buffer)
                    {
                        var pair=g?.Absorbers.FirstOrDefault(x=>x.Box==v.Part.Id);
                        if(pair==null)
                        {
                            summary="Inactive   No recoil absorption";
                            info="Align the long side with two consecutive working spines on the same weapon.\n";
                        }
                        else
                        {
                            summary=$"+{buffer.Capacity} RU   +{buffer.Rate} RU/s";
                            info="Both supports connected   No power required\n";
                            diagnostic+=$" supports={pair.First},{pair.Second}";
                        }
                    }
                    else switch(v.Definition.Part.Type)
                    {
                        case Kind.Loader:
                            if(connected && g!.Feeds.TryGetValue(v.Part.Id,out var mags) && mags.Length>0)
                            {
                                var loader=WeaponLink.Readings.Status(v.Block);
                                summary=loader.Summary;
                                info=loader.Details+$"Connected magazines {mags.Length}\n";
                            }
                            else summary="Connect a loader to a spine and at least one magazine";
                            break;
                        case Kind.Magazine:
                            summary=connected ? $"+{component.Magazine!.CapacityUnits:N0} units of ammo capacity" : "Connect to a loader or magazine stack";
                            break;
                        case Kind.Cooler:
                            summary=connected ? $"Cooling   +{component.Cooler!.HeatPerSecond:0} HU/s at full power" : "Connect the pump to a spine";
                            if(connected && parent!=null && s!=null)
                                info="Weapon totals\n"+WeaponLink.Readings.Describe(parent.Block,s.Geometry.Gauge,g!.Coolers.Length);
                            break;
                        case Kind.Upgrade:
                            var u=(Upgrade)component.Upgrade!.DisplayOrder;
                            bool active=connected && g!.Upgrades.Contains(v.Part.Id);
                            info=u==Upgrade.FireControlComputer ? WeaponLink.Readings.ComputerInfo(v.Block,active) :
                                InspectorText.UpgradeInfo(u,s,active);
                            info+="\n";
                            break;
                    }
                    if(!v.Part.Functional)summary="Offline   Repair or enable this block\n"+summary;
                    if(g!=null && !g.Safe)info="Check for overlapping or shared connections.\n"+info;
                    if(v.Rig==null)info+=parent==null?"No weapon connected\n":"Weapon   "+Label(parent)+"\n";
                    if(g!=null && (v.Rig!=null || v.Definition.Part.Type is Kind.Primary or Kind.Secondary))
                        info+=$"\nConnected blocks\nPrimary {g.Primary.Length}   Secondary {g.Branches.Sum(x=>x.Length)}   Branches {g.Branches.Length}\n"+
                            $"Loaders {g.Feeds.Count}   Magazines {g.Feeds.Sum(x=>x.Value.Length)}\nPumps {g.Coolers.Length}   Absorbers {g.Absorbers.Length}";
                    return new PanelRow(v.Id,label,summary.Trim(),info.Trim(),diagnostic,parent?.Id??0,v.Rig?.Settings,s?.SupportedLength??0,v.Definition.Id,
                        (int.Parse(v.Part.Grid),v.Block.AABB.Min.X,v.Block.AABB.Min.Y,v.Block.AABB.Min.Z),v.Rig==null?null:WeaponLink.Readings.Mode(v.Block));
                }).ToArray());
            }
            catch(Exception e)
            {
                PanelBridge.Clear();
                PanelBridge.Status="Reopen the panel to refresh weapon details.";
                Log.Write("MSW inspector "+e.Message);
                nextPanel=now+3000;
            }
        }
        private static string Label(View v)=>v.Rig?.Settings.Name ?? v.Definition.Name;
    }
}

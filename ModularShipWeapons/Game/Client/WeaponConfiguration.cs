using System.Collections.Immutable;
using System.Globalization;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.Render;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Contracts;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class WeaponClient
{
    private sealed partial class RigSet
    {
        private readonly BarrelCache<RuntimeModel> barrels = new(32,allowLiveOverflow:true);
        private RenderContracts? currentContracts;

        private static RuntimeModel UploadBarrel(RenderContracts contracts, BarrelKey key, TurretProfile profile)
        {
            var data=BarrelMesh.BuildFor(profile,key.Geometry.Gauge,key.Geometry.Length,key.Section);
            var mesh=Pack(data, Material("cb933a73-bce4-4224-a7d8-c5083935dac8"),
                Material("d74fe97a-dbf1-4b0f-8e1b-90f6fa3b1b27"), reverseWinding:true);
            RuntimeModel model;
            try { model=contracts.CreateRuntimeModel(mesh,RenderRuntimeDataType.Debug); }
            catch { mesh.Dispose(); throw; }
            if (!model.IsValid) throw new InvalidOperationException("Barrel upload failed");
            return model;
        }

        public void Configure(int id,string command)
        {
            var rig=rigs.Values.FirstOrDefault(r=>r.Id==id);
            if (rig==null || rig.Failed || currentContracts==null) return;
            try
            {
                rig.Refresh(this,currentContracts,true);
                if (command=="stats") { rig.Report(this); return; }
                var tokens=command.Split(' ');
                var current=rig.Control.Stats;
                int gauge=current.Requested.Gauge;
                float length=current.Requested.Length;
                if(tokens.Length!=3 ||
                    (tokens[1]!="-" && !int.TryParse(tokens[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out gauge)) ||
                    (tokens[2]!="-" && !float.TryParse(tokens[2],NumberStyles.Float,CultureInfo.InvariantCulture,out length)))
                    throw new ArgumentException("Invalid gauge or length");
                var requested=new BarrelSpec(gauge,length);
                if(!current.Rules.Accepts(requested,current.SupportedLength))
                    throw new ArgumentException($"Use 25-100 mm and 1-{current.SupportedLength} m in 0.25 m steps");
                if (rig.Control.Demo) throw new InvalidOperationException("Stop demo before changing geometry");
                rig.Change(this,currentContracts,requested);
                rig.Restored=true;
                rig.Settings=rig.Settings with {Gauge=gauge,Length=length};
                var saved=BarrelStore.Save(rig.Block,rig.Settings);
                Log.Write($"T100 id={id} settings queued={saved}");
                rig.Report(this);
            }
            catch(Exception ex){ Log.Write($"T100 id={id} request rejected: {ex.Message}"); }
        }

        internal sealed partial class Rig
        {
            internal AimLimits Baseline=TurretProfile.For(module.Id).Limits;
            internal bool Restored;
            private BarrelKey? lease;
            private BarrelCache<RuntimeModel>? owner;
            private long nextCheck, nextLoad;
            private bool sampled, previousFunctional, readFailed;
            private readonly record struct Sample(CubeBlockComponent? Block, bool Functional, Vector3I Min, Vector3I Right, Vector3I Up);
            private readonly Sample[] previous=new Sample[TurretProfile.For(module.Id).SocketCount];
            private PlacedPart? head;
            private Vector3I lastMin;
            private int lastRight,lastUp;
            private Cell[]? targets;

            public void Recalculate(BarrelSpec requested,ImmutableArray<Upgrade> installed)
            {
                var stats=WeaponStats.CalculateFor(Profile,requested,installed,Baseline);
                Control.Configure(stats);
                Aim.Configure(stats);
            }

            public void PublishPose()
            {
                var p=Control.Pose;
                var origin=basis*Local(p.Cradle);
                var tip=System.Numerics.Vector3.Transform(Control.Stats.Geometry.LocalMuzzle,p.Cradle);
                var muzzle=basis*Local(p.Cradle with {Translation=tip});
                WeaponLink.Intents.Track(Block,Control.Stats.Geometry.Gauge,Control.Stats.Geometry.Length,Settings.Enabled,origin.Position,muzzle.Position,Settings.TracerRgb);
            }

            public void Refresh(RigSet set,RenderContracts contracts,bool force=false)
            {
                long now=Environment.TickCount64;
                if(!force && now<nextCheck) return;
                nextCheck=now+250;
                if(Block.IsDestroyed || Block.Grid==null) return;
                try
                {
                    if(GunnerInput.CanInspect(Block))
                        PublishPose();
                    var orientation=Block.BlockOrientation;
                    if(head==null || lastMin!=Block.AABB.Min || lastRight!=(int)orientation.Right || lastUp!=(int)orientation.Up)
                    {
                        head=BlockReader.Observe(Block,module,"root");
                        lastMin=Block.AABB.Min;
                        lastRight=(int)orientation.Right;
                        lastUp=(int)orientation.Up;
                        sampled=false;
                        targets=module.Part.Ports.Where(p=>p.Role==Role.Ring)
                            .Select(p=>head.WorldSocket(p)).Select(p=>p.Cell+p.Normal).ToArray();
                    }
                    bool functional=BlockReader.Live(Block);
                    bool changed=!sampled || functional!=previousFunctional;
                    for(int i=0;i<previous.Length;i++)
                    {
                        var at=targets![i];
                        var b=Block.Grid.CubeBlockStorage.TryGetCubeBlock(new Vector3I(at.A,at.B,at.C));
                        Sample sample=default;
                        if(b!=null && !b.IsDestroyed && ModuleCatalog.ById.TryGetValue(b.Definition.Guid,out var module)
                            && module.Part.Type==Kind.Upgrade)
                        {
                            var o=b.BlockOrientation;
                            sample=new(b,BlockReader.Live(b),b.AABB.Min,Base6Directions.GetIntVector(o.Right),Base6Directions.GetIntVector(o.Up));
                        }
                        changed |= previous[i]!=sample;
                        previous[i]=sample;
                    }
                    if(changed)
                    {
                        var parts=new List<PlacedPart>(previous.Length);
                        for(int i=0;i<previous.Length;i++)
                        {
                            if(previous[i].Block is not { } b) continue;
                            if(i>0 && Enumerable.Range(0,i).Any(j=>ReferenceEquals(previous[j].Block,b))) continue;
                            parts.Add(BlockReader.Observe(b,ModuleCatalog.ById[b.Definition.Guid],"u"+i));
                        }
                        var upgrades=WeaponStats.Resolve(head with {Functional=functional},parts);
                        Recalculate(Control.Stats.Requested,upgrades);
                        previousFunctional=functional;
                        sampled=true;
                        readFailed=false;
                        Report(set);
                    }
                }
                catch(Exception ex)
                {
                    sampled=false;
                    if(!readFailed)
                    {
                        readFailed=true;
                        Recalculate(Control.Stats.Requested,[]);
                        Log.Write($"T100 id={Id} sockets unavailable: {ex.Message}");
                    }
                    if(force) throw;
                }
                if(!Restored && now>=nextLoad)
                {
                    nextLoad=now+1000;
                    try
                    {
                        if(!BarrelStore.Ready(Block))return;
                        Restored=true;
                        if(BarrelStore.TryLoad(Block,out var settings))
                        {
                            Change(set,contracts,settings.Geometry);
                            Adopt(settings);
                            Log.Write($"T100 id={Id} restored barrel");
                            Report(set);
                        }
                    }
                    catch(Exception ex){Log.Write($"T100 id={Id} restore failed: {ex.Message}");}
                }
            }

            public void Change(RigSet set,RenderContracts contracts,BarrelSpec spec)
            {
                var stats=WeaponStats.CalculateFor(Profile,spec,Control.Stats.Installed,Baseline);
                var k=new BarrelKey(spec,stats.Revision,"dark-yellow-v1",Profile.Rig.BarrelStyle,BarrelSection.Front);
                if(lease==k)return;
                var fixedKey=k with {Section=BarrelSection.Sleeve};
                var dimensions=BarrelLayout.For(Profile,spec);
                var pose=Control.Pose;
                // Acquire both before replacing either live entity.
                var rear=set.barrels.Acquire(fixedKey,key=>UploadBarrel(contracts,key,Profile));
                ModelEntity nextRear=default,nextTube=default;
                bool acquired=false;
                try
                {
                    var front=set.barrels.Acquire(k,key=>UploadBarrel(contracts,key,Profile));
                    acquired=true;
                    nextRear=contracts.CreateModelEntity("MSW sleeve",rear,basis*Local(pose.Cradle),root);
                    nextTube=contracts.CreateModelEntity("MSW tube",front,basis*Local(dimensions.Front(pose,travel)),root);
                    if(!nextRear.IsValid || !nextTube.IsValid)throw new InvalidOperationException("Invalid barrel pair");
                }
                catch
                {
                    Release(ref nextTube);
                    Release(ref nextRear);
                    if(acquired)set.barrels.Release(k);
                    set.barrels.Release(fixedKey);
                    throw;
                }
                Release(ref tube);
                Release(ref sleeve);
                ReleaseBarrel();
                owner=set.barrels;
                lease=k;
                sleeve=nextRear;
                tube=nextTube;
                layout=dimensions;
                ResetGlow();
                Control.Configure(stats);
                Aim.Configure(stats);
            }

            private void ReleaseBarrel()
            {
                if(lease is { } old)
                {
                    owner!.Release(old);
                    owner.Release(old with {Section=BarrelSection.Sleeve});
                }
                lease=null;
            }

            public void Report(RigSet set)
            {
                var s=Control.Stats;
                var a=s.Base;
                var b=s.Effective;
                Log.Write($"T100 id={Id} requested={s.Requested.Gauge}mm/{s.Requested.Length}m effective={s.Geometry.Gauge}mm/{s.Geometry.Length}m gaugeRange={s.Rules.MinGauge}-{s.Rules.MaxGauge} max={s.SupportedLength}m revision={s.Revision} procedural={lease!=null} upgrades={s.Installed.Length} [{string.Join(",",s.Installed)}] traverse={a.TraverseSpeed:F2}->{b.TraverseSpeed:F2} elevation={a.ElevationSpeed:F2}->{b.ElevationSpeed:F2} acceleration={b.TraverseAcceleration:F2}/{b.ElevationAcceleration:F2} handling={s.Handling:F3} recoil/recovery={s.Recoil:F4} heat={s.Heat:F3} durability={s.Durability:F3} muzzle={Control.Pose.Muzzle} barrelCache={set.barrels.Count} idleBudget=32 inUse={set.barrels.InUse}"+(s.Unsupported?" WARNING insufficient barrel support":""));
            }
        }
    }
}

using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    internal static Action? CaptureMagazine(CubeBlockComponent block)
    {
        if(ComponentCatalog.Current.ById.GetValueOrDefault(block.Definition.Guid)?.Magazine == null ||
            Sessions.Server is not {IsUnloading:false} server || block.Entity.Scene!=server.Scene ||
            !server.Scene.IsCurrentThreadDCS() || !OfflineWorld.Allows(server) ||
            server.SessionComponents.TryGet<GameModeSessionComponent>()?.CreativeGlobal!=true ||
            block.Grid?.Entity.TryGet<WorldTransformComponent>() is not {} pose)return null;
        var sim=Worlds.GetValue(server,static _=>new());
        var grid=block.Grid;
        var cache=sim.Grids.GetValue(grid,_=>new(x=>sim.GetSupply(x,CycleStore.For(server))));
        cache.Refresh(grid,server.Get<IGameTime>().FrameTime);
        if(!cache.Slots.TryGetValue(block,out var slot) ||
            LoaderInventory.Cargo(slot.Loader.Block) is not {} cargo ||
            MagazineSave.Balance(cargo) is not {} balance ||
            MagazineCharge.CaptureUnits(balance,slot.Loader.Feed.Type,slot.Index,slot.Capacity) is not {} charge)return null;
        var center=WorldTransform.Transform(new Vector3D((Vector3)(block.AABB.Min+block.AABB.Max)*.125f),pose.WorldTransform);
        var id=ShotQuery.Id(block.Entity.DEntity);
        return ()=>
        {
            if(server.IsUnloading || Sessions.Server!=server || !cache.Slots.Remove(block))return;
            cache.Dirty=true;
            if(!charge.Consume(balance))return;
            sim.QueueMagazine(center,id,charge);
        };
    }

    private sealed partial class Simulation
    {
        private readonly DamageRules damage=DamageRules.Load(Path.Combine(
            Path.GetDirectoryName(typeof(WeaponServer).Assembly.Location)!,"msw-damage.json"),Log.Write);
        private readonly BlastQueue<(Vector3D Center,Blast Profile)> blasts=new();
        private readonly List<BlastTargets.Target> targets=new();
        private readonly HashSet<long> excluded=new();

        internal void QueueMagazine(Vector3D center,long id,MagazineCharge charge)
        {
            blasts.Add(id,(center,damage.Magazine(charge)));
            Log.Write($"MSW magazine destroyed id={id} type={charge.Type} units={charge.Units}");
        }
        private void DrainBlasts()
        {
            // Take only the initial generation. A child waits until the next simulation tick.
            if(blasts.Count==0 || (query??=ShotQuery.TryCreate())==null)return;
            blasts.Drain(damage.BlastsPerTick,Secondary);
        }
        private void Secondary(long id,(Vector3D Center,Blast Profile) b)
        {
            try { Detonate(b.Center,b.Profile,id,-1,id); }
            catch(Exception e){Warn(e);}
        }
        public double Budget(in Launch source)=>damage.Shot(source.Gauge,source.Shot.Type);
        public double Resolve(in Impact impact,double remaining)
        {
            var hit=impact.Hit;
            var point=World(hit.Position);
            if(impact.Source.Shot.Type==RoundKind.HE)
            {
                Detonate(point+World(hit.Normal)*.001,damage.Shell(impact.Source.Gauge),impact.Source.Weapon,hit.Block,-1,impact.Source.Shot.Number);
                return 0;
            }
            var surface=impact.Source.Shot.Type==RoundKind.AP ? CaptureSurface(impact) : default;
            var left=Apply(hit.Block,remaining,impact.Source.Weapon,false,new LineD(World(impact.From),World(impact.To)));
            if(impact.Source.Shot.Type==RoundKind.AP)
                armorPass.Contact(impact,surface,left>=DamageRules.MinimumCarry && left<remaining &&
                    hit.Block!=-1 && impact.Ordinal<127,armorEvents);
            if(left>0)Log.Write($"MSW penetration weapon={impact.Source.Weapon} n={impact.Source.Shot.Number} block={hit.Block} remaining={left:F2}");
            return left;
        }
        private double Apply(long id,double amount,long weapon,bool explosive,LineD? trajectory=null)
        {
            if(id==-1 || !(amount>0) || Sessions.Server is not {IsUnloading:false} server ||
                !server.Scene.IsEntityAlive(ShotQuery.Probe(id)) ||
                Entity.TryGetFromDataEntity(new DEntityContext(server.Scene,ShotQuery.Probe(id)))?.TryGet<CubeBlockComponent>() is not {} block ||
                block.IsDestroyed)return 0;
            var grid=block.Grid;
            bool module=block.Definition.Guid==Primary.Id || ModuleCatalog.ById.ContainsKey(block.Definition.Guid);
            var definition=block.Definition.Guid;
            var result=NativeDamage.Apply(block,amount,trajectory);
            if(module && grid!=null && Grids.TryGetValue(grid,out var cache))cache.Dirty=true;
            Log.Write($"MSW damage weapon={weapon} block={id} blast={explosive} request={amount:F2} before={result.Before:F2} after={result.After:F2} destroyed={result.Destroyed} def={definition} breakable={result.Breakable} build={result.Build:F3} fractureLine={result.UsedLine}");
            return DamageRules.Remaining(amount,result.Before,result.After,result.Destroyed);
        }
        private void Detonate(Vector3D center,Blast profile,long source,long direct,long ignore,long shot=0)
        {
            excluded.Clear();
            if(ignore!=-1)excluded.Add(ignore);
            BlastTargets.Collect(query!,center,profile.Radius,targets,excluded);
            Link.Effects.Push(new(ignore==-1 ? CueKind.ShellBlast : CueKind.MagazineBlast,
                source,shot,0,Link.Seconds,Point(center),new(0,1,0),default,profile.Radius));
            // Snapshot visibility before touching any armor. Direct and area share one cap.
            double left=profile.Total;
            if(direct!=-1 && excluded.Add(direct))
            {
                Apply(direct,profile.Peak,source,true);
                left-=profile.Peak;
            }
            foreach(var target in targets)
            {
                if(left<=0)break;
                if(!excluded.Add(target.Block))continue;
                double amount=Math.Min(left,profile.At(target.Distance));
                Apply(target.Block,amount,source,true);
                left-=amount;
            }
        }
    }
}

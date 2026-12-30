using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Inventories;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class WeaponServer
{
    private static string Key(CubeBlockComponent b)
    {
        var a=Address(b);
        return $"{a.Grid}/{a.Min.X}/{a.Min.Y}/{a.Min.Z}/{b.Definition.Guid:N}/{b.BlockOrientation.Right}/{b.BlockOrientation.Up}";
    }
    private sealed class Timing
    {
        public WeaponHeat Heat {get;set;}=new();
        public RecoilState Recoil {get;set;}=new();
        public FiringCycle Cycle {get;set;}=new();
    }
    private sealed partial class Simulation
    {
        private readonly Dictionary<Location,double> pendingPower=new();
        private static readonly bool TraceCone=Flags.TraceCone;
        private double report;
        private readonly ConditionalWeakTable<CubeBlockComponent,Supply> supplies=new();
        internal Supply GetSupply(CubeBlockComponent b,CycleStore store)=>supplies.GetValue(b,x=>new(x,store.Read<Feed>(Key(x))));
        private static CubeBlockComponent? Find(Session server,Location at,Guid? id)
        {
            foreach(var entity in server.GetEntitiesOfType<CubeGridComponent>())
            {
                if(!entity.Data.TryGet<Keen.Game2.Simulation.GameSystems.GridId.GridIdData>(out var grid)||grid.Id!=at.Grid)continue;
                var b=entity.TryGet<CubeGridComponent>()?.CubeBlockStorage.TryGetCubeBlock(at.Min);
                return b!=null && !b.IsDestroyed && b.AABB.Min==at.Min && (id.HasValue ? b.Definition.Guid==id : ComponentCatalog.Current.ById.GetValueOrDefault(b.Definition.Guid)?.Turret != null) ? b : null;
            }
            return null;
        }
        private void Register(Session server,CycleStore store)
        {
            for(int i=0;i<4 && Link.New.TryDequeue(out var at);i++)
            {
                var b=Find(server,at,null);
                if(b==null){Link.Configs.TryRemove(at,out _);continue;}
                if(!Hot.Exists(p=>p.Block==b))Hot.Add(new(b){At=at,Data=store.Read<Timing>(Key(b))});
            }
            if(!Link.Edits.TryDequeue(out var edit) || edit.Until<Environment.TickCount64 ||
                Find(server,edit.At,edit.Definition) is not {} target)return;
            if(ComponentCatalog.Current.ById.GetValueOrDefault(edit.Definition)?.Turret != null && Enum.TryParse<FireMode>(edit.Action,out var mode) &&
                Hot.Find(p=>p.Block==target) is {} piece)
            {
                piece.Data.Cycle.Mode=mode;
                Link.Modes[piece.At]=mode;
                store.Update(Key(target),piece.Data);
                store.Flush();
            }
        }


    }
}

using System.Collections.Immutable;
using MSW.Turrets;
using static ModularShipWeapons.Core.Adapter.ProductionCatalog;
using static ModularShipWeapons.Core.Cell;
using static ModularShipWeapons.Core.Role;

namespace ModularShipWeapons.Core.Adapter;

internal static partial class ComponentContent
{
    private static ComponentDef Loader()
    {
        float half = MathF.Sqrt(.5f);
        return Define("3e71d702-fc59-487a-81d4-6b3526b30b02", "Loader100", Kind.Loader,
                new(new("fe34df13-14a0-4658-8a78-e7b89a1e0a65"), new(4,4,9), Yaw, new(-4,0,-1),
                    true, MountStyle.ExposedCells, Y),
                new("MSW Autoloader 100 mm", "MSW feed hub for 25–100 mm barrels. Automatically selects AP, HE or Tracer and keeps that type until empty. Connect the machinery end to a spine. Center magazines on the four long faces.",
                    MenuSection.Ammunition, "MSW.Loader100.mswm"),
                ContentStage.Modules,
                new("machine",new(1,1,1),-Z,MachineIn,Machine),
                new("left",new(0,1,4),-X,FeedOut,Feed), new("right",new(3,1,4),X,FeedOut,Feed),
                new("top",new(1,3,4),Y,FeedOut,Feed), new("bottom",new(1,0,4),-Y,FeedOut,Feed)) with {
                Loader = new(new(), new(new(1.1f,.375f,.125f), new(0,-half,0,half),
                    new("3e71d702-fc59-487a-81d4-6b3526b30b09")))
            };
    }

    private static ComponentDef Magazine()
    {
        return Define("3e71d703-fc59-487a-81d4-6b3526b30b02", "MagazineDeep", Kind.Magazine,
                new(new("276de9f3-76e4-48f6-bf24-0f9eebeb9949"), new(2,4,8), new(Y,Z,X), new(-3,0,-1),
                    true, MountStyle.ExposedCells, Y),
                new("MSW Magazine 2 m", "MSW magazine for a 2 m feed stack. Center a narrow long face on a loader feed or another magazine. Adds 2,000 ready units at the loader.",
                    MenuSection.Ammunition, "MSW.Magazine.mswm"),
                ContentStage.Modules,
                new("bottom",new(0,0,3),-Y,FeedIn,Feed),new("top",new(0,3,3),Y,FeedIn,Feed)) with { Magazine = new(AmmoBalance.MagazineUnits) };
    }
}

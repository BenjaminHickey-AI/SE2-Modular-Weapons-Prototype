using System.Collections.Immutable;
using MSW.Turrets;
using static ModularShipWeapons.Core.Adapter.ProductionCatalog;
using static ModularShipWeapons.Core.Cell;
using static ModularShipWeapons.Core.Role;

namespace ModularShipWeapons.Core.Adapter;

internal static partial class ComponentContent
{
    private static ComponentDef T100()
    {
        return Define("3e71d708-fc59-487a-81d4-6b3526b30b02", "T100", Kind.Head,
                new(new("276de9f3-76e4-48f6-bf24-0f9eebeb9949"), new(8,2,8), Identity, new(-3,0,-3),
                    true, MountStyle.SixRectangles, Y),
                new("MSW T100 Turret", "MSW turret with manual traverse, elevation and adjustable barrel. Connect a primary spine under the center. Connect loaders and magazines for simulated firing.",
                    MenuSection.Weapons, "MSW.T100.Ring.mswm"),
                ContentStage.Turret,
                new("main", new(3,0,3), -Y, MainOut, "msw.main.100"),
                new("left", new(0,0,3), -Y, Ring, "msw.ring.50"),
                new("right", new(6,0,3), -Y, Ring, "msw.ring.50"),
                new("front", new(3,0,0), -Y, Ring, "msw.ring.50"),
                new("rear", new(3,0,6), -Y, Ring, "msw.ring.50")) with {
                Turret = new(100, Tuning.T100, AimLimits.T100, WeaponHeat.T100Passive, Rates.BaseCapacity,
                    new(new(0,.25f,0), new(0,.68f,-.30f), .14f, new(0,.32f,-.95f),
                        "Ring", "Housing", "Cradle", "Tube100"),
                    new(45,30,-5,65))
            };
    }
}

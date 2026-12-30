using System.Collections.Immutable;
using MSW.Turrets;
using static ModularShipWeapons.Core.Adapter.ProductionCatalog;
using static ModularShipWeapons.Core.Cell;
using static ModularShipWeapons.Core.Role;

namespace ModularShipWeapons.Core.Adapter;

internal static partial class ComponentContent
{
    private static ComponentDef Pump()
    {
        return Define("3e71d710-fc59-487a-81d4-6b3526b30b02", "Pump", Kind.Cooler,
                new(new("276de9f3-76e4-48f6-bf24-0f9eebeb9949"), new(4,4,3), Identity, new(-1,-1,-1),
                    true, MountStyle.ExposedCells, Y),
                new("MSW Coolant Pump", "MSW powered coolant pump. Align the jaws with a primary or secondary spine machinery socket.",
                    MenuSection.Cooling, "MSW.Pump.mswm"),
                ContentStage.Modules, new PortDef("machine",new(1,1,1),-Z,MachineIn,Machine)) with {
                Cooler = new(WeaponHeat.PumpRate), Power = new(WeaponHeat.PumpKw, PowerDemand.WhileHot)
            };
    }
}

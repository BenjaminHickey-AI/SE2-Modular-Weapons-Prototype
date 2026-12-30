using System.Collections.Immutable;
using MSW.Turrets;
using static ModularShipWeapons.Core.Adapter.ProductionCatalog;
using static ModularShipWeapons.Core.Cell;
using static ModularShipWeapons.Core.Role;

namespace ModularShipWeapons.Core.Adapter;

internal static partial class ComponentContent
{
    private static ComponentDef[] Upgrades()
    {
        const string ring = " Fit directly under a turret ring socket with the input facing up.";
        return [
            Upgrade("3e71d709-fc59-487a-81d4-6b3526b30b02", "Reinforcement", 2,
                new("MSW Turret Reinforcement", "MSW reinforcement increases the calculated durability rating. Reinforcement does not yet modify native health." + ring,
                    MenuSection.Upgrades, "MSW.Reinforcement.mswm"),
                0, new(WeaponStat.Durability, Stacking.DiminishingBonus, Tuning.T100.Reinforcement)),
            Upgrade("3e71d70a-fc59-487a-81d4-6b3526b30b02", "TraverseDrive", 2,
                new("MSW Traverse Drive", "MSW traverse drive increases maximum horizontal turning speed." + ring,
                    MenuSection.Upgrades, "MSW.TraverseDrive.mswm"),
                1, new(WeaponStat.Traverse, Stacking.DiminishingBonus, Tuning.T100.Traverse)),
            Upgrade("3e71d70b-fc59-487a-81d4-6b3526b30b02", "ElevationDrive", 2,
                new("MSW Elevation Drive", "MSW elevation drive increases maximum vertical aiming speed." + ring,
                    MenuSection.Upgrades, "MSW.ElevationDrive.mswm"),
                2, new(WeaponStat.Elevation, Stacking.DiminishingBonus, Tuning.T100.Elevation)),
            Upgrade("3e71d70c-fc59-487a-81d4-6b3526b30b02", "Stabilizer", 2,
                new("MSW Stabilizer", "MSW stabilizer improves aiming acceleration and braking." + ring,
                    MenuSection.Upgrades, "MSW.Stabilizer.mswm"),
                3, new(WeaponStat.Acceleration, Stacking.DiminishingBonus, Tuning.T100.Stabilizer)),
            Upgrade("3e71d70d-fc59-487a-81d4-6b3526b30b02", "RecoilDamper", 3,
                new("MSW Recoil Damper", "MSW ring upgrade. Each passive damper reduces recoil generation by 10% multiplicatively." + ring,
                    MenuSection.Upgrades, "MSW.RecoilDamper.mswm"),
                4, new(WeaponStat.Recoil, Stacking.Multiplicative, Tuning.T100.Damper)),
            Upgrade("3e71d70e-fc59-487a-81d4-6b3526b30b02", "BarrelExtension", 3,
                new("MSW Barrel Extension", "MSW extension raises the maximum configurable barrel length." + ring,
                    MenuSection.Upgrades, "MSW.BarrelExtension.mswm"),
                5, new(WeaponStat.BarrelSupport, Stacking.Additive, Tuning.T100.Extension)),
            Upgrade("3e71d70f-fc59-487a-81d4-6b3526b30b02", "ThermalJacket", 2,
                new("MSW Thermal Jacket", "MSW jacket increases heat capacity only. Cooling rate is unchanged." + ring,
                    MenuSection.Upgrades, "MSW.ThermalJacket.mswm"),
                6, new(WeaponStat.HeatCapacity, Stacking.DiminishingBonus, Tuning.T100.Thermal)),
            Upgrade("3e71d711-fc59-487a-81d4-6b3526b30b02", "FireControlComputer", 2,
                new("MSW Fire Control Computer", $"MSW fire control reduces remaining dispersion by {Accuracy.ComputerBonus:P0} per powered computer. Draws {Accuracy.ComputerKw} kW during firing." + ring,
                    MenuSection.Upgrades, "MSW.FireControlComputer.mswm"),
                7, new(WeaponStat.Dispersion, Stacking.PoweredMultiplicative, Accuracy.ComputerBonus)) with {
                Power = new(Accuracy.ComputerKw, PowerDemand.WhileFiring)
            }
        ];
    }
}

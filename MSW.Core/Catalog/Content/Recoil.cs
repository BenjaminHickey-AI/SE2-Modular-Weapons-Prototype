using static ModularShipWeapons.Core.Cell;

namespace ModularShipWeapons.Core.Adapter;

internal static partial class ComponentContent
{
    private static ComponentDef RecoilAbsorber()
    {
        var block = Define("3e71d712-fc59-487a-81d4-6b3526b30b02", "RecoilAbsorber", Kind.Passive,
            new(new("276de9f3-76e4-48f6-bf24-0f9eebeb9949"), new(8,4,2), Identity, new(-3,-1,0),
                true, MountStyle.ExposedCells, X),
            new("MSW Recoil Absorber", "MSW passive absorber. Mount across two consecutive spines. Stores 500 RU and dissipates 125 RU/s without power.",
                MenuSection.Cooling, "MSW.RecoilAbsorber.mswm"), ContentStage.Modules);
        return block with { Part = block.Part with { TwoSupports = true }, Absorber = new(500,125) };
    }
}

using System.Collections.Immutable;
using MSW.Turrets;
using static ModularShipWeapons.Core.Adapter.ProductionCatalog;
using static ModularShipWeapons.Core.Cell;
using static ModularShipWeapons.Core.Role;

namespace ModularShipWeapons.Core.Adapter;

internal static partial class ComponentContent
{
    private static ComponentDef Primary()
    {
        var primary = new PartDef(Spine, Kind.Primary,
            CompoundGeometry.Cells(Spine,new(4,4,4)),
            [
                new("top", new(1,3,1), Y, MainIn, "msw.main.100") { Reversible = true },
                new("bottom", new(1,0,1), -Y, MainOut, "msw.main.100") { Reversible = true },
                new("left", new(0,1,1), -X, PrimarySide, "msw.side.100"),
                new("right", new(3,1,1), X, PrimarySide, "msw.side.100"),
                new("front", new(1,1,0), -Z, PrimarySide, "msw.side.100"),
                new("back", new(1,1,3), Z, PrimarySide, "msw.side.100")
            ], null, Spine, ImmutableDictionary<string, double>.Empty);
        ImmutableArray<Guid> spineSlots = [
            new("5559dee2-24cd-447d-8556-0836344fbb46"),
            new("eedd2cfb-4e0e-435e-ae65-3fe1c091ed57"),
            new("934e2bbc-529f-4429-a469-206936d764d1"),
            new("de9980cb-e39c-45db-81eb-99a094d51e52"),
            new("2d2d91a9-249e-4669-9e68-09fa23710560"),
            new("981fb7fe-d79e-423b-990e-f605e82c12aa"),
            new("619bcec3-8de2-4a6b-ac7b-0fe2332d48da"),
            new("9027a64b-941d-441a-ac30-e515e2681ad7"),
            new("10fea53b-3d7d-46a1-9510-08e710a1da83")
        ];
        return new ComponentDef(new(spineSlots[2], Spine, "PrimarySpine", spineSlots), primary,
                new(new("3765ea48-b456-45f5-a251-7041c6102370"), new(4,4,4), Identity, new(-1,-1,-1), true, MountStyle.ExposedCells, Y),
                new("MSW Primary Spine", "MSW trunk for the turret network. Fit either end under a T100 or another primary spine. All four sides accept secondary spines, loaders and coolant pumps.",
                    MenuSection.Spines, "MSW.Spine.mswm"), ContentStage.Spine);
    }

    private static ComponentDef Secondary()
    {
        return Define("3e71d701-fc59-487a-81d4-6b3526b30b02", "SecondarySpine", Kind.Secondary,
                new(new("3765ea48-b456-45f5-a251-7041c6102370"), new(4,4,4), Identity, new(-1,-1,-1),
                    true, MountStyle.ExposedCells, X),
                new("MSW Secondary Spine", "MSW branch accepting loaders and coolant pumps on all four sides. Connect its input to a primary side port or the end of another branch.",
                    MenuSection.Spines, "MSW.SecondarySpine.mswm"),
                ContentStage.Modules,
                new("in",new(0,1,1),-X,BranchIn,Branch), new("continue",new(3,1,1),X,BranchContinue,Branch),
                new("front",new(1,1,0),-Z,MachineOut,Machine),new("back",new(1,1,3),Z,MachineOut,Machine),
                new("top",new(1,3,1),Y,MachineOut,Machine),new("bottom",new(1,0,1),-Y,MachineOut,Machine));
    }
}

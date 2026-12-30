using SE2Core;

namespace ModularShipWeapons.Game;

// SE2Core discovers this one entry point. Equal-priority hooks depend on this order.
// Keep Feature.Define and hook methods on the modules for compatibility attribution.
[FeatureDeclarations]
internal static class FeatureRoot
{
    public static void Declare()
    {
        Register(AmmoDefinition.Declare);
        Register(WeaponServer.Declare);
        Register(CompoundPhysics.Declare);
        Register(WeaponClient.Declare);
        Register(LiveGrid.Declare);
        Register(GunnerCamera.Declare);
        Register(GunnerInput.Declare);
        Register(Hooks.Declare);
        Register(LoaderInventory.Declare);
        Register(MenuCategoryIcon.Declare);
        Register(ModuleMounts.Declare);
        Register(NativeSelection.Declare);
        Register(ShotVisuals.Declare);
        Register(ContentRegistration.Declare);
        Register(WeaponPanel.Declare);
    }

    private static void Register(Action declare)
    {
        try { declare(); }
        catch (Exception ex) { Log.Write($"{declare.Method.DeclaringType!.Name}.Declare() failed: {ex}"); }
    }
}

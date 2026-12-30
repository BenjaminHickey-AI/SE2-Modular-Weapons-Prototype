using ModularShipWeapons.Core.Adapter;
using Xunit;

public class ConstructionTests
{
    [Theory]
    [InlineData("b685f2ee-a729-4d58-ad49-165ad4206c55")]
    [InlineData("3e71d704-fc59-487a-81d4-6b3526b30b02")]
    [InlineData("3e71d705-fc59-487a-81d4-6b3526b30b02")]
    [InlineData("3e71d706-fc59-487a-81d4-6b3526b30b02")]
    [InlineData("3e71d707-fc59-487a-81d4-6b3526b30b02")]
    public void RemovedIdsAreNeverReused(string id)
    {
        Assert.DoesNotContain(Guid.Parse(id),ComponentCatalog.Current.All.SelectMany(c => c.Identity.DefinitionSlots));
    }

    [Fact]
    public void EveryBlockHasItsOwnMeshAndMenuEntry()
    {
        var parts = ComponentCatalog.Current.All;
        Assert.Equal(15,parts.Length);
        Assert.Equal(parts.Length, parts.Select(c=>c.View.MeshResource).Distinct().Count());
        Assert.All(parts,c=>Assert.True((int)c.View.Section>0));
        Assert.Equal("Pump",Assert.Single(parts.Where(c=>c.Cooler!=null)).Identity.AssetKey);
        Assert.Equal("MagazineDeep",Assert.Single(parts.Where(c=>c.Magazine!=null)).Identity.AssetKey);
    }
}

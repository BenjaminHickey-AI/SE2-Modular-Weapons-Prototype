using System.Collections.Immutable;
using System.Text.Json;

namespace ModularShipWeapons.Core.Adapter;

/// <summary>Primary spine identity and validation for explicit 1 m editor bindings.</summary>
public static class ProductionCatalog
{
    public const string Spine = "MSW_PrimarySpine_100";

    // Lowest of the four central cells on each face, in grid-local coordinates.
    // Keep the 1 m families distinct until a deliberate size transition is defined.
    public static PartDef Primary => ComponentCatalog.Current.ByKey[Spine].Part;

    public static ImmutableDictionary<Guid, PartDef> Bind(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = ImmutableDictionary.CreateBuilder<Guid, PartDef>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            if (!keys.Add(entry.Name) || entry.Name != Spine ||
                !Guid.TryParseExact(entry.Value.GetString(), "D", out var guid) ||
                guid == Guid.Empty || VanillaFixture.Parts.ContainsKey(guid) || result.ContainsKey(guid))
                throw new ArgumentException($"Invalid or duplicate MSW definition binding for {entry.Name}");
            Primary.Validate();
            result.Add(guid, Primary);
        }
        if (result.Count == 0) throw new ArgumentException("No editor definitions supplied");
        return result.ToImmutable();
    }
}

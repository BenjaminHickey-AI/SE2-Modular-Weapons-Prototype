using System.Collections.Immutable;
using System.Text.Json;

namespace ModularShipWeapons.Core.Adapter;

public static class CompoundGeometry
{
    public static readonly ImmutableDictionary<string,ImmutableArray<Bounds>> Boxes = Load();

    private static ImmutableDictionary<string,ImmutableArray<Bounds>> Load()
    {
        var map = ImmutableDictionary.CreateBuilder<string,ImmutableArray<Bounds>>();
        foreach (var file in new[]{"MSW.geometry.json","MSW.pump.json","MSW.absorber.json"})
            Add(file);
        return map.ToImmutable();

        void Add(string file)
        {
            using var stream = typeof(CompoundGeometry).Assembly.GetManifestResourceStream(file)!;
            using var doc = JsonDocument.Parse(stream);
            foreach (var entry in doc.RootElement.EnumerateObject())
            {
                var groups = entry.Value.GetProperty("boxes").EnumerateArray().Select(row =>
                {
                    int N(int i) => row[i].GetInt32();
                    var min = new Cell(N(0),N(1),N(2));
                    return new Bounds(min,min + new Cell(N(3)-1,N(4)-1,N(5)-1));
                }).ToImmutableArray();
                switch (entry.Name)
                {
                    case "RecoilAbsorber": map.Add(entry.Name,groups); break;
                    case "Pump": map.Add("Pump",groups); break;
                    case "Primary": map.Add(ProductionCatalog.Spine,groups); break;
                    case "Secondary": map.Add("SecondarySpine",groups); break;
                    case "Loader": map.Add("Loader100",groups); break;
                    case "Magazine": map.Add("MagazineDeep",groups); break;
                }
            }
        }
    }

    // Only isolated fixtures may exceed the existing per-box production limit.
    public const int FixtureLimit = 4096;
    public static ImmutableArray<Cell> FixtureCells(Bounds box) => [.. box.Expand(FixtureLimit)];

    public static ImmutableArray<Cell> Cells(string model, Cell size)
    {
        var envelope = new Bounds(default,size + new Cell(-1,-1,-1));
        if (!Boxes.TryGetValue(model,out var boxes)) return [..envelope.Expand(128)];
        var cells = boxes.SelectMany(b=>b.Expand(128)).ToImmutableArray();
        if (Bounds.Of(cells)!=envelope || cells.Distinct().Count()!=cells.Length)
            throw new InvalidDataException(model);
        return cells;
    }
}

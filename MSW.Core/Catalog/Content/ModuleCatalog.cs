using System.Collections.Immutable;
using System.Numerics;
using static ModularShipWeapons.Core.Cell;

namespace ModularShipWeapons.Core.Adapter;

// The local MSWM and port axes agree. Only the underlying physical model may differ.
public sealed record Module(Guid Id, string Name, string ModelId, PartDef Part, Cell Size, Rotation Basis)
{
    public Cell NativeSize => Abs(Basis.Apply(Size));
    private static Cell Abs(Cell p) => new(Math.Abs(p.A), Math.Abs(p.B), Math.Abs(p.C));

    public Observation Logical(Observation native)
    {
        var r = new Rotation(native.Right, native.Up, native.Rear);
        return native with { Right = r.Apply(Basis.Apply(X)), Up = r.Apply(Basis.Apply(Y)), Rear = r.Apply(Basis.Apply(Z)) };
    }

    public Mswm.Mesh Read(byte[] bytes)
    {
        var data = Mswm.Read(bytes);
        static Vector3 V(Cell c) => new(c.A, c.B, c.C);
        var extent = V(Size) / 8;
        // The pump jaws stop 4 mm short of the -Z cell boundary. Keep the
        // authored clearance and use the cell envelope for preview and culling.
        if (Part.Model == "Pump" && data.Min == new Vector3(-.5f, -.5f, -.371f))
            data = data with { Min = -extent };
        if (data.Min != -extent || data.Max != extent)
            throw new InvalidDataException($"Wrong mesh dimensions for {Part.Model}");
        if (Basis == Rotation.Identity) return data;
        Vector3 x = V(Basis.Apply(X)), y = V(Basis.Apply(Y)), z = V(Basis.Apply(Z));
        Vector3 Turn(Vector3 a) => x * a.X + y * a.Y + z * a.Z;
        for (int i = 0; i < data.Vertices.Length; i++)
        {
            var v = data.Vertices[i];
            var t = v.Tangent;
            data.Vertices[i] = v with
            {
                Position = Turn(v.Position),
                Normal = Turn(v.Normal),
                Tangent = new(Turn(new(t.X, t.Y, t.Z)), t.W)
            };
        }
        var half = V(NativeSize) / 8;
        return data with { Min = -half, Max = half };
    }
}

public static class ModuleCatalog
{
    public static readonly Module Primary = Project(ComponentCatalog.Current.All.Single(c=>c.Stage==ContentStage.Spine));

    private static Module Project(ComponentDef c) => new(c.Identity.Id, c.View.Name,
        c.Native.ProxyModel!.Value.ToString("D"), c.Part, c.Native.Size, c.Native.Basis);

    private static ImmutableArray<Module> Select(ContentStage stage, bool upgrades = false) =>
        [.. ComponentCatalog.Current.All.Where(c => c.Stage == stage && (c.Upgrade != null) == upgrades).Select(Project)];

    public static readonly ImmutableArray<Module> All = Select(ContentStage.Modules);
    public static readonly ImmutableArray<Module> Turrets = Select(ContentStage.Turret);
    public static readonly Module Turret = Turrets[0];
    public static readonly ImmutableArray<Module> Upgrades = Select(ContentStage.Turret, true);
    public static readonly ImmutableDictionary<Guid, Module> ById = All.AddRange(Turrets).AddRange(Upgrades).ToImmutableDictionary(m => m.Id);
    // ImmutableDictionary enumeration is observable in menu and localization output.
    public static readonly ImmutableArray<Guid> RegistrationIds = [.. ById.Keys, Primary.Id];
    public static readonly ImmutableDictionary<string, Module> ByKey = All.AddRange(Turrets).AddRange(Upgrades).ToImmutableDictionary(m => m.Part.Key);
}

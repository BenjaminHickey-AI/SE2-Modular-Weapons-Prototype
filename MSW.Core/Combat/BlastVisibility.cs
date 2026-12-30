namespace MSW.Turrets;

// Freeze the set of first solid contacts before any destruction can open holes.
public static class BlastVisibility
{
    public const int CandidateLimit = 96;
    public const int RayLimit = CandidateLimit + 26;
    public readonly record struct Hit(long Block, double Distance, Point3 Position);
    public interface IRays { Contact? First(Point3 start, Point3 end); }

    public static int Collect<T>(T rays, Point3 origin, double radius, ReadOnlySpan<Point3> candidates,
        Span<Hit> output) where T : IRays
    {
        if (output.Length < RayLimit) throw new ArgumentException(nameof(output));
        int count = 0;
        foreach (var point in candidates[..Math.Min(CandidateLimit, candidates.Length)])
            Cast(rays, origin, point - origin, radius, output, ref count);

        // Compound shapes may yield just one proximity hit. Supplement with a fixed stencil.
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        for (int z = -1; z <= 1; z++)
            Cast(rays, origin, new(x, y, z), radius, output, ref count);

        output[..count].Sort(static (a,b) => a.Distance != b.Distance
            ? a.Distance.CompareTo(b.Distance) : a.Block.CompareTo(b.Block));
        return count;
    }

    private static void Cast<T>(T rays, Point3 origin, Point3 direction, double radius,
        Span<Hit> output, ref int count) where T : IRays
    {
        double length = direction.Length;
        if (!(length > 1e-8) || !double.IsFinite(length)) return;
        if (rays.First(origin, origin + direction * (radius / length)) is not { } contact ||
            contact.Block == -1) return;
        double distance = (contact.Position - origin).Length;
        if (!(distance < radius)) return;
        var hit = new Hit(contact.Block, distance, contact.Position);
        for (int i = 0; i < count; i++)
        {
            if (output[i].Block != hit.Block) continue;
            if (distance < output[i].Distance) output[i] = hit;
            return;
        }
        output[count++] = hit;
    }
}

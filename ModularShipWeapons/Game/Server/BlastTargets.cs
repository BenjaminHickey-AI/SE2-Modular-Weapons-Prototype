using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using HitBuffer = Keen.VRage.Library.Memory.Buffer;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Queries;
using MSW.Turrets;

namespace ModularShipWeapons.Game;

internal static class BlastTargets
{
    internal readonly record struct Target(long Block, double Distance, Vector3D Position);

    // Physics proximity hits only suggest directions. Never damage a proximity hit directly.
    internal static void Collect(ShotQuery query, Vector3D origin, double radius, List<Target> output,
        HashSet<long>? ignored = null)
    {
        output.Clear();
        if (!(radius > 0) || !double.IsFinite(radius)) return;
        Span<Point3> points = stackalloc Point3[BlastVisibility.CandidateLimit];
        int samples=CopyCandidates(query.Physics,origin,radius,points);
        Span<BlastVisibility.Hit> visible = stackalloc BlastVisibility.Hit[BlastVisibility.RayLimit];
        int count = BlastVisibility.Collect(new Rays(query, ignored), Point(origin), radius, points[..samples], visible);
        foreach (var hit in visible[..count])
            output.Add(new(hit.Block, hit.Distance, World(hit.Position)));
    }

    // Finish the native point query before casting any visibility rays. Only
    // independent coordinates survive the query, even when the hit list grows.
    private static int CopyCandidates(IPhysics physics,Vector3D origin,double radius,Span<Point3> output)
    {
        using var args = new PointQueryArgs { Position = origin, MaxDistance = (float)radius };
        var hits=HitBuffer.Inline8<NearestQueryHit>(Allocator.Heap);
        try
        {
            physics.QueryPoint(hits.GetReference(),in args,new CollisionPreset(CollisionPresetType.AllHits));
            var samples=hits.Data;
            if(samples.Length>output.Length)
                samples.Sort(static (a,b)=>a.SeparatingDistance.CompareTo(b.SeparatingDistance));
            int count=Math.Min(samples.Length,output.Length);
            for(int i=0;i<count;i++)output[i]=Point(samples[i].Position);
            return count;
        }
        finally { hits.Dispose(); }
    }

    private static Point3 Point(Vector3D p) => new(p.X, p.Y, p.Z);
    private static Vector3D World(Point3 p) => new(p.X, p.Y, p.Z);

    private readonly struct Rays(ShotQuery query, HashSet<long>? ignored) : BlastVisibility.IRays
    {
        public Contact? First(Point3 start, Point3 end) =>
            query.Cast(World(start), World(end), null, out var hit, ignored: ignored)
                ? new Contact(Point(hit.Position), default, hit.Target, hit.Block, hit.Grid)
                : null;
    }
}

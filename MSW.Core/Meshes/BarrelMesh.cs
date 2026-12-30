using System.Numerics;
using MSW.Turrets;
using ModularShipWeapons.Core.Adapter;
using Vertex = ModularShipWeapons.MeshVertex;

namespace ModularShipWeapons;

// Tube-local metres. Advance toward the muzzle along -Z. Hard profile breaks
// duplicate vertices for shading; the backend reverses winding once at upload.
public static class BarrelMesh
{
    private const int Sides = 32;

    public static Mswm.Mesh Build(int gaugeMm, float lengthMetres)
    {
        return BuildFor(TurretProfile.Standard,gaugeMm,lengthMetres);
    }

    public static Mswm.Mesh BuildFor(TurretProfile profile,int gaugeMm,float lengthMetres,BarrelSection section=BarrelSection.Complete)
    {
        var bounds = profile.Barrel;
        if (gaugeMm < bounds.MinGauge || gaugeMm > bounds.MaxGauge || (gaugeMm-bounds.MinGauge)%bounds.GaugeStep != 0)
            throw new ArgumentOutOfRangeException(nameof(gaugeMm));
        // Keep the complete four-extension envelope available when support is lost.
        if (!bounds.Accepts(new BarrelSpec(gaugeMm,lengthMetres), profile.AbsoluteLimit))
            throw new ArgumentOutOfRangeException(nameof(lengthMetres));

        // Interpolate the source Tube50 (.77) and Tube100 (1) external profiles.
        var layout=BarrelLayout.For(profile,new(gaugeMm,lengthMetres));
        float scale=layout.Scale,collar=layout.Collar,tube=layout.Shoulder,tip=layout.Tip;
        float bore=gaugeMm/2000f;
        var b = new Builder();

        // Fixed receiver land and telescoping recoil sleeve, hidden inside the cradle at the rear.
        b.To(.44f, .10f, 4);
        b.To(.465f, .10f, 4);
        b.To(.48f, .163f * scale, 4);
        b.To(collar, .163f * scale, 4);

        // Constant-width housing and contrasting collar.
        b.To(collar, .175f * scale);
        b.To(collar + .003f, .178f * scale);
        b.To(collar + .157f, .178f * scale);
        b.To(collar + .16f, .175f * scale);
        b.To(collar + .16f, .17f * scale);
        b.To(tube - .003f, .17f * scale, 5);
        b.To(tube, .167f * scale, 5);
        if(section==BarrelSection.Sleeve)
        {
            // Clear the six ribs (maximum radius .1441 scale), then close
            // the recess behind the hidden end of the plunger.
            b.To(tube,.148f*scale);
            b.To(tube-layout.Limit-BarrelLayout.Lap-.003f,.148f*scale,4);
            b.To(tube-layout.Limit-BarrelLayout.Lap-.003f,0,4);
            return b.Finish();
        }
        b.To(tube, .122f * scale);
        if(section==BarrelSection.Front)b.StartFront(tube,.122f*scale);

        // Only the straight run and its six bevelled ribs change span.
        if(section==BarrelSection.Front)
        {
            // Cut contiguous strips in the actual surface. V still tracks
            // profile distance. Leave more original metal near the sleeve.
            float step=(tip-tube)/(ThermalSample.Bands-1);
            for(int i=0;i<ThermalSample.Bands-1;i++)
            {
                float end=i==ThermalSample.Bands-2 ? tip : tube+step*(i+1);
                float coverage=.16f+.52f*i/(ThermalSample.Bands-2);
                b.To(end-step*coverage,.122f*scale);
                b.To(end,.122f*scale,16+i);
            }
        }
        else b.To(tip, .122f * scale);
        if (tip - tube > .1f)
            for (int i = 0; i < 6; i++)
                b.Rib(i * MathF.Tau / 6, tube + .009f, tip - .082f, scale);

        // Fixed axial muzzle profile. The inner wall is a real recess, not a decal.
        b.To(tip, .143f * scale, 4);
        b.To(tip + .003f, .146f * scale, 4);
        b.To(tip + .07f, .146f * scale, 4);
        b.To(tip + .07f, .15f * scale);
        b.To(tip + .10f, .15f * scale, 5);
        b.To(tip + .10f, .149f * scale);
        if(section==BarrelSection.Front)b.To(tip+.152f,.149f*scale);
        b.To(tip + .237f, .149f * scale,section==BarrelSection.Front ? 16+ThermalSample.Bands-1 : 3);
        b.To(tip + .24f, .146f * scale);
        b.To(tip + .24f, .141f * scale, 4);
        b.To(lengthMetres - .003f, .141f * scale, 4);
        b.To(lengthMetres, .138f * scale, 4);
        b.To(lengthMetres, bore, 4);
        b.To(lengthMetres - .05f, bore, 4);
        b.To(lengthMetres - .05f, 0, 4);
        return b.Finish();
    }

    private sealed class Builder
    {
        private readonly List<Vertex> vertices = new(2200);
        private readonly List<int> body = new(6000), accent = new(400), frame = new(), steel = new();
        private readonly List<List<int>> bands=new();
        private float distance = .44f, radius, v;

        public void StartFront(float shoulder,float outer)
        {
            // Keep profile UV phase at the original shoulder.
            vertices.Clear();frame.Clear();body.Clear();steel.Clear();accent.Clear();
            distance=shoulder-BarrelLayout.Lap;
            v-=BarrelLayout.Lap;
            To(shoulder,outer);
        }

        private static void Triangle(List<int> indices, int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        public void To(float end, float outer, int slot = 3)
        {
            if(slot>=16)bands.Add(new());
            var indices = slot>=16 ? bands[slot-16] : slot switch { 1 => frame, 3 => body, 4 => steel, 5 => accent, _ => throw new ArgumentOutOfRangeException(nameof(slot)) };
            float dz = end - distance, dr = outer - radius;
            float segment = MathF.Sqrt(dz * dz + dr * dr);
            int start = vertices.Count;
            for (int i = 0; i <= Sides; i++)
            {
                // Exact seam closure. U wraps once and V measures profile distance.
                float u = (float)i / Sides;
                var (s,c) = MathF.SinCos(i == Sides ? 0 : MathF.Tau * u);
                var normal = new Vector3(c * dz, s * dz, dr) / segment;
                var tangent = new Vector4(-s, c, 0, -1);
                vertices.Add(new(new(c * radius, s * radius, -distance), normal, tangent, new(u,v)));
                vertices.Add(new(new(c * outer, s * outer, -end), normal, tangent, new(u,v + segment)));
                if (i == Sides) break;
                int a = start + 2 * i;
                if (radius != 0) Triangle(indices, a, a+1, a+2);
                if (outer != 0) Triangle(indices, a+2, a+1, a+3);
            }
            distance = end;
            radius = outer;
            v += segment;
        }

        public void Rib(float angle, float from, float to, float scale)
        {
            var (s,c) = MathF.SinCos(angle);
            var radial = new Vector3(s,c,0) * scale;
            var across = new Vector3(c,-s,0) * scale;
            // CCW cross-section looking down -Z, with the root embedded in the tube.
            ReadOnlySpan<Vector2> profile = [
                new(-.0375f,.1115f), new(.0375f,.1115f), new(.0375f,.1345f),
                new(.0315f,.1405f), new(-.0315f,.1405f), new(-.0375f,.1345f)];
            Span<Vector3> p = stackalloc Vector3[6];
            for (int i = 0; i < p.Length; i++)
                p[i] = across * profile[i].X + radial * profile[i].Y - Vector3.UnitZ * from;
            var length = -Vector3.UnitZ * (to - from);
            for (int i = 0; i < p.Length; i++)
            {
                int j = (i + 1) % p.Length;
                Face(p[i], p[i]+length, p[j]+length, p[j]);
            }
            Face(p[0],p[1],p[2],p[5]);
            Face(p[5],p[2],p[3],p[4]);
            Face(p[0]+length,p[5]+length,p[2]+length,p[1]+length);
            Face(p[5]+length,p[4]+length,p[3]+length,p[2]+length);
        }

        private void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var tangent = Vector3.Normalize(b-a);
            var normal = Vector3.Normalize(Vector3.Cross(tangent,d-a));
            var bitangent = Vector3.Cross(normal,tangent);
            int first = vertices.Count;
            Add(a); Add(b); Add(c); Add(d);
            Triangle(frame,first,first+1,first+2);
            Triangle(frame,first,first+2,first+3);
            void Add(Vector3 point) => vertices.Add(new(point, normal, new(tangent,1),
                new(Vector3.Dot(point-a,tangent), Vector3.Dot(point-a,bitangent))));
        }

        public Mswm.Mesh Finish()
        {
            Vector3 lo = new(float.PositiveInfinity), hi = new(float.NegativeInfinity);
            foreach (var vertex in vertices)
            {
                lo = Vector3.Min(lo, vertex.Position);
                hi = Vector3.Max(hi, vertex.Position);
            }
            var indices = new List<int>();
            var ranges = new List<Mswm.Part>();
            foreach (var (slot, group) in new[] { (1, frame), (3, body), (4, steel), (5, accent) })
            {
                if (group.Count == 0) continue;
                ranges.Add(new(slot, indices.Count, group.Count));
                indices.AddRange(group);
            }
            for(int i=0;i<bands.Count;i++)
            {
                ranges.Add(new(16+i,indices.Count,bands[i].Count));
                indices.AddRange(bands[i]);
            }
            return new([..vertices], [..indices], [..ranges], lo, hi, true);
        }
    }
}

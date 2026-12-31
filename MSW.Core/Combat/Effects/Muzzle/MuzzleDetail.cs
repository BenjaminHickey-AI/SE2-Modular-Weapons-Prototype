using System.Numerics;

namespace MSW.Turrets;

// Local bore coordinates. The same reusable vertex buffer serves the primary
// surface and these smaller shells. No particles, lights or timers per shell.
public static class MuzzleDetail
{
    private const int Rings=7,Sides=12;
    public const int Vertices=Rings*Sides+2;
    public const int Pressure=0,Fire=1,Wisp=4,Ember=6;
    private static readonly FlameFace[] faces=MuzzleVolume.Topology(Rings,Sides,1);
    public static ReadOnlySpan<FlameFace> Faces=>faces;
    private static readonly Vector2[] circle=Enumerable.Range(0,Sides)
        .Select(i=>new Vector2(MathF.Cos(i*MathF.Tau/Sides),MathF.Sin(i*MathF.Tau/Sides))).ToArray();

    public static int Count(in MuzzleShot shot)=>!shot.Near ? 0 :
        Ember+(shot.Sight ? 2 : Math.Clamp(shot.Profile.Sparks-1,2,5));

    public static float Ignition(in MuzzleProfile profile,float age)
    {
        float t=age/(profile.Flame*.21f);
        return t is >=0 and <1 ? (1-t)*(1-t) : 0;
    }

    public static bool Build(in MuzzleShot shot,int part,float age,Span<FlameVertex> output)
    {
        var p=shot.Profile;
        if(part<0 || part>=Count(shot) || output.Length<Vertices || !(age>=0 && age<p.End))
            return false;
        bool shock=part==Pressure,smoke=part is >=Wisp and <Ember,spark=part>=Ember;
        int key=200+part*5;
        float jitter=shot.Seed.Signed(key);
        float t=age/p.Flame;
        if(shock)t/=.48f;
        else if(smoke)t=((age-p.Delay)/p.SmokeLife-.08f*(part-Wisp))/.9f;
        else if(spark)t=(age/p.Tail-.06f)/(.79f+.14f*jitter);
        else t=(t-.18f-.088f*(part-Fire)-.045f*jitter)/(.68f+.08f*jitter);
        if(!(t>0 && t<1))return false;

        float angle=shot.Roll+part*2.4f+.65f*shot.Seed.Signed(key+1);
        float drift=shot.Seed.Signed(key+2);
        float size=1+.26f*shot.Seed.Signed(key+3);
        float rise=MathF.Sin(MathF.PI*t);
        float axial,offset,length,radius,alpha,swirl;
        Vector3 tint;
        if(shock)
        {
            // Faint airglow along a moving pressure front. No screen refraction.
            axial=.035f+.91f*t;
            offset=0;
            length=.02f+.09f*t;
            radius=.15f+1.18f*t;
            swirl=0;
            alpha=39*rise*(1-t)*(shot.InAir ? 1 : .58f);
            tint=new(255,226,184);
        }
        else if(smoke)
        {
            angle+=t*(part==Wisp ? 1.56f : -1.93f);
            axial=.24f+.53f*t+.08f*jitter;
            offset=.19f+(.61f+.21f*drift)*t;
            length=(.12f+.32f*t)*size;
            radius=(.04f+.13f*t)*size;
            swirl=.055f+.18f*t;
            alpha=44*rise*(1-t)*shot.SmokeGain;
            tint=new(149,169,189);
        }
        else if(spark)
        {
            axial=.14f+(1.26f+.47f*drift)*t*(1-.24f*t);
            offset=.09f+(1.32f+.58f*jitter)*t;
            length=.045f*size*(1-.84f*t);
            radius=.012f*size*(1-.52f*t);
            swirl=0;
            alpha=247*MathF.Min(1,12*t)*(1-t*t);
            tint=new(255,221-166*t,103-99*t);
        }
        else
        {
            angle+=drift*t*.84f;
            axial=.22f+.105f*(part-Fire)+(.5f+.17f*jitter)*t;
            offset=.15f+(.52f+.18f*drift)*t;
            length=(.052f+.104f*rise)*size;
            radius=(.065f+.135f*rise)*size;
            swirl=.064f*rise;
            alpha=94*rise*(1-.68f*t);
            tint=new(255,203-126*t,55-50*t);
        }
        alpha*=shot.Brightness*(shot.Sight && !smoke ? MuzzleProfile.SightColor : 1);
        if(alpha<1)return false;
        var (sin,cos)=MathF.SinCos(angle);
        Vector3 radial=new(0,cos,sin),tangent=new(0,-sin,cos);
        Vector3 center=Vector3.UnitX*(axial*shot.Length)+radial*(offset*shot.Width);
        Vector3 extent=Vector3.UnitX*(length*shot.Length);
        for(int r=0;r<Rings;r++)
        {
            float x=(r-3)*.25f;
            float phase=angle+4*x-7*t;
            var (a,b)=MathF.SinCos(phase);
            var row=center+extent*x+(tangent*a+radial*b)*(shot.Width*swirl*(1-x*x));
            float width=shot.Width*radius*MathF.Sqrt(1-x*x);
            for(int i=0;i<Sides;i++)
            {
                var v=circle[i];
                float wave=Vector2.Dot(circle[3*i%Sides],new Vector2(a,b));
                float ripple=shock || spark ? 0 : wave*.34f;
                var pos=row+(radial*v.X+tangent*v.Y)*(width*(1+ripple));
                float opacity=shock ? MathF.Max(0,1-2*MathF.Abs(x)) :
                    (1-.84f*x*x)*(1+ripple*2.25f);
                output[r*Sides+i]=new(pos,(byte)tint.X,(byte)tint.Y,(byte)tint.Z,
                    (byte)Math.Clamp(alpha*opacity,0,255));
            }
        }
        output[Vertices-2]=new(center-extent,(byte)tint.X,(byte)tint.Y,(byte)tint.Z,0);
        output[Vertices-1]=output[Vertices-2] with {Position=center+extent};
        return true;
    }
}

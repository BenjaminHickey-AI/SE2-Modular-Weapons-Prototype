using System.Numerics;

namespace MSW.Turrets;

public readonly record struct FlameVertex(Vector3 Position, byte R,byte G,byte B,byte A);
public readonly record struct FlameFace(int A,int B,int C,int D);

// Closed triangulated shells reconstructed from the supplied RGBA sheets.
// Positions are in metres in the shot's frozen local frame. No eye vector.
public static class MuzzleVolume
{
    public const int Rings=33,Sides=24,Frames=32,Vertices=Rings*Sides+2;
    public const int MaxNear=3;
    private const int Stride=Rings*Sides*5;
    private static readonly byte[] data=Load();
    private static readonly Vector2[] circle=Enumerable.Range(0,Sides)
        .Select(i=>new Vector2(MathF.Cos(i*MathF.Tau/Sides),MathF.Sin(i*MathF.Tau/Sides))).ToArray();
    private static readonly FlameFace[] dense=Topology(Rings,Sides,1),coarse=Topology(Rings,Sides,2);
    // Sparse draws retain the same indices as the full surface. Only read
    // vertices that the selected topology references.
    private static readonly int[] sparse=coarse.SelectMany(f=>new[]{f.A,f.B,f.C,f.D}).Distinct().Order().ToArray();
    public static ReadOnlySpan<int> SparseIndices=>sparse;
    public static ReadOnlySpan<FlameFace> Faces(bool detail)=>detail ? dense : coarse;

    private static byte[] Load()
    {
        using var input=typeof(MuzzleVolume).Assembly.GetManifestResourceStream("MSW.Muzzle.Volume")
            ?? throw new InvalidDataException("Missing muzzle sections");
        using var r=new BinaryReader(input);
        if(r.ReadUInt32()!=0x3156534d || r.ReadByte()!=Frames || r.ReadByte()!=Rings ||
            r.ReadByte()!=Sides || r.ReadByte()!=6 || input.Length!=8+Stride*Frames*6)
            throw new InvalidDataException("Muzzle section version");
        return r.ReadBytes(Stride*Frames*6);
    }

    internal static FlameFace[] Topology(int rings,int sides,int step)
    {
        int tip=rings*sides;
        var faces=new FlameFace[((rings-1)/step+2)*sides/step];
        int n=0,last=(rings-1)*sides,stride=sides*step;
        for(int i=0;i<sides;i+=step)
        {
            int next=(i+step)%sides;
            faces[n++]=new(tip,next,i,i);
            for(int j=0;j<last;j+=stride)
                faces[n++]=new(j+i,j+next,j+next+stride,j+i+stride);
            faces[n++]=new(tip+1,last+i,last+next,last+next);
        }
        return faces;
    }

    public static bool HasSurface(MuzzleLayer layer)=>layer is MuzzleLayer.Core or MuzzleLayer.PlumeA
        or MuzzleLayer.PlumeB or MuzzleLayer.PlumeC or MuzzleLayer.Gas or MuzzleLayer.Smoke;

    private static byte Sample(int i,float u)=>(byte)(data[i]+(data[i+Stride]-data[i])*u+.5f);

    public static bool Build(in MuzzleShot shot,in MuzzleSprite sprite,float age,Span<FlameVertex> output,bool high=true)
    {
        var layer=sprite.Layer;
        if(!HasSurface(layer) || sprite.Power<=0 || output.Length<Vertices)return false;
        float elapsed=age-(layer==MuzzleLayer.Smoke ? shot.Profile.Delay : 0);
        float duration=shot.Profile.Duration(layer);
        if(!(elapsed>=0 && elapsed<duration))return false;
        float t=elapsed/duration,phase=t*(Frames-1);
        int frame=Math.Min((int)phase,Frames-2);
        float u=phase-frame;
        int group=layer==MuzzleLayer.Smoke ? 5 : (int)layer;
        int index=(group*Frames+frame)*Stride;
        var axis=Vector3.Normalize(new Vector3(1,sprite.Yaw,sprite.Pitch));
        var right=Vector3.Normalize(Vector3.Cross(Vector3.UnitZ,axis));
        var up=Vector3.Cross(axis,right);
        var tile=MuzzleArt.Tile(layer);
        var basePoint=new Vector3(sprite.Along,sprite.Right,sprite.Up)-axis*tile.Center(sprite.Diameter);
        float twist=shot.Roll+sprite.Bank+t*(.45f+shot.Seed.Signed(20)*.65f);
        float gain=sprite.Power*(layer switch
        {
            MuzzleLayer.Core=>.93f,MuzzleLayer.Gas=>.62f,MuzzleLayer.Smoke=>.40f,_=>.72f
        });
        bool visible=false;
        bool smoke=layer==MuzzleLayer.Smoke;
        float phaseOffset=shot.Roll+sprite.Bank+shot.Seed.Signed(24+group)*3;
        float roughness=layer==MuzzleLayer.Core ? .055f : smoke ? .31f : .24f;
        float speed=smoke ? 9 : 15;
        float pulse=layer==MuzzleLayer.Core ? MuzzleDetail.Ignition(shot.Profile,age) : 0;
        gain*=1+.55f*pulse;
        int step=high ? 1 : 2;
        for(int r=0;r<Rings;r+=step)
        {
            float f=r/(Rings-1f);
            var (sin,cos)=MathF.SinCos(twist+f*(1.1f+t*.9f));
            var y=right*cos+up*sin;
            var z=up*cos-right*sin;
            var center=basePoint+axis*(sprite.Diameter*((25+220*f)/256-tile.Anchor));
            float wave=layer==MuzzleLayer.Core ? .014f : .078f;
            center+=y*(sprite.Height*wave*f*MathF.Sin(7*f-5*t+shot.Roll));
            // Advect two circumferential harmonics at different axial speeds.
            // Integer frequencies close the seam, even as the lobe rolls.
            var (s1,c1)=MathF.SinCos(phaseOffset+f*23-speed*t);
            var (s2,c2)=MathF.SinCos(f*41-speed*1.45f*t-phaseOffset);
            float strength=roughness*MathF.Min(1,f*6)*(.55f+.7f*t);
            for(int i=0;i<Sides;i+=step)
            {
                int sample=index+(r*Sides+i)*5;
                var v=circle[i];
                float radius=Math.Max(.5f,Sample(sample,u))*sprite.Height/512;
                float eddy=Vector2.Dot(circle[i*3%Sides],new Vector2(s1,c1))*.64f+
                    Vector2.Dot(circle[i*7%Sides],new Vector2(s2,c2))*.36f;
                radius*=1+strength*eddy;
                var pos=center+(y*v.X+z*v.Y)*radius;
                float density=1+eddy*strength*(smoke ? 3.6f : 2.6f);
                // Break up the axial silhouette as the jet cools. The same
                // advected field controls color, radius and transparency.
                if(layer!=MuzzleLayer.Core)
                    density*=Math.Clamp(1-(.18f+.62f*t)*(.75f-eddy),.04f,1);
                byte alpha=(byte)Math.Clamp(Sample(sample+4,u)*gain*density,0,255);
                visible|=alpha>1;
                float heat=1+strength*eddy*.62f;
                output[r*Sides+i]=new(pos,Sample(sample+1,u),
                    (byte)Math.Min(255,Sample(sample+2,u)*heat+pulse*38),
                    (byte)Math.Min(255,Sample(sample+3,u)*heat+pulse*85),alpha);
            }
        }
        output[Vertices-2]=output[0] with {Position=basePoint};
        output[Vertices-1]=output[(Rings-1)*Sides] with
            {Position=basePoint+axis*(sprite.Diameter*(249f/256-tile.Anchor)),A=0};
        return visible;
    }
}

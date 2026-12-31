namespace MSW.Turrets;

// All offsets are in the frozen bore frame. Changing camera angle only
// changes how the native renderer presents each sheet, never its trajectory.
public readonly partial record struct MuzzleShot
{
    public const int OuterGas=7,InnerGas=8,TrailingSmoke=9;
    // Even shots are independent anchors. Odd shots pick a variant other
    // than both neighbours without relying on the client seeing every cue.
    private static MuzzleLayer Variant(MuzzleSeed seed)
    {
        static int Pick(MuzzleSeed key)=>Math.Clamp((int)((key.Signed(6)+1)*1.5f),0,2);
        int n=Pick(seed);
        if((seed.Shot&1)!=0)
        {
            int a=Pick(seed with {Shot=seed.Shot-1});
            int b=Pick(seed with {Shot=unchecked(seed.Shot+1)});
            n=a==b ? (a+(seed.Signed(7)<0 ? 1 : 2))%3 : 3-a-b;
        }
        return (MuzzleLayer)((int)MuzzleLayer.PlumeA+n);
    }

    private static float Ease(float x)
    {
        x=Math.Clamp(x,0,1);
        return x*x*(3-2*x);
    }

    // Place the atlas anchor on the emission path after tilting the sheet.
    // A tilted quad rotated about its center would detach from the lip.
    private static MuzzleSprite Lobe(MuzzleLayer layer,float width,float height,float power,
        float start,float radius,float azimuth,float slope,float bank)
    {
        float anchor=MuzzleArt.Tile(layer).Center(width)/MathF.Sqrt(1+slope*slope);
        float y=MathF.Cos(azimuth),z=MathF.Sin(azimuth);
        float offset=radius+anchor*slope;
        return new(layer,start+anchor,y*offset,z*offset,width,height,power,z*slope,y*slope,bank);
    }

    private MuzzleSprite Side(int i,MuzzleLayer layer,float age,float power,float w,float h)
    {
        float t=Math.Clamp(age/Profile.Flame,0,1.25f);
        float growth=Ease(t/Rise);
        if(layer==MuzzleLayer.Core)
            return Lobe(layer,w,h,power,0,0,0,0,0);
        if(layer==MuzzleLayer.Smoke)
        {
            bool second=i==TrailingSmoke;
            float u=Math.Clamp((age-Profile.Delay)/Profile.SmokeLife,0,1);
            // A fast jet sheds momentum, widens and rolls into two unequal
            // clouds. Stretch across the bore as axial expansion slows.
            float drift=u*(2-u);
            float spread=Ease(u*1.8f);
            float curl=Seed.Signed(second ? 163 : 162);
            float angle=Roll+(second ? 2.46f : -.57f)+
                (second ? -1 : 1)*drift*(.95f+.51f*curl);
            float length=second ? .43f+.24f*drift : 1-.28f*drift;
            float breadth=second ? .48f+.72f*spread : 1+.51f*spread;
            float feather=1-.48f*spread;
            return Lobe(layer,w*length,h*breadth,power*(second ? .31f : .66f)*feather,
                Length*(second ? .12f+.28f*drift : .52f*drift),
                Width*(second ? .15f+.54f*drift : .32f*drift),
                angle,(second ? .32f : .15f)*drift,(second ? -.55f : .22f)+curl*.55f*drift);
        }
        if(layer==MuzzleLayer.Gas)
        {
            if(i<OuterGas)
                return Lobe(layer,w,h,power*(Near ? .55f : 1),0,0,Roll+2.1f,
                    .09f*growth,-.36f*growth);
            bool second=i==InnerGas;
            float k=second ? .72f : 1;
            float expand=Ease(t/(Rise*k+.12f));
            float angle=Roll+(second ? 3.62f : 1.02f)+Twist*t;
            float slope=Spread*k*(.65f+.35f*expand);
            float scale=(.44f+.31f*expand)*k;
            float peel=Width*(.055f+.24f*expand)*k;
            return Lobe(layer,w*scale,h*(.38f+.4f*expand),power*(second ? .36f : .44f),
                Length*(second ? .04f : .12f)*expand,peel,angle,slope,
                (second ? -.54f : .47f)+Twist*t*.38f);
        }
        // Keep one authored plume. Vary its silhouette and roll gently
        // about the hot axial core while the outer gas breaks away.
        return Lobe(layer,w,h*(1+growth*(Spread-.34f)),power,0,0,
            Roll+Twist*t,Bend*growth,Mirror+.24f*Twist*growth);
    }
}

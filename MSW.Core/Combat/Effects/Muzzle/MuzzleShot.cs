namespace MSW.Turrets;

public readonly record struct MuzzleSprite(MuzzleLayer Layer,float Along,float Right,float Up,
    float Diameter,float Height,float Power,float Pitch=0,float Yaw=0,float Bank=0);

public readonly partial record struct MuzzleShot
{
    public CombatCue Cue {get;init;}
    public MuzzleProfile Profile {get;init;}
    public MuzzleSeed Seed {get;init;}
    public bool InAir {get;init;}
    public int Owner {get;init;}
    public int Priority {get;init;}
    public bool Sight=>Priority==0;
    public bool Near=>Priority<=1;
    public int SparkCount=>Near && !Sight ? Profile.Sparks : 0;
    public const int FirstSpark=10, Parts=FirstSpark+MuzzleProfile.MaxSparks;
    public int Count=>Priority==3 ? 3 : Priority==2 ? 5 : FirstSpark+SparkCount;
    public float Brightness {get;init;}
    public float Length {get;init;}
    public float Width {get;init;}
    public float Roll {get;init;}
    public float SmokeGain {get;init;}
    public MuzzleLayer Plume {get;init;}
    private float Bend {get;init;}
    private float Spread {get;init;}
    private float Twist {get;init;}
    private float Rise {get;init;}
    private float Mirror {get;init;}
    public static int Rank(double distance,bool sight)=>sight ? 0 : distance<=85 ? 1 : distance<=240 ? 2 : 3;

    public static MuzzleShot Create(in CombatCue cue,int owner,int priority,bool air,bool repeated)
    {
        var seed=new MuzzleSeed(cue.Source,cue.Shot);
        var p=MuzzleProfile.For(cue.Size,air);
        return new()
        {
            Cue=cue,InAir=air,Profile=p,Seed=seed,Owner=owner,Priority=priority,Plume=Variant(seed),
            Bend=.068f+.044f*seed.Signed(8),Spread=.36f+.11f*seed.Signed(9),
            Twist=.85f*seed.Signed(10),Rise=.38f+.14f*seed.Signed(11),
            Mirror=seed.Signed(12)>0 ? MathF.PI : 0,
            Length=p.Length*(1+.10f*seed.Signed(1)),Width=p.Width*(1+.12f*seed.Signed(2)),
            Roll=MathF.PI*seed.Signed(3),Brightness=1+.10f*seed.Signed(4),
            SmokeGain=(air ? 1 : .54f)*(repeated ? .48f : 1)*(priority==0 ? MuzzleProfile.SightSmoke : 1)
        };
    }

    // The server supplies velocity at the extended aperture, including
    // angular velocity cross the lever arm. No live retracting transform.
    public Point3 Origin(double age)=>Cue.Position+Cue.Velocity*age;
    public Point3 Center(double age,float along)=>Origin(age)+Cue.Direction*along;
    public float LightPower(in MuzzleEnvelope e)=>Profile.Intensity*Brightness*e.Light*
        (Sight ? MuzzleProfile.SightLight : 1);

    public MuzzleSprite Part(int i,float age,in MuzzleEnvelope e,float front=0)
    {
        var layer=i switch
        {
            0=>Plume,1=>MuzzleLayer.Front,2=>MuzzleLayer.Core,3=>MuzzleLayer.Gas,
            4 or 5=>MuzzleLayer.Glow,6 or TrailingSmoke=>MuzzleLayer.Smoke,
            OuterGas or InnerGas=>MuzzleLayer.Gas,_=>MuzzleLayer.Spark
        };
        var tile=MuzzleArt.Tile(layer);
        float fire=Brightness*(Sight ? MuzzleProfile.SightColor : 1);
        float xScale=Length/1.60f,yScale=Width/.65f;
        float h=tile.Height*yScale;
        if(layer==MuzzleLayer.Glow)
        {
            float bloom=Ease(age/Profile.Flame*2.4f);
            float size=h*(i==4 ? .69f+.23f*bloom : 1+.42f*bloom);
            return new(layer,(i==4 ? .045f : .33f+.44f*bloom)*xScale,0,0,size,size,
                e.Light*fire*(i==4 ? .53f : .23f));
        }
        if(layer==MuzzleLayer.Front)
            return new(layer,.105f*xScale,0,0,h,h,fire*front);
        if(layer!=MuzzleLayer.Spark)
        {
            float w=tile.Width*xScale;

            float power=layer switch
            {
                MuzzleLayer.Core=>e.White,MuzzleLayer.Gas=>e.Gas,
                MuzzleLayer.Smoke=>e.Smoke*SmokeGain,_=>e.Fire
            };
            if(layer!=MuzzleLayer.Smoke)power*=fire;
            return Side(i,layer,age,power*(1-front),w,h);
        }
        // Distribute sparks around the bore with a keyed angular offset.
        // Their axial and lateral velocity decay at different rates. Align
        // each hot streak to its instantaneous velocity, not the source.
        float t=Math.Clamp(age/Profile.Tail,0,1);
        float az=Roll+2.399963f*(i-FirstSpark)+.46f*Seed.Signed(50+i);
        float cone=.41f+.24f*Seed.Signed(70+i);
        float speed=1.92f+.57f*Seed.Signed(90+i);
        float drag=InAir ? .34f : .15f;
        float travel=Length*(.025f+speed*t*(1-drag*t));
        float sideways=Length*speed*cone*t*(1-.5f*drag*t);
        float slope=cone*(1-drag*t)/(1-2*drag*t);
        var (y,x)=MathF.SinCos(az);
        float sparkSize=1+.36f*Seed.Signed(130+i);
        float streak=sparkSize*(1.85f-1.27f*t)*speed/1.92f;
        float fade=Math.Clamp((.91f+.085f*Seed.Signed(110+i)-t)*5,0,1);
        return new(layer,travel,x*sideways,y*sideways,tile.Width*yScale*streak,h*sparkSize*.82f,
            fire*e.Sparks*fade*1.24f,y*slope,x*slope);
    }
}

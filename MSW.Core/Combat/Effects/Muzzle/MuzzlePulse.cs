namespace MSW.Turrets;

// Exterior short pulse measured against the 60 Hz comparison. Use the
// existing 32-sample sheets and particle slots. No separate shot clock.
public static class MuzzlePulse
{
    public static bool MatchesView(in MuzzleShot shot,int gunner)=>
        shot.Owner>0 && shot.Sight==(shot.Owner==gunner);

    public static bool UseMesh(in MuzzleShot shot,int gunner,double distance)=>
        shot.Sight && MatchesView(shot,gunner) && distance>=.45;

    public static float Duration(in MuzzleShot shot,MuzzleLayer layer)
    {
        var p=shot.Profile;
        if(shot.Sight || layer==MuzzleLayer.Spark)return p.Duration(layer);
        float scale=p.Flame/.135f;
        return layer switch
        {
            MuzzleLayer.Core=>.074f*scale,
            MuzzleLayer.Gas=>.084f*scale,
            MuzzleLayer.Glow=>.097f*scale,
            MuzzleLayer.Smoke=>MathF.Min(.105f*scale,p.SmokeLife),
            _=>.079f*scale
        };
    }

    public static float End(in MuzzleShot shot)=>shot.Sight ? shot.Profile.End :
        shot.Near ? MathF.Max(shot.Profile.Tail,shot.Profile.Delay+Duration(shot,MuzzleLayer.Smoke)) :
        Duration(shot,shot.Plume);

    private static float Fade(float t,float start)
    {
        float u=Math.Clamp((t-start)/(1-start),0,1);
        return 1-u*u*(3-2*u);
    }

    public static float Light(in MuzzleShot shot,float age)
    {
        if(shot.Sight)return 1;
        float t=age/Duration(shot,MuzzleLayer.Glow);
        return (1+.75f*Fade(t,.17f))*Fade(t,.35f);
    }

    public static MuzzleSprite Part(in MuzzleShot shot,int index,float age,in MuzzleEnvelope env,float front)
    {
        if(shot.Sight)return shot.Part(index,age,env,front);
        // Reuse one outer gas slot for a narrower white axial streak.
        // Both cores remain registered at the lip while the tip expands.
        bool tip=index==MuzzleShot.OuterGas;
        int source=tip ? 2 : index;
        var sprite=shot.Part(source,age,env,front);
        var layer=sprite.Layer;
        float start=layer==MuzzleLayer.Smoke ? shot.Profile.Delay : 0;
        float t=(age-start)/Duration(shot,layer);
        if(t<0 || t>=1)return sprite with {Power=0};
        if(layer==MuzzleLayer.Core)
        {
            float width=sprite.Diameter*(tip ? 1.08f+.20f*t : .76f+.15f*t);
            return sprite with
            {
                Along=MuzzleArt.Tile(layer).Center(width),Diameter=width,
                Height=sprite.Height*(tip ? .26f+.18f*t : .97f),
                Power=shot.Brightness*(1-front)*Fade(t,.67f)
            };
        }
        if(layer==MuzzleLayer.Spark)
        {
            float spread=.37f;
            return sprite with
            {
                Right=sprite.Right*spread,Up=sprite.Up*spread,
                Yaw=sprite.Yaw*spread,Pitch=sprite.Pitch*spread,
                Diameter=sprite.Diameter*.66f,Height=sprite.Height*.72f,
                Power=sprite.Power*Math.Clamp((t-.14f)*4,0,1)
            };
        }
        if(layer==MuzzleLayer.Glow)
            return sprite with {Diameter=sprite.Diameter*.76f,Height=sprite.Height*.76f,
                Power=sprite.Power*(index==4 ? 1.62f : 1.25f)*Fade(t,.36f)};
        if(layer==MuzzleLayer.Smoke)
            return sprite with {Power=index==MuzzleShot.TrailingSmoke ? 0 : sprite.Power*.13f*Fade(t,.22f)};
        if(layer==MuzzleLayer.Gas)
            return sprite with {Height=sprite.Height*.65f,
                Power=index==MuzzleShot.InnerGas ? 0 : sprite.Power*.44f*Fade(t,.33f)};
        if(layer==MuzzleLayer.Front)return sprite with {Power=sprite.Power*Fade(t,.55f)};

        // Scale offsets with the quad so its authoring anchor stays fixed.
        float scale=.81f+.15f*t;
        return sprite with
        {
            Diameter=sprite.Diameter*scale,Height=sprite.Height*(.53f+.21f*t),
            Along=sprite.Along*scale,Right=sprite.Right*scale,Up=sprite.Up*scale,
            Power=sprite.Power*Fade(t,.62f)
        };
    }
}

namespace MSW.Turrets;

// Native additive sheets supply the hot detail. Keep more of the shell when
// looking down the bore, where a side sheet projects to a thin line.
public readonly record struct MuzzleBlend(float Texture,float Surface)
{
    public static MuzzleBlend For(MuzzleLayer layer,float alignment,float visibility)
    {
        if(layer==MuzzleLayer.Front)return default;
        if(!MuzzleVolume.HasSurface(layer))return new(1,0);
        bool diffuse=layer is MuzzleLayer.Gas or MuzzleLayer.Smoke;
        float t=diffuse ? Math.Clamp((MathF.Abs(alignment)-.80f)/.198f,0,1)
                        : Math.Clamp((MathF.Abs(alignment)-.42f)/.55f,0,1);
        float side=1-t*t*(3-2*t);
        float coverage=Math.Clamp(visibility,0,1)*side;
        var (light,body,end)=layer switch
        {
            MuzzleLayer.Core=>(.92f,.14f,.64f),
            MuzzleLayer.Gas=>(.66f,.22f,.57f),
            MuzzleLayer.Smoke=>(.87f,.11f,.45f),
            _=>(.90f,.17f,.60f)
        };
        return new(light*coverage,end+(body-end)*coverage);
    }

    // Keep a softer silhouette even when a native sheet is unavailable.
    public static float Fallback(MuzzleLayer layer)=>For(layer,1,0).Surface;
}

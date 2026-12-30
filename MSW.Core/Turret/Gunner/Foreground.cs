using System.Numerics;

namespace MSW.Turrets;

// Optics-only light and vapor. Camera-local origins use the same projection as
// the sight. Only steam retains a lower-edge cue when the vents are cropped.
public readonly record struct Foreground(Vector2 Muzzle,Vector2 RightVent,float Flash,float Gas,float Vapor,
    float Age,float Size,float Phase,Vector2 Center,Vector2 Pip)
{
    public const float ClearRadius=142;
    private float BarrelSlope {get;init;}

    private float SleeveTop {get;init;}

    // Keep the entire curve hull outside the front tube tangent. The wider
    // sleeve is closer to the camera and has its own vertical cutoff.
    public Vector2 Spill(int side,Vector2 point)
    {
        float edge=BarrelSlope*(point.Y-Center.Y)+1;
        return new(Center.X+side*(edge+MathF.Abs(point.X-Muzzle.X)),point.Y);
    }
    public static Foreground Sample(Viewport view,Vector3 muzzle,Vector3 vent,Vector2 pip,
        ShotEvent shot,double now,double entered,int gauge,float exhaust,bool reduced)
    {
        float w=view.Width/view.Scale,h=view.Height/view.Scale;
        var center=new Vector2(w/2,h/2);
        // Tangency on the last full-width ring, 53 mm behind the aperture.
        // Match BarrelMesh rather than projecting the axis or the rear collar.
        float scale=.54f+.0046f*Math.Clamp(gauge,25,100);
        float radius=.149f*scale;
        float height=-muzzle.Y;
        var tangent=muzzle+new Vector3(0,radius*radius/height,.053f);
        var tip=view.Project(tangent)/view.Scale;
        float sleeve=view.Project(vent+Vector3.UnitY*(.178f*scale)).Y/view.Scale;
        if(!float.IsFinite(sleeve))sleeve=h+1;
        var port=view.Project(vent)/view.Scale;
        float offset=float.IsFinite(port.X) ? Math.Clamp(port.X-center.X,72,Math.Min(w*.34f,center.X-300)) : w*.26f;
        float baseY=float.IsFinite(port.Y) ? Math.Clamp(port.Y,center.Y+155,h-3) : h-3;
        double age=now-shot.Time;
        bool active=shot.Number>0 && shot.Time>entered && age>=0 && age<.56;
        float t=active ? (float)age : 0;
        float flash=active ? Math.Max(0,1-t/.102f) : 0;
        float gas=active ? Math.Clamp(t/.075f,0,1)*Math.Clamp((.56f-t)/.42f,0,1) : 0;
        float size=.58f+.42f*Math.Clamp((gauge-25)/75f,0,1);
        float phase=reduced ? .35f : (float)((now*1.65)%1);
        // The raised band behind this ring adds one millimetre of radius.
        float band=.15f*scale;
        float slope=height>band ? band/MathF.Sqrt(height*height-band*band)*
            MathF.Abs(view.M11*w/(view.M22*h)) : float.NaN;
        if(!float.IsFinite(slope) || !float.IsFinite(tip.LengthSquared()) ||
            tip.X<0 || tip.X>w || tip.Y<=center.Y || tip.Y>=h || tip.Y>=sleeve)
        {
            flash=gas=slope=0;
            tip=center;
        }
        return new Foreground(tip,new(offset,baseY),flash*(reduced ? .32f : 1),gas,
            Math.Clamp(exhaust,0,1),reduced ? .09f : t,size,phase,center,pip){BarrelSlope=slope,SleeveTop=sleeve};
    }

    public bool VisibleSpill(Vector2 point)=>point.Y<SleeveTop;

    public float SafeRadius(Vector2 position,float radius)
    {
        float free=Vector2.Distance(position,Center);
        if(float.IsFinite(Pip.LengthSquared()))free=Math.Min(free,Vector2.Distance(position,Pip));
        return Math.Clamp(free-ClearRadius,0,radius);
    }

    public Vector2 Outlet(int side)=>new(Center.X+side*RightVent.X,RightVent.Y);

    // A single separating plane per sight point keeps the entire Bezier
    // hull clear, including long curved tails crossing the sight line.
    // The compact flash can sit closer to the reticle than drifting smoke.
    public const float FlashClearRadius=86;
    public bool ClearFlash(Vector2 root,Vector2 point,int side)=>
        Clear(root,point,side,FlashClearRadius);

    // At full pressure the five overlaid layers composite to about 50%
    // at the throat under standard source-over blending.
    public int SteamAlpha(int layer)=>(int)(MathF.Sqrt(Vapor)*(16+8*layer));

    public bool Clear(Vector2 root,Vector2 point,int side=0,float radius=ClearRadius)
    {
        bool Outside(Vector2 origin,Vector2 p,Vector2 aim)
        {
            var d=origin-aim;
            float length=d.Length();
            if(length<radius)return false;
            var outward=new Vector2(side*.6f,.8f);
            if(side!=0 && Vector2.Dot(d,outward)>=radius+6)
                return Vector2.Dot(p-aim,outward)>=radius;
            return Vector2.Dot(p-aim,d)>=radius*length;
        }
        return Outside(root,point,Center) && (!float.IsFinite(Pip.LengthSquared()) || Outside(root,point,Pip));
    }

    public Vector2 Stream(int side,float u,float layer,bool steam,float seed)
    {
        var root=steam ? Outlet(side) : Muzzle;
        float t=Age/.56f;
        float reach=steam ? (175+190*Vapor)*(.8f+.2f*Size) : (106+275*t)*Size;
        float curl=steam ? 148+42*Vapor : (21+95*t)*Size;
        float wave=MathF.Sin(12*u-Phase*MathF.Tau+side+layer+seed);
        float lift=curl*u*(.62f+.38f*u)+u*(layer*curl*.26f+wave*(steam ? 21 : 14));
        return root+new Vector2(side*reach*u*(1-.09f*layer),-lift);
    }
}

using System.Numerics;

namespace MSW.Turrets;

public readonly record struct ScreenBox(float Left,float Top,float Right,float Bottom)
{
    public float Distance(Vector2 pip) => Vector2.Distance(pip,Vector2.Clamp(pip,new(Left,Top),new(Right,Bottom)));
}

public readonly record struct OpticalContact(long Id,string Name,float Range,Vector3 Center,Vector3 X,Vector3 Y,Vector3 Z);

public readonly record struct Viewport(float X,float Y,float Width,float Height,float M11,float M22,float Near)
{
    public float Scale => MathF.Min(Width/1600,Height/900);
    public Vector2 Project(Vector3 v) => v.Z<=-Near ?
        new(X+Width*.5f*(1-M11*v.X/v.Z),Y+Height*.5f*(1+M22*v.Y/v.Z)) : new(float.NaN);

    public bool Bounds(in OpticalContact target,out ScreenBox box)
    {
        box=default;
        Span<Vector3> corners=stackalloc Vector3[8];
        Vector2 min=new(float.PositiveInfinity),max=new(float.NegativeInfinity);
        for(int i=0;i<8;i++)
        {
            var p=target.Center+((i&1)==0 ? -target.X : target.X)+
                ((i&2)==0 ? -target.Y : target.Y)+((i&4)==0 ? -target.Z : target.Z);
            corners[i]=p;
            if(p.Z<=-Near)
            {
                var screen=Project(p);
                min=Vector2.Min(min,screen);
                max=Vector2.Max(max,screen);
            }
            for(int bit=1;bit<=4;bit*=2)
            {
                if((i&bit)==0) continue;
                var q=corners[i^bit];
                if((p.Z<=-Near)==(q.Z<=-Near)) continue;
                var cut=Vector3.Lerp(p,q,(-Near-p.Z)/(q.Z-p.Z));
                cut.Z=-Near;
                var edge=Project(cut);
                min=Vector2.Min(min,edge);
                max=Vector2.Max(max,edge);
            }
        }
        min=Vector2.Max(min,new(X,Y));
        max=Vector2.Min(max,new(X+Width,Y+Height));
        if(!(max.X>min.X && max.Y>min.Y)) return false;
        box=new(min.X,min.Y,max.X,max.Y);
        return true;
    }
}

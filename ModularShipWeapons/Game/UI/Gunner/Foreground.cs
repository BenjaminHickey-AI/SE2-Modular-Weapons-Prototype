using Keen.VRage.Render.Data;
using MSW.Turrets;
using Color=Keen.VRage.Library.Mathematics.ColorSRGB;
using Curve=Keen.VRage.Library.Mathematics.QuadraticBezier2;
using V=Keen.VRage.Library.Mathematics.Vector2;
using N=System.Numerics.Vector2;

namespace ModularShipWeapons.Game;

internal static partial class GunnerHud
{
    internal sealed partial class GunnerDisplay
    {
        private bool foregroundFailed;
        private void DrawForeground(Viewport view,in GunnerFrame frame,float thermalFill)
        {
            if(foregroundFailed)return;
            var a=frame.Ammo;
            if(!a.Overheated && (a.Committed.Number==0 || a.Time-a.Committed.Time>=.56))return;
            try
            {
                var f=Foreground.Sample(view,frame.Muzzle,frame.Vent,pip,a.Committed,a.Time,entered,
                    a.Gauge,ThermalSample.SightVapor(a.Heat,a.Overheated,thermalFill),reduced);
                // A single shot envelope avoids stacking flashes at high RPM.
                // Draw before the sight, contacts and instruments.
                for(int side=-1;side<=1;side+=2)
                {
                    float seed=((a.Committed.Number*13+side*5)&31)*.197f;
                    if(f.Vapor>0)Plume(f,side,true,0);
                    if(f.Gas>0)Plume(f,side,false,seed);
                    if(f.Flash>0)Flame(f,side);
                }
            }
            catch(Exception e)
            {
                foregroundFailed=true;
                SE2Core.Log.Write($"MSW optional gunner foreground disabled: {e.Message}");
            }
        }

        private V Pixel(N p)=>new(p.X*scale,p.Y*scale);

        private void Plume(in Foreground f,int side,bool steam,float seed)
        {
            var root=steam ? f.Outlet(side) : f.Spill(side,f.Muzzle);
            
            Span<Curve> path=stackalloc Curve[10];
            // Nested translucent streams share one throat. Travel ripples
            // distort the edges without opening gaps between emissions.
            for(int i=0;i<5;i++)
            {
                float layer=i==0 ? 0 : (i%2==0 ? 1 : -1)*(i<=2 ? .86f : .29f);
                float width=(steam ? 92 : 46+82*f.Age)*f.Size*(1-.18f*i);
                float alpha=steam ? f.SteamAlpha(i) : f.Gas*(17+i*6);
                if(alpha<1)continue;
                float length=1-.108f*i;
                bool clear=true;
                for(int j=0;j<4;j++)
                {
                    float t=j*.25f,u=(j+1)*.25f;
                    var a=f.Stream(side,t*length,layer,steam,seed);
                    var b=f.Stream(side,u*length,layer,steam,seed);
                    var c=f.Stream(side,(t+.125f)*length,layer,steam,seed)*2-(a+b)*.5f;
                    var da=new N(0,width*(.052f+t));
                    var db=new N(0,width*(.052f+u));
                    var dc=new N(0,width*(.177f+t)*(.98f+.24f*MathF.Sin(j*5+i+seed-f.Phase*MathF.Tau)));
                    var top=a-da;var bottom=a+da;
                    var nextTop=b-db;var nextBottom=b+db;
                    var upper=c-dc;var lower=c+dc;
                    if(!steam)
                    {
                        if(!f.VisibleSpill(bottom) || !f.VisibleSpill(nextBottom) || !f.VisibleSpill(lower))
                        { clear=false;break; }
                        top=f.Spill(side,top);bottom=f.Spill(side,bottom);
                        nextTop=f.Spill(side,nextTop);nextBottom=f.Spill(side,nextBottom);
                        upper=f.Spill(side,upper);lower=f.Spill(side,lower);
                    }
                    if(!f.Clear(root,top,side) || !f.Clear(root,nextTop,side) || !f.Clear(root,upper,side) ||
                       !f.Clear(root,bottom,side) || !f.Clear(root,nextBottom,side) || !f.Clear(root,lower,side))
                    { clear=false;break; }
                    if(j==0)path[9]=new(Pixel(bottom),Pixel(top));
                    if(j==3)path[4]=new(Pixel(nextTop),Pixel(nextBottom));
                    path[j]=new(Pixel(top),Pixel(nextTop),Pixel(upper));
                    path[8-j]=new(Pixel(nextBottom),Pixel(bottom),Pixel(lower));
                }
                if(!clear)continue;
                var gradient=GradientFillData.CreateLinearGradient(new V(side<0?1:0,.5f),
                    new V(side<0?0:1,.5f),steam ? new Color(164,211,242,0) : new Color(163,162,158,0));
                batch.DrawFill(path,steam ? new Color(223,244,255,(int)alpha) :
                    new Color(229,202,166,(int)alpha),gradient);
            }
        }

        private void Flame(in Foreground f,int side)
        {
            // One short rounded flare starts on the moving rim. No detached
            // fan of triangles and no substitute origin if the rim is cropped.
            var m=f.Muzzle;
            float r=f.Size*(14+8*(1-f.Flash));
            float w=side*r*2.8f;
            var root=f.Spill(side,m);
            var top=root;
            var bottom=f.Spill(side,new(m.X,m.Y+2*r));
            var outerTop=f.Spill(side,new(m.X+w,m.Y));
            var outerBottom=f.Spill(side,new(m.X+w,m.Y+2*r));
            if(!f.VisibleSpill(bottom) || !f.ClearFlash(root,top,side) || !f.ClearFlash(root,bottom,side) ||
                !f.ClearFlash(root,outerTop,side) || !f.ClearFlash(root,outerBottom,side))return;
            var end=Pixel((outerTop+outerBottom)*.5f);
            Span<Curve> path=stackalloc Curve[3];
            path[0]=new(Pixel(top),end,Pixel(outerTop));
            path[1]=new(end,Pixel(bottom),Pixel(outerBottom));
            path[2]=new(Pixel(bottom),Pixel(top));
            var falloff=GradientFillData.CreateLinearGradient(new V(side<0?1:0,.5f),
                new V(side<0?0:1,.5f),new Color(255,110,19,0));
            batch.DrawFill(path,new Color(255,214,139,(int)(210*f.Flash)),falloff);
        }
    }
}

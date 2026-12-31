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
            if(!a.Overheated)return;
            try
            {
                var f=Foreground.Sample(view,frame.Muzzle,frame.Vent,pip,a.Committed,a.Time,entered,
                    a.Gauge,ThermalSample.SightVapor(a.Heat,a.Overheated,thermalFill),reduced);
                if(f.Vapor>0)for(int side=-1;side<=1;side+=2)Plume(f,side);
            }
            catch(Exception e)
            {
                foregroundFailed=true;
                SE2Core.Log.Write($"MSW optional gunner foreground disabled: {e.Message}");
            }
        }

        private V Pixel(N p)=>new(p.X*scale,p.Y*scale);

        private void Plume(in Foreground f,int side)
        {
            const float seed=0;
            var root=f.Outlet(side);
            
            Span<Curve> path=stackalloc Curve[10];
            // Nested translucent streams share one throat. Travel ripples
            // distort the edges without opening gaps between emissions.
            for(int i=0;i<5;i++)
            {
                float layer=i==0 ? 0 : (i%2==0 ? 1 : -1)*(i<=2 ? .86f : .29f);
                float width=92*f.Size*(1-.18f*i);
                float alpha=f.SteamAlpha(i);
                if(alpha<1)continue;
                float length=1-.108f*i;
                bool clear=true;
                for(int j=0;j<4;j++)
                {
                    float t=j*.25f,u=(j+1)*.25f;
                    var a=f.Stream(side,t*length,layer,true,seed);
                    var b=f.Stream(side,u*length,layer,true,seed);
                    var c=f.Stream(side,(t+.125f)*length,layer,true,seed)*2-(a+b)*.5f;
                    var da=new N(0,width*(.052f+t));
                    var db=new N(0,width*(.052f+u));
                    var dc=new N(0,width*(.177f+t)*(.98f+.24f*MathF.Sin(j*5+i+seed-f.Phase*MathF.Tau)));
                    var top=a-da;var bottom=a+da;
                    var nextTop=b-db;var nextBottom=b+db;
                    var upper=c-dc;var lower=c+dc;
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
                    new V(side<0?0:1,.5f),new Color(164,211,242,0));
                batch.DrawFill(path,new Color(223,244,255,(int)alpha),gradient);
            }
        }
    }
}

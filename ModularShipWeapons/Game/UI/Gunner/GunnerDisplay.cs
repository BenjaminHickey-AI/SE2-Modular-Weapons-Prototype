using Keen.Game2.Client.GameSystems.GPS;
using Keen.VRage.Render.Contracts;
using MSW.Turrets;
using Color=Keen.VRage.Library.Mathematics.ColorSRGB;
using V=Keen.VRage.Library.Mathematics.Vector2;
using N=System.Numerics.Vector2;

namespace ModularShipWeapons.Game;

internal static partial class GunnerHud
{
    internal sealed partial class GunnerDisplay
    {
        private static readonly Color White=new(241,249,255,245), Cyan=new(98,210,243,240),
            Amber=new(255,180,95,245), Hot=new(255,101,64,255), Mint=new(126,255,204,250),
            Dim=new(156,188,205,220), Ink=new(3,17,28,210), Track=new(70,97,117,205);
        private readonly bool reduced=Environment.GetEnvironmentVariable("MSW_REDUCED_MOTION")=="1";
        private readonly ContactTracker tracker=new();
        private long session=-1,last;
        private double radius,entered;
        private ImmediateDrawBatch batch=null!;
        private Font font=default!;
        private float scale,width,height,letter;
        private N pip;
        private OverheatBar thermalBar;

        internal void Render(ImmediateDrawBatch target,GPSMarkersSessionComponentDefinition definition,Viewport view,in GunnerFrame frame)
        {
            var now=System.Diagnostics.Stopwatch.GetTimestamp();
            bool fresh=session!=frame.Ticket;
            if(fresh)
            {
                tracker.Reset();
                session=frame.Ticket;
                radius=0;
                entered=double.NaN;
            }
            if(fresh || !frame.Ammo.Valid || layout!=frame.Ammo.Bank.Layout)
            {
                Array.Clear(sweeps);
                layout=frame.Ammo.Bank.Layout;
            }
            if(fresh || !frame.Ammo.Valid)thermalBar=default;
            float thermalFill=thermalBar.Sample(frame.Ammo.Heat,frame.Ammo.Overheated,frame.Ammo.CoolingHold>0);
            if(!frame.Ammo.Valid) entered=double.NaN;
            else if(double.IsNaN(entered)) entered=frame.Ammo.Time;
            float dt=fresh ? 0 : (float)System.Diagnostics.Stopwatch.GetElapsedTime(last,now).TotalSeconds;
            last=now;
            scale=view.Scale;
            width=view.Width/scale;
            height=view.Height/scale;
            pip=view.Project(frame.Point)/scale;
            panelBottom=PanelTop+PanelHeight(frame.Ammo.Bank.RowCount);
            batch=target;
            font=definition.Font;
            try
            {
                letter=definition.RegualarFontSize;
                var measured=font.MeasureString("MG").Y*letter;
                if(measured>0) letter*=16*scale/measured;
                if(frame.Ammo.Valid)DrawForeground(view,frame,thermalFill);
                if(pip.X>=0 && pip.X<=width && pip.Y>=0 && pip.Y<=height)
                {
                    var candidates=frame.Contacts;
                    var brackets=tracker.Update(candidates,view,pip*scale,dt,reduced);
                    for(int i=brackets.Length-1;i>=0;i--)
                        if(brackets[i].Grid.Name!=null) Brackets(brackets[i],i==0);
                    Sight(frame.Ammo,view.Project(frame.Request)/scale,dt,thermalFill);
                }
                else
                {
                    tracker.Reset();
                    Label(frame.Ammo.Warning ?? "BORE OFF SCREEN",width/2,height/2+92,Hot,1.1f);
                }
                Ammo(frame.Ammo);
                Span<char> text=stackalloc char[96];
                text.TryWrite($"T100    YAW {frame.Yaw:F1}°    EL {frame.Elevation:F1}°    {frame.Zoom:F1}×    RANGE {frame.Range:F1}{(frame.Range.HasValue ? " m" : "—")}",out int length);
                Label(text[..length],width/2,62,White,1);
            }
            finally { batch=null!; font=default!; }
        }

        private void Line(float x,float y,float u,float v,Color color,float thickness=1.5f) =>
            batch.DrawLine(new V(x*scale,y*scale),new V(u*scale,v*scale),color,Math.Max(1,scale*thickness));

        private void Label(ReadOnlySpan<char> text,float x,float y,Color color,float size=1,float anchor=.5f)
        {
            float factor=letter*size;
            V measure=font.MeasureString(text)*factor;
            float left=Math.Clamp(x*scale-measure.X*anchor,20*scale,Math.Max(20*scale,(width-20)*scale-measure.X));
            var pos=new V(left,Math.Clamp(y*scale,32*scale,(height-32)*scale)-measure.Y*.5f);
            batch.DrawSubstring(font,pos+new V(scale,scale),Ink,text,factor,false);
            batch.DrawSubstring(font,pos,color,text,factor,false);
        }

        private void Arc(float radius,float start,float end,Color color,float thickness,int steps)
        {
            var a=MathF.SinCos(start);
            for(int i=1;i<=steps;i++)
            {
                var b=MathF.SinCos(start+(end-start)*i/steps);
                Line(pip.X+radius*a.Cos,pip.Y+radius*a.Sin,pip.X+radius*b.Cos,pip.Y+radius*b.Sin,color,thickness);
                a=b;
            }
        }

        private void Sight(in AmmoReading ammo,N request,float dt,float thermalFill)
        {
            radius=Instruments.Ease(radius,ammo.Aim,dt,reduced);
            float r=(float)radius;
            var ring=ammo.Aim.Traced ? Mint : White;
            float tick=r+Instruments.TickKick(ammo.Committed,ammo.Time,entered,reduced);
            for(int i=0;i<4;i++)
            {
                float a=i*MathF.PI/2;
                Arc(r,a+.24f,a+1.33f,Ink,4,12);
                Arc(r,a+.24f,a+1.33f,ring,2,12);
                var (y,x)=MathF.SinCos(a);
                Line(pip.X+x*(tick-5),pip.Y+y*(tick-5),pip.X+x*(tick+6),pip.Y+y*(tick+6),ring,2);
            }
            Line(pip.X-2,pip.Y,pip.X+2,pip.Y,Ink,5);
            Line(pip.X-1,pip.Y,pip.X+1,pip.Y,White,2);
            if(N.Distance(request,pip)>12 && request.X>8 && request.X<width-8 && request.Y>8 && request.Y<height-8)
            {
                var c=new Color(112,218,255,145);
                for(int i=0;i<4;i++)
                {
                    var (y,x)=MathF.SinCos(i*MathF.PI/2);
                    Line(request.X+5*x,request.Y+5*y,request.X-5*y,request.Y+5*x,c);
                }
            }
            Meter(-1,"HEAT",ammo.Heat,ammo.Overheated || ammo.Heat.Fill>=.85 ? Hot : Amber,ammo.Valid);
            Meter(1,"RECOIL",ammo.Recoil,Cyan,ammo.Valid);
            float top=pip.Y<138 ? pip.Y+122 : pip.Y-92;
            float bottom=pip.Y>height-138 ? pip.Y-122 : pip.Y+92;
            if(ammo.Aim.Traced)
            {
                Label("TRACER −30%",pip.X,top,Mint);
                Line(pip.X-44,top+12,pip.X+44,top+12,Track,2);
                if(ammo.Aim.Remaining>0) Line(pip.X-44,top+12,pip.X-44+88*(float)(ammo.Aim.Remaining/Accuracy.TracerSeconds),top+12,Mint,2);
            }
            if(ammo.Overheated)
            {
                ThermalAlarm(ammo,bottom,thermalFill);
                if(ammo.Warning!=null && ammo.Warning!="OVERHEATED")
                    Label(ammo.Warning,pip.X,bottom+(bottom>pip.Y ? 31 : -28),Amber,.9f);
            }
            else if(ammo.Warning!=null) Label(ammo.Warning,pip.X,bottom,Hot,1.1f);
            else if(Instruments.Penalty(ammo.Aim)>=.0005)
            {
                Span<char> text=stackalloc char[32];
                text.TryWrite($"HEAT +{100*Instruments.Penalty(ammo.Aim):F1}%",out int length);
                Label(text[..length],pip.X,bottom,Amber);
            }
        }

        private void ThermalAlarm(in AmmoReading ammo,float y,float remaining)
        {
            float x=pip.X;
            float pulse=reduced ? 0 : 3*(1+MathF.Sin((float)(ammo.Time*Math.Tau)));
            Line(x-89,y,x+89,y,Ink,24);
            Label("OVERHEATED",x,y,Hot,1.1f);
            for(int side=-1;side<=1;side+=2)
            for(int i=0;i<3;i++)
            {
                float u=x+side*(64+8*i+pulse);
                Line(u,y-7,u-5*side,y+7,i==0 ? Amber : Hot,3);
            }
            Line(x-88,y+14,x+88,y+14,Ink,5);
            Line(x-88*remaining,y+14,x+88*remaining,y+14,Hot,3);
        }

        private void Meter(int side,string title,Gauge value,Color color,bool valid)
        {
            const float half=97*MathF.PI/360;
            float start=(side<0 ? MathF.PI : 0)+half*side;
            float step=-side*2*half/24;
            Arc(83,start,start+24*step,Ink,11,32);
            for(int i=0;i<24;i++)
            {
                float a=start+step*i;
                Arc(83,a,a+step*.8f,Track,7,1);
                float amount=Math.Clamp((float)value.Fill*24-i,0,1);
                if(amount>0) Arc(83,a,a+step*.8f*amount,color,7,1);
            }
            float x=pip.X+side*130,y=pip.Y;
            if(x<56 || x>width-56) { x=pip.X-side*46; y+=pip.Y>height/2 ? -160 : 160; }
            Label(title,x,y-10,color,.9f);
            Span<char> pct=stackalloc char[18];
            pct.TryWrite($"{value.Fill*100:F0}%",out int n);
            Label(!valid || !value.Known ? "—" : value.Overflow ? "OVER" : value.Capacity==0 ? "0 CAP" : pct[..n],
                x,y+10,value.Overflow ? Hot : White,1.08f);
        }
    }
}

using MSW.Turrets;
using Color=Keen.VRage.Library.Mathematics.ColorSRGB;

namespace ModularShipWeapons.Game;

internal static partial class GunnerHud
{
    internal sealed partial class GunnerDisplay
    {
        private void Brackets(in Bracket entry,bool focus)
        {
            float pad=5+14*(1-entry.Fade);
            float l=Math.Max(34,entry.Box.Left/scale-pad),t=Math.Max(40,entry.Box.Top/scale-pad);
            float r=Math.Min(width-34,entry.Box.Right/scale+pad),b=Math.Min(height-40,entry.Box.Bottom/scale+pad);
            if(l>=r || t>=b) return;
            var c=new Color(178,223,239,(int)((focus ? 210 : 122)*entry.Fade));
            float d=Math.Min(18,Math.Min(r-l,b-t)*.32f);
            for(int i=0;i<4;i++)
            {
                float x=(i&1)==0 ? l : r,y=(i&2)==0 ? t : b;
                if(Math.Abs(x-pip.X)<176 && Math.Abs(y-pip.Y)<112 || x>PanelLeft-20 && y<panelBottom+20) continue;
                Line(x,y,x+(x==l ? d : -d),y,c);
                Line(x,y,x,y+(y==t ? d : -d),c);
            }
            if(!focus || entry.Leaving) return;
            if(entry.Scan<1)
            {
                float y=t+(b-t)*entry.Scan;
                float end=y<panelBottom+8 ? Math.Min(r,PanelLeft-8) : r;
                if(Math.Abs(y-pip.Y)>110 && end>l) Line(l,y,end,y,c,1);
            }
            float mid=(l+r)*.5f, label=t>108 ? t-16 : b+16;
            if(Math.Abs(mid-pip.X)<276 && Math.Abs(label-pip.Y)<120) label=pip.Y-144;
            if(mid>PanelLeft-144 && label<panelBottom+20) label=panelBottom+20;
            Span<char> text=stackalloc char[64];
            text.TryWrite($"{entry.Grid.Name}   {entry.Grid.Range:F0} m",out var n);
            Label(text[..n],mid,label,c,.98f);
        }
    }
}

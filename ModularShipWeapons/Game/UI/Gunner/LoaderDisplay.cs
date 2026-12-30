using MSW.Turrets;
using Color=Keen.VRage.Library.Mathematics.ColorSRGB;

namespace ModularShipWeapons.Game;

internal static partial class GunnerHud
{
    internal sealed partial class GunnerDisplay
    {
        private static string Kind(RoundKind? kind)=>kind switch
        {
            RoundKind.AP=>"AP",RoundKind.HE=>"HE",RoundKind.Tracer=>"TR",_=>"—"
        };
        private static string Activity(LoaderAction action)=>action switch
        {
            LoaderAction.Feeding=>"FEEDING",LoaderAction.Refilling=>"REFILLING",LoaderAction.Ready=>"READY",
            LoaderAction.Mixed=>"MIXED",LoaderAction.Empty=>"EMPTY",LoaderAction.NoSupply=>"NO SUPPLY",_=>"DISABLED"
        };

        private const float PanelTop=50,PanelWidth=382,RowPitch=22;
        private float PanelLeft=>width-PanelWidth-44;
        private float panelBottom;
        private long layout;
        private readonly LoadSweep[] sweeps=new LoadSweep[LoaderBank.Limit];
        private static float PanelHeight(int rows)=>72+RowPitch*rows;
        private static readonly Color Glass=new(5,17,24,105),Ivory=new(247,243,220,255),
            Steel=new(181,204,209,255),Rail=new(93,120,126,255),Brass=new(245,186,96,255),
            Lamp=new(131,250,196,255),Ice=new(108,219,247,255),Case=new(17,32,39,255);

        private void Ammo(in AmmoReading sample)
        {
            float x=PanelLeft,y=PanelTop,right=x+PanelWidth;
            var bank=sample.Bank;
            float h=PanelHeight(bank.RowCount);
            Line(x,y+h*.5f,right,y+h*.5f,Glass,h);
            Line(x,y,right,y,Rail,1);
            Line(x,y,x+46,y,Brass,3);
            Line(x,panelBottom,right,panelBottom,Rail,1);
            if(!sample.Valid) { Label("BANK  —",x+18,y+32,Steel,1,0); return; }

            Span<char> text=stackalloc char[64];
            text.TryWrite($"{bank.Shots}",out var n);
            Label(text[..n],x+12,y+21,Ivory,1.6f,0);
            float end=x+12+font.MeasureString(text[..n]).X*letter*1.6f/scale;
            text.TryWrite($"/ {bank.Maximum}",out n);
            Label(text[..n],end+8,y+24,Steel,.97f,0);
            if(sample.ReloadHold>0 && sample.Warning!="DISABLED")
            {
                text.TryWrite($"RELOAD IN {Math.Ceiling(sample.ReloadHold*10)/10:F1} s",out n);
                Label(text[..n],right-12,y+22,Brass,.81f,1);
                Line(right-132,y+34,right-12,y+34,Rail,2);
                Line(right-132,y+34,right-132+120*(float)(sample.ReloadHold/FiringCycle.ReloadDelay),y+34,Brass,2);
            }
            else Label(sample.Warning=="DISABLED" ? "DISABLED" : Activity(bank.State),right-12,y+22,
                bank.State==LoaderAction.Feeding ? Lamp : Ice,.9f,1);
            text.TryWrite($"{sample.Gauge} mm    {(sample.Mode==FireMode.Burst ? "BURST" : "SUSTAINED")}    NEXT  {Kind(sample.Next)}",out n);
            Label(text[..n],x+12,y+46,Ice,.81f,0);
            text.TryWrite($"{bank.Count} {(bank.Count==1 ? "LOADER" : "LOADERS")}",out n);
            Label(text[..n],right-12,y+46,Steel,.79f,1);
            Line(x+12,y+60,right-12,y+60,Rail,1);

            for(int i=0;i<bank.RowCount;i++)
            {
                var row=bank[i];
                float v=y+75+i*RowPitch;
                double age=sample.Time-row.Fired;
                bool pulse=!reduced && row.Shot>0 && row.Fired>entered && age is >=0 and <.22;
                bool loading=row.Action==LoaderAction.Refilling;
                var color=pulse ? Lamp : loading ? Ice : Steel;
                string type=Kind(row.Kind);
                if(row.Count>1) text.TryWrite($"{row.Count}× {type}",out n);
                else text.TryWrite($"L{row.Id:00}  {type}",out n);
                Label(text[..n],x+12,v,color,.8f,0);
                Magazine(x+93,v,MagazineStrip.For(sample.Gauge,row),pulse || loading ? color : Ivory);
                text.TryWrite($"{row.Shots}",out n);
                Label(text[..n],x+284,v,Ivory,.82f,1);
                string state=row.Action==LoaderAction.Ready && row.Starved ? "READY !" : Activity(row.Action);
                Label(state,right-12,v,color,.76f,1);
                if(pulse)
                {
                    float u=x+231+14*(float)(age/.22);
                    Line(u-5,v,u,v,Lamp,4);
                    Line(u,v-3,u+3,v,Lamp,2);
                    Line(u,v+3,u+3,v,Lamp,2);
                }
                var (phase,latched)=sweeps[i].Sample(row,sample.Gauge,sample.Time,reduced);
                if(phase>=0) LoadArrow(x+89,v,phase);
                if(latched) Line(x+89,v-8,x+89,v+8,Lamp,3);
            }
            for(int i=bank.RowCount;i<sweeps.Length;i++) sweeps[i]=default;
        }

        private void LoadArrow(float gate,float y,float phase)
        {
            // Linear movement remains visible at both ends of a slow load.
            float head=gate-16+16*phase;
            Line(gate-26,y+6,gate-1,y+6,Rail,1);
            Line(gate-26,y+6,head-1,y+6,Ice,1.6f);
            for(int i=2;i>=0;i--)
            {
                float x=head-i*4;
                var color=i==0 ? Ice : i==1 ? Ivory : Steel;
                float size=4-i*.7f;
                Line(x-2.5f,y-size,x,y,color,1.7f);
                Line(x-2.5f,y+size,x,y,color,1.7f);
            }
        }

        private void Magazine(float x,float y,MagazineStrip strip,Color color)
        {
            const float length=131;
            float right=x+length,pitch=length/strip.Slots;
            float follower=right-strip.Fill*length;
            float half=strip.Height*.44f;
            Line(x-4,y-8.5f,right+2,y-8.5f,Rail,1);
            Line(x-4,y+8.5f,right+2,y+8.5f,Rail,1);
            Line(x-4,y-8.5f,x-4,y+8.5f,Steel,2);
            // The stack feeds to the right. As it empties the spring expands
            // from the fixed backplate to the sliding brass follower.
            float span=follower-x;
            if(span>5)
            {
                const int bends=12;
                float amplitude=Math.Min(4,span/7);
                float previous=y;
                for(int j=1;j<=bends;j++)
                {
                    float next=j==bends ? y : y+((j&1)==1 ? amplitude : -amplitude);
                    Line(x+span*(j-1)/bends,previous,x+span*j/bends,next,Steel,1.3f);
                    previous=next;
                }
            }
            Line(follower-1,y-8,follower-1,y+8,Brass,2.4f);
            for(int j=0;j<strip.Slots;j++)
            {
                float amount=strip.Cartridge(j);
                if(amount<=0) break;
                float thick=(pitch-1.25f)*amount;
                float center=right-pitch*j-pitch*amount*.5f;
                Line(center,y+half,center,y-half+3,Case,thick+1);
                Line(center,y+half,center,y-half+3,color,thick);
                Line(center,y-half+3,center,y-half,Brass,thick*.55f);
            }
        }
    }
}

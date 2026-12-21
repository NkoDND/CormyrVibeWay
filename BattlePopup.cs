using System;
using System.Collections.Generic;
using System.Drawing;

namespace NwnParty
{
    internal sealed partial class AtlasView
    {
        // A single site can also have a Gate label, a portrait and a party
        // point. Only the crossed swords open the kill list.
        readonly Dictionary<Site,RectangleF> swordBoxes=new Dictionary<Site,RectangleF>();
        Site swordHover;
        Point swordPointer;
        RectangleF battlePopup;
        int battleFirst,battleEnd;

        bool HoverBattle(Site site,Point point)
        {
            RectangleF box;
            if (site==null || !swordBoxes.TryGetValue(site,out box) || !box.Contains(point)) site=null;
            swordPointer=point;
            if (swordHover==site) return false;
            swordHover=site;
            battleFirst=battleEnd=0;
            battlePopup=RectangleF.Empty;
            return true;
        }

        bool ScrollBattle(Point p,int delta)
        {
            List<PvpKill> kills;
            RectangleF box;
            if (swordHover==null || battlePopup.IsEmpty ||
                !swordBoxes.TryGetValue(swordHover,out box) || !box.Contains(p) ||
                !Events.Battles.TryGetValue(swordHover,out kills) ||
                (battleFirst==0 && battleEnd>=kills.Count)) return false;
            if (delta<0 && battleEnd<kills.Count) battleFirst++;
            if (delta>0 && battleFirst>0) battleFirst--;
            return true;
        }

        // Keep the pointer on the sword and leave the rest of the HUD usable.
        static RectangleF PopupSpace(Rectangle canvas,RectangleF icon,float width)
        {
            const float gap=7;
            var bounds=RectangleF.Inflate(canvas,-6,-6);
            float cx=icon.Left+icon.Width/2;
            if (bounds.Right-icon.Right>=width+gap || icon.Left-bounds.Left>=width+gap)
            {
                float side=cx<bounds.Left+bounds.Width/2 ? icon.Right+gap : icon.Left-gap-width;
                return new RectangleF(side,bounds.Top,width,bounds.Height);
            }
            float x=Math.Max(bounds.Left,Math.Min(bounds.Right-width,cx-width/2));
            if (icon.Top-bounds.Top>bounds.Bottom-icon.Bottom)
                return new RectangleF(x,bounds.Top,width,icon.Top-gap-bounds.Top);
            return new RectangleF(x,icon.Bottom+gap,width,bounds.Bottom-icon.Bottom-gap);
        }

        void DrawBattlePopup(Graphics g)
        {
            RectangleF icon;
            List<PvpKill> kills;
            if (swordHover==null) return;
            if (LegendOpen || ChoosingFaction || !swordBoxes.TryGetValue(swordHover,out icon) ||
                !icon.Contains(swordPointer) || !Events.Battles.TryGetValue(swordHover,out kills) || kills.Count==0)
            {
                HoverBattle(null,Point.Empty);
                return;
            }

            const float top=50,footer=22,padding=6;
            const int column=139;
            const float width=column*2+105;
            var space=PopupSpace(Canvas,icon,width);
            using(var font=new Font("Segoe UI",11.5f,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter})
            using(var win=new SolidBrush(C(0xa6f6e3)))
            using(var loss=new SolidBrush(C(0xffbeb1)))
            using(var stripe=new SolidBrush(C(0x182b3d)))
            using(var arrow=new Pen(Muted,1.35f))
            {
                var heights=new float[kills.Count];
                float total=top+padding;
                for(int i=0;i<kills.Count;i++)
                {
                    float a=g.MeasureString(kills[i].Killer,font,column,fmt).Height;
                    float b=g.MeasureString(kills[i].Victim,font,column,fmt).Height;
                    heights[i]=Math.Max(25,(float)Math.Ceiling(Math.Max(a,b))+8);
                    total+=heights[i];
                }
                bool more=total>space.Height;
                battleFirst=more?Math.Min(battleFirst,kills.Count-1):0;
                float height=top+padding+(more?footer:0);
                battleEnd=battleFirst;
                while(battleEnd<kills.Count)
                {
                    float h=Math.Min(heights[battleEnd],space.Height-top-padding-(more?footer:0));
                    if (height+h>space.Height) break;
                    heights[battleEnd++]=h;
                    height+=h;
                }
                float y=Math.Max(space.Top,Math.Min(space.Bottom-height,icon.Top+(icon.Height-height)/2));
                float x=space.Left;
                battlePopup=new RectangleF(x,y,width,height);
                Panel(g,RectangleF.Inflate(battlePopup,2,2),Color.FromArgb(170,Ink),Ink,9,1);
                Panel(g,battlePopup,C(0x101e2d),C(0x86524b),7,1.2f);
                Label(g,"PvP",new RectangleF(x+12,y+2,29,25),12,BattleRim,true);
                string name=swordHover.DisplayName;
                Label(g,name,new RectangleF(x+45,y+2,width-57,25),12,Text,true);
                float left=x+11, right=left+column+25, timer=right+column+4;
                Label(g,Ui.T("Кто убил","Killer"),new RectangleF(left,y+28,column,19),10.5f,Muted);
                Label(g,Ui.T("Кого","Victim"),new RectangleF(right,y+28,column,19),10.5f,Muted);
                Label(g,Ui.T("Осталось","Time left"),new RectangleF(timer,y+28,54,19),10.5f,Muted,false,StringAlignment.Far);
                var now=DateTime.UtcNow;
                float rowY=y+top;
                for(int i=battleFirst;i<battleEnd;i++)
                {
                    var item=kills[i];
                    float h=heights[i],mid=rowY+h/2;
                    if ((i-battleFirst)%2==0) g.FillRectangle(stripe,x+4,rowY,width-8,h);
                    g.DrawString(item.Killer,font,win,new RectangleF(left,rowY,column,h),fmt);
                    g.DrawString(item.Victim,font,loss,new RectangleF(right,rowY,column,h),fmt);
                    g.DrawLine(arrow,right-21,mid,right-10,mid);
                    g.DrawLines(arrow,new[]{new PointF(right-14,mid-4),new PointF(right-10,mid),new PointF(right-14,mid+4)});
                    Label(g,item.Remaining(now),new RectangleF(timer,rowY,54,h),11,Text,false,StringAlignment.Far);
                    rowY+=h;
                }
                if (more)
                {
                    Label(g,Ui.T("Колесо над мечами — прокрутка","Scroll over the swords"),new RectangleF(left,rowY+2,width-130,footer),10.5f,Muted);
                    string pages=(battleFirst+1)+"–"+battleEnd+" / "+kills.Count;
                    Label(g,pages,new RectangleF(x+width-115,rowY+2,104,footer),10.5f,Mint,true,StringAlignment.Far);
                }
            }
        }
    }
}

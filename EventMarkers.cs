using System;
using System.Collections.Generic;
using System.Drawing;

namespace NwnParty
{
    internal sealed partial class AtlasView
    {
        readonly Dictionary<Site,string> eventHints=new Dictionary<Site,string>();
        readonly HashSet<Site> eventSites=new HashSet<Site>();
        readonly List<KeyValuePair<RectangleF,Site>> eventHits=new List<KeyValuePair<RectangleF,Site>>();
        static readonly Color Signal=C(0x43f4eb),FriendSignal=C(0xff333d);
        readonly List<KeyValuePair<PointF,bool>> dots=new List<KeyValuePair<PointF,bool>>();
        internal int DotCount { get {return dots.Count;} }
        internal bool HasVisibleCountdown
        {
            get {return hover!=null && Events.Battles.ContainsKey(hover) && swordBoxes.ContainsKey(hover);}
        }

        void BeginEvents()
        {
            eventHints.Clear(); eventSites.Clear(); eventHits.Clear();
            dots.Clear();
            swordBoxes.Clear();
            foreach(var point in Events.Points.Values) eventSites.Add(point.Place);
            eventSites.UnionWith(Events.Battles.Keys);
        }
        internal bool IsEventTarget(Point p)
        {
            if (Canvas.Contains(p))
                foreach(var hit in eventHits) if (hit.Key.Contains(p)) return true;
            return false;
        }

        static void Pulse(Graphics g,PointF p,bool mine,DateTime now)
        {
            Color tint=mine?Signal:FriendSignal;
            double phase=(now.Ticks%15000000L)/15000000.0;
            float radius=5.5f+2.6f*(float)phase;
            using(var pen=new Pen(Color.FromArgb((int)(220*(1-phase)),tint),1.7f))
            using(var glow=new SolidBrush(Color.FromArgb(52,tint)))
            using(var ink=new SolidBrush(Ink))
            using(var dot=new SolidBrush(tint))
            {
                g.FillEllipse(glow,p.X-radius,p.Y-radius,2*radius,2*radius);
                g.DrawEllipse(pen,p.X-radius,p.Y-radius,2*radius,2*radius);
                g.FillEllipse(ink,p.X-6,p.Y-6,12,12);
                g.FillEllipse(dot,p.X-4.8f,p.Y-4.8f,9.6f,9.6f);
                g.FillEllipse(Brushes.White,p.X-1.6f,p.Y-1.6f,3.2f,3.2f);
            }
        }

        // Use the same pixel boundary in full and partial paints, even at
        // fractional UI scales. No fringe from an older pulse stays behind.
        static Rectangle DotFrame(PointF p,float scale)
        {
            return Rectangle.FromLTRB((int)Math.Round((p.X-9)*scale),(int)Math.Round((p.Y-9)*scale),
                (int)Math.Round((p.X+9)*scale),(int)Math.Round((p.Y+9)*scale));
        }
        internal Rectangle DotBounds(int index,float scale)
        {
            var p=dots[index].Key;
            var r=new RectangleF(p.X-9,p.Y-9,18,18);
            if (!battlePopup.IsEmpty && RectangleF.Inflate(battlePopup,3,3).IntersectsWith(r)) return Rectangle.Empty;
            if (LegendOpen || ChoosingFaction)
            {
                var panel=LegendOpen?LegendBox:FactionPanel;
                panel.Offset(ExtraWidth,0);
                panel.Inflate(2,LegendOpen?6:2);
                if (r.IntersectsWith(panel)) return Rectangle.Empty;
            }
            return DotFrame(p,scale);
        }

        internal void PaintDot(Graphics g,float scale,int index,Rectangle rect)
        {
            var dot=dots[index];
            var state=g.Save();
            g.SetClip(rect,System.Drawing.Drawing2D.CombineMode.Intersect);
            using(var bg=new SolidBrush(Ink)) g.FillRectangle(bg,rect);
            g.ScaleTransform(scale,scale);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Pulse(g,dot.Key,dot.Value,DateTime.UtcNow);
            g.Restore(state);
        }

        const float PointTextSize=10.5f;
        const int PointNameWidth=176;

        // Keep our dot independent of the party's name list, even when
        // several people mark the same location.
        sealed class PointLabel
        {
            internal Site Place;
            internal bool Mine;
            internal RectangleF Tile,Box;
            internal readonly List<string> Names=new List<string>();
            internal readonly List<float> Heights=new List<float>();
            internal float Width,Height;
        }

        RectangleF EventBox(RectangleF tile,float w,float h,List<RectangleF> taken)
        {
            float x=tile.Left+tile.Width/2, y=tile.Top+tile.Height/2;
            var options=new List<PointF>();
            // Leave room inside the tile for its own location name.
            if (tile.Height>=h+26 && tile.Width>=w+6)
            {
                options.Add(new PointF(x-w/2,tile.Top+3));
                options.Add(new PointF(x-w/2,tile.Bottom-h-3));
            }
            for(int i=0;i<6;i++)
            {
                float d=5+23*i;
                options.Add(new PointF(x-w/2,tile.Top-h-d));
                options.Add(new PointF(x-w/2,tile.Bottom+d));
                options.Add(new PointF(tile.Right+d,y-h/2));
                options.Add(new PointF(tile.Left-w-d,y-h/2));
                foreach(float side in new[]{tile.Right+d,tile.Left-w-d})
                {
                    options.Add(new PointF(side,tile.Top-h-d));
                    options.Add(new PointF(side,tile.Bottom+d));
                }
            }
            foreach(var pos in options)
            {
                var box=new RectangleF(Math.Max(3,Math.Min(Width-3-w,pos.X)),
                    Math.Max(Header+3,Math.Min(Canvas.Bottom-3-h,pos.Y)),w,h);
                if (box.IntersectsWith(tile) && !tile.Contains(box)) continue;
                var pad=RectangleF.Inflate(box,2,2);
                if (!taken.Exists(b=>b.IntersectsWith(pad))) return box;
            }
            // Dense group at an edge of the overview.
            return CurrentCallout(new PointF(x,y),new SizeF(w,h),taken);
        }

        void DrawEventLink(Graphics g,RectangleF tile,RectangleF box,Color color,List<RectangleF> occupied)
        {
            if (tile.Contains(box)) return;
            var end=new PointF(Math.Max(box.Left+6,Math.Min(box.Right-6,tile.Left+tile.Width/2)),
                Math.Max(box.Top+5,Math.Min(box.Bottom-5,tile.Top+tile.Height/2)));
            var edge=new PointF(Math.Max(tile.Left,Math.Min(tile.Right,end.X)),
                Math.Max(tile.Top,Math.Min(tile.Bottom,end.Y)));
            var state=g.Save();
            foreach(var r in occupied)
                if (!r.IsEmpty) g.ExcludeClip(Rectangle.Ceiling(r));
            using(var back=new Pen(Ink,3.8f))
            using(var pen=new Pen(color,1.4f))
            using(var fill=new SolidBrush(color))
            {
                g.DrawLine(back,edge,end);
                g.DrawLine(pen,edge,end);
                g.FillEllipse(fill,edge.X-2,edge.Y-2,4,4);
            }
            g.Restore(state);
        }

        void DrawPointDot(Graphics g,PointF center,bool mine,DateTime now,float scale)
        {
            dots.Add(new KeyValuePair<PointF,bool>(center,mine));
            var frame=DotFrame(center,scale);
            var state=g.Save();
            g.SetClip(new RectangleF(frame.X/scale,frame.Y/scale,frame.Width/scale,frame.Height/scale),
                System.Drawing.Drawing2D.CombineMode.Intersect);
            Pulse(g,center,mine,now);
            g.Restore(state);
        }

        void DrawPointLabel(Graphics g,PointLabel label,Font font,StringFormat format,DateTime now,float scale)
        {
            var box=label.Box;
            var rim=label.Mine?Signal:label.Names.Count>1?Muted:FriendSignal;
            Panel(g,box,Ink,hover==label.Place?Text:Color.FromArgb(181,rim),6,1);
            if (label.Mine)
                DrawPointDot(g,new PointF(box.Left+box.Width/2,box.Top+box.Height/2),true,now,scale);
            float top=box.Top;
            for(int i=0;i<label.Names.Count;i++)
            {
                float height=label.Heights[i];
                DrawPointDot(g,new PointF(box.Left+11,top+height/2),false,now,scale);
                using(var brush=new SolidBrush(C(0xffe6e5)))
                    g.DrawString(label.Names[i],font,brush,new RectangleF(box.Left+21,top,box.Width-25,height),format);
                top+=height;
            }
            var hit=new KeyValuePair<RectangleF,Site>(box,label.Place);
            hits.Add(hit);
            eventHits.Add(hit);
        }

        void DrawEvents(Graphics g,List<RectangleF> taken,float scale)
        {
            if (eventSites.Count==0) return;
            var now=DateTime.UtcNow;
            var labels=new List<PointLabel>();
            using(var font=new Font("Segoe UI",PointTextSize,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var format=new StringFormat{LineAlignment=StringAlignment.Center})
            {
                foreach(var place in eventSites)
                {
                    var tile=RectangleF.Intersect(Box(place),Canvas);
                    if (tile.Width<2 || tile.Height<2) continue;
                    var names=new List<string>();
                    PointLabel label=null;
                    foreach(var mark in Events.Points.Values)
                    {
                        if (mark.Place!=place) continue;
                        if (String.Equals(mark.Sender,Events.Me,StringComparison.OrdinalIgnoreCase))
                        {
                            labels.Add(new PointLabel{Place=place,Tile=tile,Mine=true,Width=22,Height=22});
                            eventHints[place]=Ui.T("Ваша точка","Your point");
                            continue;
                        }
                        names.Add(mark.Sender);
                        var size=g.MeasureString(mark.Sender,font,PointNameWidth,format);
                        float h=Math.Max(22,(float)Math.Ceiling(size.Height)+5);
                        if (label==null || label.Height+h>MapHeight/3)
                        {
                            label=new PointLabel{Place=place,Tile=tile};
                            labels.Add(label);
                        }
                        label.Names.Add(mark.Sender);
                        label.Heights.Add(h);
                        label.Width=Math.Max(label.Width,(float)Math.Ceiling(size.Width)+28);
                        label.Height+=h;
                    }
                    if (names.Count!=0) eventHints[place]=Ui.T("Точка  ·  ","Point  ·  ")+String.Join(", ",names);
                }
                foreach(var battle in Events.Battles) DrawBattle(g,battle.Key,battle.Value,now,taken);
                foreach(var label in labels)
                {
                    var avoid=new List<RectangleF>(taken);
                    foreach(var other in labels)
                        if (other.Place!=label.Place) avoid.Add(other.Tile);
                    label.Box=EventBox(label.Tile,label.Width,label.Height,avoid);
                    DrawEventLink(g,label.Tile,label.Box,label.Mine?Signal:FriendSignal,taken);
                    taken.Add(label.Box);
                }
                foreach(var label in labels) DrawPointLabel(g,label,font,format,now,scale);
            }
        }
    }
}

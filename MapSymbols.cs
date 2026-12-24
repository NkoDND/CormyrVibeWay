using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NwnParty
{
    internal sealed partial class AtlasView
    {
        internal Layer Symbols=Layer.Rift|Layer.Obelisk|Layer.Mini;

        // The destination flag occupies the upper right. Reserve the opposite
        // corner after party pins and step numbers, but before text and callouts.
        readonly Dictionary<Site,RectangleF> cornerBoxes=new Dictionary<Site,RectangleF>();
        RectangleF SymbolBox(RectangleF tile,List<RectangleF> taken,float scale,Layer kind)
        {
            var area=RectangleF.Intersect(tile,Canvas);
            if (area.Width<5 || area.Height<Math.Min(5,tile.Height*.8f)) return RectangleF.Empty;
            float pad=Math.Min(5,Math.Max(1,Zoom*3));
            float h=Math.Min(28,Math.Min(8+12*Zoom,area.Height-2*pad));
            // Leave room for a second line beside a square badge on narrow tiles.
            if (Zoom<.66f && tile.Width<50 && SymbolAspect(kind)==1f)
                h=Math.Min(h,Math.Max(11,tile.Height*.44f));
            // In the smallest overview some rows are only five logical pixels
            // high. Shrink the glyph before displacing it to the next row.
            h=Math.Max(Math.Min(Math.Max(8,8/scale),Math.Max(6,area.Height)),h);
            float w=h*SymbolAspect(kind);
            if (w>area.Width) { h*=area.Width/w; w=area.Width; }
            w=Math.Max(3/scale,w);
            float left=area.Left+pad,top=Math.Min(area.Top+pad,area.Bottom-h);
            float right=area.Right-w-pad;
            float cx=area.Left+area.Width/2,cy=area.Top+area.Height/2;
            // At overview zoom the central badge can fill the entire tile.
            // Let the symbol straddle the corner before moving above the badge.
            for(int i=0;i<12;i++)
            {
                bool west=(i&1)==0;
                float x=west?left:right,y=top;
                switch(i/2)
                {
                    case 1: x+=west?-w*.65f:w*.65f; y-=h*.35f; break;
                    case 2: y=top-h-1; break;
                    case 3: y=cy-16-h; break;
                    case 4: x=west?cx-13-w:cx+13; break;
                    case 5: x=west?cx-13-w:cx+13; y=cy-13; break;
                }
                x=Math.Max(1,Math.Min(Width-1-w,x));
                y=Math.Max(Header+1,Math.Min(Canvas.Bottom-1-h,y));
                var box=new RectangleF((float)Math.Round(x*scale)/scale,(float)Math.Round(y*scale)/scale,
                    (float)Math.Round(w*scale)/scale,(float)Math.Round(h*scale)/scale);
                var padded=RectangleF.Inflate(box,1,1);
                bool free=true;
                foreach(var obstacle in taken)
                    if (padded.IntersectsWith(obstacle)) {free=false; break;}
                if (free) return box;
            }
            return RectangleF.Empty;
        }

        // SymbolBox already snaps to device pixels. Reuse the same small
        // transparent glyph for every site of that type and pixel size.
        readonly Dictionary<int,Bitmap> glyphs=new Dictionary<int,Bitmap>();
        readonly Queue<int> glyphOrder=new Queue<int>(64);
        void ClearGlyphs()
        {
            foreach(var icon in glyphs.Values) icon.Dispose();
            glyphs.Clear();
            glyphOrder.Clear();
        }

        void DrawGlyph(Graphics g,Site site,RectangleF box,float scale)
        {
            int x=(int)Math.Round(box.X*scale),y=(int)Math.Round(box.Y*scale);
            int w=(int)Math.Round(box.Width*scale),h=(int)Math.Round(box.Height*scale);
            bool tiny=box.Height*scale<15,gold=GoldBoss(site);
            if (w>80 || h>80)
            {
                PaintSymbol(g,site.Layer,new Rectangle(x,y,w,h),tiny,gold);
                return;
            }
            int key=((int)site.Layer<<16)|(w<<8)|h|(gold?0x80:0)|(tiny?0x8000:0);
            Bitmap icon;
            if (!glyphs.TryGetValue(key,out icon))
            {
                if (glyphs.Count>=64)
                {
                    int oldest=glyphOrder.Dequeue();
                    glyphs[oldest].Dispose();
                    glyphs.Remove(oldest);
                }
                icon=new Bitmap(w+4,h+4,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                glyphs.Add(key,icon);
                glyphOrder.Enqueue(key);
                using(var canvas=Graphics.FromImage(icon))
                    PaintSymbol(canvas,site.Layer,new Rectangle(2,2,w,h),tiny,gold);
            }
            g.DrawImageUnscaled(icon,x-2,y-2);
        }

        void DrawCornerSymbols(Graphics g,Dictionary<Site,bool> symbols,List<RectangleF> taken,float scale,RectangleF dirty)
        {
            cornerBoxes.Clear();
            if (symbols.Count==0) return;
            var state=g.Save();
            g.ResetTransform();
            foreach(var site in symbols.Keys)
            {
                var tile=Box(site);
                var box=SymbolBox(tile,taken,scale,site.Layer);
                if (box.IsEmpty) continue;
                cornerBoxes[site]=box;
                taken.Add(box);
                if (!tile.Contains(box)) hits.Add(new KeyValuePair<RectangleF,Site>(box,site));
                if (box.IntersectsWith(dirty)) DrawGlyph(g,site,box,scale);
            }
            g.Restore(state);
        }

        internal static bool GoldBoss(Site site)
        {
            // The Satana arena is the current destination for Dispater in !boss.
            return site.Layer==Layer.Greater && (site.Name=="*_BossArea Chauntea" || site.Name=="*_BossArea Satana");
        }

        static float SymbolAspect(Layer kind) {return kind==Layer.Rift || kind==Layer.Obelisk || kind==Layer.Portal ? .6f:1f;}

        internal static void SymbolKey(Graphics g,Layer kind,float right,float cy,float height)
        {
            float w=height*SymbolAspect(kind);
            var box=new RectangleF(right-w,cy-height/2,w,height);
            PaintSymbol(g,kind,box,false,false);
            if (kind==Layer.Greater)
            {
                box.Offset(-w-1,0);
                PaintSymbol(g,kind,box,false,true);
            }
        }

        static void PaintSymbol(Graphics g,Layer kind,RectangleF box,bool tiny,bool gold)
        {
            var state=g.Save();
            g.TranslateTransform(box.Left,box.Top);
            int width=SymbolAspect(kind)<1?14:24;
            g.ScaleTransform(box.Width/width,box.Height/24);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if (kind==Layer.Rift)
            {
                // A bright rectangular threshold around a dark red opening.
                g.SmoothingMode=SmoothingMode.None;
                g.FillRectangle(Brushes.Black,0,0,14,24);
                using(var frame=new SolidBrush(C(0xff333c)))
                using(var opening=new SolidBrush(C(0x530818)))
                {
                    g.FillRectangle(frame,1,1,12,22);
                    g.FillRectangle(opening,3.8f,4,6.4f,16);
                }
                if (!tiny)
                {
                    using(var light=new LinearGradientBrush(new Point(0,4),new Point(0,20),C(0x640315),C(0xed1627)))
                        g.FillRectangle(light,4,4,6,16);
                    using(var rim=new Pen(C(0xffbc8e),1))
                        g.DrawRectangle(rim,3,3,8,18);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    using(var flame=new SolidBrush(C(0xff6360)))
                        g.FillPolygon(flame,new[]{new PointF(4,20),new PointF(7,11),new PointF(7,16),
                            new PointF(10,9),new PointF(9,20)});
                }
            }
            else if (kind==Layer.Obelisk)
            {
                // Tapered stone shaft, two faces, pyramidal tip and stepped foot.
                var outline=new[]{new Point(7,0),new Point(11,6),new Point(12,19),new Point(14,20),
                    new Point(14,24),new Point(0,24),new Point(0,20),new Point(2,19),new Point(3,6)};
                g.FillPolygon(Brushes.Black,outline);
                using(var stone=new SolidBrush(C(0xe3e6e9)))
                using(var shade=new SolidBrush(C(0x838993)))
                {
                    g.FillPolygon(stone,new[]{new Point(7,1),new Point(10,6),new Point(11,20),
                        new Point(3,20),new Point(4,6)});
                    g.FillPolygon(shade,new[]{new Point(7,1),new Point(10,6),new Point(11,20),new Point(7,20)});
                    if (!tiny)
                    {
                        g.FillPolygon(Brushes.White,new[]{new Point(7,1),new Point(7,8),new Point(4,6)});
                        g.FillPolygon(Brushes.Silver,new[]{new Point(7,1),new Point(10,6),new Point(7,8)});
                    }
                    g.FillRectangle(shade,1,20,12,3);
                    g.FillRectangle(stone,1,20,12,1);
                }
            }
            else if ((kind&Layer.Bosses)!=0) Monster(g,BossColor(kind,gold),tiny);
            else DrawLandmark(g,kind,tiny);
            g.Restore(state);
        }

        // Name colours in Cormyr's !boss output. The two gold bosses share
        // the Greater Boss filter with the two red ones.
        internal static Color BossColor(Layer kind,bool gold)
        {
            switch(kind)
            {
                case Layer.Mini: return C(0x3333fe);
                case Layer.Advanced: return C(0x01fe01);
                case Layer.Lesser: return C(0xfe01fe);
                default: return gold?C(0xe6cc80):C(0xfe0101);
            }
        }

        static readonly Point[] MonsterShape={
            new Point(1,1),new Point(7,6),new Point(12,4),new Point(17,6),new Point(23,1),
            new Point(22,9),new Point(20,12),new Point(21,17),new Point(16,19),
            new Point(14,23),new Point(10,23),new Point(8,19),new Point(3,17),new Point(4,12),new Point(2,9)};
        static void Monster(Graphics g,Color color,bool tiny)
        {
            using(var border=new Pen(Ink,2){LineJoin=LineJoin.Round})
            using(var face=new SolidBrush(color))
            using(var light=new SolidBrush(Color.FromArgb(110,Color.White)))
            using(var shadow=new SolidBrush(Color.FromArgb(105,Ink)))
            using(var dark=new SolidBrush(C(0x070b16)))
            {
                g.DrawPolygon(border,MonsterShape);
                g.FillPolygon(face,MonsterShape);
                if (!tiny)
                {
                    g.FillPolygon(light,new[]{new Point(1,1),new Point(7,6),new Point(5,9),new Point(2,7)});
                    g.FillPolygon(light,new[]{new Point(23,1),new Point(17,6),new Point(19,9),new Point(22,7)});
                    g.FillPolygon(light,new[]{new Point(6,7),new Point(12,4),new Point(18,7),new Point(12,6)});
                    g.FillPolygon(shadow,new[]{new Point(4,14),new Point(12,17),new Point(20,14),new Point(15,19),
                        new Point(14,22),new Point(10,22),new Point(9,19)});
                    g.FillPolygon(dark,new[]{new Point(4,9),new Point(12,12),new Point(20,9),new Point(18,15),
                        new Point(14,15),new Point(12,13),new Point(10,15),new Point(6,15)});
                    g.FillPolygon(dark,new[]{new Point(7,17),new Point(12,16),new Point(17,17),new Point(12,20)});
                    g.FillPolygon(Brushes.White,new[]{new Point(8,17),new Point(10,17),new Point(10,20)});
                    g.FillPolygon(Brushes.White,new[]{new Point(16,17),new Point(14,17),new Point(14,20)});
                }
                g.FillPolygon(Brushes.White,new[]{new Point(5,10),new Point(11,12),new Point(8,14),new Point(6,13)});
                g.FillPolygon(Brushes.White,new[]{new Point(19,10),new Point(13,12),new Point(16,14),new Point(18,13)});
            }
        }

        static void DrawLandmark(Graphics g,Layer kind,bool tiny)
        {
            Color tint=MapLegend.Entry(kind).Color;
            using(var fill=new SolidBrush(tint))
            using(var dark=new SolidBrush(Ink))
            using(var outline=new Pen(Ink,2){LineJoin=LineJoin.Round})
            using(var light=new SolidBrush(Color.FromArgb(100,Color.White)))
            {
                if ((kind&Layer.Outpost)!=0)
                {
                    var tower=new[]{new Point(2,2),new Point(6,2),new Point(6,6),new Point(10,6),
                        new Point(10,2),new Point(14,2),new Point(14,6),new Point(18,6),new Point(18,2),
                        new Point(22,2),new Point(22,10),new Point(19,12),new Point(20,22),new Point(4,22),
                        new Point(5,12),new Point(2,10)};
                    g.DrawPolygon(outline,tower);
                    g.FillPolygon(fill,tower);
                    if (!tiny) g.FillRectangle(light,3,8,18,2);
                    g.FillEllipse(dark,9,13,6,7);
                    g.FillRectangle(dark,9,16,6,6);
                }
                else if (kind==Layer.Temple)
                {
                    var roof=new[]{new Point(1,9),new Point(12,1),new Point(23,9)};
                    g.DrawPolygon(outline,roof);
                    g.FillPolygon(fill,roof);
                    if (!tiny) g.FillEllipse(Brushes.White,10,5,4,3);
                    g.FillRectangle(dark,2,10,20,13);
                    for(int i=4;i<=18;i+=7) g.FillRectangle(fill,i,10,3,10);
                    g.FillRectangle(fill,1,20,22,2);
                }
                else if (kind==Layer.Npc)
                {
                    g.FillEllipse(dark,6,1,12,13);
                    g.FillEllipse(fill,7,2,10,11);
                    g.FillEllipse(dark,1,13,22,11);
                    g.FillEllipse(fill,2,14,20,9);
                    g.FillPolygon(dark,new[]{new Point(9,14),new Point(15,14),new Point(12,19)});
                }
                else if (kind==Layer.Portal)
                {
                    g.FillEllipse(dark,0,0,14,24);
                    g.FillEllipse(fill,1,1,12,22);
                    g.FillEllipse(dark,4,4,6,16);
                    if (!tiny) g.FillEllipse(Brushes.White,6,9,2,6);
                }
                else if (kind==Layer.Elite)
                {
                    for(int y=2;y<=11;y+=9)
                    {
                        var chevron=new[]{new Point(2,y+5),new Point(12,y),new Point(22,y+5),
                            new Point(22,y+10),new Point(12,y+5),new Point(2,y+10)};
                        g.DrawPolygon(outline,chevron);
                        g.FillPolygon(fill,chevron);
                    }
                }
            }
        }
    }

    internal sealed class SymbolMenu : ToolStripMenuItem
    {
        sealed class Option : ToolStripMenuItem
        {
            protected override void Dispose(bool disposing)
            {
                if (disposing && Image!=null) {var icon=Image; Image=null; icon.Dispose();}
                base.Dispose(disposing);
            }
        }

        readonly Dictionary<Layer,ToolStripMenuItem> entries=new Dictionary<Layer,ToolStripMenuItem>();
        readonly ToolStripMenuItem all=new Option(),clear=new Option();
        readonly AtlasView view;
        readonly Action save;
        internal SymbolMenu(AtlasView atlas,Action changed)
        {
            view=atlas;
            save=changed;
            var popup=(ToolStripDropDownMenu)DropDown;
            // Mouse clicks also dismiss the containing menu in WinForms.
            // Keep this submenu open for item clicks only. Escape and outside
            // clicks still follow the normal tray menu behaviour.
            popup.Closing+=delegate(object sender,ToolStripDropDownClosingEventArgs e) {
                if (e.CloseReason==ToolStripDropDownCloseReason.ItemClicked) e.Cancel=true;
            };
            popup.ShowCheckMargin=true;
            popup.ShowImageMargin=true;
            all.Click+=delegate { Apply(Layer.All); };
            clear.Click+=delegate { Apply(Layer.None); };
            DropDownItems.AddRange(new ToolStripItem[]{all,clear,new ToolStripSeparator()});
            foreach(var item in MapLegend.Items)
                if ((item.Id&(Layer.Bosses|Layer.Outpost))==0) AddOption(item);
            DropDownItems.Add(new ToolStripSeparator());
            AddOption(null,Layer.Bosses);
            foreach(var item in MapLegend.Items)
                if ((item.Id&Layer.Bosses)!=0) AddOption(item);
            DropDownItems.Add(new ToolStripSeparator());
            AddOption(null,Layer.Outpost);
            foreach(var item in MapLegend.Items)
                if ((item.Id&Layer.Outpost)!=0) AddOption(item);
            RefreshLanguage();
            RefreshChecks();
        }

        void AddOption(MapLegend item,Layer id=Layer.None)
        {
            var option=new Option();
            if (item!=null)
            {
                id=item.Id;
                option.Text=item.Name;
                var icon=new Bitmap(34,20);
                using(var g=Graphics.FromImage(icon))
                {
                    bool two=id==Layer.Greater;
                    bool thin=id==Layer.Rift || id==Layer.Portal || id==Layer.Obelisk;
                    AtlasView.SymbolKey(g,id,two?33.5f:thin?22.4f:26,10,two?16:18);
                }
                option.ImageScaling=ToolStripItemImageScaling.None;
                option.Image=icon;
            }
            option.Name=id.ToString();
            option.Click+=delegate {
                Apply((view.Symbols&id)==id ? view.Symbols&~id : view.Symbols|id);
            };
            entries[id]=option;
            DropDownItems.Add(option);
        }

        internal void RefreshLanguage()
        {
            Text=Ui.T("Показывать на карте","Always show on map");
            all.Text=Ui.T("Включить всё","Show all");
            clear.Text=Ui.T("Снять все галочки","Clear all");
            entries[Layer.Outpost].Text=Ui.T("Outpost · все фракции","Outpost · all factions");
            entries[Layer.Bosses].Text=Ui.T("Все боссы","All bosses");
        }

        void RefreshChecks()
        {
            foreach(var pair in entries)
            {
                var selected=view.Symbols&pair.Key;
                pair.Value.CheckState=selected==Layer.None?CheckState.Unchecked:
                    selected==pair.Key?CheckState.Checked:CheckState.Indeterminate;
            }
        }

        void Apply(Layer selected)
        {
            if (view.Symbols==selected) return;
            view.Symbols=selected;
            RefreshChecks();
            save();
        }
    }
}

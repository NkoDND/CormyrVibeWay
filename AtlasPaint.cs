using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace NwnParty
{
    internal sealed partial class AtlasView
    {
        static Color C(int rgb) { return AtlasStyle.Rgb(rgb); }
        static readonly Color Ink=AtlasStyle.Ink,Text=AtlasStyle.Text,Muted=AtlasStyle.Muted,
            Gold=AtlasStyle.Gold,Mint=AtlasStyle.Jade,Line=AtlasStyle.Steel,
            Brass=AtlasStyle.Brass,Ivory=AtlasStyle.Ivory,Paper=AtlasStyle.Paper;

        static void Panel(Graphics g,RectangleF r,Color fill,Color border,float radius,float weight)
        {
            float d=Math.Min(Math.Min(r.Width,r.Height),radius*2);
            if (d<=0) return;
            using (var path=new GraphicsPath())
            using (var b=new SolidBrush(fill))
            using (var pen=new Pen(border,weight))
                RoundedPanel(g,r,d,path,b,pen);
        }

        static void RoundedPanel(Graphics g,RectangleF r,float d,GraphicsPath path,Brush b,Pen pen)
        {
            path.AddArc(r.Left,r.Top,d,d,180,90);
            path.AddArc(r.Right-d,r.Top,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
            path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            path.CloseFigure();
            g.FillPath(b,path);
            g.DrawPath(pen,path);
        }

        // Only the fixed UI sizes go here. Map zoom and player names never
        // enter this cache. All drawing runs on the window's UI thread.
        readonly Dictionary<float,Font> labelFonts=new Dictionary<float,Font>();
        readonly StringFormat[] labelFormats=new StringFormat[3];
        SiteFonts siteFonts;
        SolidBrush labelInk;
        internal void ReleaseDrawingResources()
        {
            ClearGlyphs();
            if (labelInk!=null) {labelInk.Dispose(); labelInk=null;}
            ResetFonts();
        }
        internal readonly AtlasType Type=new AtlasType();
        internal void ResetFonts()
        {
            captions.Clear();
            if (siteFonts!=null) {siteFonts.Dispose(); siteFonts=null;}
            foreach(var font in labelFonts.Values) font.Dispose();
            labelFonts.Clear();
            for(int i=0;i<labelFormats.Length;i++)
            {
                if (labelFormats[i]!=null) labelFormats[i].Dispose();
                labelFormats[i]=null;
            }
        }

        Font FixedFont(float size,bool bold=false,bool mapFace=true,bool serif=false)
        {
            Font font;
            // Controls have fixed widths. Apply the chosen typeface to
            // place names and directions without clipping button captions.
            float key=(bold?-1:1)*(size+(serif?100:mapFace?200:0));
            if (!labelFonts.TryGetValue(key,out font))
            {
                string family=serif?AtlasStyle.TitleFace:mapFace?(bold?Type.Strong:Type.Family):
                    bold?"Segoe UI":"Segoe UI Semibold";
                labelFonts.Add(key,font=new Font(family,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel));
            }
            return font;
        }

        SolidBrush LabelInk(Color color)
        {
            if (labelInk==null) labelInk=new SolidBrush(color);
            else labelInk.Color=color;
            return labelInk;
        }

        void Label(Graphics g,string value,RectangleF box,float size,Color color,
            bool bold=false,StringAlignment align=StringAlignment.Near,bool serif=false,bool mapFace=false)
        {
            var font=FixedFont(size,bold,mapFace,serif);
            var fmt=labelFormats[(int)align];
            if (fmt==null)
                labelFormats[(int)align]=fmt=new StringFormat{Alignment=align,LineAlignment=StringAlignment.Center,
                    FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter};
            var ink=LabelInk(color);
            if (!serif && !(mapFace && Type.Face>=2)) { g.DrawString(value,font,ink,box,fmt); return; }
            var old=g.TextRenderingHint;
            // Georgia and older Windows faces have monochrome bitmap strikes.
            g.TextRenderingHint=TextRenderingHint.AntiAlias;
            g.DrawString(value,font,ink,box,fmt);
            g.TextRenderingHint=old;
        }

        static Color Category(Site node)
        {
            switch(node.Kind)
            {
                case "city": return C(0x529dd3);
                case "boss-advanced": return C(0xdbc866);
                case "boss-epic": return C(0xe7a350);
                case "boss-set": return C(0xe28056);
                case "obelisk": return C(0x75b873);
                case "epic": return C(0xa388e4);
                case "rift": return C(0xd4678b);
                case "temple": return C(0x8db7d7);
                case "merchant": return C(0xe2bb77);
                case "mini": return C(0xaa8385);
                default: return C(0x6d7069);
            }
        }

        // Bound the cache to one text layout per site. Positions change during
        // a pan, but most visible label rectangles keep their previous size.
        struct Caption
        {
            public SizeF Size;
            public string Value;
            public bool Bold,Medium,Small,Tiny,Emphasize,Route;
            public SizeF[] Options;
            public int Slot;
            // RectangleF subtraction during a pan can change the last bits of
            // an otherwise identical size. Keep real clipping changes significant.
            public static bool SameSize(SizeF a,SizeF b)
            {
                return Math.Abs(a.Width-b.Width)<.001f && Math.Abs(a.Height-b.Height)<.001f;
            }
            public bool Matches(List<RectangleF> spaces)
            {
                if (Options==null || Options.Length!=spaces.Count) return false;
                for(int i=0;i<spaces.Count;i++) if (!SameSize(Options[i],spaces[i].Size)) return false;
                return true;
            }
        }
        readonly Dictionary<Site,Caption> captions=new Dictionary<Site,Caption>();
        float captionZoom,captionScale,captionDpi;
        readonly List<PointF[]> projectedRoads=new List<PointF[]>();

        sealed class SiteFonts : IDisposable
        {
            internal readonly Font Normal,Bold,Medium,MediumBold,Small,Current;
            internal readonly float Zoom,Scale;
            internal readonly StringFormat Format=new StringFormat{Alignment=StringAlignment.Center,
                LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,
                FormatFlags=StringFormatFlags.LineLimit};
            internal SiteFonts(float zoom,float scale,AtlasType type)
            {
                Zoom=zoom; Scale=scale;
                Current=new Font(type.Strong,type.Ratio*Math.Min(14,zoom*5+5),FontStyle.Bold,GraphicsUnit.Pixel);
                float size=Math.Max(11.5f,Math.Min(15,zoom*5+6));
                if (scale<1) size=Math.Max(size,Math.Min(14,11.5f/scale));
                Normal=new Font(type.Family,size*type.Ratio,GraphicsUnit.Pixel);
                Bold=new Font(type.Strong,size*type.Ratio,FontStyle.Bold,GraphicsUnit.Pixel);
                if (type.Ratio>1.15f)
                {
                    Medium=new Font(type.Family,size*1.1f,GraphicsUnit.Pixel);
                    MediumBold=new Font(type.Strong,size*1.1f,FontStyle.Bold,GraphicsUnit.Pixel);
                }
                Small=new Font(type.Family,10*Math.Min(1.12f,type.Ratio),GraphicsUnit.Pixel);
            }
            public void Dispose()
            {
                Normal.Dispose(); Bold.Dispose(); Small.Dispose(); Current.Dispose(); Format.Dispose();
                if (Medium!=null) {Medium.Dispose(); MediumBold.Dispose();}
            }
        }

        string TileTitle(Site node)
        {
            if (node==Map.LairUpper) return "Giants Lair 2\n(20-22)";
            if (node.Whole!=null) return node.DisplayName.Replace(" (","\n(").Replace(" · ","\n");
            return node.DisplayName;
        }

        void SiteText(Graphics g,Site node,RectangleF rect,bool party,SiteFonts fonts,bool dim=false,bool fitted=false)
        {
            var visible=RectangleF.Intersect(rect,Canvas);
            if (visible.Width<rect.Width*.37f || visible.Height<rect.Height*.37f ||
                (visible.Width<58 && visible.Width+.1f<rect.Width)) return;
            rect=visible;
            if (!fitted) rect.Inflate(-3,-2);
            if (rect.Width<27 || rect.Height<15) return;
            bool gold=goldStops.Contains(node);
            bool bold=gold || party || node.Landmark || hover==node || node==Goal;
            Font font=bold?fonts.Bold:fonts.Normal;
            Font medium=bold?fonts.MediumBold:fonts.Medium;
            Caption caption;
            if (!captions.TryGetValue(node,out caption) || !Caption.SameSize(caption.Size,rect.Size) || caption.Bold!=bold)
            {
                caption=new Caption{Size=rect.Size,Bold=bold,Value=node.Short};
                string full=TileTitle(node);
                if (Zoom>=1.15f && FitsName(g,full,font,fonts.Format,rect.Size))
                    caption.Value=full;
                else if (!FitsName(g,node.Short,font,fonts.Format,rect.Size))
                {
                    if (medium!=null && FitsName(g,node.Short,medium,fonts.Format,rect.Size))
                        caption.Medium=true;
                    else
                    {
                        caption.Small=true;
                        int split=node.Short.LastIndexOf(" - ",StringComparison.Ordinal);
                        if (split>=0 && !FitsName(g,node.Short,fonts.Small,fonts.Format,rect.Size))
                            caption.Value=node.Short.Substring(split+3);
                    }
                }
                // Prefer a line break between region and place over a dangling dash.
                if (caption.Value.Contains(" - "))
                {
                    var face=caption.Small?fonts.Small:caption.Medium?medium:font;
                    if (g.MeasureString(caption.Value,face,PointF.Empty,fonts.Format).Width>rect.Width)
                    {
                        string split=caption.Value.Replace(" - ","\n");
                        if (FitsName(g,split,face,fonts.Format,rect.Size)) caption.Value=split;
                    }
                }
                // Avoid a one-letter orphan even when the small face cannot
                // fit a complete word. The full title is available on hover.
                if (caption.Small && !FitsName(g,caption.Value,fonts.Small,fonts.Format,rect.Size))
                {
                    foreach(var word in caption.Value.Split(' ','\n'))
                        if (g.MeasureString(word,fonts.Small,PointF.Empty,fonts.Format).Width>rect.Width)
                        {
                            caption.Tiny=true;
                            break;
                        }
                }
                captions[node]=caption;
            }
            if (caption.Tiny)
            {
                Label(g,caption.Value.Replace('\n',' '),rect,10,gold?TrailText:dim?Muted:Text,false,StringAlignment.Center,mapFace:true);
                return;
            }
            var ink=LabelInk(gold?TrailText:dim?C(0xb6b3a7):party?Mint:node==Goal?C(0xffdfca):node.Landmark?Ivory:C(0xfff3d9));
            g.DrawString(caption.Value,caption.Small?fonts.Small:caption.Medium?medium:font,ink,rect,fonts.Format);
        }

        // Keep small-scale captions inside their own visible box. A marker in
        // the middle may leave a readable strip above, below or beside it.
        readonly List<RectangleF> spaces=new List<RectangleF>(8);
        readonly Dictionary<Site,RectangleF> compactDrawn=new Dictionary<Site,RectangleF>();
        void KeepSpace(RectangleF part)
        {
            if (part.Height<11 || part.Width<18) return;
            foreach(var other in spaces) if (other.Contains(part)) return;
            spaces.Add(part);
        }
        void CutSpace(int index,RectangleF b)
        {
            var room=spaces[index];
            spaces.RemoveAt(index);
            KeepSpace(RectangleF.FromLTRB(room.Left,room.Top,room.Right,b.Top));
            KeepSpace(RectangleF.FromLTRB(room.Left,b.Bottom,room.Right,room.Bottom));
            KeepSpace(RectangleF.FromLTRB(room.Left,room.Top,b.Left,room.Bottom));
            KeepSpace(RectangleF.FromLTRB(b.Right,room.Top,room.Right,room.Bottom));
        }
        void FindSpaces(RectangleF rect,List<RectangleF> occupied)
        {
            spaces.Clear();
            var tile=RectangleF.Intersect(rect,Canvas);
            tile.Inflate(Zoom<.55f?-1.75f:-2.5f,-1.5f);
            KeepSpace(tile);
            foreach(var item in occupied)
            {
                if (spaces.Count==0) break;
                var b=item;
                b.Inflate(2,1);
                if (!tile.IntersectsWith(b)) continue;
                for(int i=spaces.Count-1;i>=0;i--)
                    if (spaces[i].IntersectsWith(b)) CutSpace(i,b);
            }
            const float gap=2.5f;
            foreach(var jump in jumpLines)
            for(int i=spaces.Count-1;i>=0;i--)
            {
                RectangleF line;
                var room=spaces[i];
                if (!jump.Clip(RectangleF.Inflate(room,gap,gap),out line)) continue;
                CutSpace(i,RectangleF.Inflate(line,gap,gap));
                // A diagonal can span the whole rectangle yet leave two usable corners.
                if (line.Width<12 || line.Height<12) continue;
                float x=line.Left+line.Width/2,y=line.Top+line.Height/2;
                bool down=(jump.To.X-jump.From.X)*(jump.To.Y-jump.From.Y)>0;
                KeepSpace(RectangleF.FromLTRB(room.Left,down?y+gap:room.Top,x-gap,down?room.Bottom:y-gap));
                KeepSpace(RectangleF.FromLTRB(x+gap,down?room.Top:y+gap,room.Right,down?y-gap:room.Bottom));
            }
        }
        internal RectangleF LabelSpace(RectangleF rect,List<RectangleF> occupied)
        {
            FindSpaces(rect,occupied);
            RectangleF best=RectangleF.Empty;
            float bestScore=0;
            foreach(var r in spaces)
            {
                // A tall sliver beside a marker cannot wrap whole words. Give
                // the strip underneath it a chance to show the full place name.
                float height=Zoom>=1 && r.Width<44?Math.Min(r.Height,r.Width):r.Height;
                float score=r.Width*height;
                if (score>bestScore) { bestScore=score; best=r; }
            }
            return best;
        }

        static bool FitsName(Graphics g,string value,Font font,StringFormat format,SizeF area)
        {
            if (area.Width<18 || area.Height<11 || String.IsNullOrEmpty(value)) return false;
            int chars,lines;
            var used=g.MeasureString(value,font,area,format,out chars,out lines);
            if (chars!=value.Length || lines<1 || lines>4 || used.Height>area.Height || used.Width>area.Width)
                return false;
            // GDI+ will otherwise break an overlong word in the middle.
            if (lines>1)
                foreach(string word in value.Split(' ','\n'))
                    if (g.MeasureString(word,font,PointF.Empty,format).Width>area.Width) return false;
            return true;
        }

        internal static Font CompactFont(Graphics g,Font normal,Font small,StringFormat format,SizeF area,string title,out string name,Font tiny=null)
        {
            name=title;
            int split=title.LastIndexOf(" - ",StringComparison.Ordinal);
            if (split>=0 && g.MeasureString(title,normal,PointF.Empty,format).Width>area.Width)
                name=title.Replace(" - ","\n");
            for(int i=0;i<2;i++)
            {
                if (FitsName(g,name,normal,format,area)) return normal;
                if (small!=null && FitsName(g,name,small,format,area)) return small;
                if (tiny!=null && FitsName(g,name,tiny,format,area)) return tiny;
                if (split>=0) name=title.Substring(split+3);
                else if (title.StartsWith("Temple of ",StringComparison.Ordinal)) name=title.Substring("Temple of ".Length);
                else break;
            }
            return null;
        }

        // A wide strip below a corner icon can fit a title that the larger,
        // narrower strip beside it cannot. Measure each available shape once.
        Caption FitCompact(Graphics g,Site node,Font normal,Font small,Font tiny,StringFormat format,Font strong,bool route)
        {
            var caption=new Caption{Options=new SizeF[spaces.Count],Route=route};
            int split=route?node.Short.LastIndexOf(" - ",StringComparison.Ordinal):-1;
            int best=0;
            float bestArea=0;
            for(int i=0;i<spaces.Count;i++)
            {
                SizeF size=caption.Options[i]=spaces[i].Size;
                string text;
                Font font=CompactFont(g,normal,small,format,size,node.Short,out text,tiny);
                if (font==null) continue;
                // At a route turn prefer a readable local name over a tiny
                // region prefix. The step list still shows the whole name.
                if (font==tiny && split>=0)
                {
                    var local=node.Short.Substring(split+3);
                    if (FitsName(g,local,normal,format,size)) {text=local; font=normal;}
                    else if (small!=null && FitsName(g,local,small,format,size)) {text=local; font=small;}
                }
                int score=(font==normal?3:font==small?2:1)+(text==node.Short || text.Contains("\n")?4:0);
                float area=size.Width*size.Height;
                if (score<best || (score==best && area<=bestArea)) continue;
                best=score;
                bestArea=area;
                caption.Slot=i;
                caption.Value=text;
                caption.Small=font==small;
                caption.Tiny=font==tiny;
            }
            if (strong!=null && caption.Value!=null && !caption.Small && !caption.Tiny)
                caption.Bold=FitsName(g,caption.Value,strong,format,caption.Options[caption.Slot]);
            return caption;
        }

        void DrawCompactNames(Graphics g,List<Site> nodes,List<RectangleF> occupied,float scale,HashSet<Site> dimmed)
        {
            var normal=FixedFont(10*Type.Ratio);
            var strong=FixedFont(10*Type.Ratio,true);
            var small=Type.Size>0 || scale>=1.12f?FixedFont(Type.Size>0?10:9):null;
            var tiny=scale>=1.45f?FixedFont(8):scale>=1.12f && Type.Size>0?FixedFont(9):null;
            using(var ink=new SolidBrush(C(0xfff3d9)))
            using(var trailInk=new SolidBrush(TrailText))
            using(var partyInk=new SolidBrush(Mint))
            using(var quiet=new SolidBrush(C(0xb6b3a7)))
            using(var format=StringFormat.GenericTypographic)
            {
                format.Alignment=StringAlignment.Center;
                format.LineAlignment=StringAlignment.Center;
                format.Trimming=StringTrimming.None;
                format.FormatFlags=StringFormatFlags.LineLimit|StringFormatFlags.FitBlackBox;
                foreach(var node in nodes)
                {
                    bool gold=goldStops.Contains(node);
                    var tile=Box(node);
                    if (gold && tile.Width>=43 && tile.Height>=31) tile.Inflate(-1.5f,-1);
                    FindSpaces(tile,occupied);
                    if (spaces.Count==0) continue;
                    bool party=!HideParty && locations.Contains(node);
                    bool route=gold || (node==Goal && BrightTrail);
                    bool emphasize=route || party || node.Landmark || node==hover;
                    Caption caption;
                    if (!captions.TryGetValue(node,out caption) || !caption.Matches(spaces) ||
                        caption.Emphasize!=emphasize || caption.Route!=route)
                    {
                        caption=FitCompact(g,node,normal,small,tiny,format,emphasize?strong:null,route);
                        caption.Emphasize=emphasize;
                        captions[node]=caption;
                    }
                    if (caption.Value==null) continue;
                    var rect=spaces[caption.Slot];
                    compactDrawn[node]=rect;
                    var font=caption.Tiny?tiny:caption.Small?small:caption.Bold?strong:normal;
                    g.DrawString(caption.Value,font,gold?trailInk:dimmed.Contains(node)?quiet:party?partyInk:ink,rect,format);
                }
            }
        }

        // A visible diamond always gets a caption. Prefer the free part of
        // its own rectangle, measuring actual glyphs without GDI+ side padding.
        void DrawCurrentName(Graphics g,PointF pin,List<RectangleF> occupied,float scale)
        {
            var site=Origin;
            var area=LabelSpace(Box(site),occupied);
            using(var format=StringFormat.GenericTypographic)
            using(var ink=new SolidBrush(Gold))
            {
                format.Alignment=StringAlignment.Center;
                format.LineAlignment=StringAlignment.Center;
                format.Trimming=StringTrimming.None;
                string title=site.Short;
                if (area.Width>=18 && area.Height>=11)
                {
                    if (Zoom>=1.15f)
                    {
                        string name=TileTitle(site).Replace(" - ","\n");
                        if (FitsName(g,name,siteFonts.Current,format,area.Size))
                        {
                            g.DrawString(name,siteFonts.Current,ink,area,format);
                            occupied.Add(area);
                            return;
                        }
                    }
                    var normal=FixedFont(Type.Ratio*(Zoom>=1?12:Zoom>=.66f?11:10),Zoom>=1);
                    var medium=Zoom>=1 && Type.Ratio>1?FixedFont(12,true):null;
                    var small=FixedFont(scale>=1.12f?9:9.5f);
                    string shortName;
                    var chosen=CompactFont(g,normal,medium,format,area.Size,title,out shortName,small);
                    if (chosen!=null)
                    {
                        g.DrawString(shortName,chosen,ink,area,format);
                        occupied.Add(area);
                        return;
                    }
                }
                {
                    var font=FixedFont(10.5f,true);
                    var size=g.MeasureString(title,font,150,format);
                    var box=CurrentCallout(pin,new SizeF((float)Math.Ceiling(size.Width)+12,
                        (float)Math.Ceiling(size.Height)+6),occupied);
                    occupied.Add(box);
                    hits.Add(new KeyValuePair<RectangleF,Site>(box,site));
                    Panel(g,box,C(0x291f13),C(0xbc9351),4,1);
                    box.Inflate(-4,-1);
                    g.DrawString(title,font,ink,box,format);
                }
            }
        }

        internal RectangleF CurrentCallout(PointF pin,SizeF size,List<RectangleF> occupied)
        {
            // Try above and below first, then either side. Stay on the map
            // when the character is at its edge or shares a tile with others.
            float w=size.Width,h=size.Height;
            var best=RectangleF.Empty;
            int least=int.MaxValue;
            foreach(var offset in new[]{new PointF(-w/2,-h-15),new PointF(-w/2,15),
                new PointF(15,-h/2),new PointF(-w-15,-h/2),
                new PointF(0,-h-16),new PointF(-w,-h-16),
                new PointF(0,16),new PointF(-w,16),
                new PointF(15,0),new PointF(-w-15,0),
                new PointF(15,-h),new PointF(-w-15,-h)})
            {
                float x=Math.Max(3,Math.Min(Width-3-w,pin.X+offset.X));
                float y=Math.Max(Header+3,Math.Min(Canvas.Bottom-3-h,pin.Y+offset.Y));
                var box=new RectangleF(x,y,w,h);
                if (box.IntersectsWith(new RectangleF(pin.X-13,pin.Y-14,26,28))) continue;
                int count=0;
                foreach(var obstacle in occupied) if (obstacle.IntersectsWith(box)) count++;
                if (count==0) return box;
                if (count<least) { least=count; best=box; }
            }
            return best;
        }

        // The same portrait and outline identify a member on the map and in
        // the roster. A missing custom resource falls back to the name initial.
        void Badge(Graphics g,int index,float x,float y)
        {
            if (index==0)
            {
                using(var edge=new Pen(Ink,1.8f))
                using(var fill=new SolidBrush(Gold))
                using(var light=new SolidBrush(C(0xffedb5)))
                using(var shade=new SolidBrush(C(0xc7822d)))
                {
                    var diamond=new[]{new PointF(x,y-12),new PointF(x+11,y),new PointF(x,y+12),new PointF(x-11,y)};
                    g.FillPolygon(fill,diamond);
                    var core=new PointF(x,y);
                    g.FillPolygon(light,new[]{diamond[3],diamond[0],core});
                    g.FillPolygon(shade,new[]{diamond[1],diamond[2],core});
                    g.DrawPolygon(edge,diamond);
                    using(var dot=new SolidBrush(Ink)) g.FillEllipse(dot,x-3.3f,y-3.3f,6.6f,6.6f);
                }
                return;
            }
            var member=people[index];
            var outer=new RectangleF(x-11,y-14,22,28);
            Panel(g,outer,C(0x0e3739),Ink,3,2.4f);
            if (member.Portrait!=null)
            {
                var image=member.Portrait;
                var state=g.Save();
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                float w=Math.Min(image.Width,image.Height*20f/26);
                var source=new RectangleF((image.Width-w)/2,0,w,w*26/20);
                g.DrawImage(image,new RectangleF(x-10,y-13,20,26),source,GraphicsUnit.Pixel);
                g.Restore(state);
            }
            else
            {
                string letter=string.IsNullOrWhiteSpace(member.Name)?"?":
                    System.Globalization.StringInfo.GetNextTextElement(member.Name.Trim()).ToUpperInvariant();
                Label(g,letter,outer,13,Mint,true,StringAlignment.Center);
            }
            outer.Inflate(-.6f,-.6f);
            Panel(g,outer,Color.Transparent,index==hoverRow?Text:Mint,2,1.4f);
        }

        internal RectangleF PinBox(float x,float y,List<RectangleF> placed)
        {
            bool self=placed.Count==0;
            float h=self?12:14;
            x=Math.Min(Width-13,Math.Max(13,x));
            y=Math.Max(Header+h+1,Math.Min(Canvas.Bottom-h-1,y));
            var firstBox=new RectangleF(x-11,y-h,22,h*2);
            if (self) return firstBox;
            // Spread members on the same tile, including when a map edge
            // prevents using one side of the group.
            for(int row=0;row<=12;row++)
            for(int col=0;col<=Math.Min(44,placed.Count*2);col++)
            {
                float dx=((col+1)/2)*(col%2==1?25:-25);
                float dy=((row+1)/2)*(row%2==1?31:-31);
                var box=firstBox;
                box.Offset(dx,dy);
                if (box.Left<1 || box.Right>Width-1 || box.Top<Header+1 || box.Bottom>Canvas.Bottom-1) continue;
                var clearance=box;
                clearance.Inflate(2,2);
                if (!Overlaps(clearance,placed)) return box;
            }
            return firstBox;
        }

        static bool Overlaps(RectangleF rect,List<RectangleF> occupied)
        {
            foreach(var item in occupied)
                if (!item.IsEmpty && item.IntersectsWith(rect)) return true;
            return false;
        }

        // Scratch space for a single layout. Reuse its capacity across pans
        // and zooms, but never carry marker positions into the next frame.
        readonly List<Site> landmarks=new List<Site>(),pendingNames=new List<Site>(),compact=new List<Site>();
        readonly List<Site> markedSites=new List<Site>();
        readonly HashSet<Site> dimmed=new HashSet<Site>();
        readonly Dictionary<Site,bool> symbols=new Dictionary<Site,bool>();
        readonly List<RectangleF> taken=new List<RectangleF>(),protectedSites=new List<RectangleF>();

        internal void RefreshSideLabels()
        {
            Map.LairWest.RefreshSideLabel();
            Map.LairEast.RefreshSideLabel();
            captions.Clear();
        }

        // Angular cut corners distinguish route stops and town landmarks at
        // close range. At overview zoom keep the silhouette simple.
        readonly PointF[] bevel=new PointF[8];
        void Plaque(Graphics g,RectangleF r,Brush fill,Pen edge)
        {
            float c=Math.Min(7,Math.Min(r.Width,r.Height)*.16f);
            bevel[0]=new PointF(r.Left+c,r.Top);
            bevel[1]=new PointF(r.Right-c,r.Top);
            bevel[2]=new PointF(r.Right,r.Top+c);
            bevel[3]=new PointF(r.Right,r.Bottom-c);
            bevel[4]=new PointF(r.Right-c,r.Bottom);
            bevel[5]=new PointF(r.Left+c,r.Bottom);
            bevel[6]=new PointF(r.Left,r.Bottom-c);
            bevel[7]=new PointF(r.Left,r.Top+c);
            g.FillPolygon(fill,bevel);
            g.DrawPolygon(edge,bevel);
            using(var light=new Pen(Color.FromArgb(70,edge.Color)))
            {
                g.DrawLine(light,bevel[0].X+2,r.Top+3,bevel[1].X-2,r.Top+3);
                g.DrawLine(light,bevel[4].X-2,r.Bottom-3,bevel[5].X+2,r.Bottom-3);
            }
        }

        // Track the actual fill for both label passes. Party pins, previews,
        // portals and the destination keep their own colours on the route.
        readonly HashSet<Site> goldStops=new HashSet<Site>();
        bool ProjectLine(PointF[] route,PointF[] points,RectangleF area)
        {
            bool left=true,right=true,above=true,below=true;
            for(int i=0;i<route.Length;i++)
            {
                var p=points[i]=Screen(route[i]);
                left&=p.X<area.Left; right&=p.X>area.Right;
                above&=p.Y<area.Top; below&=p.Y>area.Bottom;
            }
            return !(left || right || above || below);
        }

        void DrawDiagram(Graphics g,float scale,SiteFonts fonts,RectangleF dirty)
        {
            if (captionZoom!=Zoom || captionScale!=scale || captionDpi!=g.DpiY)
            {
                captions.Clear();
                captionZoom=Zoom; captionScale=scale; captionDpi=g.DpiY;
            }
            var state=g.Save();
            g.SetClip(Canvas,CombineMode.Intersect);
            // Layer callouts avoid every compact caption. In other views only
            // landmarks and markers need layout outside the damaged tiles.
            bool filtering=Layers!=Layer.None;
            bool callouts=filtering && Zoom<.35f && MatchCount<=20;
            if (callouts) dirty=Canvas;
            dirty.Inflate(13,13); // Include arrowheads and antialiased edges.
            var roadArea=RectangleF.Intersect(dirty,Canvas);
            using(var road=new Pen(filtering && !NoDimming?C(0x43453f):C(0x888a7f),Zoom<.55f?1f:1.55f))
            {
                road.LineJoin=LineJoin.Round;
                if (Zoom>=.85f) road.EndCap=LineCap.ArrowAnchor;
                for(int i=0;i<Map.Roads.Count;i++)
                {
                    var route=Map.Roads[i];
                    if (i==projectedRoads.Count) projectedRoads.Add(new PointF[route.Length]);
                    var points=projectedRoads[i];
                    if (!ProjectLine(route,points,roadArea)) continue;
                    if (points.Length==2) g.DrawLine(road,points[0],points[1]);
                    else g.DrawLines(road,points);
                }
            }
            DrawWalks(g,dirty);
            if (Zoom>=.66f) DrawJumps(g,dirty);
            landmarks.Clear();
            compactDrawn.Clear();
            pendingNames.Clear();
            compact.Clear();
            dimmed.Clear();
            goldStops.Clear();
            symbols.Clear();
            taken.Clear();
            BeginEvents();
            using(var path=new GraphicsPath())
            using(var tileFill=new SolidBrush(Ink))
            using(var tileEdge=new Pen(Ink))
            foreach(var node in Map.Sites)
            {
                RectangleF r=Box(node);
                if (!r.IntersectsWith(Canvas)) continue;
                bool symbol=MapLegend.Matches(node,Symbols,MyFaction);
                if (!r.IntersectsWith(dirty) && !(Zoom<.66f && node.Landmark))
                {
                    if (symbol) symbols.Add(node,false);
                    continue;
                }
                int who=locations.IndexOf(node);
                if (HideParty && who>0) who=-1;
                bool me=who==0, party=who>0;
                bool gate=gateLabels.ContainsKey(node);
                bool marked=filtering && Highlighted(node);
                Color accent=me?Gold:party?Mint:node==hover?Text:gate?Purple:Category(node);
                Color fill=me?C(0x40311c):party?C(0x153736):node==hover?C(0x504834):
                    node.Kind=="area" ? C(0x2b2c29) : Color.FromArgb(27+accent.R/6,28+accent.G/6,25+accent.B/6);
                bool through=onPath.Contains(node);
                bool found=previewSite!=null && (node==previewSite || node.Hub==previewSite);
                bool gateway=portals.Contains(node) || (Goal==null && Origin!=null && Origin.IsHub && node.Hub==Origin);
                bool gold=through && BrightTrail && !gateway && !found && who<0 && node!=Goal;
                if (through || gateway || node==Goal)
                {
                    accent=node==Goal?GoalColor:gateway?Purple:Gold;
                    if (who<0) fill=node==Goal?C(0x552c26):gateway?C(0x412f5c):C(0x392f21);
                    if (gold)
                    {
                        goldStops.Add(node);
                        accent=TrailEdge;
                        fill=hover==node?TrailEdge:TrailFill;
                    }
                    if (hover==node) accent=Text;
                }
                if (found)
                {
                    accent=C(0x79cbff);
                    if (who<0) fill=C(0x1b4e75);
                }
                bool important=who>=0 || found || gateway || through || node==Goal;
                bool dim=filtering && !NoDimming && !marked && !important && !gate && node!=hover && !eventSites.Contains(node);
                if (dim) { fill=C(0x1a1b19); accent=C(0x42453c); }
                if (marked)
                {
                    var tint=MapLegend.Entry(node.Layer).Color;
                    if (!important)
                    {
                        accent=node==hover?Text:tint;
                        fill=Color.FromArgb(12+tint.R/5,21+tint.G/5,30+tint.B/5);
                    }
                    var rim=r;
                    rim.Inflate(important?3.5f:1.3f,important?3.5f:1.3f);
                    Panel(g,rim,Ink,Ink,Zoom<.55f?3:6,5.5f);
                    Panel(g,rim,Ink,tint,Zoom<.55f?3:6,Zoom<.35f?1.55f:2.1f);
                }
                if (!marked && Zoom<.83f && (who>=0 || found))
                {
                    var halo=r; halo.Inflate(3,3);
                    Panel(g,halo,Color.FromArgb(40,accent),Color.FromArgb(70,accent),7,1);
                }
                path.Reset();
                tileFill.Color=fill;
                tileEdge.Color=accent;
                tileEdge.Width=important?1.9f:1;
                float diameter=Math.Min(Math.Min(r.Width,r.Height),Zoom<.55f?3:6);
                if (r.Width>=43 && !marked && (gold?r.Height>=31:Zoom>=.83f && r.Height>=35 && (important || node.Landmark)))
                    Plaque(g,r,tileFill,tileEdge);
                else if (diameter>0) RoundedPanel(g,r,diameter,path,tileFill,tileEdge);
                if (symbol) symbols.Add(node,dim);
                if (me) continue; // Place the player's caption after reserving all pins.
                if (fonts==null)
                {
                    if (gate || eventSites.Contains(node)) continue;
                    if (Zoom<.66f && !dim && node.Landmark && !through && !marked) landmarks.Add(node);
                    else if (r.Width>=23 && r.Height>=14)
                    {
                        compact.Add(node);
                        if (dim) dimmed.Add(node);
                    }
                    continue;
                }
                if (dim && !symbol)
                {
                    SiteText(g,node,r,false,fonts,true);
                    continue;
                }
                if (gate || eventSites.Contains(node)) continue; // Fit names around the icons below.
                if (party || symbol || eventSites.Count>0) pendingNames.Add(node);
                else SiteText(g,node,r,party,fonts);
            }
            if (Zoom<.66f)
            {
                DrawJumps(g,dirty);
                if (Goal!=null)
                    for(int i=1;i<Path.Count;i++)
                    {
                        Site node=Path[i].Place;
                        if (node.IsHub || (HideParty?node==Origin:locations.Contains(node))) continue;
                        var box=Box(node);
                        if (box.Width<13 || box.Height<12 || !Canvas.Contains(Rectangle.Round(box))) continue;
                        var p=Screen(node.Center);
                        // Keep the centre available for text when both the
                        // step number and a corner symbol fit along the top.
                        bool small=i<10 && Zoom<.55f && scale>=1.12f;
                        var marker=small?new RectangleF(p.X-6,p.Y-6,12,12):new RectangleF(p.X-8,p.Y-7,16,14);
                        if (box.Width>=marker.Width+24 && box.Height>=marker.Height+12)
                        {
                            marker.X=box.Right-marker.Width-(node==Goal?8:2);
                            marker.Y=box.Top+2;
                        }
                        taken.Add(marker);
                        if (!marker.IntersectsWith(dirty)) continue;
                        Panel(g,marker,Ink,Color.Transparent,5,1);
                        Label(g,i.ToString(),marker,small?9:10,portals.Contains(node)?Purple:Gold,true,StringAlignment.Center);
                    }
            }
            hits.Clear();
            protectedSites.Clear();
            if (previewSite!=null && previewSite.IsHub)
                foreach(var exit in previewSite.Links) protectedSites.Add(Box(exit.Place));
            DrawDestination(g,taken);
            if (Goal!=null)
                foreach(var step in Path) if (!step.Place.IsHub) protectedSites.Add(Box(step.Place));
            badges.Clear();
            for(int i=0;i<locations.Count && (!HideParty || i==0);i++)
            {
                Site node=locations[i];
                if (node==null || node.IsHub) { badges.Add(RectangleF.Empty); continue; }
                var r=Box(node);
                if (!r.IntersectsWith(Canvas)) { badges.Add(RectangleF.Empty); continue; }
                var mid=Screen(node.Center);
                var pin=PinBox(mid.X,Zoom<.66f?mid.Y:r.Top,badges);
                taken.Add(pin);
                badges.Add(pin);
            }
            DrawCornerSymbols(g,symbols,taken,scale,dirty);
            bool selfVisible=badges.Count>0 && !badges[0].IsEmpty;
            // Reserve the floating player caption first on the overview. At
            // larger zoom the in-tile name should wrap above the Gate badge.
            if (selfVisible && Zoom<.66f)
                DrawCurrentName(g,new PointF(badges[0].X+11,badges[0].Y+12),taken,scale);
            DrawGateLabels(g,taken);
            DrawEvents(g,taken,scale);
            // A name tag can extend across a nearby tile. Keep that tile's
            // caption in its remaining space instead of cutting through text.
            foreach(var node in pendingNames)
            {
                var area=Box(node);
                bool muted;
                bool party=!HideParty && locations.Contains(node);
                bool fit=symbols.TryGetValue(node,out muted) || party;
                if (!fit)
                    foreach(var hit in eventHits)
                        if (hit.Key.IntersectsWith(area)) { fit=true; break; }
                if (fit) area=LabelSpace(area,taken);
                SiteText(g,node,area,party,fonts,muted,fit);
            }
            eventSites.UnionWith(gateLabels.Keys);
            foreach(var node in eventSites)
            {
                if (node==Origin || !Box(node).IntersectsWith(Canvas) || !Box(node).IntersectsWith(dirty)) continue;
                if (fonts==null) compact.Add(node);
                else SiteText(g,node,LabelSpace(Box(node),taken),!HideParty && locations.Contains(node),fonts,false,true);
            }
            if (selfVisible && Zoom>=.66f)
                DrawCurrentName(g,new PointF(badges[0].X+11,badges[0].Y+12),taken,scale);
            foreach(var node in landmarks)
            {
                PointF p=Screen(node.Center);
                float w=node.Short.Length*6.8f*Type.Ratio+14;
                var box=new RectangleF(p.X-w/2,p.Y-9*Type.Ratio,w,18*Type.Ratio);
                RectangleF symbolBox;
                if (cornerBoxes.TryGetValue(node,out symbolBox) && symbolBox.IntersectsWith(box))
                    box.Y=symbolBox.Bottom+1;
                if (box.Left<0 || box.Right>Width || box.Top<Canvas.Top+2 || box.Bottom>Canvas.Bottom-2 ||
                    Overlaps(box,taken) || Overlaps(box,protectedSites) || NearJump(box))
                {
                    compact.Add(node);
                    continue;
                }
                taken.Add(box);
                hits.Add(new KeyValuePair<RectangleF,Site>(box,node));
                if (!box.IntersectsWith(dirty)) continue;
                Panel(g,box,Ink,C(0x846e49),2,1);
                Label(g,node.Short,box,10.5f*Type.Ratio,Ivory,true,StringAlignment.Center,mapFace:true);
            }
            if (compact.Count>0) DrawCompactNames(g,compact,taken,scale,dimmed);
            if (callouts) DrawLayerNames(g,taken,protectedSites);
            for(int i=0;i<badges.Count;i++)
            {
                var box=badges[i];
                if (!box.IsEmpty && box.IntersectsWith(dirty)) Badge(g,i,box.X+11,box.Y+box.Height/2);
            }
            DrawBattlePopup(g);
            g.Restore(state);
        }

        // On the full map, give small highlighted boxes a caption only where
        // it does not cover another match, a party marker or a route step.
        void DrawLayerNames(Graphics g,List<RectangleF> occupied,List<RectangleF> protectedSites)
        {
            occupied.AddRange(protectedSites);
            occupied.AddRange(compactDrawn.Values);
            markedSites.Clear();
            foreach(var s in Map.Sites)
            {
                if (!Highlighted(s)) continue;
                var b=Box(s);
                if (!b.IntersectsWith(Canvas)) continue;
                markedSites.Add(s);
                b.Inflate(2,2);
                occupied.Add(b);
            }
            var font=FixedFont(10,true);
            foreach(var site in markedSites)
            {
                if (site==Origin || compactDrawn.ContainsKey(site)) continue;
                var b=Box(site);
                if (!Canvas.Contains(Rectangle.Round(b))) continue;
                string text=site.Short;
                int split=text.LastIndexOf(" - ",StringComparison.Ordinal);
                if (split>=0) text=text.Substring(split+3);
                if (text=="Entrance" || text.StartsWith("Level ") || text.StartsWith("Central")) text=site.Short;
                var tint=MapLegend.Entry(site.Layer).Color;
                float w=(float)Math.Ceiling(g.MeasureString(text,font).Width)+7;
                float x=b.Left+b.Width/2, y=b.Top+b.Height/2;
                float outside=x<Middle.X?b.Left-w-4:b.Right+4;
                float inside=x<Middle.X?b.Right+4:b.Left-w-4;
                foreach(var pos in new[]{new PointF(outside,y-8),new PointF(inside,y-8),
                    new PointF(x-w/2,b.Bottom+4),new PointF(x-w/2,b.Top-20)})
                {
                    var rect=new RectangleF(pos.X,pos.Y,w,16);
                    var padded=rect; padded.Inflate(1,1);
                    if (!Canvas.Contains(Rectangle.Ceiling(padded)) || Overlaps(padded,occupied) || NearJump(padded)) continue;
                    occupied.Add(padded);
                    hits.Add(new KeyValuePair<RectangleF,Site>(rect,site));
                    Panel(g,rect,Ink,Color.FromArgb(110,tint),3,1);
                    Label(g,text,rect,10,tint,true,StringAlignment.Center,mapFace:true);
                    break;
                }
            }
        }

        // Only the opaque interior is safe to repaint without redrawing the
        // map underneath. Leave the rounded edges and shadow untouched.
        internal Rectangle MenuInterior(float scale)
        {
            if (!LegendOpen && !ChoosingFaction) return Rectangle.Empty;
            var r=LegendOpen?Rectangle.Inflate(LegendBox,-6,-6):
                Rectangle.Union(FactionHighlight(0),FactionHighlight(Factions.Names.Length-1));
            r.Offset(ExtraWidth,0);
            return Rectangle.FromLTRB((int)Math.Floor(r.Left*scale),(int)Math.Floor(r.Top*scale),
                (int)Math.Ceiling(r.Right*scale),(int)Math.Ceiling(r.Bottom*scale));
        }

        internal void PaintMenu(Graphics g,float scale,Rectangle pixels)
        {
            var state=g.Save();
            g.SetClip(pixels,CombineMode.Intersect);
            g.ScaleTransform(scale,scale);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(ExtraWidth,0);
            if (LegendOpen)
            {
                // The clip lies entirely inside the opaque panel. Windows may
                // coalesce several hover invalidations before delivering it.
                using(var brush=new SolidBrush(Paper)) g.FillRectangle(brush,LegendBox);
                DrawLegendItems(g,RectangleF.Inflate(g.ClipBounds,3,3));
            }
            else DrawFactions(g);
            g.Restore(state);
        }

        internal void Paint(Graphics g,float scale)
        {
            PaintRegion(g,scale,Rectangle.Empty);
        }

        internal Rectangle Pixels(float scale)
        {
            return new Rectangle(0,0,(int)Math.Ceiling(Width*scale),(int)Math.Ceiling(Height*scale));
        }

        internal Rectangle MapPixels(float scale,bool zoom)
        {
            // Zoom changes the percentage in the toolbar. A pan only moves the map.
            int top=zoom?0:(int)Math.Floor((Header-2)*scale);
            return Rectangle.FromLTRB(0,top,Pixels(scale).Width,(int)Math.Floor(RouteTop*scale));
        }

        Rectangle FooterPixels(float scale,int bottom)
        {
            var px=Pixels(scale);
            // Keep the antialiased boundary separating the map and hint intact.
            int y=(int)Math.Ceiling(Canvas.Bottom*scale)+1;
            int end=bottom==RouteTop?(int)Math.Floor(bottom*scale):(int)Math.Ceiling(bottom*scale);
            return Rectangle.FromLTRB(0,y,px.Width,end);
        }

        // The OS may combine pending invalidations. Only skip parts that
        // cannot affect any pixel in the actual clip supplied to OnPaint.
        internal void PaintRegion(Graphics g,float scale,Rectangle pixels)
        {
            if (pixels.Contains(Pixels(scale)) || ChoosingFaction || LegendOpen) pixels=Rectangle.Empty;
            var state=g.Save();
            bool full=pixels.IsEmpty;
            if (!full)
            {
                g.SetClip(pixels,CombineMode.Intersect);
                using(var background=new SolidBrush(Ink)) g.FillRectangle(background,pixels);
            }
            g.ScaleTransform(scale,scale);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if (full) g.Clear(Ink);
            var clip=full?new RectangleF(0,0,Width,Height):new RectangleF(pixels.X/scale,pixels.Y/scale,pixels.Width/scale,pixels.Height/scale);
            if (full || (pixels.Top<Math.Ceiling(Canvas.Bottom*scale)+1 && clip.Bottom>Header-1))
            {
                g.TextRenderingHint=Type.Face>=2?TextRenderingHint.AntiAlias:TextRenderingHint.AntiAliasGridFit;
                if (Zoom>=1f && (siteFonts==null || siteFonts.Zoom!=Zoom || siteFonts.Scale!=scale))
                {
                    if (siteFonts!=null) siteFonts.Dispose();
                    siteFonts=new SiteFonts(Zoom,scale,Type);
                }
                DrawDiagram(g,scale,Zoom>=1f?siteFonts:null,full?Canvas:clip);
            }
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            if (full || clip.Top<Header+2) DrawHeader(g,clip.Top);
            if (full || (clip.Bottom>Canvas.Bottom-2 && clip.Top<RouteTop+2)) DrawInfo(g);
            if (Goal!=null && (full || (pixels.Bottom>Math.Floor(RouteTop*scale) && clip.Top<RosterTop+2))) DrawSteps(g,clip);
            if (full || clip.Bottom>RosterTop-2) DrawRoster(g);
            if (ChoosingFaction || LegendOpen)
            {
                var legend=g.Save();
                g.TranslateTransform(ExtraWidth,0);
                if (ChoosingFaction) DrawFactions(g);
                if (LegendOpen) DrawLegend(g);
                g.Restore(legend);
            }
            DrawFrame(g);
            g.Restore(state);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace NwnParty
{
    internal sealed partial class AtlasView
    {
        static Color C(int rgb) { return Color.FromArgb(unchecked((int)0xff000000)|rgb); }
        static readonly Color Ink=C(0x0b141f),Text=C(0xe9f1fb),Muted=C(0xb2c5da),
            Gold=C(0xffcf67),Mint=C(0x53efc6),Line=C(0x2d4056);
        static readonly string[] ActionsRu={"Моя группа","Вся карта","−","+","×"}, ActionsEn={"My party","Full map","−","+","×"};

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
        internal void ReleaseDrawingResources()
        {
            ClearGlyphs();
            foreach(var font in labelFonts.Values) font.Dispose();
            labelFonts.Clear();
            for(int i=0;i<labelFormats.Length;i++)
            {
                if (labelFormats[i]!=null) labelFormats[i].Dispose();
                labelFormats[i]=null;
            }
        }

        void Label(Graphics g,string value,RectangleF box,float size,Color color,
            bool bold=false,StringAlignment align=StringAlignment.Near)
        {
            Font font;
            float key=bold?-size:size;
            if (!labelFonts.TryGetValue(key,out font))
                labelFonts.Add(key,font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel));
            var fmt=labelFormats[(int)align];
            if (fmt==null)
                labelFormats[(int)align]=fmt=new StringFormat{Alignment=align,LineAlignment=StringAlignment.Center,
                    FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter};
            using (var brush=new SolidBrush(color))
                g.DrawString(value,font,brush,box,fmt);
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
                default: return C(0x425971);
            }
        }

        // Bound the cache to one text layout per site. Positions change during
        // a pan, but most visible label rectangles keep their previous size.
        struct Caption
        {
            public SizeF Size;
            public string Value;
            public bool Bold,Small,Tiny,Emphasize;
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
            internal readonly Font Normal,Bold,Small;
            internal readonly StringFormat Format=new StringFormat{Alignment=StringAlignment.Center,
                LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,
                FormatFlags=StringFormatFlags.LineLimit};
            internal SiteFonts(float zoom)
            {
                float size=Math.Max(10,Math.Min(14,zoom*5+5));
                Normal=new Font("Segoe UI",size,GraphicsUnit.Pixel);
                Bold=new Font("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel);
                Small=new Font("Segoe UI",10,GraphicsUnit.Pixel);
            }
            public void Dispose()
            {
                Normal.Dispose(); Bold.Dispose(); Small.Dispose(); Format.Dispose();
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
            bool bold=party || node.Landmark || hover==node;
            Font font=bold?fonts.Bold:fonts.Normal;
            Caption caption;
            if (!captions.TryGetValue(node,out caption) || !Caption.SameSize(caption.Size,rect.Size) || caption.Bold!=bold)
            {
                caption=new Caption{Size=rect.Size,Bold=bold,Value=node.Short};
                string full=TileTitle(node);
                if (Zoom>=1.15f && FitsName(g,full,font,fonts.Format,rect.Size))
                    caption.Value=full;
                else if (g.MeasureString(node.Short,font,(int)rect.Width,fonts.Format).Height>rect.Height)
                {
                    caption.Small=true;
                    int split=node.Short.LastIndexOf(" - ",StringComparison.Ordinal);
                    if (split>=0 && g.MeasureString(node.Short,fonts.Small,(int)rect.Width,fonts.Format).Height>rect.Height)
                        caption.Value=node.Short.Substring(split+3);
                }
                captions[node]=caption;
            }
            using (var ink=new SolidBrush(dim?C(0x5d6975):party ? Mint : node.Landmark ? Text : C(0xdbe8f6)))
                g.DrawString(caption.Value,caption.Small?fonts.Small:font,ink,rect,fonts.Format);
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
            foreach(var r in spaces) if (r.Width*r.Height>best.Width*best.Height) best=r;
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
        Caption FitCompact(Graphics g,Site node,Font normal,Font small,Font tiny,StringFormat format,Font strong)
        {
            var caption=new Caption{Options=new SizeF[spaces.Count]};
            int best=0;
            float bestArea=0;
            for(int i=0;i<spaces.Count;i++)
            {
                SizeF size=caption.Options[i]=spaces[i].Size;
                string text;
                Font font=CompactFont(g,normal,small,format,size,node.Short,out text,tiny);
                if (font==null) continue;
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
            using(var normal=new Font("Segoe UI",10,GraphicsUnit.Pixel))
            using(var strong=new Font("Segoe UI",10,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var small=scale>=1.12f?new Font("Segoe UI",9,GraphicsUnit.Pixel):null)
            using(var tiny=scale>=1.45f?new Font("Segoe UI",8,GraphicsUnit.Pixel):null)
            using(var ink=new SolidBrush(C(0xdbe8f6)))
            using(var partyInk=new SolidBrush(Mint))
            using(var quiet=new SolidBrush(C(0x899fb4)))
            using(var format=StringFormat.GenericTypographic)
            {
                format.Alignment=StringAlignment.Center;
                format.LineAlignment=StringAlignment.Center;
                format.Trimming=StringTrimming.None;
                format.FormatFlags=StringFormatFlags.LineLimit|StringFormatFlags.FitBlackBox;
                foreach(var node in nodes)
                {
                    FindSpaces(Box(node),occupied);
                    if (spaces.Count==0) continue;
                    bool party=!HideParty && locations.Contains(node);
                    bool emphasize=party || node.Landmark || node==hover;
                    Caption caption;
                    if (!captions.TryGetValue(node,out caption) || !caption.Matches(spaces) || caption.Emphasize!=emphasize)
                    {
                        caption=FitCompact(g,node,normal,small,tiny,format,emphasize?strong:null);
                        caption.Emphasize=emphasize;
                        captions[node]=caption;
                    }
                    if (caption.Value==null) continue;
                    var rect=spaces[caption.Slot];
                    compactDrawn[node]=rect;
                    var font=caption.Tiny?tiny:caption.Small?small:caption.Bold?strong:normal;
                    g.DrawString(caption.Value,font,dimmed.Contains(node)?quiet:party?partyInk:ink,rect,format);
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
                        string name=TileTitle(site);
                        using(var full=new Font("Segoe UI",Math.Min(14,Zoom*5+5),FontStyle.Bold,GraphicsUnit.Pixel))
                            if (FitsName(g,name,full,format,area.Size))
                            {
                                g.DrawString(name,full,ink,area,format);
                                occupied.Add(area);
                                return;
                            }
                    }
                    using(var normal=new Font("Segoe UI",Zoom>=.66f?11:10,GraphicsUnit.Pixel))
                    using(var small=new Font("Segoe UI",scale>=1.12f?9:9.5f,GraphicsUnit.Pixel))
                    {
                        string name;
                        var font=CompactFont(g,normal,small,format,area.Size,title,out name);
                        if (font!=null)
                        {
                            g.DrawString(name,font,ink,area,format);
                            occupied.Add(area);
                            return;
                        }
                    }
                }
                using(var font=new Font("Segoe UI",10.5f,FontStyle.Bold,GraphicsUnit.Pixel))
                {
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
                using(var edge=new Pen(Ink,2))
                using(var fill=new SolidBrush(Gold))
                {
                    var diamond=new[]{new PointF(x,y-12),new PointF(x+11,y),new PointF(x,y+12),new PointF(x-11,y)};
                    g.FillPolygon(fill,diamond); g.DrawPolygon(edge,diamond);
                    using(var dot=new SolidBrush(Ink)) g.FillEllipse(dot,x-3,y-3,6,6);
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
                if (!placed.Exists(t=>!t.IsEmpty && t.IntersectsWith(clearance))) return box;
            }
            return firstBox;
        }

        // Scratch space for a single layout. Reuse its capacity across pans
        // and zooms, but never carry marker positions into the next frame.
        readonly List<Site> landmarks=new List<Site>(),pendingNames=new List<Site>(),compact=new List<Site>();
        readonly HashSet<Site> dimmed=new HashSet<Site>();
        readonly Dictionary<Site,bool> symbols=new Dictionary<Site,bool>();
        readonly List<RectangleF> taken=new List<RectangleF>(),protectedSites=new List<RectangleF>();

        internal void RefreshSideLabels()
        {
            Map.LairWest.RefreshSideLabel();
            Map.LairEast.RefreshSideLabel();
            captions.Clear();
        }

        void DrawDiagram(Graphics g,float scale,SiteFonts fonts)
        {
            if (captionZoom!=Zoom || captionScale!=scale || captionDpi!=g.DpiY)
            {
                captions.Clear();
                captionZoom=Zoom; captionScale=scale; captionDpi=g.DpiY;
            }
            var state=g.Save();
            g.SetClip(Canvas);
            g.SmoothingMode=SmoothingMode.None;
            using(var bg=new LinearGradientBrush(Canvas,C(0x101f2c),C(0x09121e),60f)) g.FillRectangle(bg,Canvas);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var zero=Screen(PointF.Empty);
            using(var brush=new SolidBrush(C(0x263645)))
                for(float x=zero.X%24;x<Width;x+=24)
                    for(float y=zero.Y%24+Header;y<Canvas.Bottom;y+=24) g.FillEllipse(brush,x,y,1.4f,1.4f);
            bool filtering=Layers!=Layer.None;
            using(var road=new Pen(filtering?C(0x304355):C(0x607a93),Zoom<.55f?1f:1.55f))
            {
                road.LineJoin=LineJoin.Round;
                if (Zoom>=.85f) road.EndCap=LineCap.ArrowAnchor;
                int bottom=Canvas.Bottom;
                for(int i=0;i<Map.Roads.Count;i++)
                {
                    var route=Map.Roads[i];
                    if (i==projectedRoads.Count) projectedRoads.Add(new PointF[route.Length]);
                    var points=projectedRoads[i];
                    bool left=true,right=true,above=true,below=true;
                    for(int j=0;j<route.Length;j++)
                    {
                        var p=points[j]=Screen(route[j]);
                        left&=p.X<0; right&=p.X>Width;
                        above&=p.Y<Header; below&=p.Y>bottom;
                    }
                    if (left || right || above || below) continue;
                    g.DrawLines(road,points);
                }
            }
            DrawWalks(g);
            if (Zoom>=.66f) DrawJumps(g);
            landmarks.Clear();
            compactDrawn.Clear();
            pendingNames.Clear();
            compact.Clear();
            dimmed.Clear();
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
                int who=locations.IndexOf(node);
                if (HideParty && who>0) who=-1;
                bool me=who==0, party=who>0;
                bool gate=gateLabels.ContainsKey(node);
                bool marked=filtering && Highlighted(node);
                Color accent=me?Gold:party?Mint:node==hover?Text:gate?Purple:Category(node);
                Color fill=me?C(0x513e22):party?C(0x124b46):node==hover?C(0x35485d):
                    node.Kind=="area" ? C(0x1c2d40) : Color.FromArgb(22+accent.R/6,32+accent.G/6,44+accent.B/6);
                bool through=onPath.Contains(node);
                bool found=previewSite!=null && (node==previewSite || node.Hub==previewSite);
                bool gateway=portals.Contains(node) || (Goal==null && Origin!=null && Origin.IsHub && node.Hub==Origin);
                if (through || gateway || node==Goal)
                {
                    accent=node==Goal?GoalColor:gateway?Purple:Gold;
                    if (who<0) fill=node==Goal?C(0x64342b):gateway?C(0x412f5c):C(0x594526);
                    if (hover==node) accent=Text;
                }
                if (found)
                {
                    accent=C(0x79cbff);
                    if (who<0) fill=C(0x1b4e75);
                }
                bool important=who>=0 || found || gateway || through || node==Goal;
                bool dim=filtering && !marked && !important && !gate && node!=hover && !eventSites.Contains(node);
                if (dim) { fill=C(0x101c28); accent=C(0x2a3d50); }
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
                    Panel(g,rim,Ink,tint,Zoom<.55f?3:6,Zoom<.35f?1.9f:2.6f);
                }
                if (!marked && (who>=0 || found))
                {
                    var halo=r; halo.Inflate(3,3);
                    Panel(g,halo,Color.FromArgb(40,accent),Color.FromArgb(70,accent),7,1);
                }
                path.Reset();
                tileFill.Color=fill;
                tileEdge.Color=accent;
                tileEdge.Width=important?2.3f:1;
                float diameter=Math.Min(Math.Min(r.Width,r.Height),Zoom<.55f?4:10);
                if (diameter>0) RoundedPanel(g,r,diameter,path,tileFill,tileEdge);
                bool symbol=MapLegend.Matches(node,Symbols,MyFaction);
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
                    SiteText(g,node,r,false,fonts);
                    Panel(g,r,Color.FromArgb(154,Ink),Color.Transparent,5,0);
                    continue;
                }
                if (gate || eventSites.Contains(node)) continue; // Fit names around the icons below.
                if (symbol || eventSites.Count>0) pendingNames.Add(node);
                else SiteText(g,node,r,party,fonts);
            }
            if (Zoom<.66f)
            {
                DrawJumps(g);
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
            DrawCornerSymbols(g,symbols,taken,scale);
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
                bool fit=symbols.TryGetValue(node,out muted) || eventHits.Exists(h=>h.Key.IntersectsWith(area));
                if (fit) area=LabelSpace(area,taken);
                SiteText(g,node,area,!HideParty && locations.Contains(node),fonts,muted,fit);
            }
            eventSites.UnionWith(gateLabels.Keys);
            foreach(var node in eventSites)
            {
                if (node==Origin || !Box(node).IntersectsWith(Canvas)) continue;
                if (fonts==null) compact.Add(node);
                else SiteText(g,node,LabelSpace(Box(node),taken),!HideParty && locations.Contains(node),fonts,false,true);
            }
            if (selfVisible && Zoom>=.66f)
                DrawCurrentName(g,new PointF(badges[0].X+11,badges[0].Y+12),taken,scale);
            foreach(var node in landmarks)
            {
                PointF p=Screen(node.Center);
                float w=node.Short.Length*6.4f+14;
                var box=new RectangleF(p.X-w/2,p.Y-9,w,18);
                RectangleF symbolBox;
                if (cornerBoxes.TryGetValue(node,out symbolBox) && symbolBox.IntersectsWith(box))
                    box.Y=symbolBox.Bottom+1;
                if (box.Left<0 || box.Right>Width || box.Top<Canvas.Top+2 || box.Bottom>Canvas.Bottom-2 ||
                    taken.Exists(t=>t.IntersectsWith(box)) || protectedSites.Exists(t=>t.IntersectsWith(box)) || NearJump(box))
                {
                    compact.Add(node);
                    continue;
                }
                taken.Add(box);
                hits.Add(new KeyValuePair<RectangleF,Site>(box,node));
                Panel(g,box,C(0x122336),C(0x47617e),4,1);
                Label(g,node.Short,box,10.5f,Text,true,StringAlignment.Center);
            }
            if (compact.Count>0) DrawCompactNames(g,compact,taken,scale,dimmed);
            if (filtering && Zoom<.35f && MatchCount<=20) DrawLayerNames(g,taken,protectedSites);
            for(int i=0;i<badges.Count;i++)
            {
                var box=badges[i];
                if (!box.IsEmpty) Badge(g,i,box.X+11,box.Y+box.Height/2);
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
            var marked=Map.Sites.FindAll(s=>Highlighted(s) && Box(s).IntersectsWith(Canvas));
            foreach(var s in marked)
            {
                var b=Box(s);
                b.Inflate(2,2);
                occupied.Add(b);
            }
            using(var font=new Font("Segoe UI",10,FontStyle.Bold,GraphicsUnit.Pixel))
            foreach(var site in marked)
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
                    if (!Canvas.Contains(Rectangle.Ceiling(padded)) || occupied.Exists(r=>r.IntersectsWith(padded)) || NearJump(padded)) continue;
                    occupied.Add(padded);
                    hits.Add(new KeyValuePair<RectangleF,Site>(rect,site));
                    Panel(g,rect,Ink,Color.FromArgb(110,tint),3,1);
                    Label(g,text,rect,10,tint,true,StringAlignment.Center);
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
                using(var brush=new SolidBrush(C(0x101d2c))) g.FillRectangle(brush,LegendBox);
                DrawLegendItems(g,RectangleF.Inflate(g.ClipBounds,3,3));
            }
            else DrawFactions(g);
            g.Restore(state);
        }

        internal void Paint(Graphics g,float scale)
        {
            var state=g.Save();
            g.ScaleTransform(scale,scale);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.Clear(Ink);
            using(var fonts=Zoom>=1f?new SiteFonts(Zoom):null) DrawDiagram(g,scale,fonts);
            using(var pen=new Pen(Mint,1.7f))
            {
                g.DrawPolygon(pen,new[]{new Point(17,17),new Point(26,13),new Point(35,17),new Point(44,13),
                    new Point(44,34),new Point(35,38),new Point(26,34),new Point(17,38)});
                g.DrawLine(pen,26,13,26,34); g.DrawLine(pen,35,17,35,38);
            }
            Label(g,Ui.BrandTop,new Rectangle(51,6,79,20),14,Text,true);
            Label(g,Ui.BrandBottom,new Rectangle(51,23,79,20),14,Mint,true);
            Panel(g,KeyButton,C(0x142232),C(0x354b61),5,1);
            string[] chord=HotKey.Split('\n');
            if (chord.Length==1) Label(g,HotKey,KeyButton,11,Mint,false,StringAlignment.Center);
            else
            {
                Label(g,chord[0],new Rectangle(131,10,74,15),9.5f,Muted,false,StringAlignment.Center);
                Label(g,chord[1],new Rectangle(131,23,74,16),10.5f,Mint,false,StringAlignment.Center);
            }
            Panel(g,SearchBox,C(0x142232),C(0x354b61),6,1);
            using(var pen=new Pen(Muted,1.6f))
            {
                g.DrawEllipse(pen,25,58,10,10);
                g.DrawLine(pen,34,67,39,72);
            }
            Label(g,Ui.T("Поиск локации…","Search areas…"),new Rectangle(47,49,128,31),13,Muted);
            var header=g.Save();
            g.TranslateTransform(ExtraWidth,0);
            if (SearchShortcut) Label(g,"Ctrl+F",new Rectangle(173,49,44,31),11,Muted,false,StringAlignment.Far);
            DrawFactions(g);
            var actions=Ui.English?ActionsEn:ActionsRu;
            for(int i=0;i<actions.Length;i++)
            {
                bool selected=(mode==Mode.Group && i==0) || (mode==Mode.All && i==1);
                var rect=Buttons[i];
                Panel(g,rect,i==hoverButton?C(0x294457):selected?C(0x163c3b):C(0x142232),selected?C(0x367a70):Line,6,1);
                Label(g,actions[i],rect,i<2?12:19,selected?Mint:Text,i<2,StringAlignment.Center);
            }
            g.Restore(header);
            int y=Canvas.Bottom;
            using(var bg=new SolidBrush(C(0x172637))) g.FillRectangle(bg,0,y,Width,Info);
            string cityHint=LairHint ?? CityHint;
            string note=hoverRow>0?people[hoverRow].Name+"  ·  "+people[hoverRow].Area:
                hover!=null?hover.DisplayName+(hover.Hub!=null?"  ·  "+hover.Hub.Name:""):
                hoverRow>=0?people[hoverRow].Area:previewSite!=null?Ui.T("На карте  ·  ","On map  ·  ")+previewSite.DisplayName:
                cityHint!=null?cityHint:
                Origin!=null && Origin.Owner!=Faction.None && MyFaction==Faction.None?
                    Ui.T("Для портала ","For the ")+Factions.Name(Origin.Owner)+Ui.T(" выбери свою фракцию рядом с поиском"," portal, select your faction above"):
                Origin!=null && Origin.Owner!=Faction.None && Origin.Owner!=MyFaction?
                    Ui.T("Портал этого замка доступен только фракции ","This castle portal is only available to ")+Factions.Name(Origin.Owner):
                Goal!=null?Ui.T("Золотая линия — пешком     ·     Фиолетовый пунктир — телепорт","Gold line — walk     ·     Purple dashes — teleport"):
                Ui.T("Нажми на локацию для маршрута     ·     Колесо — масштаб","Click an area for directions     ·     Scroll to zoom");
            bool showList=Layers!=Layer.None;
            string detail=hover==null?"":MapLegend.Description(hover);
            bool atMarker=hover!=null && eventHints.ContainsKey(hover);
            if (atMarker) detail=eventHints[hover];
            int space=showList?Width-154:Width-79;
            if (Events.Notice!="") Label(g,Events.Notice,new Rectangle(14,y,space,Info),12,Mint,true);
            else if (detail.Length>0)
            {
                string title=hover.DisplayName;
                if (hoverRow>0) title=people[hoverRow].Name+"  ·  "+title;
                Label(g,title,new Rectangle(14,y,space,17),12,Text,true);
                Label(g,detail,new Rectangle(14,y+16,space,16),11,atMarker?Mint:MapLegend.Entry(hover.Layer).Color);
            }
            else
            {
                if (showList && Goal==null && cityHint==null && hover==null && hoverRow<0 && previewSite==null)
                    note=Ui.T("Подсветка включена  ·  Выбери цель на карте или в списке","Choose a highlighted area on the map or in the list");
                Label(g,note,new Rectangle(14,y,space,Info),12,hover!=null?Text:Muted);
            }
            if (showList) Option(g,MatchList,Ui.T("Список  ·  ","List  ·  ")+MatchCount,true);
            else if (!HideParty && people.Count>Rows)
                Label(g,(first+1)+"–"+(first+Rows)+"/"+people.Count,new Rectangle(Width-68,y,56,Info),10,Mint,false,StringAlignment.Far);
            if (Goal!=null) DrawSteps(g);
            y=RosterTop;
            if (people.Count==0)
                Label(g,Ui.T("Ожидание данных локации…","Waiting for area data…"),new Rectangle(15,y,Width-28,RowHeight),13,Muted);
            for(int i=first;i<first+Rows && i<people.Count;i++,y+=RowHeight)
            {
                if (i==hoverRow)
                    using(var bg=new SolidBrush(C(0x192d3e))) g.FillRectangle(bg,0,y,Width,RowHeight);
                Badge(g,i,26,y+RowHeight/2);
                Label(g,i==0?Ui.T("Вы","You"):people[i].Name,new Rectangle(44,y,148,RowHeight),13,i==0?Gold:Mint,true);
                string area=people[i].Area;
                if (String.IsNullOrEmpty(area)) area=Ui.T("Загрузка локации…","Loading area…");
                else if (locations[i]==null) area=Ui.T("Вне карты · ","Off map · ")+area;
                else if (locations[i].Whole!=null) area=locations[i].DisplayName;
                Label(g,area,new Rectangle(AreaColumn,y,Width-AreaColumn-28,RowHeight),12.5f,locations[i]==null?Muted:Text,false,StringAlignment.Far);
            }
            var legend=g.Save();
            g.TranslateTransform(ExtraWidth,0);
            DrawLegend(g);
            g.Restore(legend);
            using(var edge=new Pen(Line,2)) g.DrawRectangle(edge,0,0,Width,Height);
            using(var grip=new Pen(GripHover?Gold:Mint,2))
                for(int d=10;d<=20;d+=5)
                    g.DrawLine(grip,Width-d,Height-5,Width-5,Height-d);
            g.Restore(state);
        }
    }
}

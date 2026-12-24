using System;
using System.Collections.Generic;
using System.Drawing;

namespace NwnParty
{
    // Logical pixels. Window DPI, game resolution and atlas zoom are independent.
    internal sealed partial class AtlasView
    {
        internal const int BaseWidth=552, Header=89, BaseMapHeight=352, Info=34, RowHeight=34;
        internal const int Bands=Header+Info+RowHeight+6, MinMapHeight=300;
        internal int Width {get; private set;}
        // Collapsing the itinerary lends its rows to the canvas. Window size,
        // placement and the saved resize preference still use the same height.
        int baseMapHeight;
        internal int MapHeight {get {return baseMapHeight+foldedHeight;}}
        int ExtraWidth {get {return Width-BaseWidth;}}
        internal Point HeaderPoint(Point p) { return new Point(p.X-ExtraWidth,p.Y); }
        internal static readonly Rectangle SearchBar=new Rectangle(13,49,215,31);
        internal Rectangle SearchBox {get {return new Rectangle(SearchBar.X,SearchBar.Y,SearchBar.Width+ExtraWidth,SearchBar.Height);}}
        internal static readonly Rectangle KeyButton=new Rectangle(130,11,71,28);
        internal bool SearchShortcut;
        internal Rectangle Canvas {get {return new Rectangle(0,Header,Width,MapHeight);}}
        PointF Middle {get {return new PointF(Width/2f,Header+MapHeight/2f);}}
        internal Rectangle ResizeGrip {get {return new Rectangle(Width-25,Height-25,25,25);}}
        internal bool GripHover;
        static readonly Rectangle[] Buttons={
            new Rectangle(209,8,86,34),new Rectangle(295,8,94,34),
            new Rectangle(396,9,29,32),new Rectangle(467,9,29,32),new Rectangle(508,9,31,32)};
        internal readonly Atlas Map=new Atlas();
        readonly List<WorldMember> people=new List<WorldMember>();
        readonly List<Site> locations=new List<Site>();
        readonly List<RectangleF> badges=new List<RectangleF>();
        readonly List<KeyValuePair<RectangleF,Site>> hits=new List<KeyValuePair<RectangleF,Site>>();
        internal enum Mode { Initial, Group, All, Free }
        internal struct ViewState
        {
            internal Mode Mode;
            internal PointF Center;
            internal float Zoom;
            internal Site Goal;
            internal string PreferredAlly;
            internal Travel Extra;
        }
        Mode mode;
        PointF center;
        internal float Zoom {get; private set;}
        int first,hoverButton=-1,hoverRow=-1;
        Site hover,previewSite;
        const int VisibleRows=6,AreaColumn=198;
        int rowLimit=VisibleRows;
        int RosterRows { get {return HideParty?1:Math.Min(VisibleRows,Math.Max(1,people.Count));} }
        int Rows {get {return Math.Min(rowLimit,RosterRows);}}
        int RosterTop {get {return Canvas.Bottom+Info+RouteHeight;}}
        internal int Height {get {return RosterTop+Rows*RowHeight+6;}}
        internal int ExtraHeight {get {return (Rows-1)*RowHeight+FullRouteHeight;}}
        const int MaxRouteHeight=TitleHeight+ChoiceHeight+(MaxSteps-1)*StepHeight+5;
        internal int ReservedHeight {get {return (Rows-1)*RowHeight+MaxRouteHeight;}}
        internal int LayoutHeight {get {return Bands+baseMapHeight+ReservedHeight;}}
        internal int BaseLayoutHeight {get {return Bands+BaseMapHeight+(RosterRows-1)*RowHeight+MaxRouteHeight;}}
        internal string HotKey="Ctrl+M";

        // Store the size without transient route/party rows, in units of the tray preset.
        // This keeps the same map area when a route is added or a party member leaves.
        internal Size PreferredSize;
        internal int InterfaceScale; // 0 keeps the original automatic sizing.
        const float MinRatio=.70f;
        const int Shortest=Bands+MinMapHeight;
        internal const int MinLayoutHeight=Shortest+MaxRouteHeight;
        float baseScale=1;

        internal void ReadSize(int width,int height)
        {
            PreferredSize=width>=BaseWidth*MinRatio && height>=Shortest*MinRatio && width<=16384 && height<=16384
                ? new Size(width,height) : Size.Empty;
        }

        internal void RequestSize(Size pixels)
        {
            RequestPixels(pixels.Width,pixels.Height);
        }

        void RequestPixels(float width,float height)
        {
            float w=width/baseScale,h=height/baseScale;
            float ratio=Math.Max(MinRatio,Math.Min(1,Math.Min(w/BaseWidth,h/(Shortest+ExtraHeight))));
            PreferredSize=new Size(Math.Max((int)Math.Ceiling(BaseWidth*MinRatio),(int)Math.Round(w)),
                Math.Max((int)Math.Ceiling(Shortest*MinRatio),(int)Math.Round(h-ExtraHeight*ratio)));
        }

        internal void KeepVisibleSize(float scale)
        {
            if (InterfaceScale!=0)
            {
                RequestPixels(Width*scale,Height*scale);
                return;
            }
            // Use the unrounded canvas size so saving can't add a pixel to the other axis.
            float ratio=scale/baseScale;
            PreferredSize=new Size((int)Math.Round(Width*ratio),(int)Math.Round((Bands+baseMapHeight)*ratio));
        }

        internal float FitInterface(Size available)
        {
            return Math.Min(InterfaceScale/100f,Math.Min((float)available.Width/BaseWidth,
                (float)available.Height/MinLayoutHeight));
        }

        internal float Arrange(float preset,Size available)
        {
            baseScale=preset;
            // Work out the requested window in pixels using the same preset and
            // stored dimensions in both modes. Only the logical viewport changes.
            Size target=PreferredSize.IsEmpty?new Size(BaseWidth,Bands+BaseMapHeight):PreferredSize;
            float ratio=Math.Min(1,Math.Min((float)target.Width/BaseWidth,(float)target.Height/Shortest));
            float scale=InterfaceScale==0?preset*ratio:FitInterface(available);
            int space=(int)(available.Height/scale+.0001f);
            // Scroll the roster before reducing a manually selected scale.
            int limit=InterfaceScale==0?VisibleRows:Math.Min(VisibleRows,1+Math.Max(0,space-MinLayoutHeight)/RowHeight);
            if (rowLimit!=limit)
            {
                rowLimit=limit;
                first=Math.Max(0,Math.Min(first,people.Count-Rows));
                ClearHover();
            }
            int width=(int)Math.Round(InterfaceScale==0?target.Width/ratio:target.Width*preset/scale);
            int height=InterfaceScale==0?(int)Math.Round(target.Height/ratio):
                (int)Math.Round((target.Height+ExtraHeight*ratio)*preset/scale)-ExtraHeight;
            width=Math.Min(width,(int)(available.Width/scale+.0001f));
            height=Math.Min(height,space-ReservedHeight);
            ResizeCanvas(Math.Max(BaseWidth,width),Math.Max(MinMapHeight,height-Bands));
            return scale;
        }

        internal MapEvents Events;
        public AtlasView() { Events=new MapEvents(Map); ResizeCanvas(BaseWidth,BaseMapHeight); SetLayers(Layer.None); }

        internal void ResizeCanvas(int width,int height)
        {
            if (width==Width && height==baseMapHeight) return;
            Width=width;
            baseMapHeight=height;
            ClearHover();
            if (mode==Mode.All || mode==Mode.Initial) FitBox(RectangleF.Empty);
            else Clamp();
        }

        internal ViewState SaveView()
        {
            return new ViewState { Mode=mode, Center=center, Zoom=Zoom, Goal=Goal, PreferredAlly=preferredAlly, Extra=selectedExtra };
        }

        internal void RestoreView(ViewState state)
        {
            SelectGoal(state.Goal,state.PreferredAlly);
            selectedExtra=state.Extra;
            for(int i=1;i<choices.Count;i++) if (choices[i].Extra==selectedExtra) UseChoice(i);
            mode=state.Mode;
            if (state.Zoom==0) FitBox(RectangleF.Empty);
            else
            {
                center=state.Center;
                Zoom=state.Zoom;
                Clamp();
            }
        }

        internal void ChooseResult(Site site,bool preview)
        {
            if (!preview) { SelectGoal(site); return; }
            ClearHover();
            if (!site.IsHub) { FocusSite(site); return; }
            // Explicit "Show" preview for a hub with several separate exits.
            mode=Mode.Free;
            RectangleF box=RectangleF.Empty;
            foreach(var exit in site.Links)
                box=box.IsEmpty ? exit.Place.Rect : RectangleF.Union(box,exit.Place.Rect);
            FitBox(box);
            previewSite=site;
        }

        internal bool Update(List<WorldMember> sample)
        {
            bool same=sample.Count==people.Count;
            for(int i=0;same && i<people.Count;i++)
                same=people[i].Name==sample[i].Name && people[i].Area==sample[i].Area && people[i].Side==sample[i].Side;
            if (same)
            {
                bool repaint=false;
                for(int i=1;i<people.Count;i++)
                    if (people[i].Portrait!=sample[i].Portrait) { people[i]=sample[i]; repaint=true; }
                return repaint;
            }
            Site previous=Origin;
            people.Clear(); locations.Clear(); hits.Clear(); badges.Clear();
            foreach(var m in sample) { people.Add(m); locations.Add(Map.Locate(m)); }
            Map.SetAllies(people,locations);
            // An uncharted area has no known roads, but J still works there.
            outside=people.Count>0 && locations[0]==null && !String.IsNullOrWhiteSpace(people[0].Area)
                ? new Site(RectangleF.Empty,"hub",people[0].Area) : null;
            first=Math.Min(first,people.Count-Rows);
            first=Math.Max(0,first);
            // Even a disabled leader potion can be part of a suggested route.
            if (Goal!=null)
            {
                // Don't ask for the same potion again after a jump. A later
                // portal on the selected route may still need a one-off override.
                if (selectedExtra!=Travel.None && Path.Count>1 && Path[1].Place==Origin)
                    selectedExtra=Map.MissingOptions(Path,2);
                int scroll=Offset;
                var old=Path;
                Recalculate();
                if (previous==Origin && old.Count==Path.Count && old.Count>1 && old[1]==Path[1])
                    ScrollRoute(scroll);
            }
            // Frame the first known position once. Later updates move the pins, not the view.
            if (mode==Mode.Initial && locations.Exists(site=>site!=null)) Fit(false);
            if (Follow && previous!=Origin) FollowOrigin();
            ClearHover();
            return true;
        }

        float FitScale(RectangleF r)
        {
            return Math.Min((Width-64)/r.Width,(MapHeight-64)/r.Height);
        }

        internal void Fit(bool whole)
        {
            mode=whole?Mode.All:Mode.Group;
            var box=RectangleF.Empty;
            if (!whole)
                foreach(Site site in locations)
                    if (site!=null && !site.IsHub) box=box.IsEmpty ? site.Rect : RectangleF.Union(box,site.Rect);
            if (!whole && Origin!=null && Origin.IsHub)
                foreach(var link in Origin.Links) box=box.IsEmpty ? link.Place.Rect : RectangleF.Union(box,link.Place.Rect);
            FitBox(box);
        }

        void FitBox(RectangleF box)
        {
            previewSite=null;
            if (box.IsEmpty) box=Map.Bounds;
            center=new PointF(box.X+box.Width/2,box.Y+box.Height/2);
            Zoom=Math.Min(1.22f,FitScale(box));
            Clamp();
        }

        static float Axis(float p,float low,float high,float half)
        {
            if (high-low<=2*half) return (high+low)/2;
            return Math.Max(low+half,Math.Min(high-half,p));
        }

        PointF Clamped(PointF point)
        {
            float margin=32/Zoom;
            return new PointF(Axis(point.X,Map.Bounds.Left-margin,Map.Bounds.Right+margin,Width/(2*Zoom)),
                Axis(point.Y,Map.Bounds.Top-margin,Map.Bounds.Bottom+margin,MapHeight/(2*Zoom)));
        }

        void Clamp()
        {
            hits.Clear(); badges.Clear();
            center=Clamped(center);
        }

        internal PointF Screen(PointF world)
        {
            return new PointF(Middle.X+(world.X-center.X)*Zoom,Middle.Y+(world.Y-center.Y)*Zoom);
        }
        internal PointF World(PointF point)
        {
            return new PointF((point.X-Middle.X)/Zoom+center.X,(point.Y-Middle.Y)/Zoom+center.Y);
        }
        RectangleF Box(Site site)
        {
            var p=Screen(site.Rect.Location);
            return new RectangleF(p.X,p.Y,site.Rect.Width*Zoom,site.Rect.Height*Zoom);
        }

        internal bool ZoomAt(PointF point,float multiplier)
        {
            float next=Math.Max(FitScale(Map.Bounds),Math.Min(3.2f,Zoom*multiplier));
            bool wasFree=mode==Mode.Free;
            mode=Mode.Free;
            if (next==Zoom) return !wasFree;
            var fixedPoint=World(point);
            Zoom=next;
            center=new PointF(fixedPoint.X-(point.X-Middle.X)/Zoom,fixedPoint.Y-(point.Y-Middle.Y)/Zoom);
            Clamp();
            return true;
        }

        internal bool Pan(float dx,float dy)
        {
            var next=Clamped(new PointF(center.X-dx/Zoom,center.Y-dy/Zoom));
            if (mode==Mode.Free && next==center) return false;
            mode=Mode.Free;
            center=next;
            hits.Clear(); badges.Clear();
            return true;
        }

        internal bool Wheel(Point point,int delta)
        {
            if (ScrollBattle(point,delta)) return true;
            bool refresh=false;
            if (!HideParty && point.Y>=RosterTop && people.Count>Rows)
            {
                int previous=first;
                first=Math.Max(0,Math.Min(people.Count-Rows,first-Math.Sign(delta)));
                refresh=previous!=first;
            }
            else if (!HideSteps && Goal!=null && point.Y>=RouteTop && point.Y<RosterTop)
            {
                int previous=Offset;
                ScrollRoute(-Math.Sign(delta));
                refresh=previous!=Offset;
            }
            else if (Canvas.Contains(point))
                refresh=ZoomAt(point,delta>0 ? 1.33f : 1/1.33f);
            return Hover(point) || refresh;
        }

        int RowAt(Point p)
        {
            int y=p.Y-RosterTop;
            int i=first+y/RowHeight;
            return y>=0 && y<Rows*RowHeight && i<people.Count ? i : -1;
        }

        // The mouse can cross hundreds of pixels without leaving a single
        // tile. Avoid allocating predicates and closures on every move.
        int HeaderButtonAt(Point point)
        {
            Point local=HeaderPoint(point);
            for(int i=0;i<Buttons.Length;i++) if (Buttons[i].Contains(local)) return i;
            if (KeyButton.Contains(point)) return KeyAction;
            if (SearchBox.Contains(point)) return SearchAction;
            if (LegendButton.Contains(local)) return FilterAction;
            if (FactionButton.Contains(local)) return FactionAction;
            if (Compass.Contains(point)) return CenterAction;
            if (Layers!=Layer.None && MatchList.Contains(point)) return ListAction;
            if (HasSteps && StepsButton.Contains(point)) return StepsAction;
            if (Goal!=null && Overview.Contains(point)) return OverviewAction;
            if (Goal!=null && Clear.Contains(point)) return ClearAction;
            int choice=ChoiceAt(point);
            if (choice>=0) return ChoiceAction+choice;
            return -1;
        }
        int BadgeAt(Point point)
        {
            for(int i=badges.Count-1;i>=0;i--) if (badges[i].Contains(point)) return i;
            return -1;
        }
        Site SiteAt(Point point)
        {
            // Overlapping labels are picked in reverse drawing order.
            for(int i=hits.Count-1;i>=0;i--)
                if (hits[i].Key.Contains(point)) return hits[i].Value;
            var world=World(point);
            foreach(var site in Map.Sites) if (site.Rect.Contains(world)) return site;
            return null;
        }
        internal bool Hover(Point point)
        {
            int row=RowAt(point);
            int step=StepAt(point);
            int button=HeaderButtonAt(point);
            Site site=step>=0?Path[step].Place:row>=0?locations[row]:null;
            if (Canvas.Contains(point))
            {
                row=BadgeAt(point);
                site=row>=0?locations[row]:SiteAt(point);
            }
            bool swordChanged=HoverBattle(site,point);
            if (!swordChanged && site==hover && hoverRow==row && hoverButton==button && hoverStep==step) return false;
            hover=site; hoverRow=row; hoverButton=button; hoverStep=step;
            return true;
        }
        internal struct PaintAreas
        {
            internal Rectangle First,Second,Footer;
        }

        internal bool PointerDamage(Point p,int wheel,float scale,out PaintAreas areas)
        {
            areas=new PaintAreas();
            Site previous=hover;
            int header=HeaderHover,previousRow=hoverRow,previousStep=hoverStep,previousButton=hoverButton;
            bool changed=wheel==0?Hover(p):Wheel(p,wheel);
            if (!changed) return false;
            if (wheel!=0 && Canvas.Contains(p))
            {
                bool footer=previousRow>=0 || hoverRow>=0 || previousStep>=0 || previousButton>=OverviewAction;
                areas.First=footer?Pixels(scale):MapPixels(scale,true);
                return true;
            }
            // A location changes the hint but not the route buttons. Scrolling
            // moves the hovered location even when the pointer stays still.
            int button=Math.Max(previousButton,hoverButton);
            int bottom=RouteTop;
            if (previousRow>=0 || hoverRow>=0 || (wheel!=0 && p.Y>=RosterTop)) bottom=Height;
            else if (previousStep>=0 || hoverStep>=0 || (wheel!=0 && p.Y>=RouteTop)) bottom=RosterTop;
            else if (button>=ChoiceAction) bottom=StepsTop;
            else if (button>=OverviewAction) bottom=RouteTop+TitleHeight;
            areas.Footer=FooterPixels(scale,bottom);
            if (previous==null && hover==null)
            {
                if (header!=HeaderHover) areas.First=new Rectangle(0,0,areas.Footer.Width,(int)Math.Floor((Header-1)*scale));
                else if (previousButton>=ChoiceAction && hoverButton>=ChoiceAction && wheel==0)
                {
                    // The title between the hint and the choices is unchanged.
                    areas.Footer=FooterPixels(scale,RouteTop);
                    areas.First=Rectangle.FromLTRB(0,(int)Math.Floor((RouteTop+TitleHeight)*scale),
                        areas.Footer.Width,(int)Math.Floor(StepsTop*scale));
                }
                return true;
            }
            // Revealing a dimmed landmark can reposition other labels on the
            // overview. Event popups and gate badges also extend beyond tiles.
            bool relayout=Zoom<.66f && Layers!=Layer.None && !NoDimming &&
                ((previous!=null && previous.Landmark) || (hover!=null && hover.Landmark));
            if (header!=HeaderHover || relayout || eventSites.Contains(previous) || eventSites.Contains(hover))
            {
                areas.First=Pixels(scale);
                areas.Footer=Rectangle.Empty;
                return true;
            }
            areas.First=HighlightPixels(previous,previousRow,scale);
            if (previous==hover && previousRow==hoverRow) return true;
            var next=HighlightPixels(hover,hoverRow,scale);
            if (areas.First.IsEmpty) areas.First=next;
            else if (!next.IsEmpty)
            {
                // A teleport can put consecutive steps on opposite sides of the
                // map. Avoid repainting the entire span between distant tiles.
                var both=Rectangle.Union(areas.First,next);
                int covered=areas.First.Width*areas.First.Height+next.Width*next.Height;
                if (both.Width*both.Height>3*covered) areas.Second=next;
                else areas.First=both;
            }
            return true;
        }

        Rectangle HighlightPixels(Site site,int row,float scale)
        {
            if (site==null) return Rectangle.Empty;
            var box=Box(site);
            // Stacked portraits can sit several rows outside their tile.
            if (row>0 && row<badges.Count && !badges[row].IsEmpty) box=RectangleF.Union(box,badges[row]);
            box.Inflate(8,8);
            return Rectangle.Intersect(Pixels(scale),Rectangle.FromLTRB((int)Math.Floor(box.Left*scale),
                (int)Math.Floor(box.Top*scale),(int)Math.Ceiling(box.Right*scale),(int)Math.Ceiling(box.Bottom*scale)));
        }
        internal void ClearHover()
        {
            hover=null; hoverRow=-1; hoverButton=-1; hoverStep=-1;
            HoverBattle(null,Point.Empty);
        }

        // The badge and name select a destination. The area column previews it.
        internal bool IsPartyTarget(Point p)
        {
            if (Canvas.Contains(p)) return BadgeAt(p)>0;
            int row=RowAt(p);
            return p.X>=0 && p.X<AreaColumn && row>0 && locations[row]!=null;
        }

        internal bool Click(Point p)
        {
            int button=HeaderButtonAt(p);
            if (button==4) return true;
            if (button==StepsAction) { SetHiddenSteps(!HideSteps); return false; }
            if (button==CenterAction)
            {
                if (Origin==outside) return false;
                if (Origin!=null && !Origin.IsHub) { Zoom=Math.Max(Zoom,1.22f); previewSite=null; FollowOrigin(); }
                else if (Origin!=null) Fit(false);
                return false;
            }
            if (button!=2 && button!=3) previewSite=null;
            if (button==0 || button==1) { if (button==0 && HideParty) SetHiddenParty(false); Fit(button==1); }
            else if (button==2 || button==3) ZoomAt(Middle,button==3 ? 1.33f : 1/1.33f);
            else if (Goal!=null && p.Y>=RouteTop && p.Y<RosterTop)
            {
                ClickRoute(p);
                ClearHover();
                return false;
            }
            else
            {
                Hover(p);
                if (hover!=null)
                {
                    if (Canvas.Contains(p) || IsPartyTarget(p)) SelectGoal(hover,hoverRow>0?people[hoverRow].Name:null);
                    else FocusSite(hover);
                    ClearHover();
                    return false;
                }
            }
            Hover(p);
            return false;
        }
    }
}

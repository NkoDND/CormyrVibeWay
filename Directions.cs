using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NwnParty
{
    internal sealed partial class AtlasView
    {
        const int TitleHeight=36,StepHeight=27,MaxSteps=5;
        int RouteTop {get {return Canvas.Bottom+Info;}}
        Rectangle Overview {get {return new Rectangle(Width-169,RouteTop+5,82,26);}}
        Rectangle Clear {get {return new Rectangle(Width-80,RouteTop+5,67,26);}}
        static readonly Color Purple=C(0xd0a6ff),GoalColor=C(0xff9473);
        internal Site Goal {get; private set;}
        string preferredAlly;
        internal List<Step> Path {get; private set;}
        internal int Offset {get; private set;}
        readonly HashSet<Site> onPath=new HashSet<Site>();
        readonly HashSet<Site> portals=new HashSet<Site>();
        internal string CityPortal { get; private set; }
        internal string LairHint
        {
            get
            {
                if (Origin==Map.Lair) return Ui.T("Определяю сторону Giants Lair 1…","Locating you in Giants Lair 1…");
                if (Path==null || Path.Count<2 || Path[1].LairDoor==LairSide.Unknown) return null;
                if (Origin==Map.LairUpper)
                    return Path[1].LairDoor==LairSide.West?
                        Ui.T("На юг через левый выход в Giants Lair 1","Take the left southern exit to Giants Lair 1"):
                        Ui.T("На юг через правый выход в Giants Lair 1","Take the right southern exit to Giants Lair 1");
                if (Path.Count>=3 && Path[2].LairDoor!=LairSide.Unknown)
                    return Path[2].LairDoor==LairSide.West?
                        Ui.T("На север в Giants Lair 2, затем через левый выход","North to Giants Lair 2, then take the left exit"):
                        Ui.T("На север в Giants Lair 2, затем через правый выход","North to Giants Lair 2, then take the right exit");
                return null;
            }
        }
        internal string CityHint
        {
            get
            {
                if (Path==null || Path.Count<2) return null;
                if (Path[1].Potion==PotionKind.Leader)
                    return Ui.T("Если нужно, передайте корону → ","Pass the crown if needed → ")+Path[1].Ally;
                if (Path[1].Potion!=PotionKind.None) return Path[1].Instruction;
                if (Path[1].Stargate!=0)
                    return "J  →  Stargates Menu  →  Stargate "+Path[1].Stargate;
                switch (Path[1].Passage)
                {
                    case CityPassage.CastleToApproach: return Ui.T("Прямой выход через дверь у сокровищницы","Direct exit through the door by the treasury");
                    case CityPassage.CastleToCore: return CityPortal==null?
                        Ui.T("Иди к северным воротам замка","Go to the north castle gate"):Ui.T("Розовый портал ведёт на третью линию обороны","Take the pink portal to the Third Defence Line");
                    case CityPassage.CoreToApproach: return CityPortal==null?
                        Ui.T("Иди к воротам в Approach","Head to the gate to Approach"):Ui.T("Через портал на первую линию, затем к воротам","Take the portal to the first line, then head to the gate");
                    default: return null;
                }
            }
        }

        internal bool SetCityCue(Guidance cue)
        {
            string label=null;
            if (cue!=null && Path!=null && Path.Count>1)
            {
                if (Path[1].Passage==CityPassage.CastleToCore && cue.Target.Kind==MarkKind.ThirdLine)
                    label="Third Defence Line";
                if (Path[1].Passage==CityPassage.CoreToApproach && cue.Target.Kind==MarkKind.ToFirstLine)
                    label="To First Defence Line";
            }
            if (CityPortal==label) return false;
            CityPortal=label;
            return true;
        }
        int hoverStep=-1;
        Site outside;
        internal Site Origin {get {return locations.Count==0 ? null : locations[0] ?? (Map.CanJump(MyFaction)?outside:null);}}
        int StepCount {get {return Math.Max(1,Math.Min(MaxSteps,Path.Count));}}
        int RouteHeight {get {return Goal==null?0:TitleHeight+StepCount*StepHeight+5;}}

        internal void SelectGoal(Site site,string ally=null)
        {
            if (mode==Mode.Initial) mode=Mode.Free;
            previewSite=null;
            Goal=site;
            preferredAlly=ally;
            Recalculate();
            ClearHover();
        }
        void Recalculate()
        {
            Offset=0;
            CityPortal=null;
            Path=Map.Shortest(Origin,Goal,MyFaction,preferredAlly);
            onPath.Clear(); portals.Clear();
            for(int i=0;i<Path.Count;i++)
            {
                var step=Path[i];
                onPath.Add(step.Place);
                if (step.Via==Move.Portal || step.Via==Move.Exit) portals.Add(step.Place);
                if (step.Via==Move.Portal || step.Via==Move.Enter) portals.Add(Path[i-1].Place);
            }
        }
        void FitRoute()
        {
            mode=Mode.Free;
            RectangleF box=Goal==null?RectangleF.Empty:Goal.Rect;
            foreach(var step in Path)
            {
                if (!step.Place.IsHub) box=box.IsEmpty?step.Place.Rect:RectangleF.Union(box,step.Place.Rect);
                if (step.Line!=null)
                    foreach(var p in step.Line) box=RectangleF.Union(box,new RectangleF(p,new SizeF(1,1)));
            }
            if (box.IsEmpty && Goal!=null && Goal.IsHub)
                foreach(var exit in Goal.Links)
                    box=box.IsEmpty ? exit.Place.Rect : RectangleF.Union(box,exit.Place.Rect);
            FitBox(box);
        }
        void FocusSite(Site site)
        {
            previewSite=site;
            if (site.IsHub || Box(site).IntersectsWith(Canvas)) return;
            mode=Mode.Free;
            center=site.Center;
            Clamp();
        }
        int StepAt(Point p)
        {
            if (Goal==null || p.Y<RouteTop+TitleHeight || p.Y>=RosterTop-5 ||
                (Path.Count>MaxSteps && p.X>=Width-35)) return -1;
            int i=Offset+(p.Y-RouteTop-TitleHeight)/StepHeight;
            return i<Path.Count?i:-1;
        }
        void ScrollRoute(int delta)
        {
            Offset=Math.Max(0,Math.Min(Path.Count-MaxSteps,Offset+delta));
        }
        void ClickRoute(Point p)
        {
            if (Clear.Contains(p)) SelectGoal(null);
            else if (Overview.Contains(p)) { Offset=0; FitRoute(); }
            else if (p.Y>=RouteTop+TitleHeight && Path.Count>MaxSteps && p.X>=Width-35)
                ScrollRoute(p.Y<RouteTop+TitleHeight+MaxSteps*StepHeight/2 ? -1:1);
            else
            {
                int step=StepAt(p);
                if (step>=0) FocusSite(Path[step].Place);
            }
        }

        // Only the Castle beam crosses an area boundary. The first-line
        // shortcut still ends at a walking exit from City Core.
        bool CastleJump(Step step)
        {
            return CityPortal!=null && step.Passage==CityPassage.CastleToCore && step==Path[1];
        }

        void DrawWalks(Graphics g)
        {
            if (Goal==null) return;
            using (var halo=new Pen(Color.FromArgb(95,Gold),7))
            using (var ink=new Pen(Gold,2.7f))
            {
                ink.LineJoin=halo.LineJoin=LineJoin.Round;
                if (Zoom>.7f) ink.EndCap=LineCap.ArrowAnchor;
                foreach (var step in Path)
                {
                    if (step.Line==null || CastleJump(step)) continue;
                    var points=Array.ConvertAll(step.Line,Screen);
                    g.DrawLines(halo,points); g.DrawLines(ink,points);
                }
            }
        }
        // Clip the projected portal line to each free part of a tile. Only
        // the portion inside that part needs to displace its caption.
        struct JumpLine
        {
            internal PointF From,To;
            static bool Limit(float start,float delta,float lo,float hi,ref float first,ref float last)
            {
                if (Math.Abs(delta)<.0001f) return start>=lo && start<=hi;
                float a=(lo-start)/delta,b=(hi-start)/delta;
                first=Math.Max(first,Math.Min(a,b));
                last=Math.Min(last,Math.Max(a,b));
                return first<=last;
            }
            internal bool Clip(RectangleF area,out RectangleF bounds)
            {
                bounds=RectangleF.Empty;
                float first=0,last=1,dx=To.X-From.X,dy=To.Y-From.Y;
                if (!Limit(From.X,dx,area.Left,area.Right,ref first,ref last) ||
                    !Limit(From.Y,dy,area.Top,area.Bottom,ref first,ref last)) return false;
                bounds=RectangleF.FromLTRB(From.X+Math.Min(first*dx,last*dx),From.Y+Math.Min(first*dy,last*dy),
                    From.X+Math.Max(first*dx,last*dx),From.Y+Math.Max(first*dy,last*dy));
                return true;
            }
        }
        readonly List<JumpLine> jumpLines=new List<JumpLine>();

        bool NearJump(RectangleF rect)
        {
            RectangleF bounds;
            rect.Inflate(2.5f,2.5f);
            foreach(var jump in jumpLines)
                if (jump.Clip(rect,out bounds)) return true;
            return false;
        }

        void DrawJumps(Graphics g)
        {
            jumpLines.Clear();
            if (Goal==null) return;
            using(var basePen=new Pen(Color.FromArgb(205,Ink),5))
            using(var jump=new Pen(Purple,2.5f))
            {
                jump.DashPattern=new[]{3f,2.5f};
                for(int i=1;i<Path.Count;i++)
                {
                    var step=Path[i];
                    if (step.Via!=Move.Exit && step.Via!=Move.Portal && !CastleJump(step)) continue;
                    int from=step.Via==Move.Exit ? i-2:i-1;
                    if (from<0) continue; // Already inside the hub.
                    if (Path[from].Place.IsHub || step.Place.IsHub) continue;
                    RectangleF a=Box(Path[from].Place), b=Box(step.Place);
                    PointF start=Boundary(a,b.Location+new SizeF(b.Width/2,b.Height/2));
                    PointF end=Boundary(b,a.Location+new SizeF(a.Width/2,a.Height/2));
                    if (Zoom<.66f) jumpLines.Add(new JumpLine{From=start,To=end});
                    g.DrawLine(basePen,start,end); g.DrawLine(jump,start,end);
                    using(var fill=new SolidBrush(Purple))
                    {
                        g.FillEllipse(fill,start.X-3,start.Y-3,6,6);
                        double rad=Math.Atan2(end.Y-start.Y,end.X-start.X);
                        float x=(float)Math.Cos(rad),y=(float)Math.Sin(rad);
                        g.FillPolygon(fill,new[]{end,new PointF(end.X-9*x+5*y,end.Y-9*y-5*x),
                            new PointF(end.X-9*x-5*y,end.Y-9*y+5*x)});
                    }
                }
            }
        }
        static PointF Boundary(RectangleF r,PointF toward)
        {
            float x=r.X+r.Width/2,y=r.Y+r.Height/2;
            float dx=toward.X-x,dy=toward.Y-y;
            float t=.5f/Math.Max(.001f,Math.Max(Math.Abs(dx)/r.Width,Math.Abs(dy)/r.Height));
            return new PointF(x+t*dx,y+t*dy);
        }
        void DrawDestination(Graphics g,List<RectangleF> taken)
        {
            if (Goal==null) return;
            Site destination=Goal;
            if (Goal.IsHub)
            {
                if (Path.Count<2 || Path[Path.Count-1].Instant) return;
                destination=Path[Path.Count-2].Place;
            }
            RectangleF b=Box(destination);
            if (!b.IntersectsWith(Canvas)) return;
            float x=Math.Min(Width-18,Math.Max(8,b.Right-5));
            float y=Math.Max(Header+20,Math.Min(Canvas.Bottom-5,b.Top+4));
            using(var pole=new Pen(GoalColor,2))
            using(var cloth=new SolidBrush(GoalColor))
            using(var outline=new Pen(Ink,2))
            {
                var flag=new[]{new PointF(x,y-18),new PointF(x+15,y-13),new PointF(x,y-7)};
                g.DrawPolygon(outline,flag); g.FillPolygon(cloth,flag);
                g.DrawLine(pole,x,y-18,x,y);
            }
            var hit=new RectangleF(x-2,y-19,18,19);
            taken.Add(hit);
            hits.Add(new KeyValuePair<RectangleF,Site>(hit,destination));
        }
        static string CountText(int n)
        {
            if (Ui.English) return n+(n==1?" step":" steps");
            string unit=(n%100>=11 && n%100<=14) ? "переходов" :
                n%10==1 ? "переход" : n%10>=2 && n%10<=4 ? "перехода" : "переходов";
            return n+" "+unit;
        }
        void DrawSteps(Graphics g)
        {
            int y=RouteTop;
            using(var bg=new SolidBrush(C(0x101d2c))) g.FillRectangle(bg,0,y,Width,RouteHeight);
            string count=Path.Count==0?Ui.T("Цель","Goal"):Path.Count==1?Ui.T("Вы у цели","Arrived"):CountText(Path.Count-1);
            Label(g,count+"  ·  "+Goal.DisplayName,new Rectangle(13,y,Width-187,TitleHeight),13,Gold,true);
            Panel(g,Overview,C(0x183540),C(0x2d6466),5,1);
            Label(g,Ui.T("Весь путь","Full route"),Overview,12,Mint,true,StringAlignment.Center);
            Panel(g,Clear,C(0x202e3e),Line,5,1);
            Label(g,Ui.T("Сброс","Clear"),Clear,12,Text,false,StringAlignment.Center);
            y+=TitleHeight;
            if (Path.Count==0)
            {
                Label(g,Origin==Map.Lair?LairHint:people.Count==0?Ui.T("Ожидание данных локации…","Waiting for area data…"):
                    Origin!=null && Origin!=outside?Ui.T("Путь недоступен. Проверь настройки маршрута в трее.","No route. Check route settings in the tray."):
                    Ui.T("Текущая локация вне схемы. Путь появится при возвращении.","Off map. Directions will resume when you return."),
                    new Rectangle(13,y,Width-25,StepHeight),12,Muted);
                return;
            }
            bool scroll=Path.Count>MaxSteps;
            int edge=scroll?Width-36:Width-6;
            if (scroll)
            {
                int mid=y+StepCount*StepHeight/2;
                int last=y+StepCount*StepHeight;
                using(var pen=new Pen(Line,3)) g.DrawLine(pen,Width-19,y+26,Width-19,last-26);
                float len=(StepCount*StepHeight-52f)/Path.Count;
                using(var pen=new Pen(Mint,3)) g.DrawLine(pen,Width-19,y+26+len*Offset,Width-19,y+26+len*(Offset+StepCount));
                Label(g,"▲",new Rectangle(Width-36,y,34,mid-y-42),12,Offset==0?Line:Text,false,StringAlignment.Center);
                Label(g,"▼",new Rectangle(Width-36,last-25,34,25),12,Offset+StepCount==Path.Count?Line:Text,false,StringAlignment.Center);
            }
            for(int i=Offset;i<Offset+StepCount;i++,y+=StepHeight)
            {
                var step=Path[i];
                bool next=i==1;
                bool localPortal=next && CityPortal!=null;
                bool jump=localPortal || (step.Via!=Move.Walk && step.Via!=Move.Start);
                if (i==hoverStep || next)
                    using(var bg=new SolidBrush(i==hoverStep?C(0x293d53):C(0x373224)))
                        g.FillRectangle(bg,5,y,edge-5,StepHeight);
                string tag=step.Stargate!=0?"J → Stargate "+step.Stargate:
                    step.Potion==PotionKind.Leader?Ui.T("Зелье к лидеру","Leader potion"):
                    step.Potion==PotionKind.City?Ui.T("Бутылка в город","City potion"):
                    step.Potion==PotionKind.Temple?Ui.T("Эликсир храма","Temple elixir"):
                    localPortal?Ui.T("Портал","Portal"):step.Passage==CityPassage.CastleToApproach?Ui.T("Дверь","Door"):
                    next && step.Passage!=CityPassage.None?Ui.T("Ворота","Gate"):
                    step.Via==Move.Enter?Ui.T("Вход","Enter"):step.Via==Move.Exit?Ui.T("Выход","Exit"):
                    step.Via==Move.Portal?Ui.T("Портал","Portal"):i==0?Ui.T("Вы здесь","You"):i==Path.Count-1?Ui.T("Цель","Goal"):next?Ui.T("Далее","Next"):"";
                Color ink=next?Gold:i==0?Muted:Text;
                Label(g,i==0?"◆":i.ToString(),new Rectangle(9,y,30,StepHeight),12,i==0?Gold:ink,true,StringAlignment.Center);
                string title=localPortal?step.Place.DisplayName+"  ·  "+CityPortal:step.Place.DisplayName;
                if (step.Potion==PotionKind.Leader) title=step.Ally+"  ·  "+title;
                int tagWidth=step.Potion==PotionKind.City?122:step.Potion!=PotionKind.None?108:step.Stargate!=0?98:71;
                Label(g,title,new Rectangle(43,y,edge-51-tagWidth,StepHeight),12.5f,ink,next);
                Label(g,tag,new Rectangle(edge-9-tagWidth,y,tagWidth,StepHeight),11.5f,jump?Purple:next?Gold:Muted,true,StringAlignment.Far);
            }
        }
    }
}

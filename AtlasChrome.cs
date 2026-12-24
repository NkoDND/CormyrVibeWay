using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Mark=NwnParty.AtlasStyle.Mark;

namespace NwnParty
{
    internal sealed partial class AtlasView
    {
        const int KeyAction=5,SearchAction=6,FilterAction=7,FactionAction=8,CenterAction=9,
            ListAction=10,OverviewAction=11,ClearAction=12,StepsAction=13;
        static readonly Rectangle Compass=new Rectangle(9,4,43,41);
        int pressedAction=-1;
        internal float HoverProgress=1;
        internal int HeaderHover {get {return hoverButton<=CenterAction?hoverButton:-1;}}
        internal bool HasTarget {get {return hover!=null;}}
        internal bool IsControl(Point p) {return HeaderButtonAt(p)>=0;}
        internal bool PressControl(Point p)
        {
            int target=HeaderButtonAt(p);
            if (target==pressedAction) return false;
            pressedAction=target;
            return true;
        }

        Color Surface(int id,Color normal)
        {
            if (pressedAction==id && hoverButton==id) return AtlasStyle.Field;
            return hoverButton==id?AtlasStyle.Blend(normal,AtlasStyle.Hover,id<=CenterAction?HoverProgress:1):normal;
        }

        void DrawHeader(Graphics g,float top=0)
        {
            using(var bg=new SolidBrush(Paper)) g.FillRectangle(bg,0,0,Width,Header);
            if (top<Header-5) DrawToolbar(g);
            AtlasStyle.Rule(g,1,Width-1,Header-1,Brass);
        }

        void DrawToolbar(Graphics g)
        {
            AtlasStyle.Rose(g,30,25,hoverButton==CenterAction?36+4*HoverProgress:36,hoverButton==CenterAction?Gold:Ivory);
            Label(g,"CORMYR",new Rectangle(45,7,85,20),13.3f,Ivory,true,StringAlignment.Center,true);
            Label(g,"V I B E W A Y",new Rectangle(45,24,85,16),9.7f,Text,true,StringAlignment.Center);
            Panel(g,KeyButton,Surface(KeyAction,Ink),hoverButton==KeyAction?Brass:Line,3,1);
            string[] chord=HotKey.Split('\n');
            if (chord.Length==1) Label(g,HotKey,KeyButton,HotKey.Length>8?10:11.5f,Text,true,StringAlignment.Center);
            else
            {
                Label(g,chord[0],new Rectangle(130,10,71,15),9.5f,Muted,false,StringAlignment.Center);
                Label(g,chord[1],new Rectangle(130,23,71,16),10.5f,Ivory,true,StringAlignment.Center);
            }
            if (ExtraWidth>46)
            {
                int mid=214+(ExtraWidth-18)/2;
                AtlasStyle.Rule(g,215,mid-6,25,C(0x575545));
                AtlasStyle.Rule(g,mid+6,Width-357,25,C(0x575545));
                using(var tip=new SolidBrush(Brass))
                    g.FillPolygon(tip,new[]{new Point(mid-3,25),new Point(mid,22),new Point(mid+3,25),new Point(mid,28)});
            }

            Panel(g,SearchBox,Surface(SearchAction,AtlasStyle.Field),hoverButton==SearchAction?Brass:Line,3,1);
            AtlasStyle.Icon(g,Mark.Search,30,64,16,hoverButton==SearchAction?Ivory:Muted);
            Label(g,Ui.T("Поиск локации…","Search areas…"),new Rectangle(44,49,128+ExtraWidth,31),13,Muted);
            var header=g.Save();
            g.TranslateTransform(ExtraWidth,0);
            if (SearchShortcut) Label(g,"Ctrl+F",new Rectangle(171,49,48,31),11,Muted,false,StringAlignment.Far);
            for(int i=0;i<2;i++)
            {
                bool active=i==0?mode==Mode.Group:mode==Mode.All;
                var r=Buttons[i];
                var tint=active || hoverButton==i?Ivory:Text;
                if (active || hoverButton==i)
                {
                    using(var brush=new SolidBrush(Surface(i,active?C(0x302f2a):Paper))) g.FillRectangle(brush,r);
                    int inset=active?0:(int)((1-HoverProgress)*r.Width/2);
                    AtlasStyle.Rule(g,r.Left+inset,r.Right-1-inset,41,active?Ivory:Brass);
                }
                AtlasStyle.Icon(g,i==0?Mark.Party:Mark.Map,r.Left+15,25,15,tint);
                Label(g,i==0?Ui.T("Группа","My party"):Ui.T("Вся карта","Full map"),
                    new Rectangle(r.Left+24,r.Top,r.Width-25,r.Height),12,tint,true,StringAlignment.Center);
            }
            Label(g,Math.Round(Zoom*100)+"%",new Rectangle(425,8,42,34),11.5f,Muted,false,StringAlignment.Center);
            using(var rule=new Pen(Line)) g.DrawLine(rule,502,15,502,35);
            for(int i=2;i<=4;i++)
            {
                var r=Buttons[i];
                if (hoverButton==i)
                    using(var b=new SolidBrush(Surface(i,Paper))) g.FillRectangle(b,r);
                AtlasStyle.Icon(g,i==2?Mark.Minus:i==3?Mark.Plus:Mark.Close,r.Left+r.Width/2,25,16,
                    hoverButton==i?(i==4?AtlasStyle.Warning:Ivory):Text);
            }
            bool filtered=Layers!=Layer.None;
            var filterInk=filtered || LegendOpen?Mint:Text;
            Panel(g,LegendButton,Surface(FilterAction,filtered?AtlasStyle.Verdigris:Ink),
                LegendOpen || filtered?Mint:hoverButton==FilterAction?Brass:Line,3,1);
            AtlasStyle.Icon(g,Mark.Layers,251,64,15,filterInk);
            Label(g,Ui.T("Навигация","Navigation"),new Rectangle(261,49,74,31),12,filterInk,true,StringAlignment.Center);
            DrawFactionButton(g);
            g.Restore(header);
        }

        // Animation frames touch the toolbar only. No map layout, text fitting
        // or game polling is scheduled by the transition timer.
        internal void PaintHeader(Graphics g,float scale)
        {
            var state=g.Save();
            using(var baseInk=new SolidBrush(Ink)) g.FillRectangle(baseInk,g.ClipBounds);
            g.ScaleTransform(scale,scale);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            DrawHeader(g);
            DrawFrame(g);
            g.Restore(state);
        }

        string ControlHint()
        {
            switch(hoverButton)
            {
                case 0: return Ui.T("Показать всех сопартийцев на карте","Fit all party members on the map");
                case 1: return Ui.T("Показать все локации Кормира","Fit the whole realm on the map");
                case 2: return Ui.T("Отдалить карту","Zoom out");
                case 3: return Ui.T("Приблизить карту","Zoom in");
                case 4: return Ui.T("Скрыть карту. Вернуть её можно клавишей ","Hide map. Reopen with ")+HotKey.Replace("\n","+");
                case CenterAction: return Origin==null || Origin==outside?Ui.T("Текущая локация неизвестна","Current area unknown"):
                    Ui.T("Вернуться к своей позиции","Centre on your position");
                case KeyAction: return Ui.T("Изменить горячую клавишу карты","Change the map hotkey");
                case SearchAction: return Ui.T("Enter — маршрут, Ctrl+Enter — показать на карте","Enter to route, Ctrl+Enter to preview");
                case FilterAction: return Ui.T("Подсветка локаций, группа и видимость карты","Area filters, party and opacity");
                case FactionAction: return Ui.T("Фракция определяет доступные городские порталы","Your faction determines available city portals");
                case ListAction: return Ui.T("Открыть список подсвеченных локаций","Browse highlighted areas");
                case StepsAction: return HideSteps
                    ? Ui.T("Показать список локаций маршрута","Show the list of areas along the route")
                    : Ui.T("Скрыть список локаций маршрута","Hide the list of areas along the route");
                case OverviewAction: return Ui.T("Показать маршрут целиком","Fit every step on the map");
                case ClearAction: return Ui.T("Убрать цель и стрелку маршрута","Remove the destination and navigation arrow");
                default: return ChoiceHint();
            }
        }

        void DrawInfo(Graphics g)
        {
            int y=Canvas.Bottom;
            using(var bg=new SolidBrush(Paper)) g.FillRectangle(bg,0,y,Width,Info);
            AtlasStyle.Rule(g,1,Width-1,y,Brass);
            AtlasStyle.Rule(g,1,Width-1,y+Info-1,Line);
            bool showList=Layers!=Layer.None && !LegendOpen;
            bool paged=!HideParty && people.Count>Rows;
            int space=Width-(showList?156:paged?92:46);
            string hint=LegendOpen && legendHover==UndimButton?
                Ui.T("Сохранить яркость локаций вне списка","Keep unlisted areas at normal brightness"):
                LegendOpen?Ui.T("Выбери категории и открой список или нажми «Готово»","Select categories, then open the list or choose Done"):ControlHint();
            string detail=hover==null?"":MapLegend.Description(hover);
            bool atMarker=hover!=null && eventHints.ContainsKey(hover);
            if (atMarker) detail=eventHints[hover];
            string cue=LairHint ?? CityHint;
            bool notice=Events.Notice!="";
            var bounds=new Rectangle(34,y,space,Info);
            AtlasStyle.Icon(g,hover!=null?Mark.Pin:Goal!=null?Mark.Route:Mark.Focus,19,y+17,15,notice?Mint:Ivory);
            if (notice || hint!=null) Label(g,notice?Events.Notice:hint,bounds,12,notice?Mint:Text,notice);
            else if (detail.Length>0)
            {
                string title=hover.DisplayName;
                if (hoverRow>0) title=people[hoverRow].Name+"  ·  "+title;
                Label(g,title,new Rectangle(34,y,space,17),12,Text,true);
                Label(g,detail,new Rectangle(34,y+16,space,16),11,atMarker?Mint:MapLegend.Entry(hover.Layer).Color);
            }
            else if (Goal!=null && hover==null && hoverRow<0 && previewSite==null && cue==null &&
                (Origin==null || Origin.Owner==Faction.None || Origin.Owner==MyFaction))
            {
                using(var walk=new Pen(Gold,2))
                using(var jump=new Pen(Purple,2){DashStyle=DashStyle.Dash})
                {
                    g.DrawLine(walk,40,y+17,64,y+17);
                    g.DrawLine(jump,142,y+17,166,y+17);
                }
                Label(g,Ui.T("Пешком","Walk"),new Rectangle(71,y,68,Info),12,Text);
                Label(g,Ui.T("Телепорт","Teleport"),new Rectangle(173,y,100,Info),12,Text);
            }
            else
            {
                string note=hoverRow>0?people[hoverRow].Name+"  ·  "+people[hoverRow].Area:
                    hover!=null?hover.DisplayName:hoverRow>=0?people[hoverRow].Area:
                    previewSite!=null?Ui.T("На карте  ·  ","On map  ·  ")+previewSite.DisplayName:
                    cue!=null?cue:
                    Origin!=null && Origin.Owner!=Faction.None && MyFaction==Faction.None?
                        Ui.T("Выбери фракцию для портала ","Select your faction for the portal in ")+Factions.Name(Origin.Owner):
                    Origin!=null && Origin.Owner!=Faction.None && Origin.Owner!=MyFaction?
                        Ui.T("Портал замка доступен только для ","Castle portal restricted to ")+Factions.Name(Origin.Owner):
                    showList?Ui.T("Выбери цель на карте или в списке","Choose a highlighted area or open the list"):
                    Ui.T("Клик — маршрут     ·     Колесо — масштаб     ·     Потяни карту для обзора","Click to route     ·     Scroll to zoom     ·     Drag to pan");
                Label(g,note,bounds,12,hover!=null?Text:cue!=null?Ivory:Muted,cue!=null && hover==null);
            }
            if (showList)
            {
                var box=MatchList;
                Panel(g,box,Surface(ListAction,AtlasStyle.Verdigris),hoverButton==ListAction?Mint:C(0x40746b),3,1);
                AtlasStyle.Icon(g,Mark.List,box.Left+15,y+17,15,Mint);
                Label(g,Ui.T("Список  ·  ","List  ·  ")+MatchCount,new Rectangle(box.Left+23,y,92,Info),12,Mint,true,StringAlignment.Center);
            }
            else if (paged) Label(g,(first+1)+"–"+(first+Rows)+"/"+people.Count,new Rectangle(Width-68,y,56,Info),11,Mint,false,StringAlignment.Far);
        }

        void DrawRoster(Graphics g)
        {
            int y=RosterTop;
            if (people.Count==0)
            {
                AtlasStyle.Icon(g,Mark.Timer,25,y+17,16,Brass);
                Label(g,Ui.T("Ожидание данных локации…","Waiting for area data…"),new Rectangle(43,y,Width-74,RowHeight),13,Muted);
            }
            for(int i=first;i<first+Rows && i<people.Count;i++,y+=RowHeight)
            {
                if (i==hoverRow)
                    using(var bg=new SolidBrush(AtlasStyle.Hover)) g.FillRectangle(bg,0,y,Width,RowHeight);
                if (i>first || Goal!=null) AtlasStyle.Rule(g,13,Width-14,y,C(0x373832));
                Badge(g,i,26,y+RowHeight/2);
                Label(g,i==0?Ui.T("Вы","You"):people[i].Name,new Rectangle(44,y,148,RowHeight),13,i==0?Gold:Mint,true);
                string area=people[i].Area;
                if (String.IsNullOrEmpty(area)) area=Ui.T("Загрузка локации…","Loading area…");
                else if (locations[i]==null) area=Ui.T("Вне карты · ","Off map · ")+area;
                else if (locations[i].Whole!=null) area=locations[i].DisplayName;
                Label(g,area,new Rectangle(AreaColumn,y,Width-AreaColumn-34,RowHeight),12.5f,locations[i]==null?Muted:Text,false,StringAlignment.Far,mapFace:true);
                if (i==hoverRow && locations[i]!=null) AtlasStyle.Icon(g,Mark.Right,Width-25,y+17,11,Ivory);
            }
        }

        void DrawFrame(Graphics g)
        {
            using(var edge=new Pen(C(0x796545),1.2f)) g.DrawRectangle(edge,.5f,.5f,Width-1,Height-1);
            using(var corner=new Pen(Brass,1.3f))
            {
                g.DrawLines(corner,new[]{new Point(4,14),new Point(4,4),new Point(14,4)});
                g.DrawLines(corner,new[]{new Point(Width-4,14),new Point(Width-4,4),new Point(Width-14,4)});
                g.DrawLines(corner,new[]{new Point(4,Height-14),new Point(4,Height-4),new Point(14,Height-4)});
            }
            using(var grip=new Pen(GripHover?Gold:Brass,1.65f))
                for(int d=10;d<=20;d+=5) g.DrawLine(grip,Width-d,Height-5,Width-5,Height-d);
        }
    }
}

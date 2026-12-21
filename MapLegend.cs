using System;
using System.Drawing;
using System.Globalization;

namespace NwnParty
{
    // The bit values are stored in map.ini independently of the order of the buttons.
    [Flags]
    internal enum Layer
    {
        None=0, Temple=1, Obelisk=2, Mini=4, Advanced=8, Lesser=16, Greater=32,
        Npc=64, Rift=128, Elite=256, Portal=512,
        Empire=1024, Iron=2048, Underdark=4096, Dragon=8192,
        Outpost=Empire|Iron|Underdark|Dragon,
        Bosses=Mini|Advanced|Lesser|Greater,
        All=Temple|Obelisk|Bosses|Npc|Rift|Elite|Portal|Outpost
    }

    internal sealed class MapLegend
    {
        internal readonly Layer Id;
        internal readonly string Name;
        internal readonly Color Color;
        MapLegend(Layer id,string name,int rgb)
        {
            Id=id; Name=name; Color=Color.FromArgb(unchecked((int)0xff000000)|rgb);
        }
        internal static readonly MapLegend[] Items={
            new MapLegend(Layer.Temple,"Temple",0x9ebee8),
            new MapLegend(Layer.Obelisk,"Obelisk of Power",0x9ed58b),
            new MapLegend(Layer.Mini,"Mini Boss",0xd3dfdd),
            new MapLegend(Layer.Advanced,"Advanced Boss",0xf4e36a),
            new MapLegend(Layer.Lesser,"Lesser boss",0xffbc50),
            new MapLegend(Layer.Greater,"Greater boss",0xff9053),
            new MapLegend(Layer.Npc,"Useful NPC",0xe7cc8e),
            new MapLegend(Layer.Rift,"Dimensional Rift",0xff798e),
            new MapLegend(Layer.Elite,"Elite mobs",0xc79bf0),
            new MapLegend(Layer.Portal,"Faction portal",0x58d9ff),
            new MapLegend(Layer.Empire,"Empire",0x99fefe),
            new MapLegend(Layer.Iron,"Iron Throne",0x7456fe),
            new MapLegend(Layer.Underdark,"Underdark",0x808080),
            new MapLegend(Layer.Dragon,"Dragon Cult",0x01a591)
        };
        internal static MapLegend Entry(Layer layer)
        {
            foreach(var item in Items) if ((item.Id&layer)!=0) return item;
            return null;
        }
        internal static Layer Classify(string kind,string name,string hub,bool portal)
        {
            // Cormyr World Map 0.4.0 highlights these four in addition to the 13 grey PDF areas.
            if (name=="Giants Lair - Entrance (22-24)" || name=="Mount Erron - Thundering Halls" ||
                name=="Plungepool Caverns - Cave 2 (19)" || name=="The Storm Horns - Ogrillons 3 (20-22)")
                return Layer.Mini;
            switch(kind)
            {
                case "temple": return Layer.Temple;
                case "obelisk": return Layer.Obelisk;
                case "mini": return Layer.Mini;
                case "boss-advanced": return Layer.Advanced;
                case "boss-epic": return Layer.Lesser;
                case "boss-set": return Layer.Greater;
                case "merchant": return Layer.Npc;
                case "rift": return Layer.Rift;
                case "epic": return Layer.Elite;
            }
            foreach(var item in Items)
                if ((item.Id&Layer.Outpost)!=0 && hub=="Outpost - "+item.Name) return item.Id;
            return portal ? Layer.Portal : Layer.None;
        }

        internal static bool Matches(Site site,Layer layers,Faction faction)
        {
            if ((site.Layer&layers)==0) return false;
            return site.Layer!=Layer.Portal || faction==Faction.None ||
                Array.IndexOf(site.PortalOwners,Factions.Name(faction))>=0;
        }

        internal static string Description(Site site)
        {
            if (site.Hub!=null) return site.Hub.Name;
            if (site.Layer==Layer.Portal) return site.PortalOwners.Length==4 ?
                Ui.T("Portal Exit · Все фракции","Portal Exit · All factions") : "Portal Exit · "+String.Join(", ",site.PortalOwners);
            var item=Entry(site.Layer);
            if (item==null) return "";
            int fame;
            if (Int32.TryParse(site.Detail,out fame))
                return item.Name+" · Fame "+fame.ToString("N0",CultureInfo.InvariantCulture).Replace(',',' ');
            return item.Name+(site.Detail.Length>0?" · "+site.Detail:"");
        }
    }

    internal sealed partial class AtlasView
    {
        internal static readonly Rectangle LegendButton=new Rectangle(236,49,103,31);
        internal Rectangle MatchList {get {return new Rectangle(Width-132,Canvas.Bottom+4,119,26);}}
        static readonly Rectangle LegendBox=new Rectangle(13,86,526,345);
        static readonly Rectangle CloseLegendButton=new Rectangle(500,94,29,26);
        static readonly Rectangle AllBossButton=new Rectangle(286,94,111,26);
        static readonly Rectangle ResetLayersButton=new Rectangle(404,94,89,26);
        static readonly Rectangle AllOutpostButton=new Rectangle(24,295,111,28);
        static readonly Rectangle PartyButton=new Rectangle(24,338,249,28);
        static readonly Rectangle FollowButton=new Rectangle(279,338,249,28);
        static readonly Rectangle OpacityTrack=new Rectangle(170,378,185,29);
        static readonly Rectangle DoneButton=new Rectangle(381,377,147,34);
        readonly int[] totals=new int[MapLegend.Items.Length];
        Faction? countedFor;
        internal Layer Layers {get; private set;}
        internal bool LegendOpen {get; private set;}
        internal bool HideParty {get; private set;}
        internal bool Follow;
        internal int OpacityPercent=100;
        internal int MatchCount {get; private set;}
        Rectangle legendHover;

        internal static Rectangle LayerCell(int i)
        {
            if (i<10) return new Rectangle(24+(i%2)*255,128+(i/2)*33,249,28);
            return new Rectangle(141+(i-10)*98,295,93,28);
        }

        internal bool Highlighted(Site site) { return MapLegend.Matches(site,Layers,MyFaction); }
        internal void SetLayers(Layer layers)
        {
            Layers=layers&Layer.All;
            MatchCount=0;
            // Only faction portals depend on the character. Ticking a filter
            // changes the sum, not the set of locations in each category.
            if (countedFor!=MyFaction)
            {
                Array.Clear(totals,0,totals.Length);
                foreach(var site in Map.Sites)
                    for(int i=0;i<totals.Length;i++)
                        if (MapLegend.Matches(site,MapLegend.Items[i].Id,MyFaction)) totals[i]++;
                countedFor=MyFaction;
            }
            for(int i=0;i<totals.Length;i++)
                if ((MapLegend.Items[i].Id&Layers)!=0) MatchCount+=totals[i];
            hits.Clear(); ClearHover();
        }

        internal void SetHiddenParty(bool hide)
        {
            HideParty=hide;
            first=0; badges.Clear(); hits.Clear(); ClearHover();
        }
        internal void FollowOrigin()
        {
            if (Origin==null || Origin.IsHub) return;
            mode=Mode.Free;
            center=Origin.Center;
            Clamp();
        }
        internal void CloseLegend()
        {
            LegendOpen=false;
            legendHover=Rectangle.Empty;
        }
        internal bool PointAtLegend(Point p)
        {
            return LegendButton.Contains(HeaderPoint(p)) || (Layers!=Layer.None && MatchList.Contains(p)) ||
                (LegendOpen && LegendBox.Contains(HeaderPoint(p)));
        }
        Rectangle LegendTarget(Point p)
        {
            if (CloseLegendButton.Contains(p)) return CloseLegendButton;
            if (DoneButton.Contains(p)) return DoneButton;
            if (AllBossButton.Contains(p)) return AllBossButton;
            if (ResetLayersButton.Contains(p)) return ResetLayersButton;
            if (AllOutpostButton.Contains(p)) return AllOutpostButton;
            if (PartyButton.Contains(p)) return PartyButton;
            if (FollowButton.Contains(p)) return FollowButton;
            for(int i=0;i<totals.Length;i++)
                if (LayerCell(i).Contains(p)) return LayerCell(i);
            return Rectangle.Empty;
        }
        internal bool HoverLegend(Point p)
        {
            var target=LegendTarget(HeaderPoint(p));
            if (legendHover==target) return false;
            legendHover=target; return true;
        }
        internal Rectangle UpdateLegendHover(Point p,float scale)
        {
            Rectangle old=legendHover;
            if (!HoverLegend(p)) return Rectangle.Empty;
            Rectangle area=old.IsEmpty?legendHover:legendHover.IsEmpty?old:Rectangle.Union(old,legendHover);
            area.Offset(ExtraWidth,0);
            // Cover the antialiased borders at both the old and new positions.
            int margin=(int)Math.Ceiling(1+scale);
            var pixels=Rectangle.FromLTRB((int)Math.Floor(area.Left*scale),(int)Math.Floor(area.Top*scale),
                (int)Math.Ceiling(area.Right*scale),(int)Math.Ceiling(area.Bottom*scale));
            pixels.Inflate(margin,margin);
            return Rectangle.Intersect(MenuInterior(scale),pixels);
        }
        internal bool OpacityAt(Point p) { return LegendOpen && OpacityTrack.Contains(HeaderPoint(p)); }
        internal void SlideOpacity(int x)
        {
            double part=Math.Max(0,Math.Min(1,(x-ExtraWidth-OpacityTrack.Left)/(double)OpacityTrack.Width));
            OpacityPercent=30+5*(int)Math.Round(part*14);
        }
        void ToggleLayers(Layer ids)
        {
            SetLayers((Layers&ids)==ids ? Layers&~ids : Layers|ids);
        }
        internal bool ClickLegend(Point p)
        {
            Point original=p;
            p=HeaderPoint(p);
            if (LegendButton.Contains(p))
            {
                if (LegendOpen) CloseLegend();
                else { CloseFactions(); LegendOpen=true; }
                return true;
            }
            if (!LegendOpen) return false;
            if (!LegendBox.Contains(p) || CloseLegendButton.Contains(p) || DoneButton.Contains(p))
            {
                CloseLegend();
                // A click used to dismiss the menu must never select a destination underneath.
                return Canvas.Contains(original);
            }
            for(int i=0;i<totals.Length;i++)
                if (LayerCell(i).Contains(p)) { ToggleLayers(MapLegend.Items[i].Id); return true; }
            if (AllOutpostButton.Contains(p)) ToggleLayers(Layer.Outpost);
            else if (AllBossButton.Contains(p)) ToggleLayers(Layer.Bosses);
            else if (ResetLayersButton.Contains(p)) SetLayers(Layer.None);
            else if (PartyButton.Contains(p)) SetHiddenParty(!HideParty);
            else if (FollowButton.Contains(p)) { Follow=!Follow; if (Follow) FollowOrigin(); }
            else if (OpacityAt(original)) SlideOpacity(original.X);
            return true;
        }

        void Option(Graphics g,Rectangle rect,string text,bool selected=false)
        {
            Panel(g,rect,rect==legendHover?C(0x294457):selected?C(0x15413e):C(0x172638),
                selected?Mint:C(0x354b61),5,1);
            Label(g,text,rect,12,selected?Mint:Text,true,StringAlignment.Center);
        }

        void DrawLegend(Graphics g)
        {
            bool enabled=Layers!=Layer.None;
            Panel(g,LegendButton,enabled?C(0x15413e):C(0x142232),LegendOpen||enabled?Mint:C(0x354b61),6,1);
            Color tint=enabled?Mint:Text;
            using (var pen=new Pen(tint,1.35f))
            {
                g.DrawPolygon(pen,new[]{new Point(243,62),new Point(250,58),new Point(257,62),new Point(250,66)});
                g.DrawLines(pen,new[]{new Point(243,66),new Point(250,70),new Point(257,66)});
            }
            Label(g,Ui.T("Навигация","Navigation"),new Rectangle(260,49,77,31),12.5f,tint,true,StringAlignment.Center);
            if (!LegendOpen) return;
            Panel(g,new Rectangle(13,90,526,345),Color.FromArgb(160,Color.Black),Color.Transparent,9,1);
            Panel(g,LegendBox,C(0x101d2c),C(0x45617c),8,1);
            DrawLegendItems(g,LegendBox);
        }

        void DrawLegendItems(Graphics g,RectangleF clip)
        {
            if (clip.Top<LayerCell(0).Top)
            {
                Label(g,Ui.T("Подсветка","Highlights"),new Rectangle(25,92,107,30),16,Text,true);
                Label(g,Ui.T("Локаций  ","Areas  ")+MatchCount,new Rectangle(137,92,146,30),13,Mint,true);
                Option(g,AllBossButton,Ui.T("Все боссы","All bosses"),(Layers&Layer.Bosses)==Layer.Bosses);
                Option(g,ResetLayersButton,Ui.T("Очистить","Clear"));
                Option(g,CloseLegendButton,"×");
            }
            for(int i=0;i<totals.Length;i++)
            {
                var rect=LayerCell(i);
                if (!clip.IntersectsWith(rect)) continue;
                var item=MapLegend.Items[i];
                bool selected=(Layers&item.Id)!=0;
                var tint2=item.Color;
                Panel(g,rect,rect==legendHover?C(0x294457):selected?C(0x223648):C(0x152436),
                    selected?tint2:C(0x2d4056),5,selected?1.6f:1);
                int x=rect.Left+(i<10?11:5),y=rect.Top+14;
                Panel(g,new RectangleF(x,y-6,12,12),selected?tint2:Color.FromArgb(45,tint2),tint2,2,1.4f);
                if (selected) using(var check=new Pen(Ink,1.9f))
                    g.DrawLines(check,new[]{new Point(x+2,y),new Point(x+5,y+3),new Point(x+10,y-3)});
                Label(g,item.Name,new Rectangle(x+(i<10?21:15),rect.Top,i<10?165:73,28),
                    i<10?13:10.8f,selected && i<10?tint2:Text,selected && i<10);
                if (i<10) SymbolKey(g,item.Id,rect.Right-34,y,item.Id==Layer.Greater?16:19);
                if (i<10) Label(g,totals[i].ToString(),new Rectangle(rect.Right-50,rect.Top,38,28),12,
                    selected?tint2:Muted,true,StringAlignment.Far);
            }
            if (clip.Bottom<AllOutpostButton.Top) return;
            Option(g,AllOutpostButton,"Outpost (16)",(Layers&Layer.Outpost)==Layer.Outpost);
            using(var line=new Pen(Line)) g.DrawLine(line,24,330,527,330);
            Option(g,PartyButton,HideParty?Ui.T("Показать группу","Show party"):Ui.T("Скрыть группу","Hide party"),HideParty);
            Option(g,FollowButton,Ui.T("Следовать за мной","Follow me"),Follow);
            Label(g,Ui.T("Видимость  ","Opacity  ")+OpacityPercent+"%",new Rectangle(25,378,141,29),13,Text,true);
            int knob=OpacityTrack.Left+(int)Math.Round(OpacityTrack.Width*(OpacityPercent-30)/70.0);
            using(var track=new Pen(C(0x405771),4))
            using(var active=new Pen(Mint,4))
            using(var thumb=new SolidBrush(Text))
            {
                g.DrawLine(track,OpacityTrack.Left,392,OpacityTrack.Right,392);
                g.DrawLine(active,OpacityTrack.Left,392,knob,392);
                g.FillEllipse(thumb,knob-6,386,12,12);
            }
            Option(g,DoneButton,Ui.T("Готово","Done"),true);
        }
    }
}

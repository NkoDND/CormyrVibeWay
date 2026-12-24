using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Mark=NwnParty.AtlasStyle.Mark;

namespace NwnParty
{
    internal sealed class LocationIndex
    {
        static readonly Regex separators=new Regex(@"[^a-z0-9]+",RegexOptions.Compiled);
        readonly Dictionary<Site,string[]> names=new Dictionary<Site,string[]>();
        readonly Dictionary<BossInfo,Site> destinations=new Dictionary<BossInfo,Site>();
        readonly Dictionary<Site,string> bossNames=new Dictionary<Site,string>();
        readonly Dictionary<BossInfo,string> timerNames=new Dictionary<BossInfo,string>();

        internal static string Normalize(string value)
        {
            return separators.Replace(value.ToLowerInvariant().Replace("'","").Replace("’","")," ").Trim();
        }

        // All locations in this edition have English names. Correct an accidental RU layout.
        internal static string EnglishKeys(string value)
        {
            const string ru="йцукенгшщзхъфывапролджэячсмитьбюё";
            const string en="qwertyuiop[]asdfghjkl;'zxcvbnm,.\u0060";
            string lower=value.ToLowerInvariant();
            char[] result=null;
            for(int j=0;j<lower.Length;j++)
            {
                if (lower[j]<'\u0400') continue;
                int i=ru.IndexOf(lower[j]);
                if (i<0) continue;
                if (result==null) result=lower.ToCharArray();
                result[j]=en[i];
            }
            return result==null?lower:new string(result);
        }

        public LocationIndex(Atlas map)
        {
            foreach(Site site in map.Sites) Add(site);
            foreach(Site site in map.Hubs) Add(site);
            foreach(var boss in BossInfo.All)
            {
                var area=map.Find(boss.Area);
                if (area==null) continue;
                destinations.Add(boss,area);
                timerNames.Add(boss,Normalize(boss.SearchNames+" "+area.Name+" "+area.Alias+" "+MapLegend.Entry(area.Layer).Name));
                string prev;
                bossNames.TryGetValue(area,out prev);
                bossNames[area]=Normalize(prev+" "+boss.SearchNames);
            }
        }
        internal bool MatchesTimer(BossInfo boss,string[] words)
        {
            string text;
            if (!timerNames.TryGetValue(boss,out text)) return false;
            foreach(var word in words) if (!text.Contains(word)) return false;
            return true;
        }
        internal Site Destination(BossInfo boss)
        {
            Site site;
            return destinations.TryGetValue(boss,out site)?site:null;
        }
        void Add(Site site)
        {
            string name=Normalize(site.Name),shortName=Normalize(site.Short);
            string alias=Normalize(site.Alias);
            int qualifier=site.Alias.IndexOf(" (",StringComparison.Ordinal);
            // A duplicate spelling cannot beat its earlier, higher-ranked field.
            names.Add(site,new[]{name,shortName==name?null:shortName,
                alias==name || alias==shortName || alias.Length==0?null:alias,
                qualifier>0 ? Normalize(site.Alias.Substring(0,qualifier)) : null,
                site.Layer==Layer.Npc ? Normalize(site.Detail) :
                site.Whole!=null ? Normalize(site.Name.Replace("Giants ","Giant ")) : ""});
        }

        static int Match(string text,string query,string[] words,string wordStart)
        {
            int pos=text.IndexOf(query,StringComparison.Ordinal);
            if (pos==0) return text.Length==query.Length?0:text[query.Length]==' '?1:2;
            if (pos>0) return text[pos-1]==' ' || text.Contains(wordStart)?3:4;
            if (words.Length==1) return 100;
            foreach(string word in words) if (!text.Contains(word)) return 100;
            return 5;
        }

        struct MatchResult : IComparable<MatchResult>
        {
            public Site Site;
            public int Score,Steps;
            public int CompareTo(MatchResult other)
            {
                if ((Score<3)!=(other.Score<3)) return Score<3?-1:1;
                int d=Steps.CompareTo(other.Steps);
                if (d!=0) return d;
                d=Score.CompareTo(other.Score);
                return d!=0 ? d : StringComparer.OrdinalIgnoreCase.Compare(Site.Name,other.Site.Name);
            }
        }
        readonly List<MatchResult> ranked=new List<MatchResult>(256);
        internal List<Site> Find(string raw,Dictionary<Site,int> distance=null,HashSet<Site> subset=null,List<Site> result=null)
        {
            string query=String.IsNullOrWhiteSpace(raw)?"":Normalize(EnglishKeys(raw));
            string[] words=query.Length>0?query.Split(' '):null;
            string wordStart=query.Length>0?" "+query:null;
            ranked.Clear();
            if (result!=null) result.Clear();
            if (query.Length==0 && !String.IsNullOrWhiteSpace(raw)) return result??new List<Site>();
            foreach(var pair in names)
            {
                int steps=0;
                if (subset!=null && !subset.Contains(pair.Key)) continue;
                if (distance!=null && !distance.TryGetValue(pair.Key,out steps)) continue;
                int score=0;
                if (query.Length>0)
                {
                    score=Match(pair.Value[0],query,words,wordStart)*3;
                    if (pair.Value[1]!=null) score=Math.Min(score,Match(pair.Value[1],query,words,wordStart)*3+1);
                    if (pair.Value[2]!=null) score=Math.Min(score,Match(pair.Value[2],query,words,wordStart)*3+2);
                    if (pair.Value[3]==query) score=Math.Min(score,2);
                    if (pair.Value[4].Length!=0)
                        score=Math.Min(score,Match(pair.Value[4],query,words,wordStart)*3+2);
                    string extra;
                    if (bossNames.TryGetValue(pair.Key,out extra))
                        score=Math.Min(score,Match(extra,query,words,wordStart)*3+2);
                }
                if (score>=300) continue;
                ranked.Add(new MatchResult{Site=pair.Key,Score=score,Steps=steps});
            }
            ranked.Sort();
            if (result==null) result=new List<Site>(ranked.Count);
            foreach(var match in ranked) result.Add(match.Site);
            return result;
        }
    }

    // Only this small window accepts keyboard focus. The map itself stays non-activating.
    internal sealed partial class LocationSearch : Form
    {
        internal static string Title {get {return Ui.T("Поиск локации","Area search");}}
        int Row {get {return hasTimers?42:30;}}
        int TopGap {get {return hasTimers?72:36;}}
        const int VisibleRows=7;
        int Total {get {return onTimers?filtered.Count:matches.Count;}}
        readonly BossTimers timers;
        readonly Action requestBoss;
        readonly Timer clock=new Timer();
        bool countingDown;
        readonly List<BossRow> filtered=new List<BossRow>();
        readonly Dictionary<Site,List<BossRow>> atLocation=new Dictionary<Site,List<BossRow>>();
        List<BossRow> groupedRows;
        int availableTimers;
        bool hasTimers {get {return availableTimers>0;}}
        bool onTimers;
        internal bool ShowingTimers {get {return onTimers;}}
        // The Navigation list stays pinned on either tab, including layers
        // without bosses. A regular Ctrl+F search remains transient.
        internal bool Pinned {get {return marked!=null;}}
        internal int TimerCount {get {return filtered.Count;}}
        static readonly Color Ink=AtlasStyle.Ink,Mint=AtlasStyle.Jade,Light=AtlasStyle.Text,
            Muted=AtlasStyle.Muted,Ivory=AtlasStyle.Ivory;
        readonly LocationIndex index;
        readonly Atlas map;
        Site origin;
        Faction faction;
        Dictionary<Site,int> distance;
        int areaCount;
        int travelRevision;
        readonly TextBox input;
        readonly Action<Site,bool> picked;
        List<Site> matches;
        HashSet<Site> marked;
        int selected,first;
        int hoverRow=-1;
        string fullName;
        float factor;
        Font body,small,strong;
        internal AtlasType Typography=new AtlasType();
        int lastFace=-1;
        enum ActionAt { None, Clear, Close, Locations, Timers, Refresh, Pick }
        ActionAt hoverAction;
        ActionAt Hit(Point p)
        {
            if (!ClientRectangle.Contains(p)) return ActionAt.None;
            if (p.Y<Px(34))
            {
                if (p.X>=Px(494)) return ActionAt.Close;
                if (input.TextLength>0 && p.X>=Px(420) && p.X<Px(450)) return ActionAt.Clear;
            }
            if (hasTimers && p.Y>=Px(36) && p.Y<Px(68))
            {
                if (p.X>=Px(8) && p.X<Px(142)) return ActionAt.Locations;
                if (p.X>=Px(148) && p.X<Px(306)) return ActionAt.Timers;
                if (p.X>=Px(314) && p.X<Px(518)) return ActionAt.Refresh;
            }
            if (RowAt(p.Y)>=0 && p.X<Width-Px(7)) return ActionAt.Pick;
            return ActionAt.None;
        }
        readonly Action Cancel;
        internal Site Selection {get {return selected<0?null:onTimers?index.Destination(filtered[selected].Boss):matches[selected];}}
        internal BossRow SelectedBoss {get {return onTimers && selected>=0?filtered[selected]:null;}}
        protected override bool ShowWithoutActivation {get {return Pinned;}}

        bool KeepGameFocus(Point p)
        {
            // Only the search bar (including Clear) needs keyboard input.
            return Pinned && (p.Y>=Px(34) || Hit(p)==ActionAt.Close);
        }
        protected override void WndProc(ref Message m)
        {
            // ShowWithoutActivation only affects Show(). Accept the click without
            // making NWN and the pinned list trade foreground on every route.
            const int WM_MOUSEACTIVATE=0x21, MA_NOACTIVATE=3;
            if (m.Msg==WM_MOUSEACTIVATE && KeepGameFocus(PointToClient(MousePosition)))
            {
                m.Result=new IntPtr(MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        public LocationSearch(Atlas map,Action<Site,bool> choose,Action cancel,BossTimers bossTimers=null,Action refresh=null)
        {
            timers=bossTimers;
            requestBoss=refresh;
            this.map=map;
            clock.Tick+=delegate { clock.Stop(); Invalidate(CountdownBounds); };
            VisibleChanged+=delegate { if (!Visible) clock.Stop(); else Invalidate(); };
            index=new LocationIndex(map);
            picked=choose;
            Cancel=cancel;
            Text=Title;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar=false;
            DoubleBuffered=true;
            BackColor=Ink;
            input=new TextBox{BorderStyle=BorderStyle.None,ForeColor=Light,BackColor=Ink,
                MaxLength=96,AccessibleName=Text};
            Controls.Add(input);
            input.TextChanged+=delegate { Filter(); };
            input.KeyDown+=InputKey;
            ActiveControl=input;
        }

        int Px(float units) {return (int)Math.Round(units*factor);}
        internal void Prepare(Point topLeft,float scale,string initial,List<Site> subset=null,
            Site start=null,Faction own=Faction.None)
        {
            marked=subset==null?null:new HashSet<Site>(subset);
            onTimers=false;
            UpdateDistances(start,own);
            Align(topLeft,scale);
            if (input.Text==initial) Filter();
            else input.Text=initial;
            input.SelectAll();
        }

        internal void Align(Point topLeft,float scale)
        {
            if (Location!=topLeft) Location=topLeft;
            if (factor==scale && body!=null && lastFace==Typography.Face) return;
            lastFace=Typography.Face;
            factor=scale;
            var previous=body;
            body=new Font(Typography.Family,13.5f*factor,FontStyle.Regular,GraphicsUnit.Pixel);
            input.Font=body;
            if (previous!=null) previous.Dispose();
            if (small!=null) small.Dispose();
            small=new Font(Typography.Family,12*factor,FontStyle.Regular,GraphicsUnit.Pixel);
            if (strong!=null) strong.Dispose();
            strong=new Font(Typography.Strong,13*factor,FontStyle.Bold,GraphicsUnit.Pixel);
            input.SetBounds(Px(97),(Px(34)-input.PreferredHeight)/2,Px(319),input.PreferredHeight);
            if (matches!=null) SizeToList();
        }
        bool Available(Site site)
        {
            return site!=null && (distance==null || distance.ContainsKey(site)) && (marked==null || marked.Contains(site));
        }
        void UpdateDistances(Site start,Faction own)
        {
            origin=start;
            faction=own;
            travelRevision=map.TravelRevision;
            distance=map.Distances(origin,faction);
            areaCount=0;
            if (marked!=null) foreach(var site in marked) if (Available(site)) areaCount++;
            availableTimers=0;
            if (timers!=null && marked!=null)
                foreach(var row in timers.Rows) if (Available(index.Destination(row.Boss))) availableTimers++;
            if (!hasTimers) onTimers=false;
        }
        internal void UpdateOrigin(Site start,Faction own)
        {
            if (start==origin && own==faction && map.TravelRevision==travelRevision) return;
            UpdateDistances(start,own);
            Filter();
        }

        internal void FocusInput() {input.Focus(); input.SelectAll();}
        internal void RefreshTimers()
        {
            if (!hasTimers) return;
            var boss=SelectedBoss;
            var site=Selection;
            int oldFirst=first;
            Filter();
            int pos=boss==null?matches.IndexOf(site):filtered.FindIndex(b=>b.Boss==boss.Boss);
            if (pos>=0 && oldFirst>0)
            {
                selected=pos;
                first=Math.Max(0,Math.Min(Total-VisibleRows,Math.Max(pos-VisibleRows+1,Math.Min(pos,oldFirst))));
            }
        }
        internal void SelectTab(bool showTimers)
        {
            if (!hasTimers) return;
            if (showTimers!=onTimers)
            {
                onTimers=showTimers;
                if (input.TextLength==0) Filter();
                else input.Clear();
            }
            if (onTimers && requestBoss!=null) requestBoss();
        }
        void Filter()
        {
            hoverRow=-1;
            hoverAction=ActionAt.None;
            Cursor=Cursors.Default;
            filtered.Clear();
            if (onTimers)
            {
                var words=LocationIndex.Normalize(LocationIndex.EnglishKeys(input.Text)).Split(' ');
                foreach(var row in timers.Rows)
                {
                    var site=index.Destination(row.Boss);
                    if (!Available(site)) continue;
                    if (index.MatchesTimer(row.Boss,words)) filtered.Add(row);
                }
                if (distance!=null)
                    filtered.Sort(delegate(BossRow a,BossRow b) {
                        // Ready, possible, cooldown in minutes, unknown. Distance breaks ties.
                        int priority=(a.Minutes??Int32.MaxValue).CompareTo(b.Minutes??Int32.MaxValue);
                        if (priority!=0) return priority;
                        int d=distance[index.Destination(a.Boss)].CompareTo(distance[index.Destination(b.Boss)]);
                        return d!=0?d:StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);
                    });
            }
            else
            {
                matches=index.Find(input.Text,distance,marked,matches);
                // A new report replaces Rows. Typing, switching tabs or moving
                // to another area does not change which bosses share a location.
                if (hasTimers && groupedRows!=timers.Rows)
                {
                    atLocation.Clear();
                    groupedRows=timers.Rows;
                    foreach(var row in groupedRows)
                    {
                        Site site=index.Destination(row.Boss);
                        if (site==null) continue;
                        List<BossRow> group;
                        if (!atLocation.TryGetValue(site,out group)) atLocation[site]=group=new List<BossRow>();
                        group.Add(row);
                    }
                }
            }
            first=0;
            selected=Total==0?-1:0;
            SizeToList();
            Invalidate();
        }
        void SizeToList()
        {
            int rows=Math.Min(VisibleRows,Math.Max(1,Total));
            ClientSize=new Size(Px(AtlasView.BaseWidth-2*AtlasView.SearchBar.Left),Px(TopGap+rows*Row+34));
        }
        internal void MoveBy(int count)
        {
            if (Total==0) return;
            int next=Math.Max(0,Math.Min(Total-1,selected+count));
            if (selected==next) return;
            selected=next;
            first=Math.Max(selected-VisibleRows+1,Math.Min(first,selected));
            Invalidate();
        }
        void InputKey(object sender,KeyEventArgs e)
        {
            switch(e.KeyCode)
            {
                case Keys.Up: MoveBy(-1); break;
                case Keys.Down: MoveBy(1); break;
                case Keys.PageUp: MoveBy(-VisibleRows); break;
                case Keys.PageDown: MoveBy(VisibleRows); break;
                case Keys.Home: if (!e.Control) return; MoveBy(-Total); break;
                case Keys.End: if (!e.Control) return; MoveBy(Total); break;
                case Keys.Enter: Pick(e.Control); break;
                case Keys.Escape: Cancel(); break;
                default: return;
            }
            e.SuppressKeyPress=true;
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            MoveBy(-Math.Sign(e.Delta)*3);
        }
        int RowAt(int y)
        {
            if (y<Px(TopGap)) return -1;
            int row=(int)((y/factor-TopGap)/Row);
            return row<VisibleRows && first+row<Total?row:-1;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int row=RowAt(e.Y);
            ActionAt hit=Hit(e.Location);
            if (row==hoverRow && hoverAction==hit) return;
            hoverAction=hit;
            Cursor=hit==ActionAt.None?Cursors.Default:Cursors.Hand;
            hoverRow=row;
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverRow<0 && hoverAction==ActionAt.None) return;
            hoverAction=ActionAt.None;
            Cursor=Cursors.Default;
            hoverRow=-1;
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button!=MouseButtons.Left || !ClientRectangle.Contains(e.Location)) return;
            ActionAt hit=Hit(e.Location);
            switch(hit)
            {
                case ActionAt.Close: Cancel(); return;
                case ActionAt.Clear: input.Clear(); input.Focus(); return;
                case ActionAt.Locations: SelectTab(false); return;
                case ActionAt.Refresh:
                case ActionAt.Timers: SelectTab(true); return;
                case ActionAt.None: if (e.Y<Px(34)) input.Focus(); return;
            }
            int row=RowAt(e.Y);
            if (row>=0)
            {
                selected=first+row;
                if (Pinned) Invalidate();
                Pick((ModifierKeys & Keys.Control)!=0);
            }
        }
        internal void Pick(bool preview)
        {
            Site target=Selection;
            if (target!=null) picked(target,preview);
        }
        void Symbol(Graphics g,Mark mark,int x,int y,int side,Color color)
        {
            AtlasStyle.Icon(g,mark,Px(x),Px(y),side*factor,color);
        }
        void TabButton(Graphics g,int x,int width,string label,bool active,ActionAt action)
        {
            using(var bg=new SolidBrush(hoverAction==action?AtlasStyle.Hover:active?AtlasStyle.Verdigris:AtlasStyle.Paper))
                g.FillRectangle(bg,Px(x),Px(38),Px(width),Px(28));
            if (active) using(var line=new Pen(Mint,Px(2))) g.DrawLine(line,Px(x),Px(66),Px(x+width),Px(66));
            Symbol(g,action==ActionAt.Timers?Mark.Reset:Mark.Pin,x+15,52,15,active?Mint:Muted);
            Write(g,label,x+30,38,width-34,28,active?Mint:Light,strong);
        }
        // A step means one area transition, including both legs of a hub trip.
        int DrawDistance(Graphics g,Site site,int y,Color color)
        {
            int n;
            if (distance!=null && distance.TryGetValue(site,out n))
            {
                string unit=Ui.English?(n==1?"step":"steps"):
                    n%100>=11 && n%100<=14?"шагов":n%10==1?"шаг":n%10>=2 && n%10<=4?"шага":"шагов";
                string label=n==0?Ui.T("Здесь","Here"):n+" "+unit;
                Write(g,label,13,y,56,Row,n==0?Mint:color,small);
                return 74;
            }
            if (marked==null) return 14;
            using(var ink=new SolidBrush(color)) g.FillEllipse(ink,Px(13),Px(y+Row/2-4),Px(8),Px(8));
            return 29;
        }
        // Only the status and ETA columns change between server reports.
        Rectangle CountdownBounds
        {
            get {return Rectangle.FromLTRB(Px(363),Px(TopGap),Px(515),Px(TopGap+Math.Min(Total-first,VisibleRows)*Row));}
        }
        void DrawTimer(Graphics g,BossRow row,int y,DateTime now,List<BossRow> group,bool statusOnly)
        {
            Site area=index.Destination(row.Boss);
            MapLegend layer=MapLegend.Entry(area.Layer);
            string status=row.Status(now);
            string detail=layer.Name;
            Color tint=!row.Minutes.HasValue?Muted:row.Minutes==BossRow.Ready?Mint:
                row.Minutes==BossRow.Possible?Color.FromArgb(153,205,255):row.Due<=now?
                Color.FromArgb(255,154,119):Color.FromArgb(255,212,125);
            if (group!=null && group.Count>1)
            {
                int ready=0;
                foreach(var boss in group) if (boss.Minutes==BossRow.Ready) ready++;
                status=ready>0?ready+"/"+group.Count+" ready!":group.Count+" timers";
                tint=ready>0?Mint:Muted;
            }
            else if (row.Minutes>=0 && row.Due>now)
            {
                countingDown=true;
                detail=row.Countdown(now)+"  ·  ETA "+row.Due.ToLocalTime().ToString("HH:mm");
            }
            if (!statusOnly)
            {
                string location=area.Name.Replace("*_BossArea ","Boss Area · ");
                string subtitle=group!=null && group.Count>1?"Herald of Anger, Death, Doom":onTimers?location:row.Name;
                int x=DrawDistance(g,area,y,layer.Color);
                WriteName(g,onTimers?row.Name:location,x,y+2,358-x,20,Light,strong);
                WriteName(g,subtitle,x,y+21,358-x,17,Muted,small);
            }
            Write(g,status,367,y+2,143,20,tint,strong);
            Write(g,detail,367,y+21,143,17,Muted,small);
        }
        // Keep keyboard selection and game focus unchanged while revealing a
        // clipped name in the existing footer. Never cover an active !boss notice.
        void WriteName(Graphics g,string value,int x,int y,int w,int h,Color color,Font font)
        {
            if ((y-TopGap)/Row==hoverRow &&
                TextRenderer.MeasureText(g,value,font,Size.Empty,TextFormatFlags.NoPadding|
                    TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix).Width>Px(w))
                fullName=value;
            Write(g,value,x,y,w,h,color,font);
        }
        void Write(Graphics g,string value,int x,int y,int w,int h,Color color,Font font)
        {
            TextRenderer.DrawText(g,value,font,new Rectangle(Px(x),Px(y),Px(w),Px(h)),color,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|
                TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
        void DrawSearchHeader(Graphics g)
        {
            Symbol(g,Mark.Search,19,17,16,Ivory);
            Write(g,Ui.T("Поиск","Search"),33,0,55,34,Ivory,strong);
            using(var divider=new Pen(AtlasStyle.Steel,Math.Max(1,factor)))
            {
                g.DrawLine(divider,Px(85),Px(9),Px(85),Px(25));
                g.DrawLine(divider,1,Px(34),Width-2,Px(34));
                g.DrawLine(divider,Px(492),Px(9),Px(492),Px(25));
            }
            if (input.TextLength!=0) Symbol(g,Mark.Reset,435,17,14,hoverAction==ActionAt.Clear?Ivory:Muted);
            Symbol(g,Mark.Close,509,17,16,hoverAction==ActionAt.Close?AtlasStyle.Warning:Light);
            Write(g,Total.ToString(),458,0,31,34,Muted,strong);
            if (hasTimers)
            {
                TabButton(g,8,134,Ui.T("Локации  ·  ","Locations  ·  ")+areaCount,!onTimers,ActionAt.Locations);
                TabButton(g,148,158,Ui.T("Таймеры  ·  ","Timers  ·  ")+availableTimers,onTimers,ActionAt.Timers);
                string stamp=timers.Received==DateTime.MinValue?Ui.T("Обновить через !boss","Refresh with !boss"):
                    Ui.T("Ответ !boss  ·  ","Last !boss  ·  ")+timers.Received.ToLocalTime().ToString("HH:mm:ss");
                bool refresh=hoverAction==ActionAt.Refresh;
                if (refresh) using(var bg=new SolidBrush(AtlasStyle.Hover)) g.FillRectangle(bg,Px(314),Px(38),Px(204),Px(28));
                Write(g,stamp,324,38,190,28,refresh?Mint:Muted,small);
            }
        }

        void DrawSearchHint(Graphics g,Pen border,int foot)
        {
            g.DrawLine(border,1,Px(foot+2),Width-2,Px(foot+2));
            string hint=onTimers?(timers.Notice!=""?timers.Notice:Ui.T("Сначала готовые, затем по времени   ·   Клик — маршрут   ·   × — закрыть","Ready first, then by time   ·   Click to route   ·   × to close")):
                hasTimers?Ui.T("Сначала ближайшие   ·   Клик — маршрут   ·   Ctrl+клик — показать","Nearest first   ·   Click to route   ·   Ctrl+click to preview"):
                Ui.T("↑ ↓   Выбор       Enter   Маршрут       Ctrl+Enter   Показать       Esc   Закрыть","↑ ↓   Select       Enter   Route       Ctrl+Enter   Preview       Esc   Close");
            bool freeHint=!onTimers || timers.Notice=="";
            if (freeHint && Total==0) hint=input.TextLength==0?Ui.T("Esc — закрыть","Esc to close"):
                Ui.T("Очисти запрос кнопкой рядом со счётчиком     ·     Esc — закрыть","Clear the search next to the count     ·     Esc to close");
            if (freeHint && (hoverAction==ActionAt.Timers || hoverAction==ActionAt.Refresh))
                hint=Ui.T("Запросить таймеры командой !boss в чате NWN","Request timers by sending !boss in NWN chat");
            if (freeHint && hoverAction==ActionAt.Clear) hint=Ui.T("Очистить поиск","Clear the search");
            bool showName=fullName!=null && freeHint;
            Write(g,showName?fullName:hint,14,foot+2,500,30,showName?Light:Muted,small);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            DrawResults(e.Graphics,e.ClipRectangle,DateTime.UtcNow);
        }

        void DrawResults(Graphics g,Rectangle clip,DateTime now)
        {
            if (matches==null) return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int rows=Math.Min(Total-first,VisibleRows);
            bool statusOnly=hasTimers && clip==CountdownBounds;
            countingDown=false;
            fullName=null;
            int foot=TopGap+Row*Math.Max(rows,1);
            using(var border=new Pen(AtlasStyle.Brass,Math.Max(1,factor)))
            using(var icon=new Pen(Mint,1.55f*factor))
            using(var focus=new SolidBrush(AtlasStyle.Verdigris))
            using(var hover=new SolidBrush(AtlasStyle.Hover))
            using(var stripe=new SolidBrush(AtlasStyle.Paper))
            {
                g.DrawRectangle(border,0,0,Width-1,Height-1);
                if (!statusOnly) DrawSearchHeader(g);
                if (Total==0)
                {
                    string empty=input.TextLength==0?Ui.T("Доступных локаций нет. Проверь фильтры и настройки пути.","No areas available. Check filters and route settings."):
                        hasTimers?Ui.T("Нет совпадений. Введи имя босса или локацию.","No matches. Try a boss or area name."):
                        Ui.T("Нет совпадений. Введи другую часть названия.","No matches. Try another part of the name.");
                    Write(g,empty,14,TopGap,495,Row,Muted,body);
                }
                for(int r=0;r<rows;r++)
                {
                    int i=first+r,y=TopGap+r*Row;
                    if (i==selected)
                    {
                        g.FillRectangle(focus,Px(5),Px(y),Width-Px(10),Px(Row));
                        using(var accent=new SolidBrush(Mint)) g.FillRectangle(accent,Px(5),Px(y),Px(2),Px(Row));
                    }
                    else if (r==hoverRow)
                        g.FillRectangle(hover,Px(5),Px(y),Width-Px(10),Px(Row));
                    else if ((i&1)!=0)
                        g.FillRectangle(stripe,Px(5),Px(y),Width-Px(10),Px(Row));
                    List<BossRow> group=null;
                    if (onTimers || (hasTimers && atLocation.TryGetValue(matches[i],out group)))
                    {
                        DrawTimer(g,onTimers?filtered[i]:group[0],y,now,group,statusOnly);
                        continue;
                    }
                    Site site=matches[i];
                    if (marked!=null)
                    {
                        var item=MapLegend.Entry(site.Layer);
                        int x=DrawDistance(g,site,y,item.Color);
                        WriteName(g,site.DisplayName,x,y,370-x,Row,i==selected?Mint:Light,body);
                        Write(g,item.Name,379,y,132,Row,item.Color,small);
                    }
                    else
                    {
                        int x=DrawDistance(g,site,y,Muted);
                        WriteName(g,site.DisplayName,x,y,(site.IsHub?434:510)-x,Row,i==selected?Mint:Light,body);
                    }
                    if (site.IsHub) Write(g,Ui.T("Телепорт","Teleport"),440,y,69,Row,Muted,small);
                }
                if (Total>VisibleRows)
                {
                    float unit=VisibleRows*Row*factor/Total;
                    float length=Math.Max(9*factor,unit*VisibleRows);
                    float y=Px(TopGap)+(VisibleRows*Row*factor-length)*first/(Total-VisibleRows);
                    g.DrawLine(icon,Width-Px(3),y,Width-Px(3),y+length);
                }
                if (!statusOnly) DrawSearchHint(g,border,foot);
            }
            // All rows in one !boss response change on the same second boundary.
            // Ready-only pages and hidden lists need no periodic repaint.
            clock.Stop();
            if (Visible && countingDown)
            {
                long elapsed=Math.Max(0,now.Ticks-timers.Received.Ticks);
                long remaining=TimeSpan.TicksPerSecond-elapsed%TimeSpan.TicksPerSecond;
                clock.Interval=(int)(remaining/TimeSpan.TicksPerMillisecond)+1;
                clock.Start();
            }
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                if (body!=null) body.Dispose();
                if (small!=null) small.Dispose();
                if (strong!=null) strong.Dispose();
                clock.Dispose();
            }
        }
    }
}

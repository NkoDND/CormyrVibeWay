using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NwnParty
{
    internal sealed class AtlasWindow : Form
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint relation);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        const int ToggleId=71,SearchId=72;
        const int Under=4;
        static readonly string[] CornersRu={"Слева вверху","Справа вверху","Слева внизу","Справа внизу","Под мини-картой"};
        static readonly string[] CornersEn={"Top left","Top right","Bottom left","Bottom right","Below minimap"};
        static readonly string[] SizesRu={"Компактный","Обычный","Крупный"},SizesEn={"Compact","Normal","Large"};
        // Store the percentage itself so adding another choice won't change a profile.
        static readonly int[] InterfaceScales={0,100,110,125,140,150,175,200};
        static string[] Corners {get {return Ui.English?CornersEn:CornersRu;}}
        static string[] Sizes {get {return Ui.English?SizesEn:SizesRu;}}
        readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NwnPartyLabels","map.ini");
        readonly AtlasView view=new AtlasView();
        readonly FactionSettings factions=new FactionSettings(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NwnPartyLabels","factions.ini"));
        readonly Dictionary<string,Stargates> stargates=new Dictionary<string,Stargates>(StringComparer.OrdinalIgnoreCase);
        long nextMenuCheck;
        string[] menuHints;
        bool menuSeen;
        readonly ToolStripMenuItem factionMenu=new ToolStripMenuItem(){Enabled=false};
        string character;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem menu=new ToolStripMenuItem();
        readonly ToolStripMenuItem toggle=new ToolStripMenuItem();
        readonly ToolStripMenuItem guide=new ToolStripMenuItem(){CheckOnClick=true,Checked=true};
        readonly RouteArrow arrow=new RouteArrow();
        uint sampledArea;
        bool Tracking {get {return guide.Checked && view.Goal!=null;}}
        readonly List<WorldMember> sample=new List<WorldMember>();
        Keys key=MapHotkey.Default;
        int corner=Under,scaleIndex=1;
        readonly Dictionary<IntPtr,AtlasView.ViewState> views=new Dictionary<IntPtr,AtlasView.ViewState>();
        IntPtr game,previousGame;
        bool opened,registered,notified,pressed,dragging,sliding,passive;
        bool resizing;
        Point resizeStart,gameOrigin;
        Size startSize,gameSize,originalPreference;
        Rectangle miniMap;
        readonly List<Rectangle> panels=new List<Rectangle>(4);
        readonly ToolStripMenuItem sizeMenu,positionMenu;
        readonly ToolStripItem shortcutMenu;
        LocationSearch search;
        readonly BossRequest bosses=new BossRequest();
        readonly Dictionary<IntPtr,BossCursor[]> logs=new Dictionary<IntPtr,BossCursor[]>();
        readonly Dictionary<IntPtr,MapEvents> feeds=new Dictionary<IntPtr,MapEvents>();
        readonly PointGesture pointGesture=new PointGesture();
        readonly PointSender sender=new PointSender();
        bool ctrlClick;
        long nextPulse,nextCountdown,nextRoster;
        int paintingDot=-1;
        int paintedRevision=-1;
        readonly System.Diagnostics.Stopwatch bossClock=System.Diagnostics.Stopwatch.StartNew();
        long nextRead,focusDeadline;
        IntPtr focusFrom;
        bool closingSearch,editingShortcut,pausedForSearch,suspendedList;
        float factor=1;
        Point start,last;
        long due;
        public ToolStripMenuItem MenuItem { get {return menu;} }
        internal readonly ToolStripMenuItem ScaleMenu,FontMenu,LabelSizeMenu;
        internal readonly SymbolMenu SymbolSettings;
        internal readonly TravelMenu TravelSettings;
        internal bool Opened { get {return opened;} }
        internal bool CanTransfer {get {return !Editing && !editingShortcut && !bosses.Active && !sender.Active && !pressed && !resizing;}}
        internal bool Editing
        {
            get { return editingShortcut || (search!=null && search.Visible && GetForegroundWindow()==search.Handle &&
                game!=IntPtr.Zero && IsWindow(game) && !IsIconic(game)); }
        }

        public AtlasWindow(NotifyIcon trayIcon,string optionsPath=null)
        {
            tray=trayIcon;
            if (optionsPath!=null) file=optionsPath;
            Text=Ui.AppName;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar=false;
            DoubleBuffered=true;
            BackColor=AtlasStyle.Ink;
            transition.Tick+=AnimateHeader;
            LoadOptions();
            ScaleMenu=Choice(Array.ConvertAll(InterfaceScales,n=>n+"%"),
                Array.IndexOf(InterfaceScales,view.InterfaceScale),delegate(int i) {
                    view.InterfaceScale=InterfaceScales[i];
                    view.ClearHover();
                    due=0;
                    if (Visible && !gameSize.IsEmpty) PositionMap();
                    Invalidate();
                });
            ScaleMenu.DropDownOpening+=delegate { RefreshScaleChoices(); };
            FontMenu=Choice(AtlasType.Faces,view.Type.Face,delegate(int i) {
                view.Type.Face=i;
                view.ResetFonts();
                if (search!=null && search.Visible) search.Align(SearchPosition(),factor);
                Invalidate();
            });
            LabelSizeMenu=Choice(Array.ConvertAll(AtlasType.Sizes,n=>n+"%"),view.Type.Size,delegate(int i) {
                view.Type.Size=i;
                view.ResetFonts();
                Invalidate();
            });
            SymbolSettings=new SymbolMenu(view,delegate { Invalidate(); SaveOptions(); });
            TravelSettings=new TravelMenu(view,delegate {
                if (search!=null && (search.Visible || suspendedList))
                    search.UpdateOrigin(view.Origin,view.MyFaction);
                due=0;
                arrow.Hide();
                Invalidate();
                SaveOptions();
            });
            toggle.Click+=delegate { Toggle(); };
            menu.DropDownItems.Add(toggle);
            guide.Click+=delegate {
                if (!guide.Checked) arrow.Hide();
                due=0; SaveOptions();
            };
            menu.DropDownItems.Add(guide);
            for(int i=0;i<Factions.Names.Length;i++)
            {
                Faction choice=(Faction)i;
                factionMenu.DropDownItems.Add(Factions.Option(choice),null,delegate { PickFaction(choice); });
            }
            menu.DropDownItems.Add(factionMenu);
            shortcutMenu=menu.DropDownItems.Add("",null,delegate { EditShortcut(); });
            positionMenu=Choice(Corners,corner,delegate(int i) { corner=i; });
            menu.DropDownItems.Add(positionMenu);
            sizeMenu=Choice(Sizes,view.PreferredSize.IsEmpty?scaleIndex:-1,delegate(int i) {
                scaleIndex=i; view.PreferredSize=Size.Empty; due=0;
            });
            menu.DropDownItems.Add(sizeMenu);
            RefreshLanguage();
        }

        internal void RefreshLanguage()
        {
            view.RefreshSideLabels();
            ScaleMenu.Text=Ui.T("Масштаб интерфейса","Interface scale");
            RefreshScaleChoices();
            ScaleMenu.ToolTipText=Ui.T("Размер кнопок, подписей и поиска. Колесо меняет масштаб самой карты.",
                "Scale controls, labels and search. Use the wheel to zoom the map.");
            FontMenu.Text=Ui.T("Шрифт карты","Map typeface");
            LabelSizeMenu.Text=Ui.T("Размер названий на карте","Map label size");
            SymbolSettings.RefreshLanguage();
            TravelSettings.RefreshLanguage();
            toggle.Text=Ui.T("Показать карту","Show map");
            guide.Text=Ui.T("Стрелка маршрута","Navigation arrow");
            shortcutMenu.Text=Ui.T("Горячая клавиша…","Hotkey…");
            positionMenu.Text=Ui.T("Положение","Position");
            sizeMenu.Text=Ui.T("Размер карты","Map size");
            for(int i=0;i<Corners.Length;i++) positionMenu.DropDownItems[i].Text=Corners[i];
            for(int i=0;i<Sizes.Length;i++) sizeMenu.DropDownItems[i].Text=Sizes[i];
            factionMenu.DropDownItems[0].Text=Factions.Option(Faction.None);
            UpdateFactionTitle();
            if (!bosses.Active) bosses.Timers.Notice="";
            if (search!=null)
            {
                search.Text=LocationSearch.Title;
                search.Invalidate();
            }
            SetTitle();
        }

        void RefreshScaleChoices()
        {
            int current=(int)Math.Round(factor*100);
            for(int i=0;i<InterfaceScales.Length;i++)
            {
                int value=InterfaceScales[i];
                string text=value==0?Ui.T("Автоматически","Automatic"):value+"%";
                if (Visible && value==view.InterfaceScale && value!=current)
                    text+=Ui.T("  (сейчас ","  (currently ")+current+"%)";
                ScaleMenu.DropDownItems[i].Text=text;
            }
        }

        void UpdateFactionTitle()
        {
            factionMenu.Enabled=!String.IsNullOrEmpty(character);
            factionMenu.Text=factionMenu.Enabled ? Ui.T("Моя фракция · ","My faction · ")+character.Replace("&","&&") : Ui.T("Моя фракция (открой карту)","My faction (open the map)");
        }

        void SetFaction(Faction value)
        {
            view.SetFaction(value);
            UpdateFactionTitle();
            for(int i=0;i<factionMenu.DropDownItems.Count;i++)
                ((ToolStripMenuItem)factionMenu.DropDownItems[i]).Checked=i==(int)value;
            Invalidate();
        }

        void PickFaction(Faction value)
        {
            SetFaction(value);
            if (!factions.Save(character,value))
                tray.ShowBalloonTip(4500,Text,Ui.T("Не удалось сохранить выбор фракции для персонажа.","Could not save this character’s faction."),ToolTipIcon.Warning);
        }

        void SetTitle()
        {
            view.HotKey=MapHotkey.Name(key,true);
            menu.Text=Ui.T("Карта Кормира (","Cormyr map (")+MapHotkey.Name(key)+")";
            Invalidate();
        }
        void EditShortcut()
        {
            if (editingShortcut) return;
            IntPtr restore=game==GetForegroundWindow()?game:IntPtr.Zero;
            LeaveForeground();
            editingShortcut=true;
            try
            {
                using(var dialog=new ShortcutDialog(key))
                {
                    if (dialog.ShowDialog()!=DialogResult.OK) return;
                    key=dialog.Choice;
                    notified=false;
                    SetTitle();
                    SaveOptions();
                }
            }
            finally
            {
                editingShortcut=false;
                if (restore!=IntPtr.Zero && IsWindow(restore) && !IsIconic(restore))
                    SetForegroundWindow(restore);
            }
        }
        void LoadOptions()
        {
            try
            {
                if (!File.Exists(file)) return;
                string[] lines=File.ReadAllLines(file);
                key=MapHotkey.Load(lines);
                int width=0,height=0;
                foreach(string line in lines)
                {
                    string[] pair=line.Split('=');
                    int i;
                    if (pair.Length!=2 || !int.TryParse(pair[1],out i) || i<0) continue;
                    if (pair[0]=="Placement" && i<Corners.Length) corner=i;
                    if (pair[0]=="Size" && i<Sizes.Length) scaleIndex=i;
                    if (pair[0]=="WindowWidth") width=i;
                    if (pair[0]=="WindowHeight") height=i;
                    if (pair[0]=="Arrow" && i<=1) guide.Checked=i==1;
                    if (pair[0]=="Layers" && i<=(int)Layer.All) view.SetLayers((Layer)i);
                    if (pair[0]=="Symbols" && i<=(int)Layer.All) view.Symbols=(Layer)i;
                    if (pair[0]=="Travel")
                    {
                        // 1.11.0 stored a single switch for all three gates. Retire that bit on save.
                        const int legacyStargates=64;
                        if ((i&legacyStargates)!=0) i=(i&~legacyStargates)|(int)Travel.Stargates;
                        if ((i&~(int)Travel.All)==0) view.SetTravel((Travel)i);
                    }
                    if (pair[0]=="HideParty") view.SetHiddenParty(i==1);
                    if (pair[0]=="HideSteps") view.SetHiddenSteps(i==1);
                    if (pair[0]=="Follow") view.Follow=i==1;
                    if (pair[0]=="NoDimming") view.NoDimming=i==1;
                    if (pair[0]=="InterfaceScale" && Array.IndexOf(InterfaceScales,i)>=0) view.InterfaceScale=i;
                    if (pair[0]=="Typeface" && i<AtlasType.Faces.Length) view.Type.Face=i;
                    if (pair[0]=="LabelSize" && i<AtlasType.Sizes.Length) view.Type.Size=i;
                    if (pair[0]=="Opacity" && i>=30 && i<=100) view.OpacityPercent=i;
                }
                view.ReadSize(width,height);
                Opacity=view.OpacityPercent/100.0;
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
        }
        void SaveOptions()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(file,new[]{"Hotkey="+(int)key,"Placement="+corner,"Size="+scaleIndex,
                    "WindowWidth="+view.PreferredSize.Width,"WindowHeight="+view.PreferredSize.Height,
                    "InterfaceScale="+view.InterfaceScale,
                    "Arrow="+(guide.Checked?1:0),"Layers="+(int)view.Layers,
                    "Symbols="+(int)view.Symbols,"Travel="+(int)view.Map.Options,
                    "HideParty="+(view.HideParty?1:0),"HideSteps="+(view.HideSteps?1:0),"Follow="+(view.Follow?1:0),
                    "NoDimming="+(view.NoDimming?1:0),"Typeface="+view.Type.Face,"LabelSize="+view.Type.Size,
                    "Opacity="+view.OpacityPercent});
                return;
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
            tray.ShowBalloonTip(4000,Text,Ui.T("Не удалось сохранить настройки карты.","Could not save map settings."),ToolTipIcon.Warning);
        }
        ToolStripMenuItem Choice(string[] names,int selected,Action<int> change)
        {
            var group=new ToolStripMenuItem();
            for (int i=0;i<names.Length;i++)
            {
                int index=i;
                var opt=new ToolStripMenuItem(names[i]){Checked=i==selected};
                opt.Click+=delegate {
                    foreach(ToolStripMenuItem entry in group.DropDownItems) entry.Checked=entry==opt;
                    change(index); SaveOptions();
                };
                group.DropDownItems.Add(opt);
            }
            return group;
        }

        protected override bool ShowWithoutActivation { get {return true;} }
        protected override CreateParams CreateParams
        {
            get
            {
                var p=base.CreateParams;
                p.ExStyle|=0x08000000|0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return p;
            }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x21) { m.Result=new IntPtr(3); return; } // MA_NOACTIVATE
            if (m.Msg==0x312)
            {
                if (game!=IntPtr.Zero && (game==GetForegroundWindow() || Editing))
                {
                    if (m.WParam.ToInt32()==ToggleId) Toggle();
                    else if (m.WParam.ToInt32()==SearchId && Visible) OpenSearch();
                }
                return;
            }
            base.WndProc(ref m);
        }
        Point SearchPosition()
        {
            var bar=view.SearchBox;
            return PointToScreen(new Point((int)Math.Round(bar.X*factor),(int)Math.Round(bar.Y*factor)));
        }

        void PauseTypingKey()
        {
            if (!registered || !MapHotkey.PauseForSearch(key)) return;
            MapHotkey.Release(Handle,ToggleId);
            registered=false;
            pausedForSearch=true;
        }

        void OpenSearch(bool onlyMarked=false)
        {
            if (resizing) return;
            view.CloseLegend();
            view.CloseFactions();
            if (search==null)
            {
                search=new LocationSearch(view.Map,delegate(Site site,bool preview) {
                    view.ChooseResult(site,preview);
                    if (!search.Pinned || preview) StopSearch(true);
                    else
                    {
                        // Keep the current tab and scroll position when setting a route.
                        due=0;
                        Invalidate();
                        if (Editing) RestoreGameFocus();
                    }
                },delegate { StopSearch(true); },bosses.Timers,RequestBoss);
                search.Activated+=delegate { PauseTypingKey(); };
                // Keep pinned lists with the map even when another application is active.
                search.Deactivate+=delegate { if (!bosses.Active && !search.Pinned) StopSearch(false); };
            }
            if (!search.Visible)
            {
                if (!onlyMarked) PauseTypingKey();
                view.ClearHover();
                search.Typography=view.Type;
                search.Prepare(SearchPosition(),factor,"",onlyMarked?view.Map.Sites.FindAll(view.Highlighted):null,
                    view.Origin,view.MyFaction);
                search.Show(this);
            }
            // A pinned list is for browsing. Clicking its input or pressing
            // Ctrl+F still activates the editor and pauses the typing hotkey.
            if (onlyMarked) return;
            SetForegroundWindow(search.Handle);
            search.Activate();
            search.FocusInput();
        }

        bool RestoreGameFocus()
        {
            if (!SetForegroundWindow(game) && GetForegroundWindow()!=game) return false;
            // Bringing NWN forward can cover both windows until the next frame.
            if (Visible) StackOverGame();
            return true;
        }

        void RequestBoss()
        {
            if (bosses.Active) return;
            long now=bossClock.ElapsedMilliseconds;
            if (game==IntPtr.Zero || !IsWindow(game) || IsIconic(game))
                bosses.Timers.Notice=Ui.T("Открой окно NWN и нажми «Таймеры» снова.","Open NWN and click Timers again.");
            else if (sender.Busy)
                bosses.Timers.Notice=Ui.T("Дождись отправки точки и повтори запрос.","Wait for the party ping to finish and try again.");
            else if (bosses.Begin(game,now))
            {
                nextRead=0;
                // Only an explicit refresh may bring NWN forward. Never activate
                // the list first, and wait for the game's HWND before typing.
                focusFrom=GetForegroundWindow();
                focusDeadline=0;
                if (focusFrom!=game)
                {
                    if (!RestoreGameFocus())
                        bosses.End(Ui.T("Активируй окно NWN и нажми «Таймеры» снова.","Activate NWN and click Timers again."));
                    else if (GetForegroundWindow()!=game) focusDeadline=now+500;
                }
            }
            search.Invalidate();
        }
        // Keep the game in focus after !boss so movement works with the list open.
        internal bool HandlePopup(Party party)
        {
            if (!bosses.Active) return Editing;
            if (party==null || game==IntPtr.Zero || !IsWindow(game) || IsIconic(game) ||
                search==null || !search.Visible || !search.ShowingTimers)
            {
                bosses.End("");
                return Editing;
            }
            long now=bossClock.ElapsedMilliseconds;
            IntPtr active=GetForegroundWindow();
            if (active!=game)
            {
                if ((active==IntPtr.Zero || active==focusFrom) && now<focusDeadline) return true;
                bosses.End(Ui.T("Запрос прерван. Повтори или введи !boss в чате.","Request interrupted. Try again or type !boss."));
                search.Invalidate();
                return active==search.Handle;
            }
            if (focusDeadline!=0)
            {
                focusDeadline=0;
                StackOverGame();
            }
            bool fresh=ReadBosses(party,now);
            string previousNotice=bosses.Timers.Notice;
            bosses.Advance(game,party,now,fresh);
            if (!bosses.Active && search.Visible) search.RefreshTimers();
            else if (previousNotice!=bosses.Timers.Notice && search.Visible) search.Invalidate();
            return GetForegroundWindow()!=game;
        }
        bool ReadBosses(Party party,long now)
        {
            if (game==IntPtr.Zero || party.Here==0 || now<nextRead) return false;
            BossCursor[] pair;
            if (!logs.TryGetValue(game,out pair)) logs[game]=pair=new[]{new BossCursor(),new BossCursor()};
            var stamp=DateTime.UtcNow;
            bool fresh=party.ReadBossLog(pair[0],8,bosses.Timers,stamp,view.Events);
            fresh|=party.ReadBossLog(pair[1],16,bosses.Timers,stamp,view.Events);
            nextRead=now+(bosses.Active || sender.Active?140:450);
            return fresh;
        }

        void StopSearch(bool restore)
        {
            suspendedList=false;
            if (bosses.Active) bosses.End("");
            if (closingSearch || search==null || !search.Visible) return;
            closingSearch=true;
            try
            {
                if (restore && Editing) RestoreGameFocus();
                search.Hide();
                due=0;
                Invalidate();
            }
            finally { closingSearch=false; }
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) BindSearchKey();
            else
            {
                pointGesture.Reset();
                FinishResize();
                StopSearch(false);
                view.CloseLegend();
                view.CloseFactions();
                ReleaseSearchKey();
            }
        }
        void Toggle()
        {
            opened=!opened;
            toggle.Checked=opened;
            due=0;
            if (!opened) { StopSearch(true); Hide(); }
            else {view.ClearHover(); Invalidate();}
        }

        void BindToggle()
        {
            pausedForSearch=false;
            registered=MapHotkey.Register(Handle,ToggleId,key);
            if (!registered && !notified)
            {
                tray.ShowBalloonTip(6000,Text,Ui.T("Не удалось назначить ","Could not assign ")+MapHotkey.Name(key)+
                    Ui.T(". Выбери другую клавишу в меню карты.",". Choose another hotkey in the map menu."),ToolTipIcon.Warning);
                notified=true;
            }
        }
        void BindSearchKey()
        {
            if (!passive && !view.SearchShortcut)
                view.SearchShortcut=MapHotkey.Register(Handle,SearchId,Keys.Control|Keys.F);
        }
        void ReleaseSearchKey()
        {
            if (view.SearchShortcut && IsHandleCreated) MapHotkey.Release(Handle,SearchId);
            view.SearchShortcut=false;
        }
        void ReleaseKey()
        {
            if (registered && IsHandleCreated) MapHotkey.Release(Handle,ToggleId);
            registered=false; pausedForSearch=false;
            ReleaseSearchKey();
        }
        internal void LeaveForeground()
        {
            if (passive) return;
            passive=true;
            ReleaseKey();
            pointGesture.Reset();
            if (sender.Active) sender.Cancel(view.Events);
            arrow.Hide();
            if (Visible) Invalidate();
        }
        internal void Detach()
        {
            pointGesture.Reset();
            if (sender.Active) sender.Cancel(view.Events);
            arrow.Hide(); sampledArea=0;
            StopSearch(false);
            ReleaseKey(); game=IntPtr.Zero; due=0;
            if (Visible) Hide();
            sample.Clear(); view.Update(sample); view.ClearHover();
        }
        internal List<WorldMember> BeginFrame(IntPtr hwnd,long now,Party party,bool focused=true)
        {
            if (game!=hwnd)
            {
                ReleaseKey();
                game=hwnd;
                passive=true;
                if (previousGame!=hwnd)
                {
                    if (previousGame!=IntPtr.Zero) views[previousGame]=view.SaveView();
                    MapEvents feed;
                    if (!feeds.TryGetValue(hwnd,out feed)) feeds[hwnd]=feed=new MapEvents(view.Map);
                    view.Events=feed;
                    nextRead=nextRoster=0;
                    paintedRevision=-1;
                    character=null;
                    view.LoadGates(new Stargates());
                    nextMenuCheck=0;
                    menuSeen=false;
                    SetFaction(Faction.None);
                    AtlasView.ViewState state;
                    views.TryGetValue(hwnd,out state);
                    view.RestoreView(state);
                    previousGame=hwnd;
                }
            }
            if (!focused) LeaveForeground();
            else if (passive)
            {
                passive=false;
                BindToggle();
                if (Visible)
                {
                    BindSearchKey();
                    Invalidate();
                }
                due=0;
            }
            else if (pausedForSearch && !Editing && !bosses.Active) BindToggle();
            // Read the three J tooltips even while the atlas is hidden. Always
            // sample the owner in the same frame so client switches are safe.
            menuHints=null;
            if (party!=null && now>=nextMenuCheck)
            {
                nextMenuCheck=now+180;
                menuHints=party.StargateHints();
                if (menuHints==null) menuSeen=false;
            }
            if (menuHints==null && !sender.Active && now<nextRoster && ((!opened && !Tracking) || now<due)) return null;
            nextRoster=now+1000;
            sample.Clear();
            return sample;
        }
        internal static float ScaleFor(Size client,int height,int sizeIndex)
        {
            float scale=Math.Max(.9f,Math.Min(1.75f,client.Height/1320f));
            scale*=sizeIndex==0?.8f:sizeIndex==2?1.32f:1f;
            return Math.Min(scale,Math.Min((client.Width-26f)/AtlasView.BaseWidth,(client.Height-26f)/height));
        }
        internal static Rectangle Placement(Size client,Rectangle mini,Rectangle players,AtlasView atlas,
            int sizeIndex,int position,out float scale)
        {
            var windows=new List<Rectangle>();
            if (!players.IsEmpty) windows.Add(players);
            return PlaceAtlas(client,mini,windows,atlas,sizeIndex,position,out scale);
        }

        internal static Rectangle PlaceAtlas(Size client,Rectangle mini,List<Rectangle> windows,AtlasView atlas,
            int sizeIndex,int position,out float scale)
        {
            // Reserve room for the longest step list when choosing a side and scale.
            // Only the visible rows occupy screen space or intercept clicks.
            int height=atlas.BaseLayoutHeight;
            float normal=ScaleFor(client,height,sizeIndex);
            int margin=Math.Max(5,Math.Min(12,(int)(normal*9)));
            int x=margin,y=margin;
            var available=new Size(client.Width-2*margin,client.Height-2*margin);
            bool manual=atlas.InterfaceScale!=0;
            bool onLeft=false,onTop=false;
            scale=normal;
            if (position==Under && !mini.IsEmpty)
            {
                int below=client.Height-mini.Bottom-2*margin;
                int right=client.Width-mini.Right-2*margin;
                int left=mini.Left-2*margin;
                int above=mini.Top-2*margin;
                float down=(float)below/height;
                float horizontal=(float)Math.Max(right,left)/AtlasView.BaseWidth;
                float up=(float)above/height;
                // Prefer a side that can show the requested percentage. A
                // smaller viewport below the minimap may still fit the controls.
                int needed=manual?AtlasView.MinLayoutHeight:height;
                float wanted=manual?atlas.FitInterface(available):Math.Min(.78f,normal*.76f);
                float belowScale=(float)below/needed,aboveScale=(float)above/needed;
                if (belowScale>=wanted || belowScale>=Math.Max(horizontal,aboveScale))
                {
                    scale=Math.Min(normal,down);
                    available.Height=below;
                    y=mini.Bottom+margin;
                    x=mini.Left;
                }
                else if (horizontal>=aboveScale)
                {
                    scale=Math.Min(normal,horizontal);
                    available.Width=Math.Max(right,left);
                    onLeft=left>right;
                    x=mini.Right+margin;
                    y=mini.Top;
                }
                else
                {
                    scale=Math.Min(normal,up);
                    available.Height=above;
                    x=mini.Left;
                    onTop=true;
                }
            }
            if (scale<=0) return Rectangle.Empty;
            // Choose the free corner using the preset footprint before extending it.
            // Otherwise resizing below a HUD panel could move the map to its right or hide it.
            if (windows.Count!=0 && (manual || !atlas.PreferredSize.IsEmpty) && (position==Under || position==0) && !onLeft && !onTop)
            {
                float anchorScale=manual?atlas.FitInterface(available):scale;
                int baseW=(int)Math.Ceiling(AtlasView.BaseWidth*anchorScale);
                int baseH=(int)Math.Ceiling((manual?AtlasView.MinLayoutHeight:height)*anchorScale);
                var anchor=new Rectangle(Math.Min(x,client.Width-baseW-margin),Math.Min(y,client.Height-baseH-margin),baseW,baseH);
                if (Overlaps(anchor,windows)) anchor=BesidePanels(client,anchor,windows,mini,margin);
                if (!anchor.IsEmpty)
                {
                    x=anchor.X; y=anchor.Y;
                    available.Width=Math.Min(available.Width,client.Width-x-margin);
                    available.Height=Math.Min(available.Height,client.Height-y-margin);
                    foreach(var window in windows) LimitByPanel(ref available,anchor,window,margin);
                    LimitByPanel(ref available,anchor,mini,margin);
                }
            }
            scale=atlas.Arrange(scale,available);
            int w=(int)Math.Ceiling(atlas.Width*scale),h=(int)Math.Ceiling(atlas.LayoutHeight*scale);
            if (onLeft) x=mini.Left-margin-w;
            if (onTop) y=mini.Top-margin-h;
            if (position!=Under)
            {
                if ((position&1)!=0) x=client.Width-w-margin;
                if ((position&2)!=0) y=client.Height-h-margin;
            }
            var room=new Rectangle(Math.Max(0,Math.Min(x,client.Width-w-margin)),
                Math.Max(0,Math.Min(y,client.Height-h-margin)),w,h);
            if (Overlaps(room,windows) || (windows.Count!=0 && room.IntersectsWith(mini)))
            {
                room=BesidePanels(client,room,windows,mini,margin);
                if (room.IsEmpty) return Rectangle.Empty;
            }
            room.Height=(int)Math.Ceiling(atlas.Height*scale);
            return room;
        }

        static void LimitByPanel(ref Size available,Rectangle anchor,Rectangle panel,int gap)
        {
            if (panel.IsEmpty || anchor.Left>=panel.Right || anchor.Top>=panel.Bottom) return;
            if (anchor.Bottom<=panel.Top)
                available.Height=Math.Min(available.Height,Math.Max(anchor.Height,panel.Top-gap-anchor.Top));
            else if (anchor.Right<=panel.Left)
                available.Width=Math.Min(available.Width,Math.Max(anchor.Width,panel.Left-gap-anchor.Left));
        }

        static bool Overlaps(Rectangle room,List<Rectangle> windows)
        {
            foreach(var panel in windows) if (room.IntersectsWith(panel)) return true;
            return false;
        }

        static Rectangle BesidePanels(Size client,Rectangle room,List<Rectangle> windows,Rectangle mini,int gap)
        {
            // Keep the map column when possible. Consider each open panel
            // independently so gaps between dragged panels are usable too.
            int count=windows.Count+(mini.IsEmpty?0:1);
            int homeX=room.Left,homeY=room.Top;
            var screen=new Rectangle(Point.Empty,client);
            for(int i=-1;i<2*count;i++)
            {
                var side=i>=0 && i/2<windows.Count?windows[i/2]:mini;
                room.X=i<0?homeX:i%2==0?side.Right+gap:side.Left-gap-room.Width;
                if (room.Left<0 || room.Right>client.Width) continue;
                for(int j=-1;j<2*count;j++)
                {
                    var panel=j>=0 && j/2<windows.Count?windows[j/2]:mini;
                    room.Y=j<0?homeY:j%2==0?panel.Bottom+gap:panel.Top-gap-room.Height;
                    if (screen.Contains(room) && !Overlaps(room,windows) && !room.IntersectsWith(mini))
                        return room;
                }
            }
            // The window hides temporarily. The hotkey state, route and zoom stay intact.
            return Rectangle.Empty;
        }
        internal void Present(List<WorldMember> data,Point origin,Size client,Party party,long now)
        {
            if (data!=null) view.Events.Roster(data);
            if (ReadBosses(party,bossClock.ElapsedMilliseconds) && search!=null && (search.Visible || suspendedList))
                search.RefreshTimers();
            if (data!=null)
            {
                sampledArea=data.Count>0 ? party.Here : 0;
                if (data.Count>0 && (character!=data[0].Name || menuHints!=null))
                {
                    bool changed=character!=data[0].Name;
                    character=data[0].Name;
                    Stargates profile;
                    if (String.IsNullOrWhiteSpace(character)) profile=new Stargates();
                    else if (!stargates.TryGetValue(character,out profile)) stargates[character]=profile=new Stargates();
                    bool updated=profile.Sync(view.Map,menuHints);
                    if (menuHints!=null && (!menuSeen || changed))
                    {
                        profile.Synced=DateTime.Now.ToString("HH:mm:ss");
                        menuSeen=true;
                    }
                    if (changed || updated) { view.LoadGates(profile); Invalidate(); }
                    if (changed) SetFaction(factions.Get(character));
                }
                if (view.Update(data)) Invalidate();
                if (data.Count!=0 && search!=null && (search.Visible || suspendedList))
                    search.UpdateOrigin(view.Origin,view.MyFaction);
                due=now+350;
            }
            DateTime stamp=DateTime.UtcNow;
            view.Events.Tick(stamp);
            if (sender.Active)
                sender.Advance(view.Events,game,party,bossClock.ElapsedMilliseconds,
                    !bosses.Active && party.Here!=0 && party.Members>0 && GetForegroundWindow()==game);
            if (opened && (paintedRevision!=view.Events.Revision ||
                (view.HasVisibleCountdown && now>=nextCountdown)))
            {
                paintedRevision=view.Events.Revision;
                nextCountdown=now+1000;
                nextPulse=now+90;
                Invalidate();
            }
            else if (opened && Visible && now>=nextPulse && view.DotCount>0)
            {
                nextPulse=now+90;
                // Flush one small invalidation at a time. If Windows combines it
                // with a pending resize, hover or map change, OnPaint draws normally.
                for(int i=0;i<view.DotCount;i++)
                {
                    Rectangle rect=view.DotBounds(i,factor);
                    if (rect.IsEmpty) continue;
                    paintingDot=i;
                    try { Invalidate(rect); Update(); }
                    finally { paintingDot=-1; }
                }
            }
            Step next=view.Path!=null && view.Path.Count>1?view.Path[1]:null;
            if (passive)
            {
                if (opened) PresentMap(origin,client,party);
                return;
            }
            bool needCue=Tracking || (opened && next!=null && next.Passage!=CityPassage.None);
            if (needCue && sampledArea!=party.Here) due=0;
            Guidance cue=null;
            if (needCue && next!=null && !next.Instant && sampledArea==party.Here)
            {
                cue=party.Guide(view.Map,next,sampledArea,now);
                if (GetForegroundWindow()!=game) { LeaveForeground(); return; }
            }
            if (view.SetCityCue(cue)) Invalidate();
            float scale=Math.Max(1f,Math.Min(3f,party.Scale));
            if (Tracking && next!=null && next.Instant && sampledArea==party.Here && sampledArea!=0)
                arrow.ShowInstruction(next.Instruction,client,origin,scale,now);
            else if (Tracking && cue!=null) arrow.Show(cue,client,origin,scale,now);
            else arrow.Hide();
            if (opened) PresentMap(origin,client,party);
        }
        void PresentMap(Point origin,Size client,Party party)
        {
            gameOrigin=origin; gameSize=client; miniMap=party.MiniMap;
            panels.Clear(); panels.AddRange(party.OpenPanels);
            PositionMap();
            if (Visible) StackOverGame();
        }

        static bool IsTopmost(IntPtr hwnd)
        {
            const int GwlExStyle=-20, WsExTopmost=8;
            return hwnd!=IntPtr.Zero && (GetWindowLong(hwnd,GwlExStyle)&WsExTopmost)!=0;
        }
        static void StackAbove(Form overlay,IntPtr below,bool topmost)
        {
            const uint Prev=3, NoMove=2, NoSize=1, NoActivate=0x10, NoOwnerZOrder=0x200;
            if (overlay.TopMost!=topmost) overlay.TopMost=topmost;
            var above=GetWindow(below,Prev);
            if (above==overlay.Handle) return;
            // Inserting after a topmost window can promote an ordinary window.
            // HWND_TOP stays inside the overlay's own band without activation.
            if (!topmost && IsTopmost(above)) above=IntPtr.Zero;
            SetWindowPos(overlay.Handle,above,0,0,0,0,NoMove|NoSize|NoActivate|NoOwnerZOrder);
        }
        void StackOverGame()
        {
            if (game==IntPtr.Zero || !IsWindow(game)) return;
            bool topmost=IsTopmost(game);
            StackAbove(this,game,topmost);
            if (search!=null && search.Visible) StackAbove(search,Handle,topmost);
        }
        void PositionMap()
        {
            float next;
            Rectangle bounds=PlaceAtlas(gameSize,miniMap,panels,view,scaleIndex,corner,out next);
            if (bounds.IsEmpty) { HideTemporarily(); return; }
            bounds.Offset(gameOrigin);
            if (next!=factor) { factor=next; Invalidate(); }
            if (Bounds!=bounds) { Bounds=bounds; Invalidate(); }
            if (!Visible) Show();
            if (search!=null && (search.Visible || suspendedList))
            {
                search.Align(SearchPosition(),factor);
                if (suspendedList)
                {
                    suspendedList=false;
                    if (!search.Visible) search.Show(this);
                }
            }
        }
        void HideTemporarily()
        {
            if (Visible)
            {
                bool resume=search!=null && search.Visible && search.Pinned;
                Hide();
                suspendedList=resume;
            }
        }
        internal void SuspendMap()
        {
            arrow.Hide(); sampledArea=0;
            HideTemporarily();
            due=0;
        }

        Point Logical(Point pt) {return new Point((int)(pt.X/factor),(int)(pt.Y/factor));}
        void DragCorner(Point cursor)
        {
            int dx=cursor.X-resizeStart.X,dy=cursor.Y-resizeStart.Y;
            if (dx==0 && dy==0) view.PreferredSize=originalPreference;
            else view.RequestSize(new Size(startSize.Width+dx,startSize.Height+dy));
            PositionMap();
        }
        void FinishResize()
        {
            if (!resizing) return;
            resizing=false;
            Capture=false;
            Cursor=Cursors.Default;
            view.GripHover=false;
            Invalidate();
            if (view.PreferredSize==originalPreference) return;
            // Save the visible result, even if the pointer was pulled past the edge of the game.
            view.KeepVisibleSize(factor);
            foreach(ToolStripMenuItem item in sizeMenu.DropDownItems) item.Checked=false;
            SaveOptions();
        }
        readonly Timer transition=new Timer{Interval=16};
        long hoverStart;
        Rectangle ToolbarPixels { get {return new Rectangle(0,0,Width,(int)Math.Floor((AtlasView.Header-1)*factor));} }
        void AnimateHeader(object sender,EventArgs e)
        {
            float t=Math.Min(1,(bossClock.ElapsedMilliseconds-hoverStart)/125f);
            if (!Visible || view.LegendOpen || view.ChoosingFaction || view.HeaderHover<0)
            {
                transition.Stop();
                view.HoverProgress=1;
                return;
            }
            if (t>=1) transition.Stop();
            view.HoverProgress=1-(1-t)*(1-t);
            Invalidate(ToolbarPixels);
        }
        void HoverAt(Point point,int wheel=0)
        {
            int old=view.HeaderHover;
            AtlasView.PaintAreas areas;
            if (!view.PointerDamage(point,wheel,factor,out areas)) return;
            if (old!=view.HeaderHover)
            {
                transition.Stop();
                view.HoverProgress=1;
                if (view.HeaderHover>=0 && SystemInformation.IsMenuAnimationEnabled)
                {
                    hoverStart=bossClock.ElapsedMilliseconds;
                    view.HoverProgress=0;
                    transition.Start();
                }
            }
            // Flush disjoint areas in order, otherwise Windows merges them into
            // one large rectangular update extending from the tile to the footer.
            if (!areas.First.IsEmpty)
            {
                Invalidate(areas.First);
                if (!areas.Second.IsEmpty || !areas.Footer.IsEmpty) Update();
            }
            if (!areas.Second.IsEmpty)
            {
                Invalidate(areas.Second);
                if (!areas.Footer.IsEmpty) Update();
            }
            if (!areas.Footer.IsEmpty) Invalidate(areas.Footer);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (paintingDot>=0 && paintingDot<view.DotCount &&
                e.ClipRectangle==view.DotBounds(paintingDot,factor))
                view.PaintDot(e.Graphics,factor,paintingDot,e.ClipRectangle);
            else if ((view.LegendOpen || view.ChoosingFaction) && view.MenuInterior(factor).Contains(e.ClipRectangle))
                view.PaintMenu(e.Graphics,factor,e.ClipRectangle);
            else if (!view.LegendOpen && !view.ChoosingFaction && ToolbarPixels.Contains(e.ClipRectangle))
                view.PaintHeader(e.Graphics,factor);
            else view.PaintRegion(e.Graphics,factor,e.ClipRectangle);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button!=MouseButtons.Left) return;
            ctrlClick=ModifierKeys==Keys.Control && view.Canvas.Contains(Logical(e.Location)) &&
                !view.LegendOpen && !view.ChoosingFaction;
            if (!ctrlClick) pointGesture.Reset();
            if (search!=null && search.Visible) { StopSearch(true); if (!ctrlClick) return; }
            if (view.ResizeGrip.Contains(Logical(e.Location)))
            {
                view.CloseLegend(); view.CloseFactions();
                pressed=dragging=sliding=false;
                originalPreference=view.PreferredSize;
                resizeStart=PointToScreen(e.Location);
                startSize=ClientSize;
                resizing=view.GripHover=true;
                Cursor=Cursors.SizeNWSE;
                Capture=true;
                Invalidate();
                return;
            }
            pressed=true; dragging=false; start=last=Logical(e.Location);
            sliding=view.OpacityAt(start);
            if (!view.LegendOpen && !view.ChoosingFaction && view.PressControl(start)) Invalidate();
            Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (resizing) { DragCorner(PointToScreen(e.Location)); return; }
            var p=Logical(e.Location);
            bool grip=!pressed && view.ResizeGrip.Contains(p);
            if (view.GripHover!=grip) { view.GripHover=grip; view.ClearHover(); Invalidate(); }
            if (grip) { Cursor=Cursors.SizeNWSE; return; }
            if (view.LegendOpen || view.ChoosingFaction)
                Cursor=view.OpacityAt(p)?Cursors.SizeWE:view.PointAtLegend(p) || view.ChoosingFaction?Cursors.Hand:Cursors.Default;
            if (view.LegendOpen)
            {
                int opacity=view.OpacityPercent;
                if (pressed && sliding)
                {
                    view.SlideOpacity(p.X);
                    if (opacity!=view.OpacityPercent) Opacity=view.OpacityPercent/100.0;
                }
                bool oldHint=view.UndimHint;
                Rectangle dirty=view.UpdateLegendHover(p,factor);
                if (oldHint!=view.UndimHint) Invalidate(new Rectangle(0,(int)(view.Canvas.Bottom*factor),
                    Width,(int)Math.Ceiling(AtlasView.Info*factor)+1));
                if (opacity!=view.OpacityPercent) dirty=view.MenuInterior(factor);
                if (!dirty.IsEmpty) Invalidate(dirty);
                return;
            }
            if (view.ChoosingFaction)
            {
                if (view.HoverFaction(p)) Invalidate(view.MenuInterior(factor));
                return;
            }
            if (pressed && view.Canvas.Contains(start) && (dragging || Math.Abs(p.X-start.X)+Math.Abs(p.Y-start.Y)>4))
            {
                bool moved=view.Pan(p.X-last.X,p.Y-last.Y);
                if (!dragging) { view.ClearHover(); Invalidate(); }
                else if (moved) Invalidate(view.MapPixels(factor,false));
                dragging=true; last=p; Cursor=Cursors.SizeAll;
            }
            else
            {
                HoverAt(p);
                Cursor=view.SearchBox.Contains(p)?Cursors.IBeam:
                    view.HasTarget || view.IsControl(p) || view.IsGateTarget(p) || view.IsEventTarget(p)?Cursors.Hand:Cursors.Default;
            }
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) { pressed=false; FinishResize(); if (view.PressControl(new Point(-1,-1))) Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (resizing)
            {
                if (e.Button==MouseButtons.Left) { DragCorner(PointToScreen(e.Location)); FinishResize(); }
                base.OnMouseUp(e);
                return;
            }
            bool click=pressed && !dragging && e.Button==MouseButtons.Left;
            if (dragging) Cursor=Cursors.Default;
            pressed=false; dragging=false; Capture=false;
            base.OnMouseUp(e);
            Point p=Logical(e.Location);
            if (click && ctrlClick)
            {
                Site target=view.PointTarget(p);
                long now=bossClock.ElapsedMilliseconds;
                if (target!=null && pointGesture.Click(target,e.Location,now))
                {
                    sender.Begin(view.Events,target,game==GetForegroundWindow()?game:IntPtr.Zero,now,bosses.Active);
                    nextRead=0;
                    due=0;
                }
                if (target==null) pointGesture.Reset();
            }
            else if (click && sliding)
            {
                view.SlideOpacity(p.X);
                Opacity=view.OpacityPercent/100.0;
                SaveOptions();
            }
            else if (click)
            {
                var oldPath=view.Path;
                var previous=view.Layers;
                bool hidden=view.HideParty,stepsHidden=view.HideSteps,follow=view.Follow,clear=view.NoDimming;
                if (view.BrowseAt(start) && view.BrowseAt(p)) OpenSearch(true);
                else if (!view.ClickLegend(p) && !view.ClickFaction(p,PickFaction))
                {
                    if (AtlasView.KeyButton.Contains(start) && AtlasView.KeyButton.Contains(p)) EditShortcut();
                    else if (view.SearchBox.Contains(start) && view.SearchBox.Contains(p)) OpenSearch();
                    else if (view.Layers!=Layer.None && view.MatchList.Contains(p)) OpenSearch(true);
                    else if (view.Click(p)) Toggle();
                }
                if (view.Path!=oldPath) { arrow.Hide(); due=0; }
                if (previous!=view.Layers || hidden!=view.HideParty || stepsHidden!=view.HideSteps ||
                    follow!=view.Follow || clear!=view.NoDimming) SaveOptions();
            }
            if (!click) pointGesture.Reset();
            sliding=ctrlClick=false;
            Invalidate();
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (resizing || view.ChoosingFaction || view.LegendOpen) return;
            HoverAt(Logical(e.Location),e.Delta);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!view.GripHover && !resizing && !view.LegendOpen && !view.ChoosingFaction)
            {
                HoverAt(new Point(-1,-1));
                return;
            }
            view.GripHover=resizing; view.ClearHover();
            if (view.LegendOpen) view.HoverLegend(new Point(-1,-1));
            if (view.ChoosingFaction) view.HoverFaction(new Point(-1,-1));
            Invalidate();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (SymbolSettings!=null) SymbolSettings.Dispose();
                if (TravelSettings!=null) TravelSettings.Dispose();
                transition.Dispose();
                view.ReleaseDrawingResources();
                arrow.Dispose();
                ReleaseKey();
                if (search!=null) search.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

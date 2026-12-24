using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Reflection;

[assembly: AssemblyTitle(NwnParty.Ui.AppName)]
[assembly: AssemblyProduct(NwnParty.Ui.AppName)]
[assembly: AssemblyDescription("Cormyr map and navigation for Neverwinter Nights: Enhanced Edition")]
[assembly: AssemblyVersion("1.14.6.0")]
[assembly: AssemblyFileVersion("1.14.6.0")]
[assembly: AssemblyInformationalVersion("1.14.6")]

namespace NwnParty
{
    internal static class Artwork
    {
        public static Bitmap Make(string text,float scale,bool map,int limit,int fontSize)
        {
            using (var font=new Font("Segoe UI",scale*fontSize,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var brush=new SolidBrush(map?AtlasStyle.Jade:AtlasStyle.Ivory))
            using (var outline=new Pen(Color.FromArgb(90,brush.Color),1))
            using (var background=new SolidBrush(Color.FromArgb(226,AtlasStyle.Ink)))
            using (var format=new StringFormat {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
                FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
            {
                int w;
                // Match DrawString at every size. GDI TextRenderer can underestimate large names.
                using (var sample=new Bitmap(1,1))
                using (var g=Graphics.FromImage(sample))
                {
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    int padding=Math.Max(6,(int)Math.Ceiling((map?7:5)*scale));
                    w=(int)Math.Ceiling(g.MeasureString(text,font,PointF.Empty,format).Width)+padding;
                }
                w=Math.Min(limit,w);
                int h=(int)Math.Ceiling(font.GetHeight(96)+6*scale);
                var bmp=new Bitmap(Math.Max(12,w),h,PixelFormat.Format32bppPArgb);
                using (var g=Graphics.FromImage(bmp))
                using (var path=new GraphicsPath())
                {
                    int d=Math.Min(w-4,(int)(6*scale));
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    path.AddArc(1,1,d,d,180,90);
                    path.AddArc(w-d-2,1,d,d,270,90);
                    path.AddArc(w-d-2,h-d-2,d,d,0,90);
                    path.AddArc(1,h-d-2,d,d,90,90);
                    path.CloseFigure();
                    g.FillPath(background,path);
                    g.DrawPath(outline,path);
                    g.DrawString(text,font,brush,new RectangleF(3,0,w-6,h-1),format);
                }
                return bmp;
            }
        }
    }

    internal sealed class Display : ApplicationContext
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rectangle rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point origin);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr mode);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        readonly List<LabelWindow> windows=new List<LabelWindow>();
        readonly List<Rectangle> taken=new List<Rectangle>();
        readonly List<Caption> captions=new List<Caption>(8);
        readonly Timer timer=new Timer();
        readonly NotifyIcon tray=new NotifyIcon();
        readonly AtlasWindow atlas;
        readonly CrownShortcut crown=new CrownShortcut();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly ToolStripMenuItem map=new ToolStripMenuItem(){CheckOnClick=true,Checked=true};
        readonly ToolStripMenuItem area=new ToolStripMenuItem(){CheckOnClick=true,Checked=true};
        readonly ToolStripMenuItem mapFont,areaFont;
        readonly ToolStripItem exit;
        readonly FontSizes fonts=new FontSizes(System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NwnPartyLabels","fonts.ini"));
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Icon icon;
        Party party;
        IntPtr clientWindow;
        int otherApp;
        int previous;
        long retry,refresh,nextBackground;
        bool busy;

        Display(LanguageSettings language)
        {
            atlas=new AtlasWindow(tray);
            mapFont=fonts.CreateMenu(true,SaveFailed);
            areaFont=fonts.CreateMenu(false,SaveFailed);
            menu.Items.AddRange(new ToolStripItem[]{atlas.MenuItem,atlas.TravelSettings,atlas.SymbolSettings,new ToolStripSeparator(),map,area,new ToolStripSeparator(),
                atlas.ScaleMenu,atlas.FontMenu,atlas.LabelSizeMenu,mapFont,areaFont,new ToolStripSeparator()});
            menu.Items.Add("Язык / Language…",null,delegate {
                bool old=Ui.English;
                language.Choose();
                if (old==Ui.English) return;
                atlas.RefreshLanguage();
                fonts.RefreshMenu(mapFont,true);
                fonts.RefreshMenu(areaFont,false);
                RefreshLanguage();
            });
            exit=menu.Items.Add("",null,delegate { ExitThread(); });
            icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? (Icon)SystemIcons.Application.Clone();
            tray.ContextMenuStrip=menu;
            tray.Icon=icon;
            RefreshLanguage();
            tray.Visible=true;
            timer.Interval=50;
            timer.Tick+=delegate { if (!busy) Tick(); };
            timer.Start();
        }

        void RefreshLanguage()
        {
            map.Text=Ui.T("Имена на карте","Names on the minimap");
            area.Text=Ui.T("Локации у портретов","Areas by party portraits");
            exit.Text=Ui.T("Выход","Exit");
            Status(Ui.T("Ожидание игры","Waiting for the game"));
        }

        void SaveFailed()
        {
            tray.ShowBalloonTip(5000,Ui.AppName,Ui.T("Не удалось сохранить размеры шрифта. Они действуют до выхода из программы.","Could not save font sizes. Your changes apply until you exit."),ToolTipIcon.Warning);
        }

        int lastLabelCount=-1;
        void Status(string title)
        {
            lastLabelCount=-1;
            string value=Ui.AppName+" — "+title;
            if (tray.Text!=value) tray.Text=value;
        }

        static bool Free(Rectangle rect,List<Rectangle> occupied)
        {
            foreach(var other in occupied) if (other.IntersectsWith(rect)) return false;
            return true;
        }
        internal static Rectangle Position(Caption c,Size size,List<Rectangle> used,float s)
        {
            int gap=c.OnMap?(int)Math.Round(6*s):3;
            int x=c.Anchor.X-size.Width-gap;
            int y=c.Anchor.Y-size.Height/2;
            if (!c.OnMap) return new Rectangle(x,y,size.Width,size.Height);
            x=Math.Max(c.Bounds.Left,Math.Min(c.Bounds.Right-size.Width,c.Anchor.X-size.Width/2));
            for(int step=0;step<1+used.Count;step++)
            {
                int dy=gap+step*(size.Height+1);
                var r=new Rectangle(x,c.Anchor.Y-size.Height-dy,size.Width,size.Height);
                if (c.Bounds.Contains(r) && Free(r,used)) return r;
                r.Y=c.Anchor.Y+dy;
                if (c.Bounds.Contains(r) && Free(r,used)) return r;
            }
            // Dense clusters can spill over the map edge, but remain inside the game.
            for(int step=0;step<=used.Count;step++)
            {
                var r=new Rectangle(c.Bounds.Right+2,Math.Max(0,y)+step*(size.Height+1),size.Width,size.Height);
                if (Free(r,used)) return r;
            }
            return Rectangle.Empty;
        }

        void Reset()
        {
            crown.ResetShortcut();
            atlas.Detach();
            if (party!=null) party.Dispose();
            party=null;
            clientWindow=IntPtr.Zero;
            otherApp=0;
            foreach (var w in windows) w.Dispose();
            windows.Clear();
            captions.Clear();
        }
        bool AnotherClient(int pid)
        {
            if (pid<=0 || pid==otherApp) return false;
            try
            {
                using(var proc=Process.GetProcessById(pid))
                    if (String.Equals(proc.ProcessName,"nwmain",StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (ArgumentException) { return false; } // The foreground window went away.
            catch (InvalidOperationException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return false; }
            otherApp=pid;
            return false;
        }
        void Tick()
        {
            busy=true;
            int used=windows.Count;
            try
            {
                if (atlas.HandlePopup(party)) { crown.ResetShortcut(); return; }
                used=0;
                IntPtr hwnd=GetForegroundWindow();
                if (hwnd!=clientWindow || IsIconic(hwnd)) crown.ResetShortcut();
                int pid;
                GetWindowThreadProcessId(hwnd,out pid);
                long now=clock.ElapsedMilliseconds;
                bool background=party!=null && pid!=previous && !AnotherClient(pid);
                if (background)
                {
                    // The tray, desktop and unrelated apps do not replace the current NWN client.
                    int owner;
                    if (GetWindowThreadProcessId(clientWindow,out owner)==0 || owner!=previous)
                    {
                        Reset(); previous=0; retry=0;
                        Status(Ui.T("Ожидание игры","Waiting for the game"));
                        return;
                    }
                    hwnd=clientWindow;
                    pid=owner;
                    atlas.LeaveForeground();
                }
                if (pid!=previous) { timer.Interval=50; Reset(); previous=pid; retry=0; }
                if (pid<=0 || now<retry) return;
                if (IsIconic(hwnd) || !IsWindowVisible(hwnd))
                {
                    if (party!=null) { atlas.LeaveForeground(); atlas.SuspendMap(); }
                    return;
                }
                if (background)
                {
                    if (!atlas.Opened || now<nextBackground) return;
                    nextBackground=now+350;
                }
                else { otherApp=0; nextBackground=0; }
                if (party==null)
                {
                    retry=clock.ElapsedMilliseconds+1200;
                    using (var proc=Process.GetProcessById(pid))
                    {
                        if (!String.Equals(proc.ProcessName,"nwmain",StringComparison.OrdinalIgnoreCase))
                        {
                            // No attached game and no active hotkeys. Restore the
                            // normal cadence as soon as the foreground PID changes.
                            timer.Interval=200;
                            retry=clock.ElapsedMilliseconds+15000;
                            Status(Ui.T("Ожидание игры","Waiting for the game"));
                            return;
                        }
                        party=new Party(proc);
                        timer.Interval=50;
                        retry=0;
                    }
                }
                Rectangle client;
                Point origin=Point.Empty;
                if (!GetClientRect(hwnd,out client) || !ClientToScreen(hwnd,ref origin) ||
                    client.Width<320 || client.Height<240) { atlas.Detach(); return; }
                clientWindow=hwnd;
                var sample=atlas.BeginFrame(hwnd,now,party,!background);
                var all=party.Frame(client.Size,!background && map.Checked,!background && area.Checked,
                    sample,atlas.Opened || crown.Pending,captions);
                if (!background && GetForegroundWindow()!=hwnd) { atlas.LeaveForeground(); return; }
                atlas.Present(sample,origin,client.Size,party,now);
                if (background || GetForegroundWindow()!=hwnd) return;
                if (atlas.CanTransfer && !menu.Visible) crown.Tick(hwnd,party,origin,client.Size);
                else crown.ResetShortcut();
                taken.Clear();
                bool refreshNow=clock.ElapsedMilliseconds>=refresh;
                if (refreshNow) refresh=clock.ElapsedMilliseconds+500;
                float scale=Math.Max(1f,Math.Min(3f,party.Scale));
                foreach (var item in all)
                {
                    if (used==windows.Count) windows.Add(new LabelWindow());
                    LabelWindow win=windows[used];
                    int fontSize=fonts.Get(item.OnMap);
                    int standard=item.OnMap ? FontSizes.DefaultMap : FontSizes.DefaultArea;
                    float widthScale=scale*Math.Max(1f,(float)fontSize/standard);
                    int limit=item.OnMap ? Math.Min(item.Bounds.Width,(int)(170*widthScale)) :
                        Math.Min(client.Width/2,(int)(390*widthScale));
                    if (limit<20) continue;
                    Size size=win.Prepare(item,scale,limit,fontSize);
                    var box=Position(item,size,taken,scale);
                    if (box.IsEmpty || !client.Contains(box)) continue;
                    if (item.OnMap) taken.Add(box);
                    win.Place(new Point(origin.X+box.X,origin.Y+box.Y),refreshNow);
                    used++;
                }
                if (used!=lastLabelCount)
                {
                    Status(Ui.T("Подписей ","Labels · ")+used);
                    lastLabelCount=used;
                }
            }
            catch (System.IO.EndOfStreamException) { used=0; crown.ResetShortcut(); atlas.SuspendMap(); Status(Ui.T("Загрузка локации","Loading area")); }
            catch (Exception ex)
            {
                Reset();
                used=0;
                Status(ex is System.IO.InvalidDataException ? Ui.T("Другая версия NWN","Unsupported NWN version") : Ui.T("Проверь доступ к NWN","Check access to NWN"));
                retry=clock.ElapsedMilliseconds+900;
            }
            finally
            {
                busy=false;
                for(int i=used;i<windows.Count;i++) if (windows[i].Visible) windows[i].Hide();
            }
        }

        protected override void ExitThreadCore()
        {
            timer.Stop(); timer.Dispose(); Reset();
            crown.Dispose(); atlas.Dispose(); tray.Visible=false; tray.Dispose(); menu.Dispose(); icon.Dispose();
            base.ExitThreadCore();
        }

        [STAThread]
        static void Main()
        {
            bool first;
            // Share the single-instance lock with older builds that use the same hotkeys.
            using (var gate=new System.Threading.Mutex(true,@"Local\NWNPartyLabels01",out first))
            {
                var language=new LanguageSettings(System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NwnPartyLabels","language.ini"));
                Ui.English=language.English;
                if (!first) { MessageBox.Show(Ui.T("Карта уже запущена. Проверь значки рядом с часами Windows.","The map is already running. Check the Windows system tray."),Ui.AppName); return; }
                try { if (!SetProcessDpiAwarenessContext(new IntPtr(-4))) SetProcessDPIAware(); }
                catch (EntryPointNotFoundException) { SetProcessDPIAware(); }
                Application.EnableVisualStyles();
                if (!language.SkipPrompt) language.Choose();
                Application.Run(new Display(language));
            }
        }
    }
}

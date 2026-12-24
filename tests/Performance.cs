using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NwnParty
{
    internal sealed partial class LocationSearch
    {
        internal void DrawCountdown(Graphics g)
        {
#if PARTIAL_SCROLL
            var clip=CountdownBounds;
#else
            var clip=ClientRectangle;
#endif
            var state=g.Save();
            g.SetClip(clip);
            using(var paper=new SolidBrush(BackColor)) g.FillRectangle(paper,clip);
            using(var e=new PaintEventArgs(g,clip)) OnPaint(e);
            g.Restore(state);
        }
    }

    internal sealed partial class AtlasView
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        static void Bench(string title,int count,Action<int> work)
        {
            for(int i=0;i<8;i++) work(i);
            var results=new double[7]; long size=0;
            for(int n=0;n<results.Length;n++)
            {
                var timer=new Stopwatch();
                var start=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                timer.Start();
                for(int i=0;i<count;i++) work(i);
                timer.Stop();
                size+=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-start;
                results[n]=timer.Elapsed.TotalMilliseconds/count;
            }
            Array.Sort(results);
            Console.WriteLine("{0}: {1:F3} ms ({2:F3} to {3:F3}), {4:F1} KiB/op",title,results[3],results[0],results[6],size/1024.0/results.Length/count);
        }
        void MovePointer(Point point,Graphics g,float scale,int wheel=0)
        {
#if PARTIAL_SCROLL
            PaintAreas areas;
            if (!PointerDamage(point,wheel,scale,out areas)) return;
            if (!areas.First.IsEmpty) PaintRegion(g,scale,areas.First);
            if (!areas.Second.IsEmpty) PaintRegion(g,scale,areas.Second);
            if (!areas.Footer.IsEmpty) PaintRegion(g,scale,areas.Footer);
#else
            if (wheel!=0) { if (Wheel(point,wheel)) Paint(g,scale); return; }
#if BASELINE
            if (Hover(point)) Paint(g,scale);
#else
            Rectangle upper,lower;
            if (!HoverDamage(point,scale,out upper,out lower)) return;
            if (!upper.IsEmpty) PaintRegion(g,scale,upper);
            if (!lower.IsEmpty) PaintRegion(g,scale,lower);
#endif
#endif
        }
        void PaintMove(Graphics g,float scale,bool zoom)
        {
#if BASELINE
            Paint(g,scale);
#else
            PaintRegion(g,scale,MapPixels(scale,zoom));
#endif
        }
        [STAThread] static void Main()
        {
            SetProcessDPIAware();
            AppDomain.MonitoringIsEnabled=true;
            var v=new AtlasView{NoDimming=true,Symbols=Layer.All&~(Layer.Advanced|Layer.Lesser|Layer.Greater),HotKey="F"};
            v.ResizeCanvas(797,611);
            v.SetFaction(Faction.DragonCult);
            var party=new List<WorldMember>{new WorldMember("Arden","Dragon Keep - City Core")};
            v.Update(party);
            v.SetLayers(Layer.Mini|Layer.Dragon);
            var goal=v.Map.Find("Fire Guard Castle - Hall (55)");
            v.SelectGoal(goal);
            v.Click(new Point(v.Width-143,v.Canvas.Bottom+Info+14));
            float scale=2052f/1320;
            Console.WriteLine("Map {0:F0}% with {1} steps and {2} variants",v.Zoom*100,v.Path.Count-1,v.ChoiceCount);
            using(var bmp=new Bitmap((int)Math.Ceiling(v.Width*scale),(int)Math.Ceiling(v.Height*scale)))
            using(var g=Graphics.FromImage(bmp))
            {
                Console.WriteLine(bmp.Size);
                if (v.Path.Count!=10 || v.ChoiceCount!=3) throw new Exception("Unexpected benchmark route");
                Bench("Same roster",2000,i=>v.Update(party));
                var index=new LocationIndex(v.Map);
                var queries=new[]{"road","spider","storm horns","fork","сукт","giants lair","tyr","dragon"};
                Bench("Find area",100,i=>index.Find(queries[i%queries.Length]));
                var timers=new BossTimers();
                string report="Bosses cooldowns\n";
                foreach(var boss in BossInfo.All) report+=" - "+boss.Name+" status: not ready! ~60 minute(s) left.\n";
                if (!timers.Accept(report,DateTime.UtcNow)) throw new Exception("Test timer report rejected");
                using(var search=new LocationSearch(v.Map,delegate {},delegate {},timers,delegate {}))
                {
                    search.Prepare(Point.Empty,1.5f,"",v.Map.Sites,v.Origin);
                    search.SelectTab(true);
                    if (search.TimerCount<7) throw new Exception("Test timer page incomplete");
                    // TextRenderer uses GDI. Give it a WinForms drawing buffer
                    // of the size of the list, as it would have on screen.
                    using(var buffer=BufferedGraphicsManager.Current.Allocate(g,search.ClientRectangle))
                        Bench("Timer refresh",24,i=>search.DrawCountdown(buffer.Graphics));
                }
                Bench("Select goal incl. alternatives",100,i=>v.SelectGoal(goal));
                var label=new NwnParty.Caption{OnMap=true,Anchor=new Point(115,120),Bounds=new Rectangle(0,0,320,350)};
                var taken=new List<Rectangle>{new Rectangle(100,75,60,35),new Rectangle(100,130,60,35)};
                Bench("HUD label",10000,i=>Display.Position(label,new Size(80,18),taken,1.4f));
                v.Paint(g,scale);
                Bench("Hover choice",24,i=>{var r=v.ChoiceBounds(i%3);v.MovePointer(new Point(r.X+8,r.Y+8),g,scale);});
                v.ClearHover();
                Bench("Repeated paint",16,i=>v.Paint(g,scale));
                Bench("Repaint after hover",16,i=>{v.MovePointer(Point.Round(v.Screen(v.Path[3+(i%5)].Place.Center)),g,scale);});
                v.ClearHover();
                Bench("Scroll route",16,i=>v.MovePointer(new Point(75,v.StepsTop+38),g,scale,i%2==0?-120:120));
                v.ClearHover();
#if STEPS_BUTTON
                v.SetHiddenSteps(true);
                v.Paint(g,scale);
                Bench("Hover with hidden steps",16,i=>v.MovePointer(Point.Round(v.Screen(v.Path[3+(i%5)].Place.Center)),g,scale));
                v.SetHiddenSteps(false);
#endif
                v.Paint(g,scale);
                Bench("Pan and paint",16,i=>{v.Pan((i%2==0?1:-1)*10,0);v.PaintMove(g,scale,false);});
                Bench("Zoom and paint",10,i=>{v.ZoomAt(v.Middle,i%2==0?1.33f:1/1.33f);v.PaintMove(g,scale,true);});
                v.Fit(false);
                Bench("Close pan",12,i=>{v.Pan((i%2==0?1:-1)*10,0);v.PaintMove(g,scale,false);});
                v.Fit(true);
                Bench("Full world",10,i=>v.Paint(g,scale));
                Bench("Hover in overview",16,i=>v.MovePointer(Point.Round(v.Screen(v.Path[3+(i%5)].Place.Center)),g,scale));
                v.ClearHover();
                v.SelectGoal(null);
                Bench("World no path",10,i=>v.Paint(g,scale));
            }
            v.ReleaseDrawingResources();
        }
    }
}

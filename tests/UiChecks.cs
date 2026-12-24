using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NwnParty
{
    internal sealed partial class AtlasView
    {
        internal Point SwordCenter(Site site)
        {
            var box=swordBoxes[site];
            return Point.Round(new PointF(box.Left+box.Width/2,box.Top+box.Height/2));
        }
        internal int VisibleKills {get {return battlePopup.IsEmpty?0:battleEnd-battleFirst;}}
    }

    internal sealed partial class LocationSearch
    {
        internal bool KeepsFocusAt(int x,int y)
        {
            return KeepGameFocus(new Point(Px(x),Px(y)));
        }

        internal void ClickAt(int x,int y)
        {
            var e=new MouseEventArgs(MouseButtons.Left,1,Px(x),Px(y),0);
            OnMouseMove(e);
            OnMouseUp(e);
        }
    }

    // Exercise the same forms and drawing routines without a client, a game
    // window handle, real hotkeys, chat commands or a saved character profile.
    static class UiChecks
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        static void Check(bool ok,string what)
        {
            if (!ok) throw new Exception(what);
        }

        static string FileName(string name)
        {
            return Path.Combine("bin","screens",name+(Ui.English?"-en":"")+".png");
        }

        static void Snapshot(AtlasView atlas,float scale,string name)
        {
            using(var picture=new Bitmap((int)Math.Ceiling(atlas.Width*scale),(int)Math.Ceiling(atlas.Height*scale)))
            using(var g=Graphics.FromImage(picture))
            {
                atlas.Paint(g,scale);
                picture.Save(FileName(name),ImageFormat.Png);
            }
        }

        static void Window(Control window,string name)
        {
            // WM_PRINT skips children of invisible forms. Exercise the live
            // WinForms layout off the desktop, then capture its client area.
            var form=window as Form;
            if (form!=null)
            {
                form.StartPosition=FormStartPosition.Manual;
                form.Location=new Point(-30000,-30000);
                form.ShowInTaskbar=false;
                form.Show();
                form.Update();
            }
            foreach(Control c in window.Controls)
            {
                using(var g=c.CreateGraphics()) { }
                Check(window.ClientRectangle.Contains(c.Bounds),name+" layout: "+c.Bounds);
            }
            using(var picture=new Bitmap(window.Width,window.Height))
            {
                window.DrawToBitmap(picture,new Rectangle(Point.Empty,window.Size));
                if (form==null) picture.Save(FileName(name),ImageFormat.Png);
                else
                {
                    var r=form.RectangleToScreen(form.ClientRectangle);
                    r.Offset(-form.Left,-form.Top);
                    using(var client=picture.Clone(r,picture.PixelFormat)) client.Save(FileName(name),ImageFormat.Png);
                    form.Hide();
                }
            }
        }

        static void TestPvp()
        {
            var v=new AtlasView();
            try
            {
                var now=DateTime.UtcNow;
                var area=v.Map.Find("Dragon Keep - Castle");
                const string prefix="SERVER : [Shout] ";
                const string direct="Aster Vale (40) killed Искра (38)";
                const string classic="Искра (38) is no more! Killer: Aster Vale (40)";
                const string where="Area: Dragon Keep - Castle";
                foreach(string text in new[]{direct,classic})
                    foreach(string tag in new[]{""," [3vs3]"," [2 VS 2]"})
                    {
                        var events=new MapEvents(v.Map);
                        var row="[21:30:01] "+prefix+text+tag+" "+where;
                        new PvpLog().Read(new List<string>{row},0,events,now,8);
                        Check(events.Battles.ContainsKey(area),"unrecognized PvP report: "+row);
                        var kill=events.Battles[area][0];
                        Check(kill.Killer=="Aster Vale" && kill.Victim=="Искра","wrong PvP roles: "+row);
                    }

                var log=new PvpLog();
                var feed=v.Events;
                log.Read(new List<string>{"Player : [Shout] "+direct+" "+where,
                    "SERVER : [Party] "+direct+" "+where,prefix+direct,"Ally : [Party] message",where,
                    prefix+direct+" Area: Unknown arena",prefix+direct},0,feed,now.AddSeconds(-10),8);
                log.Read(new List<string>{where},0,feed,now.AddSeconds(-5),8);
                Check(feed.Battles.Count==0,"ignore unrelated chat, unknown locations and stale fragments");

                v.Update(new List<WorldMember>{new WorldMember("Arden","Dragon Keep - Approach")});
                v.ChooseResult(area,true);
                log.Read(new List<string>{prefix+"Aster Vale (40) killed","Искра (38) [3vs3]"},0,feed,now.AddSeconds(-4),8);
                Check(feed.Battles.Count==0,"wait for the PvP area");
                log.Read(new List<string>{"Area: Dragon Keep -","Castle"},0,feed,now.AddSeconds(-3),8);
                new PvpLog().Read(new List<string>{prefix+direct+" [3vs3] "+where},0,feed,now.AddSeconds(-3),16);
                Check(feed.Battles[area].Count==1,"one battle across two chat panes");
                log.Read(new List<string>{prefix+"Rowan (40) is no","more!","Killer: Mira (40)","[5vs5]",where},0,feed,now,8);
                Check(feed.Battles[area].Count==2 && feed.Battles[area][0].Killer=="Mira","wrapped classic report");
                Snapshot(v,1.5f,"pvp-swords");
                var sword=v.SwordCenter(area);
                v.Hover(sword);
                Snapshot(v,1.5f,"pvp-list");
                Check(v.VisibleKills==2,"both reports in the sword tooltip");
                v.Click(sword);
                Check(v.Goal==area,"sword click plots route");
                feed.Tick(now.AddSeconds(297));
                Check(feed.Battles[area].Count==1,"expire only the older kill");
                feed.Tick(now.AddMinutes(5));
                Check(feed.Battles.Count==0,"expire last kill");
            }
            finally {v.ReleaseDrawingResources();}
        }

        static void TestBossReports(string full)
        {
            var t=DateTime.UtcNow;
            var timers=new BossTimers();
            var pane=new BossCursor{Last=10,Delivered=12};
            const string first="Bosses cooldowns - Ant Queen status: ready!";
            const string more=" - Sea Idol status: not ready! ~12 minute(s) left.";
            Check(!pane.ReportChanged(timers,first,t),"wait for wrapped report");
            Check(!pane.ReportChanged(timers,first+more,t.AddMilliseconds(200)),"wait for additional statuses");
            Check(!pane.FlushReply(timers,t.AddMilliseconds(500)) && timers.Known==0,"avoid premature publication");
            Check(pane.FlushReply(timers,t.AddMilliseconds(650)) && timers.Known==2,"accept a short report without Chief");
            Check(timers.Rows[0].Name=="Ant Queen" && timers.Rows[1].Minutes==12 &&
                timers.Rows[2].Minutes==null && timers.Notice.Contains("38"),"missing timers are unknown");
            Check(!pane.FlushReply(timers,t.AddMilliseconds(700)) && pane.Last==10,"no repeated refresh while waiting");
            Check(pane.ReportChanged(timers,full,t.AddMilliseconds(900)) && timers.Known==38 &&
                pane.Last==12 && timers.Received==t && timers.Notice=="","late rows complete the same report");

            var other=new BossCursor();
            Check(!other.ReportChanged(timers,first,t) && !other.FlushReply(timers,t.AddSeconds(1)) &&
                timers.Known==38,"delayed mirror cannot erase a complete report");
            var withoutChief=full.Replace("Northen Chief","Unknown Boss");
            Check(!pane.ReportChanged(timers,withoutChief,t.AddSeconds(3)) &&
                pane.FlushReply(timers,t.AddSeconds(4)) && timers.Known==37,"accept all other statuses");
            Check(!timers.Rows.Find(r=>r.Name=="Northen Chief").Minutes.HasValue,"clear obsolete timer");
            Check(!pane.ReportChanged(timers,"Bosses cooldowns - Unknown status: ready!",t.AddSeconds(6)) &&
                !pane.FlushReply(timers,t.AddSeconds(9)) && timers.Known==37,"unrecognized reply preserves last data");
            Check(!pane.ReportChanged(timers,full+" "+first,t.AddSeconds(11)) &&
                pane.FlushReply(timers,t.AddSeconds(12)) && timers.Known==1,"only the last heading counts");
            Check(!timers.Accept(more,t.AddSeconds(13)) && timers.Known==1,"ignore unrelated chat");

            var request=new BossRequest();
            Check(request.Begin(new IntPtr(1),0) && !request.Begin(new IntPtr(1),100),"single request");
            request.End("");
            Check(!request.Begin(new IntPtr(1),2999) && request.Timers.Notice.Contains("3"),"visible cooldown");
            Check(request.Begin(new IntPtr(1),3000),"explicit refresh after cooldown");
            request.End("");
        }

        static void TestSearch(AtlasView v)
        {
            int requests=0;
            var timers=new BossTimers();
            var report="Bosses cooldowns\n";
            int i=0;
            foreach(var boss in BossInfo.All)
            {
                report+=" - "+boss.Name+" status: "+(i<2?"ready!":i==2?"possible ready!":
                    "not ready! ~"+(i*6)+" minute(s) left.")+"\n";
                i++;
            }
            TestBossReports(report);
            Check(timers.Accept(report,DateTime.UtcNow),"sample timer data");
            using(var search=new LocationSearch(v.Map,v.ChooseResult,delegate {},timers,delegate {requests++;}))
            {
                search.Prepare(Point.Empty,1.5f,"tyrluk",null,v.Origin);
                Check(!search.KeepsFocusAt(200,50),"ordinary search still accepts focus");
                Window(search,"search");
                var goal=v.Goal;
                search.Pick(true);
                Check(v.Goal==goal && search.Selection!=goal,"preview preserved route");
                search.ClickAt(501,50);
                Check(v.Goal==search.Selection,"row selected a new route");
                search.Controls[0].Text="nonexistent";
                Check(search.Selection==null,"empty search");
                Window(search,"no-matches");
                search.ClickAt(432,15);
                Check(search.Selection!=null && search.Controls[0].Text=="","clear search");
                search.Prepare(Point.Empty,1.5f,"",v.Map.Sites.FindAll(v.Highlighted),v.Origin);
                Check(requests==0 && search.Pinned,"list does not send a request");
                Check(search.KeepsFocusAt(200,93) && search.KeepsFocusAt(509,17),"pinned rows and close keep game focus");
                Check(!search.KeepsFocusAt(200,17),"pinned search field accepts focus");
                search.ClickAt(200,135);
                Check(search.Selection!=null && v.Goal==search.Selection && requests==0,"location click routes without refresh");
                search.ClickAt(220,48);
                Check(search.ShowingTimers && requests==1,"explicit timer refresh");
                Window(search,"timers");
                foreach(float scale in new[]{.72f,1f,1.25f,1.5f,2f})
                {
                    search.Align(Point.Empty,scale);
                    Check(search.KeepsFocusAt(75,52) && search.KeepsFocusAt(220,48),"both tabs keep focus at "+scale);
                    Check(search.KeepsFocusAt(200,93) && search.KeepsFocusAt(500,135),"timer rows keep focus at "+scale);
                    search.CheckCountdown();
                }
                search.ClickAt(500,135);
                Check(search.SelectedBoss!=null && v.Goal==search.Selection && requests==1,"timer click routes without refresh");
                // Returning to Locations used to focus the textbox explicitly,
                // even when the mouse activation message was suppressed.
                using(var host=new Form {StartPosition=FormStartPosition.Manual,Location=new Point(-30000,-30000),ShowInTaskbar=false})
                {
                    host.Show();
                    search.Align(host.Location,1.5f);
                    search.Show(host);
                    Check(!search.ContainsFocus,"pinned list opened without activating search");
                    search.ClickAt(75,52);
                    Check(!search.ShowingTimers && !search.ContainsFocus,"return to locations without activating search");
                    search.ClickAt(200,177);
                    Check(search.Selection!=null && v.Goal==search.Selection && !search.ContainsFocus,"pick after tab change");
                    search.Hide();
                    search.CheckCountdown();
                    Check(requests==1,"paint and tab changes do not request timers");
                    Check(search.KeepsFocusAt(400,52),"refresh label does not activate the list");
                    search.ClickAt(400,52);
                    Check(search.ShowingTimers && requests==2,"refresh label requests timers");
                    Check(timers.Accept("Bosses cooldowns - Ant Queen status: ready! - Sea Idol status: possible ready!",DateTime.UtcNow.AddSeconds(1)),"two statuses");
                    search.RefreshTimers();
                    Window(search,"timers-partial");
                    Check(search.TimerCount==38 && requests==2,"partial result keeps every boss without automatic retries");
                    search.Owner=null;
                }
            }
        }

        static void PickRoute(AtlasView atlas,int index)
        {
            var button=atlas.ChoiceBounds(index);
            atlas.Click(new Point(button.Left+button.Width/2,button.Top+button.Height/2));
            Check(atlas.ChoiceIndex==index,"route selection "+index);
        }

        static void ToggleSteps(AtlasView v)
        {
            var box=v.StepsButton;
            var click=new Point(box.Left+box.Width/2,box.Top+box.Height/2);
            var path=v.Path;
            bool hidden=v.HideSteps;
            int height=v.Height,canvas=v.MapHeight,offset=v.Offset,choice=v.ChoiceIndex;
            Check(v.IsControl(click),"steps button is active");
            v.Hover(click);
            v.Click(click);
            Check(v.HideSteps!=hidden && v.Height==height && (hidden?v.MapHeight<canvas:v.MapHeight>canvas),
                "steps exchange space with map only");
            Check(v.Path==path && v.ChoiceIndex==choice && v.Offset==offset,"toggle preserves selection and scroll");
        }

        static void TestRoutes()
        {
            var v=new AtlasView();
            try
            {
                var map=v.Map;
                var from=map.Find("Suzail - Port");
                var temple=map.Find("Temple of Lathander");
                var near=temple.Links.Find(s=>s.Via==Move.Walk).Place;
                var group=new List<WorldMember>{new WorldMember("Arden",from.Name),new WorldMember("Seren",near.Name)};
                v.Update(group);
                var settings=map.Options;
                var revision=map.TravelRevision;
                var distances=map.Distances(from,v.MyFaction);
                v.SelectGoal(temple);
                Check(v.ChoiceCount==3 && v.ChoiceIndex==0,"two shortcuts");
                var regular=v.Path;
                PickRoute(v,1);
                Check(v.Path.Count==2 && v.Path[1].Potion==PotionKind.Temple,"direct elixir");
                PickRoute(v,2);
                Check(v.Path.Count==3 && v.Path[1].Ally=="Seren" && v.CityHint.Contains("Seren"),"ally shortcut");
                Snapshot(v,1.4f,"long-jump");
                PickRoute(v,0);
                Check(v.Path==regular && v.Path.Count>3 && map.Options==settings && map.TravelRevision==revision &&
                    map.Distances(from,v.MyFaction)==distances,"normal path, options and distance cache unchanged");
                PickRoute(v,2);
                group.RemoveAt(1);
                v.Update(group);
                Check(v.ChoiceCount>=2 && v.ChoiceIndex==0,"departed ally");
                for(int i=1;i<v.ChoiceCount;i++)
                {
                    PickRoute(v,i);
                    Check(v.Path[1].Potion!=PotionKind.Leader,"no jumps to departed ally");
                }
                v.SetTravel(Travel.All);
                Check(v.ChoiceCount==1 && v.Path.Count==2,"no duplicate alternative");
                v.SetTravel(Travel.Rift);
                var goal=map.Find("Espar");
                map.SetStargates(new Site[]{null,goal,null});
                v.SelectGoal(goal);
                PickRoute(v,1);
                Check(v.Path.Count==2 && v.Path[1].Stargate==2 && !map.GateEnabled(1),"temporary Stargate");
                map.SetStargates(new Site[3]);
                v.SelectGoal(goal);
                Check(v.Path.Count!=2 && v.ChoiceIndex==0,"removed binding");
                group[0]=new WorldMember("Arden",temple.Name);
                v.Update(group);
                v.SelectGoal(temple);
                Check(v.Path.Count==1 && v.ChoiceCount==1,"arrived");
                v.SetTravel(settings);
                group[0]=new WorldMember("Arden","The Storm Horns - Fireguard Pass");
                group.Add(new WorldMember("Seren",near.Name));
                v.Update(group);
                v.SelectGoal(temple);
                Check(v.ChoiceCount==3,"local route choices");
                PickRoute(v,2);
                v.InterfaceScale=150;
                float actual;
                AtlasWindow.Placement(new Size(3840,1980),Rectangle.Empty,Rectangle.Empty,v,1,4,out actual);
                Check(actual==1.5f && v.Width==552 && v.MapHeight==352,"reference viewport at 150%");
                Snapshot(v,actual,"variants");
                Check(!v.HideSteps,"steps visible by default");
                ToggleSteps(v);
                Snapshot(v,actual,"steps-hidden");
                PickRoute(v,1);
                Check(v.HideSteps && v.MapHeight>352,"hidden on alternative");
                v.SelectGoal(goal);
                Check(v.HideSteps && v.MapHeight>352,"hidden for a new destination");
                v.SelectGoal(null);
                Check(v.HideSteps && v.MapHeight==352,"clear releases map space and remembers state");
                v.SelectGoal(temple);
                PickRoute(v,2);
                Check(v.HideSteps && v.MapHeight>352,"hidden on next route");
                ToggleSteps(v);
                Check(v.MapHeight==352,"steps restore original map height");
                var state=v.SaveView();
                v.SelectGoal(null);
                v.Update(new List<WorldMember>());
                v.RestoreView(state);
                v.LoadGates(new Stargates());
                v.Update(group);
                Check(v.ChoiceIndex==2 && v.Path[1].Ally=="Seren","restore selected route");
                for(int face=0;face<AtlasType.Faces.Length;face++)
                {
                    v.Type.Face=face;
                    v.Type.Size=3;
                    v.ResetFonts();
                    Snapshot(v,1.15f,"font-"+face);
                }
                group[0]=new WorldMember("Arden",near.Name);
                v.Update(group);
                Check(v.ChoiceCount==1 && v.Path.Count==2 && !v.Path[1].Instant,"resume walking after jump");
            }
            finally {v.ReleaseDrawingResources();}
        }

        // Check a shortcut independently by enabling only the options it
        // advertises and routing through the normal, cached search.
        static void CompareRoutes()
        {
            var map=new Atlas();
            var random=new Random(2052);
            var sites=new List<Site>(map.Sites);
            sites.AddRange(map.Hubs);
            Func<Site> pick=delegate {return sites[random.Next(sites.Count)];};
            var choices=new List<RouteChoice>();
            for(int i=0;i<5000;i++)
            {
                var faction=(Faction)(i%5);
                var from=pick();
                var to=pick();
                var ally=pick();
                map.SetStargates(new Site[]{i%3==0?null:pick(),pick(),i%4!=0?null:ally});
                map.SetAllies(new List<WorldMember>{new WorldMember("Arden",from.Name),new WorldMember("Seren",ally.Name)},
                    new List<Site>{from,ally});
                map.SetOptions(i%3==0?Travel.Default:i%3==1?Travel.Rift:(Travel)random.Next(262144)&Travel.All);
                var saved=map.Options;
                var normal=map.Shortest(from,to,faction);
                var distances=map.Distances(from,faction);
                int revision=map.TravelRevision;
                map.FindChoices(choices,from,to,faction,null,normal,Travel.None);
                Check(map.Options==saved && revision==map.TravelRevision && distances==map.Distances(from,faction),"stable distance cache");
                map.SetOptions(Travel.All);
                var best=map.Shortest(from,to,faction);
                bool faster=best.Count>1 && (normal.Count==0 || best.Count<normal.Count) && from!=map.Lair;
                Check(faster==(choices.Count>1) && (!faster || best.Count==choices[1].Steps.Count),"best shortcut");
                if (faster)
                    for(int j=1;j<best.Count;j++)
                    {
                        var step=choices[1].Steps[j];
                        Check(step.Place==best[j].Place && step.Via==best[j].Via && step.Potion==best[j].Potion &&
                            step.Stargate==best[j].Stargate && step.Ally==best[j].Ally,"shortcut tie-break");
                    }
                Check(choices.Count<3 || (choices[1].Steps.Count<=choices[2].Steps.Count && choices[1].Extra!=choices[2].Extra),
                    "distinct alternatives in distance order");
                for(int k=1;k<choices.Count;k++)
                {
                    var choice=choices[k];
                    map.SetOptions(saved|choice.Extra);
                    var route=map.Shortest(from,to,faction);
                    Check(choice.Steps.Count==route.Count && (normal.Count==0 || route.Count<normal.Count) &&
                        choice.Title().Length!=0,"required options for "+from.Name+" to "+to.Name);
                }
            }
            Console.WriteLine("OK. 5000 route comparisons with varied settings, allies and gate bindings.");
        }

        static bool GoldTile(AtlasView atlas,Site site,string frame,float scale)
        {
            var p=atlas.Screen(site.Center);
            using(var image=new Bitmap(FileName(frame)))
            {
                var c=image.GetPixel((int)(scale*p.X),(int)(scale*(p.Y-11)));
                return c.R>200 && c.G>140 && c.B<160;
            }
        }

        static void TestRouteContrast()
        {
            var v=new AtlasView{NoDimming=true,Symbols=Layer.All&~(Layer.Advanced|Layer.Lesser|Layer.Greater),HotKey="F"};
            try
            {
                v.ResizeCanvas(797,611);
                v.SetFaction(Faction.DragonCult);
                v.Update(new List<WorldMember>{new WorldMember("Arden","Dragon Keep - City Core")});
                v.SetLayers(Layer.Mini|Layer.Dragon);
                v.SelectGoal(v.Map.Find("Fire Guard Castle - Hall (55)"));
                v.Click(new Point(v.Width-143,v.Canvas.Bottom+AtlasView.Info+14));
                Check(v.Path.Count==10 && v.Path[2].Via==Move.Portal,"Dragon Keep to Fire Guard Castle");
                Check(Math.Round(v.Zoom*100)==78 && v.MatchCount==21,"78% route with filters");
                float scale=2052f/1320;
                var stop=v.Path[3].Place;
                Snapshot(v,scale,"dragon-keep");
                var wheel=new Point(50,v.StepsButton.Top+12);
                v.Wheel(wheel,-120);
                Check(v.Offset==1,"scroll a long route");
                ToggleSteps(v);
                v.Wheel(new Point(50,v.StepsButton.Top+12),-120);
                Check(v.Offset==1,"hidden steps ignore wheel");
                v.ClearHover();
                Snapshot(v,scale,"dragon-folded");
                if (!Ui.English) v.CheckPaint(1.5f);
                ToggleSteps(v);
                Check(v.Offset==1,"restore previous scroll position");
                v.Wheel(wheel,120);
                v.ClearHover();
                Check(v.Offset==0,"scroll after showing steps");
                if (!Ui.English)
                    foreach(var s in new[]{.60f,.70f,.72f,1f,1.25f,1.5f,scale,2f}) v.CheckPaint(s);
                Check(GoldTile(v,stop,"dragon-keep",scale) && !GoldTile(v,v.Path[2].Place,"dragon-keep",scale)
                    && !GoldTile(v,v.Goal,"dragon-keep",scale),"walking stops, portal and goal stay distinct");
                v.NoDimming=false;
                Snapshot(v,scale,"dragon-dim");
                Check(!GoldTile(v,stop,"dragon-dim",scale),"muted route on dimmed map");
                v.SetLayers(Layer.None);
                Snapshot(v,scale,"dragon-plain");
                Check(GoldTile(v,stop,"dragon-plain",scale),"gold without filters");
                v.ChooseResult(stop,true);
                Snapshot(v,scale,"dragon-preview");
                Check(!GoldTile(v,stop,"dragon-preview",scale) && v.Path.Count==10,"preview keeps its own colour");
                v.Fit(true);
                Snapshot(v,1f,"dragon-world");
                if (!Ui.English)
                {
                    v.CheckPaint(1f);
                    v.SetLayers(Layer.Dragon);
                    v.CheckPaint(1.25f);
                    v.ZoomAt(v.Screen(stop.Center),.52f/v.Zoom);
                    v.CheckPaint(1.5f);
                    v.SelectGoal(null);
                    var group=new List<WorldMember>();
                    for(int i=0;i<6;i++) group.Add(new WorldMember("Member "+i,"The Storm Horns - Fork"));
                    v.Update(group);
                    v.Fit(false);
                    v.CheckGroup(1.5f);
                    v.CheckGroup(.72f);
                    group.Add(new WorldMember("Seventh","Tyrluk"));
                    group.Add(new WorldMember("Eighth","Smalleville - Vault"));
                    v.Update(group);
                    v.Fit(true);
                    v.CheckGroup(1.25f);
                }
            }
            finally {v.ReleaseDrawingResources();}
        }

        static void TestScaleMenu()
        {
            string path=Path.GetFullPath(Path.Combine("bin","scale-"+Guid.NewGuid().ToString("N")+".ini"));
            File.WriteAllLines(path,new[]{"Size=0","WindowWidth=955","WindowHeight=987","InterfaceScale=999","HideSteps=1"});
            try
            {
                using(var window=new AtlasWindow(null,path))
                using(var tray=new ContextMenuStrip())
                {
                    window.LeaveForeground();
                    var menu=window.ScaleMenu;
                    tray.Items.Add(menu);
                    var items=menu.DropDownItems;
                    Check(((ToolStripMenuItem)items[0]).Checked && items.Count==8,"automatic scale fallback");
                    foreach(ToolStripMenuItem item in items)
                        if (item.Text=="150%") item.PerformClick();
                    foreach(ToolStripMenuItem item in items)
                        Check(item.Checked==(item.Text=="150%"),"single scale check mark");
                    menu.DropDown.PerformLayout();
                    Window(menu.DropDown,"scale-menu");
                    var lines=File.ReadAllLines(path);
                    foreach(var expected in new[]{"Size=0","WindowWidth=955","WindowHeight=987","InterfaceScale=150","HideSteps=1"})
                        Check(Array.IndexOf(lines,expected)>=0,"saved "+expected);
                }
                using(var window=new AtlasWindow(null,path))
                {
                    var items=window.ScaleMenu.DropDownItems;
                    Check(((ToolStripMenuItem)items[5]).Checked && items[5].Text=="150%","restore manual scale");
                    items[0].PerformClick();
                    Check(Array.IndexOf(File.ReadAllLines(path),"InterfaceScale=0")>=0,"return to automatic");
                }
            }
            finally {File.Delete(path);}
        }

        static void TestInterfaceScale()
        {
            var v=new AtlasView();
            try
            {
                var group=new List<WorldMember>{new WorldMember("Arden","The Storm Horns - Fireguard Pass"),
                    new WorldMember("Seren","The Storm Horns - Frozen Cave")};
                v.Update(group);
                v.SelectGoal(v.Map.Find("Temple of Lathander"));
                PickRoute(v,2);
                float scale,zoom=v.Zoom;
                var path=v.Path;
                var empty=Rectangle.Empty;
                var screen=new Size(3840,2052);
                v.ReadSize(955,987);
                var saved=v.PreferredSize;
                var before=AtlasWindow.Placement(screen,empty,empty,v,0,4,out scale);
                foreach(int percent in new[]{100,110,125,140,150,175,200})
                {
                    v.InterfaceScale=percent;
                    var rect=AtlasWindow.Placement(screen,empty,empty,v,0,4,out scale);
                    Check(scale==percent/100f && Math.Abs(rect.Width-before.Width)<=1 &&
                        Math.Abs(rect.Height-before.Height)<=1,"fixed window at "+percent+"%");
                    Check(v.Zoom==zoom && v.PreferredSize==saved && v.Path==path,"scale preserves route and zoom");
                    if (percent==150) Snapshot(v,scale,"scale-150");
                }
                v.InterfaceScale=0;
                Check(before==AtlasWindow.Placement(screen,empty,empty,v,0,4,out scale),"original sizing");
                v.InterfaceScale=150;
                for(int preset=0;preset<3;preset++)
                {
                    AtlasWindow.Placement(screen,empty,empty,v,preset,4,out scale);
                    Check(scale==1.5f,"independent of map preset");
                    v.RequestSize(new Size(1230,1460));
                    var rect=AtlasWindow.Placement(screen,empty,empty,v,preset,4,out scale);
                    v.KeepVisibleSize(scale);
                    Check(scale==1.5f && Math.Abs(rect.Width-1230)<=2 && Math.Abs(rect.Height-1460)<=2,"resize at 150%");
                    var after=AtlasWindow.Placement(screen,empty,empty,v,preset,4,out scale);
                    Check(Math.Abs(after.Height-rect.Height)<=1 && Math.Abs(after.Width-rect.Width)<=1,
                        "resize release "+preset+" "+rect+" to "+after);
                }
                v.ReadSize(955,987);
                var dialog=new Rectangle(0,0,672,504);
                var moved=AtlasWindow.Placement(screen,empty,dialog,v,0,4,out scale);
                Check(!moved.IsEmpty && !moved.IntersectsWith(dialog) && scale==1.5f,"dialog at 150%");
                for(int i=0;i<6;i++) group.Add(new WorldMember("Player "+i,"Espar"));
                v.Update(group);
                foreach(var size in new[]{new Size(800,600),new Size(1366,768),new Size(1920,1080),new Size(2560,1440),screen})
                foreach(int percent in new[]{100,125,150,200,0})
                foreach(var mini in new[]{empty,new Rectangle(0,0,316,420)})
                {
                    v.InterfaceScale=percent;
                    var rect=AtlasWindow.Placement(size,mini,empty,v,0,4,out scale);
                    Check(!rect.IsEmpty && new Rectangle(Point.Empty,size).Contains(rect) && !rect.IntersectsWith(mini),
                        "screen fit "+size+" at "+percent+"%");
                    if (percent==150 && size.Height>=1080) Check(scale==1.5f,"scroll roster before scaling");
                    Check(v.PreferredSize==saved && v.Zoom==zoom,"temporary limits preserve settings");
                    ToggleSteps(v);
                    Check(AtlasWindow.Placement(size,mini,empty,v,0,4,out scale)==rect,"folded window position");
                    ToggleSteps(v);
                }
            }
            finally {v.ReleaseDrawingResources();}
        }

        static void TestDialog()
        {
            var v=new AtlasView();
            v.ReadSize(955,987);
            var client=new Size(3840,2052);
            var panels=new List<Rectangle>();
            float scale;
            var home=AtlasWindow.PlaceAtlas(client,Rectangle.Empty,panels,v,0,4,out scale);
            panels.Add(Layout.PanelBounds(client,new PointF(0,20.52f),1.4f,360,480));
            var placed=AtlasWindow.PlaceAtlas(client,Rectangle.Empty,panels,v,0,4,out scale);
            Check(panels[0]==new Rectangle(0,0,672,504) && !placed.IsEmpty && placed.Top>panels[0].Bottom,"NPC dialog");
            panels.Clear();
            Check(home==AtlasWindow.PlaceAtlas(client,Rectangle.Empty,panels,v,0,4,out scale),"return after dialog");
            v.ReleaseDrawingResources();
        }

        static void Scenario()
        {
            TestPvp();
            TestRouteContrast();
            TestScaleMenu();
            TestInterfaceScale();
            TestDialog();
            TestRoutes();
            using(var language=new LanguageDialog(Ui.English,true)) Window(language,"welcome");
            using(var shortcut=new ShortcutDialog(MapHotkey.Default))
            {
                Window(shortcut,"shortcut");
                shortcut.SelectKey(Keys.Control|Keys.F);
                Window(shortcut,"invalid-shortcut");
            }
            var v=new AtlasView{SearchShortcut=true};
            try
            {
                Snapshot(v,1,"waiting");
                var members=new List<WorldMember>{
                    new WorldMember("Arden","The Storm Horns - Fork"),new WorldMember("Seren","Tyrluk")};
                v.Update(members);
                v.SetFaction(Faction.IronThrone);
                v.SelectGoal(v.Map.Find("Smalleville - Vault"));
                v.Click(new Point(v.Width-143,v.Canvas.Bottom+AtlasView.Info+14));
                Snapshot(v,1.5f,"route");
                Snapshot(v,.9f,"compact");
                v.Fit(true);
                v.Click(new Point(28,26));
                Check(v.Canvas.Contains(Point.Round(v.Screen(v.Origin.Center))) && v.Zoom>=1.2f,"recentre");
                v.ResizeCanvas(810,455);
                v.Click(new Point(v.Width-143,v.Canvas.Bottom+AtlasView.Info+14));
                Snapshot(v,1.5f,"wide");
                int offset=v.Width-AtlasView.BaseWidth;
                v.ClickLegend(new Point(offset+260,63));
                v.ClickLegend(new Point(offset+313,107));
                Check(v.MatchCount==36 && v.BrowseAt(new Point(offset+173,107)),"direct filtered list");
                v.ClickLegend(new Point(offset+168,352));
                Check(v.NoDimming && v.MatchCount==36,"keep unselected areas bright");
                Snapshot(v,1.25f,"filters");
                v.ClickLegend(new Point(offset+168,352));
                Check(!v.NoDimming && v.MatchCount==36,"restore dimming");
                v.CloseLegend();
                v.ResizeCanvas(AtlasView.BaseWidth,AtlasView.MinMapHeight);
                v.ClickLegend(new Point(278,62));
                Snapshot(v,.72f,"smallest");
                v.CloseLegend();
                TestSearch(v);
                using(var tray=new ContextMenuStrip())
                using(var menu=new SymbolMenu(v,delegate {}))
                {
                    tray.Items.Add(menu);
                    menu.DropDown.PerformLayout();
                    Window(menu.DropDown,"symbols");
                }
            }
            finally {v.ReleaseDrawingResources();}
        }

        [STAThread] static void Main()
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Directory.CreateDirectory(Path.Combine("bin","screens"));
            CompareRoutes();
            foreach(bool en in new[]{false,true}) {Ui.English=en; Scenario();}
            Console.WriteLine("OK. RU and EN atlas screenshots in bin/screens.");
        }
    }
}

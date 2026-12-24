using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace NwnParty
{
    // Server names from !boss, destinations from https://cormyr.ru/wiki/Bosses.
    // Keep the map's own names for navigation, even where the wiki uses older names.
    internal sealed class BossInfo
    {
        internal readonly string Name,Area,WikiArea;
        internal readonly string[] Aliases;
        BossInfo(string name,string area,string wikiArea=null,params string[] aliases)
        {
            Name=name; Area=area; WikiArea=wikiArea; Aliases=aliases;
        }
        static BossInfo Arena(string name,string room,params string[] aliases)
        {
            return new BossInfo(name,"*_BossArea "+room,null,aliases);
        }
        const string Halls="Mount Erron - Thundering Halls";
        internal static readonly BossInfo[] All={
            new BossInfo("Treasure Guardian","Smalleville - Vault"),
            new BossInfo("Spider's Queen","Spider's Wood - Spider's Queen Lair"),
            new BossInfo("Ant Queen","Ant Caves - Central"),
            new BossInfo("Sea Idol","Ancient King's Forest - Depth - Temple","Ancient Jungle - Temple (32)"),
            new BossInfo("Arch Lich","Fortress of Doom - Ancient Tomb - Main Chamber"),
            new BossInfo("Mahlad Tukuum - Dead Cult Leader","The Storm Horns - Dead Cult Base"),
            new BossInfo("Minotaur King","Minotaur Caves - Level 2"),
            new BossInfo("Mylanther","Lizardman's Cave - Mylanther's Lair","Lizardman's Cave - Level 3"),
            new BossInfo("Kabuto","Blood Caves - Deep Tunnels"),
            new BossInfo("Dr. Mundo","High Road - The Tower","The Storm Horns - The Tower"),
            new BossInfo("Rugarth","The Storm Horns - Gnoll's Camp"),
            new BossInfo("Ogrillon King","The Storm Horns - Ogrillons 3"),
            new BossInfo("Herald of Anger",Halls),
            new BossInfo("Herald of Death",Halls),
            new BossInfo("Herald of Doom",Halls),
            new BossInfo("Ethereal Lord","Plungepool Caverns - Cave 2"),
            new BossInfo("Giant Leader","Giants Lair - Entrance"),
            new BossInfo("Buhart","Plungepool - Rim - Hall of Mist"),
            new BossInfo("Northen Chief","The Storm Horns - Werewolf Lair",null,"Northern Chief"),
            Arena("Zanku","Zanku"),
            Arena("Gibbering Orb","Beholder"),
            Arena("Leader of Kenku Gang","Kenku Gang Leader","Kenku Gang Leader"),
            Arena("Radariar","Radariar"),
            Arena("Hrumt","Hrumt"),
            Arena("Desur","Desur"),
            Arena("King Roland","Roland","Roland"),
            Arena("Ignus","Ignus"),
            Arena("Raziel","Raziel"),
            Arena("Icicle","Icicle"),
            Arena("Gzen-Gzen Kaga Boo Ogi-Dogi Chieftain","Gzen Gzen Kaga Boo","Gzen-Gzen Kaga Boo","Gzen Gzen Kaga Boo"),
            Arena("Nevalarich","Nevalarich"),
            Arena("Shargrailar","Shargrlailar","Sharglailar","Shargrlailar"),
            Arena("Strange Person - Fallen Ranger Leader","Strange Person","Strange Person"),
            Arena("Heminlozar","Heminlozar"),
            Arena("Shorliail - The Dragon Of Storms","Shorlail","Shorlail","Shorliail"),
            Arena("Duke Metzger","Duke Metzger"),
            Arena("Dispater, Lord of Dis","Satana","Dispater"),
            Arena("Chauntea, The Great Mother","Chauntea","Chauntea")
        };
        internal string SearchNames {get {return Name+" "+WikiArea+" "+String.Join(" ",Aliases);}}
    }

    internal sealed class BossRow
    {
        internal readonly BossInfo Boss;
        internal string Name {get {return Boss.Name;}}
        // null = no observation, 0+ = the server's estimated minutes.
        internal const int Ready=-2,Possible=-1;
        internal readonly int? Minutes;
        internal readonly DateTime Due;
        internal BossRow(BossInfo boss,int? minutes,DateTime received)
        {
            Boss=boss; Minutes=minutes;
            Due=received.AddMinutes(Math.Max(0,minutes.GetValueOrDefault()));
        }
        internal string Status(DateTime now)
        {
            if (!Minutes.HasValue) return "—";
            if (Minutes==Ready) return "ready!";
            if (Minutes==Possible) return "possible ready!";
            return Due<=now?"check !boss":"not ready!";
        }
        internal string Countdown(DateTime now)
        {
            if (!Minutes.HasValue || Minutes<0 || Due<=now) return "";
            int s=(int)Math.Ceiling((Due-now).TotalSeconds);
            return String.Format(CultureInfo.InvariantCulture,"~{0:00}:{1:00}:{2:00}",s/3600,s/60%60,s%60);
        }
    }

    internal sealed class BossTimers
    {
        internal const string Heading="Bosses cooldowns";
        internal sealed class Report
        {
            internal readonly List<BossRow> Rows=new List<BossRow>();
            internal int Known;
            internal DateTime Received;
        }
        static readonly Regex whitespace=new Regex(@"\s+",RegexOptions.Compiled);
        static readonly Regex status=new Regex(
            @" - (?<name>[^:]{1,72}?) status: *(?:(?<possible>possibl[ey] )?(?<ready>ready!)|not ready! *~? *(?<min>\d{1,5}) *minute(?:\(s\)|s)? +left)",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
        internal List<BossRow> Rows {get; private set;}
        internal DateTime Received {get; private set;}
        internal int Known {get; private set;}
        internal string Notice="";
        internal BossTimers()
        {
            Rows=new List<BossRow>();
            foreach(var boss in BossInfo.All) Rows.Add(new BossRow(boss,null,DateTime.MinValue));
        }

        internal static Report Parse(string block,DateTime received)
        {
            if (String.IsNullOrEmpty(block)) return null;
            string text=whitespace.Replace(block," ");
            int heading=text.LastIndexOf(Heading,StringComparison.OrdinalIgnoreCase);
            if (heading<0) return null;
            var found=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach(Match m in status.Matches(text,heading))
            {
                var name=m.Groups["name"].Value.Trim();
                int min;
                if (m.Groups["possible"].Success) min=BossRow.Possible;
                else if (m.Groups["ready"].Success) min=BossRow.Ready;
                else if (!Int32.TryParse(m.Groups["min"].Value,out min)) continue;
                found[name]=min;
            }
            // Only the latest heading contributes. A missing boss is unknown,
            // never a status carried over from a previous server reply.
            if (found.Count==0) return null;
            var report=new Report {Received=received};
            foreach(var boss in BossInfo.All)
            {
                int minutes;
                bool known=found.TryGetValue(boss.Name,out minutes);
                if (!known)
                    foreach(string alias in boss.Aliases)
                        if (found.TryGetValue(alias,out minutes)) { known=true; break; }
                if (known) report.Known++;
                report.Rows.Add(new BossRow(boss,known?(int?)minutes:null,received));
            }
            return report.Known==0?null:report;
        }

        internal bool Accept(string block,DateTime received)
        {
            return Publish(Parse(block,received));
        }

        internal bool Publish(Report report)
        {
            // Both panes can contain the same reply. Do not let a delayed
            // fragment replace a newer or more complete observation.
            if (report==null || report.Received<Received ||
                (report.Received==Received && report.Known<Known)) return false;
            report.Rows.Sort(delegate(BossRow a,BossRow b) {
                int byTime=(a.Minutes??Int32.MaxValue).CompareTo(b.Minutes??Int32.MaxValue);
                return byTime!=0 ? byTime : StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);
            });
            Rows=report.Rows; Received=report.Received; Known=report.Known;
            Notice=report.Known==Rows.Count?"":Ui.T("Получено ","Received ")+report.Known+Ui.T(" из "," of ")+Rows.Count+Ui.T(" статусов. Прочерк означает, что данных нет."," statuses. Missing entries show a dash.");
            return true;
        }
    }

    internal sealed class BossCursor
    {
        internal bool Initialized;
        internal long Last;
        internal long Delivered;
        internal readonly PvpLog Pvp=new PvpLog();
        internal DateTime LastPoll;
        internal int Count;
        BossTimers.Report pending;
        DateTime started,settle;
        int headingOffset=-1,published;

        // Last stays before the heading while NWN adds rows. Delivered keeps
        // pings and kills independent. Only parsed statuses survive a poll.
        internal bool ReportChanged(BossTimers timers,string block,DateTime now)
        {
            int heading=block.LastIndexOf(BossTimers.Heading,StringComparison.OrdinalIgnoreCase);
            if (heading<0)
            {
                ResetReply();
                return false;
            }
            if (headingOffset!=heading)
            {
                headingOffset=heading;
                started=now;
                pending=null;
                published=0;
            }
            var report=BossTimers.Parse(block,started);
            if (report!=null && report.Known>published && (pending==null || report.Known>pending.Known))
            {
                settle=now.AddMilliseconds(400);
                pending=report;
            }
            return FlushReply(timers,now);
        }

        internal bool FlushReply(BossTimers timers,DateTime now)
        {
            if (headingOffset<0) return false;
            // A full list is ready immediately. Show a shortened one after
            // a quiet interval but keep its anchor briefly for late rows.
            bool done=now>=started.AddSeconds(2) || (pending!=null && pending.Known==pending.Rows.Count);
            if (!done && (pending==null || now<settle)) return false;
            var report=pending;
            if (done) ResetReply();
            else { published=report.Known; pending=null; }
            return timers.Publish(report);
        }

        internal void ResetReply()
        {
            Last=Delivered;
            pending=null;
            headingOffset=-1;
        }
    }

    internal enum PromptState { Blocked, Closed, Empty, Command }

    internal sealed class BossRequest
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool PostMessage(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam);
        enum Phase { Idle, Start, Opening, Typing, Waiting }
        Phase phase;
        long deadline,allowAfter;
        IntPtr target;
        internal readonly BossTimers Timers=new BossTimers();
        internal bool Active {get {return phase!=Phase.Idle;}}
        internal bool Begin(IntPtr game,long now)
        {
            if (Active || game==IntPtr.Zero) return false;
            if (now<allowAfter)
            {
                Timers.Notice=Ui.T("Между запросами !boss должно пройти 3 секунды.","Wait at least 3 seconds between !boss requests.");
                return false;
            }
            allowAfter=now+3000;
            target=game; phase=Phase.Start; deadline=now+1200;
            Timers.Notice=Ui.T("Запрашиваю !boss…","Requesting !boss…");
            return true;
        }
        internal void End(string message)
        {
            phase=Phase.Idle; target=IntPtr.Zero;
            Timers.Notice=message;
        }
        internal static bool Key(IntPtr hwnd,int msg,int value,int flags)
        {
            return GetForegroundWindow()==hwnd && PostMessage(hwnd,msg,new IntPtr(value),new IntPtr(flags));
        }
        internal static bool Enter(IntPtr hwnd)
        {
            return Key(hwnd,0x100,13,0x001c0001) && Key(hwnd,0x101,13,unchecked((int)0xc01c0001));
        }
        // A single, user-initiated request. Never paste, erase a draft or retry on a timeout.
        internal void Advance(IntPtr game,Party party,long now,bool fresh)
        {
            if (!Active) return;
            if (game!=target || target!=GetForegroundWindow())
            { End(Ui.T("Окно игры сменилось. Запрос отменён.","Game window changed. Request cancelled.")); return; }
            if (fresh) { End(Timers.Notice); return; }
            if (now>deadline)
            {
                End(phase==Phase.Waiting?Ui.T("Нет ответа. Введи !boss в чате игры.","No response. Type !boss in game chat."):Ui.T("Не удалось ввести !boss. Проверь чат игры.","Could not enter !boss. Check game chat."));
                return;
            }
            if (phase==Phase.Waiting) return;
            if (Control.ModifierKeys!=Keys.None) { End(Ui.T("Отпусти Ctrl, Alt и Shift и повтори запрос.","Release Ctrl, Alt and Shift and try again.")); return; }
            PromptState state=party.ChatPrompt();
            if (phase==Phase.Start)
            {
                if (state!=PromptState.Closed && state!=PromptState.Empty)
                { End(Ui.T("Чат занят. Сохрани черновик и очисти строку ввода.","Chat is busy. Save your draft and clear the input field.")); return; }
                if (state==PromptState.Closed && !Enter(target)) { End(Ui.T("Открой чат игры и введи !boss.","Open game chat and type !boss.")); return; }
                phase=Phase.Opening;
                return;
            }
            if (phase==Phase.Opening)
            {
                if (state==PromptState.Closed) return;
                if (state!=PromptState.Empty) { End(Ui.T("Чат занят. Запрос отменён.","Chat is busy. Request cancelled.")); return; }
                foreach(char ch in "!boss")
                    if (!Key(target,0x102,ch,1)) { End(Ui.T("Проверь строку ввода в игровом чате.","Check the chat input in game.")); return; }
                phase=Phase.Typing;
                return;
            }
            if (state!=PromptState.Command) return;
            if (!Enter(target)) { End(Ui.T("Проверь строку ввода в игровом чате.","Check the chat input in game.")); return; }
            phase=Phase.Waiting; deadline=now+5500;
            Timers.Notice=Ui.T("Жду ответа на !boss…","Waiting for !boss…");
        }
    }

    internal sealed partial class Party
    {
        // NWN 8193.37-17. Use the same read-only UI access as the party labels.
        // Never log a chat line, draft, or player message.
        long ChatGui()
        {
            long app=P(P(P(image+0x12df970))+8);
            if (P(app+0x448)!=0 || P(app+0x30)==0) return 0;
            long gui=P(app+0x90);
            return gui!=0 && U(gui+0x374)==0 ? gui : 0;
        }
        internal PromptState ChatPrompt(string expected="!boss")
        {
            try
            {
                long gui=ChatGui(),manager=P(image+0x12df8b0);
                if (gui==0 || manager==0 || U(manager+0x90)!=0 || P(gui+0x70)!=0) return PromptState.Blocked;
                long prompt=P(gui+0x18),focus=P(manager+0x50);
                if (prompt==0 || P(prompt)!=image+0xe54ff0 || U(prompt+0x200)!=1 ||
                    (focus!=0 && focus!=prompt+0xf8)) return PromptState.Blocked;
                long doc=P(prompt+0x188);
                if (doc==0 || P(doc)!=image+0xd81750) return PromptState.Blocked;
                uint count=U(doc+0x48);
                if (count>1) return PromptState.Blocked;
                if (count==1)
                {
                    long row=P(P(doc+0x40));
                    if (P(row)!=image+0xd81420) return PromptState.Blocked;
                    uint length=U(row+0x14);
                    if (length==expected.Length && focus==prompt+0xf8 &&
                        Encoding.ASCII.GetString(Bytes(P(row+8),expected.Length+1))==expected+"\0")
                        return PromptState.Command;
                    if (length!=0 || (P(row+8)!=0 && Bytes(P(row+8),1)[0]!=0)) return PromptState.Blocked;
                }
                return focus==0?PromptState.Closed:PromptState.Empty;
            }
            catch(EndOfStreamException) { return PromptState.Blocked; }
        }

        internal bool ReadBossLog(BossCursor cursor,int pane,BossTimers timers,DateTime now,MapEvents events)
        {
            try
            {
                long gui=ChatGui();
                if (gui==0) return false;
                long win=P(gui+pane);
                if (win==0 || P(win)!=image+0xe54d78 || P(win+0x160)!=image+0xdb0a68) return false;
                long doc=P(win+0x1f0);
                if (doc==0 || P(doc)!=image+0xd81750) return false;
                int count=(int)U(doc+0x48);
                if (count<0 || count>65536 || count>U(doc+0x4c)) return false;
                long list=P(doc+0x40);
                long tail=count==0?0:P(list+(count-1)*8);
                bool freshPane=cursor.Initialized && now-cursor.LastPoll<TimeSpan.FromMinutes(5);
                cursor.LastPoll=now;
                if (cursor.Initialized && tail==cursor.Delivered && count==cursor.Count)
                    return cursor.FlushReply(timers,now);
                // A background client may receive a point before it is first focused.
                // Points carry UTC times. Never start !boss timers from old scrollback.
                bool initial=!cursor.Initialized;
                if (count==0 || (initial && !events.Grouped))
                {
                    cursor.Pvp.Reset();
                    cursor.Initialized=true; cursor.Delivered=tail; cursor.Count=count;
                    cursor.ResetReply();
                    return false;
                }
                int n=Math.Min(count,220);
                byte[] items=Bytes(list+8*(count-n),8*n);
                int start=initial?0:n;
                while(start>0 && BitConverter.ToInt64(items,(start-1)*8)!=cursor.Last) start--;
                // Read a few preceding rows in case NWN split the point across
                // frames. Only a new final row may complete an incoming point.
                bool timersAllowed=!initial && (start>0 || cursor.Last==0);
                var block=new StringBuilder();
                var messages=new List<string>();
                // A partial !boss reply may need a second read. Deliver each
                // chat row to the party and PvP handlers only once.
                int next=initial?0:n;
                while(next>0 && BitConverter.ToInt64(items,(next-1)*8)!=cursor.Delivered) next--;
                bool canReadPvp=freshPane && (next>0 || cursor.Delivered==0);
                int from=Math.Max(0,Math.Min(start,next-6));
                for(int i=from;i<n;i++)
                {
                    long row=BitConverter.ToInt64(items,8*i);
                    uint len=row!=0 && P(row)==image+0xd81420 ? U(row+0x14) : 0;
                    string line=len==0 || len>1024 ? "" : Clean(Bytes(P(row+8),(int)len));
                    if (timersAllowed && i>=start) block.Append(' ').Append(line);
                    messages.Add(line);
                }
                if (P(doc+0x40)!=list || U(doc+0x48)!=count || P(list+8*(count-1))!=tail) return false;
                events.Messages(messages,now,next-from);
                if (canReadPvp) cursor.Pvp.Read(messages,next-from,events,now,pane);
                else cursor.Pvp.Reset();
                cursor.Delivered=tail;
                cursor.Initialized=true;
                cursor.Count=count;
                return cursor.ReportChanged(timers,block.ToString(),now);
            }
            catch(EndOfStreamException) { return false; }
        }
    }
}

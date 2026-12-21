using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NwnParty
{
    internal sealed class PartyPoint
    {
        internal string Sender;
        internal Site Place;
        internal DateTime Until;
    }

    // Keep party points separate for each NWN client.
    internal sealed class MapEvents
    {
        internal readonly Dictionary<string,PartyPoint> Points=new Dictionary<string,PartyPoint>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,DateTime> lastAction=new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> retired=new List<string>();
        DateTime nextExpiry=DateTime.MaxValue;
        internal readonly Dictionary<Site,List<PvpKill>> Battles=new Dictionary<Site,List<PvpKill>>();
        readonly HashSet<string> members=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Atlas map;
        internal string Me;
        internal string Notice="";
        internal DateTime NoticeUntil;
        internal int Revision;
        internal bool Grouped {get {return members.Count>1;}}

        internal MapEvents(Atlas atlas) { map=atlas; }
        internal void Roster(List<WorldMember> people)
        {
            if (people.Count==0 || String.IsNullOrWhiteSpace(people[0].Name)) return;
            if (Me!=people[0].Name)
            {
                Me=people[0].Name;
                Points.Clear();
                lastAction.Clear();
                PendingEcho="";
                Notice="";
                Revision++;
            }
            members.Clear();
            foreach(var who in people) members.Add(who.Name);
            foreach(string who in Points.Keys)
                if (!members.Contains(who)) retired.Add(who);
            foreach(string who in lastAction.Keys)
                if (!members.Contains(who)) retired.Add(who);
            foreach(string who in retired)
            {
                if (Points.Remove(who)) Revision++;
                lastAction.Remove(who);
            }
            retired.Clear();
        }
        internal void Status(string text,DateTime now)
        {
            Notice=text;
            NoticeUntil=now.AddSeconds(4);
            Revision++;
        }
        internal void Tick(DateTime now)
        {
            if (Notice!="" && now>=NoticeUntil) { Notice=""; Revision++; }
            if (now<nextExpiry) return;
            Expire(now);
        }
        void Expire(DateTime now)
        {
            nextExpiry=DateTime.MaxValue;
            if (Battles.Count>0)
                foreach(var site in new List<Site>(Battles.Keys))
                {
                    var kills=Battles[site];
                    if (kills.RemoveAll(k=>k.Until<=now)>0) Revision++;
                    if (kills.Count==0) Battles.Remove(site);
                    foreach(var kill in kills)
                        if (kill.Until<nextExpiry) nextExpiry=kill.Until;
                }
            if (Points.Count>0)
                foreach(var who in new List<string>(Points.Keys))
                {
                    var until=Points[who].Until;
                    if (until<=now) { Points.Remove(who); Revision++; }
                    else if (until<nextExpiry) nextExpiry=until;
                }
        }
        internal bool RecordBattle(string area,string killer,string victim,DateTime now,int pane)
        {
            var place=map.Find(area);
            if (place==null || place.IsHub || killer.Length==0 || victim.Length==0) return false;
            List<PvpKill> kills;
            if (!Battles.TryGetValue(place,out kills)) Battles[place]=kills=new List<PvpKill>();
            // Both NWN chat panes can display the same Shout. Pair only copies
            // from opposite panes so repeated kills in one stream stay distinct.
            if (pane!=0)
            {
                var earliest=now.AddMinutes(5).AddSeconds(-2);
                foreach(var k in kills)
                {
                    if (k.Until<earliest) break;
                    if (k.Pane!=0 && k.Pane!=pane && k.Killer==killer && k.Victim==victim)
                    {
                        k.Pane=0;
                        return true;
                    }
                }
            }
            kills.Insert(0,new PvpKill(killer,victim,now,pane));
            if (kills[0].Until<nextExpiry) nextExpiry=kills[0].Until;
            Revision++;
            return true;
        }
        internal bool ToggleMine(Site place,DateTime now,out bool removing)
        {
            PartyPoint old;
            removing=!String.IsNullOrEmpty(Me) && Points.TryGetValue(Me,out old) &&
                old.Until>now && old.Place==place;
            if (!removing) return Mark(Me,place,now);
            Points.Remove(Me);
            Revision++;
            return true;
        }
        internal bool Mark(string sender,Site place,DateTime placed)
        {
            if (place==null || place.IsHub || String.IsNullOrEmpty(sender) || !members.Contains(sender)) return false;
            PartyPoint old;
            var until=placed.AddMinutes(2);
            if (Points.TryGetValue(sender,out old) && (old.Until>until || (old.Until==until && old.Place==place))) return false;
            Points[sender]=new PartyPoint { Sender=sender,Place=place,Until=until };
            if (until<nextExpiry) nextExpiry=until;
            Revision++;
            return true;
        }

        static readonly Regex ping=new Regex(@"^(?:\[[\d :.\-/]+\]\s*)?([^:\r\n]{1,96}?)\s*:\s*\[(?:Party|Группа)\]\s*\[CC\]\s+(.{1,100}?)\s+@(\d\d:\d\d:\d\d)\s*$",Options);
        internal static string Message(Site site,DateTime now)
        {
            if (site==null || site.IsHub || site.Name.Length>100 || Regex.IsMatch(site.Name,@"[^\x20-\x7e]"))
                return null;
            return "/p [CC] "+site.Name+" @"+now.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
        }
        internal static string ClearMessage(DateTime now)
        {
            return "/p [CC] Clear @"+now.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
        }
        internal bool Receive(string line,DateTime now)
        {
            if (line.IndexOf("[CC]",StringComparison.Ordinal)<0) return false;
            var m=ping.Match(line);
            if (!m.Success) return false;
            string who=m.Groups[1].Value.Trim();
            if (!members.Contains(who)) return false;
            bool clear=m.Groups[2].Value=="Clear";
            var site=clear?null:map.Find(m.Groups[2].Value);
            TimeSpan time;
            if ((!clear && (site==null || site.IsHub)) || !TimeSpan.TryParseExact(m.Groups[3].Value,@"hh\:mm\:ss",CultureInfo.InvariantCulture,out time))
                return false;
            // UTC time makes messages portable between time zones. A delayed
            // chat pane must not revive old pings or move a newer ping back.
            DateTime sent=now.Date.Add(time);
            if (sent>now.AddHours(12)) sent=sent.AddDays(-1);
            else if (sent<now.AddHours(-12)) sent=sent.AddDays(1);
            if (sent>now.AddSeconds(15) || sent.AddMinutes(2)<=now) return false;
            if (String.Equals(who,Me,StringComparison.OrdinalIgnoreCase))
            {
                if (PendingEcho!="" && (clear?ClearMessage(sent):Message(site,sent))=="/p "+PendingEcho)
                {
                    PendingEcho="";
                    Status(clear?Ui.T("Точка снята для группы","Point cleared for the party"):
                        Ui.T("Точка отправлена группе","Point shared with party"),now);
                }
                return false;
            }
            // Remember a removal even if the original ping hasn't arrived in
            // this pane. A delayed line must not restore a cancelled point.
            DateTime last;
            if (lastAction.TryGetValue(who,out last) && sent<last) return false;
            lastAction[who]=sent;
            if (!clear) return Mark(who,site,sent>now?now:sent);
            if (!Points.Remove(who)) return false;
            Revision++;
            return true;
        }
        internal string PendingEcho="";

        static readonly Regex partyStart=new Regex(@"^(?:\[[\d :.\-/]+\]\s*)?([^:\r\n]{1,96}?)\s*:\s*\[(?:Party|Группа)\]\s*(?:\[CC\].*)?$",Options);
        static readonly Regex timeEnd=new Regex(@"@\d\d:\d\d:\d\d$",Options);
        internal void Messages(List<string> lines,DateTime now,int firstNew=0)
        {
            // The chat pane stores each visible line separately. Join only a
            // party member's [CC] message, and never cross a new chat header.
            string part=null;
            int begin=0;
            for(int i=0;i<lines.Count;i++)
            {
                string line=lines[i];
                if (line.Length==0) { part=null; continue; }
                if (line.IndexOf('[')>=0 && !line.StartsWith("[CC]",StringComparison.Ordinal))
                {
                    var m=partyStart.Match(line);
                    part=m.Success && members.Contains(m.Groups[1].Value.Trim()) ? line : null;
                    begin=i;
                }
                else if (part!=null && i-begin<=6 && part.Length+line.Length<240)
                {
                    bool needsTag=!part.Contains("[CC]");
                    if (needsTag!=line.StartsWith("[CC]",StringComparison.Ordinal) ||
                        (line.Contains(":") && !timeEnd.IsMatch(line))) part=null;
                    else part+=" "+line;
                }
                else part=null;
                if (part==null || !timeEnd.IsMatch(part)) continue;
                if (i>=firstNew) Receive(part,now);
                part=null;
            }
        }

        const RegexOptions Options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    }
}

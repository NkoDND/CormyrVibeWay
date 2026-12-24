using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text.RegularExpressions;

namespace NwnParty
{
    internal sealed class PvpKill
    {
        internal readonly string Killer,Victim;
        internal readonly DateTime Until;
        internal int Pane;

        internal PvpKill(string killer,string victim,DateTime now,int pane)
        {
            Killer=killer;
            Victim=victim;
            Until=now.AddMinutes(5);
            Pane=pane;
        }

        internal string Remaining(DateTime now)
        {
            int seconds=Math.Max(0,(int)Math.Ceiling((Until-now).TotalSeconds));
            return (seconds/60)+":"+(seconds%60).ToString("00");
        }
    }

    internal sealed partial class AtlasView
    {
        static readonly Color BattleRim=C(0xff755f);

        static void DrawSword(Graphics g,int direction)
        {
            var state=g.Save();
            g.RotateTransform(43*direction);
            using(var edge=new Pen(C(0x29121e),1.15f))
            using(var steel=new SolidBrush(C(0xfaf7e9)))
            using(var shade=new SolidBrush(C(0x9dbad1)))
            using(var gold=new SolidBrush(C(0xffc257)))
            {
                var blade=new[]{new PointF(0,-11),new PointF(1.7f,-7.7f),new PointF(1.35f,4.7f),
                    new PointF(-1.35f,4.7f),new PointF(-1.7f,-7.7f)};
                g.FillPolygon(steel,blade);
                g.FillPolygon(shade,new[]{blade[0],blade[1],blade[2],new PointF(0,4.7f)});
                g.DrawPolygon(edge,blade);
                g.FillRectangle(gold,-.9f,5.5f,1.8f,4.5f);
                g.FillEllipse(gold,-1.45f,8.6f,2.9f,2.9f);
                g.DrawRectangle(edge,-3.8f,4.1f,7.6f,1.9f);
                g.FillRectangle(gold,-3.8f,4.1f,7.6f,1.9f);
            }
            g.Restore(state);
        }

        void DrawBattle(Graphics g,Site place,List<PvpKill> kills,DateTime now,List<RectangleF> taken)
        {
            var tile=RectangleF.Intersect(Box(place),Canvas);
            if (tile.Width<2 || tile.Height<2) return;
            float cx=tile.Width>=58?tile.Left+15:tile.Left+tile.Width/2;
            float cy=tile.Height>=52?tile.Top+15:tile.Top+tile.Height/2;
            var box=new RectangleF(cx-12,cy-12,24,24);
            if (!Canvas.Contains(Rectangle.Ceiling(box)) || taken.Exists(r=>r.IntersectsWith(RectangleF.Inflate(box,2,2))))
                box=EventBox(tile,24,24,taken);
            if (box.IsEmpty) return;
            if (!tile.IntersectsWith(box)) DrawEventLink(g,tile,box,BattleRim,taken);
            var state=g.Save();
            g.TranslateTransform(box.Left+12,box.Top+12);
            Panel(g,new RectangleF(-12,-12,24,24),C(0x431828),Ink,7,3.8f);
            Panel(g,new RectangleF(-12,-12,24,24),C(0x431828),hover==place?Text:BattleRim,7,1.2f);
            DrawSword(g,-1);
            DrawSword(g,1);
            g.Restore(state);
            string prior;
            string hint="PvP  ·  "+kills[0].Remaining(now);
            eventHints[place]=eventHints.TryGetValue(place,out prior)?hint+"    "+prior:hint;
            taken.Add(box);
            var hit=new KeyValuePair<RectangleF,Site>(box,place);
            hits.Add(hit);
            eventHits.Add(hit);
            swordBoxes[place]=box;
        }
    }

    // One instance per chat pane. NWN wraps the announcement into display rows
    // and may finish drawing it on a later frame.
    internal sealed class PvpLog
    {
        const RegexOptions Options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        const string Server=@"^(?:\[[\d :.\-/]+\]\s*)?SERVER\s*:";
        const string Level=@"\s*\(\d{1,3}\)\s*";
        const string Killer=@"(?<killer>[^:\[\]]{1,100}?)"+Level;
        const string Victim=@"(?<victim>[^:\[\]]{1,100}?)"+Level;
        static readonly Regex source=new Regex(Server,Options);
        static readonly Regex teamTag=new Regex(@"\[\s*\d{1,3}\s*(?:vs?\.?|x|×)\s*\d{1,3}\s*\]",Options);
        static readonly Regex report=new Regex(
            Server+@"\s*\[Shout\]\s*"+
            "(?:"+Victim+@"is\s+no\s+more!\s*Killer\s*:\s*"+Killer+
            "|"+Killer+@"killed\s+"+Victim+")"+
            @"Area\s*:\s*(?<area>[^:\[\]]{1,120})$",Options);
        string partial;
        DateTime deadline;

        internal void Reset() { partial=null; }
        internal void Read(List<string> rows,int start,MapEvents events,DateTime now,int pane=0)
        {
            if (now>deadline) Reset();
            for(int i=start;i<rows.Count;i++)
            {
                string row=rows[i].Trim();
                if (row.Length==0) continue;
                bool server=source.IsMatch(row);
                if (!server && partial==null) continue;
                // A team size can wrap onto its own row. Strip only that tag
                // before checking for unrelated chat channels such as [Party].
                if (row.IndexOf('[')>=0) row=teamTag.Replace(row," ").Trim();
                if (row.Length==0) continue;
                if (server)
                {
                    partial=row;
                    deadline=now.AddSeconds(4);
                }
                else if (partial.Length+row.Length>420 ||
                    (row.Contains("[") && !row.StartsWith("[Shout]",StringComparison.OrdinalIgnoreCase)))
                {
                    Reset();
                    continue;
                }
                else partial+=" "+row;
                if (partial.IndexOf("Area",StringComparison.OrdinalIgnoreCase)<0) continue;
                var match=report.Match(partial);
                if (!match.Success) continue;
                string area=match.Groups["area"].Value.Trim();
                // Some short names also prefix another area (e.g. High Road).
                if (i+1<rows.Count && rows[i+1].TrimStart().StartsWith("-",StringComparison.Ordinal)) continue;
                if (events.RecordBattle(area,match.Groups["killer"].Value.Trim(),
                    match.Groups["victim"].Value.Trim(),now,pane)) Reset();
            }
        }
    }
}

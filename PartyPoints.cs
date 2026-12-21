using System;
using System.Drawing;
using System.Windows.Forms;

namespace NwnParty
{
    internal sealed class PointGesture
    {
        Site first;
        Point anchor;
        long expires;

        internal bool Click(Site site,Point where,long now)
        {
            Size size=SystemInformation.DoubleClickSize;
            bool pair=site!=null && site==first && now<=expires &&
                Math.Abs(where.X-anchor.X)<=size.Width/2 && Math.Abs(where.Y-anchor.Y)<=size.Height/2;
            first=pair?null:site;
            anchor=where;
            expires=now+SystemInformation.DoubleClickTime;
            return pair;
        }
        internal void Reset() { first=null; }
    }

    // Only triggered by a completed Ctrl + double click. Never clear a draft,
    // type in another window, or submit anything except the exact /p command.
    internal sealed class PointSender
    {
        enum Phase { Idle, Release, Opening, Typing, Echo }
        Phase phase;
        string command,owner;
        bool removing;
        long deadline;
        IntPtr target;
        internal bool Active {get {return phase!=Phase.Idle;}}
        internal bool Busy {get {return Active && phase!=Phase.Echo && phase!=Phase.Release;}}
        internal void Cancel(MapEvents feed)
        {
            if (Active && phase!=Phase.Echo)
                feed.Status(removing?Ui.T("Точка снята только у тебя. Проверь чат.","Cleared locally only. Check chat."):
                    Ui.T("Точка только у тебя. Проверь чат.","Local point only. Check chat."),DateTime.UtcNow);
            feed.PendingEcho="";
            phase=Phase.Idle;
        }
        internal void Begin(MapEvents feed,Site place,IntPtr game,long now,bool busy)
        {
            DateTime stamp=DateTime.UtcNow;
            if (Busy)
            {
                feed.Status(Ui.T("Идёт отправка. Повтори через секунду.","Sending. Try again in a second."),stamp);
                return;
            }
            if (!feed.ToggleMine(place,stamp,out removing)) return;
            phase=Phase.Idle;
            feed.PendingEcho="";
            if (!feed.Grouped)
            {
                feed.Status(removing?Ui.T("Точка снята","Point cleared"):
                    Ui.T("Личная точка на 2 минуты. Ты вне группы.","Personal point for 2 minutes. No party."),stamp);
                return;
            }
            if (busy || game==IntPtr.Zero)
            {
                feed.Status(removing?Ui.T("Чат занят. Точка снята только у тебя.","Chat busy. Cleared locally only."):
                    Ui.T("Чат занят. Новая точка только у тебя.","Chat busy. New point is local only."),stamp);
                return;
            }
            target=game;
            owner=feed.Me;
            command=removing?MapEvents.ClearMessage(stamp):MapEvents.Message(place,stamp);
            if (command==null) { phase=Phase.Idle; return; }
            phase=Phase.Release;
            deadline=now+3200;
            feed.Status(removing?Ui.T("Отпусти Ctrl, чтобы снять точку для группы","Release Ctrl to clear your party point"):
                Ui.T("Отпусти Ctrl для отправки точки группе","Release Ctrl to share this point"),stamp);
        }

        internal void Advance(MapEvents feed,IntPtr game,Party party,long now,bool safe)
        {
            if (!Active) return;
            if (phase==Phase.Echo)
            {
                if (feed.PendingEcho=="") phase=Phase.Idle;
                else if (now>deadline)
                {
                    Cancel(feed);
                    feed.Status(Ui.T("Нет подтверждения из чата группы","No confirmation from party chat"),DateTime.UtcNow);
                }
                return;
            }
            if (game!=target || feed.Me!=owner || !feed.Grouped || !safe || now>deadline)
            { Cancel(feed); return; }
            if (Control.ModifierKeys!=Keys.None)
            {
                if (phase!=Phase.Release || Control.ModifierKeys!=Keys.Control) Cancel(feed);
                return;
            }
            PromptState state=party.ChatPrompt(command);
            if (phase==Phase.Release)
            {
                if (state!=PromptState.Closed || !BossRequest.Enter(game)) { Cancel(feed); return; }
                feed.Status(removing?Ui.T("Снятие точки для группы…","Clearing party point…"):
                    Ui.T("Отправка точки группе…","Sharing point…"),DateTime.UtcNow);
                phase=Phase.Opening;
                deadline=now+1400;
                return;
            }
            if (phase==Phase.Opening)
            {
                if (state==PromptState.Closed) return;
                if (state!=PromptState.Empty) { Cancel(feed); return; }
                foreach(char ch in command)
                    if (!BossRequest.Key(game,0x102,ch,1)) { Cancel(feed); return; }
                phase=Phase.Typing;
                return;
            }
            if (state!=PromptState.Command) return;
            if (!BossRequest.Enter(game)) { Cancel(feed); return; }
            feed.PendingEcho=command.Substring(3);
            phase=Phase.Echo;
            deadline=now+4500;
        }
    }

    internal sealed partial class AtlasView
    {
        internal Site PointTarget(Point pixel)
        {
            if (!Canvas.Contains(pixel) || LegendOpen || ChoosingFaction) return null;
            Hover(pixel);
            return hover;
        }
    }
}

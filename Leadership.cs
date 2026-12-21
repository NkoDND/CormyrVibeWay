using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NwnParty
{
    internal sealed class CrownTarget
    {
        internal uint Owner, Member, Player;
        internal Rectangle Portrait;
        internal string Name;
        internal bool Same(CrownTarget other)
        {
            return other!=null && Owner==other.Owner && Member==other.Member &&
                Player==other.Player && Name==other.Name && Portrait==other.Portrait;
        }
    }

    internal sealed class PlayerRow
    {
        internal long Panel, Button;
        internal Point Select, Transfer;
        internal bool Selected, Enabled;
        internal int Scroll;

        internal bool CanTransfer(PlayerRow previous)
        {
            return previous!=null && previous.Panel==Panel && previous.Button==Button && Button!=0 &&
                previous.Transfer==Transfer && previous.Select==Select && Selected && Enabled && Scroll==0;
        }

        internal static Rectangle PortraitRect(Size client,PointF bar,PointF portrait,float scale)
        {
            // Portrait model origin is the lower left of the face. Exclude the name,
            // health bar, scroll buttons and status icons to its right.
            float left=client.Width-(client.Width-100*bar.X)*scale+(portrait.X-bar.X)*100*scale;
            float top=((bar.Y-portrait.Y)*100-50)*scale;
            return Rectangle.Round(new RectangleF(left,top,32*scale,50*scale));
        }
        internal static Point Center(Size client,PointF root,PointF corner,float scale,float dx,float dy)
        {
            return Point.Round(new PointF(root.X*100+((corner.X-root.X)*100+dx)*scale,
                client.Height-root.Y*100+((root.Y-corner.Y)*100-dy)*scale));
        }
    }

    internal static class PlayerListInput
    {
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Point location);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd,ref Point location);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);

        internal static bool Toggle(IntPtr game)
        {
            return BossRequest.Key(game,0x100,(int)Keys.P,0x00190001) &&
                BossRequest.Key(game,0x101,(int)Keys.P,unchecked((int)0xc0190001));
        }

        static IntPtr Pack(Point p) {return new IntPtr((p.Y<<16)|(p.X&0xffff));}

        internal static bool Click(IntPtr game,Point p)
        {
            Point screen=p,back=Cursor.Position;
            if (Control.ModifierKeys!=Keys.None || Control.MouseButtons!=MouseButtons.None ||
                !ClientToScreen(game,ref screen) || WindowFromPoint(screen)!=game ||
                !ScreenToClient(game,ref back) || GetForegroundWindow()!=game) return false;
            // Keep the cursor in place and address only the foreground NWN window.
            IntPtr at=Pack(p);
            if (!PostMessage(game,0x200,IntPtr.Zero,at) || !PostMessage(game,0x201,new IntPtr(1),at)) return false;
            bool up=PostMessage(game,0x202,IntPtr.Zero,at);
            PostMessage(game,0x200,IntPtr.Zero,Pack(back));
            return up;
        }
    }

    // The small non-activating window exists over one party face only while Ctrl
    // is held. NWN keeps the focus and ordinary clicks go straight to the game.
    internal sealed class CrownShortcut : Form
    {
        enum Phase { Idle, Release, Opening, Selecting, Verify, Sent }
        readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        readonly LabelWindow notice=new LabelWindow();
        Phase phase;
        IntPtr game;
        CrownTarget target;
        PlayerRow previousRow;
        long first=-1,deadline,earliest,noticeUntil;
        Point anchor,down;
        bool pressed,opened;
        int scroll;
        internal bool Pending { get {return phase!=Phase.Idle;} }

        internal CrownShortcut()
        {
            FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;
            AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;
            TopMost=true;
            BackColor=Color.Gold;
            Opacity=.18;
            Cursor=Cursors.Hand;
        }
        protected override bool ShowWithoutActivation {get {return true;}}
        protected override CreateParams CreateParams
        {
            get {var cp=base.CreateParams; cp.ExStyle|=0x08000000|0x80; return cp;}
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x21) { m.Result=new IntPtr(3); return; } // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        static bool Near(Point a,Point b)
        {
            var d=SystemInformation.DoubleClickSize;
            return Math.Abs(a.X-b.X)<=d.Width/2 && Math.Abs(a.Y-b.Y)<=d.Height/2;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            pressed=!Pending && e.Button==MouseButtons.Left && ModifierKeys==Keys.Control &&
                target!=null && game==PlayerListInput.GetForegroundWindow();
            if (!pressed) first=-1;
            down=e.Location;
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool click=pressed && e.Button==MouseButtons.Left && ClientRectangle.Contains(e.Location) &&
                Near(down,e.Location) && game==PlayerListInput.GetForegroundWindow();
            pressed=false;
            if (!click) {first=-1; return;}
            long now=clock.ElapsedMilliseconds;
            if (first<0 || now-first>SystemInformation.DoubleClickTime || !Near(anchor,e.Location))
            {
                anchor=e.Location; first=now; return;
            }
            first=-1;
            Hide();
            phase=Phase.Release;
            deadline=now+3500;
        }

        void Clear()
        {
            if (Visible) Hide();
            phase=Phase.Idle; pressed=opened=false; first=-1; earliest=0; scroll=0;
            target=null; previousRow=null; game=IntPtr.Zero;
        }
        internal void ResetShortcut()
        {
            Clear();
            if (notice.Visible) notice.Hide();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) notice.Dispose();
            base.Dispose(disposing);
        }
        void Status(string text,Point origin,float scale,long now)
        {
            var face=target.Portrait;
            var size=notice.Prepare(new Caption {Text=text},scale,Math.Max(100,face.Left-15),13);
            notice.Place(new Point(origin.X+face.Left-size.Width-6,origin.Y+face.Top-size.Height-2));
            noticeUntil=now+2400;
        }
        void Finish(string message,Point origin,Party party,long now,bool close)
        {
            if (close && opened && game==PlayerListInput.GetForegroundWindow() &&
                ModifierKeys==Keys.None && MouseButtons==MouseButtons.None && !party.PlayerList.IsEmpty)
                PlayerListInput.Toggle(game);
            Status(message,origin,party.Scale,now);
            Clear();
        }

        internal void Tick(IntPtr hwnd,Party party,Point origin,Size client)
        {
            long now=clock.ElapsedMilliseconds;
            if (notice.Visible && now>=noticeUntil) notice.Hide();
            if (party.Here==0 || (game!=IntPtr.Zero && hwnd!=game)) {ResetShortcut(); return;}
            if (!Pending)
            {
                if (ModifierKeys!=Keys.Control || party.Members==0) {if (target!=null) Clear(); return;}
                Point mouse=Cursor.Position;
                var member=party.CrownPortrait(client,new Point(mouse.X-origin.X,mouse.Y-origin.Y));
                if (member==null || party.ChatPrompt()!=PromptState.Closed) {Clear(); return;}
                var over=PlayerListInput.WindowFromPoint(mouse);
                if (over!=hwnd && (!Visible || over!=Handle)) {Clear(); return;}
                Rectangle rect=member.Portrait; rect.Offset(origin);
                if (member.Same(target) && Visible && Bounds==rect) return;
                Clear();
                if (MouseButtons!=MouseButtons.None) return;
                target=member; game=hwnd; Bounds=rect;
                Show();
                return;
            }
            if (now<earliest) return;
            var face=target.Portrait;
            var live=party.CrownPortrait(client,new Point(face.Left+face.Width/2,face.Top+face.Height/2));
            if (!target.Same(live) || party.ChatPrompt()!=PromptState.Closed || MouseButtons!=MouseButtons.None ||
                (ModifierKeys!=Keys.None && (phase!=Phase.Release || ModifierKeys!=Keys.Control)))
            { ResetShortcut(); return; }
            if (phase==Phase.Release && ModifierKeys==Keys.Control)
            {
                if (now>deadline) {ResetShortcut(); return;}
                if (!notice.Visible) Status(Ui.T("Отпусти Ctrl для передачи → ","Release Ctrl to transfer → ")+target.Name,origin,party.Scale,now);
                return;
            }
            if (phase==Phase.Release)
            {
                notice.Hide();
                phase=Phase.Opening;
                deadline=now+1400;
                if (party.PlayerList.IsEmpty)
                {
                    opened=PlayerListInput.Toggle(game);
                    if (!opened) ResetShortcut();
                    return;
                }
            }
            var row=party.LeadershipRow(client,target);
            if (phase==Phase.Sent)
            {
                if (row!=null && !row.Enabled && row.Selected || now>deadline)
                    Finish(row!=null && !row.Enabled && row.Selected?
                        Ui.T("Корона → ","Crown → ")+target.Name:
                        Ui.T("Проверь, у кого корона","Check who holds the crown"),origin,party,now,
                        row!=null && row.Panel==previousRow.Panel);
                return;
            }
            if (now>deadline)
            {
                Finish(Ui.T("Проверь список игроков (P)","Check Player List (P)"),origin,party,now,
                    row!=null && previousRow!=null && row.Panel==previousRow.Panel);
                return;
            }
            if (row==null || party.PlayerList.IsEmpty)
            {
                if (phase!=Phase.Opening || previousRow!=null) ResetShortcut();
                return;
            }
            if (previousRow!=null && (previousRow.Panel!=row.Panel || previousRow.Button!=row.Button ||
                previousRow.Transfer!=row.Transfer)) {ResetShortcut(); return;}
            if (phase==Phase.Opening)
            {
                previousRow=row;
                if (row.Scroll!=0)
                {
                    if (++scroll>40 || !PlayerListInput.Click(game,row.Select)) {ResetShortcut(); return;}
                    earliest=now+115;
                    return;
                }
                if (!row.Selected)
                {
                    if (!PlayerListInput.Click(game,row.Select)) { ResetShortcut(); return; }
                    phase=Phase.Selecting;
                    return;
                }
            }
            if (!row.Selected || row.Scroll!=0)
            {
                if (phase==Phase.Verify) ResetShortcut();
                return;
            }
            if (phase!=Phase.Verify) {phase=Phase.Verify; earliest=now+65; return;}
            if (!row.Enabled)
            {
                Finish(Ui.T("Передача недоступна. Проверь корону.","Transfer unavailable. Check the crown."),origin,party,now,true);
                return;
            }
            if (!row.CanTransfer(previousRow) || !PlayerListInput.Click(game,row.Transfer))
            {ResetShortcut(); return;}
            phase=Phase.Sent;
            deadline=now+1500;
            earliest=now+120;
        }
    }

    internal sealed partial class Party
    {
        internal CrownTarget CrownPortrait(Size client,Point cursor)
        {
            try
            {
                if (Members==0 || Scale<=0 || cursor.X<client.Width-84*Scale) return null;
                long app=P(P(P(image+0x12df970))+8),gui=P(app+0x90),bar=P(gui+0x58);
                if (P(app+0x448)!=0 || U(gui+0x374)!=0 || P(bar)!=image+0xe4f828 || U(bar+0xb0)!=1) return null;
                long list=P(bar+0x1190),roster=P(app+0x38);
                uint n=U(bar+0x1198),owner=U(app+0x48),count=U(app+0x40);
                if (n>256 || n>U(bar+0x119c) || count>256 || owner==Invalid) return null;
                PointF root=Model(bar);
                CrownTarget result=null;
                bool scanned=false;
                for(int i=0;i<n;i++)
                {
                    long m=P(list+8*i);
                    if (m==0 || P(m)!=image+0xe4f720 || P(m+0x88)!=image+0xe4f618 ||
                        P(m+0xf0)!=m || U(m+8)!=0 || U(m+0x90)!=1024) continue;
                    var pos=Model(m+0x88);
                    if (Math.Abs(pos.X-root.X)>.5f || root.Y-pos.Y<2.32f) continue;
                    var face=PlayerRow.PortraitRect(client,root,pos,Scale);
                    if (!face.Contains(cursor) || !new Rectangle(Point.Empty,client).Contains(face)) continue;
                    uint id=U(m+0x328);
                    if (result!=null || owner==id || id==Invalid || U(m+0x35c)==Invalid) return null;
                    long player=RosterPlayer(roster,count,id,ref scanned);
                    if (player==0) return null;
                    var name=Text(player+0x40);
                    if (String.IsNullOrWhiteSpace(name) || U(player+0x34)!=id || U(m+0x328)!=id) return null;
                    result=new CrownTarget{Owner=owner,Member=id,Player=U(player+8),Name=name,Portrait=face};
                }
                return P(bar+0x1190)==list && U(app+0x48)==owner && P(app+0x38)==roster?result:null;
            }
            catch(EndOfStreamException) { return null; }
        }

        // Player List order is independent of the order on the party bar.
        // Match the player number, then verify the visible row and its selection flag.
        internal PlayerRow LeadershipRow(Size client,CrownTarget target)
        {
            try
            {
                long gui=ChatGui(),panel=P(gui+0x88);
                if (gui==0 || panel==0 || P(panel)!=image+0xe576d8 || U(panel+0xb0)!=1) return null;
                long transfer=panel+0xa38;
                // English dialog.tlk 6383 is Transfer Leadership. The adjacent 1068 removes a player.
                if (P(transfer)!=image+0xe575d0 || U(transfer+0x70)!=6383 || P(transfer+0x68)!=panel ||
                    P(panel+0xf0)!=image+0xdb1850) return null;
                long ids=P(panel+0x510),rows=P(panel+0x520),visible=P(panel+0x188);
                uint count=U(panel+0x518),shown=U(panel+0x190);
                if (count==0 || count>256 || count!=U(panel+0x528) || shown==0 || shown>256 ||
                    count>U(panel+0x51c) || count>U(panel+0x52c) || shown>U(panel+0x194)) return null;
                int index=-1;
                var numbers=Bytes(ids,(int)count*4);
                for(int i=0;i<count;i++) if (BitConverter.ToUInt32(numbers,i*4)==target.Player)
                {
                    if (index!=-1) return null;
                    index=i;
                }
                if (index<0) return null;
                long row=P(rows+index*8);
                if (P(row)!=image+0xe57448 || P(row+0x148)!=panel) return null;
                int buttonIndex=(int)U(row+0xa0);
                if (buttonIndex<0 || buttonIndex>=shown || P(visible+buttonIndex*8)!=row) return null;
                var root=Model(panel);
                var button=Model(transfer);
                var name=Model(row);
                var select=PlayerRow.Center(client,root,name,Scale,76,15);
                var give=PlayerRow.Center(client,root,button,Scale,18,18);
                float y=(root.Y-name.Y)*100-15;
                if (Math.Abs((button.X-root.X)*100-242)>1 || Math.Abs((root.Y-button.Y)*100-59)>1 ||
                    Math.Abs((name.X-root.X)*100-4)>2 || !new Rectangle(Point.Empty,client).Contains(give)) return null;
                int scroll=y<132?-1:y>449?1:0;
                if (scroll!=0)
                {
                    long arrow=panel+(scroll<0?0x298:0x388);
                    if (P(arrow)!=image+0xdafa60) return null;
                    select=PlayerRow.Center(client,root,Model(arrow),Scale,8,scroll<0?-8:8);
                }
                bool selected=U(panel+0x180)==buttonIndex && U(row+0x90)==1;
                if (!new Rectangle(Point.Empty,client).Contains(select) || U(ids+index*4)!=target.Player ||
                    P(rows+index*8)!=row || P(gui+0x88)!=panel || U(panel+0xb0)!=1) return null;
                return new PlayerRow{Panel=panel,Button=row,Select=select,Transfer=give,
                    Selected=selected,Enabled=U(transfer+8)==0,Scroll=scroll};
            }
            catch(EndOfStreamException) { return null; }
        }
    }
}

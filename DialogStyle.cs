using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NwnParty
{
    // Retain native focus, mnemonics, accessibility and DialogResult behaviour.
    internal sealed class AtlasButton : Button
    {
        bool over,down;
        internal AtlasButton()
        {
            FlatStyle=FlatStyle.Flat;
            UseVisualStyleBackColor=false;
            Cursor=Cursors.Hand;
            DoubleBuffered=true;
            FlatAppearance.BorderSize=1;
            FlatAppearance.BorderColor=AtlasStyle.Steel;
        }
        protected override void OnMouseEnter(EventArgs e) {base.OnMouseEnter(e); over=true; Invalidate();}
        protected override void OnMouseLeave(EventArgs e) {base.OnMouseLeave(e); over=false; Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e) {base.OnMouseDown(e); down=e.Button==MouseButtons.Left; Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e) {base.OnMouseUp(e); down=false; Invalidate();}
        protected override void OnMouseCaptureChanged(EventArgs e) {base.OnMouseCaptureChanged(e); if (!Capture) down=false;}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            bool primary=BackColor==AtlasStyle.Ivory;
            var fill=!Enabled?AtlasStyle.Paper:down && over?primary?AtlasStyle.Brass:AtlasStyle.Field:
                over?primary?AtlasStyle.Text:AtlasStyle.Hover:BackColor;
            g.Clear(fill);
            float w=Math.Max(1,Height/38f);
            var border=!Enabled?AtlasStyle.Steel:Focused || over?AtlasStyle.Ivory:FlatAppearance.BorderColor;
            using(var p=new Pen(border,w)) g.DrawRectangle(p,w/2,w/2,Width-w,Height-w);
            if (Focused && ShowFocusCues)
            {
                float d=w*3;
                using(var p=new Pen(primary?AtlasStyle.Brass:AtlasStyle.Steel,w*.7f))
                    g.DrawRectangle(p,d,d,Width-2*d,Height-2*d);
            }
            Rectangle rect=ClientRectangle;
            if (down && over) rect.Offset(0,1);
            TextRenderer.DrawText(g,Text,Font,rect,Enabled?ForeColor:AtlasStyle.Muted,
                TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine);
        }
    }

    internal sealed class AtlasCheck : CheckBox
    {
        internal AtlasCheck()
        {
            FlatStyle=FlatStyle.Flat;
            Cursor=Cursors.Hand;
            DoubleBuffered=true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            float size=Font.Height*.85f;
            var box=new Rectangle(2,(Height-(int)size)/2,(int)size,(int)size);
            using(var pen=new Pen(Focused?AtlasStyle.Ivory:Checked?AtlasStyle.Jade:AtlasStyle.Muted,Math.Max(1,size/13)))
                g.DrawRectangle(pen,box);
            if (Checked) AtlasStyle.Icon(g,AtlasStyle.Mark.Check,box.Left+size/2,Height/2,size,AtlasStyle.Jade);
            int left=(int)(size*1.6f);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(left,0,Width-left,Height),Focused?AtlasStyle.Text:ForeColor,
                TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        }
    }
}

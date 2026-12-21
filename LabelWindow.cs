using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
namespace NwnParty
{
    internal sealed class LabelWindow : Form
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr screen,ref Point dst,
            ref Size size,IntPtr dc,ref Point src,int key,ref uint blend,int flags);
        string previous;
        int widthLimit,previousFontSize;
        float scale;
        bool onMap;
        Point last;
        Size dimensions;

        public LabelWindow()
        {
            FormBorderStyle=FormBorderStyle.None;
            AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual;
            TopMost=true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp=base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80; // layered, pass through, no activation, tool
                return cp;
            }
        }

        public Size Prepare(Caption item,float factor,int limit,int fontSize)
        {
            if (Visible && previous==item.Text && widthLimit==limit && onMap==item.OnMap &&
                scale==factor && previousFontSize==fontSize) return dimensions;
            using (var bmp=Artwork.Make(item.Text,factor,item.OnMap,limit,fontSize))
                Upload(bmp);
            previous=item.Text; widthLimit=limit; onMap=item.OnMap; scale=factor; previousFontSize=fontSize;
            return dimensions;
        }

        internal void Upload(Bitmap bmp)
        {
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
            IntPtr bitmap=bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old=SelectObject(dc,bitmap);
            try
            {
                var src=Point.Empty;
                var size=bmp.Size;
                uint alpha=0x01ff0000;
                if (!UpdateLayeredWindow(Handle,IntPtr.Zero,ref last,ref size,dc,ref src,0,ref alpha,2))
                    throw new System.IO.IOException(Ui.T("Ошибка вывода подписи","Could not display the label"));
                dimensions=size;
            }
            finally
            {
                SelectObject(dc,old);
                DeleteObject(bitmap);
                DeleteDC(dc);
            }
        }

        public void Place(Point position,bool refresh=false)
        {
            if (!refresh && position==last && Visible) return;
            last=position;
            if (!Visible) { Location=position; Show(); }
            if (!SetWindowPos(Handle,new IntPtr(-1),last.X,last.Y,dimensions.Width,dimensions.Height,0x50))
                throw new System.IO.IOException(Ui.T("Ошибка размещения подписи","Could not position the label"));
        }
    }
}

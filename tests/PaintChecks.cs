using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NwnParty
{
    internal sealed partial class LocationSearch
    {
        internal void CheckCountdown()
        {
            using(var actual=new Bitmap(Width,Height))
            using(var expected=new Bitmap(Width,Height))
            using(var g=Graphics.FromImage(actual))
            using(var reference=Graphics.FromImage(expected))
            {
                var now=timers.Received;
                var clip=CountdownBounds;
                g.Clear(BackColor);
                DrawResults(g,ClientRectangle,now);
                if (!countingDown) throw new Exception("Test page needs a running timer");
                foreach(int seconds in new[]{1,60,36000})
                {
                    var state=g.Save();
                    g.SetClip(clip);
                    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.None;
                    using(var paper=new SolidBrush(BackColor)) g.FillRectangle(paper,clip);
                    DrawResults(g,clip,now.AddSeconds(seconds));
                    g.Restore(state);
                    reference.Clear(BackColor);
                    DrawResults(reference,ClientRectangle,now.AddSeconds(seconds));
                    AtlasView.ComparePixels(actual,expected,"Timer "+seconds+" at "+factor);
                }
                if (countingDown) throw new Exception("Expired page should stop the timer");
            }
        }
    }

    internal sealed partial class AtlasView
    {
        internal static void ComparePixels(Bitmap actual,Bitmap expected, string scenario)
        {
            var rect=new Rectangle(Point.Empty,actual.Size);
            var a=actual.LockBits(rect,ImageLockMode.ReadOnly,actual.PixelFormat);
            var b=expected.LockBits(rect,ImageLockMode.ReadOnly,expected.PixelFormat);
            try
            {
                if (CompareBytes(a.Scan0,b.Scan0,new UIntPtr((uint)(a.Stride*a.Height)))==0) return;
                int count=0,x=actual.Width,y=actual.Height,x2=0,y2=0;
                for(int j=0;j<a.Height;j++)
                    for(int i=0;i<a.Width;i++)
                    {
                        if (Marshal.ReadInt32(a.Scan0,j*a.Stride+4*i)==Marshal.ReadInt32(b.Scan0,j*b.Stride+4*i)) continue;
                        x=Math.Min(x,i);y=Math.Min(y,j);x2=Math.Max(x2,i);y2=Math.Max(y2,j);count++;
                    }
                throw new Exception(scenario+" changed "+count+" pixels in "+Rectangle.FromLTRB(x,y,x2+1,y2+1));
            }
            finally {actual.UnlockBits(a);expected.UnlockBits(b);}
        }
        [DllImport("msvcrt.dll",EntryPoint="memcmp",CallingConvention=CallingConvention.Cdecl)]
        static extern int CompareBytes(IntPtr a,IntPtr b,UIntPtr length);

        void Region(Graphics g,float scale,Rectangle pixels)
        {
            if (pixels.IsEmpty) return;
            var state=g.Save();
            g.SetClip(pixels);
            if (pixels.Top==0 && pixels.Bottom<Header*scale) PaintHeader(g,scale);
            else PaintRegion(g,scale,pixels);
            g.Restore(state);
        }
        void CheckPointer(Point p,float scale,Graphics g,Graphics reference,Bitmap actual,Bitmap expected,int wheel=0)
        {
            PaintAreas areas;
            if (PointerDamage(p,wheel,scale,out areas))
            {
                Region(g,scale,areas.First);
                Region(g,scale,areas.Second);
                Region(g,scale,areas.Footer);
            }
            Paint(reference,scale);
            ComparePixels(actual,expected,"Pointer "+p+" wheel "+wheel+" at "+scale+", zoom "+Zoom);
        }

        internal void CheckGroup(float scale)
        {
            ClearHover();
            var size=Pixels(scale).Size;
            using(var actual=new Bitmap(size.Width,size.Height))
            using(var expected=new Bitmap(size.Width,size.Height))
            using(var g=Graphics.FromImage(actual))
            using(var reference=Graphics.FromImage(expected))
            {
                Paint(g,scale);
                for(int i=1;i<Rows;i++)
                {
                    if (badges[i].IsEmpty) throw new Exception("Missing group badge");
                    var b=badges[i];
                    CheckPointer(new Point(42,RosterTop+i*RowHeight+12),scale,g,reference,actual,expected);
                    CheckPointer(new Point(-1,-1),scale,g,reference,actual,expected);
                    CheckPointer(Point.Round(new PointF(b.X+9,b.Y+9)),scale,g,reference,actual,expected);
                }
                CheckPointer(new Point(-1,-1),scale,g,reference,actual,expected);
                if (people.Count>Rows)
                {
                    foreach(int delta in new[]{-120,-120,120,120})
                        CheckPointer(new Point(42,RosterTop+RowHeight+12),scale,g,reference,actual,expected,delta);
                    CheckPointer(new Point(-1,-1),scale,g,reference,actual,expected);
                }
            }
        }

        internal void CheckPaint(float scale)
        {
            // Panning a taller folded canvas can clamp the centre. Put back
            // the exact projection without reselecting the route or resetting scroll.
            var saved=SaveView();
            var size=Pixels(scale).Size;
            using(var actual=new Bitmap(size.Width,size.Height))
            using(var expected=new Bitmap(size.Width,size.Height))
            using(var g=Graphics.FromImage(actual))
            using(var reference=Graphics.FromImage(expected))
            {
                ClearHover();
                Paint(g,scale);
                var choice=ChoiceBounds(1);
                var target=Point.Round(Screen(Path[3].Place.Center));
                var turn=Point.Round(Screen(Path[4].Place.Center));
                foreach(var p in new[]{new Point(25,25),new Point(310,26),new Point(StepsButton.Left+14,StepsButton.Top+12),new Point(30,StepsTop-20),
                    new Point(choice.X+10,choice.Y+10),new Point(ChoiceBounds(0).Left+10,choice.Y+10),
                    target,turn,new Point(70,RosterTop+10),
                    new Point(50,StepsTop+35),new Point(25,25),new Point(-1,-1)})
                    CheckPointer(p,scale,g,reference,actual,expected);
                foreach(int direction in new[]{-120,120})
                    CheckPointer(new Point(75,HideSteps?RouteTop+18:StepsTop+38),scale,g,reference,actual,expected,direction);
                CheckPointer(new Point(-1,-1),scale,g,reference,actual,expected);
                Pan(7,-2);
                Paint(g,scale);
                Pan(-4,3);
                Region(g,scale,MapPixels(scale,false));
                Paint(reference,scale);
                ComparePixels(actual,expected,"Pan at "+scale);
                Pan(-3,-1);
                Paint(g,scale);
                foreach(int direction in new[]{120,-120})
                {
                    CheckPointer(Point.Round(Middle),scale,g,reference,actual,expected,direction);
                }
                ClearHover();
                mode=saved.Mode;
                center=saved.Center;
                Zoom=saved.Zoom;
                hits.Clear();
                badges.Clear();
            }
        }
    }
}

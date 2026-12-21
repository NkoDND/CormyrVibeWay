using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NwnParty
{
    // One small click-through layered window, independent of the atlas window.
    internal sealed class RouteArrow : IDisposable
    {
        LabelWindow window;
        int previousAngle,previousSize;
        long refresh;
        internal const int Near=360;

        static float Value(byte[] data,int at) { return BitConverter.ToSingle(data,at); }

        // WXYZ camera rotation, world axes in physical client pixels. Project
        // the tangent towards the exit at the player. Projecting the exit itself
        // would flip the arrow behind the camera or clip it beyond the far plane.
        internal static bool Project(Guidance cue,Size view,float scale,out Point center,out int angle)
        {
            center=Point.Empty; angle=0;
            if (cue==null || cue.Target==null) return false;
            var pose=cue.Camera;
            double w=Value(pose,12),x=Value(pose,16),y=Value(pose,20),z=Value(pose,24);
            double fov=Value(cue.Lens,0),near=Value(cue.Lens,8),far=Value(cue.Lens,12);
            if (!(Math.Abs(w*w+x*x+y*y+z*z-1)<.01 && fov>1 && fov<179 && near>=0 && far>near)) return false;
            double focal=view.Height*.5/Math.Tan(fov*Math.PI/360);
            double rx=1-2*(y*y+z*z),ry=2*(x*y+w*z),rz=2*(x*z-w*y);
            double ux=2*(x*y-w*z),uy=1-2*(x*x+z*z),uz=2*(y*z+w*x);
            double fx=-2*(x*z+w*y),fy=-2*(y*z-w*x),fz=2*(x*x+y*y)-1;
            double a=cue.Player.X-Value(pose,0),b=cue.Player.Y-Value(pose,4),c=cue.Height+.9-Value(pose,8);
            double depth=fx*a+fy*b+fz*c;
            if (!(depth>near && depth<far)) return false;
            double u=(rx*a+ry*b+rz*c)/depth,v=(ux*a+uy*b+uz*c)/depth;
            double sx=view.Width*.5+focal*u,sy=view.Height*.5-focal*v;
            if (!(sx>=0 && sx<view.Width && sy>=0 && sy<view.Height)) return false;
            double dx=cue.Target.At.X-cue.Player.X,dy=cue.Target.At.Y-cue.Player.Y;
            if (dx*dx+dy*dy<.64)
            {
                // Very close: do not spin around the last few centimetres.
                angle=Near;
                center=new Point((int)Math.Round(sx+48*scale),(int)Math.Round(sy));
                return true;
            }
            double forward=fx*dx+fy*dy;
            double right=rx*dx+ry*dy-u*forward,up=ux*dx+uy*dy-v*forward;
            // Keep forward/back readable at ground-level camera pitch.
            if (Math.Abs(fz)<.18 && Math.Abs(up)<.18*Math.Abs(forward)) up=.18*forward;
            if (!(right*right+up*up>1e-10)) return false;
            double rad=Math.Atan2(-up,right);
            angle=((int)Math.Round(rad*180/Math.PI)+360)%360;
            double vertical=Math.Min(110*scale,focal*Math.Abs(uz-v*fz)/depth);
            double radius=47*scale+Math.Abs(Math.Sin(rad))*Math.Max(12*scale,vertical-15*scale);
            center=new Point((int)Math.Round(sx+radius*Math.Cos(rad)),(int)Math.Round(sy+radius*Math.Sin(rad)));
            return true;
        }

        internal static Bitmap Paint(int angle,int size)
        {
            var bmp=new Bitmap(size,size,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(bmp))
            using(var outline=new Pen(Color.FromArgb(245,29,19,10),4.4f){LineJoin=LineJoin.Round})
            using(var rim=new Pen(Color.FromArgb(255,244,181),1.15f){LineJoin=LineJoin.Round})
            using(var light=new SolidBrush(Color.FromArgb(255,219,92)))
            using(var shade=new SolidBrush(Color.FromArgb(235,141,25)))
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TranslateTransform(size*.5f,size*.5f);
                g.ScaleTransform(size/44f,size/44f);
                if (angle==Near)
                {
                    outline.Width=6; rim.Width=2.5f;
                    g.DrawEllipse(outline,-9,-9,18,18);
                    g.DrawEllipse(rim,-9,-9,18,18);
                    g.FillEllipse(light,-3,-3,6,6);
                }
                else
                {
                    g.RotateTransform(angle);
                    PointF tip=new PointF(17,0),top=new PointF(-10,-12);
                    PointF notch=new PointF(-4,0),bottom=new PointF(-10,12);
                    var shape=new[]{tip,top,notch,bottom};
                    g.DrawPolygon(outline,shape);
                    g.FillPolygon(light,shape);
                    g.FillPolygon(shade,new[]{tip,bottom,notch});
                    g.DrawPolygon(rim,shape);
                    var tail=new[]{new PointF(-15,-6),new PointF(-12,0),new PointF(-15,6)};
                    g.DrawLines(outline,tail);
                    rim.Width=1.6f;
                    g.DrawLines(rim,tail);
                }
            }
            return bmp;
        }

        internal void Show(Guidance cue,Size view,Point origin,float scale,long now)
        {
            Point center;
            int angle;
            if (!Project(cue,view,scale,out center,out angle)) { Hide(); return; }
            int size=2*(int)Math.Round(22*scale);
            var position=new Point(center.X-size/2,center.Y-size/2);
            if (position.X<0 || position.Y<0 || position.X+size>view.Width || position.Y+size>view.Height)
            { Hide(); return; }
            if (window==null) window=new LabelWindow();
            if (!window.Visible || angle!=previousAngle || size!=previousSize)
            {
                using(var bmp=Paint(angle,size)) window.Upload(bmp);
                previousAngle=angle; previousSize=size;
            }
            position.Offset(origin);
            window.Place(position,now>=refresh);
            if (now>=refresh) refresh=now+500;
        }

        string previousInstruction;
        internal void ShowInstruction(string instruction,Size view,Point origin,float scale,long now)
        {
            if (window==null) window=new LabelWindow();
            int size=(int)Math.Round(100*scale);
            if (!window.Visible || previousAngle!=-1 || previousInstruction!=instruction || previousSize!=size)
            {
                using(var bmp=Artwork.Make(instruction,scale,false,view.Width,13))
                {
                    window.Upload(bmp);
                    gateWidth=bmp.Width;
                }
                previousAngle=-1; previousInstruction=instruction; previousSize=size;
            }
            window.Place(new Point(origin.X+(view.Width-gateWidth)/2,origin.Y+view.Height*2/3),now>=refresh);
            if (now>=refresh) refresh=now+500;
        }
        int gateWidth;
        internal void Hide() { if (window!=null && window.Visible) window.Hide(); }
        public void Dispose() { if (window!=null) window.Dispose(); }
    }
}

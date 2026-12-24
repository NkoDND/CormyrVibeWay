using System.Drawing;
using System.Drawing.Drawing2D;

namespace NwnParty
{
    internal sealed class AtlasType
    {
        internal static readonly string[] Faces={"Segoe UI Semibold","Segoe UI","Tahoma","Verdana","Arial"};
        internal static readonly int[] Sizes={100,115,130,150};
        internal int Face,Size=1;
        internal string Family {get {return Faces[Face];}}
        internal string Strong {get {return Face==0?"Segoe UI":Family;}}
        internal float Ratio {get {return Sizes[Size]/100f;}}
    }

    // One palette for the atlas, search window, and dialogs. Game-specific
    // colours (boss tiers, portals, faction towers) remain in MapSymbols.
    internal static class AtlasStyle
    {
        internal static Color Rgb(int rgb) { return Color.FromArgb(unchecked((int)0xff000000)|rgb); }
        internal static readonly Color Ink=Rgb(0x141514),Paper=Rgb(0x222321),Field=Rgb(0x10110f),
            Steel=Rgb(0x54564f),Hover=Rgb(0x3a3b34),Text=Rgb(0xfff2d6),Muted=Rgb(0xd7cfbd),
            Brass=Rgb(0xa18656),Ivory=Rgb(0xf1d196),Gold=Rgb(0xffcf65),Jade=Rgb(0x7adac3),
            Verdigris=Rgb(0x1e4339),Warning=Rgb(0xff9f86);
        internal const string TitleFace="Georgia";
        internal enum Mark { Party, Map, Layers, Shield, Search, Close, Plus, Minus, Down, Up, Right, List, Focus, Check, Flag, Reset, Timer, Pin, Route }

        internal static Color Blend(Color a,Color b,float t)
        {
            return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
        }

        // All strokes share a 16-unit square and round joins, including at fractional DPI.
        internal static void Icon(Graphics g,Mark mark,float x,float y,float side,Color tint)
        {
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(x,y);
            g.ScaleTransform(side/16f,side/16f);
            using(var p=new Pen(tint,1.45f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
            {
                switch(mark)
                {
                    case Mark.Party:
                        g.DrawEllipse(p,-5,-6,5,5);
                        g.DrawArc(p,-7,1,9,9,180,180);
                        g.DrawArc(p,1,-5,4,4,-90,180);
                        g.DrawArc(p,-1,1,8,8,270,90); break;
                    case Mark.Map:
                        g.DrawPolygon(p,new[]{new Point(-7,-4),new Point(-2,-6),new Point(2,-4),new Point(7,-6),
                            new Point(7,4),new Point(2,6),new Point(-2,4),new Point(-7,6)});
                        g.DrawLine(p,-2,-6,-2,4); g.DrawLine(p,2,-4,2,6); break;
                    case Mark.Layers:
                        g.DrawPolygon(p,new[]{new Point(0,-6),new Point(7,-3),new Point(0,0),new Point(-7,-3)});
                        for(int i=0;i<4;i+=3) g.DrawLines(p,new[]{new Point(-7,i),new Point(0,3+i),new Point(7,i)}); break;
                    case Mark.Shield:
                        g.DrawPolygon(p,new[]{new Point(-6,-5),new Point(0,-7),new Point(6,-5),new Point(5,2),
                            new Point(0,7),new Point(-5,2)});
                        g.DrawLine(p,0,-4,0,3); break;
                    case Mark.Search:
                        g.DrawEllipse(p,-6,-6,9.5f,9.5f); g.DrawLine(p,2,2,6,6); break;
                    case Mark.Close:
                        g.DrawLine(p,-5,-5,5,5); g.DrawLine(p,5,-5,-5,5); break;
                    case Mark.Plus: g.DrawLine(p,0,-5,0,5); goto case Mark.Minus;
                    case Mark.Minus: g.DrawLine(p,-5,0,5,0); break;
                    case Mark.Up: case Mark.Down: case Mark.Right:
                        if (mark==Mark.Up) g.RotateTransform(180);
                        if (mark==Mark.Right) g.RotateTransform(-90);
                        g.DrawLines(p,new[]{new Point(-5,-2),new Point(0,3),new Point(5,-2)}); break;
                    case Mark.List:
                        for(int i=-4;i<=4;i+=4) { g.DrawLine(p,-2,i,6,i); g.DrawLine(p,-6,i,-5,i); } break;
                    case Mark.Focus:
                        g.DrawEllipse(p,-5,-5,10,10);
                        for(int i=0;i<4;i++) { g.DrawLine(p,0,-7,0,-3); g.RotateTransform(90); } break;
                    case Mark.Check:
                        g.DrawLines(p,new[]{new Point(-5,0),new Point(-1,4),new Point(6,-4)}); break;
                    case Mark.Flag:
                        g.DrawLines(p,new[]{new Point(-5,7),new Point(-5,-6),new Point(6,-6),new Point(3,-2),
                            new Point(6,1),new Point(-5,1)}); break;
                    case Mark.Reset:
                        g.DrawArc(p,-5,-5,11,11,190,295);
                        g.DrawLines(p,new[]{new Point(-6,-6),new Point(-6,-1),new Point(-1,-1)}); break;
                    case Mark.Timer:
                        g.DrawEllipse(p,-6,-6,12,12); g.DrawLines(p,new[]{new Point(0,-3),new Point(0,0),new Point(3,2)}); break;
                    case Mark.Pin:
                        g.DrawArc(p,-5,-7,10,10,145,250);
                        g.DrawLines(p,new[]{new Point(-4,1),new Point(0,7),new Point(4,1)}); g.DrawEllipse(p,-1.3f,-3.3f,2.6f,2.6f); break;
                    case Mark.Route:
                        g.DrawEllipse(p,-7,2,4,4); g.DrawEllipse(p,3,-6,4,4);
                        g.DrawBezier(p,-3,4,12,4,-12,-4,3,-4); break;
                }
            }
            g.Restore(state);
        }

        internal static void Rose(Graphics g,float x,float y,float size,Color light)
        {
            var state=g.Save();
            g.TranslateTransform(x,y);
            g.ScaleTransform(size/40,size/40);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var metal=new Pen(Brass,1.15f))
            using(var glint=new SolidBrush(light))
            using(var bronze=new SolidBrush(Brass))
            using(var gem=new SolidBrush(Jade))
            using(var edge=new Pen(Ink,1.2f))
            {
                g.DrawEllipse(metal,-14,-14,28,28);
                g.DrawEllipse(metal,-11.5f,-11.5f,23,23);
                for(int i=0;i<4;i++)
                {
                    g.DrawLine(metal,0,0,-11,-11);
                    g.FillPolygon(glint,new[]{new Point(0,-20),new Point(4,-4),Point.Empty});
                    g.FillPolygon(bronze,new[]{new Point(0,-20),new Point(-4,-4),Point.Empty});
                    g.RotateTransform(90);
                }
                g.FillEllipse(gem,-3,-3,6,6);
                g.DrawEllipse(edge,-3,-3,6,6);
            }
            g.Restore(state);
        }

        internal static void Rule(Graphics g,int x1,int x2,int y,Color color)
        {
            using(var p=new Pen(color)) g.DrawLine(p,x1,y,x2,y);
        }
    }
}

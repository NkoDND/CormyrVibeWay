using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace NwnParty
{
    internal sealed partial class Party
    {
        // NWN:EE build checked in Party. Read only the open Player Menu and its three
        // named tooltip bindings. A closed or changing window is not a blank profile.
        const string MenuName="JsonWindow::nui_cormenu";
        static readonly string[] HintKeys={"btn_stgate1_ttip","btn_stgate2_ttip","btn_stgate3_ttip"};

        string MenuText(long s,int limit)
        {
            long length=P(s+16),capacity=P(s+24);
            if (length<0 || length>limit || capacity<15 || capacity<length || capacity>65536)
                throw new EndOfStreamException();
            if (length==0) return "";
            long buffer=capacity==15?s:P(s);
            var text=Bytes(buffer,(int)length+1);
            if (text[length]!=0 || P(s+16)!=length || (capacity!=15 && P(s)!=buffer))
                throw new EndOfStreamException();
            return Clean(text);
        }

        string[] MenuHints(long window)
        {
            if (P(window)!=image+0xe43828 || MenuText(window+0xc0,64)!=MenuName) return null;
            long fields=window+0x270,head=P(fields),count=P(fields+8);
            if (count<3 || count>128 || head==0) return null;
            var values=new string[3];
            long field=P(head);
            for(int i=0;i<count && field!=head;i++,field=P(field))
            {
                if (P(field+32)!=16) continue;
                int index=Array.IndexOf(HintKeys,MenuText(field+16,16));
                if (index<0) continue;
                if (values[index]!=null || P(field+64)!=1) return null;
                long binding=P(P(field+56));
                if (MenuText(binding+24,16)!=HintKeys[index]) return null;
                long tooltip=P(binding+80);
                if ((U(tooltip+88)&255)!=3) return null;
                values[index]=MenuText(P(tooltip+96),192);
            }
            if (field!=head || Array.Exists(values,x=>x==null) || P(fields)!=head || P(fields+8)!=count)
                return null;
            return values;
        }

        internal string[] StargateHints()
        {
            try
            {
                long windows=image+0x1422c08;
                long count=P(windows+8);
                if (count<1 || count>128) return null;
                long head=P(windows);
                long item=P(head);
                for(int i=0;i<count && item!=head;i++,item=P(item))
                {
                    if (P(item+32)!=MenuName.Length || MenuText(item+16,64)!=MenuName) continue;
                    long window=P(item+48);
                    string[] hints=MenuHints(window);
                    if (hints==null || P(item+48)!=window || P(windows)!=head || P(windows+8)!=count ||
                        MenuText(item+16,64)!=MenuName) return null;
                    return hints;
                }
            }
            catch(EndOfStreamException) { } // NUI was rebuilt during a frame.
            return null;
        }
    }

    // Only keep the last confirmed snapshot for this character in this session.
    internal sealed class Stargates
    {
        internal readonly string[] Names=new string[3];
        internal readonly Site[] Places=new Site[3];
        internal string Synced;

        internal bool Sync(Atlas map,string[] names)
        {
            if (names==null || names.Length!=3 || Array.Exists(names,x=>x==null)) return false;
            bool changed=Synced==null;
            for(int i=0;i<3;i++)
            {
                if (names[i]==Names[i]) continue;
                Names[i]=names[i];
                var site=map.Find(names[i]);
                Places[i]=site==null || site.IsHub?null:site;
                changed=true;
            }
            if (changed) Synced=DateTime.Now.ToString("HH:mm:ss");
            return changed;
        }
    }

    internal sealed partial class AtlasView
    {
        Stargates gates=new Stargates();
        internal Stargates Gates {get {return gates;}}
        readonly Dictionary<Site,string> gateLabels=new Dictionary<Site,string>();

        internal void LoadGates(Stargates profile)
        {
            gates=profile;
            Map.SetStargates(profile.Places);
            RefreshGateLabels();
            if (Goal!=null) Recalculate();
        }
        void RefreshGateLabels()
        {
            gateLabels.Clear();
            hits.Clear();
            for(int i=0;i<3;i++)
            {
                var place=gates.Places[i];
                if (!Map.GateEnabled(i) || place==null) continue;
                string text;
                gateLabels[place]=(gateLabels.TryGetValue(place,out text)?text+" · ":"Gate ")+(i+1);
            }
        }
        internal bool IsGateTarget(Point p)
        {
            if (gateLabels.Count!=0 && Canvas.Contains(p))
                foreach(var hit in hits) if (hit.Key.Contains(p) && gateLabels.ContainsKey(hit.Value)) return true;
            return false;
        }

        // Prefer a badge inside a large tile. At overview zoom attach a short
        // leader to the visible edge instead of covering the tile or its pins.
        RectangleF GateBox(RectangleF tile,float w,List<RectangleF> occupied)
        {
            const float h=18;
            float cx=tile.Left+tile.Width/2,cy=tile.Top+tile.Height/2;
            var positions=new List<PointF>();
            if (tile.Height>=43 && tile.Width>=w+6) positions.Add(new PointF(cx-w/2,tile.Bottom-h-3));
            for(int i=0;i<5;i++)
            {
                float d=5+i*(h+3);
                positions.Add(new PointF(cx-w/2,tile.Bottom+d));
                positions.Add(new PointF(cx-w/2,tile.Top-d-h));
                positions.Add(new PointF(tile.Right+d,cy-h/2));
                positions.Add(new PointF(tile.Left-d-w,cy-h/2));
            }
            foreach(var pos in positions)
            {
                var r=new RectangleF(Math.Max(3,Math.Min(Width-3-w,pos.X)),
                    Math.Max(Header+3,Math.Min(Canvas.Bottom-3-h,pos.Y)),w,h);
                if (r.IntersectsWith(tile) && !tile.Contains(r)) continue;
                var padded=RectangleF.Inflate(r,2,2);
                if (!occupied.Exists(b=>b.IntersectsWith(padded))) return r;
            }
            return RectangleF.Empty;
        }

        void DrawGateLabels(Graphics g,List<RectangleF> taken)
        {
            if (gateLabels.Count==0) return;
            using (var font=new Font("Segoe UI",10.5f,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var ring=new Pen(Purple,1.35f))
            using (var core=new SolidBrush(C(0xebe0ff)))
            using (var outline=new Pen(Ink,3.5f))
            foreach(var pair in gateLabels)
            {
                var site=pair.Key;
                var tile=RectangleF.Intersect(Box(site),Canvas);
                if (tile.Width<2 || tile.Height<2) continue;
                var occupied=new List<RectangleF>(taken);
                foreach(var other in gateLabels.Keys)
                    if (other!=site) occupied.Add(Box(other));
                var box=GateBox(tile,(float)Math.Ceiling(g.MeasureString(pair.Value,font).Width)+22,occupied);
                if (box.IsEmpty) continue;
                if (!tile.Contains(box))
                {
                    float x=tile.Left+tile.Width/2,y=tile.Top+tile.Height/2;
                    var end=new PointF(Math.Max(box.Left+5,Math.Min(box.Right-5,x)),
                        Math.Max(box.Top+4,Math.Min(box.Bottom-4,y)));
                    var start=new PointF(Math.Max(tile.Left,Math.Min(tile.Right,end.X)),
                        Math.Max(tile.Top,Math.Min(tile.Bottom,end.Y)));
                    g.DrawLine(outline,start,end);
                    g.DrawLine(ring,start,end);
                    g.FillEllipse(core,start.X-1.6f,start.Y-1.6f,3.2f,3.2f);
                }
                Panel(g,box,hover==site?C(0x56377a):C(0x271c40),hover==site?Text:Purple,5,1.1f);
                float px=box.X+9,py=box.Y+9;
                g.DrawEllipse(ring,px-3.8f,py-5.7f,7.6f,11.4f);
                g.FillPolygon(core,new[]{new PointF(px,py-3.3f),new PointF(px+1.6f,py),
                    new PointF(px,py+3.3f),new PointF(px-1.6f,py)});
                Label(g,pair.Value,new RectangleF(box.X+16,box.Y,box.Width-17,box.Height),
                    10.5f,C(0xefe6ff),true);
                taken.Add(box);
                hits.Add(new KeyValuePair<RectangleF,Site>(box,site));
            }
        }
    }
}

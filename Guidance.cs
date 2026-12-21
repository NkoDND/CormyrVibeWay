using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace NwnParty
{
    internal enum MarkKind { Pin, Trigger, Door, Portal, ThirdLine, ToFirstLine, FirstLanding, ThirdLanding }

    internal sealed class ExitMark
    {
        internal readonly MarkKind Kind;
        internal readonly Site Destination;
        internal readonly PointF At;

        internal ExitMark(MarkKind kind,Site destination,PointF at)
        {
            Kind=kind; Destination=destination; At=at;
        }

        static double DistanceSquared(PointF a,PointF b)
        {
            double x=a.X-b.X, y=a.Y-b.Y;
            return x*x+y*y;
        }

        // Both levels are 12 tiles across. The two sets of matching exits
        // sit at X=45 and X=95, on opposite sides of the gap on level 1.
        internal static LairSide SideAt(PointF at)
        {
            if (!(at.X>0 && at.X<120 && at.Y>=0 && at.Y<=120) || at.X==60) return LairSide.Unknown;
            return at.X<60?LairSide.West:LairSide.East;
        }

        // A map pin names an arrival point. Only a usable portal can be an
        // entrance. In particular, "Third Defence Line" exists on both sides.
        internal static MarkKind Identify(MarkKind kind,string name)
        {
            if (kind!=MarkKind.Portal && kind!=MarkKind.Pin) return kind;
            if (name.Equals("Third Defence Line",StringComparison.OrdinalIgnoreCase))
                return kind==MarkKind.Portal?MarkKind.ThirdLine:MarkKind.ThirdLanding;
            if (kind==MarkKind.Pin && name.Equals("First Defence Line",StringComparison.OrdinalIgnoreCase))
                return MarkKind.FirstLanding;
            if (kind==MarkKind.Portal && name.Equals("To First Defence Line",StringComparison.OrdinalIgnoreCase))
                return MarkKind.ToFirstLine;
            return kind;
        }

        // The client streams portal objects only at short range. Use measured
        // coordinates solely on matching layouts, and prefer live objects.
        internal static void CompleteCityMarks(List<ExitMark> marks,Size region)
        {
            if (region==new Size(130,170) && !marks.Exists(m=>m.Kind==MarkKind.ThirdLine) &&
                marks.Exists(m=>m.Kind==MarkKind.Pin && m.Destination!=null &&
                    m.Destination.Name.EndsWith(" - City Core",StringComparison.Ordinal) &&
                    DistanceSquared(m.At,new PointF(65,153.5f))<1) &&
                marks.Exists(m=>m.Kind==MarkKind.Pin && m.Destination!=null &&
                    m.Destination.Name.EndsWith(" - Approach",StringComparison.Ordinal) &&
                    DistanceSquared(m.At,new PointF(6.28f,25))<1))
                marks.Add(new ExitMark(MarkKind.ThirdLine,null,new PointF(34.7f,45.1f)));
            if (region==new Size(120,120) && !marks.Exists(m=>m.Kind==MarkKind.ToFirstLine) &&
                marks.Exists(m=>m.Kind==MarkKind.FirstLanding && DistanceSquared(m.At,new PointF(35,30))<1) &&
                marks.Exists(m=>m.Kind==MarkKind.ThirdLanding && DistanceSquared(m.At,new PointF(95,55))<1))
                marks.Add(new ExitMark(MarkKind.ToFirstLine,null,new PointF(65.37f,25.08f)));
        }

        internal static ExitMark Choose(List<ExitMark> marks,Step next,PointF player)
        {
            if (next==null || next.Place==null || next.Via==Move.Start) return null;
            if (next.Instant) return null; // J and teleport potions work in place.
            ExitMark gate=Direct(marks,next,player);
            if (next.Passage==CityPassage.CastleToCore)
            {
                var portal=marks.Find(m=>m.Kind==MarkKind.ThirdLine);
                if (portal!=null && (gate==null || DistanceSquared(player,portal.At)<DistanceSquared(player,gate.At)))
                    return portal;
            }
            if (next.Passage==CityPassage.CoreToApproach && gate!=null)
            {
                var portal=marks.Find(m=>m.Kind==MarkKind.ToFirstLine);
                var landing=marks.Find(m=>m.Kind==MarkKind.FirstLanding);
                // Include the remaining walk from the landing to the real exit.
                // After teleporting, walking directly necessarily wins.
                if (portal!=null && landing!=null &&
                    Math.Sqrt(DistanceSquared(player,portal.At))+Math.Sqrt(DistanceSquared(landing.At,gate.At))
                        <Math.Sqrt(DistanceSquared(player,gate.At)))
                    return portal;
            }
            return gate;
        }

        // A pin is available across the area. Actual exits can arrive much later,
        // when they are in range. Never pick an exit just because it is near us.
        static ExitMark Direct(List<ExitMark> marks,Step next,PointF player)
        {
            ExitMark chosen=null;
            foreach(var m in marks)
            {
                if (m.Destination!=next.Place && (next.Place.Whole==null || m.Destination!=next.Place.Whole)) continue;
                if (next.LairDoor!=LairSide.Unknown && SideAt(m.At)!=next.LairDoor) continue;
                if (chosen==null || (chosen.Kind==MarkKind.Pin && m.Kind!=MarkKind.Pin) ||
                    (chosen.Kind==m.Kind && DistanceSquared(player,m.At)<DistanceSquared(player,chosen.At)))
                    chosen=m;
            }
            if (chosen==null || chosen.Kind!=MarkKind.Pin || next.Via!=Move.Walk) return chosen;
            double best=8*8;
            ExitMark result=chosen;
            foreach(var m in marks)
            {
                if (m.Destination!=null || (m.Kind!=MarkKind.Door && m.Kind!=MarkKind.Trigger)) continue;
                if (next.LairDoor!=LairSide.Unknown && SideAt(m.At)!=next.LairDoor) continue;
                double d=DistanceSquared(chosen.At,m.At);
                if (d>=best) continue;
                // Two nearby doors may lead to different areas.
                if (marks.Exists(p=>p.Kind==MarkKind.Pin && p.Destination!=chosen.Destination &&
                    DistanceSquared(p.At,m.At)<=d)) continue;
                best=d; result=m;
            }
            return result;
        }
    }

    internal sealed class Guidance
    {
        internal PointF Player;
        internal float Height;
        internal ExitMark Target;
        internal byte[] Camera,Lens;
    }

    internal sealed partial class Party
    {
        readonly List<ExitMark> marks=new List<ExitMark>();
        long scanAfter,scanArea;
        uint scanId;

        long Lookup(long buckets,uint cap,uint id)
        {
            long node=P(buckets+8L*(id%cap+(id>>31)*cap));
            for(int i=0;node!=0 && i<256;i++)
            {
                var link=Bytes(node,24);
                if (BitConverter.ToUInt32(link,0)==(id&0x7fffffff)) return BitConverter.ToInt64(link,8);
                node=BitConverter.ToInt64(link,16);
            }
            return 0;
        }

        static bool Inside(PointF p,Size region)
        {
            return p.X>=-1 && p.X<=region.Width+1 && p.Y>=-1 && p.Y<=region.Height+1;
        }

        // Map tooltip objects are owned by the area even if the mini-map is closed.
        // Read enabled module pins only. Discard a list that changed while reading it.
        void Pins(Atlas atlas,long area,Size region)
        {
            uint count=U(area+0x2c0);
            long list=P(area+0x2b8);
            if (count==0 || count>1024 || count>U(area+0x2c4) || list==0) return;
            var raw=Bytes(list,(int)count*8);
            for(int i=0;i<count;i++)
            {
                long pin=BitConverter.ToInt64(raw,i*8);
                if (pin==0 || P(pin)!=image+0xe72800 || U(pin+0x170)!=1 || U(pin+0x18c)!=0) continue;
                var point=Pair(pin+0x38);
                if (!Inside(point,region)) continue;
                string name=Text(pin+0x178);
                Site site=atlas.Find(name);
                var kind=ExitMark.Identify(MarkKind.Pin,name);
                if ((site!=null || kind!=MarkKind.Pin) && P(pin)==image+0xe72800 && P(list+8*i)==pin)
                    marks.Add(new ExitMark(kind,site,point));
            }
            if (P(area+0x2b8)!=list || U(area+0x2c0)!=count) marks.Clear();
        }

        // The trigger object's position is one corner, often at the end of a
        // 10-metre boundary. Aim inside its footprint, not at that corner.
        PointF? TriggerCenter(long obj,Size region)
        {
            uint count=U(obj+0x1a0);
            long vertices=P(obj+0x1a8);
            if (count<3 || count>255 || vertices==0) return null;
            var data=Bytes(vertices,(int)count*12);
            float minX=float.MaxValue,minY=float.MaxValue,maxX=float.MinValue,maxY=float.MinValue;
            for(int i=0;i<count;i++)
            {
                float x=BitConverter.ToSingle(data,i*12),y=BitConverter.ToSingle(data,i*12+4);
                if (!Inside(new PointF(x,y),region)) return null;
                minX=Math.Min(minX,x); maxX=Math.Max(maxX,x);
                minY=Math.Min(minY,y); maxY=Math.Max(maxY,y);
            }
            if (P(obj+0x1a8)!=vertices || U(obj+0x1a0)!=count) return null;
            return new PointF((minX+maxX)/2,(minY+maxY)/2);
        }

        void Exits(Atlas atlas,long area,Size region,long buckets,uint cap)
        {
            uint count=U(area+0x320);
            long list=P(area+0x318);
            if (list==0 || count==0 || count>32768 || count>U(area+0x324)) return;
            var ids=Bytes(list,(int)count*4);
            var objects=new List<ExitMark>();
            for(int i=0;i<count;i++)
            {
                uint id=BitConverter.ToUInt32(ids,4*i);
                if (id==Invalid) continue;
                try
                {
                    long obj=Lookup(buckets,cap,id);
                    if (obj==0) continue;
                    uint type=U(obj+12)&255;
                    if ((type!=7 && type!=9 && type!=10) || U(obj+8)!=id || P(obj+0x30)!=area) continue;
                    MarkKind kind;
                    PointF point;
                    Site site;
                    if (type==7)
                    {
                        if (U(obj+0x188)!=0 || U(obj+0x18c)!=1) continue;
                        var center=TriggerCenter(obj,region);
                        if (!center.HasValue) continue;
                        point=center.Value;
                        kind=MarkKind.Trigger;
                        site=atlas.Find(Text(obj+0x178));
                    }
                    else
                    {
                        if (type==10 && U(obj+0x1c0)!=1) continue;
                        kind=type==10?MarkKind.Door:MarkKind.Portal;
                        string name=Text(obj+0x170);
                        site=atlas.Find(name);
                        kind=ExitMark.Identify(kind,name);
                        if (kind==MarkKind.Portal && site==null) continue;
                        point=Pair(obj+0x38);
                    }
                    if (Inside(point,region) && U(obj+8)==id && P(obj+0x30)==area)
                        objects.Add(new ExitMark(kind,site,point));
                }
                catch(EndOfStreamException) { } // Object left the visible scene.
            }
            if (P(area+0x318)==list && U(area+0x320)==count) marks.AddRange(objects);
        }

        long LocalCreature(long buckets,uint cap,uint local,long area)
        {
            if (buckets==0 || cap<1 || cap>1000000) return 0;
            long me=Lookup(buckets,cap,local);
            return me!=0 && U(me+8)==local && (U(me+12)&255)==5 && P(me+0x30)==area &&
                U(me+0x458)==Here ? me : 0;
        }

        // Resolve the starting side even without a route or an open minimap.
        LairSide LocalLairSide(long app,long area,uint owner)
        {
            try
            {
                long table=P(app+0x28);
                if (table==0 || U(area+12)!=12 || U(area+16)!=12) return LairSide.Unknown;
                long me=LocalCreature(P(table),U(table+0x1c),owner,area);
                return me==0 ? LairSide.Unknown : ExitMark.SideAt(Pair(me+0x38));
            }
            catch(EndOfStreamException) { return LairSide.Unknown; }
        }

        // Only the active route needs the camera.
        // Never reuse a previous area's target during a load or focus change.
        internal Guidance Guide(Atlas atlas,Step next,uint expectedArea,long now)
        {
            if (next==null || Here==0 || Here==Invalid || Here!=expectedArea) return null;
            try
            {
                long app=P(P(P(image+0x12df970))+8);
                if (P(app+0x448)!=0) return null;
                long module=P(app+0x30), table=P(app+0x28);
                uint local=U(app+0x48);
                if (module==0 || table==0 || local==Invalid) return null;
                long area=P(module+0xf8), camera=P(module+0xe8), buckets=P(table);
                uint cap=U(table+0x1c);
                if (area==0 || U(area+0x118)!=Here || camera==0) return null;
                uint width=U(area+12),height=U(area+16);
                if (width<1 || width>256 || height<1 || height>256) return null;
                var region=new Size((int)width*10,(int)height*10);
                long me=LocalCreature(buckets,cap,local,area);
                if (me==0) return null;
                if (area!=scanArea || Here!=scanId || now>=scanAfter)
                {
                    scanAfter=0;
                    marks.Clear();
                    Pins(atlas,area,region);
                    Exits(atlas,area,region,buckets,cap);
                    ExitMark.CompleteCityMarks(marks,region);
                    scanArea=area; scanId=Here; scanAfter=now+450;
                }
                PointF at=Pair(me+0x38);
                float z=F(me+0x40);
                if (!Inside(at,region) || !(Math.Abs(z)<10000)) return null;
                var target=ExitMark.Choose(marks,next,at);
                if (target==null) return null;
                var result=new Guidance {Player=at,Height=z,Target=target,
                    Camera=Bytes(camera+0xb0,28),Lens=Bytes(camera+0x4c8,16)};
                if (P(app+0x448)!=0 || P(app+0x30)!=module || U(app+0x48)!=local || P(module+0xf8)!=area ||
                    P(module+0xe8)!=camera || U(area+0x118)!=Here || U(me+8)!=local || P(me+0x30)!=area) return null;
                return result;
            }
            catch(EndOfStreamException) { return null; }
        }
    }
}

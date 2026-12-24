using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace NwnParty
{
    internal struct Caption
    {
        public string Text;
        public Point Anchor;
        public Rectangle Bounds;
        public bool OnMap;
    }

    internal static class Layout
    {
        // NWN GUI models use hundredths of scene units, with the origin at bottom left.
        // Scale the offsets from the panel's own origin, including when dragged.
        public static PointF MapCenter(PointF root,PointF surface,Size view,float scale)
        {
            return new PointF(root.X*100+(surface.X-root.X)*100*scale,
                view.Height-root.Y*100+(root.Y-surface.Y)*100*scale);
        }

        public static Point Marker(PointF center,Size tiles,PointF location,int pixels,float scale)
        {
            return Point.Round(new PointF(center.X+(location.X/10f-tiles.Width*.5f)*pixels*scale,
                center.Y-(location.Y/10f-tiles.Height*.5f)*pixels*scale));
        }

        public static Point Portrait(Size view,PointF bar,PointF portrait,float scale)
        {
            return Point.Round(new PointF(view.Width-(view.Width-100*bar.X)*scale,
                ((bar.Y-portrait.Y)*100-26)*scale));
        }

        public static Rectangle PlayerListBounds(Size view,PointF root,float scale)
        {
            return PanelBounds(view,root,scale,460);
        }

        internal static Rectangle PanelBounds(Size view,PointF root,float scale,float height,float width=360)
        {
            // Most HUD panels are 360 units wide. The root is already
            // positioned in screen pixels, only their contents use UI scale.
            var panel=Rectangle.Round(new RectangleF(root.X*100,view.Height-root.Y*100,width*scale,height*scale));
            return Rectangle.Intersect(new Rectangle(Point.Empty,view),panel);
        }

        internal static float SheetHeight(PointF root,PointF grip)
        {
            // The resize grip starts 12 units above the bottom (468 at default size).
            float h=(root.Y-grip.Y)*100+12;
            return h>=200 && h<=8192?h:480;
        }
    }

    internal sealed partial class Party : IDisposable
    {
        [DllImport("kernel32.dll")] static extern SafeProcessHandle OpenProcess(int access,bool inherit,int id);
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(SafeProcessHandle h,IntPtr addr,
            [Out] byte[] bytes,IntPtr size,out IntPtr count);
        readonly SafeProcessHandle handle;
        readonly Portraits portraits;
        readonly long image;
        readonly byte[] scalar=new byte[8];
        static readonly UTF8Encoding utf8=new UTF8Encoding(false,true);
        const uint Invalid=0x7f000000;
        public float Scale {get; private set;}
        public int Members {get; private set;}
        public uint Here {get; private set;}
        public bool MapShown {get; private set;}
        public Rectangle MiniMap {get; private set;}
        public Rectangle PlayerList {get; private set;}
        internal readonly List<Rectangle> OpenPanels=new List<Rectangle>(4);

        public Party(Process p)
        {
            if (!String.Equals(p.ProcessName,"nwmain",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
            ProcessModule exe=p.MainModule;
            using (var stream=File.OpenRead(exe.FileName))
            using (var sha=SHA256.Create())
                if (exe.ModuleMemorySize!=0x1716000 || BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=
                    "3B7CB1252E0EDB2CE22D7971F333AADE027039AE30A45B4BC64732C3E6BEC73A")
                    throw new InvalidDataException(Ui.T("Версия NWN не поддерживается","Unsupported NWN version"));
            portraits=new Portraits(exe.FileName,p.Id);
            handle=OpenProcess(0x410,false,p.Id);
            try
            {
                if (handle.IsInvalid || p.HasExited) throw new IOException(Ui.T("Нет доступа к игре","Cannot access the game"));
                image=exe.BaseAddress.ToInt64();
                long pe=image+U(image+0x3c);
                if (U(pe)!=0x4550 || U(pe+8)!=0x68e408bc || U(pe+80)!=0x1716000)
                    throw new InvalidDataException(Ui.T("Сборка NWN не поддерживается","Unsupported NWN build"));
            }
            catch { handle.Dispose(); throw; }
        }

        public void Dispose() { portraits.Dispose(); handle.Dispose(); }
        void Read(long at,byte[] buf,int length)
        {
            IntPtr n;
            if (at<65536 || !ReadProcessMemory(handle,new IntPtr(at),buf,new IntPtr(length),out n)
                || n.ToInt64()!=length) throw new EndOfStreamException();
        }
        byte[] Bytes(long at,int length) { var buf=new byte[length]; Read(at,buf,length); return buf; }
        long P(long at) { Read(at,scalar,8); return BitConverter.ToInt64(scalar,0); }
        uint U(long at) { Read(at,scalar,4); return BitConverter.ToUInt32(scalar,0); }
        float F(long at) { Read(at,scalar,4); return BitConverter.ToSingle(scalar,0); }
        PointF Pair(long at)
        {
            Read(at,scalar,8);
            float x=BitConverter.ToSingle(scalar,0), y=BitConverter.ToSingle(scalar,4);
            if (!(Math.Abs(x)<10000 && Math.Abs(y)<10000)) throw new EndOfStreamException();
            return new PointF(x,y);
        }
        PointF Model(long at) { return Pair(P(at+0x10)+0xa8); }

        internal static string Clean(byte[] raw)
        {
            return Clean(raw,raw.Length);
        }
        static string Clean(byte[] raw,int length)
        {
            int k=0;
            for (int i=0;i<length;i++)
            {
                if (raw[i]=='<' && i+5<length && raw[i+1]=='c' && raw[i+5]=='>')
                { i+=5; continue; }
                if (raw[i]=='<' && i+3<length && raw[i+1]=='/' && raw[i+2]=='c' && raw[i+3]=='>')
                { i+=3; continue; }
                if (raw[i]>=32) raw[k++]=raw[i];
            }
            try { return utf8.GetString(raw,0,k).Trim(); }
            catch (DecoderFallbackException) { return Encoding.GetEncoding(1251).GetString(raw,0,k).Trim(); }
        }
        // One reader per client, used synchronously on the UI thread. Always
        // decode just the bytes read this time, including after a shorter name.
        readonly byte[] textBytes=new byte[1024],portraitBytes=new byte[16];
        string PortraitKey(long member)
        {
            Read(member+0x349,portraitBytes,portraitBytes.Length);
            return Portraits.Reference(portraitBytes);
        }
        string Text(long str)
        {
            uint len=U(str+8);
            if (len==0 || len>textBytes.Length) return "";
            long data=P(str);
            Read(data,textBytes,(int)len);
            string value=Clean(textBytes,(int)len);
            return P(str)==data && U(str+8)==len ? value : "";
        }

        // Check the last index against the live ID before using it. Never
        // cache the name itself: it may change after a server or area switch.
        readonly Dictionary<uint,int> areaSlots=new Dictionary<uint,int>();
        string AreaName(long module,uint id)
        {
            long keys=P(module+0x2c0), values=P(module+0x2d0);
            uint count=U(module+0x2c8);
            if (keys==0 || values==0 || count==0 || count>65536 || count!=U(module+0x2d8)) return "";
            int i;
            if (!areaSlots.TryGetValue(id,out i) || i>=count || U(keys+4*i)!=id)
            {
                byte[] ids=Bytes(keys,(int)count*4);
                for(i=0;i<count;i++) if (BitConverter.ToUInt32(ids,4*i)==id) break;
                if (i==count) return "";
                if (areaSlots.Count>=64) areaSlots.Clear();
                areaSlots[id]=i;
            }
            string value=Text(values+16*i);
            return P(module+0x2c0)==keys && P(module+0x2d0)==values && U(keys+4*i)==id ? value : "";
        }

        // Remember only the slot, never a player address. Check the ID in the
        // current roster before using a slot, and rescan at most once per frame.
        readonly Dictionary<uint,int> rosterSlots=new Dictionary<uint,int>();
        long RosterPlayer(long roster,uint count,uint id,ref bool scanned)
        {
            if (roster==0 || count==0) return 0;
            int slot;
            if (rosterSlots.TryGetValue(id,out slot) && slot<count)
            {
                long candidate=P(roster+8*slot);
                if (candidate!=0 && U(candidate+0x34)==id) return candidate;
            }
            if (scanned) return 0;
            scanned=true;
            rosterSlots.Clear();
            long match=0;
            for(int i=0;i<count;i++)
            {
                long player=P(roster+8*i);
                if (player==0) continue;
                uint current=U(player+0x34);
                rosterSlots[current]=i;
                if (current==id) match=player;
            }
            return match;
        }

        Rectangle ReadPanel(long gui,int slot,long type,Size viewport,float scale,int height,int width=360)
        {
            try
            {
                long panel=P(gui+slot);
                if (panel==0 || P(panel)!=image+type || U(panel+0xb0)!=1) return Rectangle.Empty;
                var root=Model(panel);
                float units=height;
                if (slot==0x78 && P(panel+0x628)==image+0xe4df48 && P(panel+0x638)!=0)
                    units=Layout.SheetHeight(root,Model(panel+0x628));
                var bounds=Layout.PanelBounds(viewport,root,scale,units,width);
                if (bounds.Width<=0 || bounds.Height<=0 || P(gui+slot)!=panel || U(panel+0xb0)!=1)
                    return Rectangle.Empty;
                if (!OpenPanels.Contains(bounds)) OpenPanels.Add(bounds);
                return bounds;
            }
            // Some panels are destroyed when closed. Retry on the next HUD frame.
            catch (EndOfStreamException) { return Rectangle.Empty; }
        }

        public List<Caption> Frame(Size viewport,bool names,bool locations,List<WorldMember> world=null,
            bool watchPanels=false,List<Caption> result=null)
        {
            if (result==null) result=new List<Caption>();
            else result.Clear();
            if (world!=null) { world.Clear(); watchPanels=true; }
            MiniMap=PlayerList=Rectangle.Empty;
            OpenPanels.Clear();
            MapShown=false; Members=0; Here=0;
            long app=P(P(P(image+0x12df970))+8);
            if (P(app+0x448)!=0) return result;
            long module=P(app+0x30),gui=P(app+0x90),roster=P(app+0x38);
            uint owner=U(app+0x48),count=U(app+0x40);
            if (module==0 || gui==0 || count>256 || owner==Invalid || U(gui+0x374)!=0)
                return result;
            long area=P(module+0xf8),bar=P(gui+0x58),map=P(gui+0xb8);
            if (area==0) return result;
            uint here=U(area+0x118);
            Here=here;
            if (here==Invalid) return result;
            float s=F(image+0x13016a4);
            if (!(s>=.4 && s<=6)) return result;
            Scale=s;
            // Follow actual visible panels (hotkeys, mouse, drag or resize).
            // NWN can replace one panel with another in the same HUD frame.
            if (watchPanels)
            {
                // CGuiInGameChatDialog includes the speaker and the response list.
                // Reserve a little extra space for the frame and long replies.
                ReadPanel(gui,0x70,0xe55680,viewport,s,360,480);
                PlayerList=ReadPanel(gui,0x88,0xe576d8,viewport,s,460);
                ReadPanel(gui,0x78,0xe57cc0,viewport,s,480); // character sheet
                ReadPanel(gui,0x48,0xe50d10,viewport,s,480); // inventory
                ReadPanel(gui,0x50,0xe50d10,viewport,s,480); // second inventory pane
            }
            bool scanned=false;
            bool divided=false;
            // The local area is available even when solo or when both HUD labels are disabled.
            if (world!=null)
            {
                string ownArea=AreaName(module,here);
                divided=String.Equals(ownArea,Atlas.LairName,StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(ownArea,"Giants Lair 1",StringComparison.OrdinalIgnoreCase);
                var side=divided?LocalLairSide(app,area,owner):LairSide.Unknown;
                long self=RosterPlayer(roster,count,owner,ref scanned);
                string character=self!=0 ? Text(self+0x40) : "";
                if (P(app+0x30)!=module || P(module+0xf8)!=area || U(area+0x118)!=here ||
                    U(app+0x48)!=owner || P(app+0x38)!=roster || (self!=0 && U(self+0x34)!=owner)) return result;
                world.Add(new WorldMember(character,ownArea,null,side));
            }
            bool panelVisible=(names || watchPanels) && map!=0 && P(map)==image+0xe59210 && U(map+0xb0)==1;
            MapShown=names && panelVisible && U(map+0x510)==here;
            Size tiles=Size.Empty;
            PointF center=PointF.Empty;
            int pixels=0;
            Rectangle mapClip=Rectangle.Empty;
            if (panelVisible)
            {
                var root=Model(map);
                int cols=(int)U(map+0x9c0),rows=(int)U(map+0x9c4);
                if (cols<1 || rows<1 || cols>512 || rows>512) MapShown=false;
                else
                {
                    float x=root.X*100,y=viewport.Height-root.Y*100;
                    if (watchPanels)
                        MiniMap=Rectangle.Intersect(new Rectangle(Point.Empty,viewport),
                            Rectangle.Ceiling(new RectangleF(x,y,(cols*16+32)*s,(rows*16+88+28)*s)));
                    if (MapShown)
                    {
                        tiles=new Size((int)U(map+0x4e0),(int)U(map+0x4e4));
                        pixels=(int)U(map+0x514);
                        if (pixels<1 || pixels>256 || tiles.Width<1 || tiles.Width>256 || tiles.Height<1 ||
                            tiles.Height>256) MapShown=false;
                        else
                        {
                            center=Layout.MapCenter(root,Model(map+0x100),viewport,s);
                            mapClip=Rectangle.Intersect(new Rectangle(Point.Empty,viewport),
                                Rectangle.Round(new RectangleF(x+13*s,y+88*s,cols*16*s,rows*16*s)));
                        }
                    }
                }
            }
            if (count<2 || roster==0 || bar==0 || P(bar)!=image+0xe4f828) return result;
            uint n=U(bar+0x1198);
            long list=P(bar+0x1190);
            if (list==0 || n==0 || n>256 || n>U(bar+0x119c)) return result;
            bool showPortraits=locations && U(bar+0xb0)==1;
            var barPos=showPortraits ? Model(bar) : PointF.Empty;
            if (!showPortraits && !MapShown && world==null) return result;
            for (int i=0;i<n;i++)
            {
                long m=P(list+8*i);
                if (m==0 || P(m)!=image+0xe4f720) continue;
                uint id=U(m+0x328),where=U(m+0x35c);
                if (id==owner || id==Invalid || where==Invalid) continue;
                long player=RosterPlayer(roster,count,id,ref scanned);
                if (player==0) continue;
                Members++;
                string memberName=null,otherArea=null;
                if (world!=null)
                {
                    memberName=Text(player+0x40);
                    otherArea=where==here ? world[0].Area : AreaName(module,where);
                    // This is the portrait currently shown on this party row.
                    // A remote creature does not have to be loaded in our scene.
                    string key=P(m+0x88)==image+0xe4f618 ? PortraitKey(m) : "";
                    var portrait=portraits.Get(key);
                    if (U(m+0x328)!=id || U(m+0x35c)!=where || U(player+0x34)!=id ||
                        (key!="" && PortraitKey(m)!=key)) continue;
                    var side=LairSide.Unknown;
                    if (divided && where==here)
                    {
                        long pin=P(m+0x370);
                        if (pin!=0 && P(pin+0xf0)==m && U(pin+0xe8)!=0 && U(pin+0x108)==here)
                            side=ExitMark.SideAt(Pair(pin+0xf8));
                    }
                    if (memberName.Length!=0) world.Add(new WorldMember(memberName,otherArea,portrait,side));
                }
                if (where==here ? !MapShown : !showPortraits) continue;
                var item=new Caption();
                if (where==here)
                {
                    long pin=P(m+0x370);
                    if (pin==0 || P(pin+0xf0)!=m || U(pin+0xe8)==0 || U(pin+0x108)!=here) continue;
                    item.Anchor=Layout.Marker(center,tiles,Pair(pin+0xf8),pixels,s);
                    if (!mapClip.Contains(item.Anchor)) continue;
                    item.Text=memberName ?? Text(player+0x40);
                    item.Bounds=mapClip;
                    item.OnMap=true;
                }
                else
                {
                    var portrait=Model(m+0x88);
                    if (Math.Abs(portrait.X-barPos.X)>.5 || portrait.Y>barPos.Y) continue;
                    item.Anchor=Layout.Portrait(viewport,barPos,portrait,s);
                    item.Bounds=new Rectangle(Point.Empty,viewport);
                    if (!item.Bounds.Contains(item.Anchor)) continue;
                    item.Text=otherArea ?? AreaName(module,where);
                }
                if (item.Text.Length>0 && U(m+0x328)==id && U(m+0x35c)==where && U(player+0x34)==id)
                    result.Add(item);
            }
            if (P(app+0x448)!=0 || P(app+0x30)!=module || P(module+0xf8)!=area || P(gui+0x58)!=bar ||
                P(bar+0x1190)!=list || U(bar+0x1198)!=n || U(app+0x48)!=owner ||
                U(area+0x118)!=here || P(app+0x38)!=roster || U(app+0x40)!=count ||
                (MapShown && (P(gui+0xb8)!=map || U(map+0xb0)!=1)))
            {
                result.Clear();
                if (world!=null) world.Clear();
            }
            return result;
        }
    }
}

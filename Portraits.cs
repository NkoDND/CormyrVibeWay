using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace NwnParty
{
    // One library per active NWN client. The party HUD supplies the resource
    // reference, including for remote players. No screenshots or other clients.
    internal sealed class Portraits : IDisposable
    {
        const int Limit=4*1024*1024;
        readonly string data;
        readonly int pid;
        string[] folders;
        readonly Dictionary<string,Bitmap> cache=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);

        sealed class Record
        {
            internal string Archive;
            internal int Index;
        }
        // Only the installed KEY index is shared. Overrides and images belong
        // to the current profile, even when two windows use the same install.
        static string indexed;
        static Dictionary<string,Record> stock;

        internal Portraits(string exe,int gamePid)
        {
            data=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe),@"..\..\data"));
            pid=gamePid;
        }

        static string Profile(int gamePid)
        {
            try
            {
                if (gamePid>0)
                using(var query=new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE Name='nwmain.exe' AND ProcessId="+gamePid))
                using(var rows=query.Get())
                foreach(ManagementObject row in rows)
                using(row)
                {
                    var path=Regex.Match(row["CommandLine"] as string ?? "",
                        @"(?:^|\s)-userdirectory\s+(?:""([^""]+)""|(\S+))",RegexOptions.IgnoreCase);
                    if (!path.Success) break;
                    string root=path.Groups[1].Value+path.Groups[2].Value;
                    if (Regex.IsMatch(root,@"^[A-Za-z]:[\\/]")) return Path.GetFullPath(root);
                }
            }
            catch(ManagementException) { }
            catch(COMException) { }
            catch(UnauthorizedAccessException) { }
            catch(ArgumentException) { }
            catch(IOException) { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Neverwinter Nights");
        }

        static string Ascii(byte[] b,int at,int length)
        {
            int end=Array.IndexOf(b,(byte)0,at,length);
            return Encoding.ASCII.GetString(b,at,end<0?length:end-at);
        }

        internal static string Reference(byte[] bytes)
        {
            if (bytes==null || bytes.Length!=16) return "";
            string key=Ascii(bytes,0,16);
            return Regex.IsMatch(key,@"\A[a-zA-Z0-9_-]{1,15}\z") ? key.ToLowerInvariant() : "";
        }

        static int Int(byte[] b,int at) { return BitConverter.ToInt32(b,at); }

        // NWN:EE KEY V1. Only index TGA resources, and restrict file access
        // to BIF archives directly in this installation's data directory.
        void Index(string file)
        {
            var info=new FileInfo(Path.Combine(data,file));
            if (!info.Exists || info.Length<24 || info.Length>32*1024*1024) return;
            var bytes=File.ReadAllBytes(info.FullName);
            if (bytes.Length<24 || Ascii(bytes,0,8)!="KEY V1  ") return;
            int n=Int(bytes,8),count=Int(bytes,12),directory=Int(bytes,16),table=Int(bytes,20);
            if (n<0 || n>4096 || count<0 || directory<0 || table<0 ||
                directory+12L*n>bytes.Length || table+22L*count>bytes.Length) return;
            var files=new string[n];
            for(int i=0;i<n;i++)
            {
                int row=directory+i*12,pos=Int(bytes,row+4),length=BitConverter.ToUInt16(bytes,row+8);
                if (pos<0 || pos>bytes.Length-length || length>260) continue;
                string path=Ascii(bytes,pos,length).Replace('/','\\');
                if (Regex.IsMatch(path,@"\Adata\\[a-zA-Z0-9_-]+\.bif\z",RegexOptions.IgnoreCase))
                    files[i]=Path.Combine(data,Path.GetFileName(path));
            }
            for(int i=0;i<count;i++)
            {
                int row=table+22*i;
                if (BitConverter.ToUInt16(bytes,row+16)!=3) continue;
                uint rid=BitConverter.ToUInt32(bytes,row+18);
                int fileIndex=(int)(rid>>20);
                if (fileIndex>=n || files[fileIndex]==null) continue;
                string key=Ascii(bytes,row,16);
                stock[key]=new Record{Archive=files[fileIndex],Index=(int)(rid&0xfffff)};
            }
        }

        byte[] ReadStock(string key)
        {
            if (stock==null || indexed!=data)
            {
                stock=new Dictionary<string,Record>(StringComparer.OrdinalIgnoreCase);
                Index("nwn_base.key");
                Index("nwn_retail.key");
                indexed=data;
            }
            Record item;
            if (!stock.TryGetValue(key,out item)) return null;
            using(var f=new FileStream(item.Archive,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var r=new BinaryReader(f))
            {
                if (f.Length<20 || Ascii(r.ReadBytes(8),0,8)!="BIFFV1  " ||
                    r.ReadUInt32()<=item.Index || r.ReadUInt32()!=0) return null;
                long row=r.ReadUInt32()+item.Index*16L;
                if (row+16>f.Length) return null;
                f.Position=row+4;
                long start=r.ReadUInt32(),length=r.ReadUInt32();
                if (r.ReadUInt32()!=3 || length<18 || length>Limit || start+length>f.Length) return null;
                f.Position=start;
                return r.ReadBytes((int)length);
            }
        }

        // True-colour TGA, uncompressed or RLE. The lower part of standard
        // 32x64 / 64x128 portrait textures is unused (50 / 100 visible rows).
        internal static Bitmap Decode(byte[] b)
        {
            if (b==null || b.Length<18 || b[1]!=0 || (b[2]!=2 && b[2]!=10) ||
                (b[16]!=24 && b[16]!=32) || (b[17]&192)!=0) return null;
            int w=BitConverter.ToUInt16(b,12),h=BitConverter.ToUInt16(b,14);
            if (w<8 || w>512 || h<8 || h>1024) return null;
            int bytes=b[16]/8,at=18+b[0],written=0;
            int used=h==w*2 ? w*25/16 : h;
            var pixels=new int[w*used];
            while(written<w*h)
            {
                if (at>=b.Length) return null;
                int packet=b[2]==10?b[at++]:0;
                bool repeat=(packet&128)!=0;
                int count=(packet&127)+1;
                if (written+count>w*h || at+bytes*(repeat?1:count)>b.Length) return null;
                for(int i=0;i<count;i++,written++)
                {
                    int x=written%w,y=written/w;
                    if ((b[17]&32)==0) y=h-1-y;
                    if ((b[17]&16)!=0) x=w-1-x;
                    if (y<used) pixels[y*w+x]=unchecked((int)0xff000000)|(b[at+2]<<16)|(b[at+1]<<8)|b[at];
                    if (!repeat || i==count-1) at+=bytes;
                }
            }
            var bmp=new Bitmap(w,used,PixelFormat.Format32bppArgb);
            var bits=bmp.LockBits(new Rectangle(0,0,w,used),ImageLockMode.WriteOnly,bmp.PixelFormat);
            try { Marshal.Copy(pixels,0,bits.Scan0,pixels.Length); }
            finally { bmp.UnlockBits(bits); }
            return bmp;
        }

        Bitmap Find(string key)
        {
            if (folders==null)
            {
                string root=Profile(pid);
                folders=new[]{Path.Combine(root,"override"),Path.Combine(root,"portraits"),
                    Path.Combine(data,@"..\ovr"),Path.Combine(data,"prt")};
            }
            foreach(string folder in folders)
            foreach(char size in "smtlh")
            {
                var info=new FileInfo(Path.Combine(folder,key+size+".tga"));
                if (!info.Exists || info.Length<18 || info.Length>Limit) continue;
                var bmp=Decode(File.ReadAllBytes(info.FullName));
                if (bmp!=null) return bmp;
            }
            foreach(char size in "mstlh")
            {
                var bmp=Decode(ReadStock(key+size));
                if (bmp!=null) return bmp;
            }
            return null;
        }

        internal Bitmap Get(string key)
        {
            if (string.IsNullOrEmpty(key) || !Regex.IsMatch(key,@"\A[a-zA-Z0-9_-]{1,15}\z")) return null;
            Bitmap value;
            if (cache.TryGetValue(key,out value)) return value;
            try { value=Find(key); }
            catch(IOException) { value=null; }
            catch(UnauthorizedAccessException) { value=null; }
            catch(ArgumentException) { value=null; }
            catch(System.Security.SecurityException) { value=null; }
            cache[key]=value;
            return value;
        }

        public void Dispose()
        {
            foreach(var bmp in cache.Values) if (bmp!=null) bmp.Dispose();
            cache.Clear();
        }
    }
}

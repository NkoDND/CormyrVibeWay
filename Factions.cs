using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace NwnParty
{
    internal enum Faction { None, Empire, IronThrone, Underdark, DragonCult }

    internal static class Factions
    {
        internal static readonly string[] Names={"","Empire","Iron Throne","Underdark","Dragon Cult"};
        static readonly string[] Cities={"","Arabel","New Reno","Kulg","Dragon Keep"};
        internal static string Name(Faction value) { return value==Faction.None?Ui.T("Не выбрана","None"):Names[(int)value]; }
        internal static string City(Faction value) { return Cities[(int)value]; }
        internal static string Option(Faction value)
        {
            return value==Faction.None?Ui.T("Без городских порталов","No faction portals"):Name(value)+"  ·  "+City(value);
        }
        internal static Faction Parse(string name)
        {
            int i=Array.IndexOf(Names,name);
            return i>0?(Faction)i:Faction.None;
        }
    }

    // Keep local choices out of the distributable archive. Never infer membership from location.
    internal sealed class FactionSettings
    {
        readonly Dictionary<string,Faction> saved=new Dictionary<string,Faction>(StringComparer.OrdinalIgnoreCase);
        readonly string file;
        internal FactionSettings(string path)
        {
            file=path;
            try
            {
                if (!File.Exists(file)) return;
                foreach(string line in File.ReadAllLines(file))
                {
                    string[] pair=line.Split('\t');
                    if (pair.Length==2 && pair[0].Length!=0) saved[pair[0]]=Factions.Parse(pair[1]);
                }
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
        }
        internal Faction Get(string character)
        {
            Faction stored;
            return !String.IsNullOrEmpty(character) && saved.TryGetValue(character,out stored)?stored:Faction.None;
        }
        internal bool Save(string character,Faction value)
        {
            if (String.IsNullOrWhiteSpace(character) || character.IndexOfAny(new[]{'\r','\n','\t'})>=0) return false;
            if (value==Faction.None) saved.Remove(character);
            else saved[character]=value;
            try
            {
                var lines=new List<string>();
                foreach(var pair in saved) lines.Add(pair.Key+"\t"+Factions.Name(pair.Value));
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(file,lines);
                return true;
            }
            catch(IOException) {return false;}
            catch(UnauthorizedAccessException) {return false;}
        }
    }

    internal sealed partial class AtlasView
    {
        internal static readonly Rectangle FactionButton=new Rectangle(349,49,190,31);
        const int FactionTop=85,FactionRow=31;
        internal Faction MyFaction {get; private set;}
        internal bool ChoosingFaction;
        int hoverFaction=-1;

        internal void SetFaction(Faction value)
        {
            CloseFactions();
            if (MyFaction==value) return;
            MyFaction=value;
            SetLayers(Layers);
            if (Goal!=null) Recalculate();
        }
        internal void CloseFactions()
        {
            ChoosingFaction=false; hoverFaction=-1;
            ClearHover();
        }
        static int FactionAt(Point p)
        {
            if (p.X<268 || p.X>=539 || p.Y<FactionTop) return -1;
            int index=(p.Y-FactionTop)/FactionRow;
            return index<Factions.Names.Length ? index : -1;
        }
        internal bool HoverFaction(Point p)
        {
            int i=FactionAt(HeaderPoint(p));
            if (i==hoverFaction) return false;
            hoverFaction=i;
            return true;
        }
        internal bool ClickFaction(Point p,Action<Faction> onSelect)
        {
            p=HeaderPoint(p);
            if (!ChoosingFaction)
            {
                if (!FactionButton.Contains(p)) return false;
                ClearHover();
                ChoosingFaction=true;
            }
            else
            {
                int i=FactionAt(p);
                CloseFactions();
                if (i>=0) onSelect((Faction)i);
            }
            return true;
        }
        static Rectangle FactionPanel {get {return new Rectangle(267,FactionTop-2,272,Factions.Names.Length*FactionRow+4);}}
        static Rectangle FactionHighlight(int row)
        {
            return new Rectangle(272,FactionTop+row*FactionRow+2,262,FactionRow-4);
        }
        void DrawFactions(Graphics g)
        {
            var r=FactionButton;
            Panel(g,r,C(0x142232),ChoosingFaction?Mint:C(0x354b61),6,1);
            Label(g,Ui.T("Фракция","Faction"),new Rectangle(r.X+8,r.Y,63,r.Height),11,Muted);
            string value=MyFaction==Faction.None?Ui.T("Выбрать","Choose"):Factions.Name(MyFaction);
            Label(g,value,new Rectangle(r.X+67,r.Y,98,r.Height),12.5f,Mint,true);
            Label(g,ChoosingFaction?"▲":"▼",new Rectangle(r.Right-21,r.Y,16,r.Height),10,Muted);
            if (!ChoosingFaction) return;
            Panel(g,FactionPanel,C(0x101d2c),Line,6,1);
            for(int i=0;i<Factions.Names.Length;i++)
            {
                int y=FactionTop+i*FactionRow;
                bool active=(int)MyFaction==i;
                if (hoverFaction==i || active)
                    using(var fill=new SolidBrush(hoverFaction==i?C(0x294457):C(0x163c3b)))
                        g.FillRectangle(fill,FactionHighlight(i));
                if (active) Label(g,"✓",new Rectangle(277,y,20,FactionRow),14,Mint,true);
                Label(g,Factions.Option((Faction)i),new Rectangle(299,y,234,FactionRow),13,active?Mint:Text,active);
            }
        }
    }
}

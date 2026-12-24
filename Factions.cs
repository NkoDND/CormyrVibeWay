using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using Mark=NwnParty.AtlasStyle.Mark;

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
        void DrawFactionButton(Graphics g)
        {
            var r=FactionButton;
            Panel(g,r,Surface(FactionAction,Ink),ChoosingFaction || hoverButton==FactionAction?Brass:Line,3,1);
            AtlasStyle.Icon(g,Mark.Shield,r.X+16,64,15,Ivory);
            if (MyFaction==Faction.None)
                Label(g,Ui.T("Выбрать фракцию","Choose faction"),new Rectangle(r.X+30,r.Y,139,r.Height),12.5f,Text);
            else
            {
                Label(g,Ui.T("Фракция","Faction"),new Rectangle(r.X+28,r.Y,57,r.Height),11,Muted);
                Label(g,Factions.Name(MyFaction),new Rectangle(r.X+85,r.Y,85,r.Height),12.5f,Ivory,true);
            }
            AtlasStyle.Icon(g,ChoosingFaction?Mark.Up:Mark.Down,r.Right-15,64,12,Muted);
        }
        void DrawFactions(Graphics g)
        {
            Panel(g,FactionPanel,Paper,Brass,3,1);
            for(int i=0;i<Factions.Names.Length;i++)
            {
                int y=FactionTop+i*FactionRow;
                bool active=(int)MyFaction==i;
                if (hoverFaction==i || active)
                    using(var fill=new SolidBrush(hoverFaction==i?AtlasStyle.Hover:AtlasStyle.Verdigris))
                        g.FillRectangle(fill,FactionHighlight(i));
                if (active) AtlasStyle.Icon(g,Mark.Check,286,y+15,14,Mint);
                if (i==0) Label(g,Factions.Option(Faction.None),new Rectangle(300,y,230,FactionRow),12.5f,active?Mint:Muted,active);
                else
                {
                    Label(g,Factions.Name((Faction)i),new Rectangle(300,y,118,FactionRow),13,active?Mint:Text,true);
                    Label(g,Factions.City((Faction)i),new Rectangle(414,y,110,FactionRow),12.5f,Muted,false,StringAlignment.Far);
                }
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NwnParty
{
    internal enum LairSide { Unknown, West, East }

    internal sealed class WorldMember
    {
        public readonly string Name,Area;
        public readonly Bitmap Portrait;
        public readonly LairSide Side;
        public WorldMember(string name,string area,Bitmap portrait=null) : this(name,area,portrait,LairSide.Unknown) { }
        public WorldMember(string name,string area,Bitmap portrait,LairSide side)
        {
            Name=name; Area=area; Portrait=portrait; Side=side;
        }
    }

    internal sealed class Site
    {
        public readonly RectangleF Rect;
        public readonly string Name,Kind;
        public string DisplayName {get; private set;}
        public string Short {get; private set;}
        public readonly string Alias;
        public readonly string Detail;
        public readonly string[] PortalOwners;
        public readonly Layer Layer;
        public readonly Faction Owner;
        public readonly bool Landmark;
        public readonly Site Whole;
        public readonly LairSide Side;
        public readonly List<Step> Links=new List<Step>();
        public Site Hub;
        internal Travel HubTravel;
        public bool IsHub {get {return Kind=="hub";}}
        public PointF Center { get { return new PointF(Rect.X+Rect.Width/2,Rect.Y+Rect.Height/2); } }
        // A server name alone identifies the whole map, not a walkable side.
        // Stable English keys keep party markers independent of the UI language.
        internal Site(Site whole,LairSide side,RectangleF rect)
            : this(rect,whole.Kind,whole.Short+" - "+side+" (20-22)",whole.Name)
        {
            Whole=whole; Side=side;
            RefreshSideLabel();
        }
        internal void RefreshSideLabel()
        {
            string label=Side==LairSide.West?Ui.T("Запад","West"):Ui.T("Восток","East");
            DisplayName=Whole.DisplayName+" · "+label;
            Short="Lair 1 "+label;
        }
        public Site(RectangleF rect,string kind,string name,string alias=null,Faction owner=Faction.None,
            string detail="-",string portalOwners="-",string hub="-")
        {
            Rect=rect; Kind=kind; Name=name; Alias=alias ?? name; Owner=owner;
            Detail=detail=="-"?"":detail;
            PortalOwners=portalOwners=="-"?new string[0]:portalOwners.Split(',');
            Layer=MapLegend.Classify(kind,name,hub,PortalOwners.Length>0);
            DisplayName=name.Replace("*_BossArea ","");
            string clean=Regex.Replace(DisplayName,@"\s*\([\d-]+\)$","");
            Landmark=Regex.IsMatch(clean,@"^(Arabel - City Core|Kulg - City Core|New Reno - City Core|Dragon Keep - City Core|Suzail|Eveningstar|Tyrluk|Dhedluk|Waymoot|Espar|High Horn|Smalleville|Plungepool - Rim|Steelfields)$");
            Short=clean.Replace(" - City Core","").Replace("Plungepool - Rim - ","")
                .Replace("King's Forest - Forest's Depths - ","").Replace("King's Forest - ","")
                .Replace("The Storm Horns - ","").Replace("Eastern Strom Horns - ","")
                .Replace("Fortress of Doom - Ancient Tomb - ","").Replace("Way of the Dragon - ","")
                .Replace("Western Forest - ","").Replace("Ancient King's Forest - ","")
                .Replace("Plungepool - ","");
        }
    }

    internal enum Move { Start, Walk, Enter, Exit, Portal }
    internal enum CityPassage { None, CastleToCore, CoreToApproach, CastleToApproach }

    internal sealed class Step
    {
        public readonly Site Place;
        public readonly Move Via;
        public readonly PointF[] Line;
        public readonly int Stargate;
        internal readonly PotionKind Potion;
        internal readonly string Ally;
        internal bool Instant {get {return Stargate!=0 || Potion!=PotionKind.None;}}
        internal string Instruction
        {
            get
            {
                if (Stargate!=0) return "J → Stargate "+Stargate;
                if (Potion==PotionKind.Leader)
                    return Ui.T("Корона → ","Crown → ")+Ally+"  ·  Leader Teleportation Potion";
                if (Potion==PotionKind.City) return Ui.T("Бутылка → ","Potion → ")+Place.DisplayName;
                if (Potion==PotionKind.Temple) return Ui.T("Эликсир → ","Elixir → ")+Place.DisplayName;
                return null;
            }
        }
        internal CityPassage Passage;
        internal LairSide LairDoor;
        public Step(Site place,Move via,PointF[] line=null,int stargate=0)
        {
            Place=place; Via=via; Line=line; Stargate=stargate;
        }
        internal Step(Site place,PotionKind potion,string ally=null) : this(place,Move.Portal)
        {
            Potion=potion; Ally=ally;
        }
    }

    internal sealed partial class Atlas
    {
        public readonly List<Site> Sites=new List<Site>();
        public readonly List<Site> Hubs=new List<Site>();
        public readonly List<PointF[]> Roads=new List<PointF[]>();
        readonly List<Step> stargates=new List<Step>();
        readonly Dictionary<string,Site> index=new Dictionary<string,Site>(StringComparer.OrdinalIgnoreCase);
        public readonly RectangleF Bounds;
        internal readonly Site Lair,LairWest,LairEast,LairUpper;
        internal const string LairName="Giants Lair 1 (20-22)";
        static readonly Regex ignored=new Regex(@"\s*\(\d+(?:\s*-\s*\d+)?\)\s*$|[^\p{L}\p{Nd}]+",RegexOptions.Compiled);
        static string Key(string text) { return ignored.Replace(text.Trim(),""); }

        void Add(string name,Site site)
        {
            string key=Key(name);
            Site previous;
            if (index.TryGetValue(key,out previous) && previous!=site)
                throw new InvalidDataException(Ui.T("Неоднозначная локация ","Ambiguous area ")+name);
            index[key]=site;
        }

        public Site Find(string name)
        {
            Site site;
            return !String.IsNullOrEmpty(name) && index.TryGetValue(Key(name),out site) ? site : null;
        }

        internal Site Locate(WorldMember person)
        {
            var site=Find(person.Area);
            if (site!=Lair) return site;
            return person.Side==LairSide.West?LairWest:person.Side==LairSide.East?LairEast:Lair;
        }

        void Road(Site a,Site b,PointF[] points)
        {
            // The source diagram has TWO parallel lines between levels. Resolve
            // their endpoints before collapsing duplicate edges in the graph.
            if (a==Lair) a=LairEndpoint(points,0);
            if (b==Lair) b=LairEndpoint(points,points.Length-1);
            var door=a==LairUpper?b.Side:b==LairUpper?a.Side:LairSide.Unknown;
            Roads.Add(points);
            if (a.Links.Exists(t=>t.Place==b)) return;
            a.Links.Add(new Step(b,Move.Walk,points){LairDoor=door});
            var back=(PointF[])points.Clone();
            Array.Reverse(back);
            b.Links.Add(new Step(a,Move.Walk,back){LairDoor=door});
        }

        Site LairEndpoint(PointF[] points,int index)
        {
            var p=points[index];
            var side=p.X<Lair.Center.X?LairWest:LairEast;
            if (p.X==Lair.Rect.Left) points[index]=new PointF(side.Rect.Left,p.Y);
            if (p.X==Lair.Rect.Right) points[index]=new PointF(side.Rect.Right,p.Y);
            return side;
        }

        void Castle(Faction faction,RectangleF rect,PointF from,PointF to,params PointF[] sideGate)
        {
            string city=Factions.City(faction);
            var site=new Site(rect,"castle",city+" - Castle",null,faction);
            Add(site.Name,site);
            Sites.Add(site);
            var core=Find(city+" - City Core");
            var approach=Find(city+" - Approach");
            Road(core,site,new[]{from,to});
            // Local teleporters are alternatives to walking within these steps.
            // Their landing pins are not entrances in the opposite direction.
            site.Links.Find(s=>s.Place==core).Passage=CityPassage.CastleToCore;
            core.Links.Find(s=>s.Place==approach).Passage=CityPassage.CoreToApproach;
            // The treasury door is one-way. Return through City Core.
            Roads.Add(sideGate);
            site.Links.Add(new Step(approach,Move.Walk,sideGate){Passage=CityPassage.CastleToApproach});
        }

        static Stream OpenMap()
        {
            var assembly=typeof(Atlas).Assembly;
            var packed=assembly.GetManifestResourceStream("Cormyr.tsv.deflate");
            if (packed!=null) return new System.IO.Compression.DeflateStream(packed,System.IO.Compression.CompressionMode.Decompress);
            return assembly.GetManifestResourceStream("Cormyr.tsv");
        }

        public Atlas()
        {
            Options=Travel.Default;
            var portals=new List<KeyValuePair<string,Site>>();
            using (var stream=OpenMap())
            using (var reader=new StreamReader(stream,Encoding.UTF8))
            {
                string line;
                while ((line=reader.ReadLine())!=null)
                {
                    if (line.Length==0 || line[0]=='#') continue;
                    string[] cols=line.Split('\t');
                    if (cols[0]=="N")
                    {
                        var box=new RectangleF(int.Parse(cols[1]),int.Parse(cols[2]),int.Parse(cols[3]),int.Parse(cols[4]));
                        // Leave space between Kulg and Crystal Grot for the separate castle.
                        if (cols[6]=="Kulg - City Core") box=new RectangleF(943,1294,78,49);
                        var site=new Site(box,cols[5],cols[6],cols[7],Faction.None,cols[10],cols[9],cols[8]);
                        Bounds=Sites.Count==0 ? box : RectangleF.Union(Bounds,box);
                        Sites.Add(site);
                        Add(cols[6],site);
                        Add(cols[7],site);
                        if (site.Name=="Giants Lair 2 (20-22)") LairUpper=site;
                        if (site.Name==LairName)
                        {
                            Lair=site;
                            LairWest=new Site(site,LairSide.West,new RectangleF(site.Center.X-46,box.Top,42,box.Height));
                            LairEast=new Site(site,LairSide.East,new RectangleF(site.Center.X+4,box.Top,42,box.Height));
                            Add(LairWest.Name,LairWest);
                            Add(LairEast.Name,LairEast);
                            Add("Giant Lair 1",site);
                        }
                        if (cols[8]!="-")
                        {
                            var hub=Find(cols[8]);
                            if (hub==null)
                            {
                                hub=new Site(RectangleF.Empty,"hub",cols[8]){HubTravel=HubOption(cols[8])};
                                Hubs.Add(hub); Add(hub.Name,hub);
                            }
                            site.Hub=hub;
                            site.Links.Add(new Step(hub,Move.Enter));
                            hub.Links.Add(new Step(site,Move.Exit));
                        }
                        foreach(var faction in site.PortalOwners)
                            portals.Add(new KeyValuePair<string,Site>(faction,site));
                    }
                    else if (cols[0]=="L")
                    {
                        var a=Sites[int.Parse(cols[1])];
                        var b=Sites[int.Parse(cols[2])];
                        var points=new PointF[(cols.Length-3)/2];
                        for(int i=0;i<points.Length;i++) points[i]=new PointF(
                            int.Parse(cols[i*2+3],CultureInfo.InvariantCulture),int.Parse(cols[i*2+4],CultureInfo.InvariantCulture));
                        Road(a,b,points);
                    }
                }
            }
            // Keep the PDF indices intact until all the roads have been read.
            // The unsplit name is still used by NWN, old party marks and J.
            int lairIndex=Sites.IndexOf(Lair);
            Sites[lairIndex]=LairWest;
            Sites.Insert(lairIndex+1,LairEast);
            foreach (var boss in BossInfo.All)
                if (boss.WikiArea!=null) Add(boss.WikiArea,Find(boss.Area));
            // The PDF groups castles with their cities. The client supplies distinct areas.
            Castle(Faction.Empire,new RectangleF(2140,586,85,57),new PointF(2182,559),new PointF(2182,586),
                new PointF(2157,586),new PointF(2157,572),new PointF(2095,572),new PointF(2095,559));
            Castle(Faction.IronThrone,new RectangleF(1932,1621,96,57),new PointF(1906,1649),new PointF(1932,1649),
                new PointF(1950,1621),new PointF(1950,1576),new PointF(1906,1576));
            Castle(Faction.Underdark,new RectangleF(943,1356,78,36),new PointF(982,1343),new PointF(982,1356),
                new PointF(1021,1377),new PointF(1066,1377),new PointF(1066,1367));
            Castle(Faction.DragonCult,new RectangleF(1220,197,82,50),new PointF(1197,222),new PointF(1220,222),
                new PointF(1238,247),new PointF(1238,257),new PointF(1179,257),new PointF(1179,268));
            foreach(var pair in portals)
                Find(Factions.City(Factions.Parse(pair.Key))+" - Castle").Links.Add(new Step(pair.Value,Move.Portal));
            InitPotionRoutes();
        }

        // J can reach each anchor from anywhere. A shortest path can only use
        // one personal jump, as its first step. Keep the static world graph intact.
        internal void SetStargates(Site[] slots)
        {
            stargates.Clear();
            for(int i=0;i<slots.Length && i<GateOptions.Length;i++)
            {
                var destination=slots[i];
                if (destination!=null && !destination.IsHub)
                    stargates.Add(new Step(destination,Move.Portal,null,i+1));
            }
            TravelRevision++;
        }

        // The map and its lists ask about many targets from the same origin.
        // Keep one tree per atlas. A new roster, gate binding or setting that
        // changes the available edges advances TravelRevision.
        struct Visit
        {
            public Site Parent;
            public Step Via;
            public int Distance,Penalty;
        }
        readonly Dictionary<Site,Visit> visits=new Dictionary<Site,Visit>(256);
        readonly Queue<Site> frontier=new Queue<Site>(64);
        Step startStep;
        Dictionary<Site,int> distances;
        Site treeStart,firstLair;
        int treeRevision;
        Faction treeFaction;
        string treeAlly;

        bool CurrentTree(Site start,Faction faction)
        {
            return treeStart==start && treeFaction==faction && treeRevision==TravelRevision;
        }

        internal List<Step> Shortest(Site start,Site target,Faction faction=Faction.None,string preferred=null)
        {
            if (start==null || target==null) return new List<Step>();
            if ((Options&Travel.Leader)==0) preferred=null;
            if (!CurrentTree(start,faction) || treeAlly!=preferred) Explore(start,faction,preferred);
            return Trace(visits,target,firstLair);
        }

        List<Step> Trace(Dictionary<Site,Visit> tree,Site target,Site firstLair)
        {
            // An ally in Giants Lair 1 may have no known side. Either entrance
            // reaches their area, but it must never be used to cross the ravine.
            if (target==Lair) target=firstLair;
            Visit last;
            if (target==null || !tree.TryGetValue(target,out last)) return new List<Step>();
            var path=new List<Step>(last.Distance+1);
            while(true)
            {
                path.Add(last.Via);
                if (last.Parent==null) break;
                last=tree[last.Parent];
            }
            path.Reverse();
            return path;
        }

        // A party preference breaks ties but never changes distances. The list
        // may retain an older snapshot, so do not mutate a published dictionary.
        internal Dictionary<Site,int> Distances(Site start,Faction faction)
        {
            if (start==null) return null;
            if (!CurrentTree(start,faction)) Explore(start,faction,null);
            if (distances==null)
            {
                distances=new Dictionary<Site,int>(visits.Count);
                foreach(var pair in visits) distances.Add(pair.Key,pair.Value.Distance);
            }
            return distances;
        }
        void Explore(Site start,Faction faction,string preferred)
        {
            if (!CurrentTree(start,faction)) distances=null;
            treeStart=null;
            firstLair=BuildTree(visits,start,faction,preferred,Options);
            treeFaction=faction;
            treeRevision=TravelRevision;
            treeAlly=preferred;
            treeStart=start;
        }

        // Alternative routes borrow the BFS queue on the UI thread, but never
        // change the active options, cached distances or parent links.
        Site BuildTree(Dictionary<Site,Visit> tree,Site start,Faction faction,string preferred,Travel options,
            Site goal=null,int maxDistance=Int32.MaxValue)
        {
            Site firstLair=null;
            frontier.Clear();
            tree.Clear();
            var instant=FirstJumps(faction,preferred,options);
            int penalty=Sites.Count+Hubs.Count+1;
            if (startStep==null || startStep.Place!=start) startStep=new Step(start,Move.Start);
            tree.Add(start,new Visit {Via=startStep});
            frontier.Enqueue(start);
            while (frontier.Count>0)
            {
                Site here=frontier.Dequeue();
                if (firstLair==null && (here==Lair || here.Whole==Lair)) firstLair=here;
                // Only shortcut searches have a goal. On dequeue, all parents
                // at the preceding distance have contributed their tie-breaks.
                if (here==goal || (goal==Lair && firstLair!=null)) break;
                Visit current=tree[here];
                if (current.Distance>=maxDistance) continue;
                int cost=current.Distance+1;
                int regular=here.Links.Count;
                int choices=regular+(here==start ? instant.Count : 0);
                for(int i=0;i<choices;i++)
                {
                    var link=i<regular?here.Links[i]:instant[i-regular];
                    if (i<regular && !Allows(here,link,faction,options)) continue;
                    var next=link.Place;
                    // Same distance: save potions first, then J, then ordinary teleports.
                    int count=current.Penalty+(link.Potion!=PotionKind.None?2*penalty:link.Stargate!=0?penalty:
                        link.Via==Move.Portal || link.Via==Move.Enter?1:0);
                    Visit previous;
                    if (!tree.TryGetValue(next,out previous)) frontier.Enqueue(next);
                    else if (previous.Distance<cost || previous.Penalty<=count) continue;
                    tree[next]=new Visit{Parent=here,Via=link,Distance=cost,Penalty=count};
                }
            }
            return firstLair;
        }
    }
}

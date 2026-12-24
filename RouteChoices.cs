using System;
using System.Collections.Generic;
using System.Drawing;

namespace NwnParty
{
    internal sealed class RouteChoice
    {
        internal readonly List<Step> Steps;
        internal readonly Travel Extra;
        bool english;
        string fullTitle,shortTitle;

        internal RouteChoice(List<Step> steps, Travel extra)
        {
            Steps=steps;
            Extra=extra;
        }

        internal string Title(bool compact=false)
        {
            if (Extra==Travel.None) return Ui.T("По настройкам","Your settings");
            if (english!=Ui.English) { english=Ui.English; fullTitle=shortTitle=null; }
            bool brief=compact && ((int)Extra&((int)Extra-1))!=0;
            string cached=brief?shortTitle:fullTitle;
            if (cached!=null) return cached;
            var parts=new List<string>();
            if ((Extra&Travel.Leader)!=0) parts.Add(brief?Ui.T("К лидеру","Leader"):Ui.T("Зелье к лидеру","Leader potion"));
            if ((Extra&Travel.Castle)!=0) parts.Add(brief?Ui.T("В город","City"):Ui.T("Зелье в город","City potion"));
            if ((Extra&Travel.Temples)!=0) parts.Add((brief?"":Ui.T("Эликсир · ","Elixir · "))+(Extra&Travel.Temples));
            if ((Extra&Travel.Stargates)!=0) parts.Add((brief?"J":"Stargate ")+Steps[1].Stargate);
            if ((Extra&Travel.FactionPortal)!=0) parts.Add(brief?Ui.T("Портал","Portal"):Ui.T("Портал фракции","Faction portal"));
            for(int i=0;i<Atlas.Outposts.Length;i++)
                if ((Extra&Atlas.Outposts[i])!=0) parts.Add((brief?"":"Outpost · ")+Factions.Names[i+1]);
            string title=String.Join(" + ",parts);
            if (brief) shortTitle=title; else fullTitle=title;
            return title;
        }
    }

    internal sealed partial class Atlas
    {
        readonly Dictionary<Site,Visit> alternateTree=new Dictionary<Site,Visit>(256);

        Travel Required(Step step)
        {
            if (step.Stargate!=0) return GateOptions[step.Stargate-1];
            switch(step.Potion)
            {
                case PotionKind.City: return Travel.Castle;
                case PotionKind.Leader: return Travel.Leader | step.Place.HubTravel;
                case PotionKind.Temple:
                    for(int i=0;i<templeSteps.Length;i++) if (step==templeSteps[i]) return Temples[i];
                    throw new InvalidOperationException("Unknown temple jump");
            }
            if (step.Via==Move.Portal) return Travel.FactionPortal;
            return step.Via==Move.Enter ? step.Place.HubTravel : Travel.None;
        }

        internal Travel MissingOptions(List<Step> path,int start)
        {
            Travel extra=Travel.None;
            for(int i=start;i<path.Count;i++) extra|=Required(path[i]);
            return extra&~Options;
        }

        RouteChoice Faster(Site from, Site goal, Faction own, string ally, Travel allowed, int limit)
        {
            // The limit counts the start as well. A shortcut must save at least one move.
            Site lair=BuildTree(alternateTree,from,own,ally,allowed,goal,limit-2);
            var path=Trace(alternateTree,goal,lair);
            if (path.Count<2 || path.Count>=limit) return null;
            var extra=MissingOptions(path,1);
            return extra==Travel.None ? null : new RouteChoice(path,extra);
        }

        internal void FindChoices(List<RouteChoice> result, Site from, Site goal, Faction own, string ally, List<Step> normal,Travel selected)
        {
            result.Clear();
            if (goal==null) return;
            result.Add(new RouteChoice(normal,Travel.None));
            if (from==null || from==Lair || Options==Travel.All || normal.Count==1 || normal.Count==2) return;

            int limit=normal.Count==0 ? Int32.MaxValue : normal.Count;
            var best=Faster(from,goal,own,ally,Travel.All,limit);
            if (best==null) return;
            result.Add(best);

            // A useful second choice must work without at least one of the
            // first shortcut's requirements. Test those omissions one at a time.
            RouteChoice second=null;
            for(int flags=(int)best.Extra;flags!=0;flags&=flags-1)
            {
                var skip=(Travel)(flags & -flags);
                var other=Faster(from,goal,own,ally,Travel.All & ~skip,limit);
                if (other==null) continue;
                second=other;
                limit=second.Steps.Count;
            }
            // A new party member may offer a faster jump. Keep the chosen
            // route available until it stops saving steps or becomes invalid.
            if (selected!=Travel.None && best.Extra!=selected && (second==null || second.Extra!=selected))
            {
                var previous=Faster(from,goal,own,ally,Options|selected,normal.Count==0?Int32.MaxValue:normal.Count);
                if (previous!=null && previous.Extra==selected) second=previous;
            }
            if (second!=null) result.Add(second);
        }
    }

    internal sealed partial class AtlasView
    {
        const int ChoiceAction=20, ChoiceHeight=44;
        readonly List<RouteChoice> choices=new List<RouteChoice>(3);
        Travel selectedExtra;
        internal int ChoiceCount {get {return choices.Count;}}
        internal int ChoiceIndex {get; private set;}
        int StepsTop {get {return RouteTop+TitleHeight+(ChoiceCount>1?ChoiceHeight:0);}}
        int StepLimit {get {return ChoiceCount>1?MaxSteps-1:MaxSteps;}}

        internal Rectangle ChoiceBounds(int i)
        {
            int pitch=(Width-14)/ChoiceCount;
            return new Rectangle(9+i*pitch,RouteTop+TitleHeight+1,pitch-5,ChoiceHeight-5);
        }

        int ChoiceAt(Point point)
        {
            if (ChoiceCount<2 || point.Y<RouteTop+TitleHeight || point.Y>=StepsTop) return -1;
            for(int i=0;i<ChoiceCount;i++) if (ChoiceBounds(i).Contains(point)) return i;
            return -1;
        }

        string ChoiceHint()
        {
            int i=hoverButton-ChoiceAction;
            if (i<0 || i>=ChoiceCount) return null;
            if (i==0) return Ui.T("Маршрут по сохранённым настройкам","Route using your saved settings");
            var choice=choices[i];
            string more=choice.Title();
            if ((choice.Extra&Travel.Leader)!=0) more+=" → "+choice.Steps[1].Ally;
            return more+((choice.Extra&(Travel.Leader|Travel.Castle|Travel.Temples))!=0
                ? Ui.T("  ·  Проверь, есть ли зелье","  ·  Check your inventory first")
                : Ui.T("  ·  Только для этой цели","  ·  For this destination only"));
        }

        string RouteCaption()
        {
            if (ChoiceCount<2) return Path.Count==0?Ui.T("Цель","Goal"):
                Path.Count==1?Ui.T("Вы у цели","Arrived"):CountText(Path.Count-1);
            if (ChoiceIndex==0) return Ui.T("Выбери маршрут","Choose a route");
            int saved=choices[0].Steps.Count-Path.Count;
            if (saved<=0) return Ui.T("Только для этой цели","For this destination only");
            return Ui.English?CountText(saved)+" shorter":"На "+CountText(saved)+" короче";
        }

        void DrawChoices(Graphics g)
        {
            int baseline=choices[0].Steps.Count;
            for(int i=0;i<ChoiceCount;i++)
            {
                var choice=choices[i];
                bool selected=i==ChoiceIndex, hot=hoverButton==ChoiceAction+i;
                var box=ChoiceBounds(i);
                Color ink=selected?Mint:hot?Ivory:Text;
                Panel(g,box,Surface(ChoiceAction+i,selected?AtlasStyle.Verdigris:Paper),
                    selected?Mint:hot?Ivory:Line,3,1);
                int n=choice.Steps.Count;
                string distance=n==0?Ui.T("Нет пути","No route"):CountText(n-1);
                if (i>0 && baseline>0) distance+="  (−"+(baseline-n)+")";
                Label(g,choice.Title(box.Width<245),new Rectangle(box.X+4,box.Y+1,box.Width-8,19),12.5f,ink,true,StringAlignment.Center);
                Label(g,distance,new Rectangle(box.X+4,box.Y+19,box.Width-8,18),12,i==0?Muted:Gold,false,StringAlignment.Center);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace NwnParty
{
    // Bit values persist in map.ini. Keep existing routes on for old profiles.
    [Flags]
    internal enum Travel
    {
        None=0, Empire=1, IronThrone=2, Underdark=4, DragonCult=8,
        Rift=16, FactionPortal=32, Leader=128, Castle=256,
        Cyric=512, Helm=1024, Lathander=2048, Lliira=4096, Mask=8192, Silvanus=16384,
        Stargate1=32768, Stargate2=65536, Stargate3=131072,
        Stargates=Stargate1|Stargate2|Stargate3,
        Outpost=Empire|IronThrone|Underdark|DragonCult,
        Default=Outpost|Rift|FactionPortal|Stargates,
        Temples=Cyric|Helm|Lathander|Lliira|Mask|Silvanus,
        All=Default|Leader|Castle|Temples
    }

    internal enum PotionKind { None, Leader, City, Temple }

    internal sealed partial class Atlas
    {
        internal static readonly Travel[] Temples={Travel.Cyric,Travel.Helm,Travel.Lathander,
            Travel.Lliira,Travel.Mask,Travel.Silvanus};
        internal static readonly Travel[] Outposts={Travel.Empire,Travel.IronThrone,
            Travel.Underdark,Travel.DragonCult};
        internal static readonly Travel[] GateOptions={Travel.Stargate1,Travel.Stargate2,Travel.Stargate3};
        internal Travel Options {get; private set;}
        internal int TravelRevision {get; private set;}
        readonly List<Step> allies=new List<Step>();
        readonly Step[] templeSteps=new Step[Temples.Length],castleSteps=new Step[Factions.Names.Length];
        readonly List<Step> jumps=new List<Step>(16);

        void InitPotionRoutes()
        {
            for(int i=0;i<Temples.Length;i++)
                templeSteps[i]=new Step(Find("Temple of "+Temples[i]),PotionKind.Temple);
            for(int i=1;i<castleSteps.Length;i++)
                castleSteps[i]=new Step(Find(Factions.City((Faction)i)+" - Castle"),PotionKind.City);
        }
        static Travel HubOption(string name)
        {
            if (name=="Dimensional Rift") return Travel.Rift;
            for(int i=0;i<Outposts.Length;i++)
                if (name=="Outpost - "+Factions.Names[i+1]) return Outposts[i];
            throw new System.IO.InvalidDataException("Unknown hub "+name);
        }

        internal bool SetOptions(Travel options)
        {
            options|=Travel.Rift;
            if (Options==options) return false;
            Options=options;
            TravelRevision++;
            return true;
        }

        // The player can ask a party member to take the crown. Never infer
        // leadership from roster order, or reuse a party from another client.
        internal void SetAllies(List<WorldMember> people,List<Site> locations)
        {
            allies.Clear();
            for(int i=1;i<people.Count;i++)
            {
                string name=people[i].Name;
                if (locations[i]==null || String.IsNullOrWhiteSpace(name) ||
                    String.Equals(name,people[0].Name,StringComparison.OrdinalIgnoreCase)) continue;
                allies.Add(new Step(locations[i],PotionKind.Leader,name));
            }
            if ((Options&Travel.Leader)!=0) TravelRevision++;
        }

        internal bool CanJump(Faction faction)
        {
            if ((Options&Travel.Temples)!=0 || ((Options&Travel.Castle)!=0 && faction!=Faction.None)) return true;
            foreach(var gate in stargates) if (GateAllowed(gate)) return true;
            if ((Options&Travel.Leader)!=0)
                foreach(var ally in allies) if (AllyAvailable(ally)) return true;
            return false;
        }

        internal bool GateEnabled(int index) {return (Options&GateOptions[index])!=0;}

        bool GateAllowed(Step step)
        {
            // J slots can be empty or share a destination. Always use the actual slot number.
            return GateEnabled(step.Stargate-1);
        }

        bool AllyAvailable(Step step)
        {
            return !step.Place.IsHub || (Options&step.Place.HubTravel)!=0;
        }

        // Like J, all potions are usable from the origin. A shortest route
        // never needs to walk to a different area before using one.
        List<Step> FirstJumps(Faction faction,string preferred)
        {
            if (Options==Travel.Default) return stargates;
            jumps.Clear();
            foreach(var gate in stargates)
                if (GateAllowed(gate)) jumps.Add(gate);
            if ((Options&Travel.Leader)!=0 && preferred!=null)
                foreach(var ally in allies)
                    if (ally.Ally==preferred && AllyAvailable(ally)) jumps.Add(ally);
            if ((Options&Travel.Castle)!=0 && faction!=Faction.None)
                jumps.Add(castleSteps[(int)faction]);
            for(int i=0;i<Temples.Length;i++)
                if ((Options&Temples[i])!=0) jumps.Add(templeSteps[i]);
            if ((Options&Travel.Leader)!=0)
                foreach(var ally in allies)
                    if (ally.Ally!=preferred && AllyAvailable(ally)) jumps.Add(ally);
            return jumps;
        }

        bool Allows(Site from,Step link,Faction faction)
        {
            if (link.Via==Move.Portal)
                return (Options&Travel.FactionPortal)!=0 && faction!=Faction.None && from.Owner==faction;
            // Do not trap a player already inside a disabled hub.
            if (link.Via==Move.Enter)
                return (Options&link.Place.HubTravel)!=0;
            return true;
        }
    }

    internal sealed partial class AtlasView
    {
        internal void SetTravel(Travel value)
        {
            var old=Map.Options;
            if (!Map.SetOptions(value)) return;
            if (((old^Map.Options)&Travel.Stargates)!=0) RefreshGateLabels();
            if (Goal!=null) Recalculate();
        }
    }

    internal sealed class TravelMenu : ToolStripMenuItem
    {
        readonly AtlasView view;
        readonly Action changed;
        readonly Dictionary<Travel,ToolStripMenuItem> rows=new Dictionary<Travel,ToolStripMenuItem>();
        readonly ToolStripMenuItem templeMenu=new ToolStripMenuItem { Name="TempleMenu" };
        readonly ToolStripMenuItem outpostMenu=new ToolStripMenuItem { Name="OutpostMenu" };
        readonly ToolStripMenuItem gateMenu=new ToolStripMenuItem { Name="StargateMenu" };

        static void KeepOpen(ToolStripMenuItem item)
        {
            var popup=(ToolStripDropDownMenu)item.DropDown;
            popup.ShowCheckMargin=true;
            popup.ShowImageMargin=false;
            popup.Closing+=delegate(object sender,ToolStripDropDownClosingEventArgs e) {
                if (e.CloseReason==ToolStripDropDownCloseReason.ItemClicked) e.Cancel=true;
            };
        }

        internal TravelMenu(AtlasView atlas,Action onChange)
        {
            view=atlas;
            changed=onChange;
            KeepOpen(this);
            KeepOpen(templeMenu);
            KeepOpen(outpostMenu);
            KeepOpen(gateMenu);
            AddOption(this,Travel.Leader);
            AddOption(this,Travel.Castle);
            DropDownItems.Add(templeMenu);
            AddOption(templeMenu,Travel.Temples);
            templeMenu.DropDownItems.Add(new ToolStripSeparator());
            foreach(var temple in Atlas.Temples) AddOption(templeMenu,temple).Text="Temple of "+temple;
            DropDownItems.Add(new ToolStripSeparator());
            AddOption(this,Travel.FactionPortal);
            DropDownItems.Add(outpostMenu);
            AddOption(outpostMenu,Travel.Outpost);
            outpostMenu.DropDownItems.Add(new ToolStripSeparator());
            for(int i=0;i<Atlas.Outposts.Length;i++)
                AddOption(outpostMenu,Atlas.Outposts[i]).Text=Factions.Names[i+1];
            DropDownItems.Add(gateMenu);
            AddOption(gateMenu,Travel.Stargates);
            gateMenu.DropDownItems.Add(new ToolStripSeparator());
            foreach(var gate in Atlas.GateOptions) AddOption(gateMenu,gate);
            gateMenu.DropDownOpening+=delegate { RefreshGateNames(); };
            RefreshLanguage();
        }

        void RefreshGateNames()
        {
            var gates=view.Gates;
            for(int i=0;i<Atlas.GateOptions.Length;i++)
            {
                var row=rows[Atlas.GateOptions[i]];
                string destination=gates.Synced==null?Ui.T("Открой J","Open J"):
                    String.IsNullOrEmpty(gates.Names[i])?Ui.T("Пусто","Empty"):
                    gates.Places[i]==null?Ui.T("Вне карты","Off map"):gates.Places[i].DisplayName;
                row.Text="Stargate "+(i+1)+"  ·  "+destination.Replace("&","&&");
                row.ToolTipText=gates.Synced==null?"":
                    (gates.Names[i]??"")+"  ·  "+Ui.T("Данные от ","Updated at ")+gates.Synced;
            }
        }

        ToolStripMenuItem AddOption(ToolStripMenuItem parent,Travel id)
        {
            var row=new ToolStripMenuItem { Name=id.ToString() };
            row.Click+=delegate {
                Travel current=view.Map.Options;
                view.SetTravel((current&id)==id ? current&~id : current|id);
                RefreshChecks();
                changed();
            };
            rows.Add(id,row);
            parent.DropDownItems.Add(row);
            return row;
        }

        internal void RefreshLanguage()
        {
            Text=Ui.T("Построение маршрута","Route settings");
            rows[Travel.Leader].Text=Ui.T("Телепорт к лидеру","Leader Teleportation Potion");
            rows[Travel.Castle].Text=Ui.T("Телепорт в город","City teleport potion");
            rows[Travel.Temples].Text=Ui.T("Все храмы","All temples");
            rows[Travel.Outpost].Text=Ui.T("Все фракции","All factions");
            rows[Travel.Stargates].Text=Ui.T("Все врата","All Stargates");
            RefreshGateNames();
            rows[Travel.FactionPortal].Text=Ui.T("Порталы фракции","Faction portals");
            RefreshChecks();
        }

        void RefreshChecks()
        {
            foreach(var pair in rows)
            {
                Travel selected=view.Map.Options&pair.Key;
                pair.Value.CheckState=selected==Travel.None?CheckState.Unchecked:
                    selected==pair.Key?CheckState.Checked:CheckState.Indeterminate;
            }
            RefreshGroup(templeMenu,Ui.T("Телепорт в храм","Temple teleport potions"),Travel.Temples,Atlas.Temples);
            RefreshGroup(outpostMenu,"Outpost",Travel.Outpost,Atlas.Outposts);
            RefreshGroup(gateMenu,"Stargates",Travel.Stargates,Atlas.GateOptions);
        }

        void RefreshGroup(ToolStripMenuItem menu,string title,Travel group,Travel[] choices)
        {
            int count=0;
            foreach(var id in choices) if (rows[id].Checked) count++;
            menu.Text=title+"  ·  "+count+"/"+choices.Length;
            menu.CheckState=rows[group].CheckState;
        }
    }
}

using System;
using System.IO;
using System.Windows.Forms;

namespace NwnParty
{
    internal sealed class FontSizes
    {
        internal const int Min=8, Max=24, DefaultMap=10, DefaultArea=13;
        readonly string file;
        int map=DefaultMap, area=DefaultArea;

        public FontSizes(string file)
        {
            this.file=file;
            try
            {
                if (!File.Exists(file)) return;
                foreach (string line in File.ReadAllLines(file))
                {
                    string[] pair=line.Split('=');
                    int value;
                    if (pair.Length!=2 || !int.TryParse(pair[1],out value) || value<Min || value>Max) continue;
                    if (pair[0]=="Map") map=value;
                    if (pair[0]=="Area") area=value;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public int Get(bool onMap) { return onMap ? map : area; }

        bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(file,new[]{"Map="+map,"Area="+area});
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal void RefreshMenu(ToolStripMenuItem menu,bool onMap)
        {
            string title=onMap ? Ui.T("Шрифт мини-карты","Minimap font") : Ui.T("Шрифт локаций","Area label font");
            int standard=onMap ? DefaultMap : DefaultArea;
            int current=Get(onMap);
            menu.Text=title+" ("+current+")";
            foreach (ToolStripMenuItem option in menu.DropDownItems)
            {
                int size=(int)option.Tag;
                option.Text=size+(size==standard?Ui.T(" (по умолчанию)"," (default)"):"");
                option.Checked=size==current;
            }
        }

        public ToolStripMenuItem CreateMenu(bool onMap,Action saveFailed)
        {
            var menu=new ToolStripMenuItem();
            for (int i=Min;i<=Max;i++)
            {
                int size=i;
                var choice=new ToolStripMenuItem(){Tag=size};
                choice.Click+=delegate {
                    if (onMap) map=size;
                    else area=size;
                    RefreshMenu(menu,onMap);
                    if (!Save()) saveFailed();
                };
                menu.DropDownItems.Add(choice);
            }
            RefreshMenu(menu,onMap);
            return menu;
        }
    }
}

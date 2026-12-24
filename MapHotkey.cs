using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NwnParty
{
    internal static class MapHotkey
    {
        internal const Keys Default=Keys.Control|Keys.M;
        static readonly Keys[] OldChoices={Default,Keys.Alt|Keys.M,Keys.Control|Keys.Shift|Keys.M,
            Keys.Control|Keys.Alt|Keys.M};

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);

        internal static Keys Load(string[] lines)
        {
            Keys legacy=Default;
            foreach(string line in lines)
            {
                string[] pair=line.Split('=');
                int number;
                if (pair.Length!=2 || !int.TryParse(pair[1],out number) || number<0) continue;
                if (pair[0]=="Shortcut" && number<OldChoices.Length) legacy=OldChoices[number];
                if (pair[0]=="Hotkey" && Error((Keys)number)==null) return (Keys)number;
            }
            return legacy;
        }

        static string KeyName(Keys code)
        {
            int k=(int)code;
            if ((k>=65 && k<=90) || (k>=48 && k<=57)) return ((char)k).ToString();
            if (k>=112 && k<=135) return "F"+(k-111);
            if (k>=96 && k<=105) return "Num "+(k-96);
            switch (code)
            {
                case Keys.Add: return "Num +";
                case Keys.Subtract: return "Num −";
                case Keys.Divide: return "Num /";
                case Keys.Multiply: return "Num *";
                case Keys.Decimal: return "Num .";
                case Keys.Oem1: return ";";
                case Keys.Oemplus: return "=";
                case Keys.Oemcomma: return ",";
                case Keys.OemMinus: return "−";
                case Keys.OemPeriod: return ".";
                case Keys.Oem2: return "/";
                case Keys.Oem3: return "\u0060";
                case Keys.Oem4: return "[";
                case Keys.Oem5: case Keys.Oem102: return "\\";
                case Keys.Oem6: return "]";
                case Keys.Oem7: return "'";
                case Keys.Space: return Ui.T("Пробел","Space");
                case Keys.PageUp: return "PgUp";
                case Keys.PageDown: return "PgDn";
                case Keys.Back: return "Backspace";
                case Keys.Left: return "←";
                case Keys.Up: return "↑";
                case Keys.Right: return "→";
                case Keys.Down: return "↓";
                case Keys.Home: case Keys.End: case Keys.Insert: case Keys.Delete: case Keys.Pause:
                    return code.ToString();
                default: return null;
            }
        }

        internal static string Error(Keys keys)
        {
            Keys code=keys & Keys.KeyCode;
            if (keys==(Keys.Control|Keys.F)) return Ui.T("Ctrl+F открывает поиск локаций. Выбери другое сочетание.","Ctrl+F opens area search. Choose another shortcut.");
            if (((keys & Keys.Alt)!=0 && code==Keys.F4) ||
                ((keys & (Keys.Control|Keys.Alt))==(Keys.Control|Keys.Alt) && code==Keys.Delete))
                return Ui.T("Это системное сочетание. Выбери другое.","This shortcut is reserved by Windows. Choose another one.");
            if ((keys & ~(Keys.Control|Keys.Alt|Keys.Shift|Keys.KeyCode))!=0 || KeyName(code)==null)
                return Ui.T("Выбери букву, цифру, F-клавишу, знак или клавишу навигации.","Choose a letter, number, function key, symbol or navigation key.");
            return null;
        }

        internal static string Name(Keys keys,bool wrap=false)
        {
            string mods=((keys & Keys.Control)!=0 ? "Ctrl+" : "")+
                ((keys & Keys.Alt)!=0 ? "Alt+" : "")+((keys & Keys.Shift)!=0 ? "Shift+" : "");
            string name=KeyName(keys & Keys.KeyCode);
            if (wrap && mods.Length>0 && mods.Length+name.Length>10)
                return mods.TrimEnd('+')+"\n"+name;
            return mods+name;
        }

        // Keep ordinary typing and editing keys available in the location search.
        internal static bool PauseForSearch(Keys keys)
        {
            Keys code=keys & Keys.KeyCode;
            if (code>=Keys.F1 && code<=Keys.F24) return false;
            return Array.IndexOf(OldChoices,keys)<0;
        }

        internal static bool Register(IntPtr hwnd,int id,Keys keys)
        {
            uint mods=0x4000; // MOD_NOREPEAT
            if ((keys & Keys.Control)!=0) mods|=2;
            if ((keys & Keys.Alt)!=0) mods|=1;
            if ((keys & Keys.Shift)!=0) mods|=4;
            return RegisterHotKey(hwnd,id,mods,(uint)(keys & Keys.KeyCode));
        }

        internal static void Release(IntPtr hwnd,int id) { UnregisterHotKey(hwnd,id); }

        internal static bool Available(IntPtr hwnd,Keys keys)
        {
            const int probe=73;
            if (Error(keys)!=null || !Register(hwnd,probe,keys)) return false;
            Release(hwnd,probe);
            return true;
        }
    }

    internal sealed class ShortcutDialog : Form
    {
        static readonly Color Ink=AtlasStyle.Ink,Panel=AtlasStyle.Paper,TextColor=AtlasStyle.Text,
            Muted=AtlasStyle.Muted,Accent=AtlasStyle.Ivory,Warning=AtlasStyle.Warning;
        readonly Button capture,save;
        readonly Label note;
        readonly Font titleFont,keyFont,bodyFont;
        internal Keys Choice {get; private set;}

        internal ShortcutDialog(Keys current)
        {
            SuspendLayout();
            Text=Ui.T("Горячая клавиша карты Кормира","Cormyr map hotkey");
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            ShowInTaskbar=false;
            TopMost=true;
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            BackColor=Ink;
            Font=bodyFont=new Font("Segoe UI",10);
            titleFont=new Font(AtlasStyle.TitleFace,14,FontStyle.Bold);
            keyFont=new Font("Segoe UI",16,FontStyle.Bold);
            ClientSize=new Size(448,268);
            Caption(Ui.T("Открыть или скрыть карту","Show or hide the map"),15,34,Accent,titleFont);
            Caption(Ui.T("Нажми клавишу или сочетание с Ctrl, Alt, Shift.","Press a key, optionally with Ctrl, Alt or Shift."),53,25,Muted);
            capture=MakeButton("",20,86,408,54,Panel,Accent);
            capture.Font=keyFont;
            capture.FlatAppearance.BorderColor=AtlasStyle.Brass;
            capture.FlatAppearance.BorderSize=1;
            capture.AccessibleName=Ui.T("Новая горячая клавиша карты","New map hotkey");
            capture.Click+=delegate { capture.Focus(); };
            note=Caption("",147,54,Muted);
            var reset=MakeButton(Ui.T("Вернуть Ctrl+M","Reset to Ctrl+M"),20,211,148,37,Panel,TextColor);
            reset.Click+=delegate { SelectKey(MapHotkey.Default); capture.Focus(); };
            var cancel=MakeButton(Ui.T("Отмена","Cancel"),205,211,99,37,Panel,TextColor);
            CancelButton=cancel;
            cancel.DialogResult=DialogResult.Cancel;
            save=MakeButton(Ui.T("Сохранить","Save"),314,211,114,37,Accent,Ink);
            save.Click+=delegate { Commit(); };
            AcceptButton=save;
            ActiveControl=capture;
            SelectKey(current);
            ResumeLayout(true);
        }

        Label Caption(string text,int y,int height,Color color,Font font=null)
        {
            var label=new Label {Text=text,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,
                Font=font??bodyFont,AutoSize=false,UseMnemonic=false};
            Controls.Add(label);
            label.SetBounds(18,y,412,height);
            return label;
        }

        Button MakeButton(string text,int x,int y,int width,int height,Color fill,Color color)
        {
            var button=new AtlasButton {Text=text,FlatStyle=FlatStyle.Flat,
                UseMnemonic=false,BackColor=fill,ForeColor=color,UseVisualStyleBackColor=false};
            button.FlatAppearance.BorderColor=fill==Accent?AtlasStyle.Brass:AtlasStyle.Steel;
            Controls.Add(button);
            button.SetBounds(x,y,width,height);
            return button;
        }

        void Warn(string message)
        {
            note.Text=message; note.ForeColor=Warning;
            save.Enabled=false;
        }

        internal void SelectKey(Keys value)
        {
            string error=MapHotkey.Error(value);
            if (error!=null) { capture.Text=Ui.T("Нажми другую клавишу","Press another key"); Warn(error); return; }
            Choice=value;
            capture.Text=MapHotkey.Name(value);
            save.Enabled=true;
            bool single=(value & (Keys.Control|Keys.Alt))==0;
            note.ForeColor=single ? Warning : Muted;
            note.Text=single ? Ui.T("В NWN эта клавиша будет открывать карту. Учитывай игровые команды и ввод в чате.","This key opens the map in NWN. It can affect game commands and typing in chat.") :
                Ui.T("Сочетание работает в активном окне NWN. Для поиска локаций остаётся Ctrl+F.","The shortcut works in the active NWN window. Ctrl+F still opens area search.");
        }

        void Commit()
        {
            if (!save.Enabled) return;
            if (!MapHotkey.Available(Handle,Choice))
            {
                capture.Focus();
                Warn(Ui.T("Не удалось назначить ","Could not assign ")+MapHotkey.Name(Choice)+Ui.T(". Возможно, сочетание занято. Нажми другое.",". It may be in use. Try another shortcut."));
                return;
            }
            DialogResult=DialogResult.OK;
        }

        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if (capture.Focused)
            {
                Keys code=keyData & Keys.KeyCode;
                if (code==Keys.ControlKey || code==Keys.ShiftKey || code==Keys.Menu) return true;
                if (keyData==Keys.Enter) { Commit(); return true; }
                if (code!=Keys.Escape && code!=Keys.Tab && keyData!=(Keys.Alt|Keys.F4))
                {
                    SelectKey(keyData);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg,keyData);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { titleFont.Dispose(); keyFont.Dispose(); bodyFont.Dispose(); }
        }
    }
}

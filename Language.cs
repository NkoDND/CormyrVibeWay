using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace NwnParty
{
    // One interface language for every NWN window. Server text and settings
    // identifiers are deliberately kept separate from translated UI strings.
    internal static class Ui
    {
        internal const string BrandTop="Cormyr", BrandBottom="VibeWay";
        internal const string AppName=BrandTop+BrandBottom;
        internal static bool English {get; set;}
        internal static string T(string ru,string en) { return English?en:ru; }
    }

    internal sealed class LanguageSettings
    {
        readonly string file;
        internal bool English {get; private set;}
        internal bool SkipPrompt {get; private set;}

        internal LanguageSettings(string path)
        {
            file=path;
            try
            {
                if (!File.Exists(file)) return;
                var lines=File.ReadAllLines(file);
                English=Array.IndexOf(lines,"Language=en")>=0;
                SkipPrompt=(English || Array.IndexOf(lines,"Language=ru")>=0) &&
                    Array.IndexOf(lines,"SkipPrompt=1")>=0;
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
        }

        internal bool Save(bool english,bool skip)
        {
            English=english;
            SkipPrompt=skip;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(file,new[]{english?"Language=en":"Language=ru",skip?"SkipPrompt=1":"SkipPrompt=0"});
                return true;
            }
            catch(IOException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }

        internal void Choose()
        {
            using (var dialog=new LanguageDialog(English,SkipPrompt))
            {
                if (dialog.ShowDialog()!=DialogResult.OK) return;
                Ui.English=dialog.English;
                if (!Save(dialog.English,dialog.SkipPrompt))
                    MessageBox.Show(Ui.T("Не удалось сохранить язык. Выбор действует до выхода.",
                        "Could not save your language. Your choice applies until you exit."),
                        Ui.AppName,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
    }

    internal sealed class LanguageDialog : Form
    {
        static readonly Color Ink=Color.FromArgb(11,20,31),Panel=Color.FromArgb(27,44,62),
            Light=Color.FromArgb(235,243,250),Muted=Color.FromArgb(176,197,217),Mint=Color.FromArgb(88,230,193);
        readonly Font body=new Font("Segoe UI",10),title=new Font("Segoe UI",15,FontStyle.Bold),
            choice=new Font("Segoe UI",12,FontStyle.Bold);
        readonly CheckBox skip;
        readonly Icon compass;
        internal bool English {get; private set;}
        internal bool SkipPrompt {get {return skip.Checked;}}

        internal LanguageDialog(bool english,bool skipPrompt)
        {
            SuspendLayout();
            Text=Ui.AppName;
            English=english;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            BackColor=Ink;
            Font=body;
            ClientSize=new Size(424,202);
            compass=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (compass!=null) Icon=compass;
            var heading=new Label {Text="Выберите язык",ForeColor=Light,Font=title,
                TextAlign=ContentAlignment.MiddleLeft};
            var subtitle=new Label {Text="Choose a language",ForeColor=Muted,Font=body,
                TextAlign=ContentAlignment.MiddleLeft};
            Controls.Add(heading);
            Controls.Add(subtitle);
            heading.SetBounds(21,14,380,31);
            subtitle.SetBounds(23,46,378,23);
            var ru=AddChoice(false,"Русский",24);
            var en=AddChoice(true,"English",218);
            skip=new CheckBox {Text="Больше не спрашивать  /  Don’t ask again",ForeColor=Muted,
                Font=body,Checked=skipPrompt,TabIndex=2};
            Controls.Add(skip);
            skip.SetBounds(24,146,380,34);
            var selected=english?en:ru;
            AcceptButton=selected;
            ActiveControl=selected;
            ResumeLayout(true);
        }

        Button AddChoice(bool english,string text,int x)
        {
            var button=new Button {Text=text,Font=choice,
                FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,TabIndex=english?1:0};
            Action update=delegate {
                bool focus=button.Focused || (!ContainsFocus && English==english);
                button.BackColor=focus?Mint:Panel;
                button.ForeColor=focus?Ink:Light;
                button.FlatAppearance.BorderColor=focus?Mint:Color.FromArgb(62,86,109);
            };
            button.GotFocus+=delegate { update(); };
            button.LostFocus+=delegate { update(); };
            button.Click+=delegate { English=english; DialogResult=DialogResult.OK; };
            Controls.Add(button);
            button.SetBounds(x,84,182,48);
            update();
            return button;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                title.Dispose(); choice.Dispose(); body.Dispose();
                if (compass!=null) compass.Dispose();
            }
        }
    }
}

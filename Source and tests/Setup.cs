using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly:AssemblyTitle("BenchTrace Setup")]
[assembly:AssemblyDescription("Installs BenchTrace for the current Windows user")]
[assembly:AssemblyProduct("BenchTrace")]
[assembly:AssemblyVersion("3.0.0.0")]
[assembly:AssemblyFileVersion("3.0.0.0")]

namespace BenchTrace {
    // BenchTrace Setup.exe carries BenchTrace.exe inside it and installs it for the person
    // who runs it. "BenchTrace Setup.exe" /quiet installs without a window (add /nodesktop
    // to leave the desktop alone) and returns 0 on success.
    sealed class SetupWindow:Form {
        readonly CheckBox desktop,open;
        readonly Button install,cancel;
        readonly Label status;
        bool done;
        public SetupWindow() {
            bool update=File.Exists(Installer.Program);
            SuspendLayout();
            Font=SystemFonts.MessageBoxFont;
            AutoScaleDimensions=new SizeF(96F,96F);AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(476,318);
            Text=App.Name+" Setup";FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterScreen;
            MaximizeBox=MinimizeBox=false;
            try{using(Stream s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Wave.ico"))if(s!=null)Icon=new Icon(s);}catch(ArgumentException){}
            var picture=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom};picture.SetBounds(18,18,48,48);
            picture.Image=Installer.Picture(96);
            Controls.Add(picture);
            var name=Add(new Label(),80,16,380,28,App.Name+" "+App.Version);name.Font=new Font(Font.FontFamily,15f,FontStyle.Bold);
            Add(new Label(),82,46,380,18,"Mark-10 force and travel recorder");
            Add(new Label(),18,84,440,52,(update?"Setup replaces the copy of "+App.Name+" installed for your Windows account with this version.":
                "Setup installs "+App.Name+" for your Windows account.")+" It needs no administrator rights. Your recordings and settings are kept when you update or remove it.");
            Add(new Label(),18,140,440,34,"The Mark-10 USB driver has to be on this computer already. Without it the gauge and the stand's control panel do not appear.");
            var where=Add(new Label(),18,184,440,18,"Installs to "+Installer.Folder);where.ForeColor=SystemColors.GrayText;where.AutoEllipsis=true;
            desktop=Add(new CheckBox(),18,212,300,20,"Add a shortcut to the desktop");desktop.Checked=true;
            open=Add(new CheckBox(),18,234,300,20,"Open "+App.Name+" when Setup finishes");open.Checked=true;
            status=Add(new Label(),18,258,440,18,"");
            cancel=Add(new Button(),ClientSize.Width-18-88,ClientSize.Height-42,88,26,"Cancel");cancel.DialogResult=DialogResult.Cancel;
            install=Add(new Button(),ClientSize.Width-18-88-8-88,ClientSize.Height-42,88,26,update?"Update":"Install");
            AcceptButton=install;CancelButton=cancel;
            install.Click+=delegate{Run();};cancel.Click+=delegate{Close();};
            ResumeLayout(false);PerformLayout();
        }
        T Add<T>(T c,int x,int y,int w,int h,string text="") where T:Control {
            c.SetBounds(x,y,w,h);if(text!="")c.Text=text;
            var label=c as Label;if(label!=null)label.UseMnemonic=false;
            Controls.Add(c);return c;
        }
        void Run() {
            if(done){Close();return;}
            try {
                Cursor=Cursors.WaitCursor;
                Setup.Install(desktop.Checked);
                done=true;
                status.ForeColor=SystemColors.ControlText;status.Text=App.Name+" "+App.Version+" is installed. It is in the Start menu.";
                install.Visible=false;cancel.Text="Close";desktop.Enabled=open.Enabled=false;
                if(open.Checked){Process.Start(Installer.Program);Close();}
            } catch(Exception e) {
                status.ForeColor=Color.FromArgb(0xB3,0x1B,0x1B);status.Text=e.Message;
            } finally {Cursor=Cursors.Default;}
        }
    }
    static class Setup {
        public static void Install(bool desktop) {
            using(Stream program=Assembly.GetExecutingAssembly().GetManifestResourceStream("BenchTrace.exe")) {
                if(program==null)throw new InvalidOperationException("This copy of Setup does not contain the program.");
                Installer.Install(program,desktop);
            }
        }
        [STAThread]
        static int Main(string[] args) {
            bool quiet=false,desktop=true;
            foreach(string a in args){if(a=="/quiet")quiet=true;if(a=="/nodesktop")desktop=false;}
            if(quiet) {
                try{Install(desktop);return 0;}
                catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
            }
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupWindow());
            return 0;
        }
    }
}

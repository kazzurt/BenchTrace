using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace BenchTrace {
    // What the program remembers between sessions. One plain text file per Windows user.
    sealed class AppSettings {
        public Options Opt=new Options();
        public Outputs Out=new Outputs();
        public View View=new View();
        public string DataFolder="",Operator="",Specimen="",File="";
        public int SpeedUnit;
        public int X=int.MinValue,Y,W,H;
        public bool Maximized;
        public static string Home {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),App.Name);}}
        // A Recordings folder beside the program is used when there is one, so a copied folder
        // stays self-contained. Otherwise recordings go to the user's Documents.
        public static string DefaultFolder() {
            string beside=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Recordings");
            if(Directory.Exists(beside))return beside;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),App.Name,"Recordings");
        }
        public string Folder {get{return DataFolder==""?DefaultFolder():DataFolder;}}
        static bool Flag(string s){return s=="1";}
        static string Flag(bool b){return b?"1":"0";}
        public static AppSettings Load(string file=null) {
            var a=new AppSettings();
            a.File=file??Path.Combine(Home,"settings.txt");
            try {
                if(!System.IO.File.Exists(a.File))return a;
                foreach(string line in System.IO.File.ReadAllLines(a.File)) {
                    int cut=line.IndexOf('=');if(cut<1)continue;
                    string k=line.Substring(0,cut).Trim(),v=line.Substring(cut+1);
                    double d;int n;bool num=Format.Num(v,out d),whole=int.TryParse(v,NumberStyles.Integer,Format.Inv,out n);
                    var o=a.Opt;
                    switch(k) {
                        case "DataFolder":a.DataFolder=v.Trim();break;
                        case "Operator":a.Operator=v;break;
                        case "Specimen":a.Specimen=v;break;
                        case "SpeedUnit":if(whole&&n>=0&&n<4)a.SpeedUnit=n;break;
                        case "Speed":if(num&&Math.Abs(d)<=1e8)o.Speed=d;break;
                        case "Delay":if(num&&d>=0&&d<=864000)o.Delay=d;break;
                        case "MinLoad":if(num&&d>=.001&&d<=100000)o.MinLoad=d;break;
                        case "Drop":if(num&&d>=.001&&d<=100000)o.Drop=d;break;
                        case "Percent":if(num&&d>=0&&d<=100)o.Percent=d;break;
                        case "Window":if(whole&&n>=1&&n<=500)o.Window=n;break;
                        case "Sustain":if(whole&&n>=1&&n<=500)o.Sustain=n;break;
                        case "Direction":if(whole&&n>=0&&n<=2)o.Direction=n;break;
                        case "Reload":o.Reload=Flag(v);break;
                        case "Columns":
                            if(v.Length==o.Show.Length&&v.Contains("1"))for(int i=0;i<v.Length;i++)o.Show[i]=v[i]=='1';
                            break;
                        case "Csv":a.Out.Csv=Flag(v);break;
                        case "Workbook":a.Out.Workbook=Flag(v);break;
                        case "Report":a.Out.Report=Flag(v);break;
                        case "Mode":if(whole&&n>=0&&n<=2)a.View.Mode=n;break;
                        case "Zero":a.View.Zero=Flag(v);break;
                        case "Mean":a.View.Mean=Flag(v);break;
                        case "TravelFromSpeed":a.View.Speed=Flag(v);break;
                        case "WholeRun":a.View.All=Flag(v);break;
                        case "Minutes":if(num&&d>=.001&&d<=100000)a.View.Minutes=d;break;
                        case "X":if(whole)a.X=n;break;
                        case "Y":if(whole)a.Y=n;break;
                        case "W":if(whole)a.W=n;break;
                        case "H":if(whole)a.H=n;break;
                        case "Maximized":a.Maximized=Flag(v);break;
                    }
                }
            } catch(IOException){} catch(UnauthorizedAccessException){}
            if(a.Opt.Speed==0)a.View.Speed=false;
            return a;
        }
        public void Save() {
            try {
                if(File=="")return;
                Directory.CreateDirectory(Path.GetDirectoryName(File));
                var o=Opt;var sb=new StringBuilder();
                Action<string,string> put=delegate(string k,string v){sb.Append(k).Append('=').Append((v??"").Replace("\r"," ").Replace("\n"," ")).Append("\r\n");};
                put("DataFolder",DataFolder);put("Operator",Operator);put("Specimen",Specimen);
                put("SpeedUnit",SpeedUnit.ToString(Format.Inv));put("Speed",Format.N(o.Speed));put("Delay",Format.N(o.Delay));
                put("MinLoad",Format.N(o.MinLoad));put("Drop",Format.N(o.Drop));put("Percent",Format.N(o.Percent));
                put("Window",o.Window.ToString(Format.Inv));put("Sustain",o.Sustain.ToString(Format.Inv));
                put("Direction",o.Direction.ToString(Format.Inv));put("Reload",Flag(o.Reload));
                var mask=new StringBuilder();foreach(bool b in o.Show)mask.Append(b?'1':'0');
                put("Columns",mask.ToString());
                put("Csv",Flag(Out.Csv));put("Workbook",Flag(Out.Workbook));put("Report",Flag(Out.Report));
                put("Mode",View.Mode.ToString(Format.Inv));put("Zero",Flag(View.Zero));put("Mean",Flag(View.Mean));
                put("TravelFromSpeed",Flag(View.Speed));put("WholeRun",Flag(View.All));put("Minutes",Format.N(View.Minutes));
                put("X",X.ToString(Format.Inv));put("Y",Y.ToString(Format.Inv));put("W",W.ToString(Format.Inv));put("H",H.ToString(Format.Inv));
                put("Maximized",Flag(Maximized));
                System.IO.File.WriteAllText(File,sb.ToString(),new UTF8Encoding(false));
            } catch(IOException){} catch(UnauthorizedAccessException){}
        }
    }

    // Faults are written to a log the user can send on. Nothing here may throw.
    static class Faults {
        public static volatile string Last="",Override="";
        static readonly object gate=new object();
        public static string Folder {get{return Override!=""?Override:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),App.Name,"Logs");}}
        static string lastText="";
        static double lastTime;
        static int entries;
        // A fault that repeats many times a second is written once every ten seconds, and a
        // session writes at most 400 entries, so a stuck fault cannot fill the disk.
        public static string Log(Exception ex,string where) {
            try {
                string text=where+"|"+ex.GetType().FullName+"|"+ex.Message;
                lock(gate) {
                    if((text==lastText&&Devices.Now-lastTime<10)||entries>=400)return Last;
                    lastText=text;lastTime=Devices.Now;entries++;
                    Directory.CreateDirectory(Folder);
                    string file=Path.Combine(Folder,App.Name+" "+DateTime.Now.ToString("yyyy-MM",Format.Inv)+".log");
                    File.AppendAllText(file,DateTime.Now.ToString("s",Format.Inv)+"  "+App.Title+"  "+where+Environment.NewLine+ex+Environment.NewLine+Environment.NewLine);
                    Last=file;return file;
                }
            } catch(Exception){return "";}
        }
    }

    static class Brand {
        static Icon icon;
        // The waveform icon is embedded in the program, so it is found wherever the file sits.
        public static Icon Icon {get{
            if(icon!=null)return icon;
            try {
                using(Stream s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Wave.ico"))if(s!=null)icon=new Icon(s);
            } catch(ArgumentException){}
            return icon??(icon=SystemIcons.Application);
        }}
    }

    // A drop-down has to outlive its own Closed event. Windows Forms uses the window handle
    // again after raising Closed, so disposing the menu in that handler throws
    // ObjectDisposedException. When the menu closes because of a click elsewhere, the exception
    // is raised in the message filter and ends the process. That was the fault behind the
    // 2.0 and 2.1 crashes of December 18, 2026. Every menu goes through Own. A closed menu is
    // released when the next one opens or when the main window is disposed.
    static class Menus {
        static readonly List<ToolStripDropDown> closed=new List<ToolStripDropDown>();
        public static ToolStripDropDown Last;
        public static double Opacity=1; // The tests open menus invisibly.
        public static int Pending {get{return closed.Count;}}
        public static T Own<T>(T menu) where T:ToolStripDropDown {
            Release();
            if(Opacity<1)menu.Opacity=Opacity;
            menu.Closed+=delegate{if(!closed.Contains(menu))closed.Add(menu);};
            Last=menu;return menu;
        }
        public static void Release() {
            for(int i=closed.Count-1;i>=0;i--) {
                ToolStripDropDown menu=closed[i];
                if(menu.Visible)continue;
                closed.RemoveAt(i);
                if(Last==menu)Last=null;
                try{menu.Dispose();}catch(Exception){}
            }
        }
    }

    static class Quiet {public static bool On;} // The tests show windows without taking the keyboard focus.

    // Dialogs use the standard Windows controls. Coordinates are for 96 dpi and scale with the display.
    class Dialog:Form {
        protected override bool ShowWithoutActivation {get{return Quiet.On;}}
        protected Dialog(string title,int width,int height) {
            SuspendLayout();
            Font=SystemFonts.MessageBoxFont;
            AutoScaleDimensions=new SizeF(96F,96F);AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(width,height);
            Text=title;FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
            MaximizeBox=MinimizeBox=ShowInTaskbar=false;ShowIcon=false;
        }
        protected void Finish(){ResumeLayout(false);PerformLayout();}
        protected T Put<T>(T c,int x,int y,int w,int h,string text="") where T:Control {
            c.SetBounds(x,y,w,h);if(text!="")c.Text=text;Controls.Add(c);return c;
        }
        protected Label Heading(string text,int x,int y,int w) {
            var l=Put(new Label(),x,y,w,20,text);l.Font=new Font(Font,FontStyle.Bold);l.UseMnemonic=false;return l;
        }
        protected Label Note(string text,int x,int y,int w,int h) {
            var l=Put(new Label(),x,y,w,h,text);l.ForeColor=SystemColors.GrayText;l.UseMnemonic=false;return l;
        }
        protected Label Caption(string text,int x,int y,int w) {
            var l=Put(new Label(),x,y+3,w,18,text);l.UseMnemonic=false;return l;
        }
        protected void Buttons(out Button ok,out Button cancel,string okText="OK") {
            int y=ClientSize.Height-40,right=ClientSize.Width-16;
            cancel=Put(new Button(),right-86,y,86,26,"Cancel");cancel.DialogResult=DialogResult.Cancel;
            ok=Put(new Button(),right-86-8-86,y,86,26,okText);
            AcceptButton=ok;CancelButton=cancel;
        }
    }

    sealed class SetupForm:Dialog {
        public Options Result;
        public int Unit;
        public bool ForNext=true;
        CheckBox next;
        static readonly string[] Units={"mm/min","in/min","mm/s","in/s"};
        static readonly double[] Factors={1.0,25.4,60.0,1524.0};
        TextBox speed,delay,minimum,absolute,percent,window,hold;
        ComboBox units,direction;
        CheckBox reload;
        Label error;
        TextBox Input(string title,int y,string value) {
            Caption(title,16,y,190);
            return Put(new TextBox(),212,y,96,23,value);
        }
        // forRun: a finished run is on screen, so these are its own settings and OK works it out
        // again. Whether they also become the settings for new runs is the user's choice: offered
        // ticked for the run just recorded, and clear for a run opened from a file.
        public SetupForm(Options opt,int unit,bool forRun=false,bool forNext=true):base(App.Name+" test setup",452,forRun?514:468) {
            Result=opt.Copy();Unit=unit<0||unit>3?0:unit;
            if(forRun) {
                Note("These are the settings of the run on screen. OK works that run out again.",16,ClientSize.Height-84,420,18);
                next=Put(new CheckBox(),16,ClientSize.Height-64,420,20,"Use these settings for the next runs as well");next.Checked=forNext;
            }
            Heading("Calculated travel",16,14,400);
            Note("Travel worked out from a constant crosshead speed. Leave the speed at 0 to turn it off. BenchTrace never commands motion.",16,36,420,34);
            speed=Input("Crosshead speed",76,Format.N(opt.Speed/Factors[Unit],"0.#########"));
            units=Put(new ComboBox(),316,76,86,23);units.DropDownStyle=ComboBoxStyle.DropDownList;units.Items.AddRange(Units);units.SelectedIndex=Unit;
            delay=Input("Motion starts at (s)",106,Format.N(opt.Delay));
            Heading("First drop candidate",16,148,400);
            Note("The moving mean must fall by both drop limits for the number of readings given. The mark is a candidate for review, not a finding of failure.",16,170,420,34);
            Caption("Loading direction",16,210,190);
            direction=Put(new ComboBox(),212,210,126,23);direction.DropDownStyle=ComboBoxStyle.DropDownList;
            direction.Items.AddRange(new object[]{"Both","Compression","Tension"});direction.SelectedIndex=opt.Direction;
            window=Input("Mean window (readings)",240,opt.Window.ToString(Format.Inv));
            hold=Input("Held for (readings)",270,opt.Sustain.ToString(Format.Inv));
            minimum=Input("Minimum load (N)",300,Format.N(opt.MinLoad));
            absolute=Input("Drop (N)",330,Format.N(opt.Drop));
            percent=Input("Drop (% of the peak before it)",360,Format.N(opt.Percent));
            reload=Put(new CheckBox(),16,392,420,20,"Require renewed loading after the drop");reload.Checked=opt.Reload;
            error=Put(new Label(),16,412,420,16);error.ForeColor=Color.FromArgb(0xB3,0x1B,0x1B);error.UseMnemonic=false;
            Button ok,cancel;Buttons(out ok,out cancel);
            var defaults=Put(new Button(),16,ClientSize.Height-40,86,26,"Defaults");
            defaults.Click+=delegate {
                var d=new Options();
                direction.SelectedIndex=d.Direction;window.Text=d.Window.ToString(Format.Inv);hold.Text=d.Sustain.ToString(Format.Inv);
                minimum.Text=Format.N(d.MinLoad);absolute.Text=Format.N(d.Drop);percent.Text=Format.N(d.Percent);reload.Checked=d.Reload;error.Text="";
            };
            ok.Click+=Apply;
            Finish();
        }
        static double Read(TextBox input,double min,double max,string name,bool integer=false) {
            double value;
            if(!Format.Num(input.Text.Replace(',','.'),out value)||value<min||value>max ||(integer && value!=Math.Truncate(value))) {
                input.SelectAll();input.Focus();
                throw new FormatException(name+" must be "+(integer?"a whole number ":"")+"between "+Format.N(min)+" and "+Format.N(max)+".");
            }
            return value;
        }
        void Apply(object sender,EventArgs args) {
            try {
                Unit=units.SelectedIndex;
                Result.Speed=Read(speed,-1000000,1000000,"Speed")*Factors[Unit];
                Result.Delay=Read(delay,0,864000,"The start time");
                Result.Direction=direction.SelectedIndex;
                Result.Window=(int)Read(window,1,500,"The mean window",true);
                Result.Sustain=(int)Read(hold,1,500,"The hold count",true);
                Result.MinLoad=Read(minimum,.001,100000,"The minimum load");
                Result.Drop=Read(absolute,.001,100000,"The drop");
                Result.Percent=Read(percent,0,100,"The drop percentage");
                Result.Reload=reload.Checked;
                ForNext=next==null||next.Checked;
                DialogResult=DialogResult.OK;
            } catch(FormatException ex){error.Text=ex.Message;}
        }
    }

    sealed class ColumnsForm:Dialog {
        public bool[] Result;
        readonly CheckBox[] checks=new CheckBox[(int)Field.Count];
        readonly Label info;
        public ColumnsForm(Options opt):base(App.Name+" data columns",676,398) {
            Result=(bool[])opt.Show.Clone();
            Note("Choose the columns written to Measurements.csv and to the Data sheet of the workbook. The raw logs and the results are always kept.",16,12,640,34);
            string[] titles={"Time and force","Travel and timing","Results and instruments"};
            Field[][] groups={
                new[]{Field.Index,Field.Seconds,Field.Utc,Field.Force,Field.NativeValue,Field.Unit,Field.Raw,Field.Average},
                new[]{Field.Position,Field.Delta,Field.TravelTime,Field.TravelValue,Field.TravelUnit,Field.TravelRaw,Field.Rtt,Field.Calculated,Field.PanelUtc},
                new[]{Field.Compression,Field.Tension,Field.Drop,Field.Speed,Field.Quality,Field.GaugeSerial,Field.PanelSerial,Field.Model,Field.Settings}
            };
            for(int i=0;i<3;i++) {
                int x=16+216*i;
                Heading(titles[i],x,56,210);
                for(int j=0;j<groups[i].Length;j++) {
                    int idx=(int)groups[i][j];
                    var cb=Put(new CheckBox(),x,80+26*j,212,22,Options.Names[idx].Replace(" • "," "));
                    cb.UseMnemonic=false;cb.Checked=Result[idx];checks[idx]=cb;
                    cb.CheckedChanged+=delegate{Count();};
                }
            }
            info=Put(new Label(),16,322,400,18);info.UseMnemonic=false;
            Button ok,cancel;Buttons(out ok,out cancel);
            var all=Put(new Button(),16,ClientSize.Height-40,86,26,"Select all");
            var defaults=Put(new Button(),110,ClientSize.Height-40,86,26,"Defaults");
            all.Click+=delegate{foreach(var cb in checks)cb.Checked=true;};
            defaults.Click+=delegate{var d=new Options();for(int i=0;i<checks.Length;i++)checks[i].Checked=d.Show[i];};
            ok.Click+=delegate {
                int n=0;for(int i=0;i<checks.Length;i++){Result[i]=checks[i].Checked;if(Result[i])n++;}
                if(n==0){info.Text="Select at least one column.";info.ForeColor=Color.FromArgb(0xB3,0x1B,0x1B);return;}
                DialogResult=DialogResult.OK;
            };
            Count();
            Finish();
        }
        void Count() {
            if(info==null)return;
            int n=0;foreach(var cb in checks)if(cb!=null&&cb.Checked)n++;
            info.ForeColor=SystemColors.ControlText;info.Text=n+(n==1?" column selected":" columns selected");
        }
    }

    sealed class AboutForm:Dialog {
        static void Open(string path) {
            try{Directory.CreateDirectory(path);Process.Start("explorer.exe","\""+path+"\"");}
            catch(Exception){}
        }
        public AboutForm(string dataFolder):base("About "+App.Name,452,270) {
            var picture=Put(new PictureBox(),16,16,48,48);
            picture.SizeMode=PictureBoxSizeMode.Zoom;
            picture.Image=Installer.Picture(96);
            var name=Put(new Label(),78,14,350,28,App.Name);name.Font=new Font(Font.FontFamily,15f,FontStyle.Bold);
            Put(new Label(),80,44,350,18,"Version "+App.Version);
            Put(new Label(),16,82,420,52,"Records force from a Mark-10 gauge and crosshead travel from the stand's control panel on one clock. "+
                "It reads both instruments and never commands the stand.").UseMnemonic=false;
            Caption("Recordings",16,140,80);
            var data=Put(new LinkLabel(),100,143,336,18,dataFolder);data.AutoEllipsis=true;data.UseMnemonic=false;
            data.LinkClicked+=delegate{Open(dataFolder);};
            Caption("Fault log",16,166,80);
            var log=Put(new LinkLabel(),100,169,336,18,Faults.Folder);log.AutoEllipsis=true;log.UseMnemonic=false;
            log.LinkClicked+=delegate{Open(Faults.Folder);};
            Caption("Settings",16,192,80);
            var set=Put(new LinkLabel(),100,195,336,18,AppSettings.Home);set.AutoEllipsis=true;set.UseMnemonic=false;
            set.LinkClicked+=delegate{Open(AppSettings.Home);};
            var ok=Put(new Button(),ClientSize.Width-16-86,ClientSize.Height-40,86,26,"OK");ok.DialogResult=DialogResult.OK;
            AcceptButton=ok;CancelButton=ok;
            Finish();
        }
    }
}

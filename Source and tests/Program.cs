using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly:AssemblyTitle("BenchTrace")]
[assembly:AssemblyDescription("Mark-10 force and crosshead travel recorder")]
[assembly:AssemblyProduct("BenchTrace")]
[assembly:AssemblyVersion("3.3.1.0")]
[assembly:AssemblyFileVersion("3.3.1.0")]

namespace BenchTrace {
    // What outlives a window. The instruments and the recording belong to the session,
    // so a fault in the window cannot stop a run: the window is opened again on the same session.
    sealed class Session {
        public readonly AppSettings Settings;
        public readonly Devices Device;
        public string Notice="",OpenPath="";
        public bool Hidden;                       // the tests show the window off screen
        public Action<MainWindow> Tick;           // the tests drive the window from here
        public string SavedNotes="";
        public bool AnalysisDirty;
        public bool Reopen;                       // the window asked to be replaced after repeated faults
        public volatile Release Offer;            // a newer version found in the repository
        public string Restart="";                 // the program to start once this one has closed, after an update
        public string Open="";                    // the run to open again there
        public bool Tidy;                         // the first window removes what an update left behind
        public Session(AppSettings settings,Devices device=null) {
            Settings=settings;
            Device=device??new Devices(settings.Folder,settings.Known);
            Settings.Known=Device.Known;        // one list of instruments, saved with the settings
        }
    }
    sealed class Notice {
        public string Text="",A="",B="";
        public string Key="";                     // what a notice is about. It goes when that is no longer so
        public bool Low;                          // an offer to update or install: it waits behind every other notice
        public bool NeedsIdle;                    // its actions cannot run during a recording
        public Action OnA,OnB;
    }
    sealed class MenuColors:ProfessionalColorTable {
        public override Color MenuStripGradientBegin{get{return Theme.Surface;}}
        public override Color MenuStripGradientEnd{get{return Theme.Surface;}}
        public override Color MenuItemSelected{get{return Theme.Panel;}}
        public override Color MenuItemBorder{get{return Theme.HairStrong;}}
        public override Color MenuItemSelectedGradientBegin{get{return Theme.Panel;}}
        public override Color MenuItemSelectedGradientEnd{get{return Theme.Panel;}}
        public override Color MenuItemPressedGradientBegin{get{return Theme.PanelDeep;}}
        public override Color MenuItemPressedGradientMiddle{get{return Theme.PanelDeep;}}
        public override Color MenuItemPressedGradientEnd{get{return Theme.PanelDeep;}}
        public override Color MenuBorder{get{return Theme.HairStrong;}}
        public override Color ToolStripDropDownBackground{get{return Theme.Surface;}}
        public override Color ImageMarginGradientBegin{get{return Theme.Surface;}}
        public override Color ImageMarginGradientMiddle{get{return Theme.Surface;}}
        public override Color ImageMarginGradientEnd{get{return Theme.Surface;}}
        public override Color SeparatorDark{get{return Theme.Hair;}}
        public override Color SeparatorLight{get{return Theme.Surface;}}
        public override Color CheckBackground{get{return Theme.Select;}}
        public override Color CheckSelectedBackground{get{return Theme.Select;}}
        public override Color CheckPressedBackground{get{return Theme.Select;}}
    }

    sealed class MainWindow:Form {
        readonly Session session;
        readonly AppSettings settings;
        readonly Devices device;
        readonly Dashboard board=new Dashboard();
        readonly PlotData plot=new PlotData();
        readonly System.Windows.Forms.Timer paintTimer=new System.Windows.Forms.Timer();
        readonly ToolTip tip=new ToolTip();
        readonly MenuStrip menu=new MenuStrip();
        readonly List<Notice> notices=new List<Notice>();
        readonly TextBox specimen,operatorBox,notes,minutes;
        readonly View view;
        readonly float scale;
        Frame frame;
        ToolStripMenuItem startItem,exportItem,printItem,runFolderItem,holdItem,zeroItem,meanItem,measuredItem,speedItem,setupItem,columnsItem,openItem,
            csvItem,workbookItem,reportItem,recoverItem,instrumentsItem,updateItem,lookItem,installItem;
        bool offered,restarting;
        int tidy;
        readonly HashSet<string> asked=new HashSet<string>(),named=new HashSet<string>();
        string awaited="";                        // a device just given the gauge role, until it has named itself
        bool toldTwo;
        int rosterVersion;
        double watched;
        readonly ToolStripMenuItem[] modeItems=new ToolStripMenuItem[3];
        bool working,closing,forced,pan,editing,dirty=true,wasBusy,loadingNotes;
        int paintFaults,timerFaults;
        double refreshed;
        ActionId hovered;
        float downX;
        double downLeft,downWidth;
        Options options {get{return settings.Opt;}set{settings.Opt=value;}}

        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,string l);
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.Style|=0x02000000;return p;}} // clip children
        protected override bool ShowWithoutActivation {get{return session!=null&&session.Hidden;}}
        int S(float n){return (int)Math.Round(n*scale);}
        float Top0 {get{return menu.Height/scale;}}

        public MainWindow(Session s) {
            session=s;settings=s.Settings;device=s.Device;view=settings.View;
            rosterVersion=device.Known.Version;
            Text=App.Name;Icon=Brand.Icon;
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            AutoScaleMode=AutoScaleMode.None;BackColor=Theme.Surface;KeyPreview=true;
            float dpi;using(Graphics screen=Graphics.FromHwnd(IntPtr.Zero))dpi=screen.DpiX/96f;
            var area=Screen.PrimaryScreen.WorkingArea;
            scale=Math.Max(.75f,Math.Min(dpi,Math.Min((area.Width-24)/Dashboard.MinW,(area.Height-80)/Dashboard.MinH)));
            BuildMenu();
            specimen=Edit("Specimen ID",15,false,true);operatorBox=Edit("Operator",15,false,true);
            notes=Edit("Notes",13,true,false);minutes=Edit("Time window in minutes",13,false,false);
            minutes.TextAlign=HorizontalAlignment.Center;minutes.MaxLength=12;
            specimen.MaxLength=60;operatorBox.MaxLength=40;notes.MaxLength=2000;
            specimen.Text=settings.Specimen;operatorBox.Text=settings.Operator;ResetMinutes();
            specimen.TextChanged+=delegate{settings.Specimen=specimen.Text;};
            operatorBox.TextChanged+=delegate{settings.Operator=operatorBox.Text;};
            KeyEventHandler leave=delegate(object sender,KeyEventArgs e){
                if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Escape){ActiveControl=null;e.SuppressKeyPress=true;}
            };
            specimen.KeyDown+=leave;operatorBox.KeyDown+=leave;
            notes.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape){ActiveControl=null;e.SuppressKeyPress=true;}};
            notes.TextChanged+=delegate {
                if(loadingNotes)return;
                // Typing goes into the run while it records. Once saving has begun the notes file is
                // already written, so later typing shows as an unsaved change.
                if(device.Active&&!device.Finishing){Run r=device.Current;if(r!=null)lock(device.Gate)r.Info.Notes=notes.Text;session.SavedNotes=notes.Text;}
                dirty=true;
            };
            minutes.TextChanged+=delegate{editing=true;};
            minutes.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.KeyCode==Keys.Enter){editing=true;ApplyMinutes();ActiveControl=null;e.SuppressKeyPress=true;}
                else if(e.KeyCode==Keys.Escape){ResetMinutes();ActiveControl=null;e.SuppressKeyPress=true;}
            };
            minutes.Leave+=delegate{ApplyMinutes();};
            Run shown=Displayed();
            if(shown!=null)SetNotes(shown.Info.Notes,false);

            MinimumSize=SizeFromClientSize(new Size(S(Dashboard.MinW),S(Dashboard.MinH)+menu.Height));
            var want=new Size(Math.Min(S(1280),area.Width-40),Math.Min(S(790)+menu.Height,area.Height-60));
            StartPosition=FormStartPosition.Manual;
            if(session.Hidden){ShowInTaskbar=false;ClientSize=want;Location=new System.Drawing.Point(-30000,-30000);}
            else if(settings.W>=MinimumSize.Width&&settings.H>=MinimumSize.Height&&OnScreen(new Rectangle(settings.X,settings.Y,settings.W,settings.H))) {
                Bounds=new Rectangle(settings.X,settings.Y,settings.W,settings.H);
                if(settings.Maximized)WindowState=FormWindowState.Maximized;
            } else {
                ClientSize=want;
                Location=new System.Drawing.Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
            }
            tip.InitialDelay=600;tip.ReshowDelay=200;tip.AutoPopDelay=8000;
            if(session.Notice!=""){notices.Add(new Notice{Text=session.Notice,A="Open the fault log",OnA=OpenLog});session.Notice="";}
            Shown+=delegate {
                ActiveControl=null;paintTimer.Start();
                if(specimen.IsHandleCreated)SendMessage(specimen.Handle,0x1501,(IntPtr)1,"Specimen ID");
                if(session.OpenPath!=""){string path=session.OpenPath;session.OpenPath="";LoadRun(path);}
                if(!Directory.Exists(device.Folder))Push(new Notice{Text="The data folder "+device.Folder+" is not available. Choose another before recording.",A="Choose a folder",OnA=ChooseFolder});
                FindInterrupted();
                if(!session.Hidden)OfferInstall();
                if(session.Tidy)tidy=60;
            };
            paintTimer.Interval=40;
            paintTimer.Tick+=delegate {
                try {
                    bool busy=device.Busy;
                    if(wasBusy&&!busy)RunFinished();
                    wasBusy=busy;
                    if(closing&&!working&&!busy){paintTimer.Stop();Close();return;}
                    if(Devices.Now-watched>.5){watched=Devices.Now;WatchInstruments();WatchUpdate();}
                    if(dirty||device.Active||Devices.Now-refreshed>.45)Invalidate();
                    timerFaults=0;
                } catch(Exception ex){Fail(ex,"timer",ref timerFaults);}
                if(session.Tick!=null)session.Tick(this);
            };
        }
        static bool OnScreen(Rectangle r) {
            foreach(Screen s in Screen.AllScreens) {
                var i=Rectangle.Intersect(s.WorkingArea,r);
                if(i.Width>=200&&i.Height>=120)return true;
            }
            return false;
        }
        static string EditFace() {
            try{using(var f=new FontFamily(Theme.Face))return Theme.Face;}catch(ArgumentException){return Theme.Fallback;}
        }
        TextBox Edit(string name,float px,bool multi,bool onBand) {
            var t=new TextBox{Name=name,AccessibleName=name,BorderStyle=BorderStyle.None,Multiline=multi,Visible=false,
                Font=new Font(EditFace(),px*scale,FontStyle.Regular,GraphicsUnit.Pixel),ForeColor=Theme.Ink,BackColor=Theme.Surface};
            if(multi)t.AcceptsReturn=true;
            Controls.Add(t);return t;
        }
        void Place(TextBox t,RectangleF box,float pad,bool visible) {
            if(!visible||box.Width<24||box.Height<20){if(t.Visible)t.Visible=false;return;}
            int x=S(box.X+pad),w=S(box.Width-2*pad),hgt,y;
            if(t.Multiline){y=S(box.Y+6);hgt=S(box.Height-12);}
            else{hgt=t.PreferredHeight;y=S(box.Y)+(S(box.Height)-hgt)/2;}
            var r=new Rectangle(x,y,Math.Max(10,w),Math.Max(10,hgt));
            if(t.Bounds!=r)t.Bounds=r;
            if(!t.Visible)t.Visible=true;
        }
        void PlaceEditors() {
            if(frame==null)return;
            Place(specimen,board.SpecimenBox,9,frame.Editable);
            Place(operatorBox,board.OperatorBox,9,frame.Editable);
            Place(notes,board.NotesBox,8,true);
            // A scroll bar only once the notes are longer than the box.
            if(notes.Visible&&notes.IsHandleCreated) {
                int lines=notes.GetLineFromCharIndex(Math.Max(0,notes.TextLength))+1;
                var want=lines*notes.Font.Height>notes.ClientSize.Height+2?ScrollBars.Vertical:ScrollBars.None;
                if(notes.ScrollBars!=want){int at=notes.SelectionStart;bool focus=notes.Focused;notes.ScrollBars=want;notes.SelectionStart=at;if(focus)notes.Focus();}
            }
            Place(minutes,board.WindowBox,5,true);
        }

        ToolStripMenuItem Item(ToolStripMenuItem parent,string text,Keys keys,Action act) {
            var item=new ToolStripMenuItem(text);
            if(keys!=Keys.None)item.ShortcutKeys=keys;
            if(act!=null)item.Click+=delegate{act();dirty=true;};
            parent.DropDownItems.Add(item);return item;
        }
        void BuildMenu() {
            menu.Renderer=new ToolStripProfessionalRenderer(new MenuColors()){RoundedEdges=false};
            menu.BackColor=Theme.Surface;menu.Padding=new Padding(S(4),S(2),0,S(2));menu.Dock=DockStyle.Top;
            var file=new ToolStripMenuItem("&File");var viewMenu=new ToolStripMenuItem("&View");
            var test=new ToolStripMenuItem("&Test");var tools=new ToolStripMenuItem("T&ools");var help=new ToolStripMenuItem("&Help");
            openItem=Item(file,"&Open run…",Keys.Control|Keys.O,SelectFile);
            exportItem=Item(file,"&Export a copy",Keys.Control|Keys.E,ExportCopy);
            printItem=Item(file,"&Print report…",Keys.Control|Keys.P,PrintReport);
            file.DropDownItems.Add(new ToolStripSeparator());
            runFolderItem=Item(file,"Show this run's &folder",Keys.None,OpenRunFolder);
            Item(file,"Show the &data folder",Keys.None,OpenDataFolder);
            file.DropDownItems.Add(new ToolStripSeparator());
            Item(file,"E&xit",Keys.None,Close);

            string[] modes={"Force vs &travel","&Force vs time","Tra&vel vs time"};
            for(int i=0;i<3;i++){int m=i;modeItems[i]=Item(viewMenu,modes[i],Keys.F2+i,delegate{view.Mode=m;});}
            viewMenu.DropDownItems.Add(new ToolStripSeparator());
            Item(viewMenu,"&Whole run",Keys.None,delegate{Act(ActionId.All);}).ShortcutKeyDisplayString="Home";
            holdItem=Item(viewMenu,"&Hold the view",Keys.None,delegate{Act(ActionId.Hold);});holdItem.ShortcutKeyDisplayString="Space";
            zeroItem=Item(viewMenu,"Always include &zero force",Keys.None,delegate{view.Zero=!view.Zero;});
            meanItem=Item(viewMenu,"Show the moving &mean",Keys.None,delegate{view.Mean=!view.Mean;});
            viewMenu.DropDownItems.Add(new ToolStripSeparator());
            measuredItem=Item(viewMenu,"Travel measured by the &controller",Keys.None,delegate{view.Speed=false;});
            speedItem=Item(viewMenu,"Travel from crosshead &speed",Keys.None,UseSpeed);

            startItem=Item(test,"&Start run",Keys.F5,delegate{Act(ActionId.Start);});
            test.DropDownItems.Add(new ToolStripSeparator());
            setupItem=Item(test,"Test set&up…",Keys.F6,Setup);
            columnsItem=Item(test,"Data &columns…",Keys.None,Columns);

            var written=new ToolStripMenuItem("&Files written when a run stops");
            csvItem=Item(written,"Measurement &table (CSV)",Keys.None,delegate{settings.Out.Csv=!settings.Out.Csv;});
            workbookItem=Item(written,"&Excel workbook",Keys.None,delegate{settings.Out.Workbook=!settings.Out.Workbook;});
            reportItem=Item(written,"One-page &report (PDF)",Keys.None,delegate{settings.Out.Report=!settings.Out.Report;});
            instrumentsItem=Item(tools,"&Instruments…",Keys.None,Instruments);
            tools.DropDownItems.Add(new ToolStripSeparator());
            tools.DropDownItems.Add(written);
            Item(tools,"Change the &data folder…",Keys.None,ChooseFolder);
            tools.DropDownItems.Add(new ToolStripSeparator());
            recoverItem=Item(tools,"&Look for interrupted recordings",Keys.None,delegate{FindInterrupted(true);});

            Item(help,"&Quick start",Keys.F1,ShowHelp);
            Item(help,"&Connection details",Keys.None,ConnectionDetails);
            Item(help,"Show the fault &log",Keys.None,OpenLog);
            help.DropDownItems.Add(new ToolStripSeparator());
            updateItem=Item(help,"Check for &updates",Keys.None,CheckUpdates);
            lookItem=Item(help,"Look for updates when "+App.Name+" &starts",Keys.None,delegate{settings.UpdateCheck=!settings.UpdateCheck;settings.Save();});
            installItem=Item(help,"&Install on this computer",Keys.None,InstallHere);
            help.DropDownItems.Add(new ToolStripSeparator());
            Item(help,"&About "+App.Name,Keys.None,delegate{using(var a=new AboutForm(device.Folder))a.ShowDialog(this);});

            EventHandler refresh=delegate {
                Run r=Displayed();bool idle=!device.Busy&&!working;
                startItem.Text=device.Active?"&Stop run":"&Start run";
                startItem.Enabled=!working&&!device.Finishing&&!device.Starting&&(device.Active||device.Gauge.Healthy);
                openItem.Enabled=idle;exportItem.Enabled=idle&&r!=null;printItem.Enabled=idle&&r!=null;
                runFolderItem.Enabled=r!=null&&RunFolder(r)!="";
                setupItem.Enabled=idle;columnsItem.Enabled=idle;recoverItem.Enabled=idle;instrumentsItem.Enabled=idle;
                updateItem.Enabled=idle;lookItem.Checked=settings.UpdateCheck;
                string doing;installItem.Visible=Installer.Offer(Updater.Self(),out doing)!="";installItem.Enabled=idle;
                for(int i=0;i<3;i++)modeItems[i].Checked=view.Mode==i;
                holdItem.Checked=view.Held;holdItem.Enabled=r!=null;zeroItem.Checked=view.Zero;meanItem.Checked=view.Mean;
                measuredItem.Checked=!view.Speed;speedItem.Checked=view.Speed;
                csvItem.Checked=settings.Out.Csv;workbookItem.Checked=settings.Out.Workbook;reportItem.Checked=settings.Out.Report;
            };
            foreach(var top in new[]{file,viewMenu,test,tools,help}){top.DropDownOpening+=refresh;menu.Items.Add(top);}
            menu.MenuActivate+=refresh;
            Controls.Add(menu);MainMenuStrip=menu;
        }

        Run Displayed(){Run r=device.Current;return r!=null&&r.Count>0?r:null;}
        static string RunFolder(Run r) {
            if(r.Dir!=""&&Directory.Exists(r.Dir))return r.Dir;
            if(r.Source!=""){string d=Path.GetDirectoryName(r.Source);if(Directory.Exists(d))return d;}
            return "";
        }
        bool CanSave(Run r){return r!=null&&r.Dir!=""&&Directory.Exists(r.Dir);}
        bool Changed(Run r){return r!=null&&!device.Busy&&(session.AnalysisDirty||notes.Text!=session.SavedNotes);}
        void SetNotes(string text,bool saved=true) {
            loadingNotes=true;notes.Text=(text??"").Replace("\r\n","\n").Replace("\n","\r\n");loadingNotes=false;
            if(saved)session.SavedNotes=notes.Text;
        }
        void ResetMinutes(){minutes.Text=Format.N(view.Minutes);editing=false;}
        void ApplyMinutes() {
            if(!editing)return;
            double n;
            if(Format.Num(minutes.Text.Replace(',','.'),out n)&&n>=.001&&n<=100000){view.Minutes=n;view.Held=false;view.All=false;}
            else device.Status="Enter a time window between 0.001 and 100000 minutes.";
            ResetMinutes();dirty=true;
        }
        // The first notice is the one on screen. An offer to update or install goes behind the
        // others, so it never hides a message about a run or an instrument.
        void Push(Notice n) {
            int at=n.Low?-1:notices.FindIndex(x=>x.Low);
            if(at<0)notices.Add(n);else notices.Insert(at,n);
            dirty=true;
        }
        void OpenLog(){OpenFolder(Faults.Folder);}
        void OpenFolder(string path) {
            try{Directory.CreateDirectory(path);Process.Start("explorer.exe","\""+path+"\"");}
            catch(Exception e){device.Status=e.Message;}
        }
        void OpenDataFolder(){OpenFolder(device.Folder);}
        void OpenRunFolder(){Run r=Displayed();if(r!=null&&RunFolder(r)!="")OpenFolder(RunFolder(r));}

        void RunFinished() {
            Run r=device.Current;
            session.AnalysisDirty=false;session.SavedNotes=notes.Text;
            if(r==null||r.Count==0)return;
            // The run's files hold what had been typed when saving began. Anything typed since is a change.
            session.SavedNotes=(r.Info.Notes??"").Replace("\r\n","\n").Replace("\n","\r\n");
            string next=RunInfo.Next(specimen.Text);
            if(next!=specimen.Text&&specimen.Text.Trim()==r.Info.Specimen)specimen.Text=next;
            string said=(r.Note+" "+r.Problems).Trim();
            if(said!="")Push(new Notice{Text=said});
            dirty=true;
        }
        // A fault while drawing or on the timer must not leave a dead window or fill the log.
        // It is logged, and after three in a row the window is replaced. The recording is not involved.
        void Fail(Exception ex,string where,ref int count) {
            Faults.Log(ex,where);
            if(++count<3||forced)return;
            forced=true;session.Reopen=true;
            session.Notice="The window restarted after an internal error. "+(device.Active?"The recording was not interrupted. ":"")+"The details are in the fault log.";
            try{if(IsHandleCreated)BeginInvoke(new Action(Close));}catch(InvalidOperationException){}
        }
        // Before the run on screen is replaced: offer to save what was changed in it.
        // mustSave: what follows closes the program, so a save that fails stops it. Its message is then on screen.
        void BeforeLeaving(Action then,Action cancelled=null,bool mustSave=false) {
            Run shown=Displayed();
            if(!Changed(shown)||!CanSave(shown)||session.Hidden){then();return;}
            var answer=MessageBox.Show(this,"Save the changes to "+Path.GetFileName(shown.Dir)+" first?",App.Name,MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
            if(answer==DialogResult.Yes)SaveChanges(mustSave?(Action)delegate{if(Changed(Displayed())){if(cancelled!=null)cancelled();}else then();}:then);
            else if(answer==DialogResult.No)then();
            else if(cancelled!=null)cancelled();
        }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            if(forced||restarting){Remember();base.OnFormClosing(e);return;}
            if(e.CloseReason==CloseReason.UserClosing && !closing && !device.Busy && !working && !session.Hidden) {
                Run shown=Displayed();
                if(Changed(shown)&&CanSave(shown)) {
                    var answer=MessageBox.Show(this,"Save the changes to "+Path.GetFileName(shown.Dir)+" before closing?",App.Name,MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
                    if(answer==DialogResult.Cancel){e.Cancel=true;base.OnFormClosing(e);return;}
                    if(answer==DialogResult.Yes) {
                        // The timer closes the window when the save is done. If a file could not be written the window stays, with the message.
                        SaveChanges(delegate{if(Changed(Displayed()))closing=false;});
                        closing=true;e.Cancel=true;base.OnFormClosing(e);return;
                    }
                }
            }
            if(e.CloseReason==CloseReason.UserClosing && !closing && (device.Busy||working)) {
                if(device.Active && !session.Hidden) {
                    var answer=MessageBox.Show(this,"A recording is in progress.\n\nStop it, save the run and close "+App.Name+"?",App.Name,
                        MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
                    if(answer!=DialogResult.OK){e.Cancel=true;base.OnFormClosing(e);return;}
                }
                closing=true;device.Stop=true;e.Cancel=true;
            } else if(e.CloseReason==CloseReason.UserClosing && closing && (device.Busy||working))e.Cancel=true;
            if(!e.Cancel)Remember();
            base.OnFormClosing(e);
        }
        void Remember() {
            if(session.Hidden)return;
            settings.Maximized=WindowState==FormWindowState.Maximized;
            var b=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
            if(b.Width>0){settings.X=b.X;settings.Y=b.Y;settings.W=b.Width;settings.H=b.Height;}
        }
        protected override void Dispose(bool disposing) {
            if(disposing){paintTimer.Dispose();tip.Dispose();Menus.Release();}
            base.Dispose(disposing);
        }
        protected override void OnResize(EventArgs e){base.OnResize(e);dirty=true;}

        string SetupText(Options o) {
            string travel=o.Speed==0?"No travel calculation":"Crosshead speed "+Format.N(o.Speed,"0.####")+" mm/min"+(o.Delay>0?" from "+Format.N(o.Delay)+" s":"");
            return travel+". First drop: "+new[]{"either direction","compression","tension"}[o.Direction]+", "+o.Window+"-point mean, "+
                Format.N(o.Drop)+" N and "+Format.N(o.Percent)+"%"+(o.Reload?", then renewed loading":"")+".";
        }
        static string Shorten(string path) {
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if(home!=""&&path.StartsWith(home,StringComparison.OrdinalIgnoreCase))path=path.Substring(home.Length).TrimStart('\\');
            return path;
        }
        void BuildFrame() {
            Run r=device.Current;Snapshot data;
            int width=Math.Max(200,(int)(ClientSize.Width/scale-Dashboard.PanelW-90));
            var f=new Frame{View=view};
            lock(device.Gate) {
                data=plot.Get(r,options,view,width);
                if(r!=null&&r.Count>0) {
                    f.Shown=r.Info.Copy();
                    var parts=new List<string>();
                    if(r.Info.Operator.Trim()!="")parts.Add(r.Info.Operator.Trim());
                    if(r.Info.Started!=DateTime.MinValue)parts.Add(r.Info.Started.ToString("d MMM yyyy HH:mm",Format.Inv));
                    parts.Add(Format.Clock(r.End)+", "+r.Count.ToString("N0",Format.Inv)+" readings");
                    f.RunLine=String.Join("  ·  ",parts);
                }
                f.SetupLine=SetupText(r!=null&&r.Count>0&&!device.Active?r.Opt:options);
                if(r!=null){f.Specimen=r.Info.Specimen;f.Operator=r.Info.Operator;}
            }
            data.Gauge=device.Gauge.Display;data.GaugeOk=device.Gauge.Healthy;
            // With gauges that can be changed, the band says which one is answering.
            if(data.GaugeOk){GaugeId answering=device.Using;if(answering!=null&&answering.Model!="")data.Gauge=answering.Model+" · "+data.Gauge;}
            data.LiveDigits=device.LiveDigits;
            data.Panel=device.Panel.Display;data.PanelOk=device.Panel.Healthy;
            lock(device.Gauge)data.GaugeNow=device.Gauge.Healthy?device.Gauge.Last:double.NaN;
            lock(device.Panel)data.PanelNow=device.Panel.Healthy?device.Panel.Last:double.NaN;
            data.Busy=working||device.Finishing;data.Active=device.Active;data.Starting=device.Starting;
            f.Data=data;f.Editable=!device.Busy;
            string status=device.Status;
            if(data.Active&&!data.Busy&&!data.Starting) {
                status=!data.PanelOk?"Recording force. Waiting for travel replies from the controller.":
                    data.TravelCount>0?"Recording. "+data.TravelCount.ToString("N0",Format.Inv)+" travel replies.":"Recording.";
            }
            if(closing)status="Finishing the run and releasing both ports.";
            f.Status=status;f.Folder=Shorten(device.Folder);
            if(notices.Count>0){var n=notices[0];f.NoticeText=n.Text;f.NoticeA=n.A;f.NoticeB=n.B;}
            Run shown=Displayed();
            f.NotesDirty=Changed(shown);f.CanSaveNotes=CanSave(shown)&&!working;
            frame=f;
            string title=(device.Active?"Recording ":"")+(shown!=null&&shown.Info.Specimen.Trim()!=""?shown.Info.Specimen.Trim()+" - ":device.Active?"- ":"")+App.Name;
            if(Text!=title)Text=title;
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            if(device==null||ClientSize.Width<300||ClientSize.Height<250)return;
            // An exception that leaves OnPaint makes Windows Forms stop painting the window for good.
            try {
                BuildFrame();
                e.Graphics.ScaleTransform(scale,scale);
                var canvas=new Canvas(e.Graphics,scale);
                board.Paint(canvas,Top0,ClientSize.Width/scale,ClientSize.Height/scale,frame);
                refreshed=Devices.Now;dirty=false;
                PlaceEditors();
                paintFaults=0;
            } catch(Exception ex){refreshed=Devices.Now;Fail(ex,"painting",ref paintFaults);}
        }

        void ProcessFile(string status,Func<Action> operation) {
            if(working||device.Active||closing)return;
            working=true;device.Status=status;dirty=true;
            var worker=new Thread(new ThreadStart(delegate {
                Action done;
                try{done=operation();}
                catch(Exception e) {
                    string message=e.Message;
                    done=delegate{device.Status=message;Push(new Notice{Text=message});};
                }
                try {
                    if(!IsDisposed&&IsHandleCreated)BeginInvoke(new Action(delegate{working=false;done();dirty=true;}));
                } catch(InvalidOperationException){}
            }));
            worker.Name="BenchTrace file task";worker.IsBackground=true;worker.Start();
        }
        void Present(Run data,string status) {
            device.Current=data;SetNotes(data.Info.Notes);session.AnalysisDirty=false;
            view.Held=false;view.All=true;
            view.Speed=data.Positions.Count==0&&data.Opt.Speed!=0;
            view.Mode=data.Positions.Count>0||view.Speed?0:1;
            device.Status=status;
        }
        public void LoadRun(string name) {
            if(name==""||device.Busy||working)return;
            Options o=options.Copy();
            ProcessFile("Reading "+Path.GetFileName(name),delegate {
                var data=Files.Load(name,o);
                data.Opt.Show=(bool[])o.Show.Clone();
                if(String.Equals(Path.GetFileName(name),Files.RawName,StringComparison.OrdinalIgnoreCase))data.Dir=Path.GetDirectoryName(name);
                return delegate{Present(data,"Opened "+(data.Dir!=""?Path.GetFileName(data.Dir):Path.GetFileName(name)));};
            });
        }
        void SelectFile() {
            if(device.Busy||working)return;
            BeforeLeaving(delegate {
                using(var open=new OpenFileDialog()) {
                    open.Title="Open a run: choose its Raw force.csv";
                    open.Filter="Run data (Raw force.csv, Force Trace CSV)|*.csv";
                    open.InitialDirectory=device.Folder;open.RestoreDirectory=true;
                    if(open.ShowDialog(this)==DialogResult.OK)LoadRun(open.FileName);
                }
            });
        }
        void ExportCopy() {
            Run r=Displayed();
            if(r==null||working||device.Busy)return;
            string text=notes.Text;var outs=settings.Out.Copy();string parent=device.Folder;
            ProcessFile("Writing a copy",delegate {
                lock(device.Gate)r.Info.Notes=text;
                string dir=Recorder.Folder(parent,r.Info.Label+" copy");
                Files.Export(r,dir,outs);
                string problem=r.Problems;
                return delegate {
                    device.Status="Copy written to "+Path.GetFileName(dir);
                    if(problem!="")Push(new Notice{Text=problem});
                };
            });
        }
        void SaveChanges(Action then) {
            Run r=Displayed();
            if(!CanSave(r)||working||device.Busy){if(then!=null)then();return;}
            string text=notes.Text;var outs=settings.Out.Copy();
            ProcessFile("Saving changes to "+Path.GetFileName(r.Dir),delegate {
                // A file that cannot be written must not stop what comes next, such as the start of a run.
                string problem="";
                try{lock(device.Gate)r.Info.Notes=text;Files.Export(r,r.Dir,outs);problem=r.Problems;}
                catch(Exception e){problem=e.Message;}
                return delegate {
                    if(problem=="") {
                        session.SavedNotes=text;session.AnalysisDirty=false;
                        device.Status="Saved changes to "+Path.GetFileName(r.Dir);
                    } else Push(new Notice{Text="The changes to "+Path.GetFileName(r.Dir)+" were not all saved. "+problem});
                    if(then!=null)then();
                };
            });
        }
        void PrintReport() {
            Run r=Displayed();
            if(r==null||working||device.Busy)return;
            try{lock(device.Gate)r.Info.Notes=notes.Text;Report.Print(r,this);}
            catch(Exception e){Push(new Notice{Text="The report was not printed: "+e.Message});}
        }
        void ChooseFolder() {
            if(device.Busy||working)return;
            using(var pick=new FolderBrowserDialog()) {
                pick.Description="Choose the folder where "+App.Name+" saves recordings.";
                pick.SelectedPath=Directory.Exists(device.Folder)?device.Folder:Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                pick.ShowNewFolderButton=true;
                if(pick.ShowDialog(this)!=DialogResult.OK)return;
                try {
                    string probe=Path.Combine(pick.SelectedPath,"BenchTrace write check.tmp");
                    File.WriteAllText(probe,"");File.Delete(probe);
                } catch(Exception e) {
                    Push(new Notice{Text="That folder cannot be written to: "+e.Message});return;
                }
                settings.DataFolder=pick.SelectedPath;device.Folder=pick.SelectedPath;settings.Save();
                device.Status="Recordings are now saved in "+pick.SelectedPath;
                FindInterrupted();
            }
        }
        void Setup() {
            if(working||device.Busy)return;
            // With a finished run on screen the dialog shows that run's own settings, so OK
            // cannot swap in values the run was never recorded with.
            Run basis=Displayed();
            using(var form=new SetupForm(basis!=null?basis.Opt:options,settings.SpeedUnit,basis!=null,basis==null||basis.Source=="")) {
                if(form.ShowDialog(this)!=DialogResult.OK)return;
                var next=form.Result;next.Show=(bool[])options.Show.Clone();
                settings.SpeedUnit=form.Unit;
                if(basis==null||form.ForNext)options=next;
                Run r=Displayed();
                if(r!=null){lock(device.Gate)r.Recalculate(next);session.AnalysisDirty=true;}
                Options now=r!=null?next:options;
                if(now.Speed==0)view.Speed=false;
                if(now.Speed!=0 && (r==null?!device.Panel.Healthy:r.Positions.Count==0)){view.Speed=true;view.Mode=0;}
                device.Status=r==null?"Setup applied to the next run.":
                    "Analysis updated. Select Save changes to write it into the run."+(form.ForNext?"":" The settings for new runs were not changed.");
                settings.Save();
            }
        }
        void Columns() {
            if(working||device.Busy)return;
            using(var form=new ColumnsForm(options)) {
                if(form.ShowDialog(this)!=DialogResult.OK)return;
                options.Show=form.Result;
                Run r=Displayed();
                if(r!=null){lock(device.Gate)r.Opt.Show=(bool[])form.Result.Clone();session.AnalysisDirty=true;}
                settings.Save();
            }
        }
        // The settings that apply to what is on screen: the displayed run's own, or those for the next run.
        Options Current(){Run r=Displayed();return r!=null?r.Opt:options;}
        void UseSpeed() {
            if(Current().Speed==0)Setup();
            if(Current().Speed!=0)view.Speed=true;
        }
        void SourceMenu() {
            var list=Menus.Own(new ContextMenuStrip{ShowCheckMargin=true,ShowImageMargin=false,Renderer=menu.Renderer});
            var measured=new ToolStripMenuItem("Measured by the controller"){Checked=!view.Speed};
            double speed=Current().Speed;
            var calc=new ToolStripMenuItem(speed==0?"From crosshead speed…":"From crosshead speed ("+Format.N(speed,"0.####")+" mm/min)"){Checked=view.Speed};
            measured.Click+=delegate{view.Speed=false;dirty=true;};
            calc.Enabled=speed!=0||(!device.Busy&&!working);
            // Open the setup dialog only after the menu has finished closing.
            calc.Click+=delegate {
                if(IsDisposed||!IsHandleCreated)return;
                BeginInvoke(new Action(delegate{UseSpeed();dirty=true;}));
            };
            list.Items.Add(measured);list.Items.Add(calc);
            RectangleF at=board.Available(ActionId.Source)?TargetBox(ActionId.Source):new RectangleF(200,Top0+100,10,10);
            list.Show(this,new System.Drawing.Point(S(at.Left),S(at.Bottom+2)));
        }
        RectangleF TargetBox(ActionId id){return board.Box(id);}
        void ShowHelp(){using(var h=new HelpForm())h.ShowDialog(this);}
        public string NoticeText {get{return notices.Count>0?notices[0].Text:"";}}
        // A newer version is offered once per window, and not while a run is recording or saving.
        void WatchUpdate() {
            // The program this one replaced can only be deleted once it has stopped running.
            if(tidy>0){tidy--;if(Updater.CleanUp(Updater.Self()))tidy=0;}
            Release r=session.Offer;
            if(r==null||offered||device.Busy||working)return;
            offered=true;
            notices.RemoveAll(n=>n.Key=="update");
            Push(new Notice{Key="update",Low=true,Text=App.Name+" "+r.Version+" is available."+(r.Notes!=""?" "+r.Notes:""),A="Update now",B="Later",NeedsIdle=true,
                OnA=delegate{UpdateNow(r);}});
        }
        void CheckUpdates() {
            if(working||device.Busy)return;
            ProcessFile("Looking for a newer version",delegate {
                Release r;
                try{r=Updater.Latest();}
                catch(Exception e){string why=e.Message;return delegate{device.Status="Could not look for a newer version. "+why;};}
                return delegate {
                    if(!Updater.Newer(r)){device.Status="This is the newest version, "+App.Version+".";return;}
                    session.Offer=r;offered=false;WatchUpdate();
                    device.Status=App.Name+" "+r.Version+" is available.";
                };
            });
        }
        // Downloads the new program beside this one and checks it. Then, once anything typed in
        // the meantime has been saved, it is given this program's name and the window closes.
        // The entry point starts the new program and waits to see it come up.
        void UpdateNow(Release r) {
            if(working||device.Busy||closing){offered=false;return;}
            string program=Updater.Self();
            tidy=0;     // tidying up must not take the download that is about to be made
            ProcessFile("Downloading "+App.Name+" "+r.Version,delegate {
                try{Updater.Stage(r,program);}
                catch(Exception e){string why=e.Message;return delegate{device.Status="";Push(new Notice{Text="The update was not installed. "+why});};}
                return delegate {
                    // Not used after all: the offer comes back.
                    Action stop=delegate{Updater.Discard(program);offered=false;device.Status="";};
                    if(closing||device.Busy){stop();return;}
                    BeforeLeaving(delegate {
                        if(closing||device.Busy||working){stop();return;}
                        try{Updater.Swap(program,program+".new");}
                        catch(Exception e){Updater.Discard(program);device.Status="";Push(new Notice{Text="The update could not be put in place. "+e.Message});return;}
                        device.Status="Starting "+App.Name+" "+r.Version+".";
                        CloseFor(program);
                    },stop,true);
                };
            });
        }
        // Closes the window so that the entry point can start the given program. The run on screen is opened again there.
        void CloseFor(string program) {
            Run shown=Displayed();
            session.Open=shown==null?"":shown.Source!=""?shown.Source:shown.Dir!=""?Path.Combine(shown.Dir,Files.RawName):"";
            session.Restart=program;restarting=true;
            Close();
        }
        // A copy that is not the installed one says so, unless it is meant to run where it is or was told not to ask.
        void OfferInstall() {
            if(!settings.InstallOffer||device.Busy)return;
            string action,text=Installer.Offer(Updater.Self(),out action);
            if(text!="")Push(new Notice{Low=true,Text=text+" It is running from "+Shorten(Path.GetDirectoryName(Updater.Self()))+".",A=action,B="Do not ask again",NeedsIdle=true,
                OnA=InstallHere,OnB=delegate{settings.InstallOffer=false;settings.Save();}});
        }
        void InstallHere() {
            if(working||device.Busy||closing)return;
            BeforeLeaving(delegate {
                if(closing||device.Busy||working)return;
                try{Installer.InstallSelf(Updater.Self());}
                catch(Exception e){Push(new Notice{Text=App.Name+" could not be installed. "+e.Message});return;}
                CloseFor(Installer.Program);
            },null,true);
        }
        void Instruments() {
            if(working||device.Busy)return;
            using(var form=new InstrumentsForm(device.Known,delegate{return device.Present;})) {
                if(form.ShowDialog(this)!=DialogResult.OK)return;
                int before=device.Known.Version;
                form.Apply();
                if(device.Known.Version!=before)device.Status="Instruments changed.";
            }
        }
        // Saves a change of instruments, passes on what the instrument threads have to say, and
        // asks once about each connected Mark-10 device that has no role. Nothing is sent to such a device.
        void WatchInstruments() {
            int version=device.Known.Version;
            if(version!=rosterVersion){rosterVersion=version;settings.Save();dirty=true;}
            // Two gauges at once: neither is used, and the bar says why for as long as it is so.
            bool two=device.Gauge.Label=="Two gauges";
            if(two&&!toldTwo) {
                Push(new Notice{Key="two",Text=device.Gauge.Detail});
                // The status bar must not go on naming a gauge that is no longer in use.
                if(device.Status.StartsWith("The force gauge is now")||device.Status.StartsWith("Reading the new gauge"))device.Status="";
            }
            if(!two&&notices.RemoveAll(n=>n.Key=="two")>0)dirty=true;
            toldTwo=two;
            if(awaited!="") {
                GaugeId g=device.Known.Gauge(awaited);
                if(g==null||two){if(two)device.Status="";awaited="";}
                else if(g.Proven){device.Status=g.Model!=""?"The force gauge is now "+g.Name+".":"";awaited="";dirty=true;}
            }
            // A gauge that cannot report its model is named by the user, once. If it is taken off
            // the list and added again, the question is asked again.
            named.RemoveWhere(u=>!Unnamed(u));
            bool gone=false;
            foreach(Notice n in notices.ToArray())if(n.Key.StartsWith("name:")&&!Unnamed(n.Key.Substring(5))){notices.Remove(n);gone=true;}
            if(gone)dirty=true;
            foreach(GaugeId g in device.Known.Gauges()) {
                if(!g.Basic||g.Model!=""||!named.Add(g.Usb))continue;
                string id=g.Usb;
                Push(new Notice{Key="name:"+id,Text="The gauge with serial "+id+" cannot report its model. Enter it, so that runs name the gauge.",A="Enter the model",NeedsIdle=true,
                    OnA=delegate{NameGauge(id);}});
            }
            string note;
            while((note=device.TakeNote())!=null)Push(new Notice{Text=note,A="Instruments…",OnA=Instruments,NeedsIdle=true});
            var fresh=device.Unassigned();
            if(notices.RemoveAll(n=>n.Key.StartsWith("new:")&&!fresh.Contains(n.Key.Substring(4)))>0)dirty=true;
            asked.RemoveWhere(usb=>!fresh.Contains(usb));
            foreach(string usb in fresh) {
                if(!asked.Add(usb))continue;
                string id=usb;
                Push(new Notice{Key="new:"+id,Text="New Mark-10 device, serial "+id+". Is it a force gauge?",
                    A="Use as the force gauge",B="Not a gauge",NeedsIdle=true,
                    OnA=delegate{UseAsGauge(id);},OnB=delegate{device.Known.Set(id,Role.NotUsed);}});
            }
        }
        bool Unnamed(string usb){GaugeId g=device.Known.Gauge(usb);return g!=null&&g.Basic&&g.Model=="";}
        void NameGauge(string usb) {
            GaugeId g=device.Known.Gauge(usb);
            if(g==null||!g.Basic||g.Named)return;
            string typed=ModelForm.Ask(this,usb,g.Model);
            // Backed out: ask again at the next look, so the question is not lost.
            if(typed==null){named.Remove(usb);return;}
            device.Known.Name(usb,typed);
            device.Status="The force gauge is now "+typed+" "+g.Serial+".";
        }
        void UseAsGauge(string usb) {
            // Declined: ask again at the next look, so the question is not lost.
            if(!InstrumentsForm.Confirm(this,usb)){asked.Remove(usb);return;}
            device.Known.Set(usb,Role.Gauge);awaited=usb;
            device.Status="Reading the new gauge.";
        }
        void ConnectionDetails() {
            MessageBox.Show(this,"Gauge\n"+device.Gauge.Detail+"\n\nTravel controller\n"+device.Panel.Detail,App.Name+" connections",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
        void FindInterrupted(bool report=false) {
            string folder=device.Folder;Run current=device.Current;string except=device.Busy&&current!=null?current.Dir:"";
            var worker=new Thread(new ThreadStart(delegate {
                var found=Files.Interrupted(folder,except);
                try {
                    if(!IsDisposed&&IsHandleCreated)BeginInvoke(new Action(delegate {
                        notices.RemoveAll(n=>n.A=="Rebuild the tables");
                        if(found.Count==0){if(report)device.Status="No interrupted recordings in the data folder.";dirty=true;return;}
                        string what=found.Count==1?"The recording \""+Path.GetFileName(found[0])+"\" was cut off before its tables were written.":
                            found.Count+" recordings were cut off before their tables were written.";
                        Push(new Notice{Text=what,A="Rebuild the tables",B="Keep raw logs only",NeedsIdle=true,
                            OnA=delegate{Recover(found);},OnB=delegate{foreach(string d in found)Files.SkipRecovery(d);}});
                    }));
                } catch(InvalidOperationException){}
            }));
            worker.IsBackground=true;worker.Name="BenchTrace folder check";worker.Start();
        }
        void Recover(List<string> folders) {
            if(device.Busy||working)return;
            // If the user backs out, look again so the notice comes back.
            BeforeLeaving(delegate{RecoverNow(folders);},delegate{FindInterrupted();});
        }
        void RecoverNow(List<string> folders) {
            Options o=options.Copy();var outs=settings.Out.Copy();
            ProcessFile("Rebuilding tables from the raw logs",delegate {
                Run last=null;int done=0;string problem="";
                foreach(string dir in folders) {
                    try{last=Files.Recover(dir,o,outs);done++;}
                    catch(Exception e){problem=Path.GetFileName(dir)+": "+e.Message;}
                }
                return delegate {
                    if(last!=null)Present(last,"Rebuilt the tables for "+done+(done==1?" recording.":" recordings."));
                    if(problem!="")Push(new Notice{Text="One recording could not be rebuilt. "+problem});
                };
            });
        }
        void Start() {
            if(device.Active){device.Stop=true;return;}
            if(working||closing||device.Busy||!device.Gauge.Healthy)return;
            Run shown=Displayed();
            if(Changed(shown)&&CanSave(shown)){SaveChanges(StartNow);return;}
            StartNow();
        }
        void StartNow() {
            if(closing||device.Busy||!device.Gauge.Healthy)return;
            Run shown=Displayed();
            var info=new RunInfo{Specimen=specimen.Text.Trim(),Operator=operatorBox.Text.Trim()};
            if(shown==null)info.Notes=notes.Text;else SetNotes("");
            session.SavedNotes=notes.Text;session.AnalysisDirty=false;
            view.Held=false;
            if(view.Speed&&options.Speed==0)view.Speed=false;
            if(!device.Panel.Healthy&&options.Speed==0&&view.Mode!=1)view.Mode=1;
            device.Begin(options,info,settings.Out);
            settings.Save();
        }
        // Every action on the drawn surface comes through here, from the mouse, the menu or a test.
        public void Act(ActionId id) {
            if(closing||frame==null)return;
            switch(id) {
                case ActionId.Start:Start();break;
                case ActionId.Folder:OpenDataFolder();break;
                case ActionId.Gauge:case ActionId.Panel:ConnectionDetails();break;
                case ActionId.Setup:Setup();break;
                case ActionId.SaveNotes:SaveChanges(null);break;
                case ActionId.Source:SourceMenu();break;
                case ActionId.Hold:
                    if(frame.Data.Count==0)break;
                    if(view.Held)view.Held=false;else view.Hold(frame.Data);break;
                case ActionId.All:view.All=view.Held||!view.All;view.Held=false;break;
                case ActionId.Fx:case ActionId.Ft:case ActionId.Xt:view.Mode=(int)id-(int)ActionId.Fx;break;
                case ActionId.NoticeA:case ActionId.NoticeB:case ActionId.NoticeClose:
                    if(notices.Count==0)break;
                    var n=notices[0];
                    Action act=id==ActionId.NoticeA?n.OnA:id==ActionId.NoticeB?n.OnB:null;
                    if(act!=null&&n.NeedsIdle&&(device.Busy||working)){device.Status="That has to wait until the run is saved.";break;}
                    notices.RemoveAt(0);
                    if(act!=null)act();
                    break;
            }
            dirty=true;
        }
        PointF Loc(MouseEventArgs e){return new PointF(e.X/scale,e.Y/scale);}
        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left||frame==null)return;
            ActiveControl=null;ApplyMinutes();
            board.Pointer=Loc(e);board.Pressed=board.Hit(board.Pointer);
            pan=board.Pressed==ActionId.None&&board.Plot.Contains(board.Pointer)&&frame.Data.Count>0;
            if(pan){downX=board.Pointer.X;downLeft=frame.Data.Left;downWidth=frame.Data.Right-frame.Data.Left;Capture=true;}
            dirty=true;
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);board.Pointer=Loc(e);
            if(pan&&(e.Button&MouseButtons.Left)!=0&&Math.Abs(board.Pointer.X-downX)>2) {
                if(!board.Dragging){board.Dragging=true;if(!view.Held)view.Hold(frame.Data);}
                view.Bounds(downLeft+(downX-board.Pointer.X)/board.Plot.Width*downWidth,downWidth);
            }
            ActionId over=board.Dragging?ActionId.None:board.Hit(board.Pointer);
            Cursor=board.Dragging?Cursors.SizeWE:over!=ActionId.None?Cursors.Hand:board.Plot.Contains(board.Pointer)&&frame!=null&&frame.Data.Count>0?Cursors.Cross:Cursors.Default;
            if(over!=hovered){hovered=over;tip.SetToolTip(this,board.Tip(over));}
            dirty=true;
        }
        protected override void OnMouseLeave(EventArgs e) {
            base.OnMouseLeave(e);board.Pointer=new PointF(-1,-1);
            if(hovered!=ActionId.None){hovered=ActionId.None;tip.SetToolTip(this,"");}
            dirty=true;
        }
        protected override void OnMouseUp(MouseEventArgs e) {
            base.OnMouseUp(e);if(e.Button!=MouseButtons.Left)return;
            board.Dragging=false;pan=false;Capture=false;
            var clicked=board.Pressed;board.Pressed=ActionId.None;
            if(clicked!=ActionId.None&&clicked==board.Hit(Loc(e)))Act(clicked);
            dirty=true;
        }
        protected override void OnMouseWheel(MouseEventArgs e) {
            base.OnMouseWheel(e);var p=Loc(e);
            if(frame!=null&&frame.Data.Count>0&&board.Plot.Contains(p)) {
                view.Zoom(frame.Data,view.Mode==0?.5:(p.X-board.Plot.Left)/board.Plot.Width,e.Delta);
                dirty=true;
            }
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key) {
            bool typing=ActiveControl is TextBoxBase;
            if(!typing) {
                if(key==Keys.Space){Act(ActionId.Hold);return true;}
                if(key==Keys.Home){view.Held=false;view.All=true;dirty=true;return true;}
                if(key==Keys.Escape){view.Held=false;dirty=true;return true;}
            }
            return base.ProcessCmdKey(ref msg,key);
        }
    }

    // The quick start, drawn from the copy built into the program in the program's own lettering.
    sealed class HelpForm:Form {
        sealed class Page:Panel {
            public Page(){SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);TabStop=true;}
        }
        readonly Page page=new Page();
        readonly string[] lines;
        readonly float k;
        public int Lines {get{return lines.Length;}}
        protected override bool ShowWithoutActivation {get{return Quiet.On;}}
        public HelpForm() {
            Text=App.Name+" quick start";Font=SystemFonts.MessageBoxFont;
            AutoScaleDimensions=new SizeF(96F,96F);AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(720,660);MinimumSize=new Size(420,320);
            StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;MinimizeBox=false;ShowIcon=false;
            using(Graphics screen=Graphics.FromHwnd(IntPtr.Zero))k=screen.DpiX/96f;
            string text="# "+App.Name+"\n\nThe quick start is not built into this copy of the program.";
            try {
                using(Stream s=Assembly.GetExecutingAssembly().GetManifestResourceStream("QuickStart.md"))
                    if(s!=null)using(var r=new StreamReader(s,System.Text.Encoding.UTF8))text=r.ReadToEnd();
            } catch(IOException){}
            lines=text.Replace("\r","").Split('\n');
            page.Dock=DockStyle.Fill;page.BackColor=Theme.Surface;page.AutoScroll=true;
            page.Paint+=delegate(object o,PaintEventArgs e) {
                e.Graphics.TranslateTransform(0,page.AutoScrollPosition.Y);
                e.Graphics.ScaleTransform(k,k);
                Write(new Canvas(e.Graphics,k),page.ClientSize.Width/k,true);
            };
            page.Resize+=delegate{Measure();};
            page.MouseEnter+=delegate{if(!Quiet.On)page.Focus();};
            Controls.Add(page);
            Shown+=delegate{Measure();};
            KeyPreview=true;
            KeyDown+=delegate(object o,KeyEventArgs e) {
                int step=e.KeyCode==Keys.Down?40:e.KeyCode==Keys.Up?-40:e.KeyCode==Keys.PageDown||e.KeyCode==Keys.Space?page.ClientSize.Height-40:e.KeyCode==Keys.PageUp?40-page.ClientSize.Height:0;
                if(e.KeyCode==Keys.Escape)Close();
                else if(e.KeyCode==Keys.Home)page.AutoScrollPosition=new System.Drawing.Point(0,0);
                else if(e.KeyCode==Keys.End)page.AutoScrollPosition=new System.Drawing.Point(0,100000);
                else if(step!=0)page.AutoScrollPosition=new System.Drawing.Point(0,-page.AutoScrollPosition.Y+(int)(step*k));
            };
        }
        void Measure() {
            if(!page.IsHandleCreated||page.ClientSize.Width<50)return;
            using(Graphics g=page.CreateGraphics()) {
                g.ScaleTransform(k,k);
                float height=Write(new Canvas(g,k),page.ClientSize.Width/k,false);
                var size=new Size(0,(int)Math.Ceiling(height*k));
                if(page.AutoScrollMinSize!=size)page.AutoScrollMinSize=size;
            }
            page.Invalidate();
        }
        // Draws or measures the page in design pixels and returns its height.
        float Write(Canvas c,float width,bool draw) {
            const float left=30;float y=26,w=Math.Min(width-left-26,640);
            foreach(string raw in lines) {
                string line=raw.Replace("**","").Replace("`","").TrimEnd();
                if(line.StartsWith("# ")){y+=c.Block(line.Substring(2),left,y,w,26,Theme.Ink,10000,1,draw)+12;}
                else if(line.StartsWith("## ")) {
                    y+=14;float h=c.Block(line.Substring(3),left,y,w,16,Theme.Ink,10000,1,draw);
                    if(draw)c.Fill(Theme.Band,left,y+h+5,28,2);
                    y+=h+16;
                }
                else if(line.StartsWith("- ")) {
                    if(draw)c.Disc(Theme.Ink2,left+5,y+8,2.2f);
                    y+=c.Block(line.Substring(2),left+18,y,w-18,14,Theme.Ink,10000,0,draw)+7;
                }
                else if(line.Length==0)y+=2;
                else y+=c.Block(line,left,y,w,14,Theme.Ink,10000,0,draw)+9;
            }
            return y+24;
        }
    }

    static class Program {
        const string InstanceName="BenchTrace.Instance.5f0c2c1e";
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        static bool ShowRunningCopy() {
            try {
                var me=Process.GetCurrentProcess();
                foreach(var p in Process.GetProcessesByName(me.ProcessName)) {
                    if(p.Id==me.Id||p.MainWindowHandle==IntPtr.Zero)continue;
                    if(IsIconic(p.MainWindowHandle))ShowWindowAsync(p.MainWindowHandle,9);
                    SetForegroundWindow(p.MainWindowHandle);return true;
                }
            } catch(Exception){}
            return false;
        }
        // Runs the window until the user closes it. If a fault takes the window down, the
        // recording carries on and a new window opens on the same session. Only three such
        // faults within two minutes stop the run, save it and close the program: an occasional
        // display glitch over a long session never does.
        public static int Run(Session session) {
            int faults=0;bool gaveUp=false;var times=new List<double>();
            Func<bool> tooMany=delegate {
                faults++;times.Add(Devices.Now);
                return times.Count>=3&&Devices.Now-times[times.Count-3]<120;
            };
            while(true) {
                try {
                    using(var window=new MainWindow(session))Application.Run(window);
                    if(!session.Reopen)break;
                    session.Reopen=false;
                    if(tooMany()){gaveUp=true;break;}
                } catch(Exception ex) {
                    Faults.Log(ex,"window");
                    if(tooMany()){gaveUp=true;break;}
                    session.Notice="The window restarted after an internal error. "+(session.Device.Active?"The recording was not interrupted. ":"")+"The details are in the fault log.";
                }
            }
            session.Device.Close();
            // The recording thread writes the run's files before it ends. This copy keeps its
            // hold on the instruments until then, so a second copy cannot start on a run that is still being saved.
            double until=Devices.Now+900;
            while(!session.Device.Closed&&Devices.Now<until)Thread.Sleep(50);
            session.Settings.Save();
            if(gaveUp&&!session.Hidden) {
                Run r=session.Device.Current;
                MessageBox.Show(App.Name+" has closed after a repeated internal error."+
                    (r!=null&&r.Count>0&&r.Dir!=""?"\n\nThe run was stopped. Its files are in:\n"+r.Dir:"")+"\n\nThe details are in the fault log:\n"+Faults.Folder,
                    App.Name,MessageBoxButtons.OK,MessageBoxIcon.Error);
            }
            return faults;
        }
        [STAThread]
        static int Main(string[] args) {
            if(args.Length>0&&args[0]=="--uninstall")return Installer.Uninstall(args.Length>1&&args[1]=="/quiet");
            string verb=args.Length>0?args[0]:"";
            bool first,updated=verb=="--updated";
            using(var one=new Mutex(true,InstanceName,out first)) {
                // Started by the copy it replaces: that copy is still closing, so wait for it.
                if(!first&&updated)try{first=one.WaitOne(30000);}catch(AbandonedMutexException){first=true;}
                // An update or an installation without a window is refused while a copy is open.
                if(verb=="--update")return first?Updater.Quiet():2;
                if(verb=="--install")return first?Installer.Quiet(Application.ExecutablePath):2;
                if(!first) {
                    // A copy with no window is finishing the last run's files after its window closed.
                    if(!ShowRunningCopy())MessageBox.Show(App.Name+" is still saving the last run.\n\nIt can be opened again as soon as that has finished.",App.Name,MessageBoxButtons.OK,MessageBoxIcon.Information);
                    return 0;
                }
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                // The installed copy sees to its own shortcuts and its entry in Windows' list.
                try{Installer.Register(Application.ExecutablePath);}catch(Exception e){Faults.Log(e,"registration");}
                var session=new Session(AppSettings.Load()){Tidy=true};
                if(args.Length>0&&File.Exists(args[0]))session.OpenPath=args[0];
                if(updated&&args.Length>1&&File.Exists(args[1]))session.OpenPath=args[1];
                if(updated)session.Device.Status=App.Name+" "+App.Version+" is now in use.";
                if(session.Settings.UpdateCheck)Updater.Look(session);
                Application.ThreadException+=delegate(object o,ThreadExceptionEventArgs e) {
                    Faults.Log(e.Exception,"interface");
                    session.Device.Status="An internal error was written to the fault log. "+(session.Device.Active?"The recording continues.":"");
                };
                AppDomain.CurrentDomain.UnhandledException+=delegate(object o,UnhandledExceptionEventArgs e) {
                    Faults.Log(e.ExceptionObject as Exception??new Exception("Unknown fault"),"background");
                };
                try{Directory.CreateDirectory(session.Device.Folder);}catch(Exception){}
                session.Device.Monitor();
                Run(session);
                if(session.Restart!=""&&session.Device.Closed) {
                    // Hand over to the new program, which waits until this one has let go, and see
                    // it come up. If Windows will not start it, the earlier program is put back.
                    try{one.ReleaseMutex();}catch(ApplicationException){}
                    bool restored;
                    string problem=Updater.HandOver(session.Restart,session.Open,out restored);
                    if(problem!="") {
                        Faults.Log(new Exception(problem),"restart");
                        MessageBox.Show("The new "+App.Name+" could not be started."+(restored?" The earlier version was put back and will open now.":
                            " The earlier version is in the same folder as "+Path.GetFileName(session.Restart)+".old.")+"\n\n"+problem,
                            App.Name,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                        // Started as a copy taking over, so that it waits for this one instead of saying a copy is already open.
                        if(restored)try{Process.Start(session.Restart,Updater.Words(session.Open));}catch(Exception e){Faults.Log(e,"restart");}
                    }
                }
                GC.KeepAlive(one);
                return 0;
            }
        }
    }
}

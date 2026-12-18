using System;
using System.IO;
using System.Threading;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BenchTrace {
    // Test-only ports. These types are excluded from the desktop executable.
    sealed class VirtualRig {
        public volatile int Rate=125;
        public volatile bool Available,Interrupt,Unsafe,AutoOutput=true,Profile;
        public volatile int Replies;
        public double Zero; // when the scripted test piece starts loading
        public Dictionary<string,string> List() {
            var ports=new Dictionary<string,string>();
            if(Available) {
                ports.Add(@"USB\VID_10C4&PID_83AA\3927403","SIM1");
                ports.Add(@"USB\VID_10C4&PID_83AA\4194239","SIM2");
            }
            return ports;
        }
        public IWire Connect(Link link,string id){return new Emulation(this,id==Devices.PanelId);}
        // A scripted specimen: load, a first drop, renewed loading to a higher peak, release.
        public static double Force(double t) {
            double y=t<.3?0:t<1.75?(t-.3)*8:t<1.87?11.6-(t-1.75)*34:t<3.3?7.52+(t-1.87)*8.4:Math.Max(0,19.532-(t-3.3)*16);
            if(t>4.6)y=-.5*Math.Sin((t-4.6)*7);
            return y;
        }
        public static double Travel(double t){return 50+(t<=3.3?t*1.9:6.27-(t-3.3)*1.1);}
        double Elapsed {get{return Zero==0?0:Devices.Now-Zero;}}
        sealed class Emulation:IWire {
            readonly VirtualRig rig;
            readonly bool panel;
            string last="";
            bool streaming;
            int n;
            public int ReadTimeout {get;set;}
            public int BytesToRead{get{return panel?12:streaming?20:0;}}
            public string PortName{get{return panel?"SIM2":"SIM1";}}
            bool echoed;
            public Emulation(VirtualRig r,bool isPanel){rig=r;panel=isPanel;streaming=!panel && rig.AutoOutput;}
            public void SkipPending(){}
            public void Dispose(){}
            public void Write(string cmd) {
                if(panel&&cmd!="x"){rig.Unsafe=true;throw new Exception("Unapproved stand command");}
                last=cmd;
                if(panel){echoed=false;return;}
                switch(cmd) {
                    case "RM\r":case "RS\r":case "LIST\r":case "?C\r":break;
                    case "AOUT250\r":streaming=true;rig.Rate=250;if(rig.Profile)rig.Zero=Devices.Now;break;
                    case "AOUT125\r":streaming=true;rig.Rate=125;break;
                    case "AOUT0\r":streaming=false;rig.AutoOutput=false;break;
                    default:rig.Unsafe=true;throw new Exception("Unknown gauge instruction");
                }
            }
            public string ReadLine() {
                if(panel) {
                    if(rig.Interrupt)throw new TimeoutException();
                    if(!echoed){echoed=true;return "-0.10 N\r";}
                    Thread.Sleep(4);rig.Replies++;
                    if(rig.Profile)return "0 "+Format.N(Travel(rig.Elapsed),"000.00")+" mm\r";
                    return "0 "+Format.N(2.859+rig.Replies*.003,"00.000")+" in\r";
                }
                if(streaming) {
                    Thread.Sleep(4);
                    if(!rig.Profile)return "1.30 N\r";
                    double y=Force(rig.Elapsed)+.02*Math.Sin(++n*.63);
                    return Format.N(Math.Round(y*20)/20,"0.00")+" N\r";
                }
                switch(last){
                    case "RM\r":return "Model No: M5-50\r";
                    case "RS\r":return "Serial No: 3927403\r";
                    case "LIST\r":return "V2.2.3;N;CUR;FLTC3;FLTP9;AOUT"+rig.Rate+";AOFF5;FULL;IPOL0;OPOL0;B3\r";
                    case "?C\r":return rig.Profile?"0.00 N\r":"1.30 N\r";
                }
                throw new TimeoutException();
            }
        }
        static void Until(Func<bool> test,int ms,string reason) {
            double end=Devices.Now+ms*.001;
            while(!test()&&Devices.Now<end)Thread.Sleep(40);
            if(!test())throw new Exception("Timeout: "+reason);
        }
        public static void Test(string dir) {
            VirtualRig rig=new VirtualRig();
            var d=new Devices(dir,rig.List,rig.Connect);
            try {
                d.Monitor();Thread.Sleep(150);
                if(d.Gauge.Healthy || d.Panel.Healthy)throw new Exception("False ready");
                rig.Available=true;
                Until(()=>d.Gauge.Healthy && d.Panel.Healthy,5500,"hotplug");
                if(!rig.AutoOutput || !d.Gauge.Detail.Contains("Already streaming"))throw new Exception("Idle detection interrupted an existing force stream.");
                Console.WriteLine("PASS  Attached to existing automatic output without stopping it at idle");
                d.Begin(new Options{Speed=20},new RunInfo{Specimen="SIM: 01",Operator="Test"});
                Until(()=>d.Current.Count>90 && d.Current.Positions.Count>8,3500,"simulated acquisition");
                int last=d.Current.Count,reply=rig.Replies;
                rig.Interrupt=true;
                Until(()=>!d.Panel.Healthy,1500,"loss of panel");
                Until(()=>d.Current.Count>last+60,1800,"force should continue");
                rig.Interrupt=false;
                Until(()=>d.Panel.Healthy && rig.Replies>reply+10,3600,"panel recovery");
                d.Stop=true;
                Until(()=>!d.Active,4000,"normal stop");
                string folder=d.Current.Dir;
                if(d.Current.Note!=""||!File.Exists(Path.Combine(folder,"Results.csv"))||!File.Exists(Path.Combine(folder,"Measurements.csv")))
                    throw new Exception("Bad test result: "+d.Status);
                if(!Path.GetFileName(folder).StartsWith("SIM- 01 ")||!File.Exists(Path.Combine(folder,"Test info.txt")))
                    throw new Exception("The run folder was not named for its specimen: "+folder);
                var replay=Files.Load(Path.Combine(folder,"Raw force.csv"),d.Current.Opt);
                int matched=0;foreach(var p in replay.Force)if(replay.At(p.T).Near>=0)matched++;
                if(matched<50 || matched>=replay.Count-30 || rig.Rate!=125 || rig.Unsafe || replay.Count!=d.Current.Count || replay.Info.Specimen!="SIM: 01")
                    throw new Exception("Bad panel alignment or restoration");
                Console.WriteLine("PASS  Simulated hotplug, dual ports, travel outage and recovery, read-only panel, gauge rate restoration, replay. "+matched+" aligned out of "+replay.Count+".");
                rig.Available=false;
                Until(()=>!d.Gauge.Healthy&&!d.Panel.Healthy,3500,"device removal");
                Console.WriteLine("PASS  Device removal indicators");
            } finally {d.Close();Until(()=>d.Closed,5000,"release");}
        }
        // Regression test for the December 18, 2026 crashes. Opens menus invisibly and
        // closes them for every reason Windows Forms reports.
        public static void MenuLifetime() {
            var reasons=new[]{ToolStripDropDownCloseReason.AppClicked,ToolStripDropDownCloseReason.ItemClicked,
                ToolStripDropDownCloseReason.AppFocusChange,ToolStripDropDownCloseReason.Keyboard,ToolStripDropDownCloseReason.CloseCalled};
            Menus.Opacity=0;
            try {
                int count=0;
                foreach(var reason in reasons) for(int kind=0;kind<2;kind++) {
                    var menu=Menus.Own(new ContextMenuStrip{ShowCheckMargin=kind==0,ShowImageMargin=false});
                    menu.Items.Add(new ToolStripMenuItem("Measured by the controller"));
                    menu.Items.Add(new ToolStripMenuItem("From crosshead speed"));
                    menu.Show(new System.Drawing.Point(40,40));Application.DoEvents();
                    if(!menu.Visible)throw new Exception("The menu did not open");
                    menu.Close(reason);Application.DoEvents();
                    if(menu.Visible||menu.IsDisposed)throw new Exception("The menu was not closed cleanly for "+reason);
                    count++;
                }
                if(Menus.Pending!=1)throw new Exception("Closed menus were not released when the next one opened. Pending "+Menus.Pending);
                Menus.Release();
                if(Menus.Pending!=0||Menus.Last!=null)throw new Exception("Closed menus were not released");
                Console.WriteLine("PASS  "+count+" menu open and close cycles without a disposal fault, including click-away, focus change and keyboard");
            } finally {Menus.Opacity=1;}
        }
        static void Save(Bitmap image,string folder,string name) {
            using(image)image.Save(Path.Combine(folder,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
        [StructLayout(LayoutKind.Sequential)] struct Edges {public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window,IntPtr dc,uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Edges r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out Edges r,int size);
        // A picture of a window as Windows draws it, title bar included, even though the
        // window is off screen. Falls back to the client area if the desktop compositor refuses.
        static Bitmap Client(Form f) {
            f.Refresh();Application.DoEvents();
            Edges outer,frame;
            if(GetWindowRect(f.Handle,out outer)&&DwmGetWindowAttribute(f.Handle,9,out frame,16)==0&&frame.Right>frame.Left) {
                using(var whole=new Bitmap(outer.Right-outer.Left,outer.Bottom-outer.Top)) {
                    bool ok;
                    using(var g=Graphics.FromImage(whole)){IntPtr dc=g.GetHdc();ok=PrintWindow(f.Handle,dc,2);g.ReleaseHdc(dc);}
                    var crop=new Rectangle(frame.Left-outer.Left,frame.Top-outer.Top,frame.Right-frame.Left,frame.Bottom-frame.Top);
                    crop.Intersect(new Rectangle(0,0,whole.Width,whole.Height));
                    if(ok&&crop.Width>50&&crop.Height>50) {
                        var mid=whole.GetPixel(crop.Left+crop.Width/2,crop.Top+crop.Height/2);
                        if(mid.A!=0)return whole.Clone(crop,whole.PixelFormat);
                    }
                }
            }
            using(var whole=new Bitmap(f.Width,f.Height)) {
                f.DrawToBitmap(whole,new Rectangle(0,0,f.Width,f.Height));
                var origin=f.PointToScreen(System.Drawing.Point.Empty);
                var crop=new Rectangle(origin.X-f.Left,origin.Y-f.Top,f.ClientSize.Width,f.ClientSize.Height);
                return whole.Clone(crop,whole.PixelFormat);
            }
        }
        // Shows each dialog off screen with its real controls and saves a picture of it.
        public static void Dialogs(string folder) {
            var forms=new Dictionary<string,Func<Form>>();
            forms.Add("Dialog test setup",()=>new SetupForm(new Options{Speed=120},0));
            forms.Add("Dialog test setup with a run on screen",()=>new SetupForm(new Options{Speed=120},0,true,false));
            forms.Add("Dialog data columns",()=>new ColumnsForm(new Options()));
            forms.Add("Dialog about",()=>new AboutForm(AppSettings.DefaultFolder()));
            forms.Add("Dialog quick start",()=>new HelpForm());
            foreach(var item in forms) using(Form f=item.Value()) {
                f.StartPosition=FormStartPosition.Manual;f.Location=new System.Drawing.Point(-30000,-30000);f.ShowInTaskbar=false;
                f.Show();Application.DoEvents();f.Refresh();Application.DoEvents();
                if(f.Controls.Count==0)throw new Exception(item.Key+" has no controls");
                var help=f as HelpForm;
                if(help!=null&&help.Lines<40)throw new Exception("The quick start text is not built into the program");
                foreach(Control c in f.Controls){var picture=c as PictureBox;if(picture!=null&&picture.Image==null)throw new Exception(item.Key+" has no icon picture");}
                Save(Client(f),folder,item.Key);
                f.Close();
            }
            using(var setup=new SetupForm(new Options{Speed=254},1)) {
                // 254 mm/min is shown as 10 in/min when inches were the last unit used.
                bool found=false;
                foreach(Control c in setup.Controls)if(c is TextBox&&c.Text=="10")found=true;
                if(!found)throw new Exception("Speed was not shown in the remembered unit");
            }
            Console.WriteLine("PASS  "+forms.Count+" dialogs open with their controls, and the speed unit is remembered");
        }
        sealed class Thrower:IMessageFilter {
            public bool PreFilterMessage(ref Message m) {
                Application.RemoveMessageFilter(this);
                throw new InvalidOperationException("Injected interface fault (test).");
            }
        }
        // Runs the real window on simulated instruments: a complete run, then a second run
        // during which the window is brought down by a fault in the message loop.
        public static void Window(string folder,string data) {
            var rig=new VirtualRig{Profile=true,AutoOutput=false,Available=true};
            var settings=AppSettings.Load(Path.Combine(data,"settings.txt"));
            settings.DataFolder=data;settings.Specimen="FLX-A-03";settings.Operator="KZ";settings.View.Mode=0;
            var device=new Devices(data,rig.List,rig.Connect);
            var session=new Session(settings,device){Hidden=true};
            Faults.Override=Path.Combine(data,"Fault log");
            int step=0,mark=0;MainWindow first=null;Exception failure=null;string firstRun="",secondRun="";
            double deadline=Devices.Now+75;
            ThreadExceptionEventHandler onFault=delegate(object o,ThreadExceptionEventArgs e){if(failure==null)failure=e.Exception;Application.ExitThread();};
            Application.ThreadException+=onFault;
            session.Tick=delegate(MainWindow w) {
                if(failure!=null)return;
                if(Devices.Now>deadline){failure=new Exception("The window test timed out at step "+step+". "+device.Status);Application.ExitThread();return;}
                Run r=device.Current;int count=0;double end=0;
                if(r!=null)lock(device.Gate){count=r.Count;end=r.End;}
                switch(step) {
                    case 0:
                        if(!device.Gauge.Healthy||!device.Panel.Healthy)break;
                        first=w;Save(Client(w),folder,"Window ready");w.Act(ActionId.Start);step=1;break;
                    case 1:
                        if(device.Active&&end>2.6){Save(Client(w),folder,"Window recording");step=2;}break;
                    case 2:
                        if(end>5.7){w.Act(ActionId.Start);step=3;}break;
                    case 3:
                        if(device.Busy||count==0)break;
                        firstRun=r.Dir;string stem=Path.GetFileName(firstRun);
                        if(!stem.StartsWith("FLX-A-03 "))throw new Exception("Run folder not named for the specimen: "+stem);
                        foreach(string name in new[]{"Raw force.csv","Raw travel.csv","Test info.txt","Results.csv","Measurements.csv","Analysis.txt",stem+".xlsx"})
                            if(!File.Exists(Path.Combine(firstRun,name)))throw new Exception("Missing after the run: "+name+". "+device.Status);
                        if(!File.Exists(Path.Combine(firstRun,stem+" report.pdf"))&&!File.Exists(Path.Combine(firstRun,stem+" report.png")))throw new Exception("No report was written. "+r.Note);
                        if(r.Stats.Drop<0||r.Stats.Compression<0||r.Note!="")throw new Exception("The scripted first drop and peak were not found. "+r.Note);
                        if(settings.Specimen!="FLX-A-04")throw new Exception("The specimen ID did not advance: "+settings.Specimen);
                        Save(Client(w),folder,"Window run saved");
                        Console.WriteLine("PASS  A complete run from the window: named folder, raw logs, tables, workbook, report, next specimen ID");
                        w.Act(ActionId.Start);step=4;break;
                    case 4:
                        if(!device.Active||r==null||r.Dir==firstRun||r.Dir==""||count<80)break;
                        secondRun=r.Dir;mark=count;step=5;
                        Application.AddMessageFilter(new Thrower());break;
                    case 5:
                        if(w==first)break;
                        if(!device.Active||r.Dir!=secondRun)throw new Exception("The recording did not survive the window fault");
                        step=6;break;
                    case 6:
                        if(count<mark+120)break;
                        Save(Client(w),folder,"Window after a fault");
                        w.Act(ActionId.Start);step=7;break;
                    case 7:
                        if(device.Busy)break;
                        if(!File.Exists(Path.Combine(secondRun,"Results.csv"))||r.Count<mark+120||r.Stats.Gaps!=0)
                            throw new Exception("The run that survived the fault is incomplete. Gaps "+r.Stats.Gaps+". "+device.Status);
                        step=8;w.Close();break;
                }
            };
            device.Monitor();
            int faults=Program.Run(session);
            Application.ThreadException-=onFault;session.Tick=null;Faults.Override="";
            if(failure!=null)throw new Exception("Window test failed at step "+step+": "+failure.Message,failure);
            if(step!=8||faults!=1)throw new Exception("Window test ended at step "+step+" with "+faults+" window faults");
            if(!device.Closed||rig.Unsafe)throw new Exception("The instruments were not released cleanly");
            if(Directory.GetFiles(Path.Combine(data,"Fault log")).Length!=1)throw new Exception("The fault was not written to the log");
            Console.WriteLine("PASS  A fault brought the window down during a run: the recording continued without a gap, the window reopened, the run was saved and the fault was logged");
        }
    }
}

using System;
using System.IO;
using System.IO.Ports;
using System.Management;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace BenchTrace {
    interface IWire:IDisposable {
        int BytesToRead {get;}
        string PortName {get;}
        int ReadTimeout {get;set;}
        void Write(string text);
        string ReadLine();
        void SkipPending();
    }
    sealed class Wire:IWire {
        readonly SerialPort port;
        public Wire(SerialPort p){port=p;}
        public int BytesToRead {get{return port.BytesToRead;}}
        public string PortName {get{return port.PortName;}}
        public int ReadTimeout {get{return port.ReadTimeout;}set{port.ReadTimeout=value;}}
        public void Write(string text){port.Write(text);}
        public string ReadLine(){return port.ReadLine();}
        public void SkipPending(){if(port.BytesToRead>0)port.ReadExisting();}
        // A port whose USB device has gone can throw while it closes. Closing must never raise.
        public void Dispose(){
            try{port.Dispose();}
            catch(IOException){} catch(UnauthorizedAccessException){} catch(InvalidOperationException){}
        }
    }
    sealed class Link {
        public volatile string Port="", MatchId="", Detail="Looking for USB device", Label="Checking";
        public volatile bool Ready, Active;
        public double Last=double.NaN, Seen;
        public void Status(string name,string detail,bool ok=false,double value=double.NaN) {
            lock(this){ Label=name;Detail=detail;Ready=ok; Last=value;if(ok)Seen=Devices.Now; }
        }
        public bool Healthy {get{lock(this)return Ready && Devices.Now-Seen<(Active?1.3:5);}}
        public string Display {get{lock(this)return Healthy?Port:Ready?"No data":Label;}}
    }

    enum Role { None, Gauge, Panel, NotUsed }
    // A gauge as it names itself, and the serial number in its USB identity that Windows knows it by.
    sealed class GaugeId {
        public string Usb="",Model="",Serial="";
        // A gauge that answers only the reading request, as the Mark-10 Series 4 does. It cannot
        // name itself, list its settings or stream, so its model is typed in by the user and it
        // is read one request at a time.
        public bool Basic;
        // Such a gauge may still answer RM and RS, as the lab's M4-012 does. Then the model and
        // serial number are its own, and they are checked at every connection like a Series 5's.
        public bool Named;
        public int Tries;                         // connections that failed before it had named itself
        public bool Proven {get{return Model!=""||Basic;}}
        public string Name {get{return Model!=""?Model+" "+Serial:Basic?"gauge "+Serial:"serial "+Usb;}}
        public GaugeId Copy(){return (GaugeId)MemberwiseClone();}
    }
    // The Mark-10 USB devices BenchTrace may talk to. A gauge and a stand's control panel are the
    // same kind of USB device to Windows, so each is known by the serial number in its USB
    // identity and by the role a person gave it. A device with no role is never written to.
    sealed class Roster {
        public const string FirstGauge="3927403",FirstModel="M5-50",FirstPanel="4194239";
        public const int MaxTries=3;
        readonly object gate=new object();
        // Held for the length of a write to an instrument and by everything that changes a role,
        // so a role cannot change under a write. Reading the list takes only the other lock and
        // never waits for a write. Always taken before gate.
        readonly object writing=new object();
        readonly List<GaugeId> gauges=new List<GaugeId>();
        readonly List<string> unused=new List<string>();
        string panel=FirstPanel;
        int version;
        // A new installation knows the gauge and the control panel the program was written for.
        public Roster(){gauges.Add(new GaugeId{Usb=FirstGauge,Model=FirstModel,Serial=FirstGauge});}
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static string Clean(string s) {
            var sb=new System.Text.StringBuilder();
            foreach(char ch in (s??"").Trim())if(!Char.IsControl(ch)&&sb.Length<48)sb.Append(ch=='|'?'/':ch);
            return sb.ToString();
        }
        GaugeId Find(string usb){foreach(GaugeId g in gauges)if(Same(g.Usb,usb))return g;return null;}
        void Drop(string usb) {
            gauges.RemoveAll(g=>Same(g.Usb,usb));unused.RemoveAll(s=>Same(s,usb));
            if(Same(panel,usb))panel="";
        }
        public int Version {get{lock(gate)return version;}}
        public string Panel {get{lock(gate)return panel;}}
        public Role Of(string usb) {
            lock(gate) {
                if(String.IsNullOrEmpty(usb))return Role.None;
                if(Same(panel,usb))return Role.Panel;
                if(Find(usb)!=null)return Role.Gauge;
                foreach(string s in unused)if(Same(s,usb))return Role.NotUsed;
                return Role.None;
            }
        }
        public GaugeId Gauge(string usb){lock(gate){GaugeId g=Find(usb??"");return g==null?null:g.Copy();}}
        public List<GaugeId> Gauges(){lock(gate){var list=new List<GaugeId>();foreach(GaugeId g in gauges)list.Add(g.Copy());return list;}}
        // Giving a device a role takes away any role it had. There is one control panel: a new one replaces the old.
        public void Set(string usb,Role role) {
            usb=Clean(usb);
            lock(writing)lock(gate) {
                if(usb==""||Of(usb)==role)return;
                Drop(usb);
                if(role==Role.Gauge)gauges.Add(new GaugeId{Usb=usb});
                else if(role==Role.Panel)panel=usb;
                else if(role==Role.NotUsed)unused.Add(usb);
                version++;
            }
        }
        // The first complete answer from a gauge is kept. Later answers are compared with it.
        public void Learn(GaugeId seen) {
            lock(gate) {
                GaugeId g=Find(seen.Usb);
                if(g==null||g.Proven)return;
                g.Model=Clean(seen.Model);g.Serial=Clean(seen.Serial);g.Tries=0;version++;
            }
        }
        // A gauge that refused to name itself and answered the reading request is kept as one
        // that is read by request. Its serial number is the one in its USB identity.
        public void LearnBasic(string usb){LearnBasic(new GaugeId{Usb=usb??""});}
        // seen.Named: the gauge gave its own model and serial number. Otherwise the serial number
        // is the one in its USB identity and the model is typed in by the user.
        public void LearnBasic(GaugeId seen) {
            lock(gate) {
                GaugeId g=Find(seen.Usb);
                if(g==null||g.Proven)return;
                g.Basic=true;g.Named=seen.Named;
                if(seen.Named){g.Model=Clean(seen.Model);g.Serial=Clean(seen.Serial);}else g.Serial=g.Usb;
                g.Tries=0;version++;
            }
        }
        // The model of such a gauge, as the user read it from the label.
        public void Name(string usb,string model) {
            lock(gate) {
                GaugeId g=Find(usb??"");
                if(g==null||!g.Basic||g.Named||g.Model==Clean(model))return;
                g.Model=Clean(model);version++;
            }
        }
        // A device given the gauge role that has never named itself gets three connections.
        // True when this failure used the last of them and the role was taken away.
        public bool Failed(string usb) {
            lock(writing)lock(gate) {
                GaugeId g=Find(usb??"");
                if(g==null||g.Proven||++g.Tries<MaxTries)return false;
                Drop(g.Usb);version++;return true;
            }
        }
        // The lines kept in the settings file.
        public List<KeyValuePair<string,string>> Lines() {
            var list=new List<KeyValuePair<string,string>>();
            lock(gate) {
                list.Add(new KeyValuePair<string,string>("ControlPanel",panel));
                // A gauge that has not named itself is not saved: after a restart the question is asked again.
                foreach(GaugeId g in gauges)if(g.Proven)list.Add(new KeyValuePair<string,string>("ForceGauge",g.Usb+"|"+g.Model+"|"+g.Serial+(g.Basic?(g.Named?"|query|named":"|query"):"")));
                foreach(string s in unused)list.Add(new KeyValuePair<string,string>("NotUsed",s));
            }
            return list;
        }
        public void Clear(){lock(writing)lock(gate){gauges.Clear();unused.Clear();panel="";}}
        public void Read(string key,string value) {
            string[] a=(value??"").Split('|');string usb=Clean(a[0]);
            lock(writing)lock(gate) {
                if(usb==""||Of(usb)!=Role.None)return;
                if(key=="ControlPanel"){if(panel=="")panel=usb;}
                else if(key=="ForceGauge") {
                    var g=new GaugeId{Usb=usb};
                    // usb|model|serial for a Series 5. A fourth field, query, marks a gauge read by request,
                    // and a fifth, named, one that gave the model and serial number itself. Version 3.3.0
                    // reads the first four, so a file written here still works there.
                    if(a.Length>=4&&a[3].Trim()=="query") {
                        g.Basic=true;g.Model=Clean(a[1]);g.Serial=Clean(a[2])!=""?Clean(a[2]):usb;
                        g.Named=a.Length>=5&&a[4].Trim()=="named"&&Clean(a[1])!=""&&Clean(a[2])!="";
                    }
                    else if(a.Length>=3&&Clean(a[1])!=""&&Clean(a[2])!=""){g.Model=Clean(a[1]);g.Serial=Clean(a[2]);}
                    gauges.Add(g);
                }
                else if(key=="NotUsed")unused.Add(usb);
            }
        }
        public Roster Copy() {
            var r=new Roster();r.Clear();
            lock(gate){foreach(GaugeId g in gauges)r.gauges.Add(g.Copy());r.unused.AddRange(unused);r.panel=panel;}
            return r;
        }
        // Runs a write only while the device has the role the write is meant for. The roles
        // cannot change between the check and the write.
        public bool Guard(string usb,Role role,Action write) {
            lock(writing){if(Of(usb)!=role)return false;write();return true;}
        }
    }
    // Every write to an instrument goes through here, so a device that has lost its role, or
    // been given another, is sent nothing more on a connection opened before the change.
    sealed class Guarded:IWire {
        readonly IWire wire;readonly Roster known;readonly string usb;readonly Role role;
        public Guarded(IWire w,Roster r,string id,Role opened){wire=w;known=r;usb=id;role=opened;}
        public int BytesToRead {get{return wire.BytesToRead;}}
        public string PortName {get{return wire.PortName;}}
        public int ReadTimeout {get{return wire.ReadTimeout;}set{wire.ReadTimeout=value;}}
        public void Write(string text) {
            if(!known.Guard(usb,role,delegate{wire.Write(text);}))throw new IOException("This device no longer has the role it was opened for.");
        }
        public string ReadLine(){return wire.ReadLine();}
        public void SkipPending(){wire.SkipPending();}
        public void Dispose(){wire.Dispose();}
    }

    // The gauge answered a command with an error code, such as *10 for a command it does not know.
    sealed class Refused:IOException {
        public Refused(string message):base(message){}
    }

    sealed class Devices {
        const string USB=@"USB\VID_10C4&PID_83AA\";
        public readonly Link Gauge=new Link(), Panel=new Link();
        public readonly Roster Known;
        public volatile bool Quit,Stop,Active,Finishing,Starting;
        public volatile string Status="",LastFolder="",Folder;
        public volatile int LiveDigits=2;         // decimals of a newton that the gauge in use resolves
        public volatile Run Current;
        Outputs outputs=new Outputs{Workbook=false,Report=false};
        public readonly object Gate=new object();
        readonly AutoResetEvent start=new AutoResetEvent(false);
        readonly object io=new object();
        bool capture;
        double origin;
        readonly List<Travel> before=new List<Travel>();
        readonly ManualResetEvent firstTravel=new ManualResetEvent(false);
        Recorder recorder;
        Thread reader,controller,watch;
        readonly Func<Dictionary<string,string>> enumerate;
        readonly Func<Link,string,IWire> connect;
        volatile Dictionary<string,string> present=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        volatile string panelSerial="";
        readonly Queue<string> notes=new Queue<string>();
        public Devices(string folder,Roster known=null):this(folder,Ports,Open,known){}
        internal Devices(string folder,Func<Dictionary<string,string>> list,Func<Link,string,IWire> open,Roster known=null){
            Folder=folder;enumerate=list;connect=open;Known=known??new Roster();
        }
        // Serial number and COM port of every Mark-10 USB device Windows lists. Replaced whole at
        // each scan, so it is only ever read.
        public Dictionary<string,string> Present {get{return present;}}
        // Connected devices that nobody has given a role. Nothing is ever sent to them.
        public List<string> Unassigned() {
            var list=new List<string>();
            foreach(string usb in present.Keys)if(Known.Of(usb)==Role.None)list.Add(usb);
            list.Sort(StringComparer.OrdinalIgnoreCase);return list;
        }
        // The gauge in use as it named itself, or null until one has answered.
        public GaugeId Using {get{GaugeId g=Known.Gauge(Gauge.MatchId);return g!=null&&g.Proven?g:null;}}
        // Something the person at the screen should be told, once.
        public string TakeNote(){lock(notes)return notes.Count>0?notes.Dequeue():null;}
        void Tell(string text){lock(notes)notes.Enqueue(text);}
        public static double Now {get{return (double)Stopwatch.GetTimestamp()/Stopwatch.Frequency;}}
        [DllImport("kernel32.dll")] static extern void GetSystemTimePreciseAsFileTime(out long ft);
        static long Utc() {long ft;GetSystemTimePreciseAsFileTime(out ft);return ft;}
        static Thread Worker(ThreadStart fn,string name,bool background) {
            Thread t=new Thread(fn){Name=name,IsBackground=background};t.Start();return t;
        }
        public void Monitor() {
            watch=Worker(Detect,"BenchTrace USB detection",true);
            controller=Worker(TravelLoop,"BenchTrace position",true);
            reader=Worker(ForceLoop,"BenchTrace force and saving",false);
        }
        public void Close() { Quit=true;Stop=true;start.Set(); }
        public bool Closed {get{return reader==null || (!reader.IsAlive && !controller.IsAlive && !watch.IsAlive);}}
        public bool Busy {get{return Active||Finishing||Starting;}}
        public void Begin(Options config,RunInfo info=null,Outputs files=null) {
            if(Active||!Gauge.Healthy||Quit||Known.Of(Gauge.MatchId)!=Role.Gauge)return;
            Stop=false;Starting=true;Active=true;Status="Preparing instruments…";
            var run=new Run(config);
            if(info!=null)run.Info=info.Copy();
            run.Info.Started=DateTime.Now;run.Info.Software=App.Title;
            outputs=files==null?new Outputs{Workbook=false,Report=false}:files.Copy();
            Current=run;start.Set();
        }
        // A run that received no readings leaves nothing worth keeping.
        static void Discard(Run r) {
            try {
                if(r.Dir==""||!Directory.Exists(r.Dir)||File.Exists(Path.Combine(r.Dir,"Unexpected reply.txt")))return;
                foreach(string f in Directory.GetFiles(r.Dir))File.Delete(f);
                Directory.Delete(r.Dir);
            } catch(IOException){} catch(UnauthorizedAccessException){}
        }
        void Pause(int ms) { for(int n=0;n<ms && !Quit;n+=50) Thread.Sleep(Math.Min(50,ms-n)); }
        void Found(Link link,string port,string id,string waiting,string label="Offline") {
            if(link.Port==port&&link.MatchId==id&&(port!=""||(link.Detail==waiting&&link.Label==label)))return;
            link.Status(port==""?label:"Checking",port==""?waiting:port+" • Verifying replies");
            link.MatchId=id;link.Port=port;
        }
        string Waiting(Dictionary<string,string> seen) {
            foreach(string usb in seen.Keys)if(Known.Of(usb)==Role.None)
                return "A Mark-10 device with serial "+usb+" is connected and has no role yet. Select Tools, Instruments.";
            var known=Known.Gauges();
            if(known.Count==0)return "No force gauge is set up. Connect one, then select Tools, Instruments.";
            var names=new List<string>();
            foreach(GaugeId g in known)if(names.Count<3)names.Add(g.Name);
            return "Waiting for "+(known.Count==1?"the":"a")+" force gauge • "+String.Join(", ",names)+(known.Count>3?" and others":"");
        }
        static Dictionary<string,string> Ports() {
            var list=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            using(var q=new ManagementObjectSearcher(@"SELECT DeviceID,PNPDeviceID FROM Win32_SerialPort WHERE PNPDeviceID LIKE 'USB\\VID_10C4&PID_83AA%'"))
            using(var found=q.Get())foreach(ManagementObject dev in found)using(dev){
                string name=(string)dev["PNPDeviceID"];
                if(name!=null)list[name]=(string)dev["DeviceID"];
            }
            return list;
        }
        void Detect() {
            Gauge.Status("Offline","Looking for the force gauge");
            Panel.Status("Offline","Looking for the control panel");
            while(!Quit) {
                int roles=Known.Version;
                try {
                    var seen=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                    foreach(var item in enumerate())
                        if(item.Key.StartsWith(USB,StringComparison.OrdinalIgnoreCase)&&item.Key.Length>USB.Length)seen[item.Key.Substring(USB.Length)]=item.Value;
                    present=seen;
                    string port,panel=Known.Panel;
                    if(panel=="")Found(Panel,"","","No control panel is set up. Select Tools, Instruments.");
                    else {seen.TryGetValue(panel,out port);Found(Panel,port??"",panel,"Waiting for the control panel • "+panel);}
                    // A gauge that is recording stays the gauge until its run ends, whatever else is plugged in.
                    string held=Gauge.MatchId;
                    bool keep=Active&&held!=""&&Gauge.Port!=""&&seen.TryGetValue(held,out port)&&port==Gauge.Port&&Known.Of(held)==Role.Gauge;
                    if(!keep) {
                        var here=new List<GaugeId>();
                        foreach(GaugeId g in Known.Gauges())if(seen.ContainsKey(g.Usb))here.Add(g);
                        if(here.Count==1)Found(Gauge,seen[here[0].Usb],here[0].Usb,"");
                        else if(here.Count>1)Found(Gauge,"","","Two force gauges are connected: "+here[0].Name+" and "+here[1].Name+". Disconnect one of them.","Two gauges");
                        else Found(Gauge,"","",Waiting(seen));
                    }
                } catch(Exception ex) {
                    if(!Gauge.Active)Gauge.Status("USB error",ex.Message);
                    if(!Panel.Active)Panel.Status("USB error",ex.Message);
                }
                // Look again at once when a role changes, and otherwise every second and a half.
                for(int n=0;n<1500&&!Quit&&Known.Version==roles;n+=50)Thread.Sleep(50);
            }
        }
        static IWire Open(Link link,string expected) {
            string name=link.Port;
            if(name=="" || link.MatchId!=expected)throw new IOException("Device disconnected.");
            // Check the serial-to-port mapping immediately before opening. Never probe unrelated ports.
            var key=@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\"+USB+expected+@"\Device Parameters";
            if(!String.Equals(name,Microsoft.Win32.Registry.GetValue(key,"PortName","") as string,StringComparison.OrdinalIgnoreCase))
                throw new IOException("USB port reassigned. Waiting for detection.");
            var p=new SerialPort(name,115200,Parity.None,8,StopBits.One);
            try {
                p.DtrEnable=false;p.RtsEnable=false;p.ReadBufferSize=65536;
                p.ReadTimeout=600;p.WriteTimeout=400;p.NewLine="\n";p.Open();
                // If the USB device is pulled, the stream's finalizer can throw on the
                // finalizer thread and end the process. The file handle still closes itself.
                try{GC.SuppressFinalize(p.BaseStream);}catch(InvalidOperationException){}
                return new Wire(p);
            } catch {p.Dispose();throw;}
        }
        static void Fault(Link link,Exception ex) {
            string problem=ex is UnauthorizedAccessException?"Busy":ex is TimeoutException?"No reply":link.Port==""?"Offline":"Check";
            string hint=problem=="Busy"?"Port in use. Close any other recorder.":problem=="No reply"?"Check power, USB mode and baud rate.":ex.Message;
            link.Status(problem,hint);
        }
        // The controller can mirror the gauge on its USB port. An x reply can even
        // interrupt a force line. Require the complete signed, unit-tagged travel
        // field at the end of a reply, including the leading space for positive values.
        static readonly Regex TravelEnd=new Regex(@"[ +\-](?:[0-9]{2}\.[0-9]{3} in|[0-9]{3}\.[0-9]{2} mm)\z",RegexOptions.CultureInvariant);
        internal static string TravelField(string line) {
            string s=line.TrimEnd('\r');
            if(!s.EndsWith(" in",StringComparison.Ordinal) && !s.EndsWith(" mm",StringComparison.Ordinal))return null;
            var m=TravelEnd.Match(s);
            if(m.Success)return m.Value;
            // A controller with a different field width is accepted only on a clean line.
            double value;string unit;
            if(Format.Value(s,out value,out unit) && (unit=="mm" || unit=="in") && Math.Abs(value)<(unit=="mm"?1000:40))
                return s;
            return null;
        }
        static string QueryTravel(IWire p,out double begin,out double end) {
            // No travel request is outstanding. Discard only queued copies on the
            // controller line. Every force sample is read separately from the gauge.
            p.SkipPending();
            begin=Now;
            p.Write("x");
            do {
                p.ReadTimeout=Math.Max(1,(int)(350-(Now-begin)*1000));
                string field=TravelField(p.ReadLine());
                end=Now;
                if(field!=null && end-begin<.35)return field;
            } while(end-begin<.35);
            throw new TimeoutException("No complete travel field.");
        }
        void TravelLoop() {
            while(!Quit) {
                string id=Panel.MatchId;
                if(Panel.Port==""||id==""){Pause(200);continue;}
                try {
                    using(var p=new Guarded(connect(Panel,id),Known,id,Role.Panel)){
                        panelSerial=id;
                        p.ReadTimeout=350;
                        Thread.Sleep(90);
                        do {
                            bool requested;lock(io) requested=capture;
                            double begin,end;
                            string raw=QueryTravel(p,out begin,out end);
                            var pt=new Travel((begin+end)/2,end-begin,Utc(),raw);
                            if(pt.Rtt>Run.MaxRtt)Panel.Status("Slow","Reply took over 120 ms. Excluded from alignment.");
                            else Panel.Status("Ready",p.PortName+" • "+id+" • "+raw.Trim(),true,pt.Mm);
                            if(requested)lock(io) {
                                if(capture) {
                                    try {
                                        if(origin==0)before.Add(pt);
                                        else { pt.T-=origin; AddTravel(pt); }
                                        firstTravel.Set();
                                    } catch(Exception ex){Status="Travel log error: "+ex.Message;Stop=true;capture=false;}
                                }
                            }
                            if(!requested)break;
                            int wait=(int)Math.Round((.025-(Now-begin))*1000);
                            if(wait>0)Thread.Sleep(wait);
                            lock(io) Panel.Active=capture;
                        }while(Panel.Active && !Quit && Panel.Port==p.PortName && Panel.MatchId==id);
                    }
                } catch(Exception ex) {Fault(Panel,ex);Pause(650);}
                Panel.Active=false;
                for(int i=0;i<30 && !Quit;i++) {
                    lock(io) if(capture)break;
                    Thread.Sleep(40);
                }
            }
        }
        void AddTravel(Travel t) {
            lock(Gate) {Current.PanelSerial=panelSerial;Current.AddTravel(t);}
            recorder.Write(t);
        }
        static string Ask(IWire p,string cmd) {
            p.Write(cmd+"\r");
            string ans=p.ReadLine().Trim();
            if(ans.StartsWith("*"))throw new Refused(cmd+" returned "+ans);
            return ans;
        }
        // The number of decimals in a reading as the gauge sent it.
        static int Places(string raw) {
            string s=raw.Trim();int cut=s.IndexOfAny(new char[]{' ','\t'});
            string number=cut<0?s:s.Substring(0,cut);int dot=number.IndexOf('.');
            return dot<0?0:number.Length-dot-1;
        }
        // Waits until nothing more is arriving and drops what did. A request is only sent into a
        // silent line, so its answer cannot be the tail of something else.
        static void Settle(IWire p) {
            double until=Now+.5;
            for(int quiet=0;quiet<2&&Now<until;) {
                if(p.BytesToRead>0){p.SkipPending();quiet=0;}else quiet++;
                Thread.Sleep(12);
            }
        }
        // The one request a Series 4 gauge understands: the reading on its display. The answer
        // has to carry its unit, because nothing else says what the number means.
        static double Reading(IWire p,out string unit,out string raw) {
            Settle(p);
            raw=Ask(p,"?");
            double y;
            if(!Format.Value(raw,out y,out unit))throw new IOException("Unexpected answer to the reading request: "+raw);
            if(unit=="")throw new IOException("The gauge sends readings without a unit. Set its Data Format to Numeric + Units.");
            return y*Format.Newton(unit);
        }
        static string FieldOf(string s,string prefix) {
            foreach(string x in s.Split(';'))if(x.StartsWith(prefix,StringComparison.Ordinal))return x;
            return "";
        }
        static double ReadForce(string raw,string unit,bool inverted) {
            double y;string u;
            if(!Format.Value(raw,out y,out u) || (u!="" && Format.Newton(u)!=Format.Newton(unit)))
                throw new IOException("Unexpected response or force unit change: "+raw);
            return y*Format.Newton(unit)*(inverted?-1:1);
        }
        static int Setup(string s,out string unit,out bool inv) {
            string[] a=s.Split(';');
            if(a.Length<6 || a[2]!="CUR")throw new IOException("Set gauge to real-time (CUR) mode.");
            if(FieldOf(s,"OPOL")!="OPOL0")throw new IOException("Enable signed gauge output for directional peaks.");
            inv=FieldOf(s,"IPOL")=="IPOL1";unit=a[1];Format.Newton(unit);
            string rate=FieldOf(s,"AOUT");int n;
            if(rate.Length<5 || !int.TryParse(rate.Substring(4),out n) || n<0 || n>500)
                throw new IOException("Could not read the gauge output rate.");
            return n;
        }
        static void Drain(IWire p) {
            p.ReadTimeout=120;
            double until=Now+1;
            try{while(Now<until)p.ReadLine();}catch(TimeoutException){return;}
            throw new IOException("Gauge still transmitting.");
        }
        static string Restore(IWire p,int prior) {
            p.Write("AOUT0\r");Drain(p);
            if(prior>0 && prior!=250) {
                p.Write("AOUT"+prior.ToString(Format.Inv)+"\r");Thread.Sleep(45);
                p.Write("AOUT0\r");Drain(p);
            }
            p.ReadTimeout=750;
            string settings=Ask(p,"LIST");
            return settings;
        }
        void ReadStream(IWire p,Run r,bool inv,string detail) {
            p.ReadTimeout=180;
            double last=Now,draining=0;
            while(true) {
                if((Stop||Quit) && draining==0){p.Write("AOUT0\r");draining=Now;}
                if(draining!=0 && Now-draining>1.5)throw new IOException("Gauge did not stop streaming.");
                string raw;
                try{ raw=p.ReadLine().TrimEnd('\r'); }
                catch(TimeoutException) {
                    if(draining!=0)break;
                    if(Now-last>1.5)throw new IOException("Gauge stream interrupted. Check cable and power.");
                    continue;
                }
                double t=Now;long utc=Utc();
                if(raw.Length==0)continue;
                double n;
                try {n=ReadForce(raw,r.Unit,inv);}
                catch{File.WriteAllText(Path.Combine(r.Dir,"Unexpected reply.txt"),raw);throw;}
                if(origin==0)lock(io) {
                    origin=t;
                    foreach(var item in before){Travel a=item;a.T-=origin;AddTravel(a);}
                    before.Clear();
                }
                var point=new Point(t-origin,n,utc,raw);
                lock(Gate) r.Add(point);
                recorder.Write(point);
                Gauge.Status("Ready",detail,true,n);last=t;
            }
        }
        void Record(IWire p,Run r,GaugeId gauge,string settings,string unit,bool inv,int prior,string detail) {
            r.Model=gauge.Model;r.GaugeSerial=gauge.Serial;r.PanelSerial=Known.Panel;r.Unit=unit;r.Setup=settings;
            Gauge.Active=true;
            try {
                using(recorder=new Recorder(r,Folder)) {
                    lock(io){firstTravel.Reset();origin=0;before.Clear();capture=true;}
                    try {
                        if(Panel.Port!="")firstTravel.WaitOne(400);
                        if(Stop||Quit)return;
                        Starting=false;Status="Recording";
                        p.Write("AOUT250\r");
                        ReadStream(p,r,inv,detail);
                    } finally {
                        lock(io)capture=false;
                        Finishing=true;
                        try {
                            string after=Restore(p,prior);
                            if(FieldOf(after,"AOUT")!=FieldOf(settings,"AOUT"))r.Note+=" Previous gauge rate not verified.";
                        } catch { r.Note+=" Check gauge output rate. USB restoration was not verified."; }
                    }
                }
            } finally {Gauge.Active=false;}
        }
        // A gauge that is read by request. There is no stream to start or stop and no settings
        // list to check: the mode, the filters and the polarity are whatever is set on the gauge.
        void RecordBasic(IWire p,Run r,GaugeId gauge,string unit,string detail,int places) {
            r.Model=gauge.Model;r.GaugeSerial=gauge.Serial;r.PanelSerial=Known.Panel;r.Unit=unit;r.Polled=true;
            r.Setup="Read with the ? request. Mode, filters and polarity are as set on the gauge.";
            Gauge.Active=true;
            try {
                using(recorder=new Recorder(r,Folder)) {
                    lock(io){firstTravel.Reset();origin=0;before.Clear();capture=true;}
                    try {
                        if(Panel.Port!="")firstTravel.WaitOne(400);
                        if(Stop||Quit)return;
                        Starting=false;Status="Recording";
                        Poll(p,r,detail,places);
                    } finally {
                        lock(io)capture=false;
                        Finishing=true;
                    }
                }
            } finally {Gauge.Active=false;}
        }
        // One request, one reading, as fast as the gauge answers. Each reading is timed at the
        // middle of its request, as the travel readings are. An answer is kept only if it is a
        // value with the run's unit and the gauge's usual number of decimals. Anything else is
        // the tail of a cut line, an error code or a line the gauge sent by itself: it is left
        // out, counted, and the line is left to fall silent before the next request.
        void Poll(IWire p,Run r,string detail,int places) {
            p.ReadTimeout=400;
            double last=Now,newton=Format.Newton(r.Unit);
            bool settle=true;int dropped=0,row=0;
            try {
                while(!Stop&&!Quit) {
                    if(Now-last>1.5)throw new IOException(row>0?"The gauge's answers could not be read. Check its Data Format.":"The gauge stopped answering. Check cable and power.");
                    if(settle||p.BytesToRead>0){Settle(p);settle=false;}
                    double begin=Now;
                    p.Write("?\r");
                    string raw;
                    try{raw=p.ReadLine().Trim();}
                    catch(TimeoutException) {
                        // The answer may only be late. It is waited for and dropped, so that it
                        // cannot be taken for the answer to the next request.
                        try{p.ReadLine();}catch(TimeoutException){}
                        settle=true;continue;
                    }
                    double end=Now;long utc=Utc();
                    double y=0,factor=0;string unit="";
                    bool good=raw.Length>0&&!raw.StartsWith("*")&&Format.Value(raw,out y,out unit)&&unit!="";
                    if(good)try{factor=Format.Newton(unit);}catch(FormatException){good=false;}
                    // Another unit is a setting changed on the gauge during the run, and that ends the run.
                    if(good&&factor!=newton) {
                        File.WriteAllText(Path.Combine(r.Dir,"Unexpected reply.txt"),raw);
                        throw new IOException("The gauge's unit changed during the run: "+raw);
                    }
                    if(!good||Places(raw)!=places) {
                        dropped++;settle=true;
                        if(++row>20) {
                            File.WriteAllText(Path.Combine(r.Dir,"Unexpected reply.txt"),raw);
                            throw new IOException("The gauge's answers could not be read: "+raw);
                        }
                        continue;
                    }
                    row=0;
                    double t=(begin+end)/2,n=y*factor;
                    if(origin==0)lock(io) {
                        origin=t;
                        foreach(var item in before){Travel a=item;a.T-=origin;AddTravel(a);}
                        before.Clear();
                    }
                    var point=new Point(t-origin,n,utc,raw);
                    lock(Gate) r.Add(point);
                    recorder.Write(point);
                    Gauge.Status("Ready",detail,true,n);last=end;
                }
            } finally {
                if(dropped>0)r.Note+=" "+dropped+(dropped==1?" unreadable answer was":" unreadable answers were")+" left out.";
            }
        }
        // An already streaming gauge has no quiet interval in which to read LIST.
        // Observe at idle. Only interrupt a recognized stream after Start run.
        bool CheckIncoming(IWire p,bool run,string id) {
            if(p.BytesToRead==0)return false;
            // Stopping a stream means writing to the device. One that has not named itself is
            // written to only to ask its name, and it cannot be asked while it is sending.
            GaugeId asked=Known.Gauge(id);
            if(asked==null||!asked.Proven)throw new IOException("It was sending data before it had named itself. Stop its automatic output first.");
            int valid=0;string previous=null;
            for(int i=0;i<5;i++) {
                double value;string unit;
                string raw=p.ReadLine().Trim();
                if(!Format.Value(raw,out value,out unit)){valid=0;continue;}
                double newtons=unit==""?double.NaN:value*Format.Newton(unit);
                valid=previous==unit?valid+1:1;previous=unit;
                if(valid<2)continue;
                if(!run) {
                    GaugeId known=Known.Gauge(id);
                    LiveDigits=Format.Digits(raw,unit);
                    Gauge.Status("Ready",p.PortName+" • "+(known==null?id:known.Name)+" • Already streaming "+raw+
                        ". Start run verifies mode, unit and polarity before saving.",true,newtons);
                    return true;
                }
                p.Write("AOUT0\r");Drain(p);p.ReadTimeout=600;
                return false;
            }
            throw new IOException("Unrecognized gauge data. Check the gauge display.");
        }
        // A gauge answers RM with a label and its model, and RS with a label and its serial number.
        static string LastWord(string reply) {
            string[] words=reply.Trim().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
            return words.Length<2?"":words[words.Length-1];
        }
        // What a device that has not named itself before turns out to be. True: it names itself,
        // as a Series 5 does, and seen holds its answers. False: it is a gauge read by request.
        // Only RM decides that, and only twice over: RM refused or unanswered, the reading
        // request answered, and RM refused or unanswered again. One slow or garbled answer does
        // not make a Series 5 gauge into something else, and a failure of RS is just a failure.
        static bool Names(IWire p,GaugeId known,out GaugeId seen) {
            seen=new GaugeId{Usb=known.Usb};
            for(int attempt=0;;attempt++) {
                try{seen.Model=LastWord(Ask(p,"RM"));break;}
                catch(Refused){if(attempt>0)return false;}
                catch(TimeoutException){if(attempt>0)return false;}
                string unit,raw;
                Reading(p,out unit,out raw);
            }
            if(!ModelWord.IsMatch(seen.Model))throw new IOException(Mismatch(known,seen.Model));
            seen.Serial=LastWord(Ask(p,"RS"));
            if(!SerialWord.IsMatch(seen.Serial)||!HasDigit(seen.Serial))throw new IOException(Mismatch(known,seen.Model+" "+seen.Serial));
            return true;
        }
        // The settings list of a gauge that has just named itself, or null for one that has none.
        // As with RM, one bad answer decides nothing: LIST refused or unanswered, the reading
        // request answered, and LIST refused or unanswered again. The lab's M4-012 answers RM and
        // RS and refuses LIST with *10, which its manual does not say.
        static string Lists(IWire p) {
            for(int attempt=0;;attempt++) {
                try{return Ask(p,"LIST");}
                catch(Refused){if(attempt>0)return null;}
                catch(TimeoutException){if(attempt>0)return null;}
                string unit,raw;
                Reading(p,out unit,out raw);
            }
        }
        // The gauge names itself before anything else is asked of it. One that BenchTrace has
        // used before must give the same model and serial number as it did then.
        GaugeId Identify(IWire p,GaugeId known) {
            var seen=new GaugeId{Usb=known.Usb};
            seen.Model=LastWord(Ask(p,"RM"));
            if(known.Proven?seen.Model!=known.Model:!ModelWord.IsMatch(seen.Model))throw new IOException(Mismatch(known,seen.Model));
            seen.Serial=LastWord(Ask(p,"RS"));
            if(known.Proven?seen.Serial!=known.Serial:!SerialWord.IsMatch(seen.Serial)||!HasDigit(seen.Serial))throw new IOException(Mismatch(known,seen.Model+" "+seen.Serial));
            return seen;
        }
        // A Mark-10 force gauge or indicator model starts with M and a digit, as in M5-50 or M7I.
        // A reading, a unit or an error code does not.
        static readonly Regex ModelWord=new Regex(@"\A[Mm][0-9][A-Za-z0-9.\-]{0,14}\z",RegexOptions.CultureInvariant);
        static readonly Regex SerialWord=new Regex(@"\A[A-Za-z0-9\-]{3,20}\z",RegexOptions.CultureInvariant);
        static bool HasDigit(string s){foreach(char c in s)if(c>='0'&&c<='9')return true;return false;}
        static string Mismatch(GaugeId known,string answer) {
            return known.Proven?"Unexpected gauge identity. Expected "+known.Name+", and the device answered "+answer.Trim()+".":
                "It did not answer as a Mark-10 gauge.";
        }
        void ForceLoop() {
            while(!Quit || Active) {
                if(!Active && Gauge.Port==""){start.WaitOne(200);continue;}
                bool run=Active,opened=false;
                string error="",id=Gauge.MatchId;
                try {
                    using(var p=new Guarded(connect(Gauge,id),Known,id,Role.Gauge)) {
                        opened=true;
                        Thread.Sleep(170);
                        GaugeId gauge=Known.Gauge(id);
                        if(gauge==null)throw new IOException("This device no longer has the role of force gauge.");
                        // A gauge read by request does not stream. A line from its DATA key is dropped.
                        if(gauge.Basic)Settle(p);
                        if(gauge.Basic||!CheckIncoming(p,run,id)) {
                            bool basic=gauge.Basic;string settings=null;
                            if(gauge.Proven) {
                                // A gauge that named itself before is asked again and has to give the same answers.
                                if(!gauge.Basic||gauge.Named)gauge=Identify(p,gauge);
                                if(!basic)settings=Ask(p,"LIST");
                            } else {
                                GaugeId seen;
                                if(!Names(p,gauge,out seen))basic=true;
                                else {
                                    // It names itself. A Series 5 lists its settings as well. A gauge that
                                    // refuses that is read by request, under the name it gave.
                                    settings=Lists(p);
                                    gauge=seen;
                                    if(settings==null){basic=true;gauge.Named=true;}
                                }
                            }
                            if(basic) {
                                string unit,raw;
                                double n=Reading(p,out unit,out raw);
                                if(!gauge.Basic){Known.LearnBasic(gauge);gauge=Known.Gauge(id)??gauge;}
                                LiveDigits=Format.Digits(raw,unit);
                                string detail=p.PortName+" • "+gauge.Name+" • read by request, in "+unit;
                                Gauge.Status("Ready",detail,true,n);
                                if(run)RecordBasic(p,Current,gauge,unit,detail,Places(raw));
                            } else {
                                string unit;bool inv;
                                // A settings list is proof enough of a gauge, even one in a mode BenchTrace cannot record from.
                                if(settings.Split(';').Length>=6)Known.Learn(gauge);
                                int prior=Setup(settings,out unit,out inv);
                                string raw=Ask(p,"?C");
                                double n=ReadForce(raw,unit,inv);
                                LiveDigits=Format.Digits(raw,unit);
                                string detail=p.PortName+" • "+gauge.Model+" "+gauge.Serial+" • "+settings;
                                Gauge.Status("Ready",detail,true,n);
                                if(run)Record(p,Current,gauge,settings,unit,inv,prior,detail);
                            }
                        }
                    }
                } catch(Exception ex) {
                    Fault(Gauge,ex);error=ex.Message;
                    if(opened&&Known.Failed(id))
                        Tell(ex is TimeoutException?"Serial "+id+" gave no answer and is no longer used. On the gauge: Serial/USB Settings, USB selected, baud rate 115,200.":
                            "Serial "+id+" is no longer used as a gauge. "+ex.Message);
                }
                if(run) {
                    Run r=Current;Finishing=true;Starting=false;
                    if(Status.StartsWith("Travel log error"))error=Status;
                    r.Note=(error+" "+r.Note).Trim();
                    Status="Saving tables…";
                    try {
                        if(r.Count>0){Files.Export(r,r.Dir,outputs);LastFolder=r.Dir;}
                        else Discard(r);
                        string said=(r.Note+" "+r.Problems).Trim();
                        Status=said!=""?said:(r.Count==0?"No force readings were received.":"Saved "+Path.GetFileName(r.Dir));
                    } catch(Exception ex){Status="The tables were not written. The raw logs are intact. "+ex.Message;}
                    Finishing=false;Active=false;
                }
                if(!Active && !Quit)start.WaitOne(1550);
            }
        }
    }
}

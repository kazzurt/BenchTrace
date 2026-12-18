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

    sealed class Devices {
        public const string ForceId="3927403", PanelId="4194239";
        const string USB=@"USB\VID_10C4&PID_83AA\";
        public readonly Link Gauge=new Link(), Panel=new Link();
        public volatile bool Quit,Stop,Active,Finishing,Starting;
        public volatile string Status="",LastFolder="",Folder;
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
        public Devices(string folder):this(folder,Ports,Open){}
        internal Devices(string folder,Func<Dictionary<string,string>> list,Func<Link,string,IWire> open){
            Folder=folder;enumerate=list;connect=open;
        }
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
            if(Active||!Gauge.Healthy||Quit)return;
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
        void Found(Link link,string port,string id) {
            if(link.Port==port)return;
            link.Status(port==""?"Offline":"Checking",port==""?"USB device not connected":port+" • Verifying replies");
            link.MatchId=id;link.Port=port;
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
            Gauge.Status("Offline","Waiting for M5-50 • "+ForceId);
            Panel.Status("Offline","Waiting for controller • "+PanelId);
            while(!Quit) {
                try {
                    var ports=enumerate();string a,b;
                    ports.TryGetValue(USB+ForceId,out a);ports.TryGetValue(USB+PanelId,out b);
                    Found(Gauge,a??"",ForceId);Found(Panel,b??"",PanelId);
                } catch(Exception ex) {
                    if(!Gauge.Active)Gauge.Status("USB error",ex.Message);
                    if(!Panel.Active)Panel.Status("USB error",ex.Message);
                }
                Pause(1500);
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
                if(Panel.Port==""){Pause(200);continue;}
                try {
                    using(var p=connect(Panel,PanelId)){
                        p.ReadTimeout=350;
                        Thread.Sleep(90);
                        do {
                            bool requested;lock(io) requested=capture;
                            double begin,end;
                            string raw=QueryTravel(p,out begin,out end);
                            var pt=new Travel((begin+end)/2,end-begin,Utc(),raw);
                            if(pt.Rtt>Run.MaxRtt)Panel.Status("Slow","Reply took over 120 ms. Excluded from alignment.");
                            else Panel.Status("Ready",p.PortName+" • "+PanelId+" • "+raw.Trim(),true,pt.Mm);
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
                        }while(Panel.Active && !Quit && Panel.Port==p.PortName);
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
            lock(Gate) {Current.PanelSerial=PanelId;Current.AddTravel(t);}
            recorder.Write(t);
        }
        static string Ask(IWire p,string cmd) {
            p.Write(cmd+"\r");
            string ans=p.ReadLine().Trim();
            if(ans.StartsWith("*"))throw new IOException(cmd+" returned "+ans);
            return ans;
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
        void Record(IWire p,Run r,string settings,string unit,bool inv,int prior,string detail) {
            r.Model="M5-50";r.GaugeSerial=ForceId;r.Unit=unit;r.Setup=settings;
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
        // An already streaming gauge has no quiet interval in which to read LIST.
        // Observe at idle. Only interrupt a recognized stream after Start run.
        bool CheckIncoming(IWire p,bool run) {
            if(p.BytesToRead==0)return false;
            int valid=0;string previous=null;
            for(int i=0;i<5;i++) {
                double value;string unit;
                string raw=p.ReadLine().Trim();
                if(!Format.Value(raw,out value,out unit)){valid=0;continue;}
                double newtons=unit==""?double.NaN:value*Format.Newton(unit);
                valid=previous==unit?valid+1:1;previous=unit;
                if(valid<2)continue;
                if(!run) {
                    Gauge.Status("Ready",p.PortName+" • "+ForceId+" • Already streaming "+raw+
                        ". Start run verifies mode, unit and polarity before saving.",true,newtons);
                    return true;
                }
                p.Write("AOUT0\r");Drain(p);p.ReadTimeout=600;
                return false;
            }
            throw new IOException("Unrecognized gauge data. Check the M5-50 display.");
        }
        void ForceLoop() {
            while(!Quit || Active) {
                if(!Active && Gauge.Port==""){start.WaitOne(200);continue;}
                bool run=Active;
                string error="";
                try {
                    using(var p=connect(Gauge,ForceId)) {
                        Thread.Sleep(170);
                        if(!CheckIncoming(p,run)) {
                            if(!Ask(p,"RM").EndsWith(" M5-50") || !Ask(p,"RS").EndsWith(" "+ForceId))
                                throw new IOException("Unexpected gauge identity.");
                            string settings=Ask(p,"LIST"),unit;bool inv;
                            int prior=Setup(settings,out unit,out inv);
                            double n=ReadForce(Ask(p,"?C"),unit,inv);
                            string detail=p.PortName+" • "+ForceId+" • "+settings;
                            Gauge.Status("Ready",detail,true,n);
                            if(run)Record(p,Current,settings,unit,inv,prior,detail);
                        }
                    }
                } catch(Exception ex){Fault(Gauge,ex);error=ex.Message;}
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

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
        // One simulated Mark-10 USB device. Kind 0 is a Series 5 gauge and 1 a stand's control
        // panel. 2 and 3 are neither and take whatever is written to them: 2 answers every command
        // with a line that is no model, and 3 sends force readings without being asked. 4 is a
        // Series 4 gauge: it answers the reading request and refuses everything else with *10.
        public sealed class Unit {
            public string Usb="",Port="",Model="",Serial="";
            public int Kind,Writes;
            public volatile bool Plugged,NoUnit;
            public volatile string Sent="",Last="",Distinct="";
            public volatile int Wait=60;      // milliseconds a Series 4 takes to answer
            public int Names;                 // how often it was asked to name itself
            public int Lists;                 // how often it was asked for its settings
            public volatile bool SelfNames;   // a Series 4 that answers RM and RS, as the lab's M4-012 does, and refuses the rest
            public volatile bool Silent;      // a Series 4 that ignores a command it does not know instead of refusing it
            public volatile bool Mute;        // it has stopped answering
            public volatile bool RefuseRS;    // a Series 5 that answers RM and refuses RS
            public volatile int Cut;          // this many of its next answers arrive without their beginning
            public volatile int Late;         // this many of its next answers arrive only after the request has timed out
            public volatile bool Data;        // its DATA key is pressed: it sends a reading nobody asked for
            public volatile string Stray="";  // a line waiting to be read that answers no request
            public double StrayAt;            // when that line arrives
        }
        public readonly List<Unit> Units=new List<Unit>();
        public Unit Add(string usb,int kind,string model="") {
            var u=new Unit{Usb=usb,Kind=kind,Model=model,Serial=usb};
            lock(Units){u.Port="SIM"+(Units.Count+1);Units.Add(u);}
            return u;
        }
        // The gauge and the control panel a new installation knows.
        public VirtualRig(){Add(Roster.FirstGauge,0,Roster.FirstModel);Add(Roster.FirstPanel,1);}
        public bool Available {get{return Units[0].Plugged&&Units[1].Plugged;}set{Units[0].Plugged=value;Units[1].Plugged=value;}}
        public volatile int Rate=125;
        public volatile bool Interrupt,Unsafe,AutoOutput=true,Profile;
        public volatile int Replies;
        public double Zero; // when the scripted test piece starts loading
        public Dictionary<string,string> List() {
            var ports=new Dictionary<string,string>();
            lock(Units)foreach(Unit u in Units)if(u.Plugged)ports.Add(@"USB\VID_10C4&PID_83AA\"+u.Usb,u.Port);
            return ports;
        }
        // As the real ports do: the device must still be there, on the port its serial number was found on.
        public IWire Connect(Link link,string id) {
            Unit unit=null;
            lock(Units)foreach(Unit u in Units)if(u.Usb==id)unit=u;
            if(unit==null||!unit.Plugged||link.Port!=unit.Port||link.MatchId!=id)throw new IOException("Device disconnected.");
            return new Emulation(this,unit);
        }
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
            readonly Unit unit;
            readonly bool panel;
            string last="";
            bool streaming,pending;
            int n;
            public int ReadTimeout {get;set;}
            public int BytesToRead{get{return panel?12:streaming?20:unit.Kind==4&&unit.Stray!=""&&Devices.Now>=unit.StrayAt?unit.Stray.Length:0;}}
            public string PortName{get{return unit.Port;}}
            bool echoed;
            public Emulation(VirtualRig r,Unit u){rig=r;unit=u;panel=u.Kind==1;streaming=(u.Kind==0 && rig.AutoOutput)||u.Kind==3;}
            public void SkipPending(){if(unit.Kind==4&&Devices.Now>=unit.StrayAt)unit.Stray="";}
            public void Dispose(){}
            public void Write(string cmd) {
                Interlocked.Increment(ref unit.Writes);unit.Last=cmd;
                if(cmd=="RM\r")Interlocked.Increment(ref unit.Names);
                if(cmd=="LIST\r")Interlocked.Increment(ref unit.Lists);
                if(!panel&&unit.Sent.Length<400)unit.Sent+=cmd.Replace("\r","")+" ";
                if(!panel&&!unit.Distinct.Contains("["+cmd.Replace("\r","")+"]"))unit.Distinct+="["+cmd.Replace("\r","")+"]";
                if(panel&&cmd!="x"){rig.Unsafe=true;throw new Exception("Unapproved stand command");}
                last=cmd;
                if(panel){echoed=false;return;}
                if(unit.Kind>=2){pending=true;return;}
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
                if(unit.Kind==2) {
                    if(!pending)throw new TimeoutException();
                    pending=false;return "0 02.859 in\r";
                }
                if(unit.Kind==4) {
                    // A line that is on its way is what the next read gets, whatever was asked.
                    if(unit.Stray!="") {
                        while(Devices.Now<unit.StrayAt)Thread.Sleep(5);
                        string stray=unit.Stray;unit.Stray="";pending=false;
                        return stray+"\r";
                    }
                    if(!pending||unit.Mute)throw new TimeoutException();
                    pending=false;
                    if(last!="?\r") {
                        if(unit.SelfNames&&last=="RM\r")return "Model No: "+unit.Model+"\r";
                        if(unit.SelfNames&&last=="RS\r")return "Serial No: "+unit.Serial+"\r";
                        if(unit.Silent)throw new TimeoutException();
                        return "*10\r";
                    }
                    Thread.Sleep(unit.Wait);
                    // An answer that comes too late: the request times out, and the answer arrives 60 ms after that.
                    if(unit.Late>0){unit.Late--;unit.StrayAt=Devices.Now+.06;unit.Stray="9.9999 N";throw new TimeoutException();}
                    // A reading sent from the DATA key lands in the buffer once the line is idle.
                    if(unit.Data){unit.Data=false;unit.StrayAt=0;unit.Stray="8.8888 N";}
                    string full=Format.N(.2534+.0001*(++n%50),"0.0000")+(unit.NoUnit?"":" N");
                    // The tail of a line whose beginning was lost: "34 N" in place of "0.2534 N".
                    if(unit.Cut>0){unit.Cut--;return full.Substring(4)+"\r";}
                    return full+"\r";
                }
                if(streaming) {
                    Thread.Sleep(4);
                    if(!rig.Profile)return "1.30 N\r";
                    double y=Force(rig.Elapsed)+.02*Math.Sin(++n*.63);
                    return Format.N(Math.Round(y*20)/20,"0.00")+" N\r";
                }
                switch(last){
                    case "RM\r":return "Model No: "+unit.Model+"\r";
                    case "RS\r":return unit.RefuseRS?"*10\r":"Serial No: "+unit.Serial+"\r";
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
        // Changing the gauge. A device nobody has given a role is never written to, a new gauge
        // names itself, a known one is recognised again, and a device that does not answer as a
        // gauge loses the role.
        public static void Swap(string dir) {
            var rig=new VirtualRig{AutoOutput=false};
            Unit first=rig.Units[0],stand=rig.Units[1],second=rig.Add("5550001",0,"M5-100"),other=rig.Add("7770002",2),talker=rig.Add("8880003",3);
            var known=new Roster();
            var d=new Devices(dir,rig.List,rig.Connect,known);
            try {
                d.Monitor();
                stand.Plugged=true;second.Plugged=true;
                Until(()=>d.Panel.Healthy&&d.Unassigned().Contains("5550001"),5500,"a new device is listed");
                Thread.Sleep(2000);
                if(d.Gauge.Healthy||second.Writes!=0||!d.Gauge.Detail.Contains("5550001"))throw new Exception("A device with no role was used. Sent: "+second.Sent+" "+d.Gauge.Detail);
                Console.WriteLine("PASS  A new Mark-10 device is listed for the user, and nothing is sent to it before it has a role");

                known.Set("5550001",Role.Gauge);
                Until(()=>d.Gauge.Healthy&&d.Using!=null,5500,"the new gauge answers");
                GaugeId g=known.Gauge("5550001");
                if(g.Model!="M5-100"||g.Serial!="5550001"||!d.Gauge.Detail.Contains("M5-100 5550001")||!second.Sent.StartsWith("RM RS LIST ?C"))
                    throw new Exception("The new gauge was not read correctly: "+d.Gauge.Detail+" Sent: "+second.Sent);
                d.Begin(new Options(),new RunInfo{Specimen="SWAP 01"});
                Until(()=>d.Current!=null&&d.Current.Count>60&&d.Current.Positions.Count>4,4500,"recording on the new gauge");
                d.Stop=true;
                Until(()=>!d.Active,4000,"the run on the new gauge stops");
                Run r=d.Current;
                string meta=File.ReadAllText(Path.Combine(r.Dir,"Instruments.txt"));
                var replay=Files.Load(Path.Combine(r.Dir,"Raw force.csv"),r.Opt);
                if(r.Note!=""||r.Model!="M5-100"||r.GaugeSerial!="5550001"||r.PanelSerial!=Roster.FirstPanel||!meta.Contains("Model=M5-100")||!meta.Contains("Gauge=5550001")||
                    !meta.Contains("Panel="+Roster.FirstPanel)||replay.Model!="M5-100"||replay.GaugeSerial!="5550001"||replay.PanelSerial!=Roster.FirstPanel)
                    throw new Exception("The run does not name the new gauge. "+r.Note+" "+meta);
                Console.WriteLine("PASS  A device given the gauge role names itself, and the run's files carry its model and serial number");

                // The count is taken the moment the role is gone, not after the next look for devices.
                Until(()=>d.Gauge.Healthy,5000,"the gauge is ready after its run");
                known.Set("5550001",Role.NotUsed);
                int writes=second.Writes;
                known.Set(Roster.FirstPanel,Role.NotUsed);
                int asks=stand.Writes;
                Thread.Sleep(2200);
                if(second.Writes!=writes||d.Gauge.Healthy)throw new Exception("A gauge that had lost its role was still written to");
                if(stand.Writes!=asks||d.Panel.Healthy||!d.Panel.Detail.Contains("No control panel"))throw new Exception("A control panel without the role was still asked for travel: "+d.Panel.Detail);
                known.Set(Roster.FirstPanel,Role.Panel);known.Set("5550001",Role.Gauge);
                Until(()=>d.Panel.Healthy&&d.Gauge.Healthy&&d.Using!=null,7000,"both are used again");
                Console.WriteLine("PASS  A gauge or a control panel that loses its role is sent nothing more from that moment");

                second.Plugged=false;first.Plugged=true;
                Until(()=>d.Gauge.Healthy&&d.Gauge.MatchId==Roster.FirstGauge&&d.Gauge.Detail.Contains("M5-50 "+Roster.FirstGauge),7000,"the first gauge is recognised again");
                if(d.Unassigned().Count!=0)throw new Exception("A gauge used before was listed as a new device");
                Console.WriteLine("PASS  A gauge used before is recognised again when it is connected, and is not listed as new");

                second.Plugged=true;
                Until(()=>!d.Gauge.Healthy&&d.Gauge.Label=="Two gauges",7000,"two gauges are refused");
                Thread.Sleep(400);
                int a=first.Writes,b=second.Writes;
                Thread.Sleep(2000);
                if(first.Writes!=a||second.Writes!=b||!d.Gauge.Detail.Contains("M5-50")||!d.Gauge.Detail.Contains("M5-100"))
                    throw new Exception("With two gauges connected one was still used: "+d.Gauge.Detail);
                Console.WriteLine("PASS  With two gauges connected neither is used, and the message names both");

                second.Plugged=false;
                Until(()=>d.Gauge.Healthy&&d.Gauge.MatchId==Roster.FirstGauge,7000,"one gauge again");
                first.Model="M5-20";
                Until(()=>!d.Gauge.Healthy&&d.Gauge.Detail.Contains("Unexpected gauge identity"),8000,"a changed model is refused");
                Thread.Sleep(300);
                if(first.Last!="RM\r")throw new Exception("More was asked of a gauge whose model had changed: "+first.Last);
                first.Model="M5-50";first.Serial="1110001";
                Until(()=>!d.Gauge.Healthy&&d.Gauge.Detail.Contains("1110001"),8000,"a changed serial number is refused");
                Thread.Sleep(300);
                if(first.Last!="RS\r")throw new Exception("More was asked of a gauge whose serial number had changed: "+first.Last);
                first.Serial=Roster.FirstGauge;
                Until(()=>d.Gauge.Healthy,7000,"the gauge is accepted again");
                Console.WriteLine("PASS  A known gauge that answers with another model or serial number is asked nothing more");

                first.Plugged=false;other.Plugged=true;
                Until(()=>d.Unassigned().Contains("7770002")&&!d.Gauge.Healthy,7000,"a third device is listed");
                known.Set("7770002",Role.Gauge);
                Until(()=>known.Of("7770002")==Role.None,15000,"the role is taken away");
                string note=d.TakeNote();
                Thread.Sleep(1500);
                if(other.Writes!=Roster.MaxTries||other.Sent.Trim()!="RM RM RM"||note==null||!note.Contains("7770002"))
                    throw new Exception("A device that is not a gauge was handled wrongly. Sent: "+other.Sent+" Note: "+note);
                other.Plugged=false;talker.Plugged=true;
                Until(()=>d.Unassigned().Contains("8880003"),7000,"a sending device is listed");
                known.Set("8880003",Role.Gauge);
                Until(()=>known.Of("8880003")==Role.None,15000,"the role is taken away from a sending device");
                note=d.TakeNote();
                Thread.Sleep(1500);
                if(talker.Writes!=0||note==null||!note.Contains("8880003")||d.Gauge.Healthy||rig.Unsafe)
                    throw new Exception("A device that was already sending was handled wrongly. Sent: "+talker.Sent+" Note: "+note);
                Console.WriteLine("PASS  A device that answers with no model is sent the identity query three times and nothing else, one that is already sending is sent nothing, and both lose the role");
            } finally {d.Close();Until(()=>d.Closed,5000,"release");}
        }
        // A Series 4 gauge knows only the reading request. It is recognised by refusing RM twice
        // and answering ? in between, read one request at a time, and named by the user.
        public static void Series4(string dir) {
            var rig=new VirtualRig{AutoOutput=false};
            Unit stand=rig.Units[1],m4=rig.Add("4012345",4),quiet=rig.Add("4099999",4),five=rig.Add("5550009",0,"M5-200");
            quiet.Silent=true;five.RefuseRS=true;
            var known=new Roster();
            var d=new Devices(dir,rig.List,rig.Connect,known);
            Func<string,Run> record=delegate(string specimen) {
                d.Begin(new Options(),new RunInfo{Specimen=specimen});
                Until(()=>d.Active&&d.Current!=null&&d.Current.Count>25&&d.Current.Positions.Count>4,9000,"recording by request");
                return d.Current;
            };
            try {
                d.Monitor();
                stand.Plugged=true;m4.Plugged=true;
                Until(()=>d.Panel.Healthy&&d.Unassigned().Contains("4012345"),5500,"the Series 4 gauge is listed");
                known.Set("4012345",Role.Gauge);
                Until(()=>d.Gauge.Healthy&&d.Using!=null,6000,"the Series 4 gauge answers");
                GaugeId g=known.Gauge("4012345");
                if(!g.Basic||g.Model!=""||g.Serial!="4012345"||!m4.Sent.StartsWith("RM ? RM ? ")||d.LiveDigits!=4||!d.Gauge.Detail.Contains("read by request"))
                    throw new Exception("The Series 4 gauge was not taken as one read by request: "+d.Gauge.Detail+" Sent: "+m4.Sent);
                Console.WriteLine("PASS  A gauge that refuses twice to name itself and answers the reading request in between is taken as a Series 4 gauge");

                known.Name("4012345","M4-012");
                Run r=record("M4 01");
                d.Stop=true;
                Until(()=>!d.Active,4000,"the run on the Series 4 gauge stops");
                string meta=File.ReadAllText(Path.Combine(r.Dir,"Instruments.txt")),analysis=File.ReadAllText(Path.Combine(r.Dir,"Analysis.txt"));
                var replay=Files.Load(Path.Combine(r.Dir,"Raw force.csv"),r.Opt);
                double rate=(r.Count-1)/r.End;
                if(r.Note!=""||r.Model!="M4-012"||r.GaugeSerial!="4012345"||!r.Polled||r.Stats.Gaps!=0||r.Digits!=4||rate<8||rate>17||
                    !meta.Contains("Model=M4-012")||!meta.Contains("Gauge=4012345")||!meta.Contains("Protocol=polled")||!analysis.Contains("Force gaps >250 ms: 0")||
                    !replay.Polled||replay.Stats.Gaps!=0||replay.Count!=r.Count||replay.Digits!=4||replay.Model!="M4-012"||m4.Distinct!="[RM][?]"||m4.Names!=2||rig.Unsafe)
                    throw new Exception("The run from the Series 4 gauge is wrong. "+r.Note+" gaps "+r.Stats.Gaps+", "+Format.F(rate,1)+" per second, sent "+m4.Distinct+", RM "+m4.Names+" times. "+meta);
                Console.WriteLine("PASS  A Series 4 gauge is read one request at a time ("+Format.F(rate,0)+" readings per second here) with no gaps counted over 250 ms, its run carries the model the user entered, and it was asked to name itself twice and never again");

                // Answers that arrive without their beginning, answers that arrive after their request
                // has timed out, and a reading sent from the DATA key must not become readings. The
                // late and unasked ones carry 9.9999 N and 8.8888 N, which no proper answer does.
                r=record("M4 02");
                m4.Cut=3;
                int had=r.Count;
                Until(()=>m4.Cut==0&&r.Count>had+10,6000,"readings after the cut answers");
                m4.Late=2;had=r.Count;
                Until(()=>m4.Late==0&&r.Count>had+10,8000,"readings after the late answers");
                m4.Data=true;had=r.Count;
                Until(()=>!m4.Data&&r.Count>had+10,6000,"readings after the DATA key");
                d.Stop=true;
                Until(()=>!d.Active,4000,"the second run stops");
                double top=0;foreach(Point pt in r.Force)top=Math.Max(top,Math.Abs(pt.Y));
                if(top>1||!r.Note.Contains("3 unreadable answers were left out")||m4.Stray!="")throw new Exception("An answer that belonged to no request became a reading: largest "+Format.F(top,4)+" N. "+r.Note);
                Console.WriteLine("PASS  An answer without its beginning, an answer that arrives after its request timed out, and a reading sent from the DATA key are all left out, not recorded as a force");

                // A gauge that stops answering ends the run with what it had, and says so.
                r=record("M4 03");
                m4.Mute=true;
                Until(()=>!d.Active,8000,"the run ends when the gauge stops answering");
                if(!r.Note.Contains("stopped answering")||r.Count<25||!File.Exists(Path.Combine(r.Dir,"Results.csv")))throw new Exception("A silent gauge was not reported: "+r.Note);
                m4.Mute=false;
                Until(()=>d.Gauge.Healthy,7000,"the gauge is used again");
                m4.NoUnit=true;
                Until(()=>!d.Gauge.Healthy&&d.Gauge.Detail.Contains("Numeric + Units"),8000,"readings without a unit are refused");
                m4.NoUnit=false;
                Until(()=>d.Gauge.Healthy,7000,"the gauge is used again");
                if(known.Of("4012345")!=Role.Gauge||!known.Gauge("4012345").Basic)throw new Exception("A known Series 4 gauge lost its role");
                Console.WriteLine("PASS  A Series 4 gauge that stops answering ends the run with a message and the readings so far, and readings without a unit are refused with the setting to change");

                // A Series 4 that ignores RM instead of refusing it, and a Series 5 that refuses RS.
                m4.Plugged=false;quiet.Plugged=true;
                Until(()=>d.Unassigned().Contains("4099999"),7000,"the second Series 4 is listed");
                known.Set("4099999",Role.Gauge);
                Until(()=>d.Gauge.Healthy&&d.Gauge.MatchId=="4099999",9000,"the silent Series 4 answers");
                if(!known.Gauge("4099999").Basic||!quiet.Sent.StartsWith("RM ? RM ? ")||quiet.Names!=2)throw new Exception("A Series 4 that ignores RM was not taken as one: "+quiet.Sent);
                quiet.Plugged=false;five.Plugged=true;
                Until(()=>d.Unassigned().Contains("5550009"),7000,"the Series 5 gauge is listed");
                known.Set("5550009",Role.Gauge);
                Until(()=>known.Of("5550009")==Role.None,15000,"a Series 5 that refuses RS loses the role");
                if(five.Distinct!="[RM][RS]"||five.Names!=Roster.MaxTries||d.TakeNote()==null||rig.Unsafe)throw new Exception("A Series 5 that refused RS was handled wrongly: "+five.Distinct+", RM "+five.Names+" times");
                Console.WriteLine("PASS  A Series 4 that ignores RM is recognised as well, and a Series 5 gauge whose RS fails is never taken for a Series 4: it loses the role after three tries");
            } finally {d.Close();Until(()=>d.Closed,5000,"release");}
        }
        // The Series 4 gauge as the lab's M4-012 answered on 22 December 2026: it gives its model
        // and serial number and refuses the settings list. It is read by request under the name
        // it gave, and nobody is asked to type a model.
        public static void Series4Named(string dir) {
            var rig=new VirtualRig{AutoOutput=false};
            Unit stand=rig.Units[1],m4=rig.Add("4012345",4,"M4-012");
            m4.SelfNames=true;m4.Serial="3405678";
            var known=new Roster();
            var d=new Devices(dir,rig.List,rig.Connect,known);
            try {
                d.Monitor();
                stand.Plugged=true;m4.Plugged=true;
                Until(()=>d.Panel.Healthy&&d.Unassigned().Contains("4012345"),5500,"the gauge is listed");
                known.Set("4012345",Role.Gauge);
                Until(()=>d.Gauge.Healthy&&d.Using!=null,7000,"the gauge answers");
                GaugeId g=known.Gauge("4012345");
                if(!g.Basic||!g.Named||g.Model!="M4-012"||g.Serial!="3405678"||!m4.Sent.StartsWith("RM RS LIST ? LIST ? ")||m4.Lists!=2||
                    !d.Gauge.Detail.Contains("M4-012 3405678")||!d.Gauge.Detail.Contains("read by request"))
                    throw new Exception("A gauge that names itself and refuses LIST was not taken as one read by request: "+d.Gauge.Detail+" Sent: "+m4.Sent);
                Thread.Sleep(4000);
                if(m4.Lists!=2||m4.Distinct!="[RM][RS][LIST][?]"||known.Of("4012345")!=Role.Gauge||!d.Gauge.Healthy)
                    throw new Exception("The settings list was asked for again, or the gauge was dropped: LIST "+m4.Lists+" times, sent "+m4.Distinct);
                Console.WriteLine("PASS  A gauge that gives its model and serial number and refuses the settings list twice is read by request under its own name, and is not asked for the list again");

                d.Begin(new Options(),new RunInfo{Specimen="M4 named"});
                Until(()=>d.Active&&d.Current!=null&&d.Current.Count>25&&d.Current.Positions.Count>4,9000,"recording by request");
                d.Stop=true;
                Until(()=>!d.Active,4000,"the run stops");
                Run r=d.Current;
                string meta=File.ReadAllText(Path.Combine(r.Dir,"Instruments.txt"));
                var saved=new Roster();saved.Clear();
                foreach(var line in known.Lines())saved.Read(line.Key,line.Value);
                GaugeId kept=saved.Gauge("4012345");
                if(r.Note!=""||r.Model!="M4-012"||r.GaugeSerial!="3405678"||!r.Polled||r.Stats.Gaps!=0||!meta.Contains("Model=M4-012")||!meta.Contains("Gauge=3405678")||
                    !meta.Contains("Protocol=polled")||kept==null||!kept.Basic||!kept.Named||kept.Model!="M4-012"||kept.Serial!="3405678"||rig.Unsafe)
                    throw new Exception("The run from the named Series 4 gauge is wrong. "+r.Note+" "+meta);
                m4.Model="M4-025";
                Until(()=>!d.Gauge.Healthy&&d.Gauge.Detail.Contains("Unexpected gauge identity"),8000,"a changed model is refused");
                m4.Model="M4-012";m4.Serial="3400000";
                Until(()=>!d.Gauge.Healthy&&d.Gauge.Detail.Contains("3400000"),8000,"a changed serial number is refused");
                m4.Serial="3405678";
                Until(()=>d.Gauge.Healthy,7000,"the gauge is accepted again");
                if(m4.Lists!=2||m4.Distinct!="[RM][RS][LIST][?]")throw new Exception("After the run the gauge was sent something else: LIST "+m4.Lists+" times, "+m4.Distinct);
                Console.WriteLine("PASS  Its run carries the model and serial number the gauge gave, it is remembered that way, and it has to give the same answers at every connection");
            } finally {d.Close();Until(()=>d.Closed,5000,"release");}
        }
        // A Series 4 gauge in the real window: the model is asked for, and asked for again when the gauge is added a second time.
        public static void Series4Window(string folder,string data) {
            var rig=new VirtualRig{AutoOutput=false};
            Unit m4=rig.Add("4012345",4);
            rig.Units[1].Plugged=true;m4.Plugged=true;
            string file=Path.Combine(data,"settings.txt");
            var settings=AppSettings.Load(file);
            settings.DataFolder=data;
            var device=new Devices(data,rig.List,rig.Connect,settings.Known);
            var session=new Session(settings,device){Hidden=true};
            Faults.Override=Path.Combine(data,"Fault log");
            int step=0,asked=0;Exception failure=null;double deadline=Devices.Now+45,mark=0;
            ThreadExceptionEventHandler onFault=delegate(object o,ThreadExceptionEventArgs e){if(failure==null)failure=e.Exception;Application.ExitThread();};
            Application.ThreadException+=onFault;
            var confirm=InstrumentsForm.Confirm;var model=ModelForm.Ask;
            InstrumentsForm.Confirm=delegate(IWin32Window owner,string usb){return true;};
            ModelForm.Ask=delegate(IWin32Window owner,string usb,string current){asked++;return usb=="4012345"?"M4-012":null;};
            session.Tick=delegate(MainWindow w) {
                if(failure!=null)return;
                if(Devices.Now>deadline){failure=new Exception("The Series 4 window test timed out at step "+step+". "+device.Gauge.Detail+" | "+w.NoticeText);Application.ExitThread();return;}
                switch(step) {
                    case 0:
                        if(!w.NoticeText.Contains("Is it a force gauge")||!device.Panel.Healthy)break;
                        Client(w).Dispose();
                        w.Act(ActionId.NoticeA);step=1;break;
                    case 1:
                        if(!w.NoticeText.Contains("cannot report its model")||!device.Gauge.Healthy)break;
                        Save(Client(w),folder,"Window Series 4 model question");
                        w.Act(ActionId.NoticeA);mark=Devices.Now;step=2;break;
                    case 2:
                        if(device.Using==null||device.Using.Model!="M4-012"||w.NoticeText!=""||Devices.Now-mark<1)break;
                        Save(Client(w),folder,"Window Series 4 ready");
                        // Taken off the list and added again: it has to be asked about again.
                        device.Known.Set("4012345",Role.NotUsed);device.Known.Set("4012345",Role.Gauge);step=3;break;
                    case 3:
                        if(!w.NoticeText.Contains("cannot report its model"))break;
                        step=4;w.Close();break;
                }
            };
            int faults;
            try {
                device.Monitor();
                faults=Program.Run(session);
            } finally {InstrumentsForm.Confirm=confirm;ModelForm.Ask=model;Application.ThreadException-=onFault;session.Tick=null;Faults.Override="";}
            if(failure!=null)throw new Exception("Series 4 window test failed at step "+step+": "+failure.Message,failure);
            GaugeId saved=AppSettings.Load(file).Known.Gauge("4012345");
            if(step!=4||faults!=0||asked!=1||saved==null||!saved.Basic||!device.Closed||rig.Unsafe)
                throw new Exception("The Series 4 gauge was not set up from the window. Step "+step+", faults "+faults+", asked "+asked);
            Console.WriteLine("PASS  The window asks for the model of a Series 4 gauge, names the gauge in the band once it is entered, keeps the gauge in the settings file, and asks again when the gauge is taken off the list and added back");
        }
        // The question about a new device, asked and answered in the real window.
        public static void NewGauge(string folder,string data) {
            var rig=new VirtualRig{AutoOutput=false};
            Unit second=rig.Add("5550001",0,"M5-100");
            rig.Units[1].Plugged=true;second.Plugged=true;
            string file=Path.Combine(data,"settings.txt");
            var settings=AppSettings.Load(file);
            settings.DataFolder=data;
            var device=new Devices(data,rig.List,rig.Connect,settings.Known);
            var session=new Session(settings,device){Hidden=true};
            Faults.Override=Path.Combine(data,"Fault log");
            int step=0,answers=0;Exception failure=null;double deadline=Devices.Now+45,mark=0;
            ThreadExceptionEventHandler onFault=delegate(object o,ThreadExceptionEventArgs e){if(failure==null)failure=e.Exception;Application.ExitThread();};
            Application.ThreadException+=onFault;
            // The confirmation is declined the first time and accepted the second.
            var confirm=InstrumentsForm.Confirm;
            InstrumentsForm.Confirm=delegate(IWin32Window owner,string usb){return usb=="5550001"&&++answers>1;};
            session.Tick=delegate(MainWindow w) {
                if(failure!=null)return;
                if(Devices.Now>deadline){failure=new Exception("The new gauge test timed out at step "+step+". "+device.Gauge.Detail);Application.ExitThread();return;}
                switch(step) {
                    case 0:
                        if(!w.NoticeText.Contains("5550001")||!device.Panel.Healthy)break;
                        mark=Devices.Now;step=1;break;
                    case 1:
                        if(Devices.Now-mark<2)break;
                        if(second.Writes!=0)throw new Exception("The new device was written to before the question was answered");
                        Save(Client(w),folder,"Window new gauge question");
                        w.Act(ActionId.NoticeA);mark=Devices.Now;step=2;break;
                    case 2:
                        // Declined at the confirmation: the question comes back and still nothing is sent.
                        if(Devices.Now-mark<1.5||!w.NoticeText.Contains("5550001"))break;
                        if(answers!=1||second.Writes!=0||device.Known.Of("5550001")!=Role.None)throw new Exception("Declining the confirmation did not leave the device alone");
                        w.Act(ActionId.NoticeA);step=3;break;
                    case 3:
                        if(!device.Gauge.Healthy||device.Using==null||w.NoticeText!="")break;
                        mark=Devices.Now;step=4;break;
                    case 4:
                        if(Devices.Now-mark<1)break;
                        Save(Client(w),folder,"Window new gauge ready");
                        rig.Units[0].Plugged=true;step=5;break;
                    case 5:
                        if(!w.NoticeText.Contains("Two force gauges")||device.Gauge.Healthy)break;
                        Save(Client(w),folder,"Window two gauges");
                        rig.Units[0].Plugged=false;step=6;break;
                    case 6:
                        if(w.NoticeText!=""||!device.Gauge.Healthy)break;
                        step=7;w.Close();break;
                }
            };
            int faults;
            try {
                device.Monitor();
                faults=Program.Run(session);
            } finally {InstrumentsForm.Confirm=confirm;Application.ThreadException-=onFault;session.Tick=null;Faults.Override="";}
            if(failure!=null)throw new Exception("New gauge test failed at step "+step+": "+failure.Message,failure);
            var saved=AppSettings.Load(file).Known;
            GaugeId g=saved.Gauge("5550001");
            if(step!=7||faults!=0||answers!=2||g==null||g.Model!="M5-100"||g.Serial!="5550001"||saved.Gauge(Roster.FirstGauge)==null||saved.Panel!=Roster.FirstPanel||!device.Closed||rig.Unsafe)
                throw new Exception("The new gauge was not set up from the window. Step "+step+", faults "+faults+", answers "+answers);
            Console.WriteLine("PASS  The window asks about a new device and sends it nothing while the question is open or declined. Accepting makes it the gauge and saves it, and a second gauge is refused with a message");
        }
        // The offer of a newer version in the real window, and the one click that installs it.
        // The network and the program file are stand-ins. The offer arrives during a recording.
        public static void UpdateOffer(string folder,string data) {
            var rig=new VirtualRig{AutoOutput=false,Available=true};
            var settings=AppSettings.Load(Path.Combine(data,"settings.txt"));
            settings.DataFolder=data;settings.Specimen="UPD-01";
            var device=new Devices(data,rig.List,rig.Connect,settings.Known);
            var session=new Session(settings,device){Hidden=true};
            Faults.Override=Path.Combine(data,"Fault log");
            string program=Path.Combine(data,"BenchTrace.exe");
            File.WriteAllText(program,"the program in use");
            byte[] fresh=File.ReadAllBytes(System.Reflection.Assembly.GetExecutingAssembly().Location);
            var release=new Release{Version=App.Version,Hash=Updater.Sha256(fresh),Notes="Faster saving."};
            int step=0,fetched=0;Exception failure=null;double deadline=Devices.Now+50,mark=0;string run="";
            ThreadExceptionEventHandler onFault=delegate(object o,ThreadExceptionEventArgs e){if(failure==null)failure=e.Exception;Application.ExitThread();};
            Application.ThreadException+=onFault;
            var fetch=Updater.Fetch;var self=Updater.Self;
            Updater.Fetch=delegate(string url){fetched++;if(url!=release.Url)throw new IOException("Unexpected address "+url);return fresh;};
            Updater.Self=delegate{return program;};
            session.Tick=delegate(MainWindow w) {
                if(failure!=null)return;
                if(Devices.Now>deadline){failure=new Exception("The update test timed out at step "+step+". "+device.Status);Application.ExitThread();return;}
                Run r=device.Current;
                switch(step) {
                    case 0:
                        if(!device.Gauge.Healthy||w.NoticeText!="")break;
                        Client(w).Dispose();      // an off-screen window is painted only when a picture of it is taken, and it acts only once it has been
                        w.Act(ActionId.Start);step=1;break;
                    case 1:
                        if(!device.Active||r==null||r.Count<60)break;
                        session.Offer=release;mark=Devices.Now;step=2;break;
                    case 2:
                        // A newer version found while a run is recording is not put on screen.
                        if(Devices.Now-mark<1.5)break;
                        if(w.NoticeText!=""||!device.Active)throw new Exception("The offer appeared during a recording");
                        w.Act(ActionId.Start);step=3;break;
                    case 3:
                        if(device.Busy||!w.NoticeText.Contains("is available"))break;
                        if(fetched!=0||File.Exists(program+".new"))throw new Exception("Something was downloaded before the update was selected");
                        run=Path.Combine(r.Dir,Files.RawName);
                        Save(Client(w),folder,"Window update available");
                        w.Act(ActionId.NoticeA);step=4;break;
                }
            };
            int faults;
            try {
                device.Monitor();
                faults=Program.Run(session);     // the window closes by itself once the new program is in place
            } finally {Updater.Fetch=fetch;Updater.Self=self;Application.ThreadException-=onFault;session.Tick=null;Faults.Override="";}
            if(failure!=null)throw new Exception("Update test failed at step "+step+": "+failure.Message,failure);
            if(step!=4||faults!=0||fetched!=1||session.Restart!=program||session.Open!=run||!File.Exists(run)||Updater.Sha256(File.ReadAllBytes(program))!=release.Hash||
                File.ReadAllText(program+".old")!="the program in use"||File.Exists(program+".new")||!device.Closed||rig.Unsafe)
                throw new Exception("The update was not installed from the window. Step "+step+", faults "+faults+", restart '"+session.Restart+"', open '"+session.Open+"'");
            Console.WriteLine("PASS  A newer version found during a recording is offered only once the run is saved, and nothing is downloaded until Update now is selected. The checked program is then put in place, the earlier one is kept beside it, and the window closes naming the program to start and the run to open again");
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
            forms.Add("Dialog instruments",()=>{
                var known=new Roster();
                known.Set("5550001",Role.Gauge);known.Learn(new GaugeId{Usb="5550001",Model="M5-100",Serial="5550001"});
                known.Set("4012345",Role.Gauge);known.LearnBasic("4012345");known.Name("4012345","M4-012");
                var here=new Dictionary<string,string>{{Roster.FirstPanel,"COM12"},{"5550001","COM13"},{"6660003","COM14"}};
                return new InstrumentsForm(known,()=>here);
            });
            forms.Add("Dialog gauge model",()=>new ModelForm("4012345",""));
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
            // What the instrument threads learn while the Instruments dialog is open must survive its OK.
            var live=new Roster();live.Set("5550001",Role.Gauge);live.Set("7770002",Role.Gauge);
            using(var form=new InstrumentsForm(live,()=>new Dictionary<string,string>())) {
                live.Learn(new GaugeId{Usb="5550001",Model="M5-100",Serial="5550001"});
                for(int i=0;i<Roster.MaxTries;i++)live.Failed("7770002");
                form.Choose("6660003",Role.NotUsed);
                form.Apply();
                if(!live.Gauge("5550001").Proven||live.Of("7770002")!=Role.None||live.Of("6660003")!=Role.NotUsed||live.Panel!=Roster.FirstPanel)
                    throw new Exception("OK in the Instruments dialog undid what happened while it was open");
            }
            Console.WriteLine("PASS  OK in the Instruments dialog applies only what the user changed and keeps what was learned or withdrawn meanwhile");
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
                        step=30;break;
                    case 30:
                        // When the report takes more than five seconds to print, the gauge link has gone
                        // quiet and Start run is unavailable until the gauge has answered again.
                        if(!device.Gauge.Healthy)break;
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

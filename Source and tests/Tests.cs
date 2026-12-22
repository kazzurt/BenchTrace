using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Diagnostics;

namespace BenchTrace {
    class Tests {
        static string check=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Verification");
        static string screens=Path.Combine(check,"BenchTrace 3.0 screens");
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        static void Require(bool value,string name){if(!value)throw new Exception("Failed: "+name);Console.WriteLine("PASS  "+name);}
        static bool Equal(double a,double b){return Math.Abs(a-b)<.000001;}
        static Run Fixture(Options o,int sign,bool reload) {
            var r=new Run(o);
            for(int j=-1;j<=210;j++) {
                double tr=j*.025;
                double x=50+(tr<=3.3?tr*1.9:6.27-(tr-3.3)*1.1);
                r.AddTravel(new Travel(tr,.008,0,Format.N(x,"F3")+" mm"));
            }
            for(int i=0;i<=1280;i++) {
                double t=i/256.0,y=t<.3?0:t<1.75?(t-.3)*8:t<1.87?11.6-(t-1.75)*34:
                    !reload?Math.Max(0,7.52-(t-1.87)*10):t<3.3?7.52+(t-1.87)*8.4:Math.Max(0,19.532-(t-3.3)*16);
                if(reload && t>4.6)y=-.5*Math.Sin((t-4.6)*7);
                y=sign*Math.Round((y+.025*Math.Sin(i*.63))*20)/20;
                r.Add(new Point(t,y,0,Format.F(y)+" N"));
            }
            return r;
        }
        // Paints the window surface off screen. The text boxes are native controls and are
        // not part of this picture: the window tests capture those.
        static void Render(Snapshot s,View v,Run r,int width,int height,string name,float scale) {
            using(var image=new Bitmap((int)(width*scale),(int)(height*scale)))
            using(var g=Graphics.FromImage(image)) {
                g.ScaleTransform(scale,scale);
                var b=new Dashboard();
                var frame=new Frame{Data=s,View=v,Status=s.Note,Folder=@"Documents\BenchTrace\Recordings",Editable=false,Specimen="FLX-A-03",Operator="KZ",
                    SetupLine="Crosshead speed 120 mm/min from 0.5 s. First drop: either direction, 7-point mean, 0.3 N and 10%, then renewed loading."};
                if(r!=null){frame.Shown=new RunInfo{Specimen="FLX-A-03",Operator="KZ"};frame.RunLine="KZ  ·  18 Dec 2026 09:33  ·  00:05.0, 1,281 readings";}
                b.Paint(new Canvas(g,scale),0,width,height,frame);
                Require(b.Hit(new PointF(40,Dashboard.BandH+24))==ActionId.Fx && b.Available(ActionId.All) && b.Available(ActionId.Hold)==(s.Count>0) &&
                    b.Available(ActionId.Gauge) && b.Available(ActionId.Folder) && b.Plot.Width>300 && b.NotesBox.Height>=24,"Off-screen layout "+name);
                image.Save(Path.Combine(screens,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        static List<string> Split(string line) {
            var list=new List<string>();var sb=new StringBuilder();bool quoted=false;
            for(int i=0;i<line.Length;i++) {
                char ch=line[i];
                if(quoted){if(ch=='"'){if(i+1<line.Length&&line[i+1]=='"'){sb.Append('"');i++;}else quoted=false;}else sb.Append(ch);}
                else if(ch=='"')quoted=true;
                else if(ch==','){list.Add(sb.ToString());sb.Length=0;}
                else sb.Append(ch);
            }
            list.Add(sb.ToString());return list;
        }
        static void DataTests() {
            Require(Devices.TravelField("0-02.279 in\r")=="-02.279 in" &&
                Devices.TravelField("-0.10 N 02.859 in\r")==" 02.859 in" &&
                Devices.TravelField("0 -02.279 in\r")=="-02.279 in" &&
                Devices.TravelField("-0-057.89 mm\r")=="-057.89 mm" &&
                Devices.TravelField("-0.10 N\r")==null && Devices.TravelField("Model No: M5-50\r")==null &&
                Devices.TravelField("N\r-0.10 N\r-0.1\r")==null && Devices.TravelField("0-02.27 in\r")==null,
                "Mixed gauge and controller frames, signed fixed-width travel only");
            var o=new Options{Speed=120,Delay=.5};
            o.Show[(int)Field.Average]=true;
            Run a=Fixture(o,1,true),b=Fixture(o,-1,true),unload=Fixture(o,1,false);
            Require(Equal(o.Estimate(1.5),2) && Equal(o.Estimate(.4),0),"Speed conversion and delay");
            Require(a.Stats.Drop>0 && a.Stats.Drop<a.Stats.Confirmed && a.Stats.Confirmed<a.Stats.Compression && Math.Abs(a.Force[a.Stats.Drop].T-1.75)<.03,"Initial drop precedes larger peak");
            Require(b.Stats.Drop>0 && b.Stats.Drop<b.Stats.Tension && Equal(b.Peak(b.Stats.Tension),-a.Peak(a.Stats.Compression)),"Signed tension and compression");
            Require(unload.Stats.Drop<0,"Ordinary unloading with reload rule");
            var opt=o.Copy();opt.Reload=false;unload.Recalculate(opt);Require(unload.Stats.Drop>0,"Terminal drop when reload rule off");
            opt.Direction=1;opt.Window=10;b.Recalculate(opt);Require(b.Stats.Drop<0,"Direction filter");
            Require(Equal(a.At(.0125).Mm,50.024)&&Equal(a.Baseline,50),"Linear interpolation and zero origin");
            Require(Equal(new Travel(0,0,0," 02.859 in").Mm,72.6186),"Mark-10 inch reply");
            var gap=new Run(o);gap.AddTravel(new Travel(1,.01,0,"1 mm"));gap.AddTravel(new Travel(1.25,.01,0,"2 mm"));
            gap.AddTravel(new Travel(1.26,.15,0,"2 mm"));
            Require(gap.At(1.1).Near<0&&gap.At(.9).Near<0&&gap.At(1.26).Near<0&&gap.At(9).Near<0,"No extrapolation, long gaps or high latency");
            for(int i=0;i<100;i++)gap.Add(new Point(i*.004+(i>50?.5:0),i<51?i*.1:0,0,"0 N"));
            Require(gap.Stats.Gaps==1 && gap.Stats.Drop<0 && double.IsNaN(gap.Force[51].Mean),"Force gap resets detection");
            // A gauge read by request answers more slowly than a stream, so its runs allow a longer silence.
            Run slow=new Run(o),asked=new Run(o){Polled=true};
            for(int i=0;i<40;i++){var pt=new Point(i*.07+(i>20?.4:0),i*.001,0,Format.N(i*.001,"0.0000")+" N");slow.Add(pt);asked.Add(pt);}
            asked.Recalculate(o);slow.Recalculate(o);
            Require(slow.Stats.Gaps==39&&asked.Stats.Gaps==1&&asked.GapLimit==.25&&asked.Digits==4&&slow.Digits==4&&a.Digits==2,
                "Readings 70 ms apart are gaps in a stream and not in a run read by request, also after the run is worked out again, and a gauge that resolves 0.0001 N is shown to four decimals");
            Require(Format.Digits("-0.05 N","N")==2&&Format.Digits("253.4 mN","N")==4&&Format.Digits("12.34 lbF","N")==2&&Format.Digits("0.11995 lbF","N")==5&&
                Format.Digits("1234.5 N","N")==2&&Format.Digits("0.2534","N")==4&&Format.Digits("garbage","N")==2,"The decimals shown follow what the gauge's own reading resolves");

            var data=new PlotData();var view=new View{Zero=true,Speed=false,Mode=0};
            var s=data.Get(a,o,view,1030);
            s.Gauge="M5-50 · COM11";s.Panel="COM12";s.GaugeOk=s.PanelOk=true;s.Active=true;s.GaugeNow=s.Last;s.Note="Recording. 211 travel replies.";
            Render(s,view,a,1280,790,"Layout recording",1);
            view.Mode=1;view.All=false;view.Minutes=.065;view.Mean=true;
            s=data.Get(a,o,view,850);
            Require(Equal(s.Right-s.Left,3.9),"Decimal time range");
            view.Hold(s);view.Zoom(s,.5,120);Require(view.Right-view.Left<3.9,"Time zoom");
            s=data.Get(a,o,view,850);s.FromFile=true;s.Note="Opened FLX-A-03 2026-12-18 093305";s.Gauge="Offline";s.Panel="Offline";
            Render(s,view,a,(int)Dashboard.MinW,(int)Dashboard.MinH,"Layout smallest window, held view with the mean",1);
            view=new View{Mode=2,Speed=true};
            s=data.Get(a,o,view,1150);s.Gauge="M5-50 · COM11";s.Panel="Busy";s.GaugeOk=true;s.GaugeNow=-.15;
            Render(s,view,a,1280,790,"Layout calculated travel at 150 percent",1.5f);
            view.Mode=0;view.Speed=false;
            // A small gauge: the same shape at one fiftieth of the force, as an M4-012 would send it.
            Run small=new Run(o){Polled=true};
            foreach(Travel pt in a.Positions)small.AddTravel(pt);
            for(int i=0;i<a.Count;i+=6){Point pt=a.Force[i];small.Add(new Point(pt.T,pt.Y*.02,0,Format.N(pt.Y*.02,"0.0000")+" N"));}
            var tiny=new PlotData().Get(small,o,view,1030);
            tiny.Gauge="M4-012 · COM13";tiny.Panel="COM12";tiny.GaugeOk=tiny.PanelOk=true;tiny.GaugeNow=-.0002;tiny.LiveDigits=4;tiny.Note="Saved M4 01 2026-12-22 141500";
            Render(tiny,view,small,1280,790,"Layout Series 4 gauge",1);
            var blank=data.Get(null,o,view,830);blank.Gauge="Offline";blank.Panel="Offline";blank.Note="";
            Render(blank,view,null,1280,790,"Layout nothing connected",1);

            string dir=Recorder.Folder(check,"Synthetic export");
            Array.Clear(a.Opt.Show,0,a.Opt.Show.Length);
            foreach(var q in new[]{Field.Seconds,Field.Force,Field.Delta,Field.Calculated,Field.Drop})a.Opt.Show[(int)q]=true;
            Files.Export(a,dir,null,700);
            string[] part1=File.ReadAllLines(Path.Combine(dir,"Measurements 001.csv")),part2=File.ReadAllLines(Path.Combine(dir,"Measurements 002.csv"));
            Require(part1.Length+part2.Length==a.Count+2 && part1[0]=="elapsed_s,force_N,first_drop_candidate,displacement_mm,calculated_mm"&&
                part1[a.Stats.Drop+1].Contains(",candidate,")&&part1[385].EndsWith(",2.85,2"),"Selected CSV fields, split, candidate and calculated distance");

            var raw=new Run(o);
            raw.Info=new RunInfo{Specimen="FLX/A:03. ",Operator="KZ",Notes="Weld side up.\nSecond line with \\ a backslash, a comma, \"quotes\" and = signs.",Started=new DateTime(2026,12,18,9,33,5)};
            using(var log=new Recorder(raw,dir)) {
                foreach(Travel pt in a.Positions){raw.AddTravel(pt);log.Write(pt);}
                foreach(Point pt in a.Force){raw.Add(pt);log.Write(pt);}
            }
            Require(Path.GetFileName(raw.Dir).StartsWith("FLX-A-03 ")&&new RunInfo().Label=="Test"&&new RunInfo{Specimen="con"}.Label=="_con"&&
                new RunInfo{Specimen=new string('A',70)}.Label.Length==40,"Specimen ID as a folder name");
            Require(File.Exists(Path.Combine(raw.Dir,"Run settings.csv"))&&File.Exists(Path.Combine(raw.Dir,"Test info.txt"))&&Files.Interrupted(dir).Contains(raw.Dir),
                "Identity and analysis settings are on disk from the start of a run, and an unfinished run is listed");
            Require(RunInfo.Next("FLX-A-03")=="FLX-A-04"&&RunInfo.Next("S9")=="S10"&&RunInfo.Next("A099")=="A100"&&RunInfo.Next("Lot B")=="Lot B"&&RunInfo.Next("")=="","Next specimen ID");
            var loaded=Files.Load(Path.Combine(raw.Dir,"Raw force.csv"),o);
            Require(loaded.Count==a.Count && loaded.Positions.Count==a.Positions.Count && loaded.Stats.Drop==a.Stats.Drop && Equal(loaded.At(1.02).Mm,a.At(1.02).Mm),"Raw force and controller round trip");
            Require(loaded.Info.Specimen==raw.Info.Specimen&&loaded.Info.Operator=="KZ"&&loaded.Info.Notes==raw.Info.Notes&&loaded.Info.Started==raw.Info.Started&&loaded.Info.Software==App.Title,
                "Specimen, operator, notes and start time round trip");
            for(int i=0;i<loaded.Opt.Show.Length;i++)loaded.Opt.Show[i]=true;
            Files.Export(loaded,raw.Dir);
            string[] all=File.ReadAllLines(Path.Combine(raw.Dir,"Measurements.csv"));
            Require(all[0]==String.Join(",",Options.Headers),"All data fields");
            var table=new Table(loaded);int rows=0,cells=0;
            while(table.Next()) {
                var csv=Split(all[++rows]);
                if(csv.Count!=table.Columns.Count)throw new Exception("Column count at row "+rows);
                for(int c=0;c<csv.Count;c++) {
                    object value=table.Value(c);double n;
                    bool same=value==null?csv[c]=="":value is string?(string)value==csv[c]:
                        double.TryParse(csv[c],NumberStyles.Float,Format.Inv,out n)&&Math.Abs(n-Convert.ToDouble(value,Format.Inv))<=1e-6*Math.Max(1,Math.Abs(n));
                    if(!same)throw new Exception("Table and CSV differ at row "+rows+", "+table.Header(c)+": '"+csv[c]+"' against '"+value+"'");
                    cells++;
                }
            }
            Require(rows==loaded.Count&&rows==all.Length-1,"The typed table matches Measurements.csv in all "+cells.ToString("N0",Format.Inv)+" cells");

            // A run cut off mid-line, as a crash leaves it.
            string cut=Path.Combine(dir,"Cut off run 2026-12-18 093305");
            Directory.CreateDirectory(cut);
            foreach(string name in new[]{"Raw force.csv","Raw travel.csv","Instruments.txt","Test info.txt"}) {
                byte[] bytes=File.ReadAllBytes(Path.Combine(raw.Dir,name));
                int keep=name.StartsWith("Raw")?bytes.Length-9:bytes.Length;
                using(var f=File.Create(Path.Combine(cut,name)))f.Write(bytes,0,keep);
            }
            File.WriteAllText(Path.Combine(cut,"Results.csv"),"cut off while saving");
            var found=Files.Interrupted(dir);
            Require(found.Count==1&&found[0]==cut,"An interrupted run is found even after its first table was written, and a finished one is not");
            Run rebuilt=Files.Recover(cut,o,null);
            Require(rebuilt.Count==a.Count-1&&rebuilt.Positions.Count==a.Positions.Count-1&&rebuilt.Note.Contains("Rebuilt")&&rebuilt.Note.Contains("incomplete")&&
                rebuilt.Info.Specimen==raw.Info.Specimen&&File.Exists(Path.Combine(cut,"Results.csv"))&&File.Exists(Path.Combine(cut,"Measurements.csv"))&&
                Files.Interrupted(dir).Count==0,"Tables rebuilt from cut-off raw logs, less only the half-written line");

            // Saving while a table is open in another program.
            string held=Path.Combine(raw.Dir,"Measurements.csv");
            long before=new FileInfo(held).Length;
            using(new FileStream(held,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                loaded.Info.Notes="Changed after the run";
                Files.Export(loaded,raw.Dir);
                Require(loaded.Problems.Contains("Measurements.csv")&&new FileInfo(held).Length==before&&!File.Exists(held+".tmp")&&
                    File.ReadAllText(Path.Combine(raw.Dir,"Test info.txt")).Contains("Notes=Changed after the run")&&
                    File.ReadAllText(Path.Combine(raw.Dir,"Analysis.txt")).Contains("Not written: Measurements.csv"),
                    "A table open in another program is named and left intact, and the other files are still written");
            }
            Files.Export(loaded,raw.Dir);
            Require(loaded.Problems==""&&File.ReadAllText(Path.Combine(raw.Dir,"Analysis.txt")).Contains("Not written: nothing"),"The next save succeeds and the earlier problem is not carried forward");

            string file=Path.Combine(dir,"settings check.txt");
            var set=AppSettings.Load(file);
            set.Opt.Speed=254;set.Opt.Window=9;set.Opt.Show[(int)Field.Raw]=true;set.SpeedUnit=1;set.Operator="KZ";set.Specimen="FLX-A-04";
            set.Out.Report=false;set.View.Mode=1;set.View.Mean=true;set.View.Minutes=.25;set.View.All=false;set.DataFolder=@"D:\Lab data";set.X=10;set.Y=20;set.W=1300;set.H=800;
            set.UpdateCheck=false;set.InstallOffer=false;
            set.Known.Set("5550001",Role.Gauge);set.Known.Learn(new GaugeId{Usb="5550001",Model="M5-100",Serial="5550001"});
            set.Known.Set("6660003",Role.NotUsed);set.Known.Set("8880004",Role.Panel);set.Known.Set("9990005",Role.Gauge);
            set.Known.Set("4012345",Role.Gauge);set.Known.LearnBasic("4012345");set.Known.Name("4012345","M4-012");
            set.Known.Set("4099999",Role.Gauge);set.Known.LearnBasic("4099999");
            set.Known.Set("4055555",Role.Gauge);set.Known.LearnBasic(new GaugeId{Usb="4055555",Model="M4-50",Serial="3409999",Named=true});
            set.Save();
            var again=AppSettings.Load(file);
            Require(again.Opt.Speed==254&&again.Opt.Window==9&&again.Opt.Show[(int)Field.Raw]&&again.SpeedUnit==1&&again.Operator=="KZ"&&again.Specimen=="FLX-A-04"&&
                !again.Out.Report&&again.Out.Workbook&&again.View.Mode==1&&again.View.Mean&&again.View.Minutes==.25&&!again.View.All&&again.Folder==@"D:\Lab data"&&again.W==1300&&!again.UpdateCheck&&new AppSettings().UpdateCheck&&!again.InstallOffer&&new AppSettings().InstallOffer,
                "Settings are remembered between sessions");
            Require(again.Known.Panel=="8880004"&&again.Known.Of(Roster.FirstPanel)==Role.None&&again.Known.Gauge("5550001").Name=="M5-100 5550001"&&
                again.Known.Gauge(Roster.FirstGauge).Name=="M5-50 "+Roster.FirstGauge&&again.Known.Of("6660003")==Role.NotUsed&&again.Known.Of("9990005")==Role.None&&again.Known.Gauges().Count==5&&
                again.Known.Gauge("4055555").Named&&again.Known.Gauge("4055555").Name=="M4-50 3409999"&&!again.Known.Gauge("4012345").Named&&
                again.Known.Gauge("4012345").Basic&&again.Known.Gauge("4012345").Name=="M4-012 4012345"&&again.Known.Gauge("4099999").Basic&&again.Known.Gauge("4099999").Model==""&&
                !again.Known.Gauge("5550001").Basic,
                "The gauges, the control panel and the devices not to use are remembered between sessions, with which gauges are read by request, and a gauge that never answered is not");
            again.Known.Set(Roster.FirstGauge,Role.NotUsed);again.Save();
            string old=Path.Combine(dir,"settings from 3.0.txt");
            File.WriteAllText(old,"Operator=KZ\r\nSpecimen=FLX-A-04\r\n");
            var from30=AppSettings.Load(old);
            Require(AppSettings.Load(file).Known.Of(Roster.FirstGauge)==Role.NotUsed&&from30.Operator=="KZ"&&from30.Known.Gauge(Roster.FirstGauge).Proven&&from30.Known.Panel==Roster.FirstPanel&&from30.Known.Gauges().Count==1,
                "A settings file from 3.0 keeps the first gauge and control panel, and a gauge taken off the list stays off");
            var roster=new Roster();
            roster.Set("A1",Role.Gauge);roster.Set("A1",Role.Panel);
            Require(roster.Of("A1")==Role.Panel&&roster.Of("a1")==Role.Panel&&roster.Of(Roster.FirstPanel)==Role.None&&roster.Gauge("A1")==null,"A device has one role, and there is one control panel");
            roster.Set("B2",Role.Gauge);
            Require(!roster.Failed("B2")&&!roster.Failed("B2")&&roster.Failed("B2")&&roster.Of("B2")==Role.None&&!roster.Failed(Roster.FirstGauge)&&roster.Of(Roster.FirstGauge)==Role.Gauge,
                "A gauge that has never answered loses the role after three failures, and a known gauge never does");
            roster.Set("C3",Role.Gauge);roster.Failed("C3");roster.Failed("C3");
            int sent=0;
            Require(roster.Copy().Failed("C3")&&roster.Of("C3")==Role.Gauge&&roster.Guard("A1",Role.Panel,delegate{sent++;})&&!roster.Guard("A1",Role.Gauge,delegate{sent++;})&&
                !roster.Guard("Z9",Role.Gauge,delegate{sent++;})&&!roster.Guard("C3",Role.Panel,delegate{sent++;})&&sent==1,
                "A copy of the list keeps the failures counted so far, and a write goes out only to a device in the role it is meant for");
            Console.WriteLine("Synthetic export directory: "+dir);
        }
        static void ReportTests() {
            var o=new Options{Speed=120,Delay=.5};
            Run a=Fixture(o,1,true);
            a.Info=new RunInfo{Specimen="FLX-A-03",Operator="KZ",Started=new DateTime(2026,12,18,9,33,5),
                Notes="Weld side up. Second specimen from lot 12.\nBroke at the toe of the weld after the first drop."};
            a.Model="M5-50";a.GaugeSerial="3927403";a.PanelSerial="4194239";a.Setup="V2.2.3;N;CUR;FLTC3;FLTP9;AOUT250;AOFF5;FULL;IPOL0;OPOL0;B3";
            a.Dir=Path.Combine(screens,"FLX-A-03 2026-12-18 093305");
            Report.Png(a,Path.Combine(screens,"Report page.png"),1.5f);
            Run forceOnly=new Run(new Options());
            foreach(Point p in a.Force)forceOnly.Add(p);
            forceOnly.Info=new RunInfo{Started=new DateTime(2026,12,18,9,40,0)};
            Report.Png(forceOnly,Path.Combine(screens,"Report page, force only and unnamed.png"),1.5f);
            Require(Report.ViewFor(a).Mode==0&&!Report.ViewFor(a).Speed&&Report.ViewFor(forceOnly).Mode==1,"The report plots measured travel when there is some, and time when there is none");
            string name=Report.Save(a,screens,"Report check");
            string path=Path.Combine(screens,name);
            if(name.EndsWith(".pdf")) {
                byte[] head=new byte[5];using(var f=File.OpenRead(path))f.Read(head,0,5);
                Require(Encoding.ASCII.GetString(head)=="%PDF-"&&new FileInfo(path).Length>2000,"Report saved as a PDF through the Windows PDF printer ("+new FileInfo(path).Length/1024+" KB)");
            } else Console.WriteLine("NOTE  No Windows PDF printer on this PC. The report was saved as an image: "+name);
        }
        static void UpdateTests(string dir) {
            Require(Updater.Compare("3.10.0","3.9.9")>0&&Updater.Compare("3.2.0","3.2.0")==0&&Updater.Compare("3.1.99","3.2.0")<0,"Version numbers are compared as numbers");
            string hash=new string('a',64);
            Release r=Updater.Parse("\uFEFFversion=3.10.0\r\nsha256="+hash+"\r\nnotes=Faster saving.\r\n");
            Require(r.Version=="3.10.0"&&r.Hash==hash.ToUpperInvariant()&&r.Notes=="Faster saving."&&r.Url==Updater.Home+"v3.10.0/BenchTrace.exe"&&Updater.Newer(r),
                "The list of versions is read, and a version's program comes from its own tag in the repository");
            int refused=0;
            foreach(string bad in new[]{"version=3.2\nsha256="+hash,"version=3.2.0-beta\nsha256="+hash,"version=3.2.0\nsha256=abc","sha256="+hash,"","<html>Not found</html>"})
                try{Updater.Parse(bad);}catch(FormatException){refused++;}
            Require(refused==6,"A list without a proper version and hash is refused");

            // The program in use and the download are stand-ins. This test program carries BenchTrace's name and version.
            string program=Path.Combine(dir,"BenchTrace.exe");
            File.WriteAllText(program,"the program in use");
            byte[] fresh=File.ReadAllBytes(System.Reflection.Assembly.GetExecutingAssembly().Location);
            var asked=new List<string>();
            var fetch=Updater.Fetch;
            try {
                var good=new Release{Version=App.Version,Hash=Updater.Sha256(fresh)};
                Updater.Fetch=delegate(string url) {
                    asked.Add(url);
                    return url==Updater.ListUrl?Encoding.UTF8.GetBytes("version=9.9.9\nsha256="+good.Hash+"\nnotes=n"):fresh;
                };
                Release listed=Updater.Latest();
                Require(listed.Version=="9.9.9"&&Updater.Newer(listed)&&!Updater.Newer(good),"A newer version in the list is an offer, and the version in use is not");
                string staged=Updater.Stage(good,program);
                Updater.Swap(program,staged);
                Require(Updater.Sha256(File.ReadAllBytes(program))==good.Hash&&File.ReadAllText(program+".old")=="the program in use"&&!File.Exists(staged)&&
                    Updater.CleanUp(program)&&!File.Exists(program+".old"),"The checked download takes the program's place, and the old program is removed afterwards");
                int kept=0;
                try{Updater.Stage(new Release{Version=App.Version,Hash=hash.ToUpperInvariant()},program);}catch(IOException){kept++;}
                try{Updater.Stage(listed,program);}catch(IOException){kept++;}
                Require(kept==2&&!File.Exists(program+".new")&&Updater.Sha256(File.ReadAllBytes(program))==good.Hash,
                    "A download with the wrong hash, or one that is not the version in the list, is not used and leaves nothing behind");
                Require(asked.Count==4&&asked.TrueForAll(u=>u.StartsWith(Updater.Home,StringComparison.Ordinal)),"The list and the program are asked for at addresses in the BenchTrace repository");
                // A swap that cannot finish gives the program its name back.
                int failed=0;
                try{Updater.Swap(program,program+".missing");}catch(IOException){failed++;}
                Require(failed==1&&Updater.Sha256(File.ReadAllBytes(program))==good.Hash&&!File.Exists(program+".old"),"When the new program cannot take the name, the one in use keeps it");
                // Left with only the earlier program, as after a start that Windows refused: it is put back.
                File.WriteAllText(program+".old","the earlier program");
                Require(Updater.Restore(program)&&File.ReadAllText(program)=="the earlier program"&&File.Exists(program+".new")&&Updater.CleanUp(program)&&!File.Exists(program+".new"),
                    "A new program that cannot be started is taken out and the earlier one put back");
                File.Move(program,program+".old");
                Require(!Updater.CleanUp(program)&&File.ReadAllText(program)=="the earlier program"&&!File.Exists(program+".old"),"Tidying up never removes the only copy of the program");
                // The hand-over to a new program that Windows will not start, and to one that stops at once.
                bool back;
                File.WriteAllText(program+".old","the earlier program");File.WriteAllText(program,"not a program at all");
                string blocked=Updater.HandOver(program,"",out back);
                bool putBack=blocked!=""&&back&&File.ReadAllText(program)=="the earlier program";
                Updater.CleanUp(program);
                File.Move(program,program+".old");
                File.Copy(Path.Combine(Environment.SystemDirectory,"whoami.exe"),program);
                string stopped=Updater.HandOver(program,"",out back);
                Require(putBack&&stopped.Contains("stopped")&&back&&File.ReadAllText(program)=="the earlier program","A new program that Windows refuses to start, or that stops at once, is taken out again and the earlier one put back");
                Updater.CleanUp(program);
            } finally {Updater.Fetch=fetch;}
        }
        // The real network: the repository has to serve what the records say was published. A
        // version in the list whose program is missing from its tag fails here.
        static void Network() {
            byte[] old=Updater.Fetch(Updater.Home+"v3.1.0/BenchTrace.exe");
            Require(Updater.Sha256(old)=="E7E57F7CD5C87EC4878211BDA62BF538E29B9B992FD809ABBA4DE14A8F20FB69","The 3.1.0 program is fetched from the repository with the hash in its build record");
            int outside=0;
            try{Updater.Fetch("https://example.com/BenchTrace.exe");}catch(IOException){outside++;}
            Require(outside==1,"An address outside the repository is refused");
            Release r=Updater.Latest();
            Require(Updater.Sha256(Updater.Fetch(r.Url))==r.Hash,"The published list names version "+r.Version+", and that version's program has the hash in the list");
            Console.WriteLine("This build is "+App.Version+". Newer in the repository: "+Updater.Newer(r));
        }
        static void Legacy(string file) {
            var timer=Stopwatch.StartNew();var o=new Options();
            var r=Files.Load(file,o);
            Require(r.Count>0&&r.At(1).Near<0&&Double.IsNaN(r.Opt.Estimate(1)),"Legacy force-only record keeps distance blank");
            var data=new PlotData(); View v=new View{Mode=1};
            Snapshot s=data.Get(r,o,v,1100);
            double lo=0,hi=0;
            foreach(var a in s.Line){lo=Math.Min(lo,a.Y);hi=Math.Max(hi,a.Y);}
            Require((s.Tension==null||lo==s.Tension.Value.Y)&&(s.Compression==null||hi==s.Compression.Value.Y),"Full view preserves extrema");
            Console.WriteLine(Path.GetFileName(file)+": "+s.Count+" samples, "+s.Gaps+" gaps. Min "+lo+", max "+hi+", loaded in "+timer.Elapsed.TotalSeconds.ToString("F2")+" s.");
            if(r.Count<100000){
                s.Gauge="Offline";s.Panel="Offline";Render(s,v,r,1280,790,"Layout earlier gauge run",1);
                string table=Recorder.Folder(check,"Earlier run export");
                Files.Export(r,table);
                Require(File.ReadAllLines(Path.Combine(table,"Measurements.csv")).Length==s.Count+1,"Run export row count");
                Console.WriteLine("Earlier run export: "+table);
            }
        }
        // Rebuilds the tables for a copy of an interrupted run. The original folder is only read.
        static void RecoverCopy(string source) {
            string copy=Recorder.Folder(check,"Recovery check of "+Path.GetFileName(source.TrimEnd('\\')));
            foreach(string file in Directory.GetFiles(source))File.Copy(file,Path.Combine(copy,Path.GetFileName(file)));
            Require(Files.Interrupted(check).Contains(copy),"The copied run is recognised as interrupted");
            Run r=Files.Recover(copy,new Options(),new Outputs());
            Console.WriteLine(r.Count+" force readings to "+Format.F(r.End,3)+" s, "+r.Positions.Count+" travel readings. Note: "+r.Note);
            foreach(string file in Directory.GetFiles(copy))Console.WriteLine("  "+Path.GetFileName(file)+"  "+new FileInfo(file).Length+" bytes");
            Require(File.Exists(Path.Combine(copy,"Results.csv"))&&File.Exists(Path.Combine(copy,"Measurements.csv"))&&!Files.Interrupted(check).Contains(copy),"Tables, workbook and report rebuilt from the raw logs");
            Console.WriteLine("Recovered copy: "+copy);
        }
        static void Live() {
            // The instruments this Windows account has set up in BenchTrace, or the first gauge and panel.
            Devices d=new Devices(check,AppSettings.Load().Known);
            d.Monitor();
            try {
                double end=Devices.Now+7;
                while((!d.Gauge.Healthy || !d.Panel.Healthy) && Devices.Now<end)Thread.Sleep(100);
                Console.WriteLine("Gauge: "+d.Gauge.Detail+"   Panel: "+d.Panel.Detail);
                Require(d.Gauge.Healthy && d.Panel.Healthy,"Two valid device probes");
                d.Begin(new Options(),new RunInfo{Specimen="Hardware check"},new Outputs());end=Devices.Now+12;
                while(d.Active && Devices.Now<end){Thread.Sleep(60);lock(d.Gate)if(d.Current.End>7.5)break;}
                d.Stop=true;
                while(d.Active && Devices.Now<end+20)Thread.Sleep(100);
                Console.WriteLine(d.Status);
                Console.WriteLine(d.Current.Dir);
                Require(!d.Active && d.Current.Count>1000 && d.Current.Positions.Count>60 && d.Current.Note=="","Simultaneous acquisition");
                Run checkRun=Files.Load(Path.Combine(d.Current.Dir,"Raw force.csv"),d.Current.Opt);
                int aligned=0;foreach(var x in checkRun.Force)if(checkRun.At(x.T).Near>=0)aligned++;
                Console.WriteLine(checkRun.Count+" force, "+checkRun.Positions.Count+" travel, "+aligned+" aligned in "+Format.F(checkRun.End,4)+" s");
                Require(aligned>.9*checkRun.Count && checkRun.Count==d.Current.Count,"Time alignment and raw file replay");
                string stem=Path.GetFileName(d.Current.Dir);
                Require(File.Exists(Path.Combine(d.Current.Dir,stem+".xlsx"))&&(File.Exists(Path.Combine(d.Current.Dir,stem+" report.pdf"))||File.Exists(Path.Combine(d.Current.Dir,stem+" report.png"))),"Workbook and report written for the hardware run");
                double until=Devices.Now+5;
                while((!d.Gauge.Healthy||!d.Panel.Healthy||d.Gauge.Detail.Contains("Already streaming")) && Devices.Now<until)Thread.Sleep(80);
                Console.WriteLine("After recording: "+d.Gauge.Detail+"   Panel: "+d.Panel.Detail);
                Require(d.Gauge.Healthy && d.Panel.Healthy,"Both connections ready after recording");
            } finally {d.Close();while(!d.Closed)Thread.Sleep(100);}
        }
        [STAThread] static int Main(string[] args) {
            try {
                Directory.CreateDirectory(check);Directory.CreateDirectory(screens);
                Quiet.On=true;
                if(args.Length==0) {
                    timeBeginPeriod(1);
                    System.Windows.Forms.Application.EnableVisualStyles();
                    DataTests();ReportTests();
                    UpdateTests(Recorder.Folder(check,"Update check"));
                    WorkbookTests.Run(Recorder.Folder(check,"Workbook test output"));
                    VirtualRig.Test(Recorder.Folder(check,"Simulated devices"));
                    VirtualRig.Swap(Recorder.Folder(check,"Gauge change"));
                    VirtualRig.Series4(Recorder.Folder(check,"Series 4 gauge"));
                    VirtualRig.Series4Named(Recorder.Folder(check,"Series 4 gauge that names itself"));
                    // The window test comes before the menu test. Opening a menu with no message
                    // loop running leaves a Windows Forms message hook behind, and a fault raised
                    // inside that hook cannot be caught. The program itself never opens a menu that way.
                    VirtualRig.Window(screens,Recorder.Folder(check,"Window test recordings"));
                    VirtualRig.NewGauge(screens,Recorder.Folder(check,"New gauge window test"));
                    VirtualRig.Series4Window(screens,Recorder.Folder(check,"Series 4 window test"));
                    VirtualRig.UpdateOffer(screens,Recorder.Folder(check,"Update window test"));
                    VirtualRig.Dialogs(screens);VirtualRig.MenuLifetime();
                }
                for(int i=0;i<args.Length;i++) {
                    if(args[i]=="--live")Live();
                    else if(args[i]=="--network")Network();
                    else if(args[i]=="--recover-copy"&&i+1<args.Length)RecoverCopy(args[++i]);
                    else Legacy(args[i]);
                }
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}

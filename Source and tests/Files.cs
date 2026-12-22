using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BenchTrace {
    // One independent raw stream per instrument, flushed throughout acquisition.
    sealed class Recorder : IDisposable {
        readonly Run r;
        StreamWriter forces,motion;
        double flushForce=-1,flushTravel=-1;
        // Derived tables may be rewritten. Raw logs are created once and never replaced.
        public static StreamWriter Create(string path,bool replace=true) {
            return new StreamWriter(new FileStream(path,replace?FileMode.Create:FileMode.CreateNew,FileAccess.Write,FileShare.Read,65536),new UTF8Encoding(true));
        }
        public static string Folder(string parent,string tag) {
            Directory.CreateDirectory(parent);
            string basis=Path.Combine(parent,tag+" "+DateTime.Now.ToString("yyyy-MM-dd HHmmss",Format.Inv));
            string dir=basis;int i=1;
            while(Directory.Exists(dir)) dir=basis+" ("+(++i)+")";
            Directory.CreateDirectory(dir);return dir;
        }
        public Recorder(Run run,string parent) {
            r=run;
            if(r.Info.Started==DateTime.MinValue)r.Info.Started=DateTime.Now;
            r.Dir=Folder(parent,r.Info.Label);
            try {
                forces=Create(Path.Combine(r.Dir,"Raw force.csv"),false);
                forces.WriteLine("sample,elapsed_s,received_utc,force_N,gauge_unit,gauge_raw");
                forces.Flush();
                motion=Create(Path.Combine(r.Dir,"Raw travel.csv"),false);
                motion.WriteLine("panel_elapsed_s,received_utc,position_mm,round_trip_ms,panel_raw");
                motion.Flush();
                File.WriteAllLines(Path.Combine(r.Dir,"Instruments.txt"),new[]{"Model="+r.Model,"Gauge="+r.GaugeSerial,"Setup="+r.Setup,
                    "Panel="+r.PanelSerial,"Timing=PC monotonic time relative to first force reading. "+(r.Polled?"Force and travel":"Travel")+" times use request midpoints.",
                    "Protocol="+(r.Polled?"polled":"stream")});
                // Written at the start, so a run that is cut off keeps its identity and its analysis settings.
                Files.WriteInfo(r,r.Dir);
                Files.WriteSettings(r.Opt,r.Dir);
            } catch{Dispose();throw;}
        }
        public void Write(Point p) {
            forces.WriteLine(r.Count+","+Format.N(p.T,"F7")+","+Format.Stamp(p.UTC)+","+Format.N(p.Y,"0.############")+","+r.Unit+","+Format.Csv(p.Raw));
            if(p.T>=flushForce) {forces.Flush(); flushForce=p.T+.5;}
        }
        public void Write(Travel m) {
            motion.WriteLine(Format.N(m.T,"F7")+","+Format.Stamp(m.UTC)+","+Format.N(m.Mm)+","+Format.N(m.Rtt*1000,"F4")+","+Format.Csv(m.Raw));
            if(m.T>=flushTravel) {motion.Flush();flushTravel=m.T+.5;}
        }
        public void Dispose(){try{if(forces!=null)forces.Dispose();}finally{if(motion!=null)motion.Dispose();}}
    }

    // The measurement table one row at a time, as typed values. The CSV writer and the
    // workbook writer both read it, so the two files cannot disagree.
    sealed class Table {
        public readonly Run R;
        public readonly List<int> Columns=new List<int>();
        public int Index=-1;
        int c=-1,t=-1;
        Match m;Travel a;Point p;
        public Table(Run r) {
            R=r;
            for(int i=0;i<r.Opt.Show.Length;i++)if(r.Opt.Show[i])Columns.Add(i);
        }
        public string Header(int column){return Options.Headers[Columns[column]];}
        public string Title(int column){return Options.Names[Columns[column]];}
        public Field Kind(int column){return (Field)Columns[column];}
        public bool Next() {
            if(Index+1>=R.Count)return false;
            p=R.Force[++Index];
            if(p.Y>0 && (c<0 || p.Y>R.Force[c].Y))c=Index;
            if(p.Y<0 && (t<0 || p.Y<R.Force[t].Y))t=Index;
            m=R.At(p.T);a=m.Near>=0?R.Positions[m.Near]:new Travel();
            return true;
        }
        static object Num(double v){return double.IsNaN(v)?null:(object)v;}
        static object Text(string s){return String.IsNullOrEmpty(s)?null:s;}
        // A double, an int, a string, or null for a blank cell.
        public object Value(int column) {
            double n;string u;var o=R.Opt;
            switch((Field)Columns[column]) {
                case Field.Index:return Index+1;
                case Field.Seconds:return p.T;
                case Field.Utc:return Text(Format.Stamp(p.UTC));
                case Field.Force:return p.Y;
                case Field.NativeValue:return Format.Value(p.Raw,out n,out u)?(object)n:null;
                case Field.Unit:return Text(R.Unit);
                case Field.Raw:return Text(p.Raw);
                case Field.Average:return Num(p.Mean);
                case Field.Compression:return Num(R.Peak(c));
                case Field.Tension:return Num(R.Peak(t));
                case Field.Drop:return Index==R.Stats.Drop?"candidate":null;
                case Field.Position:return Num(m.Mm);
                case Field.Delta:return Num(m.Mm-R.Baseline);
                case Field.TravelTime:return m.Near>=0?(object)a.T:null;
                case Field.TravelValue:return m.Near>=0&&Format.Value(a.Raw,out n,out u)?(object)n:null;
                case Field.TravelUnit:return m.Near>=0&&Format.Value(a.Raw,out n,out u)?Text(u):null;
                case Field.TravelRaw:return m.Near>=0?Text(a.Raw):null;
                case Field.Rtt:return m.Near>=0?(object)(a.Rtt*1000):null;
                case Field.Speed:return o.Speed!=0?(object)o.Speed:null;
                case Field.Calculated:return Num(o.Estimate(p.T));
                case Field.Quality:
                    return (Index>0&&p.Segment!=R.Force[Index-1].Segment?"force_gap ":"")+(m.Near<0?"no_travel":a.T==p.T?"observed":"interpolated");
                case Field.GaugeSerial:return Text(R.GaugeSerial);
                case Field.Model:return Text(R.Model);
                case Field.Settings:return Text(R.Setup);
                case Field.PanelSerial:return R.Positions.Count>0?Text(R.PanelSerial):null;
                case Field.PanelUtc:return m.Near>=0?Text(Format.Stamp(a.UTC)):null;
            }
            return null;
        }
    }

    static class Files {
        public const string RawName="Raw force.csv",SkipName="Recovery skipped.txt",DoneName="Analysis.txt";
        static double Num(string text) {return double.Parse(text,Format.Inv);}
        static long Utc(string text) {return text==""?0:DateTime.Parse(text,Format.Inv,DateTimeStyles.RoundtripKind).ToFileTimeUtc();}
        static string Escape(string s){return (s??"").Replace("\\","\\\\").Replace("\r\n","\n").Replace("\r","\n").Replace("\n","\\n");}
        static string Unescape(string s) {
            var sb=new StringBuilder(s.Length);
            for(int i=0;i<s.Length;i++) {
                if(s[i]=='\\' && i+1<s.Length){char n=s[++i];sb.Append(n=='n'?'\n':n);}
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }
        // A derived file is written under a temporary name and then put in place. A file that
        // is open in another program is left exactly as it was, and no half-written file remains.
        static void Replace(string path,Action<StreamWriter> write) {
            string temp=path+".tmp";
            try {
                using(var w=Recorder.Create(temp))write(w);
                if(!File.Exists(path))File.Move(temp,path);
                else {
                    // One step where the disk allows it, so a power cut cannot leave the run without the file.
                    try{File.Replace(temp,path,null);}
                    catch(IOException){File.Delete(path);File.Move(temp,path);}
                }
            } catch(Exception e) {
                try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
                if(e is IOException||e is UnauthorizedAccessException)
                    throw new IOException(Path.GetFileName(path)+" was not written. It may be open in another program.");
                throw;
            }
        }
        public static void WriteInfo(Run r,string dir) {
            var i=r.Info;
            Replace(Path.Combine(dir,"Test info.txt"),delegate(StreamWriter w) {
                w.WriteLine("Specimen="+Escape(i.Specimen));w.WriteLine("Operator="+Escape(i.Operator));
                w.WriteLine("Started="+(i.Started==DateTime.MinValue?"":i.Started.ToString("yyyy-MM-dd'T'HH:mm:ss",Format.Inv)));
                w.WriteLine("Notes="+Escape(i.Notes));w.WriteLine("Software="+Escape(i.Software));
            });
        }
        public static void WriteSettings(Options o,string dir) {
            Replace(Path.Combine(dir,"Run settings.csv"),delegate(StreamWriter w) {
                w.WriteLine("speed_mm_min,delay_s,minimum_N,drop_N,drop_percent,window,sustain,direction_0both_1compression_2tension,require_reload");
                w.WriteLine(String.Join(",",Format.N(o.Speed),Format.N(o.Delay),Format.N(o.MinLoad),Format.N(o.Drop),Format.N(o.Percent),
                    o.Window.ToString(),o.Sustain.ToString(),o.Direction.ToString(),o.Reload?"1":"0"));
            });
        }
        static void ReadInfo(Run r,string dir) {
            var i=r.Info;i.Software="";
            string path=Path.Combine(dir,"Test info.txt");
            if(!File.Exists(path))return;
            foreach(string s in File.ReadLines(path)) {
                int cut=s.IndexOf('=');if(cut<1)continue;
                string key=s.Substring(0,cut),value=Unescape(s.Substring(cut+1));
                DateTime when;
                if(key=="Specimen")i.Specimen=value;
                else if(key=="Operator")i.Operator=value;
                else if(key=="Notes")i.Notes=value;
                else if(key=="Software")i.Software=value;
                else if(key=="Started" && DateTime.TryParseExact(value,"yyyy-MM-dd'T'HH:mm:ss",Format.Inv,DateTimeStyles.None,out when))i.Started=when;
            }
        }
        public static Run Load(string path,Options options) {
            var r=new Run(options);r.Source=path;r.Info.Software="";
            string dir=Path.GetDirectoryName(path);
            bool native=String.Equals(Path.GetFileName(path),RawName,StringComparison.OrdinalIgnoreCase);
            if(native) {
                string config=Path.Combine(dir,"Run settings.csv");
                if(File.Exists(config)) {
                    string[] cfg=File.ReadAllLines(config);
                    if(cfg.Length>=2) {
                        string[] x=cfg[1].Split(',');
                        if(x.Length==9) {
                            var o=r.Opt;
                            o.Speed=Num(x[0]);o.Delay=Num(x[1]);o.MinLoad=Num(x[2]);o.Drop=Num(x[3]);o.Percent=Num(x[4]);
                            o.Window=int.Parse(x[5]);o.Sustain=int.Parse(x[6]);o.Direction=int.Parse(x[7]);o.Reload=x[8]=="1";
                            if(o.Window<1||o.Window>500||o.Sustain<1||o.Direction<0||o.Direction>2)throw new FormatException("Invalid analysis settings.");
                        }
                    }
                }
                string meta=Path.Combine(dir,"Instruments.txt");
                if(File.Exists(meta)) foreach(string s in File.ReadLines(meta)) {
                    if(s.StartsWith("Gauge=")) r.GaugeSerial=s.Substring(6);
                    if(s.StartsWith("Model=")) r.Model=s.Substring(6);
                    if(s.StartsWith("Setup="))r.Setup=s.Substring(6);
                    if(s.StartsWith("Panel="))r.PanelSerial=s.Substring(6);
                    if(s.StartsWith("Protocol="))r.Polled=s.Substring(9).Trim()=="polled";
                }
                ReadInfo(r,dir);
                string travel=Path.Combine(dir,"Raw travel.csv");
                if(File.Exists(travel)) using(var f=new StreamReader(travel)) {
                    f.ReadLine(); string line;
                    while((line=f.ReadLine())!=null) {
                        if(line.Length==0)continue;
                        bool last=f.Peek()<0;
                        try {
                            string[] a=line.Split(',');
                            if(a.Length!=5 || (last && !line.EndsWith("\"")))throw new FormatException("Incomplete travel record.");
                            r.AddTravel(new Travel(Num(a[0]),Num(a[3])/1000,Utc(a[1]),a[4].Trim('"')));
                        } catch(FormatException) {
                            // A run that was cut off can end in a half-written line. Leave only that line out.
                            if(!last)throw;
                        }
                    }
                }
            }
            using(var f=new StreamReader(path)) {
                string header=f.ReadLine(),line;
                bool old=header=="sample,elapsed_s,received_utc,force,unit,raw";
                if(!old && header!="sample,elapsed_s,received_utc,force_N,gauge_unit,gauge_raw")
                    throw new FormatException("Choose Raw force.csv from a test folder or an original Force Trace CSV.");
                if(old && Path.GetFileName(path).StartsWith("M5-50_3927403_")) {r.Model="M5-50";r.GaugeSerial="3927403";}
                while((line=f.ReadLine())!=null) {
                    if(line.Length==0)continue;
                    bool last=f.Peek()<0;
                    try {
                        string[] a=line.Split(',');
                        if(a.Length!=6 || a[0]=="" || (last && !old && !line.EndsWith("\"")))
                            throw new FormatException("Invalid or incomplete force data at line "+(r.Count+2)+".");
                        if(r.Count>0 && r.Unit!=a[4])throw new FormatException("Units changed in the file.");
                        string unit=a[4];double y=Num(a[3])*(old?Format.Newton(unit):1);
                        r.Unit=unit;
                        r.Add(new Point(Num(a[1]),y,Utc(a[2]),a[5].Trim('"')));
                    } catch(FormatException) {
                        if(!last || r.Count==0)throw;
                        r.Note=(r.Note+" The last line of the raw force log was incomplete and was left out.").Trim();
                    }
                }
            }
            if(r.Count==0)throw new FormatException("No measurements in file.");
            if(r.Info.Started==DateTime.MinValue && r.Force[0].UTC!=0)r.Info.Started=DateTime.FromFileTimeUtc(r.Force[0].UTC).ToLocalTime();
            return r;
        }
        static string Row(Run r,int i,List<int> columns,int c,int t) {
            var o=r.Opt;Point p=r.Force[i]; var m=r.At(p.T);
            Travel a=m.Near>=0?r.Positions[m.Near]:new Travel();
            var sb=new StringBuilder(160);
            for(int j=0;j<columns.Count;j++) {
                if(j>0)sb.Append(',');
                double n; string u;
                switch((Field)columns[j]) {
                    case Field.Index:sb.Append(i+1);break;
                    case Field.Seconds:sb.Append(Format.N(p.T,"F7"));break;
                    case Field.Utc:sb.Append(Format.Stamp(p.UTC));break;
                    case Field.Force:sb.Append(Format.N(p.Y,"0.#########"));break;
                    case Field.NativeValue: if(Format.Value(p.Raw,out n,out u))sb.Append(Format.N(n));break;
                    case Field.Unit:sb.Append(r.Unit);break;
                    case Field.Raw:sb.Append(Format.Csv(p.Raw));break;
                    case Field.Average:sb.Append(Format.N(p.Mean));break;
                    case Field.Compression:sb.Append(Format.N(r.Peak(c)));break;
                    case Field.Tension:sb.Append(Format.N(r.Peak(t)));break;
                    case Field.Drop:if(i==r.Stats.Drop)sb.Append("candidate");break;
                    case Field.Position:sb.Append(Format.N(m.Mm));break;
                    case Field.Delta:sb.Append(Format.N(m.Mm-r.Baseline));break;
                    case Field.TravelTime:if(m.Near>=0)sb.Append(Format.N(a.T,"F7"));break;
                    case Field.TravelValue:if(m.Near>=0 && Format.Value(a.Raw,out n,out u))sb.Append(Format.N(n));break;
                    case Field.TravelUnit:if(m.Near>=0 && Format.Value(a.Raw,out n,out u))sb.Append(u);break;
                    case Field.TravelRaw:if(m.Near>=0)sb.Append(Format.Csv(a.Raw));break;
                    case Field.Rtt:if(m.Near>=0)sb.Append(Format.N(a.Rtt*1000,"F4"));break;
                    case Field.Speed:if(o.Speed!=0)sb.Append(Format.N(o.Speed));break;
                    case Field.Calculated:sb.Append(Format.N(o.Estimate(p.T)));break;
                    case Field.Quality:
                        if(i>0 && p.Segment!=r.Force[i-1].Segment)sb.Append("force_gap ");
                        sb.Append(m.Near<0?"no_travel":a.T==p.T?"observed":"interpolated");break;
                    case Field.GaugeSerial:sb.Append(r.GaugeSerial);break;
                    case Field.Model:sb.Append(Format.Csv(r.Model));break;
                    case Field.Settings:sb.Append(Format.Csv(r.Setup));break;
                    case Field.PanelSerial:if(r.Positions.Count>0)sb.Append(r.PanelSerial);break;
                    case Field.PanelUtc:if(m.Near>=0)sb.Append(Format.Stamp(a.UTC));break;
                }
            }
            return sb.ToString();
        }
        static void Result(StreamWriter w,Run r,string name,int i) {
            if(i<0){w.WriteLine(name+",not detected,,,,,,,");return;}
            var p=r.Force[i];
            w.WriteLine(String.Join(",",name,"recorded",(i+1).ToString(),Format.N(p.T,"F7"),Format.N(p.Y),Format.N(p.Mean),
                Format.N(r.At(p.T).Mm-r.Baseline),Format.N(r.Opt.Estimate(p.T)),Format.Stamp(p.UTC)));
        }
        public static string RuleText(Options o) {
            return new[]{"Both directions","Compression","Tension"}[o.Direction]+", "+o.Window+"-point mean, drop of "+Format.N(o.Drop)+" N and "+
                Format.N(o.Percent)+"% held for "+o.Sustain+" readings, minimum load "+Format.N(o.MinLoad)+" N"+(o.Reload?", then renewed loading":"");
        }
        // Writes the files for a run. Each file is attempted on its own: one that cannot be
        // written (open in Excel, say) is named in r.Problems and does not stop the others.
        // Analysis.txt goes last and marks the run as finished.
        public static void Export(Run r,string folder,Outputs outputs=null,int maxRows=1000000) {
            if(outputs==null)outputs=new Outputs{Workbook=false,Report=false};
            var o=r.Opt;var s=r.Stats;
            var cols=new List<int>();var names=new List<string>();
            for(int i=0;i<o.Show.Length;i++)if(o.Show[i]){cols.Add(i);names.Add(Options.Headers[i]);}
            if(outputs.Csv&&cols.Count==0)throw new InvalidOperationException("Select an export field.");
            Directory.CreateDirectory(folder);
            string stem=Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar));
            var written=new List<string>();var problems=new List<string>();
            Action<string,Action> attempt=delegate(string what,Action act) {
                try{act();}
                catch(Exception e){problems.Add(e is IOException?e.Message:what+" was not written: "+e.Message);}
            };
            attempt("Results.csv",delegate {
                Replace(Path.Combine(folder,"Results.csv"),delegate(StreamWriter w) {
                    w.WriteLine("event,status,sample,elapsed_s,force_N,mean_N,displacement_mm,calculated_mm,received_utc");
                    Result(w,r,"Peak compression",s.Compression);Result(w,r,"Peak tension",s.Tension);
                    Result(w,r,"First drop candidate",s.Drop);Result(w,r,"Rule triggered",s.Confirmed);
                });
                written.Add("Results.csv");
            });
            attempt("Run settings.csv",delegate{WriteSettings(o,folder);written.Add("Run settings.csv");});
            attempt("Test info.txt",delegate{WriteInfo(r,folder);written.Add("Test info.txt");});
            if(outputs.Csv) attempt("The measurement table",delegate {
                int c=-1,t=-1;
                for(int start=0;start<r.Count;start+=maxRows) {
                    string name="Measurements"+(r.Count>maxRows?" "+(1+start/maxRows).ToString("000"):"")+".csv";
                    int from=start,stop=Math.Min(start+maxRows,r.Count);
                    Replace(Path.Combine(folder,name),delegate(StreamWriter w) {
                        w.WriteLine(string.Join(",",names));
                        for(int i=from;i<stop;i++) {
                            double y=r.Force[i].Y;
                            if(y>0 && (c<0 || y>r.Force[c].Y)) c=i;
                            if(y<0 && (t<0 || y<r.Force[t].Y)) t=i;
                            w.WriteLine(Row(r,i,cols,c,t));
                        }
                    });
                    written.Add(name);
                }
            });
            if(outputs.Workbook) attempt("The Excel workbook",delegate {
                string name=stem+".xlsx";
                Workbook.Write(Path.Combine(folder,name),r,maxRows);written.Add(name);
            });
            if(outputs.Report) attempt("The report",delegate{written.Add(Report.Save(r,folder,stem+" report"));});
            attempt("Analysis.txt",delegate {
                Replace(Path.Combine(folder,DoneName),delegate(StreamWriter w) {
                    w.WriteLine(App.Title+"   |   "+DateTime.Now.ToString("s"));
                    w.WriteLine("Source: "+(r.Source==""?r.Dir:r.Source));
                    w.WriteLine("Specimen: "+r.Info.Specimen+"   Operator: "+r.Info.Operator+"   Started: "+(r.Info.Started==DateTime.MinValue?"":r.Info.Started.ToString("yyyy-MM-dd HH:mm:ss",Format.Inv)));
                    w.WriteLine("Notes: "+r.Info.Notes.Replace("\r\n"," / ").Replace("\n"," / "));
                    w.WriteLine("Recorded with: "+(r.Info.Software==""?"not stated in the source files":r.Info.Software));
                    w.WriteLine("Force readings: "+r.Count+"   Travel replies: "+r.Positions.Count+"   Force gaps >"+(int)Math.Round(r.GapLimit*1000)+" ms: "+s.Gaps);
                    w.WriteLine("Gauge: "+r.Model+" "+r.GaugeSerial+"   Settings: "+r.Setup);
                    w.WriteLine("Travel controller: "+(r.Positions.Count==0?"No samples":r.PanelSerial));
                    w.WriteLine("Measured origin (mm): "+Format.N(r.Baseline)+" at "+Format.N(r.BaselineTime)+" s");
                    w.WriteLine("Speed (mm/min): "+(o.Speed==0?"off":Format.N(o.Speed))+"   Start delay (s): "+Format.N(o.Delay));
                    w.WriteLine("First-drop search: "+new[]{"Both","Compression","Tension"}[o.Direction]+". Mean window: "+o.Window+". Minimum load (N): "+Format.N(o.MinLoad));
                    w.WriteLine("Drop must reach both "+Format.N(o.Drop)+" N and "+Format.N(o.Percent)+"% for "+o.Sustain+" consecutive filtered readings. Require renewed loading: "+o.Reload);
                    w.WriteLine("Peaks use received signed force. Positive compression, negative tension. A candidate is a review aid, not proof of failure.");
                    w.WriteLine("Interpolated position is bracketed by travel reports at most 200 ms apart. Nearest report supplies raw panel fields.");
                    w.WriteLine("Speed calculation assumes constant speed after the selected start delay. Times are based on the PC clock.");
                    w.WriteLine("Files written with this summary: "+String.Join(", ",written));
                    w.WriteLine("Not written: "+(problems.Count==0?"nothing":String.Join(" ",problems)));
                    w.WriteLine("Run notes: "+r.Note);
                });
            });
            r.Problems=String.Join(" ",problems);
        }
        // Run folders that hold raw readings but no finished summary: the program closed during the run or while saving it.
        public static List<string> Interrupted(string parent,string except="") {
            var list=new List<string>();
            try {
                if(!Directory.Exists(parent))return list;
                foreach(string dir in Directory.GetDirectories(parent)) {
                    if(String.Equals(dir,except,StringComparison.OrdinalIgnoreCase))continue;
                    string raw=Path.Combine(dir,RawName);
                    // Analysis.txt is the last file an export writes, so it marks a finished run.
                    if(!File.Exists(raw) || File.Exists(Path.Combine(dir,DoneName)) || File.Exists(Path.Combine(dir,SkipName)))continue;
                    if(new FileInfo(raw).Length<90)continue; // the header alone
                    list.Add(dir);
                }
            } catch(IOException){} catch(UnauthorizedAccessException){}
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }
        public static Run Recover(string dir,Options options,Outputs outputs) {
            Run r=Load(Path.Combine(dir,RawName),options);
            r.Dir=dir;
            r.Note=("Rebuilt from the raw logs after the program closed during the run. Check the gauge output rate. "+r.Note).Trim();
            Export(r,dir,outputs);
            return r;
        }
        public static void SkipRecovery(string dir) {
            try{File.WriteAllText(Path.Combine(dir,SkipName),"Kept as raw logs only. Delete this file to be offered recovery again.");}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}

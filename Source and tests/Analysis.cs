using System;
using System.Collections.Generic;
using System.Globalization;

namespace BenchTrace {
    static class App {
#if OLDVERSION
        // A trial build that believes it is older, to try the update on the real network. Never published.
        public const string Name="BenchTrace", Version="3.1.99";
#else
        public const string Name="BenchTrace", Version="3.3.0";
#endif
        public static string Title {get{return Name+" "+Version;}}
    }
    // Who and what a run was. Saved beside the raw logs when the run starts, so an
    // interrupted run keeps its identity.
    sealed class RunInfo {
        public string Specimen="",Operator="",Notes="",Software=App.Title;
        public DateTime Started=DateTime.MinValue;
        public RunInfo Copy(){return (RunInfo)MemberwiseClone();}
        // The specimen ID as a folder name. "Test" when none was entered.
        public string Label {get{
            var sb=new System.Text.StringBuilder();
            foreach(char ch in (Specimen??"").Trim()) {
                if(ch<32 || Array.IndexOf(System.IO.Path.GetInvalidFileNameChars(),ch)>=0)sb.Append('-');
                else sb.Append(ch);
            }
            string s=sb.ToString().Trim(' ','.');
            while(s.Contains("  "))s=s.Replace("  "," ");
            // Kept short: the folder name is repeated in the workbook and report names, and Windows paths end at 260 characters.
            if(s.Length>40)s=s.Substring(0,40).Trim(' ','.');
            if(s.Length==0)return "Test";
            string stem=s.Split('.')[0].ToUpperInvariant();
            if(stem=="CON"||stem=="PRN"||stem=="AUX"||stem=="NUL"||(stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&char.IsDigit(stem[3])))s="_"+s;
            return s;
        }}
        // FLX-A-03 becomes FLX-A-04. An ID without a trailing number is kept.
        public static string Next(string id) {
            string s=(id??"").TrimEnd();
            int end=s.Length,start=end;
            while(start>0 && s[start-1]>='0' && s[start-1]<='9')start--;
            if(start==end || end-start>9)return s;
            long n=long.Parse(s.Substring(start),Format.Inv)+1;
            return s.Substring(0,start)+n.ToString(new string('0',end-start),Format.Inv);
        }
    }
    // The files written when a run stops. The raw logs are always written.
    sealed class Outputs {
        public bool Csv=true,Workbook=true,Report=true;
        public Outputs Copy(){return (Outputs)MemberwiseClone();}
    }
    static class Format {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string N(double v,string format="0.######") { return double.IsNaN(v)?"":v.ToString(format,Inv); }
        public static string F(double v,int decimals=2) { return double.IsNaN(v)?"—":N(v,"F"+decimals); }
        public static string Time(double seconds) {
            return ((int)(seconds/3600)).ToString("00")+":"+((int)(seconds/60)%60).ToString("00")+":"+((int)seconds%60).ToString("00")+"."+((int)(seconds*10)%10);
        }
        // Minutes and seconds for the run clock, with hours only when needed.
        public static string Clock(double seconds) {
            if(double.IsNaN(seconds)||seconds<0)seconds=0;
            string tail=((int)(seconds/60)%60).ToString("00")+":"+((int)seconds%60).ToString("00")+"."+((int)(seconds*10)%10);
            return seconds>=3600?((int)(seconds/3600)).ToString(Inv)+":"+tail:tail;
        }
        public static bool Num(string s,out double v) {
            return double.TryParse(s.Trim(),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,Inv,out v)
                && !Double.IsNaN(v) && !Double.IsInfinity(v);
        }
        public static double Newton(string unit) {
            switch(unit.ToUpperInvariant()) {
                case "N": return 1; case "MN": return .001; case "KN": return 1000;
                case "LBF": case "LB": return 4.4482216152605;
                case "OZF": case "OZ": return 4.4482216152605/16;
                case "KGF": case "KG": return 9.80665;
                case "GF": case "G": return .00980665;
                default: throw new FormatException("Unknown force unit "+unit);
            }
        }
        public static bool Value(string raw,out double value,out string unit) {
            string s=raw.Trim(); int i=s.IndexOfAny(new char[]{' ','\t'});
            unit=i<0?"":s.Substring(i).Trim();
            return Num(i<0?s:s.Substring(0,i),out value);
        }
        // Decimals of a newton worth showing for a gauge, from a reading as the gauge sent it:
        // what the reading resolves, between 2 and 5. "0.2534 N" gives 4, "-0.05 N" gives 2.
        public static int Digits(string raw,string unit) {
            try {
                string s=(raw??"").Trim();int cut=s.IndexOfAny(new char[]{' ','\t'});
                string number=cut<0?s:s.Substring(0,cut),own=cut<0?"":s.Substring(cut).Trim();
                int dot=number.IndexOf('.');
                double step=Math.Pow(10,-(dot<0?0:number.Length-dot-1))*Newton(own!=""?own:unit);
                if(!(step>0))return 2;
                return Math.Max(2,Math.Min(5,(int)Math.Ceiling(-Math.Log10(step)-.3)));
            } catch(FormatException){return 2;}
        }
        public static string Csv(string s) {return "\""+(s??"").Replace("\"","\"\"")+"\"";}
        public static string Stamp(long utc) {return utc==0?"":DateTime.FromFileTimeUtc(utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",Inv);}
    }
    // The export mask affects the working table and overlays only. Raw files stay intact.
    enum Field { Index,Seconds,Utc,Force,NativeValue,Unit,Raw,Average,Compression,Tension,Drop,
        Position,Delta,TravelTime,TravelValue,TravelUnit,TravelRaw,Rtt,Speed,Calculated,Quality,
        GaugeSerial,Model,Settings,PanelSerial,PanelUtc,Count }
    sealed class Options {
        public static readonly string[] Names={"Sample number","Elapsed time (s)","Received UTC","Force (N)","Gauge value","Gauge unit","Gauge raw reply",
            "Moving average (N)","Peak compression (N)","Peak tension (N)","First drop candidate",
            "Position (mm)","Relative travel (mm)","Travel time (s)","Controller value","Controller unit","Controller raw reply",
            "Round trip (ms)","Speed (mm/min)","Calculated travel (mm)","Data quality","Gauge serial","Gauge model","Gauge setup • LIST","Controller serial","Controller UTC"};
        public static readonly string[] Headers={"sample","elapsed_s","received_utc","force_N","gauge_value","gauge_unit","gauge_raw","mean_N",
            "peak_compression_N","peak_tension_N","first_drop_candidate","position_mm","displacement_mm","panel_elapsed_s","panel_value",
            "panel_unit","panel_raw","round_trip_ms","speed_mm_min","calculated_mm","quality","gauge_serial","model","gauge_settings","panel_serial","panel_received_utc"};
        public bool[] Show=new bool[(int)Field.Count];
        public int Window=7, Direction=0, Sustain=3;
        public double Speed=0, Delay=0, MinLoad=1, Drop=.30, Percent=10;
        public bool Reload=true;
        public Options() {
            foreach(Field f in new[]{Field.Index,Field.Seconds,Field.Utc,Field.Force,Field.Compression,Field.Tension,Field.Drop,
                Field.Position,Field.Delta,Field.Speed,Field.Calculated,Field.Quality}) Show[(int)f]=true;
        }
        public bool On(Field f) { return Show[(int)f]; }
        public Options Copy() { var o=(Options)MemberwiseClone(); o.Show=(bool[])Show.Clone();return o; }
        public double Estimate(double t) { return Speed==0?Double.NaN:Speed*Math.Max(0,t-Delay)/60.0; }
    }
    struct Point {
        public double T,Y,Mean;
        public long UTC;
        public string Raw;
        public int Segment;
        public Point(double t,double force,long utc,string raw) { T=t; Y=force; Mean=double.NaN; UTC=utc; Raw=raw; Segment=0;}
    }
    struct Travel {
        public double T,Mm,Rtt;
        public string Raw;
        public long UTC;
        public int Segment;
        public Travel(double t,double rtt,long utc,string raw) {
            double value;string unit;
            if(!Format.Value(raw,out value,out unit) || (unit!="mm" && unit!="in"))
                throw new FormatException("Expected a signed travel reading in mm or in. Received "+raw);
            T=t; Rtt=rtt; Mm=unit=="in"?25.4*value:value; Raw=raw; UTC=utc; Segment=0;
        }
    }
    struct Match {
        public double Mm;
        public int Near,Segment;
        public Match(double mm,int near,int segment){Mm=mm;Near=near;Segment=segment;}
        public static Match Missing {get{return new Match(double.NaN,-1,-1);}}
    }

    // A trailing mean is evaluated in one loading direction at a time. The time of the event
    // belongs to the raw turning point, never to the later confirmation sample.
    sealed class DropTest {
        double first,high,low,threshold,rise;
        int best,below;
        bool initialized,fallen;
        public void Reset(){ initialized=false;fallen=false;below=0; }
        public int Check(List<Point> data, Options o, int sign,int i) {
            double a=sign*data[i].Mean;
            if(double.IsNaN(a))return -1;
            if(!initialized) { first=high=a; rise=0; best=i; initialized=true;return -1; }
            if(fallen) {
                low=Math.Min(a,low);
                if(a<=o.MinLoad*.15) { Reset();return -1; }
                if(a-low>=threshold) return best;
                return -1;
            }
            first=Math.Min(first,a);
            if(a>=high) { high=a; rise=high-first; best=i; below=0; return -1; }
            threshold=Math.Max(o.Drop,o.Percent*high/100);
            if(rise<o.Drop && high-a>=o.Drop) {first=high=a;rise=0;best=i;below=0;return -1;}
            if(high<o.MinLoad || rise<o.Drop || high-a+1e-10<threshold) {below=0;return -1;}
            if(++below<o.Sustain) return -1;
            int end=best;
            // Locate the highest raw force in the window that generated the local high.
            best=Math.Max(0,end-o.Window+1);
            for(int j=best+1;j<=end;j++) if(sign*data[j].Y>=sign*data[best].Y)best=j;
            if(!o.Reload) return best;
            fallen=true;low=a;
            if(a<=o.MinLoad*.15)Reset();
            return -1;
        }
    }

    sealed class Metrics {
        public int Compression=-1,Tension=-1,Drop=-1,Confirmed=-1,Gaps;
        public const double Gap=.05;
        readonly DropTest pos=new DropTest(),neg=new DropTest();
        double sum; int since;
        public void Add(List<Point> a,int i,Options o,double gap=Gap) {
            Point s=a[i];
            if(i>0 && s.T-a[i-1].T>gap) { Gaps++; sum=0; since=0; pos.Reset();neg.Reset(); }
            s.Segment=Gaps;
            if(s.Y>0 && (Compression<0 || s.Y>a[Compression].Y)) Compression=i;
            if(s.Y<0 && (Tension<0 || s.Y<a[Tension].Y)) Tension=i;
            sum+=s.Y; since++;
            if(since>o.Window) sum-=a[i-o.Window].Y;
            s.Mean=since>=o.Window?sum/o.Window:double.NaN;
            a[i]=s;
            if(Drop>=0)return;
            if(o.Direction!=2)Drop=pos.Check(a,o,1,i);
            if(Drop<0 && o.Direction!=1)Drop=neg.Check(a,o,-1,i);
            if(Drop>=0) Confirmed=i;
        }
    }
    sealed class Run {
        public readonly List<Point> Force=new List<Point>();
        public readonly List<Travel> Positions=new List<Travel>();
        public Metrics Stats=new Metrics();
        public Options Opt;
        public RunInfo Info=new RunInfo();
        public string Dir="",Source="",Unit="N",Setup="",Model="",GaugeSerial="",PanelSerial="",Note="";
        public string Problems=""; // files the last export could not write; rebuilt on every export
        public double Baseline=double.NaN, BaselineTime=double.NaN;
        public const double MaxGap=.20,MaxRtt=.12;
        // A gauge that only answers the reading request is read one request at a time. Its
        // readings come more slowly than a stream's, so a longer silence counts as a gap.
        public bool Polled;
        public const double PolledGap=.25;
        public double GapLimit {get{return Polled?PolledGap:Metrics.Gap;}}
        // Decimals of a newton worth showing for this run, judged from its first readings.
        int digits=2,judged;
        public int Digits {get{return digits;}}
        public int Count {get{return Force.Count;}}
        public double End {get{return Count==0?0:Force[Count-1].T;}}
        public Run(Options o){Opt=o.Copy();}
        public void Add(Point p) {
            if(p.T<End)throw new FormatException("Non-monotonic force timestamp.");
            Force.Add(p);
            if(judged<40){judged++;digits=Math.Max(digits,Format.Digits(p.Raw,Unit));}
            Stats.Add(Force,Count-1,Opt,GapLimit);
            if(Count==1)SetOrigin();
        }
        public void Recalculate(Options next) {
            Opt=next.Copy(); Stats=new Metrics();
            for(int i=0;i<Count;i++) Stats.Add(Force,i,Opt,GapLimit);
        }
        public void AddTravel(Travel t) {
            if(Positions.Count>0) {
                Travel prev=Positions[Positions.Count-1];
                if(t.T<prev.T)throw new FormatException("Non-monotonic travel timestamp.");
                t.Segment=prev.Segment+((t.T-prev.T>MaxGap || t.Rtt>MaxRtt || prev.Rtt>MaxRtt)?1:0);
            }
            Positions.Add(t);SetOrigin();
        }
        void SetOrigin() {
            if(!double.IsNaN(Baseline)||Positions.Count==0)return;
            Travel p=Positions[Positions.Count-1];
            if(p.T<0 || p.Rtt>MaxRtt)return;
            Match zero=At(0);
            Baseline=zero.Near<0?p.Mm:zero.Mm; BaselineTime=zero.Near<0?p.T:0;
        }
        public int Lower(double t) {
            int a=0,b=Count;
            while(a<b) { int m=a+(b-a)/2; if(Force[m].T<t)a=m+1;else b=m; }
            return a;
        }
        public Match At(double time) {
            int l=0,r=Positions.Count;
            while(l<r) { int m=l+(r-l)/2;if(Positions[m].T<time)l=m+1;else r=m; }
            if(l==Positions.Count)return Match.Missing;
            var b=Positions[l];
            if(b.Rtt>MaxRtt)return Match.Missing;
            if(time==b.T)return new Match(b.Mm,l,b.Segment);
            if(l==0)return Match.Missing;
            var a=Positions[l-1];
            if(a.Segment!=b.Segment || a.Rtt>MaxRtt || b.T<=a.T)return Match.Missing;
            double k=(time-a.T)/(b.T-a.T);
            return new Match(a.Mm+(b.Mm-a.Mm)*k,k<=.5?l-1:l,b.Segment);
        }
        public double Peak(int i){return i<0?double.NaN:Force[i].Y;}
    }
}

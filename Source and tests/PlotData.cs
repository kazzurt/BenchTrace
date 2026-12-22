using System;
using System.Collections.Generic;

namespace BenchTrace {
    sealed class View {
        public int Mode; // force / travel, force / time, travel / time
        public bool Zero, Held, Speed, Mean, All=true;
        public double Minutes=.5, Left, Right, End;
        public void Hold(Snapshot frame){Held=true;Left=frame.Left;Right=frame.Right;End=frame.Duration;}
        public void Bounds(double l,double width) {
            width=Math.Max(.02,Math.Min(Math.Max(1,End),width));
            Left=Math.Max(0,Math.Min(l,End-width));Right=Left+width;
        }
        public void Zoom(Snapshot f,double frac,int delta) {
            if(!Held) Hold(f);
            double w=Right-Left;
            double span=Math.Max(.02,Math.Min(Math.Max(1,End),w*Math.Pow(.78,delta/120.0)));
            Bounds(Left+(w-span)*frac,span);
        }
    }
    struct Vertex {
        public double T,Y,Mean,Mm,Relative,Calc;
        public int Segment, TravelSegment,Index;
        public Vertex(Run r,int i) {
            var p=r.Force[i];Match m=r.At(p.T);
            T=p.T;Y=p.Y;Mean=p.Mean;Mm=m.Mm;Relative=m.Mm-r.Baseline;Calc=r.Opt.Estimate(T);
            Segment=p.Segment;TravelSegment=m.Segment;Index=i;
        }
    }
    sealed class Snapshot {
        public double Left,Right,Duration,Rate,Last=double.NaN,Delta=double.NaN,Absolute=double.NaN;
        public int Count,TravelCount,Gaps;
        public int Digits=2,LiveDigits=2,GapMs=50;   // decimals of a newton for the run and for the gauge now, and what counts as a gap
        public readonly List<Vertex> Line=new List<Vertex>();
        public Vertex? Compression,Tension,Drop;
        public Options Opt;
        public string Gauge="",Panel="",Note="",Name="";
        public bool GaugeOk,PanelOk,Active,Busy,Starting,Low;
        public double GaugeNow=double.NaN,PanelNow=double.NaN;
        public bool FromFile;
    }

    // Preserve time order even when travel reverses. The pyramid stores force extrema
    // at 16, 256, 4096... samples. Chart simplification never touches the saved rows.
    sealed class PlotData {
        struct Band {public int Min,Max; public Band(int i){Min=Max=i;}}
        List<Band>[] levels=new List<Band>[5];
        Run source;
        int built;
        void Include(ref Band a,int lo,int hi) {
            if(source.Force[lo].Y<source.Force[a.Min].Y)a.Min=lo;
            if(source.Force[hi].Y>source.Force[a.Max].Y)a.Max=hi;
        }
        void Extend(Run r) {
            if(source!=r) {
                source=r;built=0;
                for(int i=0;i<levels.Length;i++)levels[i]=new List<Band>();
            }
            for(;built+16<=r.Count;){
                built+=16;
                for(int k=0,size=16;k<levels.Length && built%size==0;k++,size*=16) {
                    var b=new Band(built-size);
                    if(k==0){for(int j=built-15;j<built;j++)Include(ref b,j,j);}
                    else {
                        var prev=levels[k-1];
                        for(int j=prev.Count-16;j<prev.Count;j++)Include(ref b,prev[j].Min,prev[j].Max);
                    }
                    levels[k].Add(b);
                }
            }
        }
        void Add(Snapshot s,int i) {
            if(s.Line.Count>0 && s.Line[s.Line.Count-1].Index>=i)return;
            s.Line.Add(new Vertex(source,i));
        }
        public Snapshot Get(Run r,Options config,View v,int width) {
            var s=new Snapshot();s.Opt=(r==null?config:r.Opt).Copy();
            double span=v.Minutes*60;
            if(r!=null) {s.Duration=r.End;s.Count=r.Count;s.TravelCount=r.Positions.Count;s.Name=r.Source!=""?System.IO.Path.GetFileName(r.Source):System.IO.Path.GetFileName(r.Dir);s.FromFile=r.Source!="";}
            s.Left=v.Held?v.Left:v.All?0:Math.Max(0,s.Duration-span);
            s.Right=v.Held?v.Right:v.All?Math.Max(s.Duration,1):Math.Max(s.Duration,span);
            if(s.Count==0)return s;
            Extend(r);
            s.Last=r.Force[s.Count-1].Y;
            if(s.TravelCount>0) {
                int p=s.TravelCount-1;
                while(p>0 && r.Positions[p].T>r.End && r.Positions[p-1].T>=r.End)p--;
                var a=r.Positions[p];
                if(Math.Abs(a.T-r.End)<=Run.MaxGap && a.Rtt<=Run.MaxRtt) {s.Absolute=a.Mm;s.Delta=a.Mm-r.Baseline;}
            }
            int recent=r.Lower(r.End-2);
            if(s.Duration-r.Force[recent].T>.25)s.Rate=(s.Count-recent-1)/(s.Duration-r.Force[recent].T);
            var stats=r.Stats;s.Gaps=stats.Gaps;s.Low=r.Setup.Contains(";B3");
            s.Digits=r.Digits;s.GapMs=(int)Math.Round(r.GapLimit*1000);
            if(stats.Compression>=0)s.Compression=new Vertex(r,stats.Compression);
            if(stats.Tension>=0)s.Tension=new Vertex(r,stats.Tension);
            if(stats.Drop>=0)s.Drop=new Vertex(r,stats.Drop);
            int start=r.Lower(s.Left),end=r.Lower(Math.Min(s.Right,v.Held?v.End:s.Duration)+.000000001);
            int stride=Math.Max(1,(end-start)/Math.Max(width,150));
            for(int i=start;i<end;) {
                int next=Math.Min(end,i+stride);
                var b=new Band(i);Add(s,i);
                while(i<next) {
                    int k=levels.Length-1;
                    for(;k>=0;k--){
                        int len=1<<(4*(k+1));
                        if((i&(len-1))!=0||i+len>next)continue;
                        var item=levels[k][i/len];Include(ref b,item.Min,item.Max);i+=len;break;
                    }
                    if(k<0){Include(ref b,i,i);i++;}
                }
                Add(s,Math.Min(b.Min,b.Max));Add(s,Math.Max(b.Min,b.Max));Add(s,next-1);
            }
            return s;
        }
    }
}

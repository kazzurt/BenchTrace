using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace BenchTrace {
    // The plot. The window, the saved report and the printed page all draw it here.
    // Results are numbered marks on the trace. The numbers match the rows of the results table.
    static class Chart {
        public const float MarkRadius=9;
        // Which of the three result marks the last Draw on this thread put on the plot (bit 0 is mark 1).
        // The results table shows a row's number filled only when its mark is on screen.
        [ThreadStatic] public static int Marked;
        static readonly Color ForceWithMean=Theme.Hex(0x9DB9E3);
        static double Step(double ideal) {
            double decade=Math.Pow(10,Math.Floor(Math.Log10(ideal))),r=ideal/decade;
            return decade*(r<=1?1:r<=2?2:r<=2.5?2.5:r<=5?5:10);
        }
        static string Tick(double v,double step) {
            int digits=0;while(digits<6 && Math.Abs(step-Math.Round(step))>1e-7){step*=10;digits++;}
            return Format.F(Math.Abs(v)<1e-8?0:v,digits);
        }
        static void Range(ref double low,ref double high,double minSpan,float pixels,int spacing,out double step) {
            double span=Math.Max(minSpan,(high-low)*1.13),mid=(high+low)/2;
            step=Step(span/Math.Max(3,pixels/spacing));
            low=Math.Floor((mid-span*.5)/step+1e-8)*step;
            high=Math.Ceiling((mid+span*.5)/step-1e-8)*step;
        }
        public static double X(View v,Vertex a){return v.Mode==0?(v.Speed?a.Calc:a.Relative):a.T;}
        public static double Y(View v,Vertex a,bool mean){return v.Mode==2?(v.Speed?a.Calc:a.Relative):mean?a.Mean:a.Y;}
        public static string Distance(View v){return v.Speed?"Calculated travel (mm)":"Displacement (mm)";}
        public static string Title(View v){return v.Mode==0?"Force against "+(v.Speed?"calculated travel":"displacement"):v.Mode==1?"Force against time":(v.Speed?"Calculated travel":"Displacement")+" against time";}
        static void Key(Canvas c,ref float right,float cy,string text,Color ink,float width) {
            float w=c.Width(text,12);
            right-=w;c.Text(text,right,cy,w+2,12,Theme.Ink2);
            right-=26;c.Line(ink,right,cy,right+18,cy,width);
            right-=18;
        }
        struct Mark {public int Number;public float X,Y,Lx,Ly;public int Side;}
        // Draws into area and returns the rectangle inside the axes. The caption is set at the
        // top right, above the plot: the window puts the run's ID and the span in view there.
        public static RectangleF Draw(Canvas c,RectangleF area,Snapshot f,View v,bool live,bool hover,PointF pointer,string emptyTitle,string emptyHint,string caption="") {
            var g=c.G;Marked=0;
            var plot=RectangleF.FromLTRB(area.Left+58,area.Top+30,area.Right-20,area.Bottom-46);
            if(plot.Width<60||plot.Height<40)return plot;
            bool travel=v.Mode!=1,isForce=v.Mode!=2,mean=isForce&&v.Mean;
            string xTitle=v.Mode==0?Distance(v):"Elapsed time (s)",yTitle=isForce?"Force (N)":Distance(v);
            // The newest reading has no later travel reply to interpolate to yet. While a run is
            // live, the latest travel stands in for it, so the head of the trace and its mark are drawn.
            Func<Vertex,double> xOf=a=> {
                double x=X(v,a);
                if(double.IsNaN(x)&&v.Mode==0&&!v.Speed&&live&&a.T>=f.Duration-Run.MaxGap)x=f.Delta;
                return x;
            };
            Func<Vertex,bool,double> yOf=(a,avg)=> {
                double y=Y(v,a,avg);
                if(double.IsNaN(y)&&v.Mode==2&&!v.Speed&&live&&a.T>=f.Duration-Run.MaxGap)y=f.Delta;
                return y;
            };
            double xl=double.MaxValue,xh=double.MinValue,yl=double.MaxValue,yh=double.MinValue;
            int valid=0;
            foreach(Vertex a in f.Line) {
                double x=xOf(a),y=yOf(a,false);if(double.IsNaN(x)||double.IsNaN(y))continue;
                xl=Math.Min(xl,x);xh=Math.Max(xh,x);yl=Math.Min(yl,y);yh=Math.Max(yh,y);valid++;
                if(mean && !double.IsNaN(a.Mean)){yl=Math.Min(yl,a.Mean);yh=Math.Max(yh,a.Mean);}
            }
            bool empty=valid==0;
            if(empty){xl=0;xh=1;yl=0;yh=1;}
            if(v.Zero){yl=Math.Min(0,yl);yh=Math.Max(0,yh);}
            double xs,ys;
            if(v.Mode==0)Range(ref xl,ref xh,.1,plot.Width,85,out xs);
            else{xl=f.Left;xh=f.Right;if(xh<=xl)xh=xl+1;xs=Step((xh-xl)/Math.Max(3,plot.Width/89));}
            Range(ref yl,ref yh,isForce?.4:.1,plot.Height,52,out ys);
            double x0=xl,x1=xh,y0=yl,y1=yh;
            Func<double,float> px=t=>plot.Left+(float)((t-x0)/(x1-x0)*plot.Width);
            Func<double,float> py=y=>plot.Bottom-(float)((y-y0)/(y1-y0)*plot.Height);

            c.Text(yTitle,area.Left+10,area.Top+13,220,12,Theme.Ink2);
            float edge=plot.Right;
            if(caption!="") {
                float cw=Math.Min(c.Width(caption,12),plot.Width*.6f);
                c.Text(caption,edge-cw,area.Top+13,cw+2,12,Theme.Ink2,0,2);edge-=cw+22;
            }
            if(!empty && mean && edge-plot.Left>330) {
                Key(c,ref edge,area.Top+13,f.Opt.Window+"-point mean",Theme.Mean,2);
                Key(c,ref edge,area.Top+13,"Force",ForceWithMean,2);
            }
            // With nothing to plot there is no scale to show: draw the frame and say what to do next.
            if(!empty) {
                for(int i=0;i<=Math.Round((yh-yl)/ys) && i<90;i++) {
                    double val=yl+ys*i;float sy=py(val);
                    c.Hair(Math.Abs(val)<1e-9&&i>0?Theme.Axis:Theme.Grid,plot.Left,sy,plot.Right,sy);
                    c.Number(Tick(val,ys),plot.Left-9,sy,12,Theme.Ink2);
                }
                double first=Math.Ceiling(xl/xs-1e-8)*xs;
                for(int i=0;i<90;i++) {
                    double t=first+i*xs;if(t>xh+xs*1e-7)break;
                    float sx=px(t);
                    c.Hair(Math.Abs(t)<1e-9&&sx>plot.Left+1?Theme.Axis:Theme.Grid,sx,plot.Top,sx,plot.Bottom);
                    c.Number(Tick(t,xs),sx,plot.Bottom+15,12,Theme.Ink2,0,1);
                }
            }
            c.Hair(Theme.Axis,plot.Left,plot.Top,plot.Left,plot.Bottom);
            c.Hair(Theme.Axis,plot.Left,plot.Bottom,plot.Right,plot.Bottom);
            c.Text(xTitle,plot.Left,plot.Bottom+35,plot.Width,12,Theme.Ink2,0,1);
            if(empty) {
                float mid=plot.Top+plot.Height/2;
                c.Text(emptyTitle,plot.Left,mid-11,plot.Width,16,Theme.Ink,1,1);
                c.Text(emptyHint,plot.Left,mid+13,plot.Width,13,Theme.Ink2,0,1);
                return plot;
            }
            bool cursor=hover&&plot.Contains(pointer);
            double best=Double.MaxValue;Vertex nearest=new Vertex();PointF cross=new PointF();
            var saved=g.Save();g.SetClip(RectangleF.Inflate(plot,3,3));
            PointF end=new PointF(float.NaN,0),begin=new PointF(float.NaN,0);
            // The force line first, then the moving mean over it. With the mean on, the force
            // line steps back to a lighter blue so the two can be told apart.
            for(int pass=0;pass<2;pass++) {
                bool avg=pass==1;
                if(avg&&!mean)continue;
                var points=new List<PointF>();int seg=-1,tseg=-1;
                Color ink=avg?Theme.Mean:mean?ForceWithMean:Theme.Series;
                using(var p=new Pen(ink,2f)) {
                    p.LineJoin=LineJoin.Round;p.StartCap=p.EndCap=LineCap.Round;
                    Action flush=delegate{
                        if(points.Count>1)g.DrawLines(p,points.ToArray());
                        else if(points.Count==1)c.Disc(ink,points[0].X,points[0].Y,1.5f);
                        points.Clear();
                    };
                    foreach(var a in f.Line) {
                        double x=xOf(a),y=yOf(a,avg);
                        if(a.Segment!=seg || (travel&&!v.Speed&&tseg!=a.TravelSegment)){flush();seg=a.Segment;tseg=a.TravelSegment;}
                        if(double.IsNaN(x)||double.IsNaN(y)){flush();continue;}
                        var pt=new PointF(px(x),py(y));
                        if(points.Count==0 || pt!=points[points.Count-1])points.Add(pt);
                        if(!avg){
                            if(float.IsNaN(begin.X))begin=pt;
                            end=pt;
                            if(cursor) {
                                double dx=pointer.X-pt.X,dy=pointer.Y-pt.Y,dist=dx*dx+(v.Mode==0?dy*dy:0);
                                if(dist<best){best=dist;nearest=a;cross=pt;}
                            }
                        }
                    }
                    flush();
                }
            }
            // Force against travel can double back on itself. An open ring marks where the trace starts.
            if(v.Mode==0 && !float.IsNaN(begin.X) && f.Left<=1e-9) {
                c.Disc(Theme.Series,begin.X,begin.Y,4.5f);c.Disc(Theme.Surface,begin.X,begin.Y,2.6f);
            }
            if(live && !float.IsNaN(end.X)){c.Disc(Theme.Surface,end.X,end.Y,6);c.Disc(Theme.Series,end.X,end.Y,4);}
            g.Restore(saved);

            var marks=new List<Mark>();
            Vertex?[] events={f.Compression,f.Tension,f.Drop};
            for(int i=0;i<3;i++) {
                if(!events[i].HasValue)continue;var a=events[i].Value;
                double mx=xOf(a),my=yOf(a,false);
                if(double.IsNaN(mx)||double.IsNaN(my)||a.T<f.Left-1e-9||a.T>f.Right+1e-9)continue;
                float ux=px(mx),uy=py(my);
                if(!RectangleF.Inflate(plot,1,1).Contains(ux,uy))continue;
                // In travel against time every mark sits on a rising or falling line: place them all above.
                marks.Add(new Mark{Number=i+1,X=ux,Y=uy,Side=isForce?i:0});
                Marked|=1<<i;
            }
            // Place each numbered disc clear of the trace's turning point and of the other discs.
            float[][] offsets={
                new float[]{16,-26, -16,-26, 28,-8, -28,-8, 20,24, -20,24},   // above a high point
                new float[]{16,26, -16,26, 28,8, -28,8, 20,-24, -20,-24},     // below a low point
                new float[]{-22,-22, -30,-4, 14,-28, -18,24, 26,10, 26,-12}}; // up and to the left of a drop
            for(int i=0;i<marks.Count;i++) {
                Mark m=marks[i];float[] o=offsets[m.Side];bool placed=false;
                for(int k=0;k<o.Length&&!placed;k+=2) {
                    float lx=m.X+o[k],ly=m.Y+o[k+1];
                    if(lx-MarkRadius<plot.Left+2||lx+MarkRadius>plot.Right-2||ly-MarkRadius<plot.Top+2||ly+MarkRadius>plot.Bottom-2)continue;
                    bool clash=false;
                    for(int j=0;j<marks.Count;j++) {
                        if(j==i)continue;
                        float qx=j<i?marks[j].Lx:marks[j].X,qy=j<i?marks[j].Ly:marks[j].Y;
                        float d=j<i?MarkRadius*2+3:MarkRadius+6;
                        if((qx-lx)*(qx-lx)+(qy-ly)*(qy-ly)<d*d){clash=true;break;}
                    }
                    if(clash)continue;
                    m.Lx=lx;m.Ly=ly;placed=true;
                }
                if(!placed){m.Lx=Math.Max(plot.Left+MarkRadius+2,Math.Min(plot.Right-MarkRadius-2,m.X+o[0]));m.Ly=Math.Max(plot.Top+MarkRadius+2,Math.Min(plot.Bottom-MarkRadius-2,m.Y+o[1]));}
                marks[i]=m;
            }
            foreach(Mark m in marks) {
                c.Line(Theme.Mark,m.X,m.Y,m.Lx,m.Ly,1.2f);
                c.Disc(Theme.Surface,m.X,m.Y,5.5f);c.Disc(Theme.Mark,m.X,m.Y,3.5f);
                c.Disc(Theme.Surface,m.Lx,m.Ly,MarkRadius+1.5f);c.Disc(Theme.Mark,m.Lx,m.Ly,MarkRadius);
                c.Number(m.Number.ToString(),m.Lx,m.Ly+.5f,12,Color.White,1,1);
            }
            if(cursor && best<Double.MaxValue) {
                c.Hair(Theme.Ink3,cross.X,plot.Top,cross.X,plot.Bottom);
                c.Hair(Theme.Ink3,plot.Left,cross.Y,plot.Right,cross.Y);
                c.Disc(Theme.Surface,cross.X,cross.Y,6);c.Disc(Theme.Ink,cross.X,cross.Y,3.5f);
                const float bw=196,bh=74;
                float bx=cross.X+bw+18<plot.Right?cross.X+14:cross.X-bw-14;
                float by=Math.Max(plot.Top+2,Math.Min(plot.Bottom-bh-2,cross.Y-bh-12));
                c.Fill(Theme.Surface,bx,by,bw,bh,4);c.Frame(Theme.HairStrong,bx,by,bw,bh,4);
                string[] names={"Force",v.Speed?"Calculated travel":"Displacement","Time"};
                string[] values={Format.F(nearest.Y,f.Digits)+" N",Format.F(v.Speed?nearest.Calc:nearest.Relative,3)+" mm",Format.F(nearest.T,3)+" s"};
                for(int i=0;i<3;i++) {
                    c.Text(names[i],bx+11,by+16+i*21,110,12,Theme.Ink2);
                    c.Number(values[i],bx+bw-11,by+16+i*21,13,Theme.Ink,i==0?1:0);
                }
            }
            return plot;
        }
    }
}

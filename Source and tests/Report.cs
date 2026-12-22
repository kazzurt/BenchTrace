using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BenchTrace {
    // The one-page test record. One drawing routine serves the saved PDF, a paper printer
    // and the image written when no PDF printer is installed.
    static class Report {
        public const string PdfPrinter="Microsoft Print to PDF";
        public const float W=816,H=1056,M=56; // US Letter at 96 units to the inch

        public static View ViewFor(Run r) {
            var v=new View{All=true,Zero=true,Mode=1};
            bool aligned=false;
            if(r.Positions.Count>0 && !double.IsNaN(r.Baseline)) {
                int step=Math.Max(1,r.Count/200);
                for(int i=0;i<r.Count&&!aligned;i+=step)aligned=r.At(r.Force[i].T).Near>=0;
            }
            if(aligned)v.Mode=0;
            else if(r.Opt.Speed!=0){v.Mode=0;v.Speed=true;}
            return v;
        }
        static void Pair(Canvas c,string label,string value,float x,ref float y,float width,int lines=1) {
            c.Text(label,x,y+8,112,11.5f,Theme.Ink2);
            if(lines<=1){c.Text(value==""?"—":value,x+116,y+8,width-116,12,Theme.Ink);y+=19;}
            else{float used=c.Block(value==""?"—":value,x+116,y+1,width-116,12,Theme.Ink,lines*15.5f);y+=Math.Max(19,used+5);}
        }
        static string Date(DateTime t,string format){return t==DateTime.MinValue?"":t.ToString(format,Format.Inv);}
        public static void Draw(Canvas c,float w,float h,Run r) {
            var o=r.Opt;var info=r.Info;View v=ViewFor(r);
            Snapshot snap=new PlotData().Get(r,o,v,1500);
            float l=M,right=w-M,width=w-2*M,y=M;
            c.Fill(Color.White,0,0,w,h);

            string title=info.Specimen.Trim()==""?"Unnamed test":info.Specimen.Trim();
            c.Text(title,l,y+16,width-210,27,Theme.Ink,1);
            c.Text("Force test record",l,y+43,300,13,Theme.Ink2);
            c.Text(Date(info.Started,"d MMMM yyyy"),right-210,y+12,210,14,Theme.Ink,1,2);
            c.Text(Date(info.Started,"HH:mm:ss"),right-210,y+31,210,12,Theme.Ink2,0,2);
            if(info.Operator.Trim()!="")c.Text("Operator  "+info.Operator.Trim(),right-260,y+48,260,12,Theme.Ink2,0,2);
            y+=62;
            c.Fill(Theme.Band,l,y,width,3);
            y+=14;

            c.Text(Chart.Title(v),l,y+8,width,13,Theme.Ink,1);
            y+=14;
            const float ch=372;
            Chart.Draw(c,new RectangleF(l-8,y,width+20,ch),snap,v,false,false,new PointF(-1,-1),"No readings","");
            y+=ch+10;

            // Results, numbered as on the plot.
            float[] cols={0,34,width-330,width-232,width-132,width-58,width};
            c.Text("Results",l,y+8,120,13,Theme.Ink,1);
            string[] heads={"Force (N)",v.Speed?"Calc. travel (mm)":"Displacement (mm)","Time (s)","Reading"};
            float[] ends={l+cols[2]+64,l+cols[4]-18,l+cols[5]-6,right};
            for(int i=0;i<4;i++)c.Text(heads[i],ends[i]-130,y+8,130,11.5f,Theme.Ink2,0,2);
            y+=20;c.Hair(Theme.Axis,l,y,right,y);
            string[] names={"Peak compression","Peak tension","First drop candidate"};
            int[] at={r.Stats.Compression,r.Stats.Tension,r.Stats.Drop};
            for(int i=0;i<3;i++) {
                float cy=y+15;
                c.Disc(at[i]>=0?Theme.Mark:Theme.Ink3,l+10,cy,Chart.MarkRadius);
                c.Number((i+1).ToString(),l+10,cy+.5f,12,Color.White,1,1);
                c.Text(names[i],l+cols[1],cy,220,13,Theme.Ink);
                if(at[i]<0)c.Text("not found",ends[0]-130,cy,130,12,Theme.Ink3,0,2);
                else {
                    Point p=r.Force[at[i]];double d=v.Speed?o.Estimate(p.T):r.At(p.T).Mm-r.Baseline;
                    c.Number(Format.F(p.Y,r.Digits),ends[0],cy,13,Theme.Ink,1);
                    if(double.IsNaN(d))c.Text("—",ends[1]-30,cy,30,12,Theme.Ink3,0,2);else c.Number(Format.F(d,3),ends[1],cy,13,Theme.Ink);
                    c.Number(Format.F(p.T,3),ends[2],cy,13,Theme.Ink);
                    c.Number((at[i]+1).ToString(Format.Inv),ends[3],cy,13,Theme.Ink);
                }
                y+=30;c.Hair(Theme.Hair,l,y,right,y);
            }
            y+=18;

            float half=(width-28)/2,ly=y,ry=y,rx=l+half+28;
            c.Text("Run",l,ly+8,120,13,Theme.Ink,1);ly+=22;
            Pair(c,"Started",Date(info.Started,"yyyy-MM-dd HH:mm:ss"),l,ref ly,half);
            Pair(c,"Duration",Format.F(r.End,2)+" s",l,ref ly,half);
            Pair(c,"Force readings",r.Count.ToString("N0",Format.Inv)+(r.End>0?"  ("+Format.F((r.Count-1)/r.End,0)+" per second)":""),l,ref ly,half);
            Pair(c,"Travel readings",r.Positions.Count==0?"none":r.Positions.Count.ToString("N0",Format.Inv),l,ref ly,half);
            Pair(c,"Gaps over "+(int)Math.Round(r.GapLimit*1000)+" ms",r.Stats.Gaps.ToString(Format.Inv),l,ref ly,half);
            Pair(c,"Travel shown",v.Mode!=0?"not plotted":v.Speed?"calculated from speed":"measured by the controller",l,ref ly,half);
            Pair(c,"Crosshead speed",o.Speed==0?"not entered":Format.N(o.Speed,"0.####")+" mm/min"+(o.Delay>0?" from "+Format.N(o.Delay)+" s":""),l,ref ly,half);

            c.Text("Instruments and analysis",rx,ry+8,220,13,Theme.Ink,1);ry+=22;
            Pair(c,"Gauge",(r.Model+" "+r.GaugeSerial).Trim(),rx,ref ry,half);
            Pair(c,"Gauge settings",r.Setup.Replace(";","; "),rx,ref ry,half,3);
            Pair(c,"Travel controller",r.Positions.Count==0?"no readings":r.PanelSerial,rx,ref ry,half);
            Pair(c,"First-drop rule",Files.RuleText(o).Replace(" N","\u00A0N").Replace(" readings","\u00A0readings"),rx,ref ry,half,4);
            Pair(c,"Recorded with",info.Software==""?"not stated in the source files":info.Software,rx,ref ry,half);
            y=Math.Max(ly,ry)+12;

            c.Hair(Theme.Hair,l,y,right,y);y+=10;
            c.Text("Notes",l,y+8,120,13,Theme.Ink,1);y+=22;
            float foot=h-M-34;
            string notes=info.Notes.Trim();
            if(r.Note.Trim()!="")notes=(notes==""?"":notes+"\n\n")+"Recording note: "+r.Note.Trim();
            if(notes=="")c.Text("None",l,y+7,200,12,Theme.Ink3);
            else c.Block(notes,l,y,width,12.5f,Theme.Ink,Math.Max(16,foot-y-8));

            c.Hair(Theme.Axis,l,foot,right,foot);
            c.Text("Compression is positive and tension is negative. The first-drop mark is a candidate for review, not a finding of failure.",l,foot+13,width,10.5f,Theme.Ink2);
            string source=r.Dir!=""?Path.GetFileName(r.Dir):r.Source!=""?Path.GetFileName(r.Source):"";
            c.Text(source,l,foot+28,width-200,10.5f,Theme.Ink2);
            c.Text(App.Title,right-200,foot+28,200,10.5f,Theme.Ink2,0,2);
        }
        static void Page(Graphics g,Rectangle bounds,float hardX,float hardY,Run r) {
            // Printer graphics measure in hundredths of an inch. The page is drawn 96 units to the inch.
            float fit=Math.Min(bounds.Width/(W*100f/96),bounds.Height/(H*100f/96));
            if(fit>1)fit=1;
            g.TranslateTransform(-hardX+(bounds.Width-W*100f/96*fit)/2,-hardY+(bounds.Height-H*100f/96*fit)/2);
            g.ScaleTransform(100f/96*fit,100f/96*fit);
            Draw(new Canvas(g,1,true),W,H,r);
        }
        static PrintDocument Document(Run r,PrinterSettings printer) {
            var doc=new PrintDocument();
            if(printer!=null)doc.PrinterSettings=printer;
            doc.DocumentName=(r.Info.Label=="Test"?App.Name+" test":r.Info.Label)+" report";
            doc.PrintController=new StandardPrintController();
            doc.OriginAtMargins=false;
            doc.DefaultPageSettings.Margins=new Margins(0,0,0,0);
            doc.DefaultPageSettings.Landscape=false;
            doc.DefaultPageSettings.Color=true;
            doc.PrintPage+=delegate(object sender,PrintPageEventArgs e) {
                Page(e.Graphics,e.PageBounds,e.PageSettings.HardMarginX,e.PageSettings.HardMarginY,r);
                e.HasMorePages=false;
            };
            return doc;
        }
        public static bool PdfAvailable() {
            try {
                foreach(string name in PrinterSettings.InstalledPrinters)if(String.Equals(name,PdfPrinter,StringComparison.OrdinalIgnoreCase))return true;
            } catch(Exception){}
            return false;
        }
        static void Pdf(Run r,string path) {
            var settings=new PrinterSettings{PrinterName=PdfPrinter,PrintToFile=true,PrintFileName=path};
            if(!settings.IsValid)throw new InvalidPrinterException(settings);
            using(var doc=Document(r,settings)) {
                foreach(PaperSize size in settings.PaperSizes)if(size.Kind==PaperKind.Letter){doc.DefaultPageSettings.PaperSize=size;break;}
                doc.Print();
            }
        }
        public static void Png(Run r,string path,float zoom=2) {
            using(var image=new Bitmap((int)(W*zoom),(int)(H*zoom),PixelFormat.Format24bppRgb))
            using(var g=Graphics.FromImage(image)) {
                image.SetResolution(96*zoom,96*zoom);
                g.ScaleTransform(zoom,zoom);
                Draw(new Canvas(g,zoom,false),W,H,r);
                image.Save(path,ImageFormat.Png);
            }
        }
        // The print spooler can still be writing after Print returns. Wait until the file has
        // stopped growing and can be opened.
        static bool Settled(string path,double until) {
            long last=-1;
            while(Devices.Now<until) {
                try {
                    if(File.Exists(path)) {
                        long size=new FileInfo(path).Length;
                        if(size>500&&size==last){using(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None))return true;}
                        last=size;
                    }
                } catch(IOException){} catch(UnauthorizedAccessException){}
                Thread.Sleep(150);
            }
            return false;
        }
        static void Remove(string path) {
            try{if(File.Exists(path))File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        // Writes the report beside the run and returns the file name. A PDF when the Windows
        // PDF printer is there and finishes within the time limit, otherwise an image, so a
        // printer problem can never hold up the end of a run. The PDF is printed under a
        // temporary name and put in place only when complete, so an earlier report is never
        // mistaken for a new one.
        public static string Save(Run r,string folder,string stem) {
            string pdf=Path.Combine(folder,stem+".pdf"),temp=Path.Combine(folder,"~"+stem+".pdf");
            bool printed=false;
            double until=Devices.Now+30;
            var worker=new Thread(new ThreadStart(delegate {
                try{if(!PdfAvailable())return;Remove(temp);Pdf(r,temp);printed=true;}
                catch(Exception){}
            }));
            worker.IsBackground=true;worker.Name="BenchTrace report";worker.Start();
            if(worker.Join(30000)&&printed&&Settled(temp,until)) {
                try {
                    if(File.Exists(pdf))File.Delete(pdf);
                    File.Move(temp,pdf);
                    return stem+".pdf";
                } catch(Exception e) {
                    Remove(temp);
                    if(e is IOException||e is UnauthorizedAccessException)throw new IOException(stem+".pdf was not written. It may be open in another program.");
                    throw;
                }
            }
            Remove(temp);
            Png(r,Path.Combine(folder,stem+".png"));
            return stem+".png";
        }
        public static void Print(Run r,IWin32Window owner) {
            using(var dialog=new PrintDialog()) {
                dialog.UseEXDialog=true;dialog.AllowSomePages=false;dialog.AllowSelection=false;
                using(var doc=Document(r,null)) {
                    dialog.Document=doc;
                    if(dialog.ShowDialog(owner)!=DialogResult.OK)return;
                    doc.Print();
                }
            }
        }
    }
}

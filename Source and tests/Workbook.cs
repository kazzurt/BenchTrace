using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BenchTrace {
    // Writes a run as an Excel workbook (Office Open XML) with no outside libraries.
    // Sheets: Summary (test details, results, charts), Plot data (the reduced series the
    // charts read) and Data (the complete measurement table from Table, continued on
    // "Data 2", "Data 3"... past maxRows). Rows are streamed into the archive. Values are
    // stored at full precision; number formats only change what is shown.
    // Needs System.IO.Compression.dll beside the usual references.
    static class Workbook {
        const string Decl="<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";
        const string MainNs="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string RelNs="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string PackageRels="http://schemas.openxmlformats.org/package/2006/relationships";
        const string ChartNs="http://schemas.openxmlformats.org/drawingml/2006/chart";
        const string DrawNs="http://schemas.openxmlformats.org/drawingml/2006/main";
        const string Locked="The workbook is open in another program.";
        const string PlotSheet="'Plot data'!";
        // Cell styles: their order in cellXfs below.
        const int Plain=0,Header=1,Title=2,Label=3,Value=4,Wrap=5,Note=6,Whole=7,Seconds=8,Newtons=9,Millimetres=10,Millis=11,ValueFixed=12,FiveDecimals=13;
        // The style force is written with in the workbook being made: as many decimals as the gauge resolves.
        [ThreadStatic] static int newtons;
        static int ForceStyle(int digits){return digits>=5?FiveDecimals:digits==4?Seconds:digits==3?Millimetres:Newtons;}
        // The moving mean is a force too. It had three decimals, and gets more only when the gauge resolves more.
        static int MeanStyle {get{return newtons==Seconds||newtons==FiveDecimals?newtons:Millimetres;}}
        const string ForceColour="1F5FBF",EventColour="8E2A8B",GridColour="D9D9D9";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false);

        struct Event {
            public string Name; public Vertex At;
            public Event(string name,Vertex at){Name=name;At=at;}
        }

        // Writes beside the target and moves the finished file into place, so a failure
        // never leaves a half-written workbook. Throws IOException when the target is open.
        public static void Write(string path,Run r,int maxRows=1000000) {
            if(r==null)throw new ArgumentNullException("r");
            if(maxRows<1 || maxRows>1048575)throw new ArgumentOutOfRangeException("maxRows","A sheet holds at most 1,048,575 data rows.");
            string full=Path.GetFullPath(path),dir=Path.GetDirectoryName(full);
            Directory.CreateDirectory(dir);
            if(IsOpen(full))throw new IOException(Locked);
            string temp=Path.Combine(dir,"~"+Path.GetFileNameWithoutExtension(full)+" "+Guid.NewGuid().ToString("N").Substring(0,8)+".tmp");
            try {
                using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
                using(var zip=new ZipArchive(fs,ZipArchiveMode.Create))
                    Build(zip,r,maxRows);
                if(File.Exists(full)) {
                    try{File.Replace(temp,full,null,true);}
                    catch(IOException ex){if(IsOpen(full))throw new IOException(Locked,ex);throw;}
                } else File.Move(temp,full);
            } finally {
                try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        static bool IsOpen(string path) {
            if(!File.Exists(path))return false;
            try{using(new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}return false;}
            catch(IOException){return File.Exists(path);}
        }

        static void Build(ZipArchive zip,Run r,int maxRows) {
            Snapshot plot=new PlotData().Get(r,r.Opt,new View{Mode=1,All=true},2500);
            List<Vertex> line=plot.Line;
            int known=0;
            foreach(Vertex v in line)if(!double.IsNaN(v.Relative) && ++known>=2)break;
            // Second chart: 1 measured displacement, 2 calculated travel, 0 none.
            int second=known>=2?1:r.Opt.Speed!=0?2:0;
            var events=new List<Event>();
            if(r.Stats.Compression>=0)events.Add(new Event("Peak compression",new Vertex(r,r.Stats.Compression)));
            if(r.Stats.Tension>=0)events.Add(new Event("Peak tension",new Vertex(r,r.Stats.Tension)));
            if(r.Stats.Drop>=0)events.Add(new Event("First drop candidate",new Vertex(r,r.Stats.Drop)));
            int dataSheets=(int)Math.Max(1,((long)r.Count+maxRows-1)/maxRows);
            int charts=second==0?1:2;
            var names=new List<string>{"Summary","Plot data"};
            for(int k=0;k<dataSheets;k++)names.Add(k==0?"Data":"Data "+(k+1).ToString(Format.Inv));

            Entry(zip,"[Content_Types].xml",ContentTypes(names.Count,charts));
            Entry(zip,"_rels/.rels",Decl+"<Relationships xmlns=\""+PackageRels+"\">"+
                "<Relationship Id=\"rId1\" Type=\""+RelNs+"/officeDocument\" Target=\"xl/workbook.xml\"/>"+
                "<Relationship Id=\"rId2\" Type=\""+PackageRels+"/metadata/core-properties\" Target=\"docProps/core.xml\"/>"+
                "<Relationship Id=\"rId3\" Type=\""+RelNs+"/extended-properties\" Target=\"docProps/app.xml\"/></Relationships>");
            Entry(zip,"docProps/core.xml",Core(r));
            Entry(zip,"docProps/app.xml",Decl+"<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Application>"+
                Text(App.Title)+"</Application></Properties>");
            Entry(zip,"xl/workbook.xml",WorkbookPart(names,r,maxRows,dataSheets));
            var rels=new StringBuilder(Decl+"<Relationships xmlns=\""+PackageRels+"\">");
            for(int k=0;k<names.Count;k++)
                rels.Append("<Relationship Id=\"rId"+(k+1)+"\" Type=\""+RelNs+"/worksheet\" Target=\"worksheets/sheet"+(k+1)+".xml\"/>");
            rels.Append("<Relationship Id=\"rId"+(names.Count+1)+"\" Type=\""+RelNs+"/styles\" Target=\"styles.xml\"/></Relationships>");
            Entry(zip,"xl/_rels/workbook.xml.rels",rels.ToString());
            Entry(zip,"xl/styles.xml",Styles);

            newtons=ForceStyle(r.Digits);
            Summary(zip,r,charts);
            Entry(zip,"xl/worksheets/_rels/sheet1.xml.rels",Decl+"<Relationships xmlns=\""+PackageRels+"\">"+
                "<Relationship Id=\"rId1\" Type=\""+RelNs+"/drawing\" Target=\"../drawings/drawing1.xml\"/></Relationships>");
            Entry(zip,"xl/drawings/drawing1.xml",Drawing(charts));
            var drawRels=new StringBuilder(Decl+"<Relationships xmlns=\""+PackageRels+"\">");
            for(int k=1;k<=charts;k++)drawRels.Append("<Relationship Id=\"rId"+k+"\" Type=\""+RelNs+"/chart\" Target=\"../charts/chart"+k+".xml\"/>");
            Entry(zip,"xl/drawings/_rels/drawing1.xml.rels",drawRels.Append("</Relationships>").ToString());

            int n=Math.Max(1,line.Count),e=events.Count;
            Entry(zip,"xl/charts/chart1.xml",Chart("Force vs time","Time (s)","A","B",n,"G",e));
            if(second==1)Entry(zip,"xl/charts/chart2.xml",Chart("Force vs displacement","Displacement (mm)","C","B",n,"I",e));
            if(second==2)Entry(zip,"xl/charts/chart2.xml",Chart("Force vs calculated travel","Calculated travel (mm)","D","B",n,"J",e));

            PlotSheetPart(zip,r,line,events);
            var table=new Table(r);
            for(int k=0;k<dataSheets;k++)
                DataSheet(zip,"xl/worksheets/sheet"+(k+3)+".xml",table,(int)Math.Min(maxRows,(long)r.Count-(long)k*maxRows));
        }

        static void Entry(ZipArchive zip,string name,string content) {
            using(var w=new StreamWriter(zip.CreateEntry(name,CompressionLevel.Optimal).Open(),Utf8))w.Write(content);
        }
        static string ContentTypes(int sheets,int charts) {
            var b=new StringBuilder(Decl+"<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"+
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"+
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"+
                "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>"+
                "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>"+
                "<Override PartName=\"/xl/drawings/drawing1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawing+xml\"/>"+
                "<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>"+
                "<Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/>");
            for(int k=1;k<=sheets;k++)
                b.Append("<Override PartName=\"/xl/worksheets/sheet"+k+".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            for(int k=1;k<=charts;k++)
                b.Append("<Override PartName=\"/xl/charts/chart"+k+".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawingml.chart+xml\"/>");
            return b.Append("</Types>").ToString();
        }
        static string Core(Run r) {
            var b=new StringBuilder(Decl+"<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\""+
                " xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\""+
                " xmlns:dcmitype=\"http://purl.org/dc/dcmitype/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">");
            string specimen=(r.Info.Specimen??"").Trim();
            if(specimen!="")b.Append("<dc:title>"+Text(specimen)+"</dc:title>");
            string now=DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",Format.Inv);
            b.Append("<dc:creator>"+Text(App.Title)+"</dc:creator>");
            b.Append("<dcterms:created xsi:type=\"dcterms:W3CDTF\">"+now+"</dcterms:created>");
            b.Append("<dcterms:modified xsi:type=\"dcterms:W3CDTF\">"+now+"</dcterms:modified>");
            return b.Append("</cp:coreProperties>").ToString();
        }
        static string WorkbookPart(List<string> names,Run r,int maxRows,int dataSheets) {
            var b=new StringBuilder(Decl+"<workbook xmlns=\""+MainNs+"\" xmlns:r=\""+RelNs+"\">"+
                "<bookViews><workbookView xWindow=\"0\" yWindow=\"0\" windowWidth=\"28800\" windowHeight=\"15600\" activeTab=\"0\"/></bookViews><sheets>");
            for(int k=0;k<names.Count;k++)b.Append("<sheet name=\""+Text(names[k])+"\" sheetId=\""+(k+1)+"\" r:id=\"rId"+(k+1)+"\"/>");
            b.Append("</sheets>");
            int columns=new Table(r).Columns.Count;
            if(columns>0) {
                b.Append("<definedNames>");
                for(int k=0;k<dataSheets;k++) {
                    long rows=Math.Min(maxRows,(long)r.Count-(long)k*maxRows);
                    b.Append("<definedName name=\"_xlnm._FilterDatabase\" localSheetId=\""+(k+2)+"\" hidden=\"1\">'"+names[k+2]+"'!$A$1:$"+Column(columns-1)+"$"+(rows+1)+"</definedName>");
                }
                b.Append("</definedNames>");
            }
            return b.Append("</workbook>").ToString();
        }
        const string Styles=Decl+"<styleSheet xmlns=\""+MainNs+"\">"+
            "<numFmts count=\"4\"><numFmt numFmtId=\"164\" formatCode=\"0.0000\"/><numFmt numFmtId=\"165\" formatCode=\"0.000\"/><numFmt numFmtId=\"166\" formatCode=\"0.0\"/><numFmt numFmtId=\"167\" formatCode=\"0.00000\"/></numFmts>"+
            "<fonts count=\"4\">"+
            "<font><sz val=\"11\"/><color theme=\"1\"/><name val=\"Calibri\"/><family val=\"2\"/><scheme val=\"minor\"/></font>"+
            "<font><b/><sz val=\"11\"/><color theme=\"1\"/><name val=\"Calibri\"/><family val=\"2\"/><scheme val=\"minor\"/></font>"+
            "<font><b/><sz val=\"14\"/><color theme=\"1\"/><name val=\"Calibri\"/><family val=\"2\"/><scheme val=\"minor\"/></font>"+
            "<font><i/><sz val=\"10\"/><color rgb=\"FF595959\"/><name val=\"Calibri\"/><family val=\"2\"/><scheme val=\"minor\"/></font></fonts>"+
            "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>"+
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFEDF1F7\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>"+
            "<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border>"+
            "<border><left/><right/><top/><bottom style=\"thin\"><color rgb=\"FFA6A6A6\"/></bottom><diagonal/></border></borders>"+
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>"+
            "<cellXfs count=\"14\">"+
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>"+
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\"/>"+
            "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>"+
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment vertical=\"top\"/></xf>"+
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"top\"/></xf>"+
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"top\" wrapText=\"1\"/></xf>"+
            "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>"+
            "<xf numFmtId=\"1\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"+
            "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"+
            "<xf numFmtId=\"2\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"+
            "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"+
            "<xf numFmtId=\"166\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"+
            "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"top\"/></xf>"+
            "<xf numFmtId=\"167\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"+
            "</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>";

        // Sheet 1: test details, the results table, the sign note and the charts.
        static void Summary(ZipArchive zip,Run r,int charts) {
            var o=r.Opt;var s=r.Stats;var info=r.Info;
            double[] widths={27,12,17,19,23,11,10,30};
            const int valueChars=118; // about the merged B:H width, in characters
            string specimen=(info.Specimen??"").Trim();
            var labels=new List<string>();var values=new List<object>();var styles=new List<int>();
            Action<string,object,int> add=(label,value,style)=>{labels.Add(label);values.Add(value);styles.Add(style);};
            add("Specimen",info.Specimen,Wrap);
            add("Operator",info.Operator,Wrap);
            add("Started",info.Started==DateTime.MinValue?null:info.Started.ToString("yyyy-MM-dd HH:mm:ss",Format.Inv),Wrap);
            add("Notes",info.Notes,Wrap);
            add("Recorded with",String.IsNullOrEmpty(info.Software)?"not stated in the source files":info.Software,Wrap);
            add("Gauge",((r.Model??"")+" "+(r.GaugeSerial??"")).Trim(),Wrap);
            add("Gauge settings",r.Setup,Wrap);
            add("Travel controller",r.Positions.Count==0?"No travel readings":r.PanelSerial,Wrap);
            add("Force readings",r.Count,Value);
            add("Travel replies",r.Positions.Count,Value);
            add("Duration (s)",r.End,ValueFixed);
            add("Force gaps over "+(int)Math.Round(r.GapLimit*1000)+" ms",s.Gaps,Value);
            add("Measured origin (mm)",double.IsNaN(r.Baseline)?null:(object)r.Baseline,ValueFixed);
            add("Crosshead speed (mm/min)",o.Speed==0?(object)"off":o.Speed,Value);
            add("Motion starts at (s)",o.Delay,Value);
            add("First-drop rule",Files.RuleText(o),Wrap);
            add("Run notes",r.Note,Wrap);
            int first=3,results=first+labels.Count+1;
            using(var w=new Sheet(zip,"xl/worksheets/sheet1.xml")) {
                w.Begin("A1:H"+(results+5),true,0,widths);
                w.Row(1,0);w.Text(0,specimen==""?"BenchTrace test":specimen,Title);
                for(int k=0;k<labels.Count;k++) {
                    var text=values[k] as string;
                    int lines=0;
                    if(text!=null)foreach(string part in text.Replace("\r\n","\n").Split('\n'))lines+=Math.Max(1,(part.Length+valueChars-1)/valueChars);
                    w.Row(first+k,lines>1?Math.Min(409,15*lines):0);
                    w.Text(0,labels[k],Label);
                    w.Put(1,values[k],styles[k]);
                }
                string[] heads={"Result","Force (N)","Moving mean (N)","Displacement (mm)","Calculated travel (mm)","Time (s)","Sample","Received UTC"};
                w.Row(results,0);
                for(int c=0;c<heads.Length;c++)w.Text(c,heads[c],Header);
                Result(w,r,results+1,"Peak compression",s.Compression);
                Result(w,r,results+2,"Peak tension",s.Tension);
                Result(w,r,results+3,"First drop candidate",s.Drop);
                Result(w,r,results+4,"Rule triggered",s.Confirmed);
                w.Row(results+5,0);
                w.Text(0,"Compression is positive, tension negative. The first-drop candidate is a review aid, not proof of failure.",Note);
                var tail=new StringBuilder("</sheetData><mergeCells count=\""+labels.Count+"\">");
                for(int k=0;k<labels.Count;k++)tail.Append("<mergeCell ref=\"B"+(first+k)+":H"+(first+k)+"\"/>");
                tail.Append("</mergeCells>");
                w.End(tail.ToString(),"A1:H"+(results+5),"<drawing r:id=\"rId1\"/>");
            }
        }
        static void Result(Sheet w,Run r,int row,string name,int i) {
            w.Row(row,0);w.Text(0,name,Label);
            if(i<0){w.Text(1,"not detected",Plain);return;}
            Point p=r.Force[i];
            w.Num(1,p.Y,newtons);w.Num(2,p.Mean,MeanStyle);
            w.Num(3,r.At(p.T).Mm-r.Baseline,Millimetres);w.Num(4,r.Opt.Estimate(p.T),Millimetres);
            w.Num(5,p.T,Seconds);w.Int(6,i+1,Whole);w.Text(7,Format.Stamp(p.UTC),Plain);
        }

        // Sheet 2: the decimated series behind the charts, and the event points.
        static void PlotSheetPart(ZipArchive zip,Run r,List<Vertex> line,List<Event> events) {
            double[] widths={12,12,19,23,4,22,16,17,25,30};
            int rows=Math.Max(line.Count,events.Count);
            using(var w=new Sheet(zip,"xl/worksheets/sheet2.xml")) {
                w.Begin("A1:J"+(rows+2),false,2,widths);
                w.Row(1,0);
                w.Text(0,"A reduced set of "+line.Count.ToString(Format.Inv)+" points for the charts (force extremes kept). The complete table of "+
                    r.Count.ToString(Format.Inv)+" readings is on the Data sheet.",Note);
                w.Row(2,0);
                string[] heads={"Time (s)","Force (N)","Displacement (mm)","Calculated travel (mm)",null,
                    "Event","Event time (s)","Event force (N)","Event displacement (mm)","Event calculated travel (mm)"};
                for(int c=0;c<heads.Length;c++)if(heads[c]!=null)w.Text(c,heads[c],Header);
                for(int k=0;k<rows;k++) {
                    w.Row(k+3,0);
                    if(k<line.Count) {
                        Vertex v=line[k];
                        w.Num(0,v.T,Seconds);w.Num(1,v.Y,newtons);w.Num(2,v.Relative,Millimetres);w.Num(3,v.Calc,Millimetres);
                    }
                    if(k<events.Count) {
                        Vertex v=events[k].At;
                        w.Text(5,events[k].Name,Plain);
                        w.Num(6,v.T,Seconds);w.Num(7,v.Y,newtons);w.Num(8,v.Relative,Millimetres);w.Num(9,v.Calc,Millimetres);
                    }
                }
                w.End("</sheetData>","A1:J"+(rows+2),"");
            }
        }

        // Sheets 3 onward: the complete measurement table, at most maxRows rows per sheet.
        static void DataSheet(ZipArchive zip,string name,Table table,int rows) {
            int n=table.Columns.Count;
            using(var w=new Sheet(zip,name)) {
                if(n==0) {
                    w.Begin("A1",false,0,new double[]{60});
                    w.Row(1,0);w.Text(0,"No data fields were selected for the measurement table.",Note);
                    w.End("</sheetData>","A1","");
                    return;
                }
                var widths=new double[n];var styles=new int[n];
                for(int c=0;c<n;c++) {
                    Field f=table.Kind(c);
                    widths[c]=Math.Max(Width(f),table.Title(c).Length+4);
                    styles[c]=DataStyle(f);
                }
                string range="A1:"+Column(n-1)+(rows+1);
                w.Begin(range,false,1,widths);
                w.Row(1,0);
                for(int c=0;c<n;c++)w.Text(c,table.Title(c),Header);
                for(int k=0;k<rows && table.Next();k++) {
                    w.Row(k+2,0);
                    for(int c=0;c<n;c++)w.Put(c,table.Value(c),styles[c]);
                }
                w.End("</sheetData><autoFilter ref=\""+range+"\"/>",range,"");
            }
        }
        static int DataStyle(Field f) {
            switch(f) {
                case Field.Index:return Whole;
                case Field.Seconds:case Field.TravelTime:return Seconds;
                case Field.Force:case Field.Compression:case Field.Tension:return newtons;
                case Field.Average:return MeanStyle;
                case Field.Position:case Field.Delta:case Field.Calculated:return Millimetres;
                case Field.Rtt:return Millis;
            }
            return Plain;
        }
        static double Width(Field f) {
            switch(f) {
                case Field.Utc:case Field.PanelUtc:return 30;
                case Field.Settings:return 64;
                case Field.Raw:case Field.TravelRaw:return 18;
                case Field.Quality:return 24;
            }
            return 12;
        }

        static string Drawing(int charts) {
            var b=new StringBuilder(Decl+"<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" xmlns:a=\""+DrawNs+"\">");
            for(int k=0;k<charts;k++) {
                int top=27+k*25;
                b.Append("<xdr:twoCellAnchor editAs=\"oneCell\">"+
                    "<xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>"+top+"</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"+
                    "<xdr:to><xdr:col>6</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>"+(top+23)+"</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>"+
                    "<xdr:graphicFrame macro=\"\"><xdr:nvGraphicFramePr><xdr:cNvPr id=\""+(k+2)+"\" name=\"Chart "+(k+1)+"\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>"+
                    "<xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm>"+
                    "<a:graphic><a:graphicData uri=\""+ChartNs+"\"><c:chart xmlns:c=\""+ChartNs+"\" xmlns:r=\""+RelNs+"\" r:id=\"rId"+(k+1)+"\"/></a:graphicData></a:graphic>"+
                    "</xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor>");
            }
            return b.Append("</xdr:wsDr>").ToString();
        }
        // An XY scatter of force against x from the Plot data sheet: one straight-line series
        // without markers, and an optional marker-only "Events" series.
        static string Chart(string title,string xTitle,string x,string y,int n,string ex,int e) {
            var b=new StringBuilder(Decl+"<c:chartSpace xmlns:c=\""+ChartNs+"\" xmlns:a=\""+DrawNs+"\" xmlns:r=\""+RelNs+"\">"+
                "<c:roundedCorners val=\"0\"/><c:chart><c:title>");
            Rich(b,title,1200,true,false);
            b.Append("<c:overlay val=\"0\"/></c:title><c:autoTitleDeleted val=\"0\"/><c:plotArea><c:layout/>"+
                "<c:scatterChart><c:scatterStyle val=\"lineMarker\"/><c:varyColors val=\"0\"/>");
            b.Append("<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:v>Force</c:v></c:tx>"+
                "<c:spPr><a:ln w=\"19050\" cap=\"rnd\"><a:solidFill><a:srgbClr val=\""+ForceColour+"\"/></a:solidFill><a:round/></a:ln></c:spPr>"+
                "<c:marker><c:symbol val=\"none\"/></c:marker>");
            Values(b,"xVal",x,3,n+2);Values(b,"yVal",y,3,n+2);
            b.Append("<c:smooth val=\"0\"/></c:ser>");
            if(e>0) {
                b.Append("<c:ser><c:idx val=\"1\"/><c:order val=\"1\"/><c:tx><c:v>Events</c:v></c:tx>"+
                    "<c:spPr><a:ln w=\"19050\"><a:noFill/></a:ln></c:spPr>"+
                    "<c:marker><c:symbol val=\"circle\"/><c:size val=\"7\"/><c:spPr><a:solidFill><a:srgbClr val=\""+EventColour+"\"/></a:solidFill>"+
                    "<a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\""+EventColour+"\"/></a:solidFill></a:ln></c:spPr></c:marker>");
                Values(b,"xVal",ex,3,e+2);Values(b,"yVal","H",3,e+2);
                b.Append("<c:smooth val=\"0\"/></c:ser>");
            }
            b.Append("<c:axId val=\"500000001\"/><c:axId val=\"500000002\"/></c:scatterChart>");
            Axis(b,500000001,500000002,"b",xTitle);
            Axis(b,500000002,500000001,"l","Force (N)");
            b.Append("</c:plotArea>");
            if(e>0)b.Append("<c:legend><c:legendPos val=\"b\"/><c:overlay val=\"0\"/></c:legend>");
            b.Append("<c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/></c:chart>"+
                "<c:spPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill><a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\""+GridColour+"\"/></a:solidFill></a:ln></c:spPr>"+
                "</c:chartSpace>");
            return b.ToString();
        }
        static void Values(StringBuilder b,string tag,string column,int from,int to) {
            b.Append("<c:"+tag+"><c:numRef><c:f>"+PlotSheet+"$"+column+"$"+from+":$"+column+"$"+to+"</c:f></c:numRef></c:"+tag+">");
        }
        static void Axis(StringBuilder b,int id,int cross,string pos,string title) {
            b.Append("<c:valAx><c:axId val=\""+id+"\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/>"+
                "<c:axPos val=\""+pos+"\"/><c:majorGridlines><c:spPr><a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\""+GridColour+"\"/></a:solidFill></a:ln></c:spPr></c:majorGridlines><c:title>");
            Rich(b,title,1000,false,pos=="l");
            b.Append("<c:overlay val=\"0\"/></c:title><c:numFmt formatCode=\"General\" sourceLinked=\"0\"/>"+
                "<c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"low\"/>"+
                "<c:spPr><a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\"A6A6A6\"/></a:solidFill></a:ln></c:spPr>"+
                "<c:crossAx val=\""+cross+"\"/><c:crosses val=\"autoZero\"/><c:crossBetween val=\"midCat\"/></c:valAx>");
        }
        static void Rich(StringBuilder b,string text,int size,bool bold,bool vertical) {
            string font=" sz=\""+size+"\" b=\""+(bold?1:0)+"\"";
            b.Append("<c:tx><c:rich><a:bodyPr"+(vertical?" rot=\"-5400000\" vert=\"horz\"":"")+"/><a:lstStyle/><a:p><a:pPr><a:defRPr"+font+"/></a:pPr>"+
                "<a:r><a:rPr lang=\"en-US\""+font+"/><a:t>"+Text(text)+"</a:t></a:r></a:p></c:rich></c:tx>");
        }

        // Column letters: 0 is A.
        static string Column(int index) {
            string s="";
            for(index++;index>0;index=(index-1)/26)s=(char)('A'+(index-1)%26)+s;
            return s;
        }
        // Full precision, invariant culture. "R" can fail to round-trip on .NET Framework, so check it.
        static string Number(double v) {
            string s=v.ToString("R",Format.Inv);double back;
            if(!double.TryParse(s,NumberStyles.Float,Format.Inv,out back) || back!=v)s=v.ToString("G17",Format.Inv);
            return s;
        }
        static string Text(string s) {
            var w=new StringWriter(Format.Inv);Escape(w,s);return w.ToString();
        }
        // XML text with the Office escape _xHHHH_ for characters XML 1.0 cannot carry. A literal
        // "_xHHHH_" in the data has its underscore escaped so Excel shows it unchanged.
        // CR LF becomes LF, Excel's line break in a cell.
        static void Escape(TextWriter w,string s) {
            if(s==null)return;
            int n=s.Length;
            for(int i=0;i<n;i++) {
                char ch=s[i];
                switch(ch) {
                    case '&':w.Write("&amp;");continue;
                    case '<':w.Write("&lt;");continue;
                    case '>':w.Write("&gt;");continue;
                    case '"':w.Write("&quot;");continue;
                    case '\n':case '\t':w.Write(ch);continue;
                    case '\r':if(i+1<n && s[i+1]=='\n')continue;w.Write("_x000D_");continue;
                    case '_':w.Write(OfficeEscape(s,i)?"_x005F_":"_");continue;
                }
                if(ch<0x20 || ch==0xFFFE || ch==0xFFFF){w.Write("_x");w.Write(((int)ch).ToString("X4",Format.Inv));w.Write('_');continue;}
                if(char.IsHighSurrogate(ch)) {
                    if(i+1<n && char.IsLowSurrogate(s[i+1])){w.Write(ch);w.Write(s[++i]);}
                    else w.Write('�');
                    continue;
                }
                if(char.IsLowSurrogate(ch)){w.Write('�');continue;}
                w.Write(ch);
            }
        }
        static bool OfficeEscape(string s,int i) {
            if(i+6>=s.Length || s[i+1]!='x' || s[i+6]!='_')return false;
            for(int k=i+2;k<i+6;k++)if(Uri.IsHexDigit(s[k])==false)return false;
            return true;
        }

        // One worksheet part, written row by row into its archive entry.
        sealed class Sheet : IDisposable {
            readonly StreamWriter w;
            string row;bool open;
            public Sheet(ZipArchive zip,string name) {
                w=new StreamWriter(zip.CreateEntry(name,CompressionLevel.Optimal).Open(),Utf8,1<<16);
            }
            public void Begin(string dimension,bool summary,int freeze,double[] widths) {
                w.Write(Decl+"<worksheet xmlns=\""+MainNs+"\" xmlns:r=\""+RelNs+"\"><dimension ref=\""+dimension+"\"/><sheetViews><sheetView");
                if(summary)w.Write(" tabSelected=\"1\" showGridLines=\"0\"");
                w.Write(" workbookViewId=\"0\">");
                if(freeze>0) {
                    string cell="A"+(freeze+1);
                    w.Write("<pane ySplit=\""+freeze+"\" topLeftCell=\""+cell+"\" activePane=\"bottomLeft\" state=\"frozen\"/>"+
                        "<selection pane=\"bottomLeft\" activeCell=\""+cell+"\" sqref=\""+cell+"\"/>");
                }
                w.Write("</sheetView></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/><cols>");
                for(int c=0;c<widths.Length;c++)
                    w.Write("<col min=\""+(c+1)+"\" max=\""+(c+1)+"\" width=\""+widths[c].ToString(Format.Inv)+"\" customWidth=\"1\"/>");
                w.Write("</cols><sheetData>");
            }
            public void Row(int r,double height) {
                if(open)w.Write("</row>");
                row=r.ToString(Format.Inv);open=true;
                w.Write("<row r=\"");w.Write(row);
                if(height>0){w.Write("\" ht=\"");w.Write(height.ToString(Format.Inv));w.Write("\" customHeight=\"1");}
                w.Write("\">");
            }
            void Start(int column,int style,string type) {
                w.Write("<c r=\"");w.Write(Column(column));w.Write(row);w.Write('"');
                if(style!=0){w.Write(" s=\"");w.Write(style.ToString(Format.Inv));w.Write('"');}
                if(type!=null){w.Write(" t=\"");w.Write(type);w.Write('"');}
                w.Write('>');
            }
            public void Num(int column,double v,int style) {
                if(double.IsNaN(v) || double.IsInfinity(v))return;
                Start(column,style,null);w.Write("<v>");w.Write(Number(v));w.Write("</v></c>");
            }
            public void Int(int column,long v,int style) {
                Start(column,style,null);w.Write("<v>");w.Write(v.ToString(Format.Inv));w.Write("</v></c>");
            }
            public void Text(int column,string s,int style) {
                if(String.IsNullOrEmpty(s))return;
                Start(column,style,"inlineStr");w.Write("<is><t xml:space=\"preserve\">");Escape(w,s);w.Write("</t></is></c>");
            }
            // A double, an int, a string, or null for a blank cell (as Table.Value gives them).
            public void Put(int column,object v,int style) {
                if(v==null)return;
                if(v is double){Num(column,(double)v,style);return;}
                if(v is int){Int(column,(int)v,style);return;}
                if(v is long){Int(column,(long)v,style);return;}
                var s=v as string;
                Text(column,s??Convert.ToString(v,Format.Inv),style);
            }
            // Closes the sheet: tail starts with </sheetData>, then the parts that follow it.
            public void End(string tail,string range,string drawing) {
                if(open)w.Write("</row>");
                open=false;
                w.Write(tail);
                w.Write("<pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/>");
                w.Write("<ignoredErrors><ignoredError sqref=\""+range+"\" numberStoredAsText=\"1\"/></ignoredErrors>");
                w.Write(drawing);
                w.Write("</worksheet>");
            }
            public void Dispose(){w.Dispose();}
        }
    }
}

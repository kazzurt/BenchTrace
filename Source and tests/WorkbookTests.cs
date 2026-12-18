using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;

namespace BenchTrace {
    // Writes sample workbooks and reads them back as a zip of XML parts: every part well-formed,
    // the package complete, sheet names, Data row counts and cell values equal to Table.
    static class WorkbookTests {
        const string Main="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string ChartNs="http://schemas.openxmlformats.org/drawingml/2006/chart";
        static void Require(bool value,string name){if(!value)throw new Exception("Failed: "+name);Console.WriteLine("PASS  "+name);}
        public const string Notes="Line one <b> & \"quoted\" 'single'\r\nLine two > end";

        public static void Run(string folder) {
            Directory.CreateDirectory(folder);
            var start=new DateTime(2026,12,18,9,30,0);

            var o=new Options();o.Show[(int)Field.Average]=true;
            Run travel=Fixture(o,true,true);
            travel.Info.Specimen="WB-TRAVEL-01";travel.Info.Operator="Bench operator";travel.Info.Notes=Notes;travel.Info.Started=start;
            travel.Note="Control character \u0007 and the literal text _x0041_ must survive.";
            Require(travel.Stats.Drop>0 && travel.Stats.Tension>0 && travel.Stats.Compression>0,"Travel fixture has a first drop, compression and tension");
            string a=Path.Combine(folder,"Travel and first drop.xlsx");
            Workbook.Write(a,travel);
            Check(a,travel,1000000);
            var summary=Cells(a,"Summary");
            Require(Str(summary,"A1")=="WB-TRAVEL-01","Title is the specimen ID");
            Require(Str(summary,"B"+Find(summary,"Notes"))==Notes.Replace("\r\n","\n"),"Notes with <, &, quotes and a line break survive");
            Require(Str(summary,"B"+Find(summary,"Run notes"))==travel.Note,"Control character and literal _x0041_ survive");
            Require(Str(summary,"B"+Find(summary,"Started"))=="2026-12-18 09:30:00","Started as text");
            int peak=Find(summary,"Peak compression");Point pc=travel.Force[travel.Stats.Compression];
            Require(Num(summary,"B"+peak)==pc.Y && Num(summary,"C"+peak)==pc.Mean && Num(summary,"F"+peak)==pc.T &&
                Num(summary,"G"+peak)==travel.Stats.Compression+1 && Num(summary,"D"+peak)==travel.At(pc.T).Mm-travel.Baseline,"Peak compression row equals the run");
            Require(Str(summary,"A"+(Find(summary,"Rule triggered")+1)).StartsWith("Compression is positive"),"Sign note under the results");
            Require(Charts(a)[0].Contains("'Plot data'!$A$3") && Charts(a)[1].Contains("'Plot data'!$C$3"),"Force vs time and force vs displacement");

            var force=new Options();
            Run only=Fixture(force,false,false);
            only.Info.Software="";
            string b=Path.Combine(folder,"Force only.xlsx");
            Workbook.Write(b,only);
            Check(b,only,1000000);
            summary=Cells(b,"Summary");
            Require(Str(summary,"A1")=="BenchTrace test" && !summary.ContainsKey("B"+Find(summary,"Started")),"No specimen: default title, blank start");
            Require(Str(summary,"B"+Find(summary,"Recorded with"))=="not stated in the source files" &&
                Str(summary,"B"+Find(summary,"Travel controller"))=="No travel readings" &&
                Str(summary,"B"+Find(summary,"Crosshead speed (mm/min)"))=="off","Force-only details");
            int tension=Find(summary,"Peak tension"),drop=Find(summary,"First drop candidate");
            Require(only.Stats.Tension<0 && only.Stats.Drop<0 && Str(summary,"B"+tension)=="not detected" && Str(summary,"B"+drop)=="not detected" &&
                !summary.ContainsKey("C"+drop) && !summary.ContainsKey("F"+drop),"Not detected rows");
            Require(Charts(b).Count==1,"Force-only run has one chart");

            var speed=new Options{Speed=120,Delay=.5};
            Run calc=Fixture(speed,false,true);
            calc.Info.Specimen="WB-SPEED-01";
            string c=Path.Combine(folder,"Calculated travel.xlsx");
            Workbook.Write(c,calc);
            Check(c,calc,1000000);
            Require(Charts(c)[1].Contains("'Plot data'!$D$3") && Charts(c)[1].Contains("Calculated travel (mm)"),"Force vs calculated travel");

            var all=new Options();for(int i=0;i<all.Show.Length;i++)all.Show[i]=true;
            Run split=Fixture(all,true,true);
            split.Info.Specimen="WB-SPLIT-01";split.Model="M5-50";split.GaugeSerial="3927403";split.PanelSerial="4194239";split.Setup="V2.2.3;N;CUR;FLTC3";
            string d=Path.Combine(folder,"Split data sheets.xlsx");
            Workbook.Write(d,split,500);
            Check(d,split,500);
            var data2=Cells(d,"Data 2");
            Require(data2["A1"].Type=="inlineStr" && Str(data2,"A1")==Options.Names[0],"Header repeated on Data 2");
            int gauge=Array.IndexOf(Options.Names,"Gauge serial");
            Require(data2[Letter(gauge)+"2"].Type=="inlineStr" && Str(data2,Letter(gauge)+"2")=="3927403","Serial number stored as text");

            // Replacing a workbook, refusing one that is open, and leaving no temporary files.
            long before=new FileInfo(b).Length;
            Workbook.Write(b,calc);
            Require(new FileInfo(b).Length!=before && Cells(b,"Summary")["A1"].Text=="WB-SPEED-01","Existing workbook replaced");
            before=new FileInfo(b).Length;
            string message="";
            using(new FileStream(b,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                try{Workbook.Write(b,travel);}catch(IOException ex){message=ex.Message;}
            }
            Require(message=="The workbook is open in another program." && new FileInfo(b).Length==before,"Open workbook refused and left unchanged");
            Workbook.Write(b,only);
            Require(Directory.GetFiles(folder,"*.tmp").Length==0,"No temporary files left");
        }

        // A force profile with an early peak, a drop and renewed loading. Travel starts 0.5 s
        // after the force, so the first readings have no measured displacement.
        static Run Fixture(Options o,bool travel,bool reload) {
            var r=new Run(o);
            long t0=new DateTime(2026,12,18,17,30,0,DateTimeKind.Utc).ToFileTimeUtc();
            if(travel)for(int j=20;j<=212;j++) {
                double tr=j*.025,x=50+(tr<=3.3?tr*1.9:6.27-(tr-3.3)*1.1);
                r.AddTravel(new Travel(tr,.008,t0+(long)(tr*1e7),Format.N(x,"F3")+" mm"));
            }
            for(int i=0;i<=1280;i++) {
                double t=i/256.0,y=t<.3?0:t<1.75?(t-.3)*8:t<1.87?11.6-(t-1.75)*34:
                    !reload?Math.Max(0,7.52-(t-1.87)*10):t<3.3?7.52+(t-1.87)*8.4:Math.Max(0,19.532-(t-3.3)*16);
                if(reload && t>4.6)y=-.5*Math.Sin((t-4.6)*7);
                y=Math.Round((y+.025*Math.Sin(i*.63))*20)/20;
                r.Add(new Point(t,y,t0+(long)(t*1e7),Format.F(y)+" N"));
            }
            return r;
        }

        // Package checks shared by every sample workbook.
        public static void Check(string path,Run r,int maxRows) {
            string name=Path.GetFileName(path);
            var parts=new Dictionary<string,XmlDocument>();
            using(var zip=ZipFile.OpenRead(path))
                foreach(var e in zip.Entries)using(var s=e.Open())parts[e.FullName]=Load(s);
            Require(parts.Count>0,name+": all "+parts.Count+" parts are well-formed XML");

            int sheets=(int)Math.Max(1,((long)r.Count+maxRows-1)/maxRows);
            var expected=new List<string>{"Summary","Plot data"};
            for(int k=0;k<sheets;k++)expected.Add(k==0?"Data":"Data "+(k+1));
            var ns=Names(parts["xl/workbook.xml"]);
            var names=new List<string>();
            foreach(XmlElement s in parts["xl/workbook.xml"].SelectNodes("//x:sheets/x:sheet",ns))names.Add(s.GetAttribute("name"));
            Require(String.Join("|",names)==String.Join("|",expected),name+": sheets "+String.Join(", ",names));

            var types=parts["[Content_Types].xml"];var tns=new XmlNamespaceManager(types.NameTable);
            tns.AddNamespace("t","http://schemas.openxmlformats.org/package/2006/content-types");
            bool typed=true,linked=true;
            foreach(string part in parts.Keys) {
                if(part=="[Content_Types].xml")continue;
                string ext=part.Substring(part.LastIndexOf('.')+1);
                if(types.SelectSingleNode("//t:Override[@PartName='/"+part+"']",tns)==null && types.SelectSingleNode("//t:Default[@Extension='"+ext+"']",tns)==null)typed=false;
                if(!part.EndsWith(".rels"))continue;
                string source=part.Replace("_rels/","").Replace(".rels","");
                string baseDir=source.Contains("/")?source.Substring(0,source.LastIndexOf('/')+1):"";
                foreach(XmlElement rel in parts[part].DocumentElement.ChildNodes) {
                    if(rel.GetAttribute("TargetMode")=="External")continue;
                    string target=Resolve(baseDir,rel.GetAttribute("Target"));
                    if(!parts.ContainsKey(target)){linked=false;Console.WriteLine("Missing "+target+" from "+part);}
                }
            }
            foreach(string overridden in new[]{"/xl/workbook.xml","/xl/styles.xml","/docProps/core.xml"})
                if(!parts.ContainsKey(overridden.Substring(1)))typed=false;
            Require(typed && linked,name+": every part has a content type and every relationship target exists");

            var core=parts["docProps/core.xml"];var cns=new XmlNamespaceManager(core.NameTable);
            cns.AddNamespace("dc","http://purl.org/dc/elements/1.1/");
            var title=core.SelectSingleNode("//dc:title",cns);
            Require(core.SelectSingleNode("//dc:creator",cns).InnerText==App.Title &&
                (title==null?(r.Info.Specimen??"").Trim()=="":title.InnerText==r.Info.Specimen.Trim()),name+": creator and title properties");

            // Data rows: counts per sheet and selected rows cell by cell against Table.
            var table=new Table(r);
            var wanted=new SortedSet<int>{0,r.Count/2,r.Count-1,Math.Min(maxRows,r.Count)-1,Math.Min(maxRows,r.Count-1)};
            if(r.Stats.Drop>=0)wanted.Add(r.Stats.Drop);
            var expect=new Dictionary<int,object[]>();
            while(table.Next())if(wanted.Contains(table.Index)) {
                var row=new object[table.Columns.Count];
                for(int k=0;k<row.Length;k++)row[k]=table.Value(k);
                expect[table.Index]=row;
            }
            var sheetCells=new List<Dictionary<string,Cell>>();
            int total=0;bool counts=true,headers=true;
            for(int k=0;k<sheets;k++) {
                var doc=parts["xl/worksheets/sheet"+(k+3)+".xml"];
                int rows=doc.SelectNodes("//x:sheetData/x:row",Names(doc)).Count-1;
                total+=rows;
                if(rows!=Math.Min(maxRows,r.Count-k*maxRows))counts=false;
                var cells=Cells(doc);sheetCells.Add(cells);
                for(int col=0;col<table.Columns.Count;col++)if(Str(cells,Letter(col)+"1")!=table.Title(col))headers=false;
            }
            Require(counts && total==r.Count && headers,name+": "+total+" data rows in "+sheets+" sheet(s), headers as Table.Title");
            int compared=0;
            foreach(var pair in expect) {
                var cells=sheetCells[pair.Key/maxRows];int row=pair.Key%maxRows+2;
                for(int col=0;col<pair.Value.Length;col++) {
                    object v=pair.Value[col];string at=Letter(col)+row;
                    Cell cell;bool has=cells.TryGetValue(at,out cell);
                    bool ok=v==null?!has:v is string?has && cell.Type=="inlineStr" && cell.Text==(string)v:
                        has && cell.Type=="" && double.Parse(cell.Text,Format.Inv)==Convert.ToDouble(v,Format.Inv);
                    if(!ok)throw new Exception("Failed: "+name+" cell "+at+" of row "+(pair.Key+1)+" is "+(has?cell.Type+" "+cell.Text:"blank")+", Table gives "+v);
                    compared++;
                }
            }
            Require(compared>0,name+": "+compared+" cells in "+expect.Count+" rows equal Table exactly");

            var plot=new PlotData().Get(r,r.Opt,new View{Mode=1,All=true},2500);
            var plotCells=Cells(parts["xl/worksheets/sheet2.xml"]);
            int last=plot.Line.Count+2;
            Require(plotCells.ContainsKey("A"+last) && !plotCells.ContainsKey("A"+(last+1)) && Num(plotCells,"B"+last)==plot.Line[plot.Line.Count-1].Y,
                name+": Plot data holds the "+plot.Line.Count+" chart vertices");
            bool ranges=true;int charts=0;
            foreach(var part in parts) {
                if(!part.Key.StartsWith("xl/charts/"))continue;
                charts++;
                var cn=new XmlNamespaceManager(part.Value.NameTable);cn.AddNamespace("c",ChartNs);
                var f=part.Value.SelectSingleNode("//c:ser[1]/c:yVal//c:f",cn);
                if(f==null || f.InnerText!="'Plot data'!$B$3:$B$"+last)ranges=false;
            }
            Require(ranges && charts>=1,name+": "+charts+" chart(s) read 'Plot data'!$B$3:$B$"+last);
        }

        struct Cell {public string Type,Text;}
        static XmlDocument Load(Stream s) {
            var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null};
            var doc=new XmlDocument();
            using(var reader=XmlReader.Create(s,settings))doc.Load(reader);
            return doc;
        }
        static XmlNamespaceManager Names(XmlDocument doc) {
            var ns=new XmlNamespaceManager(doc.NameTable);ns.AddNamespace("x",Main);return ns;
        }
        static string Resolve(string baseDir,string target) {
            if(target.StartsWith("/"))return target.Substring(1);
            var stack=new List<string>(baseDir.Split(new[]{'/'},StringSplitOptions.RemoveEmptyEntries));
            foreach(string piece in target.Split('/')) {
                if(piece=="..")stack.RemoveAt(stack.Count-1);
                else if(piece!=".")stack.Add(piece);
            }
            return String.Join("/",stack);
        }
        static Dictionary<string,Cell> Cells(string path,string sheet) {
            using(var zip=ZipFile.OpenRead(path)) {
                XmlDocument book,rels;
                using(var s=zip.GetEntry("xl/workbook.xml").Open())book=Load(s);
                using(var s=zip.GetEntry("xl/_rels/workbook.xml.rels").Open())rels=Load(s);
                var ns=Names(book);ns.AddNamespace("r","http://schemas.openxmlformats.org/officeDocument/2006/relationships");
                var node=(XmlElement)book.SelectSingleNode("//x:sheet[@name='"+sheet+"']",ns);
                string id=node.GetAttribute("id","http://schemas.openxmlformats.org/officeDocument/2006/relationships");
                foreach(XmlElement rel in rels.DocumentElement.ChildNodes)
                    if(rel.GetAttribute("Id")==id)using(var s=zip.GetEntry("xl/"+rel.GetAttribute("Target")).Open())return Cells(Load(s));
            }
            throw new Exception("Failed: no sheet "+sheet+" in "+path);
        }
        static Dictionary<string,Cell> Cells(XmlDocument doc) {
            var ns=Names(doc);var cells=new Dictionary<string,Cell>();
            foreach(XmlElement c in doc.SelectNodes("//x:sheetData/x:row/x:c",ns)) {
                var cell=new Cell{Type=c.GetAttribute("t")};
                if(cell.Type=="inlineStr") {
                    string text="";
                    foreach(XmlNode t in c.SelectNodes("x:is//x:t",ns))text+=t.InnerText;
                    cell.Text=Decode(text);
                } else {
                    var v=c.SelectSingleNode("x:v",ns);cell.Text=v==null?"":v.InnerText;
                }
                cells[c.GetAttribute("r")]=cell;
            }
            return cells;
        }
        // Office string escapes: _xHHHH_ is one character.
        static string Decode(string s) {
            return Regex.Replace(s,"_x([0-9A-Fa-f]{4})_",m=>((char)int.Parse(m.Groups[1].Value,NumberStyles.HexNumber,Format.Inv)).ToString());
        }
        static List<string> Charts(string path) {
            var list=new List<string>();
            using(var zip=ZipFile.OpenRead(path))
                for(int k=1;;k++) {
                    var e=zip.GetEntry("xl/charts/chart"+k+".xml");
                    if(e==null)break;
                    using(var s=new StreamReader(e.Open()))list.Add(s.ReadToEnd());
                }
            return list;
        }
        static string Str(Dictionary<string,Cell> cells,string at) {Cell c;return cells.TryGetValue(at,out c)?c.Text:null;}
        static double Num(Dictionary<string,Cell> cells,string at) {
            Cell c;
            if(!cells.TryGetValue(at,out c) || c.Type!="")return double.NaN;
            return double.Parse(c.Text,Format.Inv);
        }
        static int Find(Dictionary<string,Cell> cells,string label) {
            foreach(var pair in cells)if(pair.Key.StartsWith("A") && char.IsDigit(pair.Key[1]) && pair.Value.Text==label)return int.Parse(pair.Key.Substring(1));
            throw new Exception("Failed: no row labelled "+label);
        }
        static string Letter(int index) {
            string s="";
            for(index++;index>0;index=(index-1)/26)s=(char)('A'+(index-1)%26)+s;
            return s;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace BenchTrace {
    internal enum ActionId { None, Start, Fx, Ft, Xt, Source, All, Hold, Gauge, Panel, Setup, SaveNotes, NoticeA, NoticeB, NoticeClose, Folder }

    // Everything the window shows that is not measurement data.
    sealed class Frame {
        public Snapshot Data;
        public View View;
        public RunInfo Shown;                 // identity of the run on screen, or null when there is none
        public string Specimen="",Operator="";// what the band shows while the fields are locked
        public string Status="",Folder="",SetupLine="",RunLine="";
        public string NoticeText="",NoticeA="",NoticeB="";
        public bool Editable=true,NotesDirty,CanSaveNotes;
    }

    // Paints the window below the menu bar: the band, the plot and its tools, the side
    // panel and the status bar. Text entry uses native edit controls that the window
    // places on the boxes published here.
    internal sealed class Dashboard {
        public const float BandH=60,StatusH=26,PanelW=348,ToolH=44,NoticeH=36,MinW=1040,MinH=640;
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        readonly Dictionary<ActionId,RectangleF> targets=new Dictionary<ActionId,RectangleF>();
        readonly Dictionary<ActionId,string> tips=new Dictionary<ActionId,string>();
        public RectangleF Plot,SpecimenBox,OperatorBox,NotesBox,WindowBox;
        public PointF Pointer=new PointF(-1,-1);
        public ActionId Focused=ActionId.None,Pressed=ActionId.None;
        public bool Dragging;
        Canvas c;Frame fr;Snapshot f;View v;
        float w,h;

        public ActionId Hit(PointF p) {
            foreach(var item in targets)if(item.Value.Contains(p))return item.Key;
            return ActionId.None;
        }
        public bool Available(ActionId id){return targets.ContainsKey(id);}
        public string Tip(ActionId id){string s;return tips.TryGetValue(id,out s)?s:"";}
        public RectangleF Box(ActionId id){RectangleF r;return targets.TryGetValue(id,out r)?r:RectangleF.Empty;}
        bool Target(ActionId id,float x,float y,float width,float height,string tip="") {
            var rect=new RectangleF(x,y,width,height);
            targets[id]=rect;if(tip!="")tips[id]=tip;
            return rect.Contains(Pointer)&&!Dragging;
        }
        void Ring(ActionId id) {
            if(Focused!=id || !targets.ContainsKey(id))return;
            var r=targets[id];
            c.Frame(Theme.Ink,r.X-3,r.Y-3,r.Width+6,r.Height+6,6,2);
        }
        // A standard button on a light surface.
        void Button(ActionId id,string label,string icon,float x,float y,float width,float height,bool enabled,bool on,string tip) {
            bool hot=enabled&&Target(id,x,y,width,height,tip),down=hot&&Pressed==id;
            Color fill=on?Theme.Select:down?Theme.PanelDeep:hot?Theme.Panel:Theme.Surface;
            Color ink=enabled?Theme.Ink:Theme.Ink3;
            c.Fill(fill,x,y,width,height,4);
            c.Frame(on?Theme.Band:enabled?Theme.HairStrong:Theme.Hair,x,y,width,height,4);
            float tw=c.Width(label,13,on?1:0),iw=icon==""?0:20,start=x+(width-tw-iw)/2;
            if(icon!="")c.Icon(icon,start+7,y+height/2,13,ink);
            c.Text(label,start+iw,y+height/2,tw+4,13,ink,on?1:0);
            Ring(id);
        }

        void Band(float y) {
            c.Fill(Theme.Band,0,y,w,BandH);
            string word;Color plate,ink=Theme.OnBand;string icon="";bool clock=false;
            if(f.Busy){word="SAVING";plate=Theme.Yellow;ink=Theme.Ink;}
            else if(f.Starting){word="STARTING";plate=Theme.Yellow;ink=Theme.Ink;}
            else if(f.Active){word="RECORDING";plate=Theme.Red;clock=true;}
            else if(f.GaugeOk){word="READY";plate=Theme.Green;icon="check";}
            else if(f.Count>0){word="REVIEW";plate=Theme.Select;ink=Theme.BandDeep;}
            else {word="NO GAUGE";plate=Theme.Slate;icon="alert";}
            const float pw=196;
            c.Fill(plate,0,y,pw,BandH);
            if(clock) {
                c.Disc(ink,25,y+19,5);
                c.Text(word,38,y+19.5f,pw-44,13,ink,1);
                c.Number(Format.Clock(f.Duration),19,y+42,25,ink,1,0,false,true);
            } else {
                float tx=20;
                if(icon!=""){c.Icon(icon,29,y+BandH/2,18,ink);tx=48;}
                c.Text(word,tx,y+BandH/2+1,pw-tx-8,18,ink,1);
            }
            float sw=w<1120?210:260,x=pw+20;
            // After a run the field holds the ID for the next one, and says so.
            Field(fr.Editable&&fr.Shown!=null?"Next specimen":"Specimen",fr.Specimen,"No specimen ID",x,y,sw,out SpecimenBox);x+=sw+14;
            Field("Operator",fr.Operator,"",x,y,150,out OperatorBox);

            const float bw=150;float bx=w-16-bw,dx=bx-200;
            Device(ActionId.Gauge,dx,y+10,186,"Gauge",f.Gauge,f.GaugeOk);
            Device(ActionId.Panel,dx,y+31,186,"Travel",f.Panel,f.PanelOk);
            bool enabled=!f.Busy&&!f.Starting&&(f.GaugeOk||f.Active);
            string label=f.Busy?"Saving":f.Starting?"Starting":f.Active?"Stop":"Start run";
            bool hot=enabled&&Target(ActionId.Start,bx,y+12,bw,36,f.Active?"Stop and save the run (F5)":"Start recording (F5)");
            Color fill=!enabled?Theme.Hex(0x2D6F9E):hot&&Pressed==ActionId.Start?Theme.Hex(0xD2DFEA):hot?Theme.Hex(0xE8EFF5):Theme.Surface;
            c.Fill(fill,bx,y+12,bw,36,4);
            Color fg=enabled?Theme.Ink:Theme.OnBandDim;
            float tw=c.Width(label,15,1),iw=f.Busy||f.Starting?0:22,start=bx+(bw-tw-iw)/2;
            if(iw>0)c.Icon(f.Active?"stop":"play",start+7,y+30,14,!enabled?Theme.OnBandDim:f.Active?Theme.Red:Theme.Green);
            c.Text(label,start+iw,y+30.5f,tw+4,15,fg,1);
            if(Focused==ActionId.Start&&targets.ContainsKey(ActionId.Start))c.Frame(Theme.OnBand,bx-3,y+9,bw+6,42,6,2);
        }
        void Field(string label,string locked,string empty,float x,float y,float width,out RectangleF box) {
            c.Text(label,x,y+13,width,11,Theme.OnBandDim);
            box=new RectangleF(x,y+23,width,28);
            if(fr.Editable){c.Fill(Theme.Surface,box.X,box.Y,box.Width,box.Height,3);return;}
            c.Fill(Theme.BandDeep,box.X,box.Y,box.Width,box.Height,3);
            if(locked!="")c.Text(locked,x+9,box.Y+14.5f,width-16,15,Theme.OnBand,1);
            else if(empty!="")c.Text(empty,x+9,box.Y+14.5f,width-16,14,Theme.OnBandDim);
        }
        void Device(ActionId id,float x,float y,float width,string name,string value,bool ok) {
            bool hot=Target(id,x,y,width,20,name+" connection details");
            if(hot)c.Fill(Theme.BandDeep,x-6,y,width+6,20,3);
            bool offline=value=="Offline"||value=="Checking";
            if(ok)c.Icon("check",x+6,y+10,12,Theme.OnBand);
            else if(offline)c.Line(Theme.OnBandDim,x+2,y+10,x+10,y+10,1.6f);
            else c.Icon("alert",x+6,y+10,12,Theme.Yellow);
            c.Text(name,x+20,y+10.5f,46,12,Theme.OnBandDim);
            c.Text(ok?value:offline?"Not connected":value,x+66,y+10.5f,width-68,13,ok?Theme.OnBand:Theme.OnBandDim,ok?1:0);
            if(Focused==id)c.Frame(Theme.OnBand,x-8,y-1,width+10,22,4,1.5f);
        }
        void Notice(float y) {
            c.Fill(Theme.NoticeBg,0,y,w,NoticeH);
            c.Hair(Theme.Hex(0xE2C766),0,y+NoticeH-1,w,y+NoticeH-1);
            c.Icon("alert",28,y+NoticeH/2,15,Theme.NoticeInk);
            float right=w-16;
            bool hot=Target(ActionId.NoticeClose,right-26,y+5,26,26,"Dismiss");
            if(hot)c.Fill(Theme.Hex(0xF2DFA0),right-26,y+5,26,26,4);
            c.Icon("close",right-13,y+NoticeH/2,12,Theme.NoticeInk);Ring(ActionId.NoticeClose);
            right-=38;
            Action<ActionId,string> act=delegate(ActionId id,string label) {
                if(label=="")return;
                float bw=c.Width(label,13,1)+26;right-=bw;
                bool over=Target(id,right,y+5,bw,26);
                c.Fill(over?Theme.Hex(0xF2DFA0):Theme.NoticeBg,right,y+5,bw,26,4);
                c.Frame(Theme.NoticeInk,right,y+5,bw,26,4);
                c.Text(label,right,y+NoticeH/2+.5f,bw,13,Theme.NoticeInk,1,1);Ring(id);
                right-=8;
            };
            act(ActionId.NoticeB,fr.NoticeB);act(ActionId.NoticeA,fr.NoticeA);
            c.Text(fr.NoticeText,46,y+NoticeH/2+.5f,right-56,13,Theme.NoticeInk);
        }
        void Tools(float y,float width) {
            c.Hair(Theme.Hair,0,y+ToolH-1,width,y+ToolH-1);
            string[] names={"Force vs travel","Force vs time","Travel vs time"};
            float x=10;
            for(int i=0;i<3;i++) {
                var id=(ActionId)((int)ActionId.Fx+i);bool on=i==v.Mode;
                float tw=c.Width(names[i],13,1)+24;
                bool hot=Target(id,x,y+6,tw,ToolH-7,"Show "+names[i].ToLowerInvariant()+" (F"+(i+2)+")");
                c.Text(names[i],x,y+ToolH/2,tw,13,on||hot?Theme.Ink:Theme.Ink2,on?1:0,1);
                if(on)c.Fill(Theme.Band,x+8,y+ToolH-3,tw-16,3);
                Ring(id);x+=tw;
            }
            if(v.Mode!=1) {
                string label=v.Speed?"Travel from speed":"Measured travel";
                float tw=c.Width(label,13)+40;x+=10;
                bool hot=Target(ActionId.Source,x,y+8,tw,28,"Choose where travel comes from");
                c.Fill(hot?Theme.Panel:Theme.Surface,x,y+8,tw,28,4);c.Frame(Theme.HairStrong,x,y+8,tw,28,4);
                c.Text(label,x+11,y+22.5f,tw-30,13,Theme.Ink);c.Icon("chevron",x+tw-15,y+22.5f,12,Theme.Ink2);
                Ring(ActionId.Source);x+=tw;
            }
            float right=width-14;
            bool any=f.Count>0;
            right-=96;Button(ActionId.Hold,v.Held?"Resume":"Hold",v.Held?"play":"pause",right,y+8,96,28,any,v.Held,
                v.Held?"Follow the run again (Space)":"Freeze the view. Recording continues (Space)");
            right-=12;
            float mw=c.Width("min",13);right-=mw;c.Text("min",right,y+22.5f,mw+2,13,Theme.Ink2);
            right-=62;WindowBox=new RectangleF(right,y+8,56,28);
            bool window=!v.All&&!v.Held;
            c.Fill(Theme.Surface,WindowBox.X,WindowBox.Y,WindowBox.Width,WindowBox.Height,4);
            c.Frame(window?Theme.Band:Theme.HairStrong,WindowBox.X,WindowBox.Y,WindowBox.Width,WindowBox.Height,4,window?1.5f:1);
            float lw=c.Width("Last",13);right-=lw+8;c.Text("Last",right,y+22.5f,lw+2,13,Theme.Ink2);
            right-=12+92;Button(ActionId.All,"Whole run","",right,y+8,92,28,true,v.All&&!v.Held,"Show the whole run (Home)");
        }
        // Which run the plot shows and the span of it in view, set above the plot.
        string Caption() {
            if(f.Count==0)return "";
            double end=Math.Min(f.Right,v.Held?Math.Max(v.End,f.Duration):f.Duration);
            string span=Format.F(f.Left,2)+" to "+Format.F(Math.Max(end,f.Left),2)+" s"+(v.All&&!v.Held?"":" of "+Format.F(f.Duration,2)+" s");
            string id=fr.Shown==null?"":fr.Shown.Specimen.Trim();
            return (id==""?"":id+"     ")+span;
        }
        void Row(string name,string value,string unit,float x,float y,float width) {
            c.Text(name,x,y,width*.6f,13,Theme.Ink2);
            float right=x+width;
            if(unit!=""&&value!="—"){float uw=c.Width(unit,12);c.Text(unit,right-uw,y+.5f,uw+2,12,Theme.Ink2);right-=uw+5;}
            if(value=="—")c.Text(value,right-20,y,20,13,Theme.Ink3,0,2);
            else c.Number(value,right,y,14,Theme.Ink);
        }
        void Result(int n,string name,Vertex? at,float x,float y,float width,string tip) {
            c.Hair(Theme.Hair,x,y-14,x+width,y-14);
            // A filled number means the mark is on the plot now. An outline means the result
            // exists but its mark is outside the view.
            bool marked=at.HasValue&&(Chart.Marked&(1<<(n-1)))!=0;
            Color ring=at.HasValue?Theme.Mark:Theme.Hex(0xAEB8C1);
            c.Disc(ring,x+9,y,Chart.MarkRadius);
            if(!marked)c.Disc(Theme.Panel,x+9,y,Chart.MarkRadius-1.5f);
            c.Number(n.ToString(),x+9,y+.5f,12,marked?Color.White:at.HasValue?Theme.Mark:Theme.Ink2,1,1);
            c.Text(name,x+26,y,136,13,Theme.Ink);
            float c1=x+width-112,c2=x+width-52,c3=x+width;
            if(!at.HasValue) {
                c.Text(f.Count>0?"not found":"—",c3-70,y,70,12,Theme.Ink3,0,2);
                return;
            }
            Vertex a=at.Value;double d=v.Speed?a.Calc:a.Relative;
            // The newest reading has no later travel reply to interpolate to yet. Show the latest travel for it.
            if(double.IsNaN(d)&&!v.Speed&&f.Active&&a.T>=f.Duration-Run.MaxGap)d=f.Delta;
            c.Number(Format.F(a.Y,f.Digits),c1,y,14,Theme.Ink,1);
            if(double.IsNaN(d))c.Text("—",c2-20,y,20,13,Theme.Ink3,0,2);else c.Number(Format.F(d,3),c2,y,13,Theme.Ink);
            c.Number(Format.F(a.T,3),c3,y,13,Theme.Ink);
        }
        void Side(float x,float y,float height) {
            c.Fill(Theme.Panel,x,y,PanelW,height);
            c.Hair(Theme.Hair,x,y,x,y+height);
            float l=x+18,iw=PanelW-36,cy=y+22;
            bool running=f.Active&&!f.Starting;
            double force=running&&f.Count>0?f.Last:f.GaugeNow;
            c.Text("Force",l,cy,100,13,Theme.Ink2);
            cy+=40;
            // Set to the right, over the column of values below it, with the unit fixed in place.
            c.Text("N",l+iw-22,cy+8,22,22,Theme.Ink2,0,2);
            if(double.IsNaN(force))c.Text("—",l+iw-96,cy,64,40,Theme.Ink3,0,2);
            else c.Number(Format.F(force,running&&f.Count>0?f.Digits:f.LiveDigits),l+iw-30,cy,52,Theme.Ink,1);
            cy+=40;
            bool calc=v.Speed;
            double travel=running?(calc?(f.Count>0?f.Opt.Estimate(f.Duration):double.NaN):f.Delta):double.NaN;
            double position=running&&f.Count>0?f.Absolute:f.PanelNow;
            Row(calc?"Calculated travel":"Displacement",double.IsNaN(travel)?"—":Format.F(travel,3),"mm",l,cy,iw);cy+=22;
            Row("Position",double.IsNaN(position)?"—":Format.F(position,3),"mm",l,cy,iw);cy+=22;
            Row("Readings",running&&f.Count>0?f.Count.ToString("N0",Inv)+(f.Rate>0?"  at "+Format.F(f.Rate,0)+" Hz":""):"—","",l,cy,iw);
            cy+=30;

            c.Text("Results",l,cy,120,13,Theme.Ink,1);
            float c1=l+iw-112,c2=l+iw-52,c3=l+iw;
            c.Text("N",c1-30,cy,30,12,Theme.Ink2,0,2);c.Text("mm",c2-30,cy,30,12,Theme.Ink2,0,2);c.Text("s",c3-30,cy,30,12,Theme.Ink2,0,2);
            cy+=28;Result(1,"Peak compression",f.Compression,l,cy,iw,"");
            cy+=28;Result(2,"Peak tension",f.Tension,l,cy,iw,"");
            cy+=28;Result(3,"First drop candidate",f.Drop,l,cy,iw,"");
            c.Hair(Theme.Hair,l,cy+14,l+iw,cy+14);
            cy+=30;
            string warning=(f.Low?"Gauge battery at minimum when the run started. ":"")+(f.Gaps>0?f.Gaps+(f.Gaps==1?" gap":" gaps")+" over "+f.GapMs+" ms in the force readings.":"");
            if(warning!=""){c.Icon("alert",l+7,cy,13,Theme.NoticeInk);c.Text(warning.Trim(),l+20,cy+.5f,iw-20,12,Theme.NoticeInk);cy+=24;}

            float bottom=y+height;
            // Setup, pinned to the bottom of the panel.
            float sy=bottom-90;
            c.Hair(Theme.Hair,l,sy,l+iw,sy);
            c.Text("Setup",l,sy+19,80,13,Theme.Ink,1);
            Button(ActionId.Setup,"Test setup","",l+iw-104,sy+8,104,26,!f.Active&&!f.Busy,false,"Travel calculation and the first-drop rule (F6)");
            c.Block(fr.SetupLine,l,sy+38,iw,12,Theme.Ink2,48);

            // The run on screen and its notes take the space between.
            c.Hair(Theme.Hair,l,cy-6,l+iw,cy-6);
            cy+=12;
            if(fr.Shown==null) {
                c.Text("No run on screen",l,cy,iw,14,Theme.Ink2);cy+=22;
            } else {
                c.Text(fr.Shown.Specimen.Trim()==""?"Unnamed test":fr.Shown.Specimen.Trim(),l,cy,iw,15,Theme.Ink,1);cy+=20;
                if(fr.RunLine!=""){c.Text(fr.RunLine,l,cy,iw,12,Theme.Ink2);cy+=22;}
            }
            bool save=fr.NotesDirty&&fr.CanSaveNotes;
            string about=fr.Shown==null?"Notes for the next run":"Notes for "+(fr.Shown.Specimen.Trim()==""?"this run":fr.Shown.Specimen.Trim());
            c.Text(about,l,cy+2,iw-(save?116:0),13,Theme.Ink2);
            if(save)Button(ActionId.SaveNotes,"Save changes","",l+iw-108,cy-10,108,24,true,false,"Write the notes and the analysis on screen into this run's files");
            cy+=16;
            float nh=Math.Max(0,sy-14-cy);
            NotesBox=new RectangleF(l,cy,iw,nh);
            if(nh>=24){c.Fill(Theme.Surface,l,cy,iw,nh,3);c.Frame(Theme.HairStrong,l,cy,iw,nh,3);}
        }
        void StatusBar(float y) {
            c.Fill(Theme.StatusBg,0,y,w,StatusH);
            c.Hair(Theme.Hair,0,y,w,y);
            string folder=fr.Folder;float limit=w*.42f;
            while(folder.Length>12&&c.Width(folder,12)>limit) {
                int cut=folder.IndexOf('\\',folder.StartsWith("…")?2:1);
                if(cut<0)break;
                folder="…"+folder.Substring(cut);
            }
            float fw=Math.Min(c.Width(folder,12),limit);
            float fx=w-14-fw;
            if(folder!="") {
                bool hot=Target(ActionId.Folder,fx-24,y+2,fw+30,StatusH-4,"Open the data folder");
                if(hot)c.Fill(Theme.Hex(0xD0D9E0),fx-24,y+2,fw+32,StatusH-4,3);
                c.Icon("folder",fx-12,y+StatusH/2,12,Theme.StatusInk);
                c.Text(folder,fx,y+StatusH/2+.5f,fw+4,12,Theme.StatusInk);
                Ring(ActionId.Folder);
            }
            c.Text(fr.Status,14,y+StatusH/2+.5f,fx-52,12,Theme.StatusInk);
        }
        // top is the first design pixel below the menu bar.
        public void Paint(Canvas canvas,float top,float width,float height,Frame frame) {
            c=canvas;fr=frame;f=frame.Data;v=frame.View;w=width;h=height;
            targets.Clear();tips.Clear();
            c.Fill(Theme.Surface,0,top,w,h-top);
            Band(top);
            float y=top+BandH;
            if(fr.NoticeText!=""){Notice(y);y+=NoticeH;}
            float bodyH=h-StatusH-y,plotW=w-PanelW;
            Tools(y,plotW);
            string title=f.Active?"Waiting for readings":f.GaugeOk?"Ready to record":"Connect the gauge, or open a saved run";
            string hint=f.Active?"The trace appears with the first reading.":f.GaugeOk?"Enter a specimen ID and select Start run.":"Open run is in the File menu (Ctrl+O).";
            if(f.Count>0) {
                bool travel=v.Mode!=1;
                title=travel&&v.Speed&&f.Opt.Speed==0?"No crosshead speed entered":travel&&!v.Speed?"No measured travel in this view":"No readings in this view";
                hint=travel&&v.Speed&&f.Opt.Speed==0?"Enter the speed in Test setup.":travel?"Switch to Force vs time, or use travel from speed.":"Select Whole run to see everything.";
            }
            Plot=Chart.Draw(c,new RectangleF(6,y+ToolH+6,plotW-12,bodyH-ToolH-10),f,v,f.Active&&!v.Held,!Dragging,Pointer,title,hint,Caption());
            Side(plotW,y,bodyH);
            StatusBar(h-StatusH);
        }
    }
}

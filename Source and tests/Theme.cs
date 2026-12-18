using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace BenchTrace {
    // The visual system is recorded in DESIGN.md at the project root. In short: DIN lettering,
    // a traffic-blue band for the shell, and the RAL traffic colours as the state code. A state
    // colour means a state and is used for nothing else. Purple belongs to analysis marks only.
    static class Theme {
        public static Color Hex(int c){return Color.FromArgb(255,(c>>16)&255,(c>>8)&255,c&255);}
        public static readonly Color
            Band=Hex(0x00538A), BandDeep=Hex(0x003F6B), OnBand=Hex(0xFFFFFF), OnBandDim=Hex(0xC4DCEE),
            Ink=Hex(0x14181D), Ink2=Hex(0x58636E), Ink3=Hex(0x98A2AB),
            Surface=Hex(0xFFFFFF), Panel=Hex(0xEEF2F5), PanelDeep=Hex(0xE1E7EC),
            Hair=Hex(0xD3DAE0), HairStrong=Hex(0xB9C3CC), Grid=Hex(0xE7EBEF), Axis=Hex(0xA9B4BE),
            Red=Hex(0xC1121C), Green=Hex(0x008754), Yellow=Hex(0xF7B500), Slate=Hex(0x5B6670),
            Series=Hex(0x1F5FBF), Mean=Hex(0xE8590C), Mark=Hex(0x8E2A8B),
            Select=Hex(0xDCE9F4), NoticeBg=Hex(0xFFF3CC), NoticeInk=Hex(0x3D2F00), StatusBg=Hex(0xE1E7EC), StatusInk=Hex(0x39444E);
        public const string Face="Bahnschrift",FaceBold="Bahnschrift SemiBold",FaceNarrow="Bahnschrift SemiCondensed",
            Fallback="Segoe UI",FallbackBold="Segoe UI Semibold";
    }

    // Drawing in design pixels (96 to the inch). The caller has already scaled the Graphics.
    // Fonts and formats are kept per thread: the report is drawn on the recording thread
    // while the window paints, and GDI+ objects must not be shared between threads.
    sealed class Canvas {
        public readonly Graphics G;
        public readonly float Scale;
        public readonly bool Print;
        [ThreadStatic] static Dictionary<string,Font> fonts;
        [ThreadStatic] static Dictionary<string,float> widths;
        [ThreadStatic] static Dictionary<string,string> families;
        [ThreadStatic] static StringFormat line,measure;
        public Canvas(Graphics g,float scale,bool print=false) {
            G=g;Scale=scale<=0?1:scale;Print=print;
            if(fonts==null) {
                fonts=new Dictionary<string,Font>();widths=new Dictionary<string,float>();families=new Dictionary<string,string>();
                line=new StringFormat(StringFormat.GenericTypographic);
                line.FormatFlags|=StringFormatFlags.NoWrap|StringFormatFlags.NoClip;
                line.Trimming=StringTrimming.EllipsisCharacter;line.LineAlignment=StringAlignment.Center;
                measure=new StringFormat(StringFormat.GenericTypographic);
                measure.FormatFlags|=StringFormatFlags.MeasureTrailingSpaces|StringFormatFlags.NoWrap;
            }
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=print?TextRenderingHint.AntiAlias:TextRenderingHint.ClearTypeGridFit;
        }
        static string Family(int weight,bool narrow) {
            string want=narrow?Theme.FaceNarrow:weight>0?Theme.FaceBold:Theme.Face,found;
            if(families.TryGetValue(want,out found))return found;
            found=weight>0&&!narrow?Theme.FallbackBold:Theme.Fallback;
            try{using(var family=new FontFamily(want))found=want;}catch(ArgumentException){}
            families[want]=found;return found;
        }
        public Font Face(float px,int weight=0,bool narrow=false) {
            string key=(narrow?"n":weight>0?"b":"r")+((int)Math.Round(px*4)).ToString();
            Font font;
            if(!fonts.TryGetValue(key,out font)) {
                // World units: the size follows the drawing scale on a screen, a bitmap and a printer alike.
                font=new Font(Family(weight,narrow),px,FontStyle.Regular,GraphicsUnit.World);
                fonts.Add(key,font);
            }
            return font;
        }
        public float Width(string s,float px,int weight=0,bool narrow=false) {
            if(String.IsNullOrEmpty(s))return 0;
            return G.MeasureString(s,Face(px,weight,narrow),100000,measure).Width;
        }
        // One line of text centred vertically on cy. Align 0 left, 1 centre, 2 right.
        public void Text(string s,float x,float cy,float width,float px,Color ink,int weight=0,int align=0,bool narrow=false) {
            if(width<1||String.IsNullOrEmpty(s))return;
            line.Alignment=align==0?StringAlignment.Near:align==1?StringAlignment.Center:StringAlignment.Far;
            line.FormatFlags&=~StringFormatFlags.NoClip;
            using(var b=new SolidBrush(ink))G.DrawString(s,Face(px,weight,narrow),b,new RectangleF(x,cy-px,width,px*2),line);
            line.FormatFlags|=StringFormatFlags.NoClip;
        }
        // Wrapped text in a box, top aligned. Returns the height used.
        public float Block(string s,float x,float y,float width,float px,Color ink,float maxHeight=10000,int weight=0,bool draw=true) {
            if(String.IsNullOrEmpty(s)||width<1)return 0;
            using(var f=new StringFormat(StringFormat.GenericTypographic)) using(var b=new SolidBrush(ink)) {
                f.Trimming=StringTrimming.EllipsisWord;
                var size=G.MeasureString(s,Face(px,weight),new SizeF(width,maxHeight),f);
                if(draw)G.DrawString(s,Face(px,weight),b,new RectangleF(x,y,width,Math.Min(maxHeight,size.Height+1)),f);
                return Math.Min(maxHeight,size.Height);
            }
        }
        float Glyph(string ch,float px,int weight,bool narrow) {
            string key=ch+(narrow?"n":weight>0?"b":"r")+((int)Math.Round(px*4)).ToString();
            float w;
            if(!widths.TryGetValue(key,out w)){w=Width(ch,px,weight,narrow);widths[key]=w;}
            return w;
        }
        float Body(string s,float px,int weight,bool narrow,bool cells) {
            if(!cells)return Width(s,px,weight,narrow);
            float cell=Glyph("0",px,weight,narrow),w=0;
            foreach(char ch in s)w+=ch>='0'&&ch<='9'?cell:Glyph(ch.ToString(),px,weight,narrow);
            return w;
        }
        public float NumberWidth(string s,float px,int weight=0,bool narrow=false,bool cells=false) {
            if(String.IsNullOrEmpty(s))return 0;
            if(Print)return Width(s,px,weight,narrow);
            bool minus=s[0]=='-';
            return Body(minus?s.Substring(1):s,px,weight,narrow,cells)+(minus?Glyph("0",px,weight,narrow)*.62f+px*.07f:0);
        }
        // A number, aligned 0 from x, 1 centred on x, 2 ending at x. Returns the width drawn.
        // On screen the minus is drawn as a bar level with the middle of the figures: the SemiBold
        // face has no minus sign of its own and a borrowed one sits too high. cells gives every
        // digit the same width, for a running clock that must not shift from side to side.
        public float Number(string s,float x,float cy,float px,Color ink,int weight=0,int align=2,bool narrow=false,bool cells=false) {
            if(String.IsNullOrEmpty(s))return 0;
            line.Alignment=StringAlignment.Near;
            if(Print) {
                // On paper and in a PDF a number is one piece of text, so it can be searched and copied.
                float whole=Width(s,px,weight,narrow),from=align==2?x-whole:align==1?x-whole/2:x;
                using(var b=new SolidBrush(ink))G.DrawString(s,Face(px,weight,narrow),b,new RectangleF(from,cy-px,whole+px,px*2),line);
                return whole;
            }
            bool minus=s[0]=='-';string body=minus?s.Substring(1):s;
            float cell=Glyph("0",px,weight,narrow),bar=minus?cell*.62f:0,gap=minus?px*.07f:0;
            float total=Body(body,px,weight,narrow,cells)+bar+gap;
            float at=align==2?x-total:align==1?x-total/2:x;
            Font font=Face(px,weight,narrow);
            if(minus) {
                float t=Math.Max(1,(float)Math.Round(px*(weight>0?.105f:.08f)*Scale))/Scale;
                Fill(ink,at,cy+px*.04f-t/2,bar,t);
                at+=bar+gap;
            }
            using(var b=new SolidBrush(ink)) {
                if(!cells)G.DrawString(body,font,b,new RectangleF(at,cy-px,total+px,px*2),line);
                else foreach(char ch in body) {
                    string one=ch.ToString();bool digit=ch>='0'&&ch<='9';
                    float own=Glyph(one,px,weight,narrow),w=digit?cell:own;
                    G.DrawString(one,font,b,new RectangleF(at+(w-own)/2,cy-px,own+px,px*2),line);
                    at+=w;
                }
            }
            return total;
        }
        public float Snap(float v){return Print?v:(float)Math.Round(v*Scale)/Scale;}
        static GraphicsPath Round(float x,float y,float w,float h,float r) {
            var path=new GraphicsPath();
            float d=Math.Min(r*2,Math.Min(w,h));
            path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);
            path.CloseFigure();return path;
        }
        public void Fill(Color c,float x,float y,float w,float h,float r=0) {
            if(w<=0||h<=0)return;
            using(var b=new SolidBrush(c)) {
                if(r>0){using(var path=Round(x,y,w,h,r))G.FillPath(b,path);return;}
                float x0=Snap(x),y0=Snap(y),x1=Snap(x+w),y1=Snap(y+h);
                var mode=G.SmoothingMode;G.SmoothingMode=SmoothingMode.None;
                G.FillRectangle(b,x0,y0,Math.Max(x1-x0,1/Scale),Math.Max(y1-y0,1/Scale));
                G.SmoothingMode=mode;
            }
        }
        // A rounded outline that sits inside the given box.
        public void Frame(Color c,float x,float y,float w,float h,float r,float width=1) {
            if(w<=1||h<=1)return;
            float t=Print?width:Math.Max(1,(float)Math.Round(width*Scale))/Scale,o=t/2;
            using(var p=new Pen(c,t)) using(var path=Round(Snap(x)+o,Snap(y)+o,Snap(x+w)-Snap(x)-t,Snap(y+h)-Snap(y)-t,Math.Max(.5f,r-o)))G.DrawPath(p,path);
        }
        // A line one device pixel wide on the pixel grid. On paper, a fine line.
        public void Hair(Color c,float x1,float y1,float x2,float y2) {
            if(Print){Line(c,x1,y1,x2,y2,.6f);return;}
            float t=1/Scale;
            if(Math.Abs(y1-y2)<.01f)Fill(c,Math.Min(x1,x2),Snap(y1),Math.Abs(x2-x1),t);
            else Fill(c,Snap(x1),Math.Min(y1,y2),t,Math.Abs(y2-y1));
        }
        public void Line(Color c,float x1,float y1,float x2,float y2,float width=1) {
            using(var p=new Pen(c,width)){p.StartCap=p.EndCap=LineCap.Round;G.DrawLine(p,x1,y1,x2,y2);}
        }
        public void Disc(Color c,float x,float y,float radius) {
            using(var b=new SolidBrush(c))G.FillEllipse(b,x-radius,y-radius,radius*2,radius*2);
        }
        public void Polygon(Color c,params PointF[] points){using(var b=new SolidBrush(c))G.FillPolygon(b,points);}
        // Icons are drawn here in one weight. Size is the icon's box in design pixels.
        public void Icon(string kind,float cx,float cy,float size,Color c) {
            float u=size/16;
            if(kind=="play")Polygon(c,new PointF(cx-4.5f*u,cy-6.5f*u),new PointF(cx+6.5f*u,cy),new PointF(cx-4.5f*u,cy+6.5f*u));
            else if(kind=="stop")Fill(c,cx-5.5f*u,cy-5.5f*u,11*u,11*u,1.5f*u);
            else if(kind=="pause"){Fill(c,cx-5*u,cy-6*u,3.6f*u,12*u,.8f*u);Fill(c,cx+1.4f*u,cy-6*u,3.6f*u,12*u,.8f*u);}
            else using(var p=new Pen(c,1.6f*u)) {
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                if(kind=="chevron")G.DrawLines(p,new[]{new PointF(cx-4*u,cy-2*u),new PointF(cx,cy+2*u),new PointF(cx+4*u,cy-2*u)});
                else if(kind=="check")G.DrawLines(p,new[]{new PointF(cx-4.5f*u,cy+.5f*u),new PointF(cx-1.5f*u,cy+3.5f*u),new PointF(cx+4.5f*u,cy-3.5f*u)});
                else if(kind=="close"){G.DrawLine(p,cx-4*u,cy-4*u,cx+4*u,cy+4*u);G.DrawLine(p,cx+4*u,cy-4*u,cx-4*u,cy+4*u);}
                else if(kind=="alert") {
                    G.DrawPolygon(p,new[]{new PointF(cx,cy-6.5f*u),new PointF(cx+7*u,cy+5.5f*u),new PointF(cx-7*u,cy+5.5f*u)});
                    G.DrawLine(p,cx,cy-2*u,cx,cy+1.5f*u);Disc(c,cx,cy+3.6f*u,.9f*u);
                }
                else if(kind=="folder") {
                    G.DrawLines(p,new[]{new PointF(cx-6.5f*u,cy+5*u),new PointF(cx-6.5f*u,cy-5*u),new PointF(cx-2*u,cy-5*u),
                        new PointF(cx,cy-2.8f*u),new PointF(cx+6.5f*u,cy-2.8f*u),new PointF(cx+6.5f*u,cy+5*u),new PointF(cx-6.5f*u,cy+5*u)});
                }
            }
        }
    }
}

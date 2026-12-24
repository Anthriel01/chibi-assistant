using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Chibi
{
    // A round button in its own per-pixel alpha window. Windows passes clicks through fully
    // transparent pixels, so the disc is the hitbox and nothing exists between two of them.
    internal sealed class Orb : IDisposable
    {
        public readonly Sprite Window=new Sprite(false);
        readonly int size;
        readonly Action click;
        Bitmap face;
        public Bitmap Face { get { return face; } }
        string glyph,family;
        FontStyle style;
        Color ink,fill,edge;
        bool strong,dot,hot,held;

        public Orb(int size,string name,ContextMenuStrip menu,Action click)
        {
            this.size=size;this.click=click;
            Window.Text=Window.AccessibleName=name;
            Window.AccessibleRole=AccessibleRole.PushButton;
            Window.ContextMenuStrip=menu;
            Window.MouseEnter+=delegate { hot=true;Repaint(); };
            Window.MouseLeave+=delegate { hot=false;Repaint(); };
            Window.MouseDown+=(o,e)=> { if(e.Button==MouseButtons.Left && Inside(e.Location)) {held=true;Repaint();} };
            Window.MouseUp+=(o,e)=> {
                if(e.Button!=MouseButtons.Left || !held) return;
                held=false;Repaint();
                if(Inside(e.Location)) this.click();
            };
            Window.MouseCaptureChanged+=delegate { if(held && Control.MouseButtons==MouseButtons.None && !Window.Capture) { held=false;Repaint(); } };
        }

        bool Inside(Point p)
        {
            double x=p.X+.5-size/2.0,y=p.Y+.5-size/2.0;
            return x*x+y*y<=size*size/4.0;
        }

        public void Look(string glyph,string family,FontStyle style,Color ink,Color fill,Color edge,bool strong,bool dot)
        {
            if(face!=null && this.glyph==glyph && this.ink==ink && this.fill==fill && this.edge==edge && this.strong==strong && this.dot==dot) return;
            this.glyph=glyph;this.family=family;this.style=style;this.ink=ink;this.fill=fill;this.edge=edge;this.strong=strong;this.dot=dot;
            Repaint();
        }

        void Repaint()
        {
            if(glyph==null) return;
            var old=face;
            face=Draw();
            if(Window.Visible) Window.Place(face,Window.Left+size/2,Window.Top+size,192,false);
            if(old!=null) old.Dispose();
        }

        Bitmap Draw()
        {
            var b=new Bitmap(size,size,PixelFormat.Format32bppPArgb);
            float line=strong ? size/19f : size/34f, half=line/2+.5f;
            Color body=held ? ControlPaint.Dark(fill,.02f) : hot ? ControlPaint.Light(fill,.18f) : fill;
            using(var g=Graphics.FromImage(b))
            using(var path=new GraphicsPath())
            using(var paint=new SolidBrush(body))
            using(var rim=new Pen(hot && !strong ? Style.Quiet : edge,line))
            using(var pen=new SolidBrush(ink))
            using(var font=new FontFamily(family))
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.FillEllipse(paint,half,half,size-2*half,size-2*half);
                g.DrawEllipse(rim,half,half,size-2*half,size-2*half);
                // Outlines are centered by their real bounds because font metrics sit off center.
                path.AddString(glyph,font,(int)style,size*(family=="Georgia" ? .6f : .43f),PointF.Empty,StringFormat.GenericTypographic);
                var box=path.GetBounds();
                float scale=held ? .92f : 1;
                using(var move=new Matrix(scale,0,0,scale,size/2f-scale*(box.X+box.Width/2),size/2f-scale*(box.Y+box.Height/2)))
                    path.Transform(move);
                g.FillPath(pen,path);
                if(dot)
                {
                    float r=size*.085f,x=size*.755f,y=size*.245f;
                    using(var ring=new SolidBrush(body)) g.FillEllipse(ring,x-r*1.5f,y-r*1.5f,r*3,r*3);
                    using(var mark=new SolidBrush(Style.Clay)) g.FillEllipse(mark,x-r,y-r,r*2,r*2);
                }
            }
            return b;
        }

        public void Place(int centerX,int bottom) { Window.Place(face,centerX,bottom,192,false); }
        public void Paint(Graphics g,int x,int y) { g.DrawImage(face,new Rectangle(x,y,size,size)); }
        public void Hide() { hot=held=false;if(Window.Visible) {Window.Hide();Repaint();} }
        public void Dispose() { Window.Dispose();if(face!=null) face.Dispose(); }
    }

    // One time axis for both directions. The compact picture powers down, the tube goes black,
    // then the bar powers up. Running the axis backwards closes the bar the same way.
    internal static class Tube
    {
        const double Fold=140, Line=90, Dot=40, Black=40, Off=Fold+Line+Dot;
        public const double Length=2*Off+Black;

        public static void Draw(Graphics g,double ms,Bitmap first,RectangleF firstBox,Bitmap second,RectangleF secondBox,float dpi)
        {
            if(ms<Off) Shut(g,ms,first,firstBox,dpi);
            else if(ms>=Off+Black) Shut(g,Length-ms,second,secondBox,dpi);
        }

        static void Shut(Graphics g,double ms,Bitmap image,RectangleF box,float dpi)
        {
            float cx=box.X+box.Width/2,cy=box.Y+box.Height/2,thin=2.2f*dpi,dot=5*dpi,reach=box.Width*.9f;
            if(ms<Fold)
            {
                double u=Math.Max(0,ms/Fold),e=u*u*(1.6-.6*u);
                float h=(float)(box.Height+(thin-box.Height)*e),w=(float)(box.Width*(1-.08*e)),white=(float)(e*e*.9);
                var tint=new ColorMatrix {Matrix00=1-white,Matrix11=1-white,Matrix22=1-white,Matrix40=white,Matrix41=white,Matrix42=white};
                using(var look=new ImageAttributes())
                {
                    look.SetColorMatrix(tint);
                    g.DrawImage(image,new[]{new PointF(cx-w/2,cy-h/2),new PointF(cx+w/2,cy-h/2),new PointF(cx-w/2,cy+h/2)},
                        new RectangleF(0,0,image.Width,image.Height),GraphicsUnit.Pixel,look);
                }
                if(e>.35) Glow(g,cx,cy,reach,thin,(e-.35)/.65);
            }
            else if(ms<Fold+Line)
            {
                double v=(ms-Fold)/Line,e=v*v*(3-2*v);
                Glow(g,cx,cy,(float)(reach*(1-e)),(float)(thin+(dot-thin)*v),1);
            }
            else Glow(g,cx,cy,0,dot,1);
        }

        static void Glow(Graphics g,float x,float y,float length,float thick,double power)
        {
            float half=Math.Max(.05f,(length-thick)/2);
            float[] widths={4.2f,2.6f,1.6f,1};
            int[] alpha={26,54,120,255};
            for(int i=0;i<4;i++)
                using(var pen=new Pen(Color.FromArgb((int)(alpha[i]*power),i==3 ? Color.White : Color.FromArgb(206,228,255)),thick*widths[i])
                    {StartCap=LineCap.Round,EndCap=LineCap.Round})
                    g.DrawLine(pen,x-half,y,x+half,y);
        }
    }

    internal sealed partial class Dock
    {
        readonly Timer beam=new Timer {Interval=15},fade=new Timer();
        readonly Stopwatch beat=new Stopwatch(),pressed=new Stopwatch();
        Orb micOrb,textOrb;
        Sprite caption,tube;
        Bitmap note,canvas,orbShot,barShot;
        string flash,noteText;
        int orb,space;
        bool started,open,barReady;
        double phase;

        void InitHud()
        {
            orb=(int)Math.Round(42*dpi);space=(int)Math.Round(10*dpi);
            if(((orb+space)&1)!=0) space++;
            micOrb=new Orb(orb,"Mikrofon",menu,delegate { Tap(this,EventArgs.Empty); });
            textOrb=new Orb(orb,"Yaz",menu,delegate { Toggle(true); });
            caption=new Sprite(true);
            beam.Tick+=delegate { Beam(); };
            fade.Tick+=delegate { fade.Stop();flash=null;RefreshHud(); };
            Owner=plate;
        }

        // Application.Run asks for the bar. The form stays hidden until T opens it.
        protected override void SetVisibleCore(bool value)
        {
            if(value && !barReady)
            {
                if(!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                if(!started) { started=true;Reposition(dockOrigin);ShowLabel(); }
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override bool ProcessCmdKey(ref Message msg,Keys keys)
        {
            if(keys==Keys.Escape) { if(listening || taps.Enabled) Off(); Toggle(false);return true; }
            return base.ProcessCmdKey(ref msg,keys);
        }

        bool Compact { get { return started && !hidden && !barHidden && !inTray && !open && !beam.Enabled; } }

        void Toggle(bool value)
        {
            if(hidden || barHidden || !started || open==value) return;
            open=value;pressed.Restart();
            if(inTray) RefreshHud();
            if(beam.Enabled) { if(open) FocusEditor(); else HideBar();return; }
            if(inTray && open) PlaceTrayEditor();
            fade.Stop();flash=null;
            orbShot=ShootOrbs();barShot=ShootBar();
            canvas=new Bitmap(skin.Width,skin.Height,PixelFormat.Format32bppPArgb);
            tube=new Sprite(false) {ContextMenuStrip=menu,AccessibleName="Geçiş",TopMost=pinned};
            // The second click of a double click lands here instead of on the window behind.
            tube.MouseDown+=(o,e)=> { if(e.Button==MouseButtons.Left && pressed.ElapsedMilliseconds>300) Toggle(!open); };
            phase=open ? 0 : Tube.Length;
            DrawTube();
            micOrb.Hide();textOrb.Hide();caption.Hide();
            if(open) FocusEditor(); else HideBar();
            beat.Restart();beam.Start();
        }

        // Give the real editor the keyboard synchronously, behind the transition.
        void FocusEditor()
        {
            barReady=true;
            Opacity=0;
            Show();
            Activate();
            input.Focus();
            input.Select(input.TextLength,0);
            input.ScrollToCaret();
        }

        void Beam()
        {
            double step=Math.Min(40,beat.Elapsed.TotalMilliseconds);
            beat.Restart();
            phase+=open ? step : -step;
            if(phase<=0 || phase>=Tube.Length) SettleHud(true);
            else DrawTube();
        }

        void DrawTube()
        {
            using(var g=Graphics.FromImage(canvas))
            using(var veil=new SolidBrush(Color.FromArgb(1,0,0,0)))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.FillRectangle(veil,inset,0,canvas.Width-2*inset,canvas.Height);
                Tube.Draw(g,phase,orbShot,new RectangleF((canvas.Width-orbShot.Width)/2f,OrbTop,orbShot.Width,orb),
                    barShot,new RectangleF(0,0,canvas.Width,canvas.Height),dpi);
            }
            tube.Place(canvas,Left+Width/2,Bottom+inset/2,192,false,true);
        }

        int OrbTop { get { return Height/2+orb/2-orb+inset-inset/2; } }

        Bitmap ShootOrbs()
        {
            var b=new Bitmap(2*orb+space,orb,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(b)) { micOrb.Paint(g,0,0);textOrb.Paint(g,orb+space,0); }
            return b;
        }

        Bitmap ShootBar()
        {
            var b=new Bitmap(skin.Width,skin.Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(b))
            using(var face=new Bitmap(Width,Height,PixelFormat.Format24bppRgb))
            {
                foreach(Control c in Controls) if(c.Handle==IntPtr.Zero) return b;
                DrawToBitmap(face,new Rectangle(Point.Empty,Size));
                g.DrawImage(skin,new Rectangle(Point.Empty,skin.Size));
                g.DrawImage(face,new Rectangle(inset,inset-inset/2,Width,Height));
            }
            return b;
        }

        void HideBar()
        {
            if(barReady) { ActiveControl=null;barReady=false;Hide();Opacity=1; }
            if(plate.Visible) plate.Hide();
        }

        // Ends any transition in the state the user asked for.
        void SettleHud(bool focus)
        {
            beam.Stop();beat.Reset();
            phase=open ? Tube.Length : 0;
            if(open)
            {
                micOrb.Hide();textOrb.Hide();caption.Hide();
                barReady=true;
                PlaceHud();
                Opacity=1;Show();BringToFront();Update();
                if(focus && ContainsFocus) input.Focus();
                protect.Restart();
            }
            else { HideBar();Location=dockOrigin;RefreshHud(); }
            DropTube();
        }

        void DropTube()
        {
            if(tube!=null) { tube.Dispose();tube=null; }
            foreach(var b in new[]{canvas,orbShot,barShot}) if(b!=null) b.Dispose();
            canvas=orbShot=barShot=null;
        }

        void HideHud()
        {
            trayMic.Hide();trayText.Hide();
            beam.Stop();fade.Stop();flash=null;
            DropTube();HideBar();
            micOrb.Hide();textOrb.Hide();caption.Hide();
        }

        void CloseHud()
        {
            beam.Dispose();fade.Dispose();DropTube();
            trayMic.Dispose();trayText.Dispose();
            micOrb.Dispose();textOrb.Dispose();caption.Dispose();
            if(note!=null) note.Dispose();
        }

        // Moves whatever is on screen. Pictures are only redrawn when their state changes.
        void PlaceHud()
        {
            if(hidden || barHidden || !started) return;
            if(beam.Enabled) { DrawTube();return; }
            if(open) { plate.Place(skin,Left+Width/2,Bottom+inset/2,192,false);return; }
            RefreshHud();
        }

        void Flash(string text)
        {
            fade.Stop();
            flash=string.IsNullOrEmpty(text) ? null : text;
            if(flash==null) return;
            fade.Interval=text.Length>30 ? 7000 : 3500;
            fade.Start();
        }

        void Heard(string status)
        {
            // Warm waiting is shown by the ring, so its caption may fade. Active work keeps one.
            if(!status.StartsWith("Hazır (")) { fade.Stop();flash=null; }
            else if(flash==null) Flash(status);
        }

        void RefreshHud()
        {
            if(micOrb==null || !started || IsDisposed) return;
            bool live=listening && voiceLabel!=null && voiceLabel.StartsWith("Dinliyorum"), draft=input.TextLength>0;
            micOrb.Look(listening ? Style.CrossGlyph : Style.MicGlyph,"Segoe MDL2 Assets",FontStyle.Regular,
                live ? Style.Ink : taps.Enabled ? Style.Clay : Style.Cream,live ? Style.Clay : Style.Ink,
                listening ? Style.Clay : Style.Edge,listening,false);
            textOrb.Look("T","Georgia",FontStyle.Bold|FontStyle.Italic,Style.Cream,Style.Ink,Style.Edge,false,draft);
            string micTip=(Dictation.UseAgy ? "AGY · Google’a gider" : "Yerel")+
                (listening ? "\n"+voiceLabel : "\nTek tık · Mavi de   Çift tık · Konuş");
            if(!listening && notice!=null && notice.StartsWith("Ses hatası")) micTip=notice;
            string textTip=(notice!=null ? notice+"\n" : "")+(draft ? "Taslağı gözden geçir" : "Yaz");
            Tip(micOrb.Window,micTip);Tip(mic,micTip);Tip(textOrb.Window,textTip);
            micOrb.Window.AccessibleName=listening ? "Mikrofonu kapat" : "Mikrofon";
            textOrb.Window.AccessibleName=draft ? "Taslağı gözden geçir" : "Yaz";
            if(inTray && !barHidden && !hidden)
            {
                trayMic.Update(micOrb.Face,micTip);
                trayText.Update(textOrb.Face,draft ? "Taslağı gözden geçir" : open ? "Yazı çubuğunu kapat" : "Mesaj yaz");
            }
            if(!Compact) return;
            int x=Left+Width/2,y=Top+Height/2+orb/2,step=(orb+space)/2;
            micOrb.Place(x-step,y);textOrb.Place(x+step,y);
            PlaceCaption(x,Top+Height/2);
        }

        void Tip(Control owner,string text) { if(hint.GetToolTip(owner)!=text) hint.SetToolTip(owner,text); }

        void PlaceCaption(int x,int y)
        {
            string text=flash ?? (listening && voiceLabel!=null && !voiceLabel.StartsWith("Hazır (") ? voiceLabel : null);
            if(text==null) { if(caption.Visible) caption.Hide();return; }
            if(note==null || noteText!=text)
            {
                var old=note;
                note=DrawNote(text);noteText=text;
                if(old!=null) old.Dispose();
            }
            var area=Screen.FromPoint(new Point(x,y)).WorkingArea;
            var bounds=HudLayout.Caption(area,new Point(x,y),orb,space,(int)(8*dpi),note.Size);
            caption.Place(note,bounds.Left+bounds.Width/2,bounds.Bottom,192,false);
        }

        Bitmap DrawNote(string text)
        {
            text=text.Replace("\r","").Replace("\n"," ");
            int padX=(int)(11*dpi),padY=(int)(5*dpi);
            using(var font=new Font("Segoe UI",9))
            using(var format=new StringFormat(StringFormat.GenericTypographic) {Trimming=StringTrimming.EllipsisWord,LineAlignment=StringAlignment.Center})
            {
                SizeF fit;
                using(var screen=Graphics.FromHwnd(IntPtr.Zero))
                    fit=screen.MeasureString(text,font,new SizeF(230*dpi,font.GetHeight(screen)*3.1f),format);
                int w=(int)Math.Ceiling(fit.Width)+2*padX+2,h=(int)Math.Ceiling(fit.Height)+2*padY;
                var b=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(b))
                using(var path=new GraphicsPath())
                using(var fill=new SolidBrush(Style.Ink))
                using(var rim=new Pen(Style.Edge,1))
                using(var ink=new SolidBrush(Style.Cream))
                {
                    float d=Math.Min(h-1,24*dpi);
                    path.AddArc(.5f,.5f,d,d,180,90);path.AddArc(w-d-1,.5f,d,d,270,90);
                    path.AddArc(w-d-1,h-d-1,d,d,0,90);path.AddArc(.5f,h-d-1,d,d,90,90);path.CloseFigure();
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.FillPath(fill,path);g.DrawPath(rim,path);
                    g.DrawString(text,font,ink,new RectangleF(padX,padY,w-2*padX+1,h-2*padY+1),format);
                }
                return b;
            }
        }
    }
}

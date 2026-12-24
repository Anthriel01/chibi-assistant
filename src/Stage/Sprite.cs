using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Chibi
{
    // One small, per-pixel alpha window per actor. Win32 retains the last frame.
    internal sealed class Sprite : Form
    {
        [StructLayout(LayoutKind.Sequential, Pack=1)]
        struct Blend { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr target, ref Point dst,
            ref Size size, IntPtr dc, ref Point src, int key, ref Blend blend, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,
            int x,int y,int width,int height,uint flags);
        internal void Behind(Sprite other)
        {
            // Keep position, size and keyboard focus. Only reorder our own actor windows.
            const uint flags=0x0001|0x0002|0x0010|0x0200;
            SetWindowPos(Handle,other.Handle,0,0,0,0,flags);
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Info
        {
            public uint Size;
            public int Width,Height;
            public ushort Planes,Depth;
            public uint Compression,Bytes,X,Y,Colors,Important;
        }
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Info info,uint mode,out IntPtr bits,IntPtr file,uint offset);
        IntPtr dc,h,old;
        Bitmap surface;
        Graphics g;
        readonly bool passive;
        Bitmap last;
        int lastSize;
        bool lastFlip;
        Point lastPosition;
        Size presented;
        bool lastPixelArt;
        double lastAngle;

        public Sprite(bool passive)
        {
            this.passive=passive;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            TopMost=true;
            Cursor=Cursors.Hand;
            AutoScaleMode=AutoScaleMode.None;
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp=base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x08000000 | 0x80 | (passive ? 0x20 : 0);
                return cp;
            }
        }

        void ReleaseSurface()
        {
            if(g!=null) {g.Dispose();g=null;}
            if(surface!=null) {surface.Dispose();surface=null;}
            if(dc!=IntPtr.Zero)
            {
                if(old!=IntPtr.Zero) SelectObject(dc,old);
                if(h!=IntPtr.Zero) DeleteObject(h);
                DeleteDC(dc); dc=h=old=IntPtr.Zero;
            }
            last=null;
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                ReleaseSurface();
            }
            base.Dispose(disposing);
        }
        void Allocate(Size size)
        {
            // UpdateLayeredWindow reads only the requested rectangle. Leave room for the
            // next few zoom steps without retaining a large guest surface at a small size.
            if(surface!=null && surface.Width>=size.Width && surface.Height>=size.Height &&
                surface.Width*surface.Height<=3*size.Width*size.Height+1024) return;
            size=new Size((size.Width+31)&~31,(size.Height+31)&~31);
            ReleaseSurface();
            var info=new Info{Size=40,Width=size.Width,Height=-size.Height,Planes=1,Depth=32};
            dc=CreateCompatibleDC(IntPtr.Zero);
            IntPtr bits;
            h=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
            if(h==IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            old=SelectObject(dc,h);
            surface=new Bitmap(size.Width,size.Height,size.Width*4,PixelFormat.Format32bppPArgb,bits);
            g=Graphics.FromImage(surface);
        }

        void Present(Point dst,Size size)
        {
            var src=Point.Empty;
            var blend=new Blend { Alpha=255, Format=1 };
            g.Flush();
            if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref dst,ref size,dc,ref src,0,ref blend,2))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            lastPosition=dst;presented=size;
            if(!Visible) Show();
        }

        public void Pose(Puppet rig,Cel cel,double time,int x,int baseline,int scale,bool flip)
        {
            var size=new Size(Puppet.Width*scale/192,Puppet.Height*scale/192);
            Allocate(size);
            last=null;
            rig.Draw(g,size,cel,time,flip);
            Present(new Point(x-size.Width/2,baseline-size.Height),size);
        }

        public void Wave(Bitmap frame,int x,int baseline,int scale,bool flip,double time)
        {
            var size=PixelWave.SizeAt(scale);
            Allocate(size);
            last=null;
            g.ResetTransform();
            g.Clear(Color.Transparent);
            PixelWave.Draw(g,frame,0,0,size,flip,time);
            Present(new Point(x-size.Width/2,baseline-size.Height),size);
        }

        public void Place(Bitmap frame,int x,int baseline,int scale,bool flip,bool moving=false,double angle=0,bool pixelArt=false)
        {
            if(Visible && !moving && last==frame && lastSize==scale && lastFlip==flip && angle==lastAngle && lastPixelArt==pixelArt)
            {
                var p=new Point(x-presented.Width/2,baseline-presented.Height);
                if(lastPosition!=p) {Location=p;lastPosition=p;}
            }
            else
            {
                float ratio=scale/192f;
                var size=new Size(Math.Max(1,(int)(frame.Width*ratio)),Math.Max(1,(int)(frame.Height*ratio)));
                var dst=new Point(x-size.Width/2,baseline-size.Height);
                Allocate(size);
                g.ResetTransform();
                g.InterpolationMode=pixelArt ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
                g.PixelOffsetMode=pixelArt ? PixelOffsetMode.Half : PixelOffsetMode.Default;
                g.Clear(Color.Transparent);
                if(flip){g.TranslateTransform(size.Width,0);g.ScaleTransform(-1,1);}
                if(angle!=0)
                {
                    g.TranslateTransform(size.Width*.5f,size.Height*.5f);
                    g.RotateTransform((float)angle);
                    g.TranslateTransform(size.Width*-.5f,size.Height*-.5f);
                }
                if(frame.Size==size && !flip && angle==0) g.DrawImageUnscaled(frame,0,0);
                else g.DrawImage(frame,new Rectangle(Point.Empty,size));
                Present(dst,size);
                last=moving ? null : frame;lastSize=scale;lastFlip=flip;
                lastAngle=angle;lastPixelArt=pixelArt;
            }
        }
    }
}

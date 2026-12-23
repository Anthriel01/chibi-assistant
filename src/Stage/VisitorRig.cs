using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;

namespace Chibi
{
    // Cutout joints calibrated to the optional, local, full-body reference.
    internal sealed class VisitorRig : IDisposable
    {
        public const int Width=444, Height=474;
        readonly List<Bitmap> parts=new List<Bitmap>();
        readonly Bitmap chest,head,upper,forearm,thigh,boot;
        public static VisitorRig Load()
        {
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"local","visitor-rig.jpg");
            if(!File.Exists(path)) return null;
            try
            {
                using(var pose=new Bitmap(path))
                    return pose.Width==335 && pose.Height==597 ? new VisitorRig(pose) : null;
            }
            catch(ArgumentException) { return null; }
            catch(IOException) { return null; }
            catch(UnauthorizedAccessException) { return null; }
            catch(OutOfMemoryException) { return null; } // GDI+ also reports malformed images this way.
            catch(System.Runtime.InteropServices.ExternalException) { return null; }
        }

        VisitorRig(Bitmap pose)
        {
            // The plain grey backdrop is confined to the margins of the cutout.
            // Only sample inside the relevant contours, excluding the prop at the hip.
            chest=Cut(pose,79,59,166,229,79,59,150,59,151,129,195,129,241,143,228,177,219,181,217,285,128,285,132,183,109,168,102,137);
            head=Cut(pose,148,75,55,75,149,75,203,75,201,129,190,142,177,149,158,142,151,125);
            upper=Cut(pose,77,137,65,71,109,141,131,137,142,169,125,182,85,208,77,181);
            forearm=Cut(pose,21,179,72,58,21,179,73,179,84,185,93,205,61,237,21,237);
            thigh=Cut(pose,173,264,48,142,173,264,214,264,220,290,218,351,221,405,191,406,181,344);
            boot=Cut(pose,185,389,44,117,185,389,229,389,229,506,185,506);
        }

        Bitmap Cut(Bitmap pose,int x,int y,int width,int height,params int[] mask)
        {
            var part=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
            parts.Add(part);
            using(var path=new GraphicsPath())
            {
                var points=new Point[mask.Length/2];
                for(int i=0;i<points.Length;i++) points[i]=new Point(mask[i*2],mask[i*2+1]);
                path.AddPolygon(points);
                for(int j=0;j<height;j++)
                for(int i=0;i<width;i++)
                {
                    if(!path.IsVisible(x+i,y+j)) continue;
                    Color c=pose.GetPixel(x+i,y+j);
                    int distance=Math.Abs(c.R-178)+Math.Abs(c.G-176)+Math.Abs(c.B-187);
                    if(distance<32) continue;
                    part.SetPixel(i,j,Color.FromArgb(Math.Min(255,(distance-32)*4),c));
                }
            }
            return part;
        }

        static double Smooth(double x)
        {
            x=Math.Max(0,Math.Min(1,x));
            return x*x*(3-2*x);
        }

        // Transform each limb from its anatomical pivot. A child inherits its parent's rotation.
        static void DrawPart(Graphics g,Bitmap part,int x,int y)
        {
            g.DrawImage(part,new Rectangle(-x,-y,part.Width,part.Height));
        }

        void Arm(Graphics g,bool near,double lift,double bend)
        {
            var save=g.Save();
            if(!near) g.ScaleTransform(-1,1);
            g.TranslateTransform(-69,-111);
            g.ScaleTransform(1.06f,1.2f);
            g.RotateTransform((float)lift);
            DrawPart(g,upper,46,21);
            g.TranslateTransform(-43,35);
            g.RotateTransform((float)bend);
            DrawPart(g,forearm,59,14);
            g.Restore(save);
        }

        void Leg(Graphics g,int side,double crouch,double stride)
        {
            var save=g.Save();
            g.TranslateTransform(side*25,0);
            g.ScaleTransform(1.18f,1);
            g.RotateTransform((float)(side*(-3-23*crouch)+stride));
            DrawPart(g,thigh,23,8);
            g.TranslateTransform(9,126);
            g.RotateTransform((float)(side*(4+29*crouch)-stride*.8));
            DrawPart(g,boot,19,9);
            g.Restore(save);
        }

        public void Draw(Graphics g,Size pixels,Cel pose,double t,bool flip)
        {
            g.ResetTransform();
            g.Clear(Color.Transparent);
            g.InterpolationMode=InterpolationMode.Bilinear;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.TranslateTransform(pixels.Width*.5f,pixels.Height);
            g.ScaleTransform((flip ? -1 : 1)*pixels.Width/(float)Width,pixels.Height/(float)Height);
            double walk=1-Smooth((t-.48)/.44)+Smooth((t-5.16)/.45);
            double phase=10*t;
            double prep=Smooth((t-.72)/.48)*(1-Smooth((t-1.2)/.38));
            double cast=Smooth((t-1.16)/.39)*(1-Smooth((t-4.17)/.68));
            double lean=-5*prep, lift=-48+prep*5, bend=-15+100*prep;
            double crouch=.15*prep, look=0;
            switch(pose)
            {
                case Cel.Aard: lift+=79*cast; bend+=9*cast; lean-=12*cast; break;
                case Cel.Igni: lift+=(64+4*Math.Sin(7*t))*cast; bend+=19*cast; lean-=8*cast; break;
                case Cel.Quen: lift+=6*cast; bend+=129*cast; break;
                case Cel.Yrden: lift+=29*cast; bend+=4*cast; crouch+=cast; lean-=33*cast; look=-9*cast; break;
                case Cel.Axii: lift+=53*cast; bend+=(67+18*Math.Sin(t*4))*cast; look=9*cast; break;
            }
            double stride=walk*Math.Sin(phase)*13;
            g.TranslateTransform(0,(float)(-236+15*crouch-4*walk*Math.Abs(Math.Sin(phase))));
            Leg(g,1,crouch,stride);
            Leg(g,-1,crouch,-stride);
            g.RotateTransform((float)(lean+1.5*Math.Sin(3*t)));
            var body=g.Save();
            g.ScaleTransform(1.38f,1);
            DrawPart(g,chest,95,211);
            g.Restore(body);
            Arm(g,false,-50+stride-8*cast,18+29*cast);
            Arm(g,true,lift-stride,bend);
            g.TranslateTransform(-2,-129);
            g.RotateTransform((float)(look+3*Math.Sin(t*2)-lean*.3));
            g.ScaleTransform(1.39f,1.31f);
            DrawPart(g,head,27,69);
            g.ResetTransform();
        }

        public void Dispose()
        {
            foreach(var part in parts) part.Dispose();
        }
    }
}


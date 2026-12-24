using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Chibi
{
    // Kıvılcım's open hand is a separate joint on the original 133 x 192 wave frame.
    internal static class PixelWave
    {
        internal static readonly Size FrameSize=new Size(133,192);
        static readonly Point[] Hand={new Point(105,53),new Point(133,53),new Point(133,88),
            new Point(115,88),new Point(105,78)};

        internal static Size SizeAt(int scale) { return new Size(Math.Max(1,151*scale/192),scale); }

        internal static void Draw(Graphics g,Bitmap art,int x,int y,Size size,bool flip,double t)
        {
            var state=g.Save();
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.TranslateTransform(x+size.Width*.5f,y);
            float ratio=size.Height/192f;
            g.ScaleTransform(flip ? -ratio : ratio,ratio);
            g.TranslateTransform(-66,0);
            using(var hand=new GraphicsPath())
            {
                hand.AddPolygon(Hand);
                var body=g.Save();
                g.SetClip(hand,CombineMode.Exclude);
                g.DrawImage(art,0,0,133,192);
                g.Restore(body);
                g.TranslateTransform(110,82);
                g.RotateTransform((float)(12*Math.Sin(14*t)));
                g.TranslateTransform(-110,-82);
                g.SetClip(hand,CombineMode.Intersect);
                g.DrawImage(art,0,0,133,192);
            }
            g.Restore(state);
        }
    }

    // Cut-out animation. Each joint has a pivot in the source cel and a parent-space
    // attachment. Nothing changes the shape of the source art when a joint bends.
    internal sealed class Puppet : IDisposable
    {
        internal const int Width=232, Height=224;
        Graphics g;
        float scaleX,scaleY;
        int origin;
        readonly Bitmap head,closed,torso,leftArm,rightArm,leftLeg,rightLeg,openHand,
            scared,runner,nearArm,farArm,smile,hug,boots,cheer;
        readonly System.Collections.Generic.List<Bitmap> parts=new System.Collections.Generic.List<Bitmap>();

        public Puppet(Art art)
        {
            var stand=art[Cel.Stand];
            head=Piece(stand,0,0,117,107,0,0,117,0,117,100,78,100,68,104,56,107,37,105,26,101,0,101);
            closed=Piece(art[Cel.Blink],0,0,118,107,0,0,118,0,118,99,78,100,68,104,56,107,37,105,24,101,0,101);
            torso=Piece(stand,28,100,50,51,29,101,76,101,74,134,77,149,30,149,32,135);
            leftArm=Piece(stand,14,104,25,55,14,104,37,104,32,138,33,159,14,159);
            rightArm=Piece(stand,68,104,26,55,69,104,94,104,94,159,73,159,73,135);
            leftLeg=Piece(stand,30,144,25,48,34,144,54,144,54,192,30,192,30,169,35,166);
            rightLeg=Piece(stand,54,144,25,48,54,144,73,144,73,167,79,172,79,192,54,192);
            openHand=Piece(art[Cel.Wave],13,74,46,54,14,77,33,74,38,92,58,106,49,128,14,108);
            var run=art[Cel.Run];
            scared=Piece(run,0,0,144,114,0,0,144,0,144,101,90,101,76,106,53,114,27,114,0,95);
            runner=Piece(run,39,101,65,48,40,109,84,101,100,142,73,149,44,143);
            nearArm=Piece(run,75,97,54,45,76,108,104,97,129,116,123,142,99,142,96,120,79,125);
            farArm=Piece(run,0,98,48,39,0,98,23,98,30,113,48,112,48,137,0,135);
            var laugh=art[Cel.Laugh];
            smile=Piece(laugh,0,0,128,118,0,0,128,0,128,96,86,98,76,107,52,118,0,116);
            hug=Piece(laugh,32,96,80,55,33,112,70,108,82,96,112,97,112,151,32,151);
            boots=Piece(laugh,40,143,67,49);
            cheer=Piece(art[Cel.Jump],0,0,139,104,0,0,139,0,139,74,111,74,94,94,79,103,52,104,36,94,24,74,0,68);
        }

        Bitmap Piece(Bitmap image,int x,int y,int width,int height,params int[] contour)
        {
            var fragment=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
            parts.Add(fragment);
            using(var c=Graphics.FromImage(fragment))
            {
                if(contour.Length!=0)
                {
                    var points=new Point[contour.Length/2];
                    for(int i=0;i<points.Length;i++) points[i]=new Point(contour[2*i]-x,contour[2*i+1]-y);
                    using(var path=new GraphicsPath()){path.AddPolygon(points);c.SetClip(path);}
                }
                c.DrawImageUnscaled(image,-x,-y);
            }
            return fragment;
        }

        void Joint(Bitmap part,float pivotX,float pivotY,double x,double y,double angle)
        {
            g.ResetTransform();
            if(origin!=0) g.TranslateTransform(origin,0);
            g.ScaleTransform(scaleX,scaleY);
            g.TranslateTransform((float)(Width*.5+x),(float)(Height+y));
            g.RotateTransform((float)angle);
            g.DrawImage(part,-pivotX,-pivotY,part.Width,part.Height);
        }

        // Borrow the sprite's existing premultiplied surface for the duration of this call.
        public void Draw(Graphics target,Size pixels,Cel cel,double time,bool flip)
        {
            g=target;
            origin=flip ? pixels.Width : 0;
            scaleX=pixels.Width/(float)Width*(flip ? -1 : 1);
            scaleY=pixels.Height/(float)Height;
            g.InterpolationMode=InterpolationMode.Bilinear;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.Clear(Color.Transparent);
            if(cel==Cel.Run || cel==Cel.Stride)
            {
                double phase=time*15.5;
                double swing=Math.Sin(phase), lift=Math.Cos(phase);
                double pelvis=-46+Math.Abs(swing)*7;
                const double angle=61;
                Joint(farArm,43,22,-21,pelvis-27,-swing*angle*.71);
                Joint(rightLeg,10,4,7,pelvis-Math.Max(0,lift)*6,angle*swing-10);
                Joint(leftLeg,15,4,-7,pelvis-Math.Max(0,-lift)*6,-angle*swing-10);
                Joint(runner,32,43,0,pelvis+2,-3*lift);
                Joint(nearArm,12,17,10,pelvis-28,angle*swing*.88+17);
                Joint(scared,61,107,-9,pelvis-32,Math.Sin(phase-.45)*4);
            }
            else if(cel==Cel.Laugh)
            {
                // Laughter comes in bursts. The offset keeps the body over the resting pose.
                double wave=Math.Sin(22*time)*(.72+.28*Math.Sin(5*time));
                Joint(boots,34,0,5,-49,0);
                Joint(hug,39,48,5,-46,5*wave);
                Joint(smile,65,104,-2+3*wave,-85+3*Math.Cos(22*time),7*Math.Sin(22*time-.6));
            }
            else
            {
                bool up=cel==Cel.Jump, waving=cel==Cel.Wave;
                double wave=Math.Sin(17*time), tilt=up ? 5*Math.Sin(8*time) : 4*Math.Sin(6*time);
                double knee=up ? 32+18*Math.Sin(7*time) : 0;
                double y=-45+(up ? 0 : 1.5*Math.Sin(6*time));
                Joint(leftLeg,14,4,-10,y,knee);
                Joint(rightLeg,10,4,10,y,-knee);
                Joint(torso,25,47,0,y+1,tilt*.6);
                if(waving) Joint(openHand,39,37,-17,y-35,21*wave-12);
                else Joint(leftArm,18,6,-19,y-36,up ? 102+9*wave : 3+3*wave);
                Joint(rightArm,7,6,20,y-36,up ? -102-9*wave : -2-4*wave);
                if(up) Joint(cheer,68,100,0,y-39,tilt);
                else Joint(cel==Cel.Blink ? closed : head,53,103,0,y-41,tilt);
            }
            g.ResetTransform();
            g=null;
        }

        public void Dispose()
        {
            foreach(var part in parts) part.Dispose();
        }
    }
}

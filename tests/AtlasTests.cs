using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Chibi;

class AtlasTests
{
    static byte[] Alpha(Bitmap image)
    {
        int w=image.Width,h=image.Height;
        var row=new int[w];
        var alpha=new byte[w*h];
        var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try
        {
            for(int y=0;y<h;y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,w);
                for(int x=0;x<w;x++) alpha[y*w+x]=(byte)((uint)row[x]>>24);
            }
        }
        finally { image.UnlockBits(data); }
        return alpha;
    }

    static double Share(byte[] alpha,int w,int left,int top,int width,int height)
    {
        int solid=0;
        for(int y=top;y<top+height;y++)
        for(int x=left;x<left+width;x++) if(alpha[y*w+x]>100) solid++;
        return (double)solid/(width*height);
    }

    // Frames are trimmed, so a blade or a boot may reach a corner. A backdrop does more than that: it runs along
    // the edges, or fills a block in an upper corner, where a drawn limb only tapers.
    static string Backdrop(byte[] alpha,int w,int h)
    {
        double top=Share(alpha,w,0,0,w,1),bottom=Share(alpha,w,0,h-1,w,1);
        double left=Share(alpha,w,0,0,1,h),right=Share(alpha,w,w-1,0,1,h);
        if(Math.Max(Math.Max(top,bottom),Math.Max(left,right))>.85) return "solid edge";
        if(((top+bottom)*w+(left+right)*h)/(2*(w+h))>.35) return "solid border";
        int n=Math.Max(8,Math.Min(w,h)/8);
        if(Share(alpha,w,0,0,n,n)>.85 || Share(alpha,w,w-n,0,n,n)>.85) return "solid corner";
        return null;
    }

    // The check has to notice a whole backdrop and the remains of one behind this very pose.
    static void VerifyDetection(byte[] alpha,int w,int h,string name)
    {
        int n=Math.Max(8,Math.Min(w,h)/8);
        foreach(var rest in new[]{new Rectangle(0,0,w,h),new Rectangle(0,0,w/2,h),new Rectangle(w-w/2,0,w/2,h),
            new Rectangle(0,0,w,h/3),new Rectangle(0,0,n,n),new Rectangle(w-n,0,n,n)})
        {
            var filled=(byte[])alpha.Clone();
            for(int y=rest.Top;y<rest.Bottom;y++)
            for(int x=rest.Left;x<rest.Right;x++) filled[y*w+x]=255;
            if(Backdrop(filled,w,h)==null) throw new Exception("Backdrop check missed "+rest+" behind "+name);
        }
    }

    static int VerifySheet(Art art,string sheet,int offset,int count,bool probe)
    {
        for(int j=0;j<count;j++)
        {
            string png=Path.Combine("cache",sheet,j.ToString("00")+".png");
            using(var source=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,png)))
            {
                var value=art[(Cel)(offset+j)];
                int w=value.Width,h=value.Height;
                if(value.Size!=source.Size || Math.Max(w,h)!=192)
                    throw new Exception("Unexpected frame size "+png);
                byte[] shown=Alpha(value),packed=Alpha(source);
                int opaque=0;
                for(int p=0;p<shown.Length;p++)
                {
                    if(shown[p]>128) opaque++;
                    if(Math.Abs(shown[p]-packed[p])>1) throw new Exception("Wrong pose "+png);
                }
                if(opaque<25*49) throw new Exception("Empty pose "+png);
                string fault=Backdrop(shown,w,h);
                if(fault!=null) throw new Exception("Opaque background ("+fault+") "+png);
                if(probe) VerifyDetection(shown,w,h,png);
            }
        }
        return count;
    }

    static void Main()
    {
        int poses=0;
        using(var art=new Art(Path.Combine(Art.Root,"Mavi")))
        {
            for(int pass=0;pass<2;pass++)
            {
                poses=VerifySheet(art,Path.Combine("Mavi","hero"),(int)Cel.Stand,16,pass==0);
                poses+=VerifySheet(art,Path.Combine("Mavi","action"),(int)Cel.Cheer,16,pass==0);
                poses+=VerifySheet(art,"guests",(int)Cel.Dragon,16,pass==0);
                poses+=VerifySheet(art,"duel",(int)Cel.Rival,16,pass==0);
                poses+=VerifySheet(art,"spells",(int)Cel.Wind,8,pass==0);
                for(int i=0;i<Art.Guests.Length;i++)
                    poses+=VerifySheet(art,Art.Guests[i],(int)Cel.Drake+8*i,8,pass==0);
                art.Trim(Cel.Sleep);
            }
        }
        using(var art=new Art(Path.Combine(Art.Root,"Poyraz")))
            poses+=VerifySheet(art,Path.Combine("Poyraz","hero"),(int)Cel.Stand,16,true);
        using(var art=new Art(Path.Combine(Art.Root,"Kivilcim")))
        {
            poses+=VerifySheet(art,Path.Combine("Kivilcim","hero"),(int)Cel.Stand,16,true);
            poses+=VerifySheet(art,Path.Combine("Kivilcim","action"),(int)Cel.Cheer,16,true);
        }
        Console.WriteLine("All {0} poses matched packed frames before and after trimming, without a backdrop.",poses);
    }
}

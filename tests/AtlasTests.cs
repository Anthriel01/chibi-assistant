using System;
using System.IO;
using System.Drawing;
using Chibi;

class AtlasTests
{
    static void Main()
    {
        using(var art=new Art(Path.Combine(Art.Root,"Mavi")))
        {
            for(int pass=0;pass<2;pass++)
            {
                for(int i=0;i<Art.Guests.Length;i++)
                for(int j=0;j<8;j++)
                {
                    string png=Path.Combine("cache",Art.Guests[i],j.ToString("00")+".png");
                    using(var source=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,png)))
                    {
                        var value=art[(Cel)((int)Cel.Drake+8*i+j)];
                        if(value.Size!=source.Size || Math.Max(value.Width,value.Height)!=192)
                            throw new Exception("Unexpected frame size "+png);
                        int opaque=0;
                        for(int y=0;y<value.Height;y+=7)
                        for(int x=0;x<value.Width;x+=7)
                        {
                            int a=value.GetPixel(x,y).A;
                            if(a>128) opaque++;
                            if(Math.Abs(a-source.GetPixel(x,y).A)>1) throw new Exception("Wrong pose "+png);
                        }
                        if(opaque<25 || value.GetPixel(0,0).A>100)
                            throw new Exception("Empty or opaque background "+png);
                    }
                }
                art.Trim(Cel.Sleep);
            }
        }
        Console.WriteLine("All guest poses matched packed frames before and after trimming.");
    }
}

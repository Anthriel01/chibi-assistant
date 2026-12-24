using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using Chibi;

// Offscreen checks for Doors and Mirror portal apertures across all bundled packs.
internal static class PortalTests
{
    struct Shot { public Cel Cel; public double X, Up, Size; public bool Flip; }

    static readonly string[] Packs={ "Mavi","Poyraz","Kivilcim" };

    static void Check(bool condition,string message)
    {
        if(!condition) throw new Exception(message);
    }

    // Flood-fills the pale inner glass of Cel.Mirror from its center and returns [minX,maxX] per row.
    static void MirrorGlass(Bitmap mirror,out int[] rowMin,out int[] rowMax)
    {
        int w=mirror.Width, h=mirror.Height;
        var seen=new bool[w,h];
        var qx=new int[w*h];
        var qy=new int[w*h];
        int head=0, tail=0, sx=w/2, sy=h/2;
        seen[sx,sy]=true; qx[tail]=sx; qy[tail]=sy; tail++;
        while(head<tail)
        {
            int x=qx[head], y=qy[head]; head++;
            for(int d=0;d<4;d++)
            {
                int nx=x+(d==0 ? -1 : d==1 ? 1 : 0);
                int ny=y+(d==2 ? -1 : d==3 ? 1 : 0);
                if(nx<0 || nx>=w || ny<0 || ny>=h || seen[nx,ny]) continue;
                Color c=mirror.GetPixel(nx,ny);
                if(c.A>=200 && c.R>=190 && c.G>=170 && c.B>=145)
                {
                    seen[nx,ny]=true; qx[tail]=nx; qy[tail]=ny; tail++;
                }
            }
        }
        Check(tail>4000,"Mirror glass mask unexpectedly small: "+tail);
        rowMin=new int[h]; rowMax=new int[h];
        for(int y=0;y<h;y++)
        {
            int lo=w, hi=-1;
            for(int x=0;x<w;x++)
            {
                if(!seen[x,y]) continue;
                if(x<lo) lo=x;
                hi=x;
            }
            rowMin[y]=lo; rowMax[y]=hi;
        }
    }

    // Measures the dark archway interior of unflipped Cel.Open (in /192 offsets relative to frame center).
    static void DoorAperture(Bitmap open,out double innerEdge,out double outerEdge)
    {
        int w=open.Width, y=open.Height*55/100;
        int bestStart=-1, bestLen=0, curStart=-1, curLen=0;
        for(int x=0;x<w;x++)
        {
            Color c=open.GetPixel(x,y);
            if(c.A>=200 && c.R<=20 && c.G<=20 && c.B<=20)
            {
                if(curStart<0) { curStart=x; curLen=1; }
                else curLen++;
                if(curLen>bestLen) { bestLen=curLen; bestStart=curStart; }
            }
            else { curStart=-1; curLen=0; }
        }
        Check(bestLen>60,"Open door aperture not found");
        double mid=w/2.0;
        // Unflipped open door has the wooden leaf on the left (outer) and stone jamb on the right (inner).
        outerEdge=(bestStart-mid)/Art.FrameSize;
        innerEdge=(bestStart+bestLen-1-mid)/Art.FrameSize;
    }

    static List<int[]> RowSpans(Bitmap bmp)
    {
        var spans=new List<int[]>(bmp.Height);
        for(int y=0;y<bmp.Height;y++)
        {
            int lo=-1, hi=-1;
            for(int x=0;x<bmp.Width;x++)
            {
                if(bmp.GetPixel(x,y).A<64) continue;
                if(lo<0) lo=x;
                hi=x;
            }
            if(lo>=0) spans.Add(new[]{ y,lo,hi });
        }
        return spans;
    }

    static void VerifyMirror()
    {
        foreach(string pack in Packs)
        using(var art=new Art(Path.Combine(Art.Root,pack)))
        {
            art.Validate();
            Bitmap mirBmp=art[Cel.Mirror];
            int mw=mirBmp.Width, mh=mirBmp.Height;
            int[] rowMin, rowMax;
            MirrorGlass(mirBmp,out rowMin,out rowMax);
            var spanCache=new Dictionary<Cel,List<int[]>>();
            var sizeCache=new Dictionary<Cel,Size>();
            bool mavi=pack=="Mavi";

            foreach(double left in new[]{ 1.4,10.0 })
            {
                var frame=new Dictionary<int,Shot>();
                var play=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
                    frame[actor]=new Shot{ Cel=cel,X=x,Up=y,Size=size,Flip=flip };
                });
                play.Current=Scene.Wardrobe; play.Left=left; play.Right=11.4-left;
                play.Rest=play.ArrivalPose=Cel.Sit; play.Mavi=play.FacesLeft=mavi; play.PixelArt=art.PixelArt;
                var heroCels=new HashSet<Cel>();
                var refCels=new HashSet<Cel>();
                int minClear=int.MaxValue;

                for(int f=0;f<450;f++)
                {
                    frame.Clear();
                    if(!play.Play(f/60.0)) break;
                    Check(frame.ContainsKey(0) && frame.ContainsKey(1) && frame.ContainsKey(2),
                        "Missing Mirror actor in "+pack+" at f="+f);
                    Shot hero=frame[0], mir=frame[1], refl=frame[2];
                    Check(mir.Cel==Cel.Mirror,"Wrong mirror cel in "+pack);
                    Check(Math.Abs(refl.X-mir.X)<1e-9,"Reflection off mirror center in "+pack);
                    heroCels.Add(hero.Cel);
                    refCels.Add(refl.Cel);

                    List<int[]> spans;
                    if(!spanCache.TryGetValue(refl.Cel,out spans))
                    {
                        Bitmap rb=art[refl.Cel];
                        spans=RowSpans(rb);
                        spanCache[refl.Cel]=spans;
                        sizeCache[refl.Cel]=rb.Size;
                    }
                    Size rsz=sizeCache[refl.Cel];
                    double ratio=refl.Size/mir.Size;
                    double upPx=refl.Up*Art.FrameSize/mir.Size;
                    for(int i=0;i<spans.Count;i++)
                    {
                        int[] sp=spans[i];
                        int my=(int)Math.Round(mh-upPx-(rsz.Height-sp[0])*ratio);
                        Check(my>=0 && my<mh && rowMax[my]>=0,
                            string.Format("Mirror vertical overflow in {0}/{1} at f={2}: my={3}",pack,refl.Cel,f,my));
                        int flx=refl.Flip ? rsz.Width-1-sp[2] : sp[1];
                        int frx=refl.Flip ? rsz.Width-1-sp[1] : sp[2];
                        int mxL=(int)Math.Round(mw/2.0+(flx-rsz.Width/2.0)*ratio);
                        int mxR=(int)Math.Round(mw/2.0+(frx-rsz.Width/2.0)*ratio);
                        int clear=Math.Min(mxL-rowMin[my],rowMax[my]-mxR);
                        Check(clear>=1,
                            string.Format("Mirror glass overflow in {0}/{1} (flip={2}) at f={3}, my={4}: clear={5}px",
                                pack,refl.Cel,refl.Flip,f,my,clear));
                        if(clear<minClear) minClear=clear;
                    }
                }
                foreach(Cel needed in new[]{ Cel.Think,Cel.Turn,Cel.Magic,Cel.Wizard,Cel.Prince,Cel.Cheer,Cel.Sit })
                    Check(heroCels.Contains(needed),"Mirror hero missed "+needed+" in "+pack);
                foreach(Cel needed in new[]{ Cel.Think,Cel.Stand,Cel.Magic,Cel.Wizard,Cel.Prince,Cel.Cheer,Cel.Sit })
                    Check(refCels.Contains(needed),"Mirror reflection missed "+needed+" in "+pack);
                Check(minClear>=1,"Mirror clearance check did not run");
            }
        }
    }

    static void VerifyDoors()
    {
        double apInner, apOuter;
        using(var art=new Art(Path.Combine(Art.Root,"Mavi")))
        {
            art.Validate();
            DoorAperture(art[Cel.Open],out apInner,out apOuter);
        }

        double[][] layouts={
            new[]{ 1.4,10.0 }, new[]{ 10.0,1.4 },
            new[]{ 0.792,9.2 }, new[]{ 9.2,0.792 },
            new[]{ 7.0,7.0 }
        };

        foreach(string pack in Packs)
        {
            bool mavi=pack=="Mavi", pixel=pack=="Kivilcim";
            foreach(double[] layout in layouts)
            {
                double left=layout[0], right=layout[1];
                var frame=new Dictionary<int,Shot>();
                var play=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
                    frame[actor]=new Shot{ Cel=cel,X=x,Up=y,Size=size,Flip=flip };
                });
                play.Current=Scene.Doors; play.Left=left; play.Right=right;
                play.Rest=play.ArrivalPose=Cel.Sit; play.Mavi=play.FacesLeft=mavi; play.PixelArt=pixel;

                var heroCels=new HashSet<Cel>();
                var doorSeen=new bool[3];
                var heroPeak=new double[3];
                var ghostPeak=new double[3];
                var shots=new List<Dictionary<int,Shot>>();
                for(int f=0;f<450;f++)
                {
                    frame.Clear();
                    if(!play.Play(f/60.0)) break;
                    var copy=new Dictionary<int,Shot>(frame);
                    shots.Add(copy);
                    if(copy.ContainsKey(0)) heroCels.Add(copy[0].Cel);
                    int lap=(int)((f/60.0)/1.45);
                    if(lap<3)
                    {
                        if(copy.ContainsKey(0) && (copy[0].Cel==Cel.Run || copy[0].Cel==Cel.Stride))
                            heroPeak[lap]=Math.Max(heroPeak[lap],copy[0].Size);
                        if(copy.ContainsKey(7))
                            ghostPeak[lap]=Math.Max(ghostPeak[lap],copy[7].Size);
                    }
                }
                foreach(Cel needed in new[]{ Cel.Run,Cel.Stride,Cel.Startle,Cel.Pant })
                    Check(heroCels.Contains(needed),"Doors missed hero pose "+needed+" in "+pack);

                for(int f=0;f<shots.Count;f++)
                {
                    var cur=shots[f];
                    int lap=(int)((f/60.0)/1.45);
                    if(lap>=3) continue;
                    int dA=1+lap*2, dB=2+lap*2;
                    Shot leftDoor=cur[dA], rightDoor=cur[dB];
                    bool isOpen=leftDoor.Cel==Cel.Open && rightDoor.Cel==Cel.Open;
                    if(isOpen) doorSeen[lap]=true;

                    if(cur.ContainsKey(0) && (cur[0].Cel==Cel.Run || cur[0].Cel==Cel.Stride))
                    {
                        Check(isOpen,"Hero ran while doors were shut in lap "+lap);
                        if(cur[0].Size<heroPeak[lap]*.55)
                            CheckInAperture(cur[0],leftDoor,rightDoor,apInner,apOuter,pack,"Hero",lap,f);
                    }
                    if(cur.ContainsKey(7))
                    {
                        Check(isOpen,"Ghost chased while doors were shut in lap "+lap);
                        if(cur[7].Size<ghostPeak[lap]*.55)
                            CheckInAperture(cur[7],leftDoor,rightDoor,apInner,apOuter,pack,"Ghost",lap,f);
                        Check(cur[7].Up>=leftDoor.Up,"Ghost dipped below doorway sill in lap "+lap);
                    }
                    if(cur.ContainsKey(0) && cur.ContainsKey(7))
                        Check(Math.Abs(cur[0].X-cur[7].X)>.25*cur[0].Size+.35*cur[7].Size,
                            "Crowded doorway in "+pack+" lap "+lap);
                }
                for(int lap=0;lap<3;lap++)
                    Check(doorSeen[lap] && heroPeak[lap]>0 && ghostPeak[lap]>0,"Doors missed lap "+lap+" in "+pack);
            }
        }
    }

    static void CheckInAperture(Shot actor,Shot doorA,Shot doorB,double apInner,double apOuter,
        string pack,string who,int lap,int frame)
    {
        Shot door=Math.Abs(actor.X-doorA.X)<=Math.Abs(actor.X-doorB.X) ? doorA : doorB;
        // When Flip is false, outer is left (-); when Flip is true, outer is right (+).
        double lo=door.Flip ? door.X-apInner*door.Size : door.X+apOuter*door.Size;
        double hi=door.Flip ? door.X-apOuter*door.Size : door.X+apInner*door.Size;
        Check(actor.X>=lo && actor.X<=hi,
            string.Format("{0} tapered outside dark aperture [{1:F3}..{2:F3}] at x={3:F3} ({4} lap {5} f={6})",
                who,lo,hi,actor.X,pack,lap,frame));
    }

    public static void Verify()
    {
        VerifyMirror();
        VerifyDoors();
        Console.WriteLine("Portal aperture and mirror glass checks passed across Mavi, Poyraz and Kivilcim");
    }
}

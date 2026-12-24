using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Chibi;

// Called by StageTests. Everything runs without a window.
internal class DuelTests
{
    struct Shot { public Cel Cel; public double X,Up,Size; public bool Flip,Seen; }

    const double Beat=1.02, First=1.45;
    static readonly double[] Sides={1.4,10};

    static void Check(bool condition,string message)
    {
        if(!condition) throw new Exception(message);
    }

    static bool Same(double a,double b,double tolerance) { return Math.Abs(a-b)<=tolerance; }

    static Shot[] Capture(Scenes play,Shot[] target,double t,out bool alive)
    {
        target[0].Seen=target[1].Seen=false;
        alive=play.Play(t);
        return new[]{target[0],target[1]};
    }

    static Scenes Stage(Scene scene,int style,double left,Cel rest,Shot[] target)
    {
        var play=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
            Check(actor<2,"Unexpected actor in "+scene);
            target[actor]=new Shot{Cel=cel,X=x,Up=y,Size=size,Flip=flip,Seen=true};
        });
        play.Current=scene;play.Style=style;play.FacesLeft=true;
        play.Left=left;play.Right=11.4-left;play.Rest=play.ArrivalPose=rest;
        return play;
    }

    static readonly Dictionary<Cel,bool[,]> masks=new Dictionary<Cel,bool[,]>();
    static bool[,] Mask(Art art,Cel cel)
    {
        bool[,] mask;
        if(masks.TryGetValue(cel,out mask)) return mask;
        Bitmap frame=art[cel];
        int w=frame.Width, h=frame.Height;
        var raw=new bool[w,h];
        for(int y=0;y<h;y++)
        for(int x=0;x<w;x++) raw[x,y]=frame.GetPixel(x,y).A>128;
        // Keep only the main connected figure so detached sparks/motion lines never count as contact.
        var comp=new int[w,h];
        var qx=new int[w*h];
        var qy=new int[w*h];
        int bestId=0, bestSize=0, nextId=0;
        for(int y=0;y<h;y++)
        for(int x=0;x<w;x++)
        {
            if(!raw[x,y] || comp[x,y]!=0) continue;
            int id=++nextId, head=0, tail=0;
            comp[x,y]=id; qx[tail]=x; qy[tail]=y; tail++;
            while(head<tail)
            {
                int cx=qx[head], cy=qy[head]; head++;
                for(int dy=-1;dy<=1;dy++)
                for(int dx=-1;dx<=1;dx++)
                {
                    int nx=cx+dx, ny=cy+dy;
                    if(nx>=0 && nx<w && ny>=0 && ny<h && raw[nx,ny] && comp[nx,ny]==0)
                    {
                        comp[nx,ny]=id; qx[tail]=nx; qy[tail]=ny; tail++;
                    }
                }
            }
            if(tail>bestSize) { bestSize=tail; bestId=id; }
        }
        mask=new bool[w,h];
        for(int y=0;y<h;y++)
        for(int x=0;x<w;x++) mask[x,y]=comp[x,y]==bestId;
        return masks[cel]=mask;
    }

    // Solid pixels on a stage where a standing character is 192 px high.
    static HashSet<long> Solid(Art art,Shot shot)
    {
        var set=new HashSet<long>();
        bool[,] mask=Mask(art,shot.Cel);
        int wide=mask.GetLength(0),w=(int)(wide*shot.Size),h=(int)(mask.GetLength(1)*shot.Size);
        int left=(int)(shot.X*192)-w/2,top=-(int)(shot.Up*192)-h;
        for(int y=0;y<h;y++)
        for(int x=0;x<w;x++)
        {
            int source=(int)(x/shot.Size);
            if(shot.Flip) source=wide-1-source;
            if(mask[source,(int)(y/shot.Size)]) set.Add(Key(left+x,top+y));
        }
        return set;
    }
    static long Key(int x,int y) { return ((long)(y+4096)<<20)+x+8192; }

    static int Overlap(HashSet<long> a,HashSet<long> b)
    {
        int n=0;
        foreach(long p in a) if(b.Contains(p)) n++;
        return n;
    }

    static bool Near(HashSet<long> a,HashSet<long> b,int reach)
    {
        foreach(long p in a)
        for(int y=-reach;y<=reach;y++)
        for(int x=-reach;x<=reach;x++) if(b.Contains(p+((long)y<<20)+x)) return true;
        return false;
    }

    // Outer edges of both boots.
    static double[] Boots(Art art,Dictionary<Cel,int[]> known,Shot shot)
    {
        bool[,] mask=Mask(art,shot.Cel);
        int wide=mask.GetLength(0),high=mask.GetLength(1);
        int[] edge;
        if(!known.TryGetValue(shot.Cel,out edge))
        {
            // Boots come first in every sheet. A third shape on the ground is the tip of a lowered sword.
            edge=new[]{wide,-1};
            int shapes=0;
            bool before=false;
            for(int x=0;x<wide;x++)
            {
                bool solid=false;
                for(int y=high*93/100;y<high;y++) solid|=mask[x,y];
                if(solid && !before && ++shapes>2) break;
                if(solid) { edge[0]=Math.Min(edge[0],x);edge[1]=x; }
                before=solid;
            }
            known[shot.Cel]=edge;
        }
        double half=wide/2.0,a=(edge[0]-half)*shot.Size/192,b=(edge[1]-half)*shot.Size/192;
        return shot.Flip ? new[]{shot.X-b,shot.X-a} : new[]{shot.X+a,shot.X+b};
    }

    static Cel Sheet(int style) { return style==4 ? Cel.FencerHD : (Cel)((int)Cel.Rival+4*style); }

    static void VerifyMotion(Art art,Dictionary<Cel,int[]> boots,Scene scene,int style,double left)
    {
        string name=scene+" style "+style+(left<5 ? " right" : " left");
        var target=new Shot[2];
        var play=Stage(scene,style,left,Cel.Sit,target);
        double s=left<5 ? 1 : -1;
        double turn=scene==Scene.Duel ? 7.58 : 6.42;
        Cel sheet=scene==Scene.Duel ? Sheet(style) : Cel.Pizza;
        int count=scene==Scene.Duel && style<4 ? 4 : 8,mask=0;
        var sizes=new double[count];
        var last=new Shot();
        bool alive=true,gone=false;
        Shot[] now=null;
        for(int f=0;f<900;f++)
        {
            double t=f/60.0;
            var next=Capture(play,target,t,out alive);
            if(!alive) break;
            now=next;
            Check(now[0].Seen,"Hero missing in "+name);
            Shot guest=now[1];
            if(!guest.Seen)
            {
                Check((gone || last.Seen) && t>turn,"Dante missing in "+name+" at "+t);
                Check(gone || last.Size<.2,"Dante vanished at full size in "+name);
                gone=true;last=guest;
                continue;
            }
            Check(!gone,"Dante came back in "+name);
            int pose=(int)guest.Cel-(int)sheet;
            Check(pose>=0 && pose<count,"Wrong sheet in "+name+": "+guest.Cel);
            mask|=1<<pose;

            // Drawn looking left, apart from the guard in the first four rows. He turns only to leave.
            bool drawnRight=scene==Scene.Duel && style<4 && pose==1;
            bool looksLeft=guest.Flip==drawnRight;
            Check(looksLeft==((s>0)==(t<=turn)),"Dante looks away in "+name+" at "+t);

            if(t>.5 && t<turn)
            {
                if(sizes[pose]==0) sizes[pose]=guest.Size;
                Check(Same(sizes[pose],guest.Size,1e-9),"Dante changed size in "+name+" at "+t);
            }
            if(f==0) Check(guest.Size<.2 && s*guest.X>2,"Dante appeared at full size in "+name);
            if(last.Seen)
            {
                Check(Same(last.Up,guest.Up,.08) && Math.Abs(guest.X-last.X)<.36,"Dante jumped in "+name+" at "+t);
                // One boot stays planted, or the stance opens evenly around the body.
                double[] was=Boots(art,boots,last),are=Boots(art,boots,guest);
                double slip=Math.Min(Math.Abs(was[0]-are[0]),Math.Abs(was[1]-are[1]));
                slip=Math.Min(slip,Math.Abs(was[0]+was[1]-are[0]-are[1])/2);
                Check(slip<.1,"Boots slipped "+slip.ToString("0.000")+" in "+name+" at "+t+" from "+last.Cel+" to "+guest.Cel);
            }
            last=guest;
        }
        Check(!alive && gone,"Endless "+name);
        Check(mask==(1<<count)-1,"Missing poses in "+name+" mask "+mask);
        Check(now[0].Cel==Cel.Sit && Same(now[0].X,0,1e-9) && Same(now[0].Up,0,1e-9) && !now[0].Flip,
            "Hero did not settle after "+name);
        if(scene==Scene.Duel)
            Check(Same(sizes[0]/sizes[1],1,.05) && Same(sizes[0]/sizes[3],1,.05) && sizes[2]/sizes[1]>1.18,
                "Pose proportions differ in "+name);
        else foreach(double size in sizes)
            Check(size==0 || Same(size/sizes[2],1,.03),"Pose proportions differ in "+name);
    }

    static void VerifyContact(Art art,int style,double left)
    {
        var target=new Shot[2];
        var play=Stage(Scene.Duel,style,left,Cel.Sit,target);
        for(int round=0;round<5;round++)
        {
            string name="round "+round+" of style "+style+(left<5 ? " right" : " left");
            bool alive;
            double start=First+round*Beat;
            if(round==4)
            {
                double peak=0;
                for(int f=0;f<=30;f++)
                {
                    var shot=Capture(play,target,start+f/30.0*Beat,out alive);
                    peak=Math.Max(peak,shot[0].Up);
                    int cut=Overlap(Solid(art,shot[0]),Solid(art,shot[1]));
                    Check(cut==0,"The jump did not clear the blade in "+name+" at "+f/30.0+": "+cut);
                }
                Check(peak>.7,"Low jump in "+name);
                continue;
            }
            var early=Capture(play,target,start+.24*Beat,out alive);
            Check(!Near(Solid(art,early[0]),Solid(art,early[1]),3),"Early contact in "+name);
            var hit=Capture(play,target,start+.52*Beat,out alive);
            var hero=Solid(art,hit[0]);
            var guest=Solid(art,hit[1]);
            Check((int)hit[1].Cel-(int)Sheet(style)==2,"No outstretched blade in "+name);
            Check(hit[0].Cel==(round%2==0 ? Cel.Block : Cel.Strike),"Wrong answer in "+name);
            Check(Math.Abs(hit[0].X-hit[1].X)>=.95,"Centers too close in "+name);
            Check(Near(hero,guest,3),"Blades missed in "+name);
            int crossed=Overlap(hero,guest);
            Check(crossed<320,"Blade went through the body in "+name+": "+crossed);
        }
    }

    static void VerifyClockwork(Art art,double left)
    {
        string side=left<5 ? "right" : "left";
        var target=new Shot[2];
        var play=Stage(Scene.Clockwork,0,left,Cel.Sit,target);
        bool sawFencer=false, sawLunge=false, alive=true;
        for(int f=0;f<400;f++)
        {
            var shot=Capture(play,target,f/60.0,out alive);
            if(!alive) break;
            if(shot[0].Seen && shot[1].Seen)
            {
                Check(Math.Abs(shot[0].X-shot[1].X)>=.95,"Clockwork centers too close on "+side);
                if(shot[1].Cel==Cel.Fencer) sawFencer=true;
                if(shot[1].Cel==Cel.Lunge) sawLunge=true;
            }
        }
        Check(!alive && sawFencer && sawLunge,"Clockwork missing pose or endless on "+side);
        for(int phase=2;phase<=5;phase++)
        {
            string name="Clockwork phase "+phase+" "+side;
            var hit=Capture(play,target,(phase+.5)*.62,out alive);
            Check(hit[1].Cel==Cel.Fencer,"Expected pointy Fencer at impact in "+name+", got "+hit[1].Cel);
            Check(hit[0].Cel==(phase%2==0 ? Cel.Block : Cel.Strike),"Wrong hero pose in "+name);
            var hero=Solid(art,hit[0]);
            var guest=Solid(art,hit[1]);
            Check(Near(hero,guest,3),"Clockwork blades missed in "+name);
            int crossed=Overlap(hero,guest);
            Check(crossed<320,"Clockwork blade went through body in "+name+": "+crossed);
        }
    }

    static void VerifyRotation()
    {
        var seen=new HashSet<Cel>();
        using(var stage=new Theatre(Path.Combine(Art.Root,"Mavi"),b=>{},delegate(int actor,Cel cel,double x,double y,double size,bool flip){
            if(actor==1) seen.Add(cel);
        }))
        {
            var area=Screen.PrimaryScreen.WorkingArea;
            foreach(bool near in new[]{true,false})
            {
                stage.Home=new Point(near ? area.Left+120 : area.Right-120,area.Bottom-85);
                // An explicit choice plays that style, and the rotation goes on with the one after it.
                for(int style=0;style<Scenes.DuelStyles.Length;style++)
                {
                    PlayStyle(stage,seen,style,style);
                    PlayStyle(stage,seen,-1,(style+1)%Scenes.DuelStyles.Length);
                }
                PlayStyle(stage,seen,Scenes.DuelStyles.Length-1,Scenes.DuelStyles.Length-1);
                for(int i=0;i<2*Scenes.DuelStyles.Length;i++) PlayStyle(stage,seen,-1,i%Scenes.DuelStyles.Length);
            }
        }
    }

    static void PlayStyle(Theatre stage,HashSet<Cel> seen,int asked,int expected)
    {
        stage.Reset();
        seen.Clear();
        stage.Play(Scene.Duel,false,asked);
        int f=0;
        while(stage.StepFrame(f/30.0)) Check(++f<600,"Endless duel");
        int count=expected==4 ? 8 : 4;
        Check(seen.Count==count,"Style "+expected+" showed "+seen.Count+" poses");
        for(int i=0;i<count;i++) Check(seen.Contains((Cel)((int)Sheet(expected)+i)),"Wrong duel style, expected "+expected);
    }

    public static void Verify()
    {
        Check(Scenes.DuelStyles.Length==5,"Update DuelTests for the new style");
        using(var art=new Art(Path.Combine(Art.Root,"Mavi")))
        {
            var boots=new Dictionary<Cel,int[]>();
            foreach(double left in Sides)
            {
                for(int style=0;style<Scenes.DuelStyles.Length;style++)
                {
                    VerifyMotion(art,boots,Scene.Duel,style,left);
                    VerifyContact(art,style,left);
                }
                VerifyMotion(art,boots,Scene.Pizza,0,left);
                VerifyClockwork(art,left);
            }
        }
        VerifyRotation();
        Console.WriteLine("5 duel styles and the pizza break passed pose, contact and rotation checks on both sides");
    }
}

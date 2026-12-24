using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using Chibi;

// Runs without windows: every theatre here draws into a presenter.
internal static class ReunionTests
{
    struct Shot { public Cel Cel; public double X, Up, Size; public bool Flip; }

    static void Check(bool condition,string message) { if(!condition) throw new Exception(message); }
    static bool Child(Cel cel) { return cel>=Cel.LittleNel && (int)cel<(int)Cel.LittleNel+8; }
    static bool Adult(Cel cel) { return cel>=Cel.Nel && (int)cel<(int)Cel.Nel+8; }

    static List<Dictionary<int,Shot>> Film(Scene scene,bool mavi,bool pixel,double left,double right,Cel rest)
    {
        var film=new List<Dictionary<int,Shot>>();
        Dictionary<int,Shot> frame=null;
        var play=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
            Check(actor>=0 && actor<8 && size>0 && !double.IsNaN(x+y+size) && !double.IsInfinity(x+y+size),"Invalid frame in "+scene);
            Check(!frame.ContainsKey(actor),"Actor "+actor+" drawn twice in "+scene);
            frame[actor]=new Shot{Cel=cel,X=x,Up=y,Size=size,Flip=flip};
        });
        play.Current=scene;play.Mavi=play.FacesLeft=mavi;play.PixelArt=pixel;play.Left=left;play.Right=right;play.Rest=play.ArrivalPose=rest;
        while(true)
        {
            frame=new Dictionary<int,Shot>();
            if(!play.Play(film.Count/60.0)) break;
            Check(frame.ContainsKey(0),"Hero vanished in "+scene+" at "+film.Count/60.0);
            film.Add(frame);
            Check(film.Count<1200,"Endless scene "+scene);
        }
        Check(film.Count>300,"Scene too short: "+scene);
        return film;
    }

    static int Poses(List<Dictionary<int,Shot>> film,Cel sheet)
    {
        int mask=0;
        foreach(var frame in film) foreach(var shot in frame.Values)
        {
            int pose=(int)shot.Cel-(int)sheet;
            if(pose>=0 && pose<8) mask|=1<<pose;
        }
        return mask;
    }

    static void VerifyReunion(bool mavi,bool pixel,double left,double right,Cel rest)
    {
        double side=right>=left ? 1 : -1;
        var film=Film(Scene.Reunion,mavi,pixel,left,right,rest);
        Check(Poses(film,Cel.Nel)==(mavi ? 255 : 255&~(1<<5)),"Wrong reunion poses");
        int stage=0;
        bool paired=false,covered=false,hadCloud=false;
        double lastCloudX=0;
        for(int i=0;i<film.Count;i++)
        {
            Shot hero=film[i][0],guest;
            bool cloud=film[i].ContainsKey(Scenes.CloudActor);
            if(cloud)
            {
                double cx=film[i][Scenes.CloudActor].X;
                if(hadCloud) Check(Math.Abs(cx-lastCloudX)<.06,"Cloud jumped horizontally");
                lastCloudX=cx;
            }
            hadCloud=cloud;
            Check(mavi || !Adult(hero.Cel) && !Child(hero.Cel),"Another pack turned into Mavi");
            bool pair=mavi ? hero.Cel==Cel.Nel+5 : hero.Cel==Cel.Sit && film[i].ContainsKey(1) && film[i][1].Cel==Cel.Nel+6;
            if(pair && !paired)
            {
                Shot dust=film[i][Scenes.CloudActor];
                Check(dust.Size>2.1 && Math.Abs(dust.X-hero.X)<.3,"Cloud did not cover the change of pose");
                covered=true;
            }
            paired|=pair;
            if(pair && mavi) Check(!film[i].ContainsKey(1),"Two Nels during the hug");
            if(!film[i].TryGetValue(1,out guest)) continue;
            int pose=(int)guest.Cel-(int)Cel.Nel;
            int next=pose==0 ? 1 : pose==3 ? 2 : pose==6 ? 3 : pose==7 ? 4 : stage;
            Check(next>=stage,"Reunion beats out of order");
            stage=next;
            bool leaving=stage==4 && pose!=7;
            Check(guest.Flip==((side<0)!=leaving),"Nel faced the wrong way");
            Check(guest.X*side>0,"Nel crossed the hero");
        }
        Check(covered && stage==4,"Reunion skipped a beat");
        var last=film[film.Count-1];
        Check(last.Count==1 && last[0].Cel==Cel.Sit && last[0].X==0,"Nel did not leave");
    }

    static void VerifyHideaway(bool mavi,bool pixel,double left,double right,Cel rest)
    {
        double side=right>=left ? 1 : -1;
        var film=Film(Scene.Hideaway,mavi,pixel,left,right,rest);
        Check(Poses(film,Cel.LittleNel)==(mavi ? 255 : 255&~(1<<4|1<<5|1<<7)),"Wrong hideaway poses");
        Check((Poses(film,Cel.Drake)&(1<<2))!=0,"Intruder was not chased away");
        bool greeted=false,hid=false,shielded=false;
        foreach(var frame in film)
        {
            int children=0;
            foreach(var shot in frame.Values)
                if(Child(shot.Cel) && shot.Cel!=Cel.LittleNel+5) children++;
            Check(children==1,"Expected exactly one child, found "+children);
            Check(mavi || !Child(frame[0].Cel),"Another pack turned into Mavi");
            shielded|=frame[0].Cel==(mavi ? Cel.LittleNel+4 : Cel.Guard);
            Shot intruder,child;
            bool danger=frame.TryGetValue(2,out intruder);
            if(danger) Check(intruder.X*side>1,"Intruder reached the hero");
            if(!frame.TryGetValue(1,out child)) continue;
            if(child.Cel==Cel.LittleNel+1) { Check(!hid,"Greeting came late");greeted=true; }
            if(child.Cel==Cel.LittleNel+3)
            {
                Check(greeted && child.X*side<0,"Child is not behind the hero");
                Check(Math.Abs(child.X-frame[0].X)<=.32,"Peeking child detached from hero");
                Check(Math.Abs(child.X)+child.Size/2<=Math.Min(left,right)+.05,"Child hid outside the screen");
                hid=true;
            }
        }
        Check(greeted && hid && shielded,"Hideaway skipped a beat");
        if(!mavi)
        {
            var last=film[film.Count-1];
            for(int i=film.Count-2;i>=0 && film[i][0].Cel==Cel.Think;i--)
                Check(film[i][0].Flip==last[0].Flip,"Hero flipped when settling into perch");
        }
        VerifyPerch(film[film.Count-1],mavi);
    }

    static void VerifyPerch(Dictionary<int,Shot> frame,bool mavi)
    {
        if(mavi) { Check(frame.Count==1 && frame[0].Cel==Cel.LittleNel+7,"Combined idle missing");return; }
        Check(frame.Count==2 && frame[0].Cel==Cel.Think,"Hero is not looking up");
        Shot child=frame[Scenes.HeadActor];
        Check(child.Cel==Cel.LittleNel+6 && child.X==0 && child.Up>=Scenes.HeadUp-1e-6,"Full child pose is not on the head");
    }

    static void VerifyIdle(string pack,bool mavi)
    {
        var drawn=new Dictionary<int,Shot>();
        using(var stage=new Theatre(Path.Combine(Art.Root,pack),delegate(bool b) {},
            delegate(int actor,Cel cel,double x,double y,double size,bool flip) {
                drawn[actor]=new Shot{Cel=cel,X=x,Up=y,Size=size,Flip=flip};
            }))
        {
            Action finish=delegate {
                stage.Play(Scene.Hideaway);
                for(int i=0;;i++)
                {
                    drawn.Clear();
                    if(!stage.StepFrame(i/40.0)) break;
                    Check(i<1200,"Hideaway hung");
                }
            };
            Action<string> stays=delegate(string when) {
                Check(stage.Perched && !stage.Playing,"Idle lost after "+when);
                Check(stage.VisibleMask==(mavi ? 1 : 1|1<<Scenes.HeadActor),"Wrong actors after "+when);
                Check(!stage.Settling,"Pose timer kept running after "+when);
                VerifyPerch(drawn,mavi);
            };
            stage.Home=new Point(400,400);
            finish();stays("the scene");
            Check(Theatre.IsIdlePose(stage.Rest),"Invalid resting pose");

            drawn.Clear();stage.MoveTo(new Point(500,420));stays("moving");
            drawn.Clear();stage.Reset();stays("reset");
            stage.StepSettle();stays("a pose change");
            stage.Activity();stays("typing");

            // The twelve second cleanup may drop unused guest windows only. These are never shown.
            var actors=(Sprite[])typeof(Theatre).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(stage);
            var kept=actors[Scenes.HeadActor]=new Sprite(true);
            var unused=actors[1]=new Sprite(true);
            stage.StepRelease();stays("cleanup");
            Check(unused.IsDisposed && kept.IsDisposed==mavi,"Cleanup removed the wrong window");

            stage.Pause(true);
            Check(stage.VisibleMask==0 && stage.Perched,"Hiding failed");
            stage.StepRelease();
            Check(actors[Scenes.HeadActor]==null,"Hidden guest kept its window");
            drawn.Clear();stage.Pause(false);stays("hiding");

            string other=mavi ? "Poyraz" : "Mavi";
            stage.Load(Path.Combine(Art.Root,other));
            drawn.Clear();stage.Reset();
            Check(stage.Perched,"Pack change lost the child");VerifyPerch(drawn,!mavi);
            stage.Load(Path.Combine(Art.Root,pack));
            drawn.Clear();stage.Reset();stays("a pack change");

            drawn.Clear();stage.Pose(Cel.Sleep);
            Check(!stage.Perched && stage.VisibleMask==1 && drawn[0].Cel==Cel.Sleep,"Chosen pose did not replace the child");

            finish();stays("a second visit");
            drawn.Clear();stage.React();
            Check(!stage.Perched && stage.Playing && stage.VisibleMask==1,"Click did not start a reaction");
            for(int i=0;stage.StepFrame(i/40.0);i++) Check(i<400,"Reaction hung");
            Check(!stage.Perched && stage.VisibleMask==1 && stage.Settling,"Child came back after another scene");

            finish();
            stage.StepIdle();
            Check(!stage.Perched && stage.Playing,"Automatic scene did not replace the child");
        }
    }

    public static void Verify()
    {
        foreach(var mode in new[]{new[]{1,0},new[]{0,0},new[]{0,1}})
        {
            bool mavi=mode[0]!=0, pixel=mode[1]!=0;
            foreach(var rest in new[]{Cel.Stand,Cel.Sit,Cel.Think,Cel.Sleep})
            foreach(var left in new[]{.58,1.0,7,12})
            {
                VerifyReunion(mavi,pixel,left,12.58-left,rest);
                VerifyHideaway(mavi,pixel,left,12.58-left,rest);
            }
            VerifyIdle(mavi ? "Mavi" : pixel ? "Kivilcim" : "Poyraz",mavi);
        }
        Check(Scenes.Layer(Scene.Reunion,Scenes.CloudActor)>0 && Scenes.Layer(Scene.Hideaway,Scenes.HeadActor)>0 &&
            Scenes.Layer(Scene.Hideaway,1)<0 && Scenes.Layer(Scene.Doors,1)<0,"Wrong drawing order");
    }
}

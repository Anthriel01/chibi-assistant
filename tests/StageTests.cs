using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Chibi;

class StageTests
{
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr handle,int kind);

    static void Check(bool condition,string message)
    {
        if(!condition) throw new Exception(message);
    }

    static void VerifyClickReactions()
    {
        var seenCels=new List<Cel>();
        var ys=new List<double>();
        var play=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
            Check(actor==0,"Simple click reaction drew guest actor "+actor);
            if(seenCels.Count==0 || seenCels[seenCels.Count-1]!=cel) seenCels.Add(cel);
            ys.Add(y);
        });
        foreach(Scene reaction in Theatre.ClickReactions)
        {
            seenCels.Clear();
            ys.Clear();
            play.Current=reaction; play.Left=7; play.Right=7; play.Rest=Cel.Stand;
            int frames=0;
            while(play.Play(frames/40.0)) frames++;
            double duration=frames/40.0;
            Check(duration>=1.6 && duration<=2.8,"Click reaction duration out of range for "+reaction+": "+duration);
            if(reaction==Scene.Bounce)
            {
                Check(seenCels.Count==3 && seenCels[0]==Cel.Crouch && seenCels[1]==Cel.Jump && seenCels[2]==Cel.Crouch,
                    "Bounce should be one crouch-jump-crouch action");
                int peaks=0;
                bool rising=false;
                for(int i=1;i<ys.Count;i++)
                {
                    if(ys[i]>ys[i-1]+1e-6) rising=true;
                    else if(rising && ys[i]<ys[i-1]-1e-6) { peaks++; rising=false; }
                }
                Check(peaks==1,"Bounce should have exactly one jump peak, got "+peaks);
            }
            else
            {
                Check(seenCels.Count==1,"Click reaction "+reaction+" chained multiple expressions");
                foreach(double y in ys) Check(Math.Abs(y)<1e-6,"Non-bounce click reaction "+reaction+" jumped");
            }
        }
        // Verify thematic linked pixel chase still involves both hero and ghost with multiple beats.
        var arcadeCels=new HashSet<Cel>();
        bool sawGhost=false;
        var thematic=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
            if(actor==0) arcadeCels.Add(cel);
            if(actor==1 && cel==Cel.Ghost) sawGhost=true;
        });
        thematic.Current=Scene.Arcade; thematic.Left=6; thematic.Right=6; thematic.Rest=Cel.Stand;
        for(int f=0;thematic.Play(f/40.0);f++) { }
        Check(sawGhost && arcadeCels.Contains(Cel.Pixel) && arcadeCels.Contains(Cel.Glitch),
            "Thematic pixel chase lost linked beats");
    }

    static void VerifyDoorMazeLayout()
    {
        double[][] layouts={
            new[]{14.0,1.0}, new[]{1.0,14.0},
            new[]{14.0,0.5}, new[]{0.5,14.0},
            new[]{7.0,7.0},
            new[]{1.4,1.6}, new[]{1.6,1.4},
            new[]{0.9,0.9}, new[]{0.6,1.2}, new[]{1.2,0.6},
            new[]{0.5,1.0}, new[]{1.0,0.5},
            // Default corner and hard screen edge at 104, 140, 148 and 192 px, in both directions.
            new[]{12.29,1.42}, new[]{1.42,12.29},
            new[]{17.0,1.46}, new[]{1.46,17.0},
            new[]{12.6,1.086}, new[]{1.086,12.6},
            new[]{11.9,1.027}, new[]{1.027,11.9},
            new[]{9.2,0.792}, new[]{0.792,9.2}
        };
        foreach(double[] layout in layouts)
        {
            double left=layout[0], right=layout[1], near=Math.Min(left,right);
            var xs=new double[8];
            var ys=new double[8];
            var sizes=new double[8];
            int shown=0;
            var play=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
                shown|=1<<actor; xs[actor]=x; ys[actor]=y; sizes[actor]=size;
                double halfWidth=actor>=1 && actor<=6 ? .48*size : actor==7 ? .54*size : .31*size;
                Check(x-halfWidth>=-left-1e-3 && x+halfWidth<=right+1e-3,
                    string.Format("Doors actor {0} overflowed edges [-{1},{2}] at x={3:F3}, size={4:F3}",actor,left,right,x,size));
            });
            play.Current=Scene.Doors; play.Left=left; play.Right=right; play.Rest=Cel.Stand;
            // Sample mid-lap 0 to verify compactness and 3-row perspective.
            shown=0;
            Check(play.Play(0.5),"Doors ended too early");
            Check((shown&0x7E)==0x7E,"Expected all 6 doors in lap 0");
            double span0=Math.Abs(xs[2]-xs[1]), span1=Math.Abs(xs[4]-xs[3]), span2=Math.Abs(xs[6]-xs[5]);
            Check(span0<=1.9,"Front door maze is not compact: "+span0);
            Check(span0>span1 && span1>span2,"Door maze lost horizontal perspective");
            Check(sizes[1]>sizes[3] && sizes[3]>sizes[5],"Door maze lost size perspective");
            Check(ys[1]<ys[3] && ys[3]<ys[5],"Door maze lost vertical perspective");
            // The HUD sits at x=0. Every reachable HUD position has at least .79 on its near side.
            double middle=(xs[1]+xs[2])/2;
            string where=string.Format(" at [-{0},{1}]: center {2:F3}, front {3:F3}",left,right,middle,sizes[1]);
            for(int row=1;row<3;row++)
                Check(Math.Abs((xs[1+row*2]+xs[2+row*2])/2-middle)<1e-9,"Door rows are not aligned"+where);
            if(near>=.79) Check(Math.Abs(middle)<1e-9,"Door maze is not centered on the HUD"+where);
            else
            {
                // Tighter than the HUD can get: drift inward only as far as the doors need to fit.
                double half=span0/2+.48*sizes[1];
                double needed=Math.Max(0,half-near);
                Check(Math.Abs(middle)<=needed+1e-6 && Math.Abs(middle)<=.25,"Door maze drifted too far"+where);
                Check(middle*(right-left)>=-1e-9,"Door maze drifted toward the near edge"+where);
            }
            Check(sizes[1]<=.86+1e-9 && (left+right<1.5 || sizes[1]>=.47),"Door maze scale is out of range"+where);
            if(near>=1.34) Check(sizes[1]>=.86-1e-9,"Door maze shrank with room to spare"+where);
            // The last pair must still have room for a runner and a pursuer.
            for(int f=0;f<240;f++)
            {
                shown=0;
                if(!play.Play(f/40.0)) break;
                if((shown&129)==129)
                    Check(Math.Abs(xs[0]-xs[7])>.25*sizes[0]+.35*sizes[7],"Crowded doorway");
                if(f==0) Check(sizes[1]<.15,"Door popped into view");
            }
        }
    }

    static void VerifyTheatreHeadless()
    {
        // Confirm blink timer field was removed from Theatre.
        var flags=BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        int timerCount=0;
        foreach(var field in typeof(Theatre).GetFields(flags))
        {
            Check(field.Name.IndexOf("blink",StringComparison.OrdinalIgnoreCase)<0,"Unexpected blink field: "+field.Name);
            if(field.FieldType==typeof(Timer)) timerCount++;
        }
        Check(timerCount==4,"Expected 4 timers without blink, found "+timerCount);

        Cel lastDrawnHero=Cel.Stand;
        var idleDraws=new List<Cel>();
        bool recordIdle=false;
        using(var stage=new Theatre(Path.Combine(Art.Root,"Mavi"),b=>{},delegate(int actor,Cel cel,double x,double y,double size,bool flip){
            if(actor==0)
            {
                lastDrawnHero=cel;
                if(recordIdle) idleDraws.Add(cel);
            }
        }))
        {
            // Initial state must already be an allowed idle rest pose.
            Check(Theatre.IsIdlePose(stage.Rest),"Initial Rest was invalid: "+stage.Rest);

            recordIdle=true;
            stage.Reset();
            Check(Theatre.IsIdlePose(stage.Rest) && Theatre.IsIdlePose(lastDrawnHero),"Reset used non-idle pose");
            Check(stage.IdleInterval>=Theatre.FirstAutoMinMs && stage.IdleInterval<=Theatre.FirstAutoMaxMs,
                "First auto wait out of 6-9 min range: "+stage.IdleInterval);
            Check(stage.SettleInterval>=Theatre.RestChangeMinMs && stage.SettleInterval<=Theatre.RestChangeMaxMs,
                "Initial rest change wait out of 3-5 min range: "+stage.SettleInterval);

            // Pose must never accept Stand or Blink.
            stage.Pose(Cel.Stand);
            Check(Theatre.IsIdlePose(stage.Rest) && Theatre.IsIdlePose(lastDrawnHero),"Pose(Stand) entered Stand");
            stage.Pose(Cel.Blink);
            Check(Theatre.IsIdlePose(stage.Rest) && Theatre.IsIdlePose(lastDrawnHero),"Pose(Blink) entered Blink");
            foreach(var allowed in Theatre.IdlePoses)
            {
                stage.Pose(allowed);
                Check(stage.Rest==allowed && lastDrawnHero==allowed,"Pose failed for "+allowed);
            }

            // Activity before first auto stays in 6-9 min and varies.
            int prevFirst=stage.IdleInterval;
            for(int i=0;i<8;i++)
            {
                stage.Activity();
                int next=stage.IdleInterval;
                Check(next>=Theatre.FirstAutoMinMs && next<=Theatre.FirstAutoMaxMs,"Activity first-auto wait out of range: "+next);
                Check(Math.Abs(next-prevFirst)>=(Theatre.FirstAutoMaxMs-Theatre.FirstAutoMinMs)/4,
                    "First-auto waits were too repetitive: "+prevFirst+" -> "+next);
                prevFirst=next;
            }

            // Rest pose changes (3-5 min) only use Sit/Think/Sleep, never repeat consecutively, and vary waits.
            var seenPoses=new HashSet<Cel> { stage.Rest };
            int prevSettle=stage.SettleInterval;
            Cel prevRest=stage.Rest;
            for(int i=0;i<24;i++)
            {
                stage.StepSettle();
                Check(Theatre.IsIdlePose(stage.Rest) && stage.Rest!=prevRest,"Invalid or repeated settle pose");
                Check(lastDrawnHero==stage.Rest,"Settle drew wrong cel");
                int next=stage.SettleInterval;
                Check(next>=Theatre.RestChangeMinMs && next<=Theatre.RestChangeMaxMs,"Settle wait out of 3-5 min range: "+next);
                Check(Math.Abs(next-prevSettle)>=(Theatre.RestChangeMaxMs-Theatre.RestChangeMinMs)/4,
                    "Settle waits were too repetitive: "+prevSettle+" -> "+next);
                seenPoses.Add(stage.Rest);
                prevRest=stage.Rest;
                prevSettle=next;
            }
            Check(seenPoses.Count==3,"Settle did not visit Sit, Think, and Sleep");

            // MoveTo while idle keeps idle pose and never uses Stand/Blink.
            stage.MoveTo(new Point(400,400));
            Check(Theatre.IsIdlePose(stage.Rest) && Theatre.IsIdlePose(lastDrawnHero),"MoveTo idle used non-idle pose");
            recordIdle=false;

            // Click reactions: one simple action per click, non-repetitive across bag, clean interrupt of multi-actor scenes.
            stage.Play(Scene.Doors);
            Check((stage.VisibleMask&~1)!=0,"Doors should show guests");
            stage.React();
            Check(Array.IndexOf(Theatre.ClickReactions,stage.CurrentScene)>=0,"Click played non-click scene: "+stage.CurrentScene);
            Check((stage.VisibleMask&~1)==0,"Click did not cleanly clear guests on interrupt");
            Check(Theatre.IsIdlePose(stage.Rest),"Interrupt changed Rest to non-idle: "+stage.Rest);

            // Rapid clicking cycles all click reactions cleanly without repeating consecutively.
            var clickSet=new HashSet<Scene> { stage.CurrentScene };
            Scene prevClick=stage.CurrentScene;
            for(int i=1;i<Theatre.ClickReactions.Length;i++)
            {
                stage.React();
                Check(Array.IndexOf(Theatre.ClickReactions,stage.CurrentScene)>=0,"Click played non-click scene");
                Check(stage.CurrentScene!=prevClick,"Click repeated "+prevClick);
                Check(Theatre.IsIdlePose(stage.Rest),"Click set Rest to non-idle: "+stage.Rest);
                clickSet.Add(stage.CurrentScene);
                prevClick=stage.CurrentScene;
            }
            Check(clickSet.Count==Theatre.ClickReactions.Length,"Click bag did not cover all click reactions");

            // Finish click reaction -> returns to Sit/Think/Sleep (never Stand/Blink).
            int guard=0;
            while(stage.StepFrame(guard++/40.0)) Check(guard<400,"Click reaction hung");
            Check(Theatre.IsIdlePose(stage.Rest) && Theatre.IsIdlePose(lastDrawnHero),"Post-click pose was not idle rest");

            // Automatic specials: subsequent waits 12-18 min, varied non-repetitive, and all specials >= Scene.Ball.
            int prevAutoWait=-1;
            Scene prevAuto=Scene.Wave;
            for(int i=0;i<8;i++)
            {
                stage.StepIdle();
                Check(stage.CurrentScene>=Scene.Ball,"Auto idle picked click reaction: "+stage.CurrentScene);
                if(i>0) Check(stage.CurrentScene!=prevAuto,"Auto special repeated: "+prevAuto);
                prevAuto=stage.CurrentScene;
                int f=0;
                while(stage.StepFrame(f++/40.0)) Check(f<1200,"Auto special hung: "+stage.CurrentScene);
                Check(Theatre.IsIdlePose(stage.Rest) && (stage.Perched ? lastDrawnHero==Scenes.PerchCel :
                    Theatre.IsIdlePose(lastDrawnHero)),"Post-auto pose invalid: "+stage.Rest);
                int wait=stage.IdleInterval;
                Check(wait>=Theatre.NextAutoMinMs && wait<=Theatre.NextAutoMaxMs,
                    "Subsequent auto wait out of 12-18 min range: "+wait);
                if(prevAutoWait>=0)
                    Check(Math.Abs(wait-prevAutoWait)>=(Theatre.NextAutoMaxMs-Theatre.NextAutoMinMs)/4,
                        "Subsequent auto waits too repetitive: "+prevAutoWait+" -> "+wait);
                prevAutoWait=wait;
            }

            // Activity after auto cooldown keeps 12-18 min cadence.
            stage.Activity();
            Check(stage.IdleInterval>=Theatre.NextAutoMinMs && stage.IdleInterval<=Theatre.NextAutoMaxMs,
                "Activity shortened subsequent auto wait: "+stage.IdleInterval);

            // MoveTo while playing interrupts cleanly back to idle rest.
            stage.Play(Scene.Doors);
            stage.MoveTo(new Point(420,420));
            Check(!stage.Playing && Theatre.IsIdlePose(stage.Rest) && (stage.VisibleMask&~1)==0,
                "MoveTo while playing did not cleanly reset to idle");

            foreach(var drawn in idleDraws)
                Check(Theatre.IsIdlePose(drawn),"Idle drew forbidden cel: "+drawn);
        }
    }

    static void VerifyGuestPoses()
    {
        foreach(var scene in new[]{Scene.Dragon,Scene.Courier,Scene.Rabbit,Scene.Raven,Scene.Kitten,Scene.Arcade})
        foreach(var left in new[]{.58,12.0})
        {
            double x=0,y=0,scale=0;bool facing=false;
            var play=new Scenes(delegate(int actor,Cel cel,double px,double py,double size,bool flip){
                if(actor==1){x=px;y=py;scale=size;facing=flip;}
            });
            play.Current=scene;play.Left=left;play.Right=12.58-left;play.Rest=Cel.Sleep;
            play.Play(2.399);
            double startX=x,startY=y,startSize=scale;bool wasFlipped=facing;
            play.Play(2.401);
            Check(Math.Abs(startX-x)+Math.Abs(startY-y)+Math.Abs(startSize-scale)<.02 && wasFlipped==facing,
                "Guest snapped after wake-up in "+scene);
        }
        foreach(var pair in new Dictionary<Scene,Cel> {
            {Scene.Dragon,Cel.Drake},{Scene.Kitten,Cel.Kit},{Scene.Rabbit,Cel.Hare},
            {Scene.Raven,Cel.Raven},{Scene.Pizza,Cel.Pizza},{Scene.Mail,Cel.Fox},{Scene.Roll,Cel.Mango}})
        {
            int mask=0;
            var play=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
                if(actor!=1) return;
                int n=cel-pair.Value;
                Check(n>=0 && n<8,"Wrong guest in "+pair.Key);
                mask|=1<<n;
            });
            play.Current=pair.Key; play.Left=10;play.Right=2;play.Rest=Cel.Sleep;
            for(int f=0;f<900 && play.Play(f/30.0);f++) {}
            Check(mask==255,"Missing poses in "+pair.Key+" mask "+mask);
        }
    }

    static void VerifySigns()
    {
        int[] gestures={4,5,3,6,7};
        foreach(int side in new[]{-1,1})
        {
            int mask=0,flames=0;
            foreach(var scene in new[]{Scene.Aard,Scene.Igni,Scene.Quen,Scene.Yrden,Scene.Axii})
            {
                double time=0;
                bool cast=false;
                var play=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
                    if(actor==0)
                    {
                        double p=time-1.46;
                        if(scene==Scene.Aard && p>1.12 && p<1.48)
                            Check(cel==Cel.Crouch && y==0,"Expected a grounded landing");
                        if(scene==Scene.Quen && p>0 && p<1.86)
                            Check(cel!=Cel.Think && cel!=Cel.Sit,"Sat during the volley");
                    }
                    if(scene==Scene.Yrden && cel==Cel.Ghost) Check(side*x>=.54,"Ghost covered hero");
                    if(actor==1)
                    {
                        int pose=cel-Cel.Witcher;
                        Check(pose>=0 && pose<8 && side*x>1,"Missing or misplaced Geralt");
                        Check(flip==((side<0)!=(time>5.12)),"Geralt turned too early or walked backwards");
                        mask|=1<<pose;
                        if(time>=1.5 && time<=2.1)
                        {
                            Check(pose==gestures[scene-Scene.Aard],"Wrong hand gesture in "+scene);
                            cast=true;
                        }
                    }
                    if(cel==Cel.Fire)
                    {
                        Check(scene==Scene.Igni && flip==(side<0),"Igni pointing away from treat");
                        Check(Math.Abs(x*side+size/2-1.18)<.01 && x*side-size/2>.6,"Igni detached from hand");
                        flames++;
                    }
                });
                play.Current=scene;play.Left=side<0 ? 10 : .58;play.Right=10.58-play.Left;
                play.Rest=play.ArrivalPose=Cel.Sleep;play.FacesLeft=true;
                for(int i=0;i<370;i++){time=i/60.0;if(!play.Play(time))break;}
                Check(cast,"Skipped sign "+scene);
            }
            Check(mask==255 && flames>90,"Missing movement or flame");
        }
    }

    static void VerifyPixelPack()
    {
        using(var art=new Art(Path.Combine(Art.Root,"Kivilcim")))
        {
            Check(art.PixelArt && art.HasActions,"Missing pixel art action pack");
            foreach(int direction in new[]{1,-1})
            {
                double lastX=0;
                bool running=false;
                int steps=0;
                var scene=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
                    if(actor!=0) return;
                    if(cel==Cel.Run || cel==Cel.Stride)
                    {
                        if(running && Math.Abs(lastX-x)>.001)
                        {
                            Check(flip==(x<lastX),"Pixel runner faces backwards");
                            steps++;
                        }
                        lastX=x; running=true;
                    }
                    else running=false;
                });
                scene.Current=Scene.Doors;scene.PixelArt=art.PixelArt;
                scene.Left=direction>0 ? 1.4 : 10;scene.Right=11.4-scene.Left;
                for(int i=0;i<350 && scene.Play(i/60.0);i++) {}
                Check(steps>100,"Pixel runner did not complete the maze");
            }
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        int samples=0;
        var allScenes=(Scene[])Enum.GetValues(typeof(Scene));
        if(allScenes.Length!=Scenes.Names.Length) throw new Exception("Missing title");
        using(var art=new Art(Path.Combine(Art.Root,"Mavi")))
        {
            art.Validate();
            using(var rig=new Puppet(art))
            using(var frame=new Bitmap(178,172,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            using(var graphics=Graphics.FromImage(frame))
            {
                foreach(var pose in new[]{Cel.Jump,Cel.Run,Cel.Wave,Cel.Laugh})
                for(int i=0;i<32;i++)
                {
                    rig.Draw(graphics,frame.Size,pose,i/32.0,i%2==0);
                    if(frame.GetPixel(89,84).A<80) throw new Exception("Missing puppet center");
                }
            }
            for(int i=1;i<72;i++) if(art[(Cel)i]==art[Cel.Stand]) throw new Exception("Missing sprite "+i);
            var positions=new double[8];
            int shown=0;
            var play=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
                if(actor<0 || actor>7 || size<=0 || double.IsNaN(x+y+size) || art[cel]==null)
                    throw new Exception("Invalid frame");
                if((shown&(1<<actor))!=0) throw new Exception("Actor drawn twice in one frame");
                shown|=1<<actor;positions[actor]=x;
                samples++;
            });
            play.Mavi=play.FacesLeft=true;
            foreach(var rest in new[]{Cel.Stand,Cel.Sit,Cel.Think,Cel.Sleep})
            foreach(Scene scene in allScenes)
            foreach(var left in new[]{1,7,14})
            for(int style=0;style<(scene==Scene.Duel ? Scenes.DuelStyles.Length : 1);style++)
            {
                play.Current=scene; play.Left=left;play.Right=15-left;play.Rest=play.ArrivalPose=rest;play.Style=style;
                int frames=0;
                while(true)
                {
                    shown=0;
                    if(!play.Play(frames/40.0)) break;
                    if((shown&3)==3)
                    {
                        double gap=Math.Abs(positions[0]-positions[1]);
                        if(scene==Scene.Kitten && gap<.68) throw new Exception("Cat crowded the hero");
                        if((scene==Scene.Duel || scene==Scene.Clockwork) && gap<.95)
                            throw new Exception("Duel bodies intersected");
                    }
                    if(scene==Scene.Doors && rest==Cel.Stand && frames>=175 && (shown&~1)!=0)
                        throw new Exception("Doors remained after the chase");
                    if(++frames>1200) throw new Exception("Endless scene "+scene);
                }
                if(frames<30) throw new Exception("Scene too short");
            }
            art.Trim(Cel.Sleep);
            if(art[Cel.Cat]==art[Cel.Stand]) throw new Exception("Trimmed frame failed to reload");
        }
        using(var alt=new Art(Path.Combine(Art.Root,"Poyraz"))) {alt.Validate();if(alt[Cel.Guard]==null) throw new Exception();}
        VerifyClickReactions();
        VerifyGuestPoses();
        VerifySigns();
        VerifyPixelPack();
        ReunionTests.Verify();
        PortalTests.Verify();
        DuelTests.Verify();
        VerifyDoorMazeLayout();
        VerifyTheatreHeadless();
        Console.WriteLine("{0} scenes x 4 rest poses x 3 positions, {1} valid actor samples + headless idle/timing/click/doors checks passed",allScenes.Length,samples);
        if(Array.IndexOf(args,"--windows")<0) return;
        bool first;
        using(var gate=new System.Threading.Mutex(true,@"Local\ChibiAssistant.Desktop",out first))
        {
        if(!first) {Console.WriteLine("Desktop already in use, skipping visible checks.");return;}
        Application.EnableVisualStyles();
        using(var stage=new Theatre(Path.Combine(Art.Root,"Mavi"),b=>{}))
        using(var process=Process.GetCurrentProcess())
        {
            var area=Screen.PrimaryScreen.WorkingArea;
            stage.Home=new Point(area.Right-270,area.Bottom-85);
            stage.Reset();
            stage.Play(Scene.Doors);
            if(Application.OpenForms.Count<7) throw new Exception("Missing doors");
            stage.Play(Scene.Wave);
            foreach(Form f in Application.OpenForms)
                if(f!=stage.Star && f.Visible) throw new Exception("Stale guest after interruption");
            stage.Pause(true);
            foreach(Form f in Application.OpenForms) if(f.Visible) throw new Exception("Visible when paused");
            stage.Pause(false);
            int before=GetGuiResources(process.Handle,0);
            var elapsed=Stopwatch.StartNew();
            for(int i=0;i<3;i++)
            foreach(Scene scene in allScenes)
            {
                stage.Play(scene);
                Application.DoEvents();
                stage.Reset();
            }
            Console.WriteLine("{0} immediate scene starts {1}ms, GDI before {2}, after {3}",
                3*allScenes.Length,elapsed.ElapsedMilliseconds,before,GetGuiResources(process.Handle,0));
        }
        }
    }
}

using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Chibi;

class StageTests
{
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr handle,int kind);

    [STAThread]
    static void Main(string[] args)
    {
        int samples=0;
        if(Enum.GetValues(typeof(Scene)).Length!=Scenes.Names.Length) throw new Exception("Missing title");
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
            foreach(var rest in new[]{Cel.Stand,Cel.Sit,Cel.Think,Cel.Sleep})
            foreach(Scene scene in Enum.GetValues(typeof(Scene)))
            foreach(var left in new[]{1,7,14})
            {
                play.Current=scene; play.Left=left;play.Right=15-left;play.Rest=rest;play.Style=left%4;
                int frames=0;
                while(true)
                {
                    shown=0;
                    if(!play.Play(frames/40.0)) break;
                    if((shown&3)==3)
                    {
                        double gap=Math.Abs(positions[0]-positions[1]);
                        if(scene==Scene.Kitten && gap<.68) throw new Exception("Cat crowded the hero");
                        if((scene==Scene.Duel || scene==Scene.Clockwork) && gap<1.0)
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
        Console.WriteLine("21 scenes x 4 rest poses x 3 positions, {0} valid actor samples",samples);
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
            foreach(Scene scene in Enum.GetValues(typeof(Scene)))
            {
                stage.Play(scene);
                Application.DoEvents();
                stage.Reset();
            }
            Console.WriteLine("63 immediate scene starts {0}ms, GDI before {1}, after {2}",
                elapsed.ElapsedMilliseconds,before,GetGuiResources(process.Handle,0));
        }
        }
    }
}

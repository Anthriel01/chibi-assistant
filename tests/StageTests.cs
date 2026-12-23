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
            for(int i=1;i<72;i++) if(art[(Cel)i]==art[Cel.Stand]) throw new Exception("Missing sprite "+i);
            var play=new Scenes(delegate(int actor,Cel cel,double x,double y,double size,bool flip){
                if(actor<0 || actor>7 || size<=0 || double.IsNaN(x+y+size) || art[cel]==null)
                    throw new Exception("Invalid frame");
                samples++;
            });
            foreach(var rest in new[]{Cel.Stand,Cel.Sit,Cel.Think,Cel.Sleep})
            foreach(Scene scene in Enum.GetValues(typeof(Scene)))
            foreach(var left in new[]{1,7,14})
            {
                play.Current=scene; play.Left=left;play.Right=15-left;play.Rest=rest;play.Style=left%4;
                int frames=0;
                while(play.Play(frames/40.0)) if(++frames>1200) throw new Exception("Endless scene "+scene);
                if(frames<30) throw new Exception("Scene too short");
            }
        }
        using(var alt=new Art(Path.Combine(Art.Root,"Poyraz"))) {alt.Validate();if(alt[Cel.Guard]==null) throw new Exception();}
        Console.WriteLine("21 scenes x 4 rest poses x 3 positions, {0} valid actor samples",samples);
        if(args.Length==0) return;
        Application.EnableVisualStyles();
        using(var stage=new Theatre(Path.Combine(Art.Root,"Mavi"),b=>{}))
        using(var process=Process.GetCurrentProcess())
        {
            var area=Screen.PrimaryScreen.WorkingArea;
            stage.Home=new Point(area.Right-270,area.Bottom-85);
            stage.Reset();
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

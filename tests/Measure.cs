using System;
using System.Diagnostics;
using System.Windows.Forms;
using Chibi;
class Measure
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using(var gate=new System.Threading.Mutex(true,@"Local\ChibiAssistant.Desktop",out first))
        {
        if(!first) { Console.WriteLine("Close the desktop app before measuring."); return; }
        using(var dock=new Dock())
        using(var p=Process.GetCurrentProcess())
        using(var timer=new Timer())
        {
            var clock=new Stopwatch();
            TimeSpan start=TimeSpan.Zero;
            int step=0;
            timer.Interval=1300;
            timer.Tick+=delegate {
                p.Refresh();
                if(step++==0)
                {
                    start=p.TotalProcessorTime; clock.Start(); timer.Interval=20000;
                    Console.WriteLine("Startup {0:0.0} MiB, private {1:0.0} MiB",p.WorkingSet64/1048576d,p.PrivateMemorySize64/1048576d);
                    return;
                }
                Console.WriteLine("Idle {0:0.0}s, {1:0.0}ms CPU, {2:0.0} MiB working, {3:0.0} MiB private, handles {4}",
                    clock.Elapsed.TotalSeconds,(p.TotalProcessorTime-start).TotalMilliseconds,p.WorkingSet64/1048576d,p.PrivateMemorySize64/1048576d,p.HandleCount);
                dock.Close();
            };
            timer.Start();
            Application.Run(dock);
        }
        }
    }
}

using System;
using System.Diagnostics;
using System.Threading;
using Chibi;

// Replays silence at capture cadence. Never opens a physical microphone.
class WarmMeasure
{
    sealed class Silence : IAudioCapture
    {
        Timer timer;
        public void Start(Action<byte[],int> write)
        {
            var silence=new byte[WaveInCapture.FrameBytes];
            timer=new Timer(delegate {write(silence,silence.Length);},null,0,WaveInCapture.FrameDurationMs);
        }
        public void Stop() { if(timer!=null) timer.Dispose(); }
        public void Dispose() { Stop(); }
    }

    static void Report(string stage,Process p)
    {
        p.Refresh();
        Console.WriteLine("{0}: {1:0.0} MiB working, {2:0.0} MiB private",stage,p.WorkingSet64/1048576d,p.PrivateMemorySize64/1048576d);
    }

    static int Main()
    {
        using(var p=Process.GetCurrentProcess())
        using(var ready=new ManualResetEventSlim())
        using(var done=new ManualResetEventSlim())
        using(var v=new VoiceSession(null,()=>new Silence(),Dictation.Decode,null,VoiceTimingOptions.Default))
        {
            v.Status+=s=>{Console.WriteLine(s);if(s.StartsWith("Hazır")) ready.Set();};
            v.Finished+=()=>done.Set();
            Report("Baseline",p);
            var sw=Stopwatch.StartNew();
            v.Start(true,"Mavi");
            if(!ready.Wait(10000)) return 1;
            Console.WriteLine("Ready in {0} ms",sw.ElapsedMilliseconds);
            Thread.Sleep(1500);
            Report("Waiting",p);var cpu=p.TotalProcessorTime;
            int collections=GC.CollectionCount(0);
            sw.Restart();Thread.Sleep(20000);p.Refresh();
            Console.WriteLine("{0:0.0} ms CPU over {1:0.0} s of synthetic silence",
                (p.TotalProcessorTime-cpu).TotalMilliseconds,sw.Elapsed.TotalSeconds);
            Report("Warm",p);
            Console.WriteLine("Gen 0 collections during silence: "+(GC.CollectionCount(0)-collections));
            if(done.IsSet) return 3;
            v.Stop();
            if(!done.Wait(5000)) return 2;
            Thread.Sleep(1000);
            Report("Closed",p);
        }
        return 0;
    }
}

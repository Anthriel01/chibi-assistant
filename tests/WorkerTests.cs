using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Chibi;

class WorkerTests
{
    static int Main(string[] args)
    {
        byte[] speech=args.Length==0 ? new byte[32000] : File.ReadAllBytes(args[0]);
        using(var cts=new CancellationTokenSource())
        using(var rec=new SessionRecognizer(cts.Token))
        {
            rec.Reset();
            if(rec.Loaded) return 1;
            for(int i=0;i<2;i++)
            {
                var sw=Stopwatch.StartNew();
                rec.AcceptWaveform(speech,speech.Length);
                if(!rec.Loaded) return 2;
                rec.GetPartialResult();
                var result=rec.GetFinalResult();
                if(args.Length!=0 && result.Words.Count==0) return 3;
                if(args.Length!=0 && i==0)
                {
                    double first=result.Words[0].End;
                    for(int burst=0;burst<30;burst++)
                    {
                        rec.Reset();
                        rec.AcceptWaveform(speech,Math.Min(9600,speech.Length));
                        rec.GetPartialResult();
                    }
                    rec.Reset();
                    rec.AcceptWaveform(speech,speech.Length);
                    var repeat=rec.GetFinalResult();
                    if(repeat.Words.Count==0 || Math.Abs(repeat.Words[0].End-first)>.15) return 5;
                    Console.WriteLine("First word stable after 30 partial resets: {0:0.00}s -> {1:0.00}s",first,repeat.Words[0].End);
                }
                Console.WriteLine("Turn {0} {1} words, {2} ms",i+1,result.Words.Count,sw.ElapsedMilliseconds);
                rec.ReleaseModel();
                if(rec.Loaded) return 4;
            }
            rec.AcceptWaveform(new byte[1280],1280);
            rec.Reset();
            cts.Cancel();
        }
        Console.WriteLine("Worker starts on demand, restarts, cancels and releases");
        return 0;
    }
}

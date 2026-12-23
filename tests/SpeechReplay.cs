using System;
using System.IO;
using System.Threading;
using Chibi;

// Replay synthetic 16 kHz PCM through the production recognizer and multilingual decoder.
// The capture never opens a device. The first file is dictation, the second starts with Mavi.
class SpeechReplay : IAudioCapture
{
    volatile Action<byte[],int> sink;
    public void Start(Action<byte[],int> frame) { sink=frame; }
    public void Stop() { sink=null; }
    public void Dispose() { Stop(); }

    bool Run(string file,bool warm)
    {
        var audio=File.ReadAllBytes(file);
        string result=null;
        using(var ready=new ManualResetEvent(false))
        using(var done=new ManualResetEvent(false))
        using(var session=new VoiceSession(null,()=>this,null,null,null))
        {
            session.Status+=s=>{ Console.WriteLine(s);if(s.StartsWith("Hazır") || s=="Dinliyorum…") ready.Set(); };
            session.Draft+=s=>{result=s;done.Set();};
            session.Start(warm,"Mavi");
            if(!ready.WaitOne(5000)) return false;
            for(int i=-8*1280;i<audio.Length+80*1280;i+=1280)
            {
                var send=sink;
                if(send==null) break;
                byte[] frame=new byte[1280];
                if(i>=0 && i<audio.Length) Buffer.BlockCopy(audio,i,frame,0,Math.Min(1280,audio.Length-i));
                send(frame,frame.Length);
                Thread.Sleep(40);
            }
            if(!done.WaitOne(30000)) return false;
            Console.WriteLine(result);
            return Dictation.Last!=Dictation.Engine.Vosk && result.Contains("GitHub'a push et") &&
                !result.StartsWith("Mavi",StringComparison.OrdinalIgnoreCase);
        }
    }

    static int Main(string[] args)
    {
        if(args.Length<2) return 2;
        Dictation.UseAgy=args.Length>2 && args[2]=="agy";
        bool manual=new SpeechReplay().Run(args[0],false);
        bool warm=new SpeechReplay().Run(args[1],true);
        Console.WriteLine("Manual {0}, warm {1}",manual,warm);
        return manual && warm ? 0 : 1;
    }
}

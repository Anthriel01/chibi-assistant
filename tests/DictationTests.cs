using System;
using System.IO;
using System.Threading;
using Chibi;
class DictationTests
{
    static int Main(string[] args)
    {
        foreach(string input in new[]{"git hap a puş et","git hub'a push et","GitHub’a push et","git habapuş et","git, habapuş et","git hava push et"})
            if(Dictation.Terms(input)!="GitHub'a push et") return 1;
        if (Dictation.Terms("git hap al")!="git hap al") return 2;
        if (Dictation.Terms("git hava al")!="git hava al") return 4;
        var pcm=new byte[50*1280];
        pcm[10*1280+1]=5;pcm[20*1280+1]=5;
        var trim=Dictation.SpeechRange(pcm);
        if(trim.Offset!=8*1280 || trim.Count!=27*1280 || trim.Array!=pcm) return 5;
        if (args.Length==0) return 0;
        string text=Dictation.Decode(File.ReadAllBytes(args[0]),"",CancellationToken.None);
        Console.WriteLine(text);
        return text.Contains("GitHub'a push et") ? 0 : 3;
    }
}

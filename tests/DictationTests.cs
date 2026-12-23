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
        if(Dictation.ParseAgy("{\"status\":\"SUCCESS\",\"response\":\"\\\"Branch aç,\\n push et.\\\"\\n\"}",3)!="Branch aç, push et.") return 6;
        foreach(string bad in new[]{null,"","quota reached","[]","{\"status\":\"ERROR\",\"response\":\"x\"}","{\"status\":\"SUCCESS\"}",
            "{\"status\":\"SUCCESS\",\"response\":\" \"}","{\"status\":\"SUCCESS\",\"response\":\""+new string('a',400)+"\"}"})
            if(Dictation.ParseAgy(bad,3)!=null) return 7;
        if(Dictation.UseAgy) return 8;
        if(Dictation.Decode(new byte[100],"git hap a puş et",CancellationToken.None)!="GitHub'a push et" || Dictation.Last!=Dictation.Engine.Vosk) return 9;
        if (args.Length==0) return 0;
        Dictation.UseAgy=args.Length>1 && args[1]=="agy";
        string text=Dictation.Decode(File.ReadAllBytes(args[0]),"",CancellationToken.None);
        Console.WriteLine(Dictation.Last+": "+text);
        return text.Contains("GitHub'a push et") ? 0 : 3;
    }
}

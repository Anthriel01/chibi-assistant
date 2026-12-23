using System;
using System.IO;
using System.Text;
using Chibi;
using Op = Chibi.SessionRecognizer.Op;

static class RecognizerHost
{
    static int Main()
    {
        try
        {
            using(var input=new BinaryReader(Console.OpenStandardInput(),Encoding.UTF8))
            using(var output=new BinaryWriter(Console.OpenStandardOutput(),Encoding.UTF8))
            {
                int prefix=input.ReadByte();
                if(prefix==0xef && input.ReadByte()==0xbb && input.ReadByte()==0xbf) prefix=input.ReadByte();
                if(prefix!=0x5a) return 2;
                var paths=VoicePaths.Resolve(null);
                VoskNative.EnsureLoaded(paths.LibraryPath);
                using(var model=new VoskModelHandle(paths.ModelDirectory))
                using(var rec=new VoskRecognizerHandle(model,16000,true))
                {
                    output.Write((byte)0x5a); output.Flush();
                    while(true)
                    {
                        var op=(Op)input.ReadByte();
                        switch(op)
                        {
                            case Op.Exit: return 0;
                            case Op.Feed:
                                int n=input.ReadInt32();
                                if(n<=0 || n>1024000 || (n&1)!=0) return 3;
                                var pcm=input.ReadBytes(n);
                                if(pcm.Length!=n) return 4;
                                output.Write(rec.AcceptWaveform(pcm,n));
                                Array.Clear(pcm,0,n);
                                break;
                            case Op.Reset: rec.Reset();break;
                            case Op.Segment: Write(output,rec.GetResult());break;
                            case Op.Partial: Write(output,rec.GetPartialResult());break;
                            case Op.Final: Write(output,rec.GetFinalResult());break;
                            default: return 5;
                        }
                        output.Flush();
                    }
                }
            }
        }
        catch(EndOfStreamException) {return 0;}
        catch(Exception) {return 1;}
    }
    static void Write(BinaryWriter w,VoskDecodedResult result)
    {
        w.Write(result.Text); w.Write(result.Words.Count);
        foreach(var word in result.Words)
        {
            w.Write(word.Word); w.Write(word.Start);
            w.Write(word.End);w.Write(word.Confidence);
        }
    }
}

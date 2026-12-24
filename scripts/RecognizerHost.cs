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
            using(var output=new BinaryWriter(new BufferedStream(Console.OpenStandardOutput(),4096),Encoding.UTF8))
            {
                int prefix=input.ReadByte();
                if(prefix==0xef && input.ReadByte()==0xbb && input.ReadByte()==0xbf) prefix=input.ReadByte();
                if(prefix!=SessionRecognizer.Protocol) return 2;
                var paths=VoicePaths.Resolve(null);
                VoskNative.EnsureLoaded(paths.LibraryPath);
                using(var model=new VoskModelHandle(paths.ModelDirectory))
                {
                    output.Write(SessionRecognizer.Protocol); output.Flush();
                    byte[] pcm=new byte[1280];
                    // Native Reset keeps a cumulative word clock. Give each burst a fresh
                    // decoder on the same model, so timestamps are always relative to its PCM.
                    VoskRecognizerHandle rec=null;
                    try
                    {
                        while(true)
                        {
                            var op=(Op)input.ReadByte();
                            if(op==Op.Exit) return 0;
                            if(op==Op.Reset)
                            {
                                if(rec!=null) rec.Dispose();
                                rec=null;
                                continue;
                            }
                            if(rec==null) rec=new VoskRecognizerHandle(model,16000,true);
                            switch(op)
                            {
                                case Op.Feed:
                                    int n=input.ReadInt32();
                                    if(n<=0 || n>1024000 || (n&1)!=0) return 3;
                                    if(pcm.Length<n) pcm=new byte[n];
                                    int offset=0;
                                    while(offset<n)
                                    {
                                        int read=input.Read(pcm,offset,n-offset);
                                        if(read==0) return 4;
                                        offset+=read;
                                    }
                                    output.Write(rec.AcceptWaveform(pcm,n));
                                    Array.Clear(pcm,0,n);
                                    break;
                                case Op.Segment: Write(output,rec.GetResult());break;
                                case Op.Partial: Write(output,rec.GetPartialResult());break;
                                case Op.Final: Write(output,rec.GetFinalResult());break;
                                default: return 5;
                            }
                            output.Flush();
                        }
                    }
                    finally
                    {
                        Array.Clear(pcm,0,pcm.Length);
                        if(rec!=null) rec.Dispose();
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

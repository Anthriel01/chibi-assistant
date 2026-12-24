using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Collections.Generic;

namespace Chibi
{
    // A new process owns the native recognizer and its allocator. While silence is
    // gated, this object is only a path and a cancellation registration.
    internal sealed class SessionRecognizer : IVoskRecognizer
    {
        internal enum Op : byte { Feed=1, Segment, Partial, Final, Reset, Exit }
        internal const byte Protocol = 0x5b; // Reset also restarts timestamps.
        readonly string exe;
        readonly CancellationToken token;
        readonly CancellationTokenRegistration stop;
        volatile Process child;
        BinaryReader reader;
        BinaryWriter writer;
        public bool Loaded { get { return child!=null; } }

        public SessionRecognizer(CancellationToken token)
        {
            this.token=token;
            exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Chibi.Vosk.exe");
            if(!File.Exists(exe)) throw new VoiceException("Ses yardımcı programı eksik. Uygulamayı yeniden derle.");
            VoicePaths.Resolve(null);
            stop=token.Register(Interrupt);
        }

        void Start()
        {
            token.ThrowIfCancellationRequested();
            if(child!=null) return;
            var info=new ProcessStartInfo(exe) {
                WorkingDirectory=Path.GetDirectoryName(exe),
                CreateNoWindow=true,UseShellExecute=false,
                RedirectStandardInput=true,RedirectStandardOutput=true,
                RedirectStandardError=true
            };
            child=Process.Start(info);
            if(token.IsCancellationRequested) Interrupt();
            token.ThrowIfCancellationRequested();
            child.BeginErrorReadLine();
            token.ThrowIfCancellationRequested();
            reader=new BinaryReader(child.StandardOutput.BaseStream,Encoding.UTF8);
            writer=new BinaryWriter(child.StandardInput.BaseStream,Encoding.UTF8);
            // The receiver accepts a UTF-8 stream preamble before this marker.
            writer.Write(Protocol);
            writer.Flush();
            if(reader.ReadByte()!=Protocol) throw new VoiceException("Yerel tanıyıcı açılamadı.");
        }

        public int AcceptWaveform(byte[] pcm,int count)
        {
            Start();
            writer.Write((byte)Op.Feed);
            writer.Write(count);
            writer.Write(pcm,0,count);
            writer.Flush();
            return reader.ReadInt32();
        }
        public void Reset()
        {
            if(!Loaded) return;
            writer.Write((byte)Op.Reset);
            writer.Flush();
        }
        public VoskDecodedResult GetResult() { return Read(Op.Segment); }
        public VoskDecodedResult GetPartialResult() { return Read(Op.Partial); }
        public VoskDecodedResult GetFinalResult() { return Read(Op.Final); }
        VoskDecodedResult Read(Op op)
        {
            if(!Loaded) return new VoskDecodedResult("",null);
            writer.Write((byte)op); writer.Flush();
            string text=reader.ReadString();
            int count=reader.ReadInt32();
            if(count<0 || count>4000) throw new InvalidDataException();
            var words=new List<VoskWordTiming>(count);
            for(int i=0;i<count;i++)
                words.Add(new VoskWordTiming(reader.ReadString(),reader.ReadDouble(),reader.ReadDouble(),reader.ReadDouble()));
            return new VoskDecodedResult(text,words);
        }

        void Interrupt()
        {
            var process=child;
            if(process==null) return;
            try { if(!process.HasExited) process.Kill(); }
            catch(InvalidOperationException) {}
            catch(System.ComponentModel.Win32Exception) {}
        }

        public void ReleaseModel()
        {
            var process=child;
            if(process==null) return;
            try
            {
                if(token.IsCancellationRequested || writer==null) Interrupt();
                else
                {
                    try { writer.Write((byte)Op.Exit);writer.Flush(); }
                    catch(IOException) {}
                }
                if(!process.WaitForExit(450)) Interrupt();
            }
            finally
            {
                child=null;
                if(reader!=null) reader.Dispose();
                if(writer!=null) { try {writer.Dispose();} catch(IOException) {} }
                reader=null; writer=null;
                process.Dispose();
            }
        }
        public void Dispose() { stop.Dispose(); ReleaseModel(); }
    }
}

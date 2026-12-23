using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Chibi
{
    internal static class Dictation
    {
        static readonly string Root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dictation");
        static readonly string Cli = Path.Combine(Root, "Release", "whisper-cli.exe");
        public static bool Installed { get { return File.Exists(Cli) && File.Exists(Path.Combine(Root,"small.bin")); } }
        public static volatile string Language = "tr";
        public static volatile bool LastUsedWhisper;

        public static string Terms(string transcript)
        {
            const RegexOptions flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            string s=Regex.Replace(transcript ?? "",@"\b[gG][iİı]t\s*hu[bp](?=a\b|\b)","GitHub",flags);
            s=Regex.Replace(s,@"\bg[iİı]t\s+ha[bp](?=(?:['’ ]?[ae])?\s+(?:puş|push|commit|yükle|gönder))","GitHub",flags);
            s=Regex.Replace(s,@"\bpuş(?=\s+(?:et|yap|at)\b)","push",flags);
            return Regex.Replace(s,@"GitHub[ ’']?a\b","GitHub'a",flags).Trim();
        }

        // A transient worker owns the model. No audio, paths to user files or spoken text in arguments.
        public static string Decode(byte[] pcm16Mono16k,string fallback,CancellationToken cancel)
        {
            LastUsedWhisper=false;
            cancel.ThrowIfCancellationRequested();
            if(!Installed || pcm16Mono16k==null || pcm16Mono16k.Length<3200) return Terms(fallback);
            string lang=Language=="auto" ? "auto" : Language=="en" ? "en" : "tr";
            var start=new ProcessStartInfo(Cli) {
                WorkingDirectory=Path.GetDirectoryName(Cli),
                Arguments=@"-m ..\small.bin -f - -otxt -of - -np -nt -t 6 -bs 1 -bo 1 -nf -l "+lang+
                    (pcm16Mono16k.Length < 320000 ? " -ac 768" : "")+
                    " --prompt \"GitHub, git push, commit, branch, pull request, T3 Code, API, README, TypeScript.\"",
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8
            };
            try
            {
                using(var p=Process.Start(start))
                using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel))
                using(timeout.Token.Register(delegate { try { if (!p.HasExited) p.Kill(); } catch (InvalidOperationException) {} catch (System.ComponentModel.Win32Exception) {} }))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(90));
                    var result=p.StandardOutput.ReadToEndAsync();
                    p.BeginErrorReadLine();
                    using(var writer=new BinaryWriter(p.StandardInput.BaseStream))
                    {
                        int n=pcm16Mono16k.Length;
                        writer.Write(0x46464952); writer.Write(n+36); writer.Write(0x45564157);
                        writer.Write(0x20746d66); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                        writer.Write(16000); writer.Write(32000); writer.Write((short)2); writer.Write((short)16);
                        writer.Write(0x61746164); writer.Write(n); writer.Write(pcm16Mono16k);
                    }
                    p.WaitForExit();
                    cancel.ThrowIfCancellationRequested();
                    string text=result.GetAwaiter().GetResult();
                    if(p.ExitCode==0 && !string.IsNullOrWhiteSpace(text)) {LastUsedWhisper=true;return Terms(text);}
                }
            }
            catch (IOException) {}
            catch (System.ComponentModel.Win32Exception) {}
            cancel.ThrowIfCancellationRequested();
            return Terms(fallback);
        }
    }
}



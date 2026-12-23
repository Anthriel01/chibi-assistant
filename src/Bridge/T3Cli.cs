using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Chibi
{
    internal sealed class T3CliResult
    {
        public int ExitCode;
        public string Output;
        public string Error;
    }

    /// <summary>Finds and runs the installed t3 command. Never logs arguments, input or output.</summary>
    internal static class T3Cli
    {
        /// <summary>Full path of the t3 launcher, or null when T3 Code is not installed.</summary>
        public static string Find()
        {
            string home = Environment.GetEnvironmentVariable("T3CODE_HOME");
            string found = home == null ? null : InFolder(home, "bin");
            if (found != null) return found;

            found = InFolder(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".t3\bin");
            if (found != null) return found;

            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string entry in path.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                found = InFolder(entry.Trim().Trim('"'), "");
                if (found != null) return found;
            }
            return null;
        }

        private static string InFolder(string root, string sub)
        {
            try
            {
                // A relative entry would let the current folder supply the executable.
                bool drive = root.Length >= 3 && root[1] == ':' && (root[2] == '\\' || root[2] == '/');
                if (!drive && !root.StartsWith(@"\\", StringComparison.Ordinal)) return null;
                foreach (string name in new[] { "t3.cmd", "t3.exe" })
                {
                    string file = Path.Combine(root, sub, name);
                    if (File.Exists(file)) return file;
                }
            }
            catch (ArgumentException)
            {
                // Malformed PATH entry.
            }
            return null;
        }

        /// <summary>
        /// Runs t3 with fixed, caller-validated arguments. User text goes through <paramref name="input"/>
        /// (UTF-8 stdin) only, so cmd.exe never parses it and it never shows in a process list.
        /// </summary>
        public static async Task<T3CliResult> RunAsync(string cli, string arguments, string input,
            string folder, TimeSpan timeout, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if (cli.IndexOfAny(new[] { '%', '"' }) >= 0)
                throw new T3BridgeException("t3 komutunun yolu desteklenmeyen bir karakter (% veya \") içeriyor.", false);

            var info = new ProcessStartInfo();
            info.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            info.Arguments = "/d /v:off /s /c \"\"" + cli + "\" " + arguments + "\"";
            info.WorkingDirectory = folder;
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardInput = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            info.StandardErrorEncoding = Encoding.UTF8;

            var process = new Process();
            process.StartInfo = info;
            process.EnableRaisingEvents = true;
            var exited = new TaskCompletionSource<bool>();
            process.Exited += delegate { exited.TrySetResult(true); };

            KillOnCloseJob job = null;
            try
            {
                job = new KillOnCloseJob();
                process.Start();
                job.Add(process);
            }
            catch (Exception error)
            {
                if (job != null) job.Dispose();
                process.Dispose();
                if (error is Win32Exception || error is InvalidOperationException)
                    throw new T3BridgeException("t3 komutu başlatılamadı. T3 Code'u bir kez açıp tekrar deneyin.", false, error);
                throw;
            }

            Task<T3CliResult> work = ExchangeAsync(process, input, exited.Task);
            var stopped = new TaskCompletionSource<bool>();
            using (cancel.Register(delegate { stopped.TrySetResult(true); }))
            using (var timer = new CancellationTokenSource())
            {
                Task limit = Task.Delay(timeout, timer.Token);
                Task first = await Task.WhenAny(work, stopped.Task, limit).ConfigureAwait(false);
                timer.Cancel();

                // Closing the job ends cmd.exe and the t3 process below it.
                job.Dispose();
                Task cleanup = work.ContinueWith(delegate(Task<T3CliResult> done)
                {
                    AggregateException ignored = done.Exception; // Observed; the caller sees it through 'work'.
                    process.Dispose();
                }, TaskScheduler.Default);

                if (first == stopped.Task) throw new OperationCanceledException(cancel);
                if (first == limit) throw new TimeoutException();
            }
            return await work.ConfigureAwait(false);
        }

        private static async Task<T3CliResult> ExchangeAsync(Process process, string input, Task exited)
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            try
            {
                // Under code page 65001 .NET Framework itself writes a BOM first; t3's TextDecoder drops it.
                byte[] bytes = new UTF8Encoding(false).GetBytes(input ?? "");
                Stream stdin = process.StandardInput.BaseStream;
                await stdin.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // t3 exited before reading its input; its exit code and stderr say why.
            }

            var result = new T3CliResult();
            result.Output = await output.ConfigureAwait(false);
            result.Error = await error.ConfigureAwait(false);
            await exited.ConfigureAwait(false);
            result.ExitCode = process.ExitCode;
            return result;
        }

        /// <summary>Process.Kill would end only cmd.exe and leave t3 running; a job ends the whole tree.</summary>
        private sealed class KillOnCloseJob : IDisposable
        {
            private const int ExtendedLimitInformation = 9;
            private const uint KillOnJobClose = 0x2000;
            private IntPtr handle;

            public KillOnCloseJob()
            {
                handle = CreateJobObject(IntPtr.Zero, null);
                if (handle == IntPtr.Zero) throw new Win32Exception();
                var limits = new ExtendedLimits();
                limits.Basic.LimitFlags = KillOnJobClose;
                if (!SetInformationJobObject(handle, ExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf(limits)))
                {
                    var error = new Win32Exception();
                    Dispose();
                    throw error;
                }
            }

            public void Add(Process process)
            {
                if (!AssignProcessToJobObject(handle, process.Handle) && !process.HasExited)
                {
                    var error = new Win32Exception();
                    process.Kill();
                    throw error;
                }
            }

            public void Dispose()
            {
                IntPtr closing = Interlocked.Exchange(ref handle, IntPtr.Zero);
                if (closing != IntPtr.Zero) CloseHandle(closing);
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct BasicLimits
            {
                public long PerProcessUserTimeLimit;
                public long PerJobUserTimeLimit;
                public uint LimitFlags;
                public UIntPtr MinimumWorkingSetSize;
                public UIntPtr MaximumWorkingSetSize;
                public uint ActiveProcessLimit;
                public UIntPtr Affinity;
                public uint PriorityClass;
                public uint SchedulingClass;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct ExtendedLimits
            {
                public BasicLimits Basic;
                public ulong ReadOperations, WriteOperations, OtherOperations;
                public ulong ReadBytes, WriteBytes, OtherBytes;
                public UIntPtr ProcessMemoryLimit;
                public UIntPtr JobMemoryLimit;
                public UIntPtr PeakProcessMemoryUsed;
                public UIntPtr PeakJobMemoryUsed;
            }

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr CreateJobObject(IntPtr attributes, string name);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool SetInformationJobObject(IntPtr job, int kind, ref ExtendedLimits limits, uint size);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool CloseHandle(IntPtr handle);
        }
    }
}

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Chibi
{
    // Launch the desktop independently of the short-lived CLI job. Closing that job must
    // never kill the desktop or its server. No prompt, project or other arguments here.
    internal static class T3Desktop
    {
        static readonly string[] Names = { "T3 Code (Beta)", "T3 Code" };

        internal static bool OpenIfNeeded()
        {
            string installed = null;
            foreach (string name in Names)
            {
                bool visible = false;
                foreach (var app in Process.GetProcessesByName(name))
                {
                    using (app)
                    {
                        try
                        {
                            if (app.SessionId == CurrentSession && app.MainWindowHandle != IntPtr.Zero)
                                visible = true;
                        }
                        catch (InvalidOperationException) { } // An Electron helper exited.
                    }
                }
                if (visible) return false;
                foreach (var root in new[] {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
                {
                    if (!Path.IsPathRooted(root)) continue;
                    string path = Path.Combine(root, "t3code", name + ".exe");
                    if (installed == null && File.Exists(path)) installed = path;
                }
            }

            // A custom installation may still have a running server reachable via t3.
            if (installed == null) return false;
            try
            {
                var start = new ProcessStartInfo(installed) {
                    WorkingDirectory = Path.GetDirectoryName(installed), UseShellExecute = false
                };
                start.EnvironmentVariables.Remove("ELECTRON_RUN_AS_NODE");
                using (var process = Process.Start(start))
                {
                    if (process == null) throw new InvalidOperationException();
                }
                return true;
            }
            catch (Exception ex)
            {
                if (!(ex is Win32Exception || ex is InvalidOperationException)) throw;
                throw new T3BridgeException("T3 Code açılamadı. Taslak gönderilmedi.", false, ex);
            }
        }

        static readonly int CurrentSession = ReadSession();
        static int ReadSession()
        {
            using (var process = Process.GetCurrentProcess()) return process.SessionId;
        }
    }
}

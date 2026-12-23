using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Asistan")]
[assembly: AssemblyProduct("Asistan")]
[assembly: AssemblyDescription("Asistan (Chibi Assistant)")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace Chibi
{
    // Asistan.exe in the project root. The app itself stays in build\ because it
    // finds its assets, voice files and recognizer host next to its own exe.
    internal static class Launcher
    {
        [STAThread]
        static int Main()
        {
            string folder = Path.Combine(Application.StartupPath, "build");
            string app = Path.Combine(folder, "ChibiAssistant.exe");
            if (!File.Exists(app))
                return Fail("Asistan henüz derlenmemiş. Proje klasöründeki build.ps1 dosyasını çalıştırıp tekrar deneyin.");
            try
            {
                // A second start is handled by the app's own single-instance check.
                var start = new ProcessStartInfo(app) { WorkingDirectory = folder, UseShellExecute = false };
                using (Process.Start(start)) { }
                return 0;
            }
            catch (Win32Exception error)
            {
                return Fail("Asistan başlatılamadı: " + error.Message);
            }
        }

        static int Fail(string message)
        {
            Application.EnableVisualStyles();
            MessageBox.Show(message, "Asistan", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 1;
        }
    }
}

using System;
using System.Threading;
using System.Windows.Forms;
namespace Chibi
{
    internal static class Program
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();
        [STAThread]
        public static void Main()
        {
            bool first;
            using(var gate=new Mutex(true,@"Local\ChibiAssistant.Desktop",out first))
            {
                if(!first) return;
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using(var dock=new Dock()) Application.Run(dock);
            }
        }
    }
}

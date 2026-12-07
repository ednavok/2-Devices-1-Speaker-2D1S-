using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace IPadAudioBridge
{
    internal static class Program
    {
        private const string MutexName = "Local\\IPadAudioBridge_SingleInstance_Mutex";
        public static readonly int WM_SHOW_EXISTING_INSTANCE = RegisterWindowMessage("WM_IPAD_AUDIO_BRIDGE_SHOW");

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int RegisterWindowMessage(string message);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xffff);

        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    PostMessage(HWND_BROADCAST, WM_SHOW_EXISTING_INSTANCE, IntPtr.Zero, IntPtr.Zero);
                    return;
                }

                try
                {
                    SetProcessDPIAware();
                }
                catch
                {
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                bool startMinimized = args != null && args.Any(
                    a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

                Application.Run(new MainForm(startMinimized));
            }
        }
    }
}

using System;
using System.Threading;
using System.Windows.Forms;

namespace VoltGuard
{
    static class Program
    {
        private static Mutex _mutex;
        private static PowerEngine _sharedEngine;
        private static ProcessGuard _sharedGuard;

        [STAThread]
        static void Main(string[] args)
        {
            // CLI flag used by Uninstall.bat or user troubleshooting
            if (args != null && args.Length > 0 &&
                string.Equals(args[0], "--restore-defaults", StringComparison.OrdinalIgnoreCase))
            {
                PowerEngine eng = new PowerEngine();
                eng.RestoreOriginalSettings();
                return;
            }

            bool startMinimized = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                    }
                }
            }

            bool createdNew;
            _mutex = new Mutex(true, "Local\\VoltGuard_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show(
                    "VoltGuard is already running in your Windows System Tray.\n\nClick the emerald shield icon near the clock to open it.",
                    "VoltGuard",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            try
            {
                NativeMethods.SetProcessDPIAware();
            }
            catch
            {
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Safety net: restore Windows settings cleanly on unexpected crash
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                try
                {
                    if (_sharedGuard != null) _sharedGuard.ReleaseAll();
                    if (_sharedEngine != null) _sharedEngine.RestoreOriginalSettings();
                    Exception ex = e.ExceptionObject as Exception;
                    if (ex != null) SettingsStore.Log("FATAL: " + ex.ToString());
                }
                catch { }
            };

            _sharedEngine = new PowerEngine();
            _sharedGuard = new ProcessGuard();

            MainForm form = new MainForm(_sharedEngine, _sharedGuard, startMinimized);
            Application.Run(form);

            try
            {
                if (_sharedGuard != null) _sharedGuard.ReleaseAll();
                if (_sharedEngine != null) _sharedEngine.RestoreOriginalSettings();
            }
            catch { }

            if (_mutex != null)
            {
                _mutex.ReleaseMutex();
                _mutex.Dispose();
            }
        }
    }
}

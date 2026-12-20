using System;
using System.IO;
using System.Threading;
using System.Windows;
using GeminiPet.Core;
using GeminiPet.UI;

namespace GeminiPet
{
    public static class Program
    {
        private static Mutex? _mutex;

        [STAThread]
        public static void Main(string[] args)
        {
            string baseDir = AppPaths.ResolveBaseDir();
            string logPath = Path.Combine(baseDir, "last_error.log");
            try
            {
                _mutex = new Mutex(true, "Local\\GeminiPet_ZipZipPipe_SingleInstance", out bool createdNew);
                if (!createdNew)
                {
                    return;
                }

                var app = new Application
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown
                };
                app.DispatcherUnhandledException += (_, e) =>
                {
                    try { File.WriteAllText(logPath, e.Exception.ToString()); } catch { }
                    e.Handled = true;
                };
                var win = new PetWindow();
                win.Show();
                app.Run();
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(logPath, ex.ToString()); } catch { }
            }
        }
    }
}

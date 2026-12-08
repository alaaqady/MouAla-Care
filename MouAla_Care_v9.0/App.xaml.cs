using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace MouAlaCare
{
    public partial class App : Application
    {
        private static Mutex _singleInstanceMutex;
        public static EventWaitHandle ShowWindowSignal { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Local\\MouAlaCare_SingleInstanceMutex", out createdNew);

            if (!createdNew)
            {
                try
                {
                    using (var ev = EventWaitHandle.OpenExisting("Local\\MouAlaCare_ShowWindowSignal"))
                    {
                        ev.Set();
                    }
                }
                catch { }
                Shutdown();
                return;
            }

            try
            {
                ShowWindowSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\MouAlaCare_ShowWindowSignal");
            }
            catch { }

            base.OnStartup(e);

            // SECURITY/RELIABILITY: log full details (stack trace) but never show raw exception text to the user.
            this.DispatcherUnhandledException += (s, ex) =>
            {
                LogError("UI thread", ex.Exception);
                MessageBox.Show(
                    "An unexpected error occurred. Details were saved to error.log.\n\n" +
                    "حدث خطأ غير متوقع. تم حفظ التفاصيل في error.log.",
                    "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Error);
                ex.Handled = true;
            };

            // Errors on background threads (ContinueWith, Task.Run) were previously lost silently
            AppDomain.CurrentDomain.UnhandledException += (s, ex) =>
                LogError("Background thread", ex.ExceptionObject as Exception ?? new Exception(Convert.ToString(ex.ExceptionObject)));
            TaskScheduler.UnobservedTaskException += (s, ex) =>
            {
                LogError("Unobserved task", ex.Exception);
                ex.SetObserved();
            };
        }

        // Writes to %LOCALAPPDATA%\MouAlaCare\error.log, rotating at 1 MB so it cannot grow without bound
        public static void LogError(string context, Exception ex)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MouAlaCare");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "error.log");
                try
                {
                    if (File.Exists(file) && new FileInfo(file).Length > 1024 * 1024)
                        File.Move(file, file + ".old", true);
                }
                catch { }
                File.AppendAllText(file,
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + context + Environment.NewLine +
                    (ex == null ? "(no exception object)" : ex.ToString()) + Environment.NewLine);
            }
            catch { }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { ShowWindowSignal?.Dispose(); } catch { }
            try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
            try { _singleInstanceMutex?.Dispose(); } catch { }
            base.OnExit(e);
        }
    }
}

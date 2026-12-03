using System;
using System.IO;
using System.Threading;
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

            this.DispatcherUnhandledException += (s, ex) =>
            {
                try
                {
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MouAlaCare");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "error.log"),
                        "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + ex.Exception + Environment.NewLine);
                }
                catch { }
                MessageBox.Show("Unexpected error: " + ex.Exception.Message, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Error);
                ex.Handled = true;
            };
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

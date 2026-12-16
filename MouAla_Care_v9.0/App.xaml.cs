using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace MouAlaCare
{
    public partial class App : Application
    {
        private static Mutex _singleInstanceMutex;
        public static EventWaitHandle ShowWindowSignal { get; private set; }

        private static MutexSecurity BuildAdminMutexSecurity()
        {
            var sec = new MutexSecurity();
            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            sec.AddAccessRule(new MutexAccessRule(systemSid, MutexRights.FullControl, AccessControlType.Allow));
            sec.AddAccessRule(new MutexAccessRule(adminsSid, MutexRights.FullControl, AccessControlType.Allow));
            return sec;
        }

        private static EventWaitHandleSecurity BuildAdminEventSecurity()
        {
            var sec = new EventWaitHandleSecurity();
            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            sec.AddAccessRule(new EventWaitHandleAccessRule(systemSid, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            sec.AddAccessRule(new EventWaitHandleAccessRule(adminsSid, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            return sec;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            bool createdNew = true;
            try
            {
                _singleInstanceMutex = MutexAcl.Create(true, "Local\\MouAlaCare_SingleInstanceMutex", out createdNew, BuildAdminMutexSecurity());
            }
            catch (UnauthorizedAccessException)
            {
                // Defense against local DoS if an unprivileged process pre-created the mutex name.
                createdNew = true;
                _singleInstanceMutex = null;
            }
            catch
            {
                createdNew = true;
                _singleInstanceMutex = null;
            }

            if (!createdNew)
            {
                try
                {
                    if (EventWaitHandleAcl.TryOpenExisting("Local\\MouAlaCare_ShowWindowSignal", EventWaitHandleRights.Modify, out var ev))
                    {
                        using (ev) { ev.Set(); }
                    }
                }
                catch { }
                Shutdown();
                return;
            }

            try
            {
                ShowWindowSignal = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, "Local\\MouAlaCare_ShowWindowSignal", out _, BuildAdminEventSecurity());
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

        private static readonly Regex ProductKeyRegex = new Regex(@"\b[A-Z0-9]{5}(?:-[A-Z0-9]{5}){4}\b", RegexOptions.Compiled);
        private static readonly Regex PrivateKeyLineRegex = new Regex(@"(PrivateKey\s*=\s*)([^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // SECURITY (v9.4.0): Redact Windows product keys and PrivateKey values before persisting diagnostics
        public static string SanitizeLogText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = ProductKeyRegex.Replace(text, "XXXXX-XXXXX-XXXXX-XXXXX-[REDACTED]");
            s = PrivateKeyLineRegex.Replace(s, "$1[REDACTED]");
            return s;
        }

        // Writes to active data directory (error.log), rotating at 1 MB so it cannot grow without bound
        public static void LogError(string context, Exception ex)
        {
            try
            {
                string dir = MouAlaCare.Services.SystemEngine.GetDataDirectory();
                if (MouAlaCare.Services.SystemEngine.HasReparsePointInExistingPath(dir)) return;
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "error.log");
                if (MouAlaCare.Services.SystemEngine.IsReparsePoint(file)) return;
                try
                {
                    if (File.Exists(file) && new FileInfo(file).Length > 1024 * 1024)
                        File.Move(file, file + ".old", true);
                }
                catch { }
                string body = SanitizeLogText(ex == null ? "(no exception object)" : ex.ToString());
                File.AppendAllText(file,
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + SanitizeLogText(context) + Environment.NewLine +
                    body + Environment.NewLine);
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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using MouAlaCare.Controls;
using MouAlaCare.Models;
using MouAlaCare.Services;

namespace MouAlaCare
{
    public partial class MainWindow : Window
    {
        private AppSettings _settings;
        private bool _coffeeAwake = false;
        private string _currentPage = "home";
        private readonly Dictionary<string, Button> _navButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Border> _navIndicators = new Dictionary<string, Border>();
        private bool _logDrawerOpen = false;
        private int _logEntryCount = 0;
        private readonly DispatcherTimer _telemetryTimer;
        private bool _isPolling = false;
        private CancellationTokenSource _signalCts;

        private HealthThermometerControl _homeHealth;
        private TextBlock _homeCpuVal, _homeCpuSub, _homeRamVal, _homeRamSub, _homeDiskVal, _homeDiskSub, _homeOsVal, _homeOsSub, _homeGpuVal, _homeGpuSub;
        private ProgressBar _homeCpuBar, _homeRamBar, _homeDiskBar, _homeGpuBar;
        private DataGrid _homeFindingsGrid;
        private List<HealthFinding> _lastFindings = new List<HealthFinding>();
        private int? _lastScore;
        private HardwareSnapshot _lastSnap;
        private PcIdentitySummary _cachedIdentity;
        private readonly List<string> _sessionLog = new List<string>();

        private class SidebarItem
        {
            public string Key, Icon, En, Ar;
            public string[] SubPages;
        }

        // 6 Focused IT Pro Sections (Lean Edition)
        private readonly SidebarItem[] _sidebarItems =
        {
            new SidebarItem { Key = "home",         Icon = "\uE80F", En = "Home & Health",      Ar = "الرئيسية والصحة",      SubPages = new[] { "home" } },
            new SidebarItem { Key = "printers",     Icon = "\uE749", En = "Printers & Scan",    Ar = "الطابعات والسكانر",    SubPages = new[] { "printers" } },
            new SidebarItem { Key = "network",      Icon = "\uE774", En = "Network & Security", Ar = "الشبكة والأمان",       SubPages = new[] { "network", "security" } },
            new SidebarItem { Key = "repair",       Icon = "\uE90F", En = "Repair & Cleanup",   Ar = "الإصلاح والصيانة",     SubPages = new[] { "repair", "cleanup", "smart", "tweaks" } },
            new SidebarItem { Key = "apps",         Icon = "\uE71D", En = "Drivers & Apps",     Ar = "التعريفات والبرامج",   SubPages = new[] { "apps", "drivers" } },
            new SidebarItem { Key = "license",      Icon = "\uE713", En = "License & Settings", Ar = "التراخيص والإعدادات",  SubPages = new[] { "license", "settings" } }
        };

        public MainWindow()
        {
            _settings = SystemEngine.LoadSettings();
            InitializeComponent();
            FitWindowToWorkArea();
            SourceInitialized += (s, e) =>
            {
                ApplyWindowDwmStyling();
                FitWindowToWorkArea();
                UpdateMaximizedChromeInset();
            };
            Loaded += (s, e) =>
            {
                FitWindowToWorkArea();
                UpdateMaximizedChromeInset();
                UpdateResponsiveLayout();
            };
            StateChanged += (s, e) =>
            {
                if (MaxBtn != null) MaxBtn.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
                UpdateMaximizedChromeInset();
                UpdateResponsiveLayout();
            };
            SizeChanged += (s, e) => UpdateResponsiveLayout();
            ApplyThemeAndAccent();
            this.FlowDirection = _settings.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            UpdateHeaderLabels();
            StartSingleInstanceListener();
            BuildSidebar();
            ShowPage("home");
            UpdateTitleVersionBadge();
            Log(L($"MouAla Care v{SystemEngine.AppVersion} IT Pro started.", $"تم تشغيل MouAla Care v{SystemEngine.AppVersion} IT Pro بنجاح."));

            this.Closed += (s, e) =>
            {
                try { _telemetryTimer?.Stop(); } catch { }
                try { _repairCts?.Cancel(); } catch { }
                try { _signalCts?.Cancel(); } catch { }
                if (_coffeeAwake) SystemEngine.SetCoffeeAwake(false);
            };

            // Lightweight 5-second telemetry polling with re-entrancy lock
            _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _telemetryTimer.Tick += async (s, e) =>
            {
                // PERF: no point sampling CPU/RAM/disk while nobody can see it
                if (WindowState == WindowState.Minimized || !IsVisible) return;
                await PollHardwareAsync();
            };
            _telemetryTimer.Start();
            _ = PollHardwareAsync();
            _ = RunHealthScanAsync(showOverlay: false);
        }

        private void StartSingleInstanceListener()
        {
            if (App.ShowWindowSignal == null) return;
            _signalCts = new CancellationTokenSource();
            var ct = _signalCts.Token;
            Task.Run(() =>
            {
                var handles = new WaitHandle[] { App.ShowWindowSignal, ct.WaitHandle };
                while (!ct.IsCancellationRequested)
                {
                    int idx = WaitHandle.WaitAny(handles);
                    if (idx == 0)
                    {
                        Dispatcher.Invoke(() =>
                        {
                            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                            Show();
                            Activate();
                            Topmost = true;
                            Topmost = false;
                            Focus();
                        });
                    }
                    else break;
                }
            });
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && e.Key == Key.K)
            {
                e.Handled = true;
                OpenQuickCommandWindow();
            }
            else if (e.Key == Key.F5 || ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && e.Key == Key.R))
            {
                e.Handled = true;
                ShowPage(_currentPage);   // rebuilds the page and reloads its data
            }
        }

        private string L(string en, string ar) => _settings.IsArabic ? ar : en;

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private void ApplyWindowDwmStyling()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                int dark = _settings.IsDarkTheme ? 1 : 0;
                DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
                int cornerPref = 2; // DWMWCP_ROUND (Windows 11 native rounded corners)
                DwmSetWindowAttribute(hwnd, 33, ref cornerPref, sizeof(int));
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        private Rect GetCurrentMonitorWorkAreaDip()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    IntPtr hMon = MonitorFromWindow(hwnd, 2); // MONITOR_DEFAULTTONEAREST
                    if (hMon != IntPtr.Zero)
                    {
                        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                        if (GetMonitorInfo(hMon, ref mi))
                        {
                            var dpi = VisualTreeHelper.GetDpi(this);
                            double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                            double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
                            double w = (mi.rcWork.Right - mi.rcWork.Left) / sx;
                            double h = (mi.rcWork.Bottom - mi.rcWork.Top) / sy;
                            if (w >= 320 && h >= 240)
                                return new Rect(mi.rcWork.Left / sx, mi.rcWork.Top / sy, w, h);
                        }
                    }
                }
            }
            catch { }
            return SystemParameters.WorkArea;
        }

        private void FitWindowToWorkArea()
        {
            if (WindowState == WindowState.Maximized) return;
            try
            {
                Rect work = GetCurrentMonitorWorkAreaDip();
                if (work.Width < 320 || work.Height < 240) return;

                var fitted = SystemEngine.ComputeFittedWindowBounds(
                    work.Left, work.Top, work.Width, work.Height,
                    desiredWidth: 1220, desiredHeight: 740,
                    desiredMinWidth: 820, desiredMinHeight: 520,
                    margin: 12);

                MinWidth = fitted.MinWidth;
                MinHeight = fitted.MinHeight;
                Width = fitted.Width;
                Height = fitted.Height;
                Left = fitted.Left;
                Top = fitted.Top;
            }
            catch { }
        }

        private void UpdateMaximizedChromeInset()
        {
            if (RootChromeBorder == null) return;
            if (WindowState == WindowState.Maximized)
            {
                double inset = 7.0;
                try
                {
                    // SM_CXSIZEFRAME (32) + SM_CXPADDEDBORDER (92) equals the exact Win10/11 maximized frame overshoot
                    int pxFrame = GetSystemMetrics(32) + GetSystemMetrics(92);
                    var dpi = VisualTreeHelper.GetDpi(this);
                    double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                    if (pxFrame > 0)
                        inset = Math.Max(6.0, Math.Min(12.0, Math.Ceiling(pxFrame / sx)));
                }
                catch { }
                RootChromeBorder.Padding = new Thickness(inset);
                RootChromeBorder.BorderThickness = new Thickness(0);
            }
            else
            {
                RootChromeBorder.Padding = new Thickness(0);
                RootChromeBorder.BorderThickness = new Thickness(1);
            }
        }

        private void UpdateResponsiveLayout()
        {
            double w = ActualWidth > 0 ? ActualWidth : Width;
            if (SidebarCol != null)
                SidebarCol.Width = new GridLength(w < 1040 ? 196 : 224);
            if (TopTelemetryPill != null)
                TopTelemetryPill.Visibility = w < 940 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void UpdateTitleVersionBadge()
        {
            bool portable = SystemEngine.IsPortableMode;
            string portableSuffix = portable ? " • Portable" : "";
            Title = $"MouAla Care v{SystemEngine.AppVersion} - IT & Network Pro{portableSuffix}";
            if (TitleVersionTxt != null)
                TitleVersionTxt.Text = portable
                    ? $"v{SystemEngine.AppVersion} • Portable"
                    : $"v{SystemEngine.AppVersion}";
        }

        private void UpdateHeaderLabels()
        {
            AdminBadgeTxt.Text = L("Administrator Active", "يعمل بصلاحيات المسؤول");
            ThemeBtn.Content = _settings.IsDarkTheme ? L("Light", "فاتح") : L("Dark", "داكن");
            if (LogDrawerTitleTxt != null)
                LogDrawerTitleTxt.Text = L("Session Activity Log", "سجل نشاط الجلسة");
            if (CopyLogBtn != null)
                CopyLogBtn.Content = L("Copy", "نسخ");
            if (ClearLogBtn != null)
                ClearLogBtn.Content = L("Clear", "مسح");
            UpdateLogToggleLabel();
        }

        private void UpdateLogToggleLabel()
        {
            if (LogToggleBtn == null) return;
            string arrow = _logDrawerOpen ? "▾" : "▴";
            LogToggleBtn.Content = _settings.IsArabic
                ? $"{arrow} السجل ({_logEntryCount})"
                : $"{arrow} Log ({_logEntryCount})";
        }

        private void LogToggleBtn_Click(object sender, RoutedEventArgs e)
        {
            _logDrawerOpen = !_logDrawerOpen;
            if (LogDrawerBorder != null)
                LogDrawerBorder.Visibility = _logDrawerOpen ? Visibility.Visible : Visibility.Collapsed;
            UpdateLogToggleLabel();
            if (_logDrawerOpen && LogBox != null)
                LogBox.ScrollToEnd();
        }

        private void CopyLogBtn_Click(object sender, RoutedEventArgs e)
        {
            if (LogBox == null || string.IsNullOrWhiteSpace(LogBox.Text)) return;
            try
            {
                Clipboard.SetText(LogBox.Text);
                ShowToast(L("Session log copied.", "تم نسخ سجل الجلسة للحافظة."));
            }
            catch { }
        }

        private void ClearLogBtn_Click(object sender, RoutedEventArgs e)
        {
            LogBox?.Clear();
            _logEntryCount = 0;
            UpdateLogToggleLabel();
        }

        private void Log(string msg)
        {
            string stamped = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            // Session log feeds the client report, so keep the most recent 5000 entries
            lock (_sessionLog)
            {
                _sessionLog.Add(stamped);
                if (_sessionLog.Count > 5000) _sessionLog.RemoveRange(0, _sessionLog.Count - 5000);
            }
            // PERF: BeginInvoke so a background thread never waits for the UI thread
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _logEntryCount++;
                UpdateLogToggleLabel();
                LogBox.AppendText(stamped + Environment.NewLine);
                // Keep the on-screen log to about 300 lines
                int excess = LogBox.LineCount - 300;
                if (excess > 0)
                {
                    int cut = LogBox.GetCharacterIndexFromLineIndex(excess);
                    if (cut > 0) { LogBox.Select(0, cut); LogBox.SelectedText = ""; }
                }
                LogBox.ScrollToEnd();
            }));
        }

        private static SolidColorBrush MakeFrozenBrush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private void ApplyThemeAndAccent()
        {
            var res = Application.Current.Resources;
            if (_settings.IsDarkTheme)
            {
                res["BgBrush"] = MakeFrozenBrush("#0B0D12");
                res["SideBrush"] = MakeFrozenBrush("#10131A");
                res["CardBrush"] = MakeFrozenBrush("#161A23");
                res["Panel2Brush"] = MakeFrozenBrush("#1C212C");
                res["HoverBrush"] = MakeFrozenBrush("#262D3B");
                res["SelectionBrush"] = MakeFrozenBrush("#16384A");
                res["BorderBrushSoft"] = MakeFrozenBrush("#262D3B");
                res["ForeBrush"] = MakeFrozenBrush("#EEF2F8");
                res["MutedBrush"] = MakeFrozenBrush("#8A94A8");
                res["OnAccentBrush"] = MakeFrozenBrush("#04141A");
                res["GoodBrush"] = MakeFrozenBrush("#34D399");
                res["WarnBrush"] = MakeFrozenBrush("#FBBF24");
                res["BadBrush"] = MakeFrozenBrush("#F87171");
            }
            else
            {
                res["BgBrush"] = MakeFrozenBrush("#F5F7FA");
                res["SideBrush"] = MakeFrozenBrush("#EDF1F6");
                res["CardBrush"] = MakeFrozenBrush("#FFFFFF");
                res["Panel2Brush"] = MakeFrozenBrush("#F8FAFC");
                res["HoverBrush"] = MakeFrozenBrush("#E7ECF3");
                res["SelectionBrush"] = MakeFrozenBrush("#D5F3EE");
                res["BorderBrushSoft"] = MakeFrozenBrush("#DDE3EC");
                res["ForeBrush"] = MakeFrozenBrush("#0F172A");
                res["MutedBrush"] = MakeFrozenBrush("#566173");
                res["OnAccentBrush"] = MakeFrozenBrush("#FFFFFF");
                res["GoodBrush"] = MakeFrozenBrush("#15803D");
                res["WarnBrush"] = MakeFrozenBrush("#B45309");
                res["BadBrush"] = MakeFrozenBrush("#B91C1C");
            }

            // Accent palette (v10 redesign): Cyan is the new default; the others stay selectable.
            string hex = (_settings.IsDarkTheme, _settings.AccentColor) switch
            {
                (true,  "Violet")  => "#A78BFA",
                (false, "Violet")  => "#6D28D9",
                (true,  "Emerald") => "#34D399",
                (false, "Emerald") => "#047857",
                (true,  "Orange")  => "#FB923C",
                (false, "Orange")  => "#C2410C",
                (true,  _)         => "#22D3EE",
                (false, _)         => "#0E7490"
            };
            res["AccentBrush"] = MakeFrozenBrush(hex);
            ApplyWindowDwmStyling();
        }

        private void MinBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void MaxBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        private async Task<bool> ResolveOrRouteDependencyAsync(string dependencyKey)
        {
            if (!ExternalDependencyRouter.TryGetSpec(dependencyKey, out var spec))
                return false;

            bool ar = _settings.IsArabic;
            string depName = ar ? spec.DisplayNameAr : spec.DisplayNameEn;

            if (string.Equals(spec.Key, "winget", StringComparison.OrdinalIgnoreCase))
                return await EnsureWingetReadyInteractiveAsync();

            if (!string.IsNullOrWhiteSpace(spec.NativeToolExe))
            {
                string nativePath = SystemEngine.ResolveSystemExe(spec.NativeToolExe);
                if (!string.IsNullOrWhiteSpace(nativePath))
                {
                    SystemEngine.RunTool(spec.NativeToolExe, spec.NativeToolArgs);
                    return true;
                }
            }

            string prompt = ar
                ? $"الأداة الخارجية ({depName}) غير مثبّتة على هذا الجهاز.\n\n• نعم (Yes) = تثبيتها تلقائياً عبر Winget\n• لا (No) = فتح صفحة التحميل الرسمية\n• إلغاء (Cancel) = فتح التبويب المعني"
                : $"External dependency ({depName}) is not installed.\n\n• Yes = Auto-install via Winget\n• No = Open official download page\n• Cancel = Open relevant tab";

            var ans = MessageBox.Show(prompt, "MouAla Care", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (ans == MessageBoxResult.Yes)
            {
                if (!await EnsureWingetReadyInteractiveAsync())
                    return false;
                ExternalDependencyRouter.InstallViaWingetConsole(SystemEngine.ResolveSystemExe("winget.exe"), spec);
                return true;
            }
            if (ans == MessageBoxResult.No && !string.IsNullOrWhiteSpace(spec.FallbackUri))
            {
                ExternalDependencyRouter.OpenFallbackUriNonElevated(spec.FallbackUri);
                return true;
            }
            if (!string.IsNullOrWhiteSpace(spec.NavPageKey))
                ShowPage(spec.NavPageKey);
            return false;
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
        private void TopCmdBtn_Click(object sender, RoutedEventArgs e) => OpenQuickCommandWindow();

        private void LangBtn_Click(object sender, RoutedEventArgs e)
        {
            _settings.IsArabic = !_settings.IsArabic;
            SystemEngine.SaveSettings(_settings);
            this.FlowDirection = _settings.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            UpdateHeaderLabels();
            BuildSidebar();
            ShowPage(_currentPage);
        }

        private void ThemeBtn_Click(object sender, RoutedEventArgs e)
        {
            _settings.IsDarkTheme = !_settings.IsDarkTheme;
            SystemEngine.SaveSettings(_settings);
            ApplyThemeAndAccent();
            UpdateHeaderLabels();
            BuildSidebar();
            ShowPage(_currentPage);
        }

        private bool Confirm(string msg)
        {
            return MessageBox.Show(msg, L("Confirm Action", "تأكيد العملية"), MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        private string PromptInputDialog(string title, string prompt, string defaultValue, string okLabel = null)
        {
            var dlg = new Window
            {
                Title = title,
                Width = 460,
                Height = 195,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this.IsVisible ? this : null,
                ResizeMode = ResizeMode.NoResize,
                FlowDirection = this.FlowDirection,
                Background = (Brush)FindResource("CardBrush"),
                Foreground = (Brush)FindResource("ForeBrush")
            };
            string result = null;
            var sp = new StackPanel { Margin = new Thickness(16) };
            sp.Children.Add(new TextBlock { Text = prompt, Foreground = (Brush)FindResource("ForeBrush"), FontSize = 13, Margin = new Thickness(0, 0, 0, 10) });
            var tb = new TextBox { Style = (Style)FindResource("McTextBox"), Text = defaultValue, Margin = new Thickness(0, 0, 0, 14) };
            sp.Children.Add(tb);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var okBtn = MakeBtn(okLabel ?? L("OK", "موافق"), title, "safe", () => { result = tb.Text; dlg.DialogResult = true; }, true, 125);
            var cancelBtn = MakeBtn(L("Cancel", "إلغاء"), title, "safe", () => { dlg.DialogResult = false; }, false, 105);
            btnRow.Children.Add(okBtn);
            btnRow.Children.Add(cancelBtn);
            sp.Children.Add(btnRow);

            dlg.Content = sp;
            dlg.Loaded += (s, e) => { tb.Focus(); tb.SelectAll(); };
            return dlg.ShowDialog() == true ? result : null;
        }

        private void ToggleCoffeeAwake()
        {
            _coffeeAwake = !_coffeeAwake;
            bool ok = SystemEngine.SetCoffeeAwake(_coffeeAwake);
            string msg = ok
                ? L($"Coffee Awake (Keep PC Awake): {(_coffeeAwake ? "ON" : "OFF")}", $"وضع منع النوم (Coffee Awake): {(_coffeeAwake ? "مفعّل" : "متوقف")}")
                : L("Failed to update execution state.", "تعذّر تحديث حالة منع النوم.");
            Log(msg);
            if (_currentPage == "settings") ShowPage("settings");
        }

        private async Task QuickClearPrintSpoolerAsync()
        {
            if (!Confirm(L("Stop Print Spooler, clear stuck print jobs, and restart the service?",
                           "إيقاف خدمة الطابعات وحذف المهام العالقة وإعادة تشغيلها الآن؟")))
                return;
            bool ar = _settings.IsArabic;
            string msg = await RunWithLoadingAsync(
                L("Clearing Print Spooler queue...", "جاري تنظيف طابور الطباعة..."),
                () => Task.Run(() => ItEngineerEngine.ClearPrintSpoolerQueue(ar)));
            Log(msg);
            ShowToast(msg, durationMs: 4500);
        }

        private async Task QuickCopyPcIdentityAsync()
        {
            bool ar = _settings.IsArabic;
            var id = await Task.Run(() => ItEngineerEngine.GetPcIdentitySummary(ar));
            if (id == null)
            {
                ShowToast(L("Could not read PC identity.", "تعذر قراءة بيانات الجهاز."), isError: true);
                return;
            }
            string text =
                $"PC: {id.ComputerName} | {(id.IsDomainJoined ? "Domain" : "Workgroup")}: {id.DomainOrWorkgroup} | IP: {id.PrimaryIp} | MAC: {id.EthernetMac}";
            try
            {
                Clipboard.SetText(text);
                Log("Copied PC identity: " + text);
                ShowToast(L("PC Identity copied to clipboard.", "تم نسخ هوية الجهاز (الاسم/IP/MAC) إلى الحافظة."));
            }
            catch (Exception ex)
            {
                ShowToast(ex.Message, isError: true);
            }
        }

        private async Task QuickApplyDnsPresetAsync(string label, string dns1, string dns2)
        {
            if (string.IsNullOrWhiteSpace(dns1) || string.IsNullOrWhiteSpace(dns2))
            {
                if (!Confirm(L("Reset DNS to Automatic (DHCP) on all active network adapters?",
                               "إعادة DNS للوضع التلقائي (DHCP) على جميع كروت الشبكة النشطة؟")))
                    return;
                await ResetDnsAsync(null);
                return;
            }
            await ApplyDnsAsync(dns1, dns2, null);
        }

        private async Task QuickWingetUpgradeAllAsync()
        {
            if (!await EnsureWingetReadyInteractiveAsync()) return;
            if (Confirm(L("Upgrade all installed apps via Winget?", "تحديث كل البرامج عبر Winget؟")))
                SystemEngine.RunConsoleTool("winget.exe", new[] { "upgrade", "--all", "--accept-package-agreements", "--accept-source-agreements" }, "Winget Upgrade All");
        }

        private void QuickTogglePortableMode()
        {
            bool target = !SystemEngine.IsPortableMode;
            string prompt = target
                ? L("Enable USB Portable Mode (portable.flag) beside MouAla_Care.exe?",
                    "تفعيل وضع الفلاشة المحمول (portable.flag) بجانب MouAla_Care.exe؟")
                : L("Disable USB Portable Mode and return to standard AppData storage?",
                    "إيقاف وضع الفلاشة المحمول والعودة للتخزين القياسي؟");
            if (!Confirm(prompt)) return;

            var res = SystemEngine.SetPortableMode(target, _settings.IsArabic, null, _settings);
            Log(res.Message.Replace("\n", " | "));
            UpdateTitleVersionBadge();
            ShowToast(res.Message, isError: !res.Success, durationMs: 4500);
        }

        private void OpenQuickCommandWindow()
        {
            var win = new Window
            {
                Title = L("Quick Command Launcher (Ctrl+K)", "مشغّل الأوامر السريع (Ctrl+K)"),
                Width = 600,
                Height = 490,
                MinWidth = 480,
                MinHeight = 360,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                FlowDirection = this.FlowDirection,
                Background = (Brush)FindResource("BgBrush"),
                Foreground = (Brush)FindResource("ForeBrush")
            };
            win.SourceInitialized += (_, __) =>
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(win).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        int darkVal = _settings.IsDarkTheme ? 1 : 0;
                        DwmSetWindowAttribute(hwnd, 20, ref darkVal, sizeof(int));
                        int roundVal = 2;
                        DwmSetWindowAttribute(hwnd, 33, ref roundVal, sizeof(int));
                    }
                }
                catch { }
            };

            string catAction = L("Action", "إجراء");
            string catWin = L("Windows", "ويندوز");
            string catNav = L("Navigate", "تنقل");

            var actions = new (string Category, string Kind, string Label, string Keywords, Action Act)[]
            {
                // Instant IT Actions
                (catAction, "action", L("Quick Boost & Clean (RAM / Standby / Cache / CPU)", "تنظيف وتسريع فوري (الرام / الكاش / المعالج)"),
                    "boost speed ram memory cpu clean cache standby تسريع رام معالج تنظيف سريع بطيء", () => _ = RunQuickBoostInteractiveAsync()),
                (catAction, "action", L("Virtual Memory (Pagefile) Advisor", "فحص الذاكرة الافتراضية (Pagefile)"),
                    "ram virtual pagefile swap memory sysdm رام ذاكرة افتراضية", () => _ = OpenVirtualMemoryAdvisorAsync()),
                (catAction, "action", L("Clear Print Spooler Queue", "تنظيف طابور الطباعة العالق"),
                    "printer print spooler queue stuck طابعة طباعة طابور علق سبولر", () => _ = QuickClearPrintSpoolerAsync()),
                (catAction, "action", L("Copy PC Identity (Name / IP / MAC)", "نسخ هوية الجهاز للحافظة (الاسم / IP / MAC)"),
                    "copy pc info hostname ip mac domain workgroup نسخ هوية الجهاز ايبي ماك", () => _ = QuickCopyPcIdentityAsync()),
                (catAction, "action", L("Set DNS: Cloudflare (1.1.1.1)", "تفعيل DNS: Cloudflare (1.1.1.1)"),
                    "dns cloudflare 1.1.1.1 network net نت شبكة", () => _ = QuickApplyDnsPresetAsync("Cloudflare DNS (1.1.1.1)", "1.1.1.1", "1.0.0.1")),
                (catAction, "action", L("Set DNS: Google (8.8.8.8)", "تفعيل DNS: Google (8.8.8.8)"),
                    "dns google 8.8.8.8 network net نت شبكة", () => _ = QuickApplyDnsPresetAsync("Google DNS (8.8.8.8)", "8.8.8.8", "8.8.4.4")),
                (catAction, "action", L("Reset DNS to Automatic (DHCP)", "إعادة DNS إلى التلقائي (DHCP)"),
                    "dns dhcp auto reset network نت تلقائي", () => _ = QuickApplyDnsPresetAsync("Automatic DHCP DNS", null, null)),
                (catAction, "action", L("Winget Upgrade All Apps", "تحديث كل البرامج (Winget Upgrade All)"),
                    "winget upgrade update all apps برامج تحديث", () => _ = QuickWingetUpgradeAllAsync()),
                (catAction, "action", L("Auto-Install / Repair Winget", "تثبيت / إصلاح Winget تلقائياً"),
                    "winget install repair app installer bootstrap وينجيت تثبيت اصلاح", () => _ = EnsureWingetReadyInteractiveAsync()),
                (catAction, "action", L("Run Health Scan Now", "تشغيل فحص صحة الجهاز الآن"),
                    "health scan audit check فحص صحة تشخيص", () => _ = RunHealthScanAsync(showOverlay: true)),
                (catAction, "action", L("Create System Restore Point Now", "إنشاء نقطة استعادة للنظام الآن"),
                    "restore point backup نقطة استعادة", () => _ = CreateRestorePointInteractiveAsync()),
                (catAction, "action", L("Export Full System Report (HTML)", "تصدير تقرير النظام الشامل (HTML)"),
                    "report html export save تقرير تصدير", () => _ = ExportSystemHtmlReportAsync()),
                (catAction, "action", L("Toggle USB Portable Mode (portable.flag)", "تبديل وضع الفلاشة المحمول (Portable Mode)"),
                    "portable usb flag فلاشة محمول", () => QuickTogglePortableMode()),
                (catAction, "action", L("Toggle Coffee Awake", "تبديل وضع منع النوم (Coffee Awake)"),
                    "coffee awake sleep screen نوم شاشة", () => ToggleCoffeeAwake()),
                (catAction, "action", L("Toggle Dark / Light Theme", "تبديل المظهر (داكن / فاتح)"),
                    "theme dark light mode مظهر داكن فاتح ثيم", () => ThemeBtn_Click(this, new RoutedEventArgs())),
                (catAction, "action", L("Switch Language (Arabic / English)", "تبديل اللغة (عربي / إنجليزي)"),
                    "language arabic english عربي انجليزي لغة", () => LangBtn_Click(this, new RoutedEventArgs())),
                (catAction, "action", L("Toggle Session Activity Log Drawer", "فتح / إغلاق درج سجل الجلسة"),
                    "log drawer activity history سجل الجلسة", () => LogToggleBtn_Click(this, new RoutedEventArgs())),

                // Windows Administrative Tools
                (catWin, "win", L("Device Manager (devmgmt.msc)", "إدارة الأجهزة (devmgmt.msc)"),
                    "device manager drivers devmgmt ادارة الاجهزة تعريفات", () => SystemEngine.RunTool("devmgmt.msc")),
                (catWin, "win", L("Windows Services (services.msc)", "الخدمات (services.msc)"),
                    "services msc خدمة خدمات", () => SystemEngine.RunTool("services.msc")),
                (catWin, "win", L("Disk Management (diskmgmt.msc)", "إدارة الأقراص (diskmgmt.msc)"),
                    "disk management partitions diskmgmt اقراص هارد بارتيشن", () => SystemEngine.RunTool("diskmgmt.msc")),
                (catWin, "win", L("Event Viewer (eventvwr.msc)", "عارض الأحداث (eventvwr.msc)"),
                    "event viewer logs eventvwr احداث سجلات اخطاء", () => SystemEngine.RunTool("eventvwr.msc")),
                (catWin, "win", L("Network Connections (ncpa.cpl)", "اتصالات الشبكة (ncpa.cpl)"),
                    "network connections adapters ncpa ip كرت شبكة", () => SystemEngine.RunTool("ncpa.cpl")),
                (catWin, "win", L("Programs & Features (appwiz.cpl)", "إزالة البرامج (appwiz.cpl)"),
                    "programs features uninstall appwiz ازالة برامج", () => SystemEngine.RunTool("control.exe", "appwiz.cpl")),
                (catWin, "win", L("System Information (msinfo32)", "معلومات النظام (msinfo32)"),
                    "system information bios msinfo32 معلومات النظام مواصفات", () => SystemEngine.RunTool("msinfo32.exe")),
                (catWin, "win", L("Resource Monitor (resmon)", "مراقب الموارد (resmon)"),
                    "resource monitor cpu ram disk resmon مراقب الموارد", () => SystemEngine.RunTool("resmon.exe")),
                (catWin, "win", L("Task Manager (taskmgr)", "مدير المهام (taskmgr)"),
                    "task manager processes taskmgr مدير المهام", () => SystemEngine.RunTool("taskmgr.exe")),

                // App Navigation
                (catNav, "nav", L("Home & Health Dashboard", "الشاشة الرئيسية وفحص الصحة"),
                    "home dashboard health رئيسية صحة", () => ShowPage("home")),
                (catNav, "nav", L("Printers & Scanner Hub", "الطابعات والسكانر"),
                    "printers scan fax طابعات سكانر", () => ShowPage("printers")),
                (catNav, "nav", L("Network, DNS & Port Tester", "الشبكة وDNS وفحص البورتات"),
                    "network dns port ping شبكة بورتات", () => ShowPage("network")),
                (catNav, "nav", L("Security Audit (Admins / 4625 / Netstat)", "فحص الأمان (المسؤولون / 4625 / Netstat)"),
                    "security audit admins 4625 netstat امان اختراق", () => OpenSecurityAuditTab("admins")),
                (catNav, "nav", L("Live Repair (DISM / SFC) & Restore Points", "الإصلاح الحي (DISM/SFC) ونقاط الاستعادة"),
                    "repair dism sfc bsod اصلاح صيانة", () => ShowPage("repair")),
                (catNav, "nav", L("Smart Cleanup & Size Scanner", "التنظيف الذكي للملفات المؤقتة"),
                    "cleanup temp cache disk تنظيف مؤقتة", () => ShowPage("cleanup")),
                (catNav, "nav", L("Disk SMART Health", "فحص صحة الأقراص SMART"),
                    "smart disk ssd nvme health اقراص هارد", () => ShowPage("smart")),
                (catNav, "nav", L("WinUtil Tweaks (Chris Titus)", "تحسينات ويندوز (Chris Titus WinUtil)"),
                    "tweaks winutil titus privacy تحسينات", () => ShowPage("tweaks")),
                (catNav, "nav", L("Winget App Catalog (129 Apps)", "كتالوج البرامج المصنّف (129 برنامجاً)"),
                    "catalog winget apps store كتالوج برامج", () => { var w = new WingetCatalogWindow(_settings.IsArabic) { Owner = this }; w.ShowDialog(); }),
                (catNav, "nav", L("Apps & Winget Manager", "البرامج ومدير حزم Winget"),
                    "apps winget search install برامج", () => ShowPage("apps")),
                (catNav, "nav", L("Drivers Backup & WHQL Audit", "التعريفات والنسخ الاحتياطي"),
                    "drivers pnputil whql backup تعريفات", () => ShowPage("drivers")),
                (catNav, "nav", L("Windows & Office License / OEM Key", "التراخيص ومفتاح BIOS OEM"),
                    "license activation oem key slmgr تراخيص تفعيل", () => ShowPage("license"))
            };

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var box = new TextBox
            {
                Style = (Style)FindResource("McTextBox"),
                Height = 38,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 10),
                ToolTip = L("Type a command, Arabic or English keyword (e.g. spooler, dns, devmgmt, طباعة)...",
                            "اكتب أمراً أو كلمة بحث بالعربي أو الإنجليزي (مثل: طباعة، dns، spooler، devmgmt)...")
            };

            var listBorder = new Border
            {
                Background = (Brush)FindResource("CardBrush"),
                BorderBrush = (Brush)FindResource("BorderBrushSoft"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4)
            };

            var lb = new ListBox
            {
                Background = Brushes.Transparent,
                Foreground = (Brush)FindResource("ForeBrush"),
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(lb, ScrollBarVisibility.Disabled);
            listBorder.Child = lb;

            var footerDock = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var countTxt = new TextBlock
            {
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(countTxt, Dock.Right);
            var hintTxt = new TextBlock
            {
                Text = L("↑↓ Navigate  •  Enter Run  •  Esc Close", "↑↓ للتنقل  •  Enter للتنفيذ  •  Esc للإغلاق"),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            footerDock.Children.Add(countTxt);
            footerDock.Children.Add(hintTxt);

            void Fill(string q)
            {
                lb.Items.Clear();
                foreach (var a in actions)
                {
                    if (!SystemEngine.MatchesCommandQuery(a.Label, a.Category, a.Keywords, q))
                        continue;

                    var rowDock = new DockPanel { LastChildFill = true };
                    Brush pillFg = a.Kind == "action"
                        ? (Brush)FindResource("AccentBrush")
                        : (a.Kind == "win" ? (Brush)FindResource("GoodBrush") : (Brush)FindResource("MutedBrush"));

                    var pill = new Border
                    {
                        Background = (Brush)FindResource("Panel2Brush"),
                        BorderBrush = (Brush)FindResource("BorderBrushSoft"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(8, 2, 8, 2),
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = a.Category,
                            Foreground = pillFg,
                            FontSize = 11,
                            FontWeight = FontWeights.SemiBold
                        }
                    };
                    DockPanel.SetDock(pill, Dock.Right);
                    rowDock.Children.Add(pill);

                    rowDock.Children.Add(new TextBlock
                    {
                        Text = a.Label,
                        Foreground = (Brush)FindResource("ForeBrush"),
                        FontSize = 13,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });

                    lb.Items.Add(new ListBoxItem
                    {
                        Content = rowDock,
                        Tag = a.Act,
                        Padding = new Thickness(10, 8, 10, 8),
                        Margin = new Thickness(2, 1, 2, 1),
                        HorizontalContentAlignment = HorizontalAlignment.Stretch
                    });
                }

                if (lb.Items.Count > 0)
                    lb.SelectedIndex = 0;

                countTxt.Text = L($"{lb.Items.Count} commands", $"{lb.Items.Count} أمر");
            }

            void ExecuteSelected()
            {
                var target = lb.SelectedItem as ListBoxItem ?? (lb.Items.Count > 0 ? lb.Items[0] as ListBoxItem : null);
                if (target?.Tag is Action act)
                {
                    win.Close();
                    act();
                }
            }

            Fill("");
            box.TextChanged += (s, e) => Fill(box.Text);
            lb.MouseDoubleClick += (s, e) => ExecuteSelected();
            lb.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; ExecuteSelected(); }
                else if (e.Key == Key.Escape) { e.Handled = true; win.Close(); }
            };
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Down && lb.Items.Count > 0)
                {
                    e.Handled = true;
                    lb.SelectedIndex = (lb.SelectedIndex + 1) % lb.Items.Count;
                    lb.ScrollIntoView(lb.SelectedItem);
                }
                else if (e.Key == Key.Up && lb.Items.Count > 0)
                {
                    e.Handled = true;
                    lb.SelectedIndex = lb.SelectedIndex <= 0 ? lb.Items.Count - 1 : lb.SelectedIndex - 1;
                    lb.ScrollIntoView(lb.SelectedItem);
                }
                else if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    ExecuteSelected();
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    win.Close();
                }
            };

            Grid.SetRow(box, 0);
            Grid.SetRow(listBorder, 1);
            Grid.SetRow(footerDock, 2);
            root.Children.Add(box);
            root.Children.Add(listBorder);
            root.Children.Add(footerDock);

            win.Content = root;
            win.Loaded += (s, e) => box.Focus();
            win.ShowDialog();
        }

        private Button MakeBtn(string text, string tip, string risk, Action onClick, bool primary = false, double width = 225)
        {
            var btn = new Button
            {
                Content = text,
                Width = width,
                Height = 36,
                Style = (Style)FindResource(primary ? "McPrimaryButton" : risk == "danger" ? "McDangerButton" : risk == "confirm" ? "McWarnButton" : "McButton"),
                ToolTip = tip
            };
            btn.Click += (s, e) =>
            {
                try { onClick(); }
                catch (Exception ex) { Log("Error: " + ex.Message); MessageBox.Show(ex.Message, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Error); }
            };
            btn.MouseEnter += (s, e) =>
            {
                HintTxt.Text = "" + text + " — " + tip;
                HintRiskTxt.Text = risk == "danger" ? L("● SYSTEM CHANGE", "● يعدّل إعدادات النظام")
                                 : risk == "confirm" ? L("● CONFIRMS FIRST", "● يطلب موافقتك أولاً")
                                 : L("● SAFE / READ-ONLY", "● آمن تماماً");
                HintRiskTxt.Foreground = (Brush)FindResource(risk == "danger" ? "BadBrush" : risk == "confirm" ? "WarnBrush" : "GoodBrush");
            };
            return btn;
        }

        private Button MakeBtnAsync(string text, string tip, string risk, Func<Task> onClick, bool primary = false, double width = 225)
        {
            var btn = new Button
            {
                Content = text,
                Width = width,
                Height = 36,
                Style = (Style)FindResource(primary ? "McPrimaryButton" : risk == "danger" ? "McDangerButton" : risk == "confirm" ? "McWarnButton" : "McButton"),
                ToolTip = tip
            };
            btn.Click += async (s, e) =>
            {
                btn.IsEnabled = false;
                try
                {
                    await onClick();
                }
                catch (Exception ex)
                {
                    App.LogError("AsyncButton: " + text, ex);
                    Log("Error: " + ex.Message);
                    ShowToast(L("Operation failed: ", "فشلت العملية: ") + ex.Message, isError: true, durationMs: 4500);
                }
                finally
                {
                    btn.IsEnabled = true;
                }
            };
            btn.MouseEnter += (s, e) =>
            {
                HintTxt.Text = "" + text + " — " + tip;
                HintRiskTxt.Text = risk == "danger" ? L("● SYSTEM CHANGE", "● يعدّل إعدادات النظام")
                                 : risk == "confirm" ? L("● CONFIRMS FIRST", "● يطلب موافقتك أولاً")
                                 : L("● SAFE / READ-ONLY", "● آمن تماماً");
                HintRiskTxt.Foreground = (Brush)FindResource(risk == "danger" ? "BadBrush" : risk == "confirm" ? "WarnBrush" : "GoodBrush");
            };
            return btn;
        }

        private TextBlock MakeSectionHeader(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = (Brush)FindResource("ForeBrush"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 12, 0, 8)
            };
        }

        private void BuildSidebar()
        {
            SidebarPanel.Children.Clear();
            _navButtons.Clear();
            _navIndicators.Clear();

            SidebarPanel.Children.Add(new TextBlock
            {
                Text = L("WORKSPACE", "أقسام الدعم الفني"),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(18, 10, 12, 6)
            });

            foreach (var item in _sidebarItems)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                // Windows 11 3x18px vertical Accent Indicator Pill
                var pill = new Border
                {
                    Width = 3,
                    Height = 18,
                    CornerRadius = new CornerRadius(1.5),
                    Background = (Brush)FindResource("AccentBrush"),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Hidden
                };
                Grid.SetColumn(pill, 0);
                row.Children.Add(pill);

                var iconTxt = new TextBlock
                {
                    Text = item.Icon,
                    FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                    FontSize = 15,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                Grid.SetColumn(iconTxt, 1);
                row.Children.Add(iconTxt);

                var labelTxt = new TextBlock
                {
                    Text = L(item.En, item.Ar),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 0, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(labelTxt, 2);
                row.Children.Add(labelTxt);

                var btn = new Button
                {
                    Content = row,
                    Style = (Style)FindResource("SidebarBtn"),
                    Tag = item.Key
                };
                string key = item.Key;
                btn.Click += (s, e) => ShowPage(key);
                _navButtons[item.Key] = btn;
                _navIndicators[item.Key] = pill;
                SidebarPanel.Children.Add(btn);
            }
            HighlightSidebar();
        }

        private SidebarItem FindGroupForPage(string pageKey)
        {
            foreach (var it in _sidebarItems)
                if (it.SubPages.Contains(pageKey)) return it;
            return _sidebarItems[0];
        }

        private void HighlightSidebar()
        {
            var grp = FindGroupForPage(_currentPage);
            foreach (var kv in _navButtons)
            {
                bool active = kv.Key == grp.Key;
                kv.Value.Background = active ? (Brush)FindResource("Panel2Brush") : Brushes.Transparent;
                kv.Value.Foreground = active ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("ForeBrush");
                kv.Value.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                if (_navIndicators.TryGetValue(kv.Key, out var pill))
                {
                    pill.Background = (Brush)FindResource("AccentBrush");
                    pill.Visibility = active ? Visibility.Visible : Visibility.Hidden;
                }
            }
        }

        private string GetSubTabTitle(string key)
        {
            return key switch
            {
                "network"   => L("Network & Ports", "الشبكة والبورتات"),
                "security"  => L("Security Audit", "فحص الأمان والاختراق"),
                "repair"    => L("Live Repair & Restore", "الإصلاح الحي والاستعادة"),
                "cleanup"   => L("Smart Cleanup", "التنظيف الذكي"),
                "smart"     => L("Disk SMART Health", "صحة الأقراص SMART"),
                "tweaks"    => L("WinUtil Tweaks", "تحسينات WinUtil"),
                "apps"      => L("Apps & Winget", "البرامج و Winget"),
                "drivers"   => L("Drivers (WHQL)", "التعريفات"),
                "license"   => L("License & Report", "التراخيص والتقارير"),
                "settings"  => L("Settings", "الإعدادات"),
                _ => key
            };
        }

        private void ShowPage(string key)
        {
            _currentPage = key;
            HighlightSidebar();

            var grp = FindGroupForPage(key);
            if (PageHeaderTxt != null)
                PageHeaderTxt.Text = L(grp.En, grp.Ar);

            SubTabBar.Children.Clear();
            if (grp.SubPages.Length > 1)
            {
                if (SubTabBarBorder != null) SubTabBarBorder.Visibility = Visibility.Visible;
                foreach (var sub in grp.SubPages)
                {
                    string sk = sub;
                    bool isAct = sk == key;
                    var sb = new Button
                    {
                        Content = GetSubTabTitle(sk),
                        Style = (Style)FindResource(isAct ? "SubTabPillActiveBtn" : "SubTabPillBtn"),
                        Height = 30
                    };
                    sb.Click += (s, e) => ShowPage(sk);
                    SubTabBar.Children.Add(sb);
                }
            }
            else
            {
                if (SubTabBarBorder != null) SubTabBarBorder.Visibility = Visibility.Collapsed;
            }

            PageHost.Content = key switch
            {
                "home"         => BuildHomePage(),
                "printers"     => BuildPrintersPage(),
                "network"      => BuildNetworkPage(),
                "security"     => BuildSecurityPage(),
                "repair"       => BuildRepairPage(),
                "cleanup"      => BuildCleanupPage(),
                "smart"        => BuildSmartPage(),
                "tweaks"       => BuildTweaksPage(),
                "apps"         => BuildAppsPage(),
                "drivers"      => BuildDriversPage(),
                "license"      => BuildLicensePage(),
                _              => BuildSettingsPage()
            };

            PageScrollViewer?.ScrollToTop();
            var fade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(140));
            PageHost.BeginAnimation(OpacityProperty, fade);

            if (_lastSnap != null) UpdateLiveUi(_lastSnap);
        }

        private async Task PollHardwareAsync()
        {
            if (_isPolling) return;
            _isPolling = true;
            try
            {
                var snap = await Task.Run(() => SystemEngine.SampleHardware());
                _lastSnap = snap;
                UpdateLiveUi(snap);
            }
            finally
            {
                _isPolling = false;
            }
        }

    }
}
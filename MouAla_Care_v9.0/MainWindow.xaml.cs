using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
            new SidebarItem { Key = "network",      Icon = "\uE774", En = "Network & Security", Ar = "الشبكة والأمان",       SubPages = new[] { "network", "security", "vpn" } },
            new SidebarItem { Key = "repair",       Icon = "\uE90F", En = "Repair & Cleanup",   Ar = "الإصلاح والصيانة",     SubPages = new[] { "repair", "cleanup", "smart", "tweaks" } },
            new SidebarItem { Key = "apps",         Icon = "\uE71D", En = "Drivers & Apps",     Ar = "التعريفات والبرامج",   SubPages = new[] { "apps", "drivers" } },
            new SidebarItem { Key = "license",      Icon = "\uE713", En = "License & Settings", Ar = "التراخيص والإعدادات",  SubPages = new[] { "license", "settings" } }
        };

        public MainWindow()
        {
            _settings = SystemEngine.LoadSettings();
            InitializeComponent();
            ApplyThemeAndAccent();
            this.FlowDirection = _settings.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            UpdateHeaderLabels();
            StartSingleInstanceListener();
            BuildSidebar();
            ShowPage("home");
            Title = $"MouAla Care v{SystemEngine.AppVersion} - IT & Network Pro";
            if (TitleVersionTxt != null) TitleVersionTxt.Text = $"  •  v{SystemEngine.AppVersion} IT Pro";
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

        private void UpdateHeaderLabels()
        {
            AdminBadgeTxt.Text = L("● Administrator Active", "● يعمل بصلاحيات المسؤول");
            ThemeBtn.Content = _settings.IsDarkTheme ? L("☀ Light", "☀ فاتح") : L("🌙 Dark", "🌙 داكن");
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
                res["BgBrush"] = MakeFrozenBrush("#0B0E17");
                res["SideBrush"] = MakeFrozenBrush("#0F131E");
                res["CardBrush"] = MakeFrozenBrush("#131826");
                res["Panel2Brush"] = MakeFrozenBrush("#1B2234");
                res["BorderBrushSoft"] = MakeFrozenBrush("#263048");
                res["ForeBrush"] = MakeFrozenBrush("#F0F4FC");
                res["MutedBrush"] = MakeFrozenBrush("#8895AF");
                res["OnAccentBrush"] = MakeFrozenBrush("#0A0E18");
            }
            else
            {
                res["BgBrush"] = MakeFrozenBrush("#F1F5FB");
                res["SideBrush"] = MakeFrozenBrush("#E2E8F5");
                res["CardBrush"] = MakeFrozenBrush("#FFFFFF");
                res["Panel2Brush"] = MakeFrozenBrush("#EDF2FA");
                res["BorderBrushSoft"] = MakeFrozenBrush("#CBD5E1");
                res["ForeBrush"] = MakeFrozenBrush("#0F172A");
                res["MutedBrush"] = MakeFrozenBrush("#475569");
                res["OnAccentBrush"] = MakeFrozenBrush("#FFFFFF");
            }

            string hex = _settings.AccentColor switch
            {
                "Violet" => "#A855F7",
                "Emerald" => "#10B981",
                "Orange" => "#F59E0B",
                _ => "#22D3EE"
            };
            res["AccentBrush"] = MakeFrozenBrush(hex);
        }

        private void MinBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void MaxBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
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
            var okBtn = MakeBtn(okLabel ?? L("✔ OK", "✔ موافق"), title, "safe", () => { result = tb.Text; dlg.DialogResult = true; }, true, 125);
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

        private void OpenQuickCommandWindow()
        {
            var win = new Window
            {
                Title = L("⌘ Quick Command Launcher (Ctrl+K)", "⌘ مشغّل الأوامر السريع (Ctrl+K)"),
                Width = 520,
                Height = 420,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                FlowDirection = this.FlowDirection,
                Background = (Brush)FindResource("CardBrush"),
                Foreground = (Brush)FindResource("ForeBrush")
            };
            var sp = new StackPanel { Margin = new Thickness(14) };
            var box = new TextBox { Style = (Style)FindResource("McTextBox"), Margin = new Thickness(0, 0, 0, 10) };
            var lb = new ListBox { Background = (Brush)FindResource("Panel2Brush"), Foreground = (Brush)FindResource("ForeBrush"), BorderBrush = (Brush)FindResource("BorderBrushSoft"), Height = 290 };

            var actions = new (string Label, Action Act)[]
            {
                (L("⌂ Home & Health Dashboard", "⌂ الشاشة الرئيسية وفحص الصحة"), () => ShowPage("home")),
                (L("🖨 Printers & Scan Folder", "🖨 الطابعات ومجلد السكانر"), () => ShowPage("printers")),
                (L("🌐 Network, DNS & Port Tester", "🌐 الشبكة وDNS وفحص البورتات"), () => ShowPage("network")),
                (L("🔐 VPN Hub (WARP / WireGuard / Proton / Windows VPN)", "🔐 مركز الـ VPN (WARP / WireGuard / Proton / VPN ويندوز)"), () => ShowPage("vpn")),
                (L("⚡ Auto-Connect Best VPN Gate Server", "⚡ اتصال تلقائي بأفضل سيرفر VPN Gate"), () => _ = ExecuteAutoConnectVpnGateAsync()),
                (L("🛑 Disconnect ALL VPNs & Restore Company/Direct Net", "🛑 فصل كل الـ VPN والعودة لنت الشركة فوراً"), () => _ = ExecuteKillAllVpnsAsync()),
                (L("🕵 Security Audit (Admins / 4625 / Netstat)", "🕵 فحص الاختراق والأمان (المسؤولون / 4625 / Netstat)"), () => OpenSecurityAuditTab("admins")),
                (L("✚ Live Repair (DISM / SFC) & Restore Points", "✚ الإصلاح الحي (DISM/SFC) ونقاط الاستعادة"), () => ShowPage("repair")),
                (L("🛡 Create Restore Point Now", "🛡 إنشاء نقطة استعادة الآن"), () => _ = CreateRestorePointInteractiveAsync()),
                (L("⌫ Smart Cleanup", "⌫ التنظيف الذكي للملفات المؤقتة"), () => ShowPage("cleanup")),
                (L("◍ Disk SMART Health", "◍ فحص صحة الأقراص SMART"), () => ShowPage("smart")),
                (L("⚡ WinUtil Tweaks (Chris Titus)", "⚡ تحسينات ويندوز (Chris Titus WinUtil)"), () => ShowPage("tweaks")),
                (L("🛒 Winget App Catalog (WinUtil)", "🛒 كتالوج البرامج المصنّف (WinUtil)"), () => { var w = new WingetCatalogWindow(_settings.IsArabic) { Owner = this }; w.ShowDialog(); }),
                (L("▣ Drivers Backup & Winget Apps", "▣ التعريفات وتحديث البرامج Winget"), () => ShowPage("drivers")),
                (L("🔑 Windows & Office License / OEM Key", "🔑 التراخيص ومفتاح BIOS OEM"), () => ShowPage("license")),
                (L("📄 Export Full System Report (HTML)", "📄 تصدير تقرير النظام الشامل (HTML)"), () => _ = ExportSystemHtmlReportAsync()),
                (L("☕ Toggle Coffee Awake", "☕ تبديل وضع منع النوم"), () => ToggleCoffeeAwake())
            };

            void Fill(string q)
            {
                lb.Items.Clear();
                foreach (var a in actions)
                {
                    if (string.IsNullOrWhiteSpace(q) || a.Label.ToLowerInvariant().Contains(q.ToLowerInvariant()))
                        lb.Items.Add(new ListBoxItem { Content = a.Label, Tag = a.Act, Padding = new Thickness(8, 6, 8, 6) });
                }
            }
            Fill("");
            box.TextChanged += (s, e) => Fill(box.Text);
            lb.MouseDoubleClick += (s, e) =>
            {
                if (lb.SelectedItem is ListBoxItem it && it.Tag is Action act) { win.Close(); act(); }
            };
            box.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && lb.Items.Count > 0 && lb.Items[0] is ListBoxItem first && first.Tag is Action act)
                {
                    win.Close();
                    act();
                }
                else if (e.Key == Key.Escape) win.Close();
            };
            sp.Children.Add(box);
            sp.Children.Add(lb);
            win.Content = sp;
            win.Loaded += (s, e) => box.Focus();
            win.ShowDialog();
        }

        private Button MakeBtn(string text, string tip, string risk, Action onClick, bool primary = false, double width = 225)
        {
            var btn = new Button
            {
                Content = text,
                Width = width,
                Height = 40,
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
                HintTxt.Text = "💡 " + text + " — " + tip;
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
                Height = 40,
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
                HintTxt.Text = "💡 " + text + " — " + tip;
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
                Foreground = (Brush)FindResource("AccentBrush"),
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(2, 10, 0, 8)
            };
        }

        private void BuildSidebar()
        {
            SidebarPanel.Children.Clear();
            _navButtons.Clear();

            SidebarPanel.Children.Add(new TextBlock
            {
                Text = L("IT PRO WORKSPACE", "أقسام الدعم الفني"),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(16, 10, 8, 6)
            });

            foreach (var item in _sidebarItems)
            {
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(new TextBlock
                {
                    Text = item.Icon,
                    FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                    FontSize = 15,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 12, 0)
                });
                content.Children.Add(new TextBlock
                {
                    Text = L(item.En, item.Ar),
                    VerticalAlignment = VerticalAlignment.Center
                });
                var btn = new Button
                {
                    Content = content,
                    Style = (Style)FindResource("SidebarBtn"),
                    Tag = item.Key
                };
                string key = item.Key;
                btn.Click += (s, e) => ShowPage(key);
                _navButtons[item.Key] = btn;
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
                kv.Value.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
            }
        }

        private string GetSubTabTitle(string key)
        {
            return key switch
            {
                "network"   => L("🌐 Network & Ports", "🌐 الشبكة والبورتات"),
                "security"  => L("🕵 Security Audit", "🕵 فحص الأمان والاختراق"),
                "vpn"       => L("🔐 VPN Hub", "🔐 مركز الـ VPN"),
                "repair"    => L("✚ Live Repair & Restore", "✚ الإصلاح الحي والاستعادة"),
                "cleanup"   => L("⌫ Smart Cleanup", "⌫ التنظيف الذكي"),
                "smart"     => L("◍ Disk SMART Health", "◍ صحة الأقراص SMART"),
                "tweaks"    => L("⚡ WinUtil Tweaks", "⚡ تحسينات WinUtil"),
                "apps"      => L("📦 Apps & Winget", "📦 البرامج و Winget"),
                "drivers"   => L("▣ Drivers (WHQL)", "▣ التعريفات"),
                "license"   => L("🔑 License & Report", "🔑 التراخيص والتقارير"),
                "settings"  => L("⚙ Settings", "⚙ الإعدادات"),
                _ => key
            };
        }

        private void ShowPage(string key)
        {
            _currentPage = key;
            HighlightSidebar();

            var grp = FindGroupForPage(key);
            SubTabBar.Children.Clear();
            if (grp.SubPages.Length > 1)
            {
                SubTabBar.Visibility = Visibility.Visible;
                foreach (var sub in grp.SubPages)
                {
                    string sk = sub;
                    bool isAct = sk == key;
                    var sb = MakeBtn(GetSubTabTitle(sk), GetSubTabTitle(sk), "safe", () => ShowPage(sk), isAct, 170);
                    sb.Height = 34;
                    SubTabBar.Children.Add(sb);
                }
            }
            else
            {
                SubTabBar.Visibility = Visibility.Collapsed;
            }

            PageHost.Content = key switch
            {
                "home"         => BuildHomePage(),
                "printers"     => BuildPrintersPage(),
                "network"      => BuildNetworkPage(),
                "security"     => BuildSecurityPage(),
                "vpn"          => BuildVpnPage(),
                "repair"       => BuildRepairPage(),
                "cleanup"      => BuildCleanupPage(),
                "smart"        => BuildSmartPage(),
                "tweaks"       => BuildTweaksPage(),
                "apps"         => BuildAppsPage(),
                "drivers"      => BuildDriversPage(),
                "license"      => BuildLicensePage(),
                _              => BuildSettingsPage()
            };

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

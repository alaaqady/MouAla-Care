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
        private TextBlock _homeCpuVal, _homeCpuSub, _homeRamVal, _homeRamSub, _homeDiskVal, _homeDiskSub, _homeOsVal, _homeOsSub;
        private DataGrid _homeFindingsGrid;
        private List<HealthFinding> _lastFindings = new List<HealthFinding>();
        private int? _lastScore;
        private HardwareSnapshot _lastSnap;
        private PcIdentitySummary _cachedIdentity;

        private class SidebarItem
        {
            public string Key, Icon, En, Ar;
            public string[] SubPages;
        }

        // 6 Focused IT Pro Sections (Lean Edition)
        private readonly SidebarItem[] _sidebarItems =
        {
            new SidebarItem { Key = "home",         Icon = "⌂",  En = "Home & Health",      Ar = "الرئيسية والصحة",       SubPages = new[] { "home" } },
            new SidebarItem { Key = "provisioning", Icon = "🚀", En = "PC Setup & Certs",   Ar = "التجهيز والشهادات",     SubPages = new[] { "provisioning" } },
            new SidebarItem { Key = "printers",     Icon = "🖨", En = "Printers & Scan",    Ar = "الطابعات والسكانر",     SubPages = new[] { "printers" } },
            new SidebarItem { Key = "network",      Icon = "🌐", En = "Network & Security", Ar = "الشبكة والأمان",        SubPages = new[] { "network", "security" } },
            new SidebarItem { Key = "repair",       Icon = "✚",  En = "Repair & Cleanup",   Ar = "الإصلاح والصيانة",      SubPages = new[] { "repair", "cleanup", "smart" } },
            new SidebarItem { Key = "processes",    Icon = "⚙",  En = "Manage & License",   Ar = "إدارة النظام والتراخيص", SubPages = new[] { "processes", "startup", "services", "drivers", "license", "settings" } }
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
            Log(L("MouAla Care v8.0 IT Pro (Lean Edition) started.", "تم تشغيل MouAla Care v8.0 IT Pro (النسخة الرشيقة) بنجاح."));

            this.Closed += (s, e) =>
            {
                try { _telemetryTimer?.Stop(); } catch { }
                try { _repairCts?.Cancel(); } catch { }
                try { _signalCts?.Cancel(); } catch { }
                if (_coffeeAwake) SystemEngine.SetCoffeeAwake(false);
            };

            // Lightweight 5-second telemetry polling with re-entrancy lock
            _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _telemetryTimer.Tick += async (s, e) => await PollHardwareAsync();
            _telemetryTimer.Start();
            _ = PollHardwareAsync();
            _ = RunHealthScanAsync();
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
        }

        private string L(string en, string ar) => _settings.IsArabic ? ar : en;

        private void UpdateHeaderLabels()
        {
            AdminBadgeTxt.Text = L("● Administrator Active", "● يعمل بصلاحيات المسؤول");
            ThemeBtn.Content = _settings.IsDarkTheme ? L("☀ Light", "☀ فاتح") : L("🌙 Dark", "🌙 داكن");
        }

        private void Log(string msg)
        {
            Dispatcher.Invoke(() =>
            {
                LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");
                LogBox.ScrollToEnd();
            });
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
                (L("🚀 PC Setup, 4 Certs & Tools (1→2→3)", "🚀 تجهيز الأجهزة والشهادات الـ 4 والأدوات"), () => ShowPage("provisioning")),
                (L("🖨 Printers & Scan Folder", "🖨 الطابعات ومجلد السكانر"), () => ShowPage("printers")),
                (L("🌐 Network, DNS & Port Tester", "🌐 الشبكة وDNS وفحص البورتات"), () => ShowPage("network")),
                (L("🕵 Security Audit (Admins / 4625 / Netstat)", "🕵 فحص الاختراق والأمان (المسؤولون / 4625 / Netstat)"), () => OpenSecurityAuditTab("admins")),
                (L("✚ Live Repair (DISM / SFC) & Restore Points", "✚ الإصلاح الحي (DISM/SFC) ونقاط الاستعادة"), () => ShowPage("repair")),
                (L("🛡 Create Restore Point Now", "🛡 إنشاء نقطة استعادة الآن"), () => _ = CreateRestorePointInteractiveAsync()),
                (L("⌫ Smart Cleanup", "⌫ التنظيف الذكي للملفات المؤقتة"), () => ShowPage("cleanup")),
                (L("◍ Disk SMART Health", "◍ فحص صحة الأقراص SMART"), () => ShowPage("smart")),
                (L("☰ Processes Manager", "☰ العمليات النشطة"), () => ShowPage("processes")),
                (L("▶ Startup Apps", "▶ برامج بدء التشغيل"), () => ShowPage("startup")),
                (L("⚙ Windows Services", "⚙ إدارة الخدمات"), () => ShowPage("services")),
                (L("🛒 Winget App Catalog (WinUtil)", "🛒 كتالوج البرامج المصنّف (WinUtil)"), () => { var w = new WingetCatalogWindow(_settings.IsArabic) { Owner = this }; w.ShowDialog(); }),
                (L("▣ Drivers Backup & Winget Apps", "▣ التعريفات وتحديث البرامج Winget"), () => ShowPage("drivers")),
                (L("🔑 Windows & Office License / OEM Key", "🔑 التراخيص ومفتاح BIOS OEM"), () => ShowPage("license")),
                (L("▤ Export Full HTML Report", "▤ تصدير تقرير HTML شامل"), () => _ = ExportHtmlReportAsync()),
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
                var btn = new Button
                {
                    Content = $"{item.Icon}   {L(item.En, item.Ar)}",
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
                "repair"    => L("✚ Live Repair & Restore", "✚ الإصلاح الحي والاستعادة"),
                "cleanup"   => L("⌫ Smart Cleanup", "⌫ التنظيف الذكي"),
                "smart"     => L("◍ Disk SMART Health", "◍ صحة الأقراص SMART"),
                "processes" => L("☰ Processes", "☰ العمليات النشطة"),
                "startup"   => L("▶ Startup Apps", "▶ بدء التشغيل"),
                "services"  => L("⚙ Services", "⚙ إدارة الخدمات"),
                "drivers"   => L("▣ Drivers & Apps", "▣ التعريفات والبرامج"),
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
                "provisioning" => BuildProvisioningPage(),
                "printers"     => BuildPrintersPage(),
                "network"      => BuildNetworkPage(),
                "security"     => BuildSecurityPage(),
                "repair"       => BuildRepairPage(),
                "cleanup"      => BuildCleanupPage(),
                "smart"        => BuildSmartPage(),
                "processes"    => BuildProcessesPage(),
                "startup"      => BuildStartupPage(),
                "services"     => BuildServicesPage(),
                "drivers"      => BuildDriversAppsPage(),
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

        private void UpdateLiveUi(HardwareSnapshot d)
        {
            TopTelemetryTxt.Text = $"CPU {d.CpuLoad:N0}%  |  RAM {d.RamPercent:N0}%  |  C: {d.DriveFreeGB:N0} GB Free";

            if (_currentPage == "home" && _homeCpuVal != null)
            {
                _homeCpuVal.Text = $"{d.CpuLoad:N0}%";
                _homeCpuSub.Text = d.CpuName;

                _homeRamVal.Text = $"{d.RamPercent:N0}%";
                _homeRamSub.Text = $"{d.RamUsedGB:N1} / {d.RamTotalGB:N1} GB";

                _homeDiskVal.Text = $"{d.DrivePercent:N0}%";
                _homeDiskSub.Text = $"{d.DriveName} • {d.DriveFreeGB:N1} GB " + L("free", "متاحة");

                _homeOsVal.Text = d.UptimeText;
                _homeOsSub.Text = $"{d.OsCaption} | {d.BoardName}";
            }
        }

        private async Task RunHealthScanAsync()
        {
            if (_homeHealth != null) _homeHealth.SetScore(null, _settings.IsArabic);
            bool isAr = _settings.IsArabic;
            var res = await Task.Run(() => SystemEngine.RunHealthAudit(isAr));
            _lastScore = res.Score;
            _lastFindings = res.Findings;
            if (_homeHealth != null) _homeHealth.SetScore(_lastScore, _settings.IsArabic);
            if (_homeFindingsGrid != null) _homeFindingsGrid.ItemsSource = _lastFindings;
            Log(L($"Health scan complete: {_lastScore}%", $"اكتمل فحص صحة الجهاز: {_lastScore}%"));
        }

        private void FixSelectedFinding(HealthFinding f)
        {
            if (f == null || string.IsNullOrWhiteSpace(f.FixKey))
            {
                MessageBox.Show(L("This item is already healthy! Select a warning row to fix it.", "هذا العنصر سليم بالفعل! اختر صفاً يحتوي على تحذير لحلّه."), "MouAla Care");
                return;
            }
            switch (f.FixKey)
            {
                case "cleanup":   ShowPage("cleanup"); break;
                case "smart":     ShowPage("smart"); break;
                case "processes": ShowPage("processes"); break;
                case "reboot":
                    if (Confirm(L("Restart Windows now to finish pending updates?", "إعادة تشغيل الجهاز الآن لإكمال التحديثات؟")))
                        SystemEngine.RunTool("shutdown.exe", "/r /t 0");
                    break;
                case "drivers":
                    if (Confirm(L("Rescan Plug-and-Play devices and open Drivers tab?", "إعادة فحص التعريفات وفتح تبويب التعريفات؟")))
                    {
                        SystemEngine.RunCmd("pnputil /scan-devices", "Scan Devices");
                        ShowPage("drivers");
                    }
                    break;
            }
        }

        #region SECTION 1: HOME & HEALTH
        private UIElement BuildHomePage()
        {
            var root = new StackPanel();

            // Live PC Identity Banner (async)
            var idCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var idStack = new StackPanel();
            var idTop = new DockPanel();
            var idLine = new TextBlock
            {
                Text = L("Loading PC identity (Computer Name, Domain, MAC, IP)...", "جارٍ قراءة هوية الجهاز (الاسم، الدومين، MAC، IP)..."),
                Foreground = (Brush)FindResource("AccentBrush"),
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            var diskLine = new TextBlock
            {
                Text = "",
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 12,
                Margin = new Thickness(0, 5, 0, 0)
            };
            var copyMacBtn = MakeBtn(L("📋 Copy MAC", "📋 نسخ MAC"), L("Copies Ethernet MAC address to clipboard", "ينسخ عنوان MAC لكرت الشبكة للحافظة"), "safe", () =>
            {
                if (_cachedIdentity != null && !string.IsNullOrEmpty(_cachedIdentity.EthernetMac))
                {
                    Clipboard.SetText(_cachedIdentity.EthernetMac);
                    Log(L("Copied MAC: ", "تم نسخ MAC: ") + _cachedIdentity.EthernetMac);
                }
            }, false, 130);
            copyMacBtn.Height = 32;
            DockPanel.SetDock(copyMacBtn, Dock.Right);
            idTop.Children.Add(copyMacBtn);
            idTop.Children.Add(idLine);
            idStack.Children.Add(idTop);
            idStack.Children.Add(diskLine);
            idCard.Child = idStack;
            root.Children.Add(idCard);

            bool isAr = _settings.IsArabic;
            _ = Task.Run(() => ItEngineerEngine.GetPcIdentitySummary(isAr)).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    _cachedIdentity = t.Result;
                    var id = t.Result;
                    Dispatcher.Invoke(() =>
                    {
                        idLine.Text = L(
                            $"💻 PC: {id.ComputerName}   |   {(id.IsDomainJoined ? "Domain" : "Workgroup")}: {id.DomainOrWorkgroup}   |   MAC: {id.EthernetMac}   |   IP: {id.PrimaryIp}",
                            $"💻 الجهاز: {id.ComputerName}   |   {(id.IsDomainJoined ? "الدومين" : "مجموعة العمل")}: {id.DomainOrWorkgroup}   |   MAC: {id.EthernetMac}   |   IP: {id.PrimaryIp}");
                        diskLine.Text = L("Disks: ", "الأقراص الحالية: ") + id.DiskSummary;
                    });
                }
            });

            // Health Thermometer + 4 Lightweight Metric Cards
            var mainGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(195) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _homeHealth = new HealthThermometerControl();
            _homeHealth.RescanRequested += () => _ = RunHealthScanAsync();
            _homeHealth.SetScore(_lastScore, _settings.IsArabic);
            Grid.SetColumn(_homeHealth, 0);
            mainGrid.Children.Add(_homeHealth);

            var cardsGrid = new Grid();
            cardsGrid.RowDefinitions.Add(new RowDefinition());
            cardsGrid.RowDefinitions.Add(new RowDefinition());
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition());
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition());

            Border MakeMetricCard(string icon, string title, out TextBlock valTxt, out TextBlock subTxt, Action onClick)
            {
                var card = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(5), Cursor = Cursors.Hand };
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = $"{icon}  {title}", Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12.5, FontWeight = FontWeights.SemiBold });
                valTxt = new TextBlock { Text = "--", Foreground = (Brush)FindResource("ForeBrush"), FontSize = 26, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 4) };
                subTxt = new TextBlock { Text = "...", Foreground = (Brush)FindResource("MutedBrush"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
                sp.Children.Add(valTxt);
                sp.Children.Add(subTxt);
                card.Child = sp;
                card.MouseLeftButtonUp += (s, e) => onClick();
                return card;
            }

            var cCpu = MakeMetricCard("▣", L("Processor (CPU)", "المعالج CPU"), out _homeCpuVal, out _homeCpuSub, () => ShowPage("processes"));
            var cRam = MakeMetricCard("⚡", L("Memory (RAM)", "الذاكرة RAM"), out _homeRamVal, out _homeRamSub, () => ShowPage("processes"));
            var cDsk = MakeMetricCard("◍", L("System Drive (C:)", "قرص النظام C:"), out _homeDiskVal, out _homeDiskSub, () => ShowPage("smart"));
            var cOs  = MakeMetricCard("⏱", L("Uptime & OS", "مدة التشغيل والنظام"), out _homeOsVal, out _homeOsSub, () => ShowPage("license"));

            Grid.SetRow(cCpu, 0); Grid.SetColumn(cCpu, 0);
            Grid.SetRow(cRam, 0); Grid.SetColumn(cRam, 1);
            Grid.SetRow(cDsk, 1); Grid.SetColumn(cDsk, 0);
            Grid.SetRow(cOs,  1); Grid.SetColumn(cOs,  1);
            cardsGrid.Children.Add(cCpu); cardsGrid.Children.Add(cRam);
            cardsGrid.Children.Add(cDsk); cardsGrid.Children.Add(cOs);

            Grid.SetColumn(cardsGrid, 1);
            mainGrid.Children.Add(cardsGrid);
            root.Children.Add(mainGrid);

            // Quick Actions Row
            var quickRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            quickRow.Children.Add(MakeBtn(L("🚀 PC Setup & 4 Certs", "🚀 التجهيز والشهادات الـ 4"), L("Open Provisioning & Certificates", "فتح قسم تجهيز الأجهزة والشهادات"), "safe", () => ShowPage("provisioning"), true, 215));
            quickRow.Children.Add(MakeBtn(L("🖨 Printers & Scan", "🖨 الطابعات والسكانر"), L("Open Printers & Scan hub", "فتح قسم الطابعات والسكانر"), "safe", () => ShowPage("printers"), false, 185));
            quickRow.Children.Add(MakeBtn(L("✚ Live DISM + SFC", "✚ الإصلاح الحي DISM+SFC"), L("Open Live System Repair", "فتح أداة الإصلاح الحي"), "safe", () => ShowPage("repair"), false, 195));
            quickRow.Children.Add(MakeBtn(L("🛒 App Catalog (WinUtil)", "🛒 كتالوج البرامج (WinUtil)"), L("Opens categorized Winget App Catalog", "يفتح كتالوج برامج Winget المصنّف بالتبويبات"), "safe", () => { var w = new WingetCatalogWindow(_settings.IsArabic) { Owner = this }; w.ShowDialog(); }, false, 225));
            quickRow.Children.Add(MakeBtn(L("▤ Export HTML Report", "▤ تصدير تقرير HTML"), L("Generates full system & SMART HTML report", "يصدّر تقريراً شاملاً للجهاز بصيغة HTML"), "safe", () => _ = ExportHtmlReportAsync(), false, 195));
            root.Children.Add(quickRow);

            // Health Center Findings
            var fndCard = new Border { Style = (Style)FindResource("McCard") };
            var fndStack = new StackPanel();
            var fndTop = new DockPanel();
            var fixBtn = MakeBtn(L("🔧 Fix Selected Issue", "🔧 حل المشكلة المحددة"), L("Executes the recommended fix for the selected row", "ينفّذ الحل المباشر للمشكلة المحددة"), "confirm", () =>
            {
                var target = (_homeFindingsGrid?.SelectedItem as HealthFinding) ?? _lastFindings.FirstOrDefault(x => !string.IsNullOrEmpty(x.FixKey));
                FixSelectedFinding(target);
            }, true, 195);
            DockPanel.SetDock(fixBtn, Dock.Right);
            fndTop.Children.Add(fixBtn);
            fndTop.Children.Add(MakeSectionHeader(L("HEALTH CENTER FINDINGS (DOUBLE-CLICK TO FIX)", "نتائج فحص صحة الجهاز (انقر مرتين لحل المشكلة)")));
            fndStack.Children.Add(fndTop);

            _homeFindingsGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 190, ItemsSource = _lastFindings };
            _homeFindingsGrid.MouseDoubleClick += (s, e) => { if (_homeFindingsGrid.SelectedItem is HealthFinding hf) FixSelectedFinding(hf); };
            _homeFindingsGrid.Columns.Add(new DataGridTextColumn { Header = L("Level", "المستوى"), Binding = new System.Windows.Data.Binding("Level"), Width = 100 });
            _homeFindingsGrid.Columns.Add(new DataGridTextColumn { Header = L("Finding", "الملاحظة"), Binding = new System.Windows.Data.Binding("Title"), Width = 310 });
            _homeFindingsGrid.Columns.Add(new DataGridTextColumn { Header = L("Details", "التفاصيل"), Binding = new System.Windows.Data.Binding("Detail"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            _homeFindingsGrid.Columns.Add(new DataGridTextColumn { Header = L("Action", "الحل"), Binding = new System.Windows.Data.Binding("ActionLabel"), Width = 150 });
            fndStack.Children.Add(_homeFindingsGrid);
            fndCard.Child = fndStack;
            root.Children.Add(fndCard);

            return root;
        }
        #endregion

        #region SECTION 6: MANAGE, DRIVERS, LICENSE & SETTINGS (ALL ASYNC)
        private UIElement BuildProcessesPage()
        {
            var sp = new StackPanel();
            var hdr = MakeSectionHeader(L("Top Running Processes (Loading...)", "العمليات النشطة (جارٍ التحميل...)"));
            sp.Children.Add(hdr);

            var grid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 440 };
            grid.Columns.Add(new DataGridTextColumn { Header = L("Process", "اسم العملية"), Binding = new System.Windows.Data.Binding("Name"), Width = 280 });
            grid.Columns.Add(new DataGridTextColumn { Header = "PID", Binding = new System.Windows.Data.Binding("Pid"), Width = 95 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Memory", "الذاكرة"), Binding = new System.Windows.Data.Binding("MemoryText"), Width = 135 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Threads", "الخيوط"), Binding = new System.Windows.Data.Binding("Threads"), Width = 95 });
            sp.Children.Add(grid);

            async Task LoadAsync()
            {
                var rows = await Task.Run(() => SystemEngine.GetTopProcesses());
                grid.ItemsSource = rows;
                hdr.Text = L($"Top Running Processes ({rows.Count} shown, sorted by RAM)", $"العمليات النشطة (أعلى {rows.Count} عملية حسب الرام)");
            }

            var wp = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            wp.Children.Add(MakeBtn(L("↻ Refresh", "↻ تحديث القائمة"), L("Reload active processes", "إعادة قراءة العمليات"), "safe", () => _ = LoadAsync(), true, 160));
            wp.Children.Add(MakeBtn(L("✖ End Selected Task", "✖ إنهاء العملية المحددة"), L("Terminates the selected process", "يغلق العملية المحددة فوراً"), "danger", () =>
            {
                if (grid.SelectedItem is ProcessRow row && Confirm(L($"Terminate '{row.Name}' (PID {row.Pid})?", $"إنهاء العملية '{row.Name}' (PID {row.Pid})؟")))
                {
                    Process.GetProcessById(row.Pid).Kill();
                    Log("Killed process: " + row.Name);
                    _ = LoadAsync();
                }
            }, false, 200));
            sp.Children.Add(wp);

            _ = LoadAsync();
            return sp;
        }

        private UIElement BuildStartupPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("Windows Startup Apps Manager", "إدارة برامج بدء التشغيل (تسريع الإقلاع)")));

            var grid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 410 };
            grid.Columns.Add(new DataGridTextColumn { Header = L("Program", "البرنامج"), Binding = new System.Windows.Data.Binding("Name"), Width = 220 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("State", "الحالة"), Binding = new System.Windows.Data.Binding("State"), Width = 110 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Scope", "النطاق"), Binding = new System.Windows.Data.Binding("Scope"), Width = 140 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Command", "المسار"), Binding = new System.Windows.Data.Binding("Command"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            sp.Children.Add(grid);

            async Task LoadAsync()
            {
                bool ar = _settings.IsArabic;
                grid.ItemsSource = await Task.Run(() => SystemEngine.GetStartupApps(ar));
            }

            var wp = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            wp.Children.Add(MakeBtn(L("⏸ Disable Selected", "⏸ إيقاف المحدد"), L("Disables selected startup program", "يمنع البرنامج المحدد من العمل عند الإقلاع"), "confirm", () =>
            {
                if (grid.SelectedItem is StartupAppRow row && Confirm(L($"Disable '{row.Name}' at startup?", $"إيقاف '{row.Name}' عند بدء التشغيل؟")))
                {
                    SystemEngine.SetStartupAppDisabled(row, true);
                    Log("Disabled startup: " + row.Name);
                    _ = LoadAsync();
                }
            }, true, 175));
            wp.Children.Add(MakeBtn(L("▶ Enable Selected", "▶ تفعيل المحدد"), L("Enables selected startup program", "يعيد تفعيل بدء التشغيل للبرنامج"), "confirm", () =>
            {
                if (grid.SelectedItem is StartupAppRow row && Confirm(L($"Enable '{row.Name}' at startup?", $"تفعيل '{row.Name}' عند بدء التشغيل؟")))
                {
                    SystemEngine.SetStartupAppDisabled(row, false);
                    Log("Enabled startup: " + row.Name);
                    _ = LoadAsync();
                }
            }, false, 175));
            wp.Children.Add(MakeBtn(L("↻ Refresh", "↻ تحديث"), L("Reloads startup list", "تحديث القائمة"), "safe", () => _ = LoadAsync(), false, 130));
            wp.Children.Add(MakeBtn("Task Manager Startup", L("Opens Task Manager Startup tab", "مدير المهام"), "safe", () => SystemEngine.RunTool("taskmgr.exe", "/0 /startup"), false, 190));
            sp.Children.Add(wp);

            _ = LoadAsync();
            return sp;
        }

        private UIElement BuildServicesPage()
        {
            var sp = new StackPanel();
            var hdr = MakeSectionHeader(L("Windows Services Manager (Loading...)", "إدارة خدمات ويندوز (جارٍ التحميل...)"));
            sp.Children.Add(hdr);

            var grid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 430 };
            grid.Columns.Add(new DataGridTextColumn { Header = L("Service", "الخدمة"), Binding = new System.Windows.Data.Binding("Name"), Width = 180 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Display Name", "الاسم التوضيحي"), Binding = new System.Windows.Data.Binding("DisplayName"), Width = 360 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("State", "الحالة"), Binding = new System.Windows.Data.Binding("State"), Width = 110 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Startup", "نوع البدء"), Binding = new System.Windows.Data.Binding("StartMode"), Width = 120 });
            sp.Children.Add(grid);

            async Task LoadAsync()
            {
                var rows = await Task.Run(() => SystemEngine.GetServices());
                grid.ItemsSource = rows;
                hdr.Text = L($"Windows Services Manager ({rows.Count} services)", $"إدارة خدمات ويندوز ({rows.Count} خدمة)");
            }

            var wp = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            wp.Children.Add(MakeBtn(L("↻ Refresh", "↻ تحديث"), L("Reload services list", "تحديث جدول الخدمات"), "safe", () => _ = LoadAsync(), true, 140));
            wp.Children.Add(MakeBtn(L("▶ Start", "▶ تشغيل"), L("Starts selected service", "تشغيل الخدمة المحددة"), "confirm", () =>
            {
                if (grid.SelectedItem is ServiceRow row && Confirm($"Start service {row.Name}?")) SystemEngine.RunCmd($"sc start \"{row.Name}\"", "Start Service");
            }, false, 130));
            wp.Children.Add(MakeBtn(L("⏹ Stop", "⏹ إيقاف"), L("Stops selected service", "إيقاف الخدمة المحددة"), "confirm", () =>
            {
                if (grid.SelectedItem is ServiceRow row && Confirm($"Stop service {row.Name}?")) SystemEngine.RunCmd($"sc stop \"{row.Name}\"", "Stop Service");
            }, false, 130));
            wp.Children.Add(MakeBtn("services.msc", L("Open classic Services console", "فتح إدارة الخدمات الكلاسيكية"), "safe", () => SystemEngine.RunTool("services.msc"), false, 160));
            sp.Children.Add(wp);

            _ = LoadAsync();
            return sp;
        }

        private UIElement BuildDriversAppsPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("Drivers & Software Maintenance (Winget / WHQL)", "التعريفات وتحديث البرامج (Winget / WHQL)")));

            var wp = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            wp.Children.Add(MakeBtn(L("⬆ Auto Update Drivers", "⬆ تحديث التعريفات تلقائياً"), L("Downloads & installs official WHQL drivers from Windows Update", "يبحث ويثبّت تحديثات التعريفات الرسمية من Windows Update"), "confirm", () =>
            {
                if (!Confirm(L("Search and install official Windows Update drivers?", "البحث وتثبيت تحديثات التعريفات الرسمية؟"))) return;
                SystemEngine.RunPowerShell("$s=New-Object -ComObject Microsoft.Update.Session; $r=$s.CreateUpdateSearcher().Search(\"IsInstalled=0 and Type='Driver'\"); if($r.Updates.Count -eq 0){Write-Host 'All drivers are up to date!' -ForegroundColor Green} else { $c=New-Object -ComObject Microsoft.Update.UpdateColl; foreach($u in $r.Updates){Write-Host ('+ '+$u.Title); [void]$c.Add($u)}; $d=$s.CreateUpdateDownloader(); $d.Updates=$c; $d.Download()|Out-Null; $i=$s.CreateUpdateInstaller(); $i.Updates=$c; $res=$i.Install(); Write-Host ('Install Result: '+$res.ResultCode+' | Reboot: '+$res.RebootRequired) -ForegroundColor Green }", "Auto Driver Updater");
            }, true, 215));
            wp.Children.Add(MakeBtn(L("💾 Backup All Drivers", "💾 نسخ احتياطي للتعريفات"), L("Exports third-party drivers using pnputil /export-driver", "يصدّر كل التعريفات الخارجية لمجلد تختاره"), "safe", () =>
            {
                var dlg = new OpenFolderDialog { Title = L("Choose destination folder for driver backup", "اختر مجلد حفظ النسخة الاحتياطية للتعريفات") };
                if (dlg.ShowDialog() == true) SystemEngine.RunCmd($"pnputil /export-driver * \"{dlg.FolderName}\"", "Driver Backup");
            }, false, 200));
            wp.Children.Add(MakeBtn(L("⬆ Winget Upgrade All", "⬆ تحديث البرامج (Winget)"), L("Runs winget upgrade --all --include-unknown", "يحدّث كل البرامج تلقائياً عبر Winget"), "confirm", () =>
            {
                if (Confirm(L("Upgrade all installed apps via Winget?", "تحديث كل البرامج عبر Winget؟")))
                    SystemEngine.RunCmd("winget upgrade --all --include-unknown", "Winget Upgrade All");
            }, false, 205));
            wp.Children.Add(MakeBtn(L("📦 Programs (appwiz.cpl)", "📦 إزالة البرامج (appwiz)"), L("Opens classic Programs & Features", "يفتح البرامج والميزات الكلاسيكية"), "safe", () => SystemEngine.RunTool("control.exe", "appwiz.cpl"), false, 195));
            wp.Children.Add(MakeBtn(L("Device Manager", "إدارة الأجهزة"), L("Opens devmgmt.msc", "يفتح إدارة الأجهزة"), "safe", () => SystemEngine.RunTool("devmgmt.msc"), false, 160));
            sp.Children.Add(wp);

            sp.Children.Add(MakeSectionHeader(L("📦 Winget Package Manager (Catalog / Import / Sources)", "📦 إدارة حزم Winget (كتالوج البرامج / الاستيراد / المصادر)")));
            var wgWp = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };

            wgWp.Children.Add(MakeBtn(
                L("🛒 Winget App Catalog (WinUtil)", "🛒 كتالوج البرامج المصنّف (WinUtil)"),
                L("Opens categorized Winget app catalog with descriptions & 1-click batch install", "يفتح نافذة جديدة فيها أشهر برامج Winget مقسمة في تبويبات مع شرح تخصص كل برنامج وتثبيتها دفعة واحدة"),
                "safe", () =>
                {
                    var catWin = new WingetCatalogWindow(_settings.IsArabic) { Owner = this };
                    catWin.ShowDialog();
                }, true, 255));

            wgWp.Children.Add(MakeBtn(
                L("📥 Import Apps (JSON)", "📥 تثبيت البرامج من ملف (Import)"),
                L("Reinstalls all apps from a JSON file (winget import -i C:\\programs.json)", "يعيد تثبيت جميع البرامج بعد الفورمات من ملف JSON عبر winget import -i"),
                "confirm", () =>
                {
                    var dlg = new OpenFileDialog
                    {
                        Title = L("Select Winget programs JSON file", "اختر ملف البرامج (programs.json)"),
                        Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*",
                        FileName = System.IO.File.Exists(@"C:\programs.json") ? @"C:\programs.json" : "programs.json"
                    };
                    if (dlg.ShowDialog() == true && Confirm(L($"Import and install all apps from:\n{dlg.FileName}?", $"إعادة تثبيت جميع البرامج من الملف:\n{dlg.FileName}؟")))
                    {
                        SystemEngine.RunCmd($"winget import -i \"{dlg.FileName}\" --accept-package-agreements --accept-source-agreements", "Winget Import");
                        Log("Started winget import from: " + dlg.FileName);
                    }
                }, true, 235));

            wgWp.Children.Add(MakeBtn(
                L("📤 Export Apps (JSON)", "📤 تصدير قائمة البرامج (Export)"),
                L("Saves installed apps list to JSON (winget export -o) before formatting", "يحفظ قائمة برامجك الحالية في ملف JSON قبل الفورمات عبر winget export"),
                "safe", () =>
                {
                    var dlg = new SaveFileDialog
                    {
                        Title = L("Save Winget programs list", "حفظ قائمة البرامج"),
                        Filter = "JSON Files (*.json)|*.json",
                        FileName = "programs.json"
                    };
                    if (dlg.ShowDialog() == true)
                    {
                        SystemEngine.RunCmd($"winget export -o \"{dlg.FileName}\"", "Winget Export");
                        Log("Started winget export to: " + dlg.FileName);
                    }
                }, false, 225));

            wgWp.Children.Add(MakeBtn(
                L("🔄 Update Sources", "🔄 تحديث قاعدة بيانات Winget"),
                L("Runs winget source update to fetch latest packages", "يحدّث قاعدة بيانات ومصادر Winget لجلب أحدث البرامج"),
                "safe", () => SystemEngine.RunCmd("winget source update", "Winget Source Update"), false, 220));

            wgWp.Children.Add(MakeBtn(
                L("⚙ Winget Settings", "⚙ إعدادات Winget"),
                L("Opens Winget configuration file (winget settings)", "يفتح ملف إعدادات Winget لتخصيصها"),
                "safe", () => SystemEngine.RunCmd("winget settings", "Winget Settings"), false, 185));

            wgWp.Children.Add(MakeBtn(
                L("❓ Winget Help", "❓ مساعدة Winget (--help)"),
                L("Displays all available Winget commands (winget --help)", "يعرض قائمة المساعدة وجميع أوامر Winget المتاحة"),
                "safe", () => SystemEngine.RunCmd("winget --help", "Winget Help"), false, 195));

            wgWp.Children.Add(MakeBtn(
                L("📄 Export All Winget (.txt)", "📄 حفظ كل برامج Winget في ملف"),
                L("Exports full winget search list to Documents\\MouAlaCare\\winget_all_apps.txt", "يحفظ قائمة كل برامج Winget المتاحة في ملف نصي لسهولة البحث"),
                "safe", () =>
                {
                    string outTxt = System.IO.Path.Combine(SystemEngine.GetReportsDirectory(), "winget_all_apps.txt");
                    SystemEngine.RunCmd($"winget search \"\" --accept-source-agreements > \"{outTxt}\" & notepad \"{outTxt}\"", "Export All Winget Apps");
                }, false, 235));

            sp.Children.Add(wgWp);

            // Live Winget Search & Smart Auto-Complete Install Card
            var wgCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var wgStack = new StackPanel();
            var wgStatus = new TextBlock
            {
                Text = L("Type an app name (e.g. chrome, vlc, 7zip) or exact ID (e.g. Google.Chrome) then press Enter or Search.",
                         "اكتب اسم البرنامج (مثل chrome أو vlc أو 7zip) أو الـ ID مباشرة (مثل Google.Chrome) واضغط Enter أو بحث."),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 8),
                TextWrapping = TextWrapping.Wrap
            };
            wgStack.Children.Add(wgStatus);

            var wgRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var wgBox = new TextBox
            {
                Style = (Style)FindResource("McTextBox"),
                Width = 280,
                Height = 40,
                Margin = new Thickness(0, 0, 10, 8),
                ToolTip = L("App name or Winget ID (e.g. Google.Chrome)", "اسم البرنامج أو كود ID مثل Google.Chrome")
            };
            var wgGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 190 };
            wgGrid.Columns.Add(new DataGridTextColumn { Header = L("App Name", "اسم البرنامج"), Binding = new System.Windows.Data.Binding("Name"), Width = 240 });
            wgGrid.Columns.Add(new DataGridTextColumn { Header = "Winget ID", Binding = new System.Windows.Data.Binding("Id"), Width = 240 });
            wgGrid.Columns.Add(new DataGridTextColumn { Header = L("Version", "الإصدار"), Binding = new System.Windows.Data.Binding("Version"), Width = 115 });
            wgGrid.Columns.Add(new DataGridTextColumn { Header = L("Source", "المصدر"), Binding = new System.Windows.Data.Binding("Source"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });

            async Task RunWgSearchAsync()
            {
                string q = SystemEngine.SanitizeWingetInput(wgBox.Text);
                if (string.IsNullOrWhiteSpace(q))
                {
                    MessageBox.Show(L("Enter an app name or ID first.", "اكتب اسم البرنامج أو الـ ID أولاً."), "MouAla Care");
                    return;
                }
                wgStatus.Foreground = (Brush)FindResource("AccentBrush");
                wgStatus.Text = L($"Searching Winget for '{q}'...", $"جارٍ البحث في Winget عن '{q}'...");
                var results = await Task.Run(() => SystemEngine.SearchWingetApps(q));
                wgGrid.ItemsSource = results;
                if (results.Count > 0)
                {
                    wgGrid.SelectedIndex = 0;
                    wgStatus.Foreground = (Brush)FindResource("GoodBrush");
                    wgStatus.Text = L($"Found {results.Count} match(es). Double-click a row or click 'Install Selected'.",
                                      $"تم العثور على {results.Count} نتيجة. انقر مرتين على البرنامج أو اضغط 'تثبيت المحدد'.");
                }
                else
                {
                    wgStatus.Foreground = (Brush)FindResource("WarnBrush");
                    wgStatus.Text = L($"No matches found for '{q}'. Try a shorter keyword or run 'Update Sources'.",
                                      $"لم يتم العثور على نتائج لـ '{q}'. جرّب كلمة أقصر أو اضغط 'تحديث قاعدة بيانات Winget'.");
                }
            }

            void InstallWingetTarget(string target, bool isExactId)
            {
                string clean = SystemEngine.SanitizeWingetInput(target);
                if (string.IsNullOrWhiteSpace(clean))
                {
                    MessageBox.Show(L("Select an app from the table or type its name/ID.", "اختر برنامجاً من الجدول أو اكتب اسمه/الـ ID."), "MouAla Care");
                    return;
                }
                string cmd = isExactId
                    ? $"winget install --id \"{clean}\" -e --accept-package-agreements --accept-source-agreements"
                    : $"winget install \"{clean}\" --accept-package-agreements --accept-source-agreements";
                if (Confirm(L($"Run command:\n{cmd}?", $"تنفيذ أمر التثبيت:\n{cmd}؟")))
                {
                    SystemEngine.RunCmd(cmd, "Winget Install - " + clean);
                    Log("Winget install: " + clean);
                }
            }

            wgBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    _ = RunWgSearchAsync();
                }
            };

            wgGrid.MouseDoubleClick += (s, e) =>
            {
                if (wgGrid.SelectedItem is WingetAppRow row)
                    InstallWingetTarget(row.Id, true);
            };

            wgRow.Children.Add(wgBox);
            wgRow.Children.Add(MakeBtn(L("🔍 Search Winget", "🔍 بحث في Winget"), L("Searches Winget and lists matching apps & IDs", "يبحث في Winget ويعرض البرامج المطابقة مع الـ ID الخاص بها"), "safe", () => _ = RunWgSearchAsync(), true, 165));
            wgRow.Children.Add(MakeBtn(L("⬇ Install Selected", "⬇ تثبيت المحدد"), L("Installs the selected app using its exact Winget ID (--id -e)", "يثبّت البرنامج المحدد من الجدول باستخدام كود ID الدقيق"), "confirm", () =>
            {
                if (wgGrid.SelectedItem is WingetAppRow row) InstallWingetTarget(row.Id, true);
                else MessageBox.Show(L("Select a row from the search results first.", "اختر برنامجاً من نتائج البحث أولاً."), "MouAla Care");
            }, false, 175));
            wgRow.Children.Add(MakeBtn(L("⚡ Direct Install", "⚡ تثبيت مباشر"), L("Auto-completes winget install --id (if ID) or winget install (if name) from the search box", "يكمل أمر التثبيت تلقائياً من مربع البحث سواء كتبت الاسم أو الـ ID"), "confirm", () =>
            {
                string raw = SystemEngine.SanitizeWingetInput(wgBox.Text);
                bool looksLikeId = raw.Contains('.') && !raw.Contains(' ');
                InstallWingetTarget(raw, looksLikeId);
            }, false, 165));

            wgStack.Children.Add(wgRow);
            wgStack.Children.Add(wgGrid);
            wgCard.Child = wgStack;
            sp.Children.Add(wgCard);

            var drvHdr = MakeSectionHeader(L("Installed Signed Drivers (Loading...)", "التعريفات المثبّتة (جارٍ التحميل...)"));
            sp.Children.Add(drvHdr);

            var grid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 360 };
            grid.Columns.Add(new DataGridTextColumn { Header = L("Device", "الجهاز"), Binding = new System.Windows.Data.Binding("Device"), Width = 280 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Signature", "التوقيع"), Binding = new System.Windows.Data.Binding("Status"), Width = 120 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Provider", "المزود"), Binding = new System.Windows.Data.Binding("Provider"), Width = 180 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Version", "الإصدار"), Binding = new System.Windows.Data.Binding("Version"), Width = 120 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Date", "التاريخ"), Binding = new System.Windows.Data.Binding("Date"), Width = 100 });
            grid.Columns.Add(new DataGridTextColumn { Header = "INF", Binding = new System.Windows.Data.Binding("Inf"), Width = 110 });
            sp.Children.Add(grid);

            _ = Task.Run(() => SystemEngine.GetDrivers()).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    Dispatcher.Invoke(() =>
                    {
                        grid.ItemsSource = t.Result;
                        drvHdr.Text = L($"Installed Signed Drivers ({t.Result.Count} drivers)", $"التعريفات المثبّتة ({t.Result.Count} تعريف)");
                    });
                }
            });

            return sp;
        }

        private UIElement BuildLicensePage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("🔑 Windows & Office License Diagnostics & System Reports", "🔑 فحص تراخيص ويندوز وأوفيس وتصدير التقارير")));

            var wpAct = new WrapPanel();
            wpAct.Children.Add(MakeBtn(L("🔎 Windows License (slmgr)", "🔎 تفاصيل ترخيص ويندوز"), L("Runs slmgr.vbs /dlv & /xpr", "يعرض تفاصيل تفعيل ويندوز الرسمية"), "safe",
                () => SystemEngine.RunPowerShell("cscript //nologo \"$env:WINDIR\\System32\\slmgr.vbs\" /dlv; cscript //nologo \"$env:WINDIR\\System32\\slmgr.vbs\" /xpr", "Windows License"), true, 225));
            wpAct.Children.Add(MakeBtn(L("📦 Office Status (OSPP)", "📦 حالة ترخيص أوفيس"), L("Finds OSPP.VBS and checks Office activation", "يفحص تفعيل أوفيس عبر OSPP.VBS"), "safe",
                () => SystemEngine.RunPowerShell("$p=Get-ChildItem 'C:\\Program Files\\Microsoft Office','C:\\Program Files (x86)\\Microsoft Office' -Filter OSPP.VBS -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1; if($p){cscript //nologo $p.FullName /dstatus} else {Write-Host 'OSPP.VBS not found' -ForegroundColor Yellow}", "Office OSPP"), false, 210));
            wpAct.Children.Add(MakeBtn(L("⚙ Activation Settings", "⚙ إعدادات التفعيل"), L("Opens ms-settings:activation", "يفتح صفحة تفعيل ويندوز"), "safe",
                () => SystemEngine.RunTool("ms-settings:activation"), false, 195));
            wpAct.Children.Add(MakeBtn(L("▤ Export HTML Report", "▤ تصدير تقرير HTML شامل"), L("Exports hardware, identity, health & SMART report to Documents\\MouAlaCare", "يصدّر تقريراً شاملاً بصيغة HTML"), "safe",
                () => _ = ExportHtmlReportAsync(), false, 215));
            wpAct.Children.Add(MakeBtn(L("📂 Open Reports Folder", "📂 فتح مجلد التقارير"), L("Opens Documents\\MouAlaCare", "يفتح مجلد التقارير المحفوظة"), "safe",
                () => SystemEngine.RunTool("explorer.exe", SystemEngine.GetReportsDirectory()), false, 195));
            sp.Children.Add(wpAct);

            var keyRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 12) };
            var keyBox = new TextBox { Style = (Style)FindResource("McTextBox"), Width = 310, Margin = new Thickness(0, 0, 10, 0), Text = "XXXXX-XXXXX-XXXXX-XXXXX-XXXXX" };
            keyRow.Children.Add(keyBox);
            keyRow.Children.Add(MakeBtn(L("🔑 Install Product Key", "🔑 تثبيت مفتاح رسمي"), L("Runs slmgr /ipk + /ato with your official Windows key", "يثبّت مفتاح ويندوز الرسمي ويفعّله"), "confirm", () =>
            {
                string k = keyBox.Text.Trim().ToUpperInvariant();
                if (k.Length != 29 || !k.Contains("-")) { MessageBox.Show(L("Enter a valid 25-character key.", "أدخل مفتاحاً صحيحاً من 25 خانة."), "MouAla Care"); return; }
                if (Confirm(L("Install and activate this Windows product key?", "تثبيت وتفعيل هذا المفتاح؟")))
                    SystemEngine.RunPowerShell($"cscript //nologo \"$env:WINDIR\\System32\\slmgr.vbs\" /ipk {k}; cscript //nologo \"$env:WINDIR\\System32\\slmgr.vbs\" /ato", "Install Key");
            }, false, 210));
            sp.Children.Add(keyRow);

            sp.Children.Add(MakeSectionHeader(L("Detected Local Windows License & BIOS OEM Key", "حالة تفعيل ويندوز ومفتاح OEM في BIOS")));
            var card = new Border { Style = (Style)FindResource("McCard") };
            var info = new StackPanel();
            var edTxt = new TextBlock { Text = L("Reading license info...", "جارٍ قراءة بيانات الترخيص..."), Foreground = (Brush)FindResource("ForeBrush"), FontSize = 14, FontWeight = FontWeights.Bold };
            var stTxt = new TextBlock { Text = "", Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12.5, Margin = new Thickness(0, 4, 0, 8) };
            var oemTxt = new TextBlock { Text = "", Foreground = (Brush)FindResource("AccentBrush"), FontFamily = new FontFamily("Consolas"), FontSize = 13.5, Margin = new Thickness(0, 0, 0, 10) };
            var bRow = new WrapPanel();

            info.Children.Add(edTxt);
            info.Children.Add(stTxt);
            info.Children.Add(oemTxt);
            info.Children.Add(bRow);
            card.Child = info;
            sp.Children.Add(card);

            _ = Task.Run(() => SystemEngine.GetLicenseInfo()).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    var lic = t.Result;
                    Dispatcher.Invoke(() =>
                    {
                        edTxt.Text = $"Windows: {lic.WindowsEdition}";
                        stTxt.Text = $"Status: {lic.WindowsStatus}  |  Installed Key Suffix: {lic.PartialKey}";
                        oemTxt.Text = string.IsNullOrEmpty(lic.OemKey)
                            ? L("No OEM key found in BIOS (Digital License may be active)", "لا يوجد مفتاح OEM في BIOS (قد يكون التفعيل رقمياً)")
                            : "OEM Key: •••••-•••••-•••••-•••••-" + lic.OemKey.Substring(Math.Max(0, lic.OemKey.Length - 5));

                        if (!string.IsNullOrEmpty(lic.OemKey))
                        {
                            bRow.Children.Add(MakeBtn(L("👁 Reveal OEM Key", "👁 إظهار مفتاح OEM"), L("Shows full BIOS OEM key on screen", "يعرض مفتاح OEM الكامل"), "confirm", () => oemTxt.Text = "OEM Key: " + lic.OemKey, false, 175));
                            bRow.Children.Add(MakeBtn(L("📋 Copy OEM Key", "📋 نسخ مفتاح OEM"), L("Copies BIOS OEM key to clipboard", "ينسخ مفتاح OEM للحافظة"), "confirm", () => { Clipboard.SetText(lic.OemKey); Log("OEM key copied."); }, false, 175));
                        }
                    });
                }
            });

            return sp;
        }

        private async Task ExportHtmlReportAsync()
        {
            Log(L("Generating full HTML report...", "جارٍ إنشاء تقرير HTML الشامل..."));
            bool isAr = _settings.IsArabic;
            string path = await Task.Run(() =>
            {
                var snap = _lastSnap ?? SystemEngine.SampleHardware();
                var id = _cachedIdentity ?? ItEngineerEngine.GetPcIdentitySummary(isAr);
                var disks = MaintenanceEngine.GetDiskSmartInfo(isAr);
                return SystemEngine.ExportFullHtmlReport(snap, id, _lastFindings, disks);
            });
            Log(L("Exported HTML report: ", "تم تصدير تقرير HTML: ") + path);
            SystemEngine.RunTool(path);
        }

        private UIElement BuildSettingsPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("Appearance, Preferences & Utilities", "المظهر والإعدادات والأدوات السريعة")));

            var card = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var inner = new StackPanel();
            inner.Children.Add(new TextBlock { Text = "MouAla Care v8.0 (IT Pro — Lean Edition) • .NET 8 LTS Pure WPF", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("AccentBrush") });
            inner.Children.Add(new TextBlock { Text = L("Portable, Defender-friendly, zero background tray lock. Settings saved in %LOCALAPPDATA%\\MouAlaCare\\settings.json.", "نسخة محمولة وخفيفة متوافقة مع Defender بدون تعليق في شريط المهام. تُحفظ الإعدادات في %LOCALAPPDATA%\\MouAlaCare\\settings.json."), Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, 4, 0, 14), TextWrapping = TextWrapping.Wrap });

            var wp1 = new WrapPanel();
            wp1.Children.Add(MakeBtn(L("🌐 Language: العربية / EN", "🌐 اللغة: عربي / EN"), L("Switches UI language and direction", "يبدّل لغة الواجهة واتجاهها فوراً"), "safe", () => LangBtn_Click(null, null), true, 210));
            wp1.Children.Add(MakeBtn(_settings.IsDarkTheme ? L("☀ Switch to Light Theme", "☀ التبديل للمظهر الفاتح") : L("🌙 Switch to Dark Theme", "🌙 التبديل للمظهر الداكن"), L("Toggles Dark and Light themes", "يبدّل بين الوضع الليلي والنهاري"), "safe", () => ThemeBtn_Click(null, null), false, 215));
            wp1.Children.Add(MakeBtn(
                L($"☕ Coffee Awake [{(_coffeeAwake ? "ON" : "OFF")}]", $"☕ منع النوم [{(_coffeeAwake ? "مفعّل" : "متوقف")}]"),
                L("Keeps PC & display awake via native Win32 API while MouAla Care is open", "يمنع الجهاز والشاشة من النوم عبر واجهة ويندوز الأصلية طالما البرنامج مفتوح"),
                "safe", () => ToggleCoffeeAwake(), _coffeeAwake, 215));
            inner.Children.Add(wp1);

            inner.Children.Add(MakeSectionHeader(L("Accent Color", "لون التمييز الأساسي")));
            var wpAcc = new WrapPanel();
            foreach (var acc in new[] { ("Cyan", "سماوي Cyan"), ("Violet", "بنفسجي Violet"), ("Emerald", "زمردي Emerald"), ("Orange", "برتقالي Orange") })
            {
                string key = acc.Item1;
                wpAcc.Children.Add(MakeBtn(L(key, acc.Item2), L("Apply accent color", "تطبيق لون التمييز"), "safe", () =>
                {
                    _settings.AccentColor = key;
                    SystemEngine.SaveSettings(_settings);
                    ApplyThemeAndAccent();
                    BuildSidebar();
                    ShowPage("settings");
                }, _settings.AccentColor == key, 155));
            }
            inner.Children.Add(wpAcc);

            var wpMisc = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            wpMisc.Children.Add(MakeBtn(L("📂 Open Data Folder", "📂 فتح مجلد الإعدادات"), L("Opens %LOCALAPPDATA%\\MouAlaCare", "يفتح مجلد الإعدادات والسجلات"), "safe", () => SystemEngine.RunTool("explorer.exe", SystemEngine.GetDataDirectory()), false, 200));
            wpMisc.Children.Add(MakeBtn(L("📂 Open Reports Folder", "📂 فتح مجلد التقارير"), L("Opens Documents\\MouAlaCare", "يفتح مجلد التقارير"), "safe", () => SystemEngine.RunTool("explorer.exe", SystemEngine.GetReportsDirectory()), false, 200));
            wpMisc.Children.Add(MakeBtn(L("💻 Open Admin CMD", "💻 فتح CMD كمسؤول"), L("Opens elevated Command Prompt", "يفتح موجه الأوامر كمسؤول"), "safe", () => SystemEngine.RunTool("cmd.exe"), false, 185));
            wpMisc.Children.Add(MakeBtn(L("⚡ Open Admin PowerShell", "⚡ فتح PowerShell كمسؤول"), L("Opens elevated PowerShell", "يفتح PowerShell كمسؤول"), "safe", () => SystemEngine.RunTool("powershell.exe"), false, 205));
            inner.Children.Add(wpMisc);

            card.Child = inner;
            sp.Children.Add(card);
            return sp;
        }
        #endregion
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MouAlaCare.Controls;
using MouAlaCare.Models;
using MouAlaCare.Services;

namespace MouAlaCare
{
    public partial class MainWindow
    {
        private void UpdateLiveUi(HardwareSnapshot d)
        {
            TopTelemetryTxt.Text = $"CPU {d.CpuLoad:N0}%  •  RAM {d.RamPercent:N0}%  •  C: {d.DriveFreeGB:N0} GB";

            if (_currentPage == "home" && _homeCpuVal != null)
            {
                _homeCpuSub.Text = d.CpuName;
                _homeRamSub.Text = $"{d.RamUsedGB:N1} / {d.RamTotalGB:N1} GB";
                _homeDiskSub.Text = $"{d.DriveName} • {d.DriveFreeGB:N1} GB " + L("free", "متاحة");

                _homeOsVal.Text = d.UptimeText;
                _homeOsSub.Text = $"{d.OsCaption} | {d.BoardName}";
                if (_homeGpuVal != null) _homeGpuVal.Text = string.IsNullOrWhiteSpace(d.GpuName) ? L("Not detected", "غير معروف") : d.GpuName;
                if (_homeGpuSub != null) _homeGpuSub.Text = d.GpuLoadPercent.HasValue
                    ? L($"GPU usage {d.GpuLoadPercent.Value:N0}% • Temperature sensor not available", $"استخدام الكارت {d.GpuLoadPercent.Value:N0}% • حساس الحرارة غير متاح")
                    : L("GPU usage unavailable • Temperature sensor not available", "استخدام الكارت غير متاح • حساس الحرارة غير متاح");
                if (d.GpuLoadPercent.HasValue) UpdateStatusCard(_homeGpuBar, null, d.GpuLoadPercent.Value, "%", false);
                UpdateStatusCard(_homeCpuBar, _homeCpuVal, d.CpuLoad);
                UpdateStatusCard(_homeRamBar, _homeRamVal, d.RamPercent);
                UpdateStatusCard(_homeDiskBar, _homeDiskVal, d.DrivePercent);
            }
        }

        private async Task RunHealthScanAsync(bool showOverlay = true)
        {
            if (_homeHealth != null) _homeHealth.SetScore(null, _settings.IsArabic);
            bool isAr = _settings.IsArabic;
            var res = showOverlay
                ? await RunWithLoadingAsync(
                    L("Running system health audit...", "جاري فحص صحة الجهاز..."),
                    () => Task.Run(() => SystemEngine.RunHealthAudit(isAr)))
                : await Task.Run(() => SystemEngine.RunHealthAudit(isAr));
            _lastScore = res.Score;
            _lastFindings = res.Findings;
            if (_homeHealth != null) _homeHealth.SetScore(_lastScore, _settings.IsArabic);
            if (_homeFindingsGrid != null) _homeFindingsGrid.ItemsSource = _lastFindings;
            string doneMsg = L($"Health scan complete: {_lastScore}%", $"اكتمل فحص صحة الجهاز: {_lastScore}%");
            Log(doneMsg);
            if (showOverlay) ShowToast(doneMsg);
        }

        private void FixSelectedFinding(HealthFinding f)
        {
            if (f == null || string.IsNullOrWhiteSpace(f.FixKey))
            {
                ShowToast(L("This item is already healthy! Select a warning row to fix it.", "هذا العنصر سليم بالفعل! اختر صفاً يحتوي على تحذير لحلّه."));
                return;
            }
            switch (f.FixKey)
            {
                case "cleanup":   ShowPage("cleanup"); break;
                case "smart":     ShowPage("smart"); break;
                case "processes": SystemEngine.RunTool("taskmgr.exe"); break;
                case "reboot":
                    if (Confirm(L("Restart Windows now to finish pending updates?", "إعادة تشغيل الجهاز الآن لإكمال التحديثات؟")))
                        SystemEngine.RunTool("shutdown.exe", "/r /t 0");
                    break;
                case "drivers":
                    if (Confirm(L("Rescan Plug-and-Play devices and open Drivers tab?", "إعادة فحص التعريفات وفتح تبويب التعريفات؟")))
                    {
                        SystemEngine.RunConsoleTool("pnputil.exe", new[] { "/scan-devices" }, "Scan Devices");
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
                    ShowToast(L("MAC address copied.", "تم نسخ عنوان MAC للحافظة."));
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

            // Overview: health score + live hardware cards. All percentages are sampled from Windows APIs.
            var overviewHeader = new TextBlock
            {
                Text = L("SYSTEM OVERVIEW", "نظرة عامة على النظام"),
                Foreground = (Brush)FindResource("MutedBrush"), FontSize = 11.5,
                FontWeight = FontWeights.Bold, Margin = new Thickness(2, 2, 0, 8)
            };
            root.Children.Add(overviewHeader);

            var mainGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(222) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _homeHealth = new HealthThermometerControl();
            _homeHealth.RescanRequested += () => _ = RunHealthScanAsync();
            _homeHealth.SetScore(_lastScore, _settings.IsArabic);
            Grid.SetColumn(_homeHealth, 0);
            mainGrid.Children.Add(_homeHealth);

            var cardsGrid = new Grid();
            cardsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            cardsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 3; i++) cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border MakeMetricCard(string iconGlyph, string title, out TextBlock valTxt, out TextBlock subTxt, Action onClick, out ProgressBar bar)
            {
                var card = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(5), Cursor = Cursors.Hand, Padding = new Thickness(16, 14, 16, 14), MinHeight = 122 };
                card.MouseEnter += (s, e) => card.BorderBrush = (Brush)FindResource("AccentBrush");
                card.MouseLeave += (s, e) => card.BorderBrush = (Brush)FindResource("BorderBrushSoft");

                var sp = new StackPanel();
                var hdrRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var iconBadge = new Border
                {
                    Width = 26, Height = 26, CornerRadius = new CornerRadius(6),
                    Background = (Brush)FindResource("Panel2Brush"),
                    Margin = new Thickness(0, 0, 9, 0),
                    Child = new TextBlock
                    {
                        Text = iconGlyph,
                        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                        FontSize = 13,
                        Foreground = (Brush)FindResource("AccentBrush"),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                hdrRow.Children.Add(iconBadge);
                hdrRow.Children.Add(new TextBlock { Text = title, Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                sp.Children.Add(hdrRow);

                valTxt = new TextBlock { Text = "--", Foreground = (Brush)FindResource("ForeBrush"), FontSize = 24, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 10, 0, 4), TextTrimming = TextTrimming.CharacterEllipsis };
                subTxt = new TextBlock { Text = L("Waiting for telemetry...", "في انتظار بيانات الجهاز..."), Foreground = (Brush)FindResource("MutedBrush"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
                bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 6, Margin = new Thickness(0, 10, 0, 0), Value = 0 };
                sp.Children.Add(valTxt);
                sp.Children.Add(subTxt);
                sp.Children.Add(bar);
                card.Child = sp;
                card.MouseLeftButtonUp += (s, e) => onClick();
                return card;
            }

            var cCpu = MakeMetricCard("\uE950", L("Processor", "المعالج"), out _homeCpuVal, out _homeCpuSub, () => SystemEngine.RunTool("taskmgr.exe"), out _homeCpuBar);
            var cRam = MakeMetricCard("\uE964", L("Memory", "الذاكرة"), out _homeRamVal, out _homeRamSub, () => SystemEngine.RunTool("taskmgr.exe"), out _homeRamBar);
            var cDsk = MakeMetricCard("\uEDA2", L("System Drive", "قرص النظام"), out _homeDiskVal, out _homeDiskSub, () => ShowPage("smart"), out _homeDiskBar);
            var cGpu = MakeMetricCard("\uE7F4", L("Graphics", "كارت الشاشة"), out _homeGpuVal, out _homeGpuSub, () => SystemEngine.RunTool("taskmgr.exe"), out _homeGpuBar);
            var cOs = MakeMetricCard("\uE916", L("Uptime & OS", "مدة التشغيل والنظام"), out _homeOsVal, out _homeOsSub, () => ShowPage("license"), out var osBar);
            osBar.Visibility = Visibility.Collapsed;

            Grid.SetRow(cCpu, 0); Grid.SetColumn(cCpu, 0);
            Grid.SetRow(cRam, 0); Grid.SetColumn(cRam, 1);
            Grid.SetRow(cDsk, 0); Grid.SetColumn(cDsk, 2);
            Grid.SetRow(cGpu, 1); Grid.SetColumn(cGpu, 0);
            Grid.SetRow(cOs, 1); Grid.SetColumn(cOs, 1); Grid.SetColumnSpan(cOs, 2);
            cardsGrid.Children.Add(cCpu); cardsGrid.Children.Add(cRam); cardsGrid.Children.Add(cDsk);
            cardsGrid.Children.Add(cGpu); cardsGrid.Children.Add(cOs);

            Grid.SetColumn(cardsGrid, 2);
            mainGrid.Children.Add(cardsGrid);
            root.Children.Add(mainGrid);

            // Quick Actions Row
            var quickRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            quickRow.Children.Add(MakeBtn(L("📄 Export System Report (HTML)", "📄 تصدير تقرير النظام (HTML)"), L("Generates a full printable system & SMART HTML report", "يصدّر تقريراً شاملاً للجهاز وصحة الأقراص بصيغة HTML"), "safe", () => _ = ExportSystemHtmlReportAsync(), true, 235));
            quickRow.Children.Add(MakeBtn(L("✚ Live DISM + SFC", "✚ الإصلاح الحي DISM+SFC"), L("Open Live System Repair", "فتح أداة الإصلاح الحي"), "safe", () => ShowPage("repair"), false, 195));
            quickRow.Children.Add(MakeBtn(L("🛒 App Catalog (WinUtil)", "🛒 كتالوج البرامج (WinUtil)"), L("Opens categorized Winget App Catalog", "يفتح كتالوج برامج Winget المصنّف بالتبويبات"), "safe", () => { var w = new WingetCatalogWindow(_settings.IsArabic) { Owner = this }; w.ShowDialog(); }, false, 225));
            quickRow.Children.Add(MakeBtn(L("⚡ WinUtil Tweaks", "⚡ تحسينات WinUtil"), L("Opens Chris Titus style Windows Tweaks (offline & reversible)", "يفتح قسم تحسينات ويندوز بأسلوب Chris Titus الآمنة والقابلة للتراجع"), "safe", () => ShowPage("tweaks"), false, 190));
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

    }
}

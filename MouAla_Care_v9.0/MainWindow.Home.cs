using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Shapes;
using System.Windows.Interop;
using System.Windows.Documents;
using System.Windows.Controls.Primitives;
using System.Collections.Generic;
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

        private async Task RunQuickBoostInteractiveAsync()
        {
            bool ar = _settings.IsArabic;
            QuickBoostResult res = await RunWithLoadingAsync(
                L("Running Quick Boost (RAM, Standby List, Temp & DNS)...",
                  "جاري التنظيف والتسريع الفوري (الرام، الكاش، الملفات المؤقتة وDNS)..."),
                () => Task.Run(() => QuickBoostEngine.RunQuickBoost(step =>
                {
                    Dispatcher.Invoke(() => { if (LoadingText != null) LoadingText.Text = step; });
                }, ar)));

            await PollHardwareAsync();

            string toast = L(
                $"Boost done: ~{res.RamFreedMB:N0} MB RAM & {SystemEngine.FormatBytes(res.DiskFreedBytes)} disk freed.",
                $"اكتمل التسريع: تم تحرير ~{res.RamFreedMB:N0} MB رام و{SystemEngine.FormatBytes(res.DiskFreedBytes)} مساحة.");
            Log(toast);
            ShowToast(toast, durationMs: 4500);

            ShowQuickBoostReportDialog(res);
        }

        private void ShowQuickBoostReportDialog(QuickBoostResult res)
        {
            if (res == null) return;
            bool ar = _settings.IsArabic;

            Rect work = GetCurrentMonitorWorkAreaDip();
            var fitted = SystemEngine.ComputeFittedWindowBounds(
                work.Left, work.Top, work.Width, work.Height,
                desiredWidth: 660, desiredHeight: 540,
                desiredMinWidth: 500, desiredMinHeight: 400,
                margin: 24);

            var dlg = new Window
            {
                Title = L("Quick Boost & Clean Report", "تقرير التنظيف والتسريع الفوري"),
                Width = fitted.Width,
                Height = fitted.Height,
                MinWidth = fitted.MinWidth,
                MinHeight = fitted.MinHeight,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this.IsVisible ? this : null,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.None,
                FlowDirection = this.FlowDirection,
                FontFamily = this.FontFamily,
                Background = (Brush)FindResource("BgBrush"),
                Foreground = (Brush)FindResource("ForeBrush")
            };

            WindowChrome.SetWindowChrome(dlg, new WindowChrome
            {
                CaptionHeight = 40,
                CornerRadius = new CornerRadius(0),
                GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = new Thickness(0)
            });

            dlg.SourceInitialized += (_, __) =>
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(dlg).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        int darkVal = _settings.IsDarkTheme ? 1 : 0;
                        DwmSetWindowAttribute(hwnd, 20, ref darkVal, sizeof(int));
                        int roundVal = 2; // DWMWCP_ROUND
                        DwmSetWindowAttribute(hwnd, 33, ref roundVal, sizeof(int));
                    }
                }
                catch { }
            };

            dlg.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; dlg.Close(); }
            };

            var outerBorder = new Border
            {
                Background = (Brush)FindResource("BgBrush"),
                BorderBrush = (Brush)FindResource("BorderBrushSoft"),
                BorderThickness = new Thickness(1)
            };

            var shellGrid = new Grid();
            shellGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            shellGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            shellGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 1) Fluent 40px Title Bar matching MainWindow
            var titleBar = new Grid { Background = (Brush)FindResource("SideBrush") };
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            titleBar.Children.Add(new Border
            {
                BorderBrush = (Brush)FindResource("BorderBrushSoft"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                IsHitTestVisible = false
            });
            Grid.SetColumnSpan(titleBar.Children[0], 2);

            var titleLeft = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0)
            };
            titleLeft.Children.Add(new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(4),
                Background = (Brush)FindResource("Panel2Brush"),
                BorderBrush = (Brush)FindResource("BorderBrushSoft"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 0),
                Child = new TextBlock
                {
                    Text = "\uE945",
                    FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                    FontSize = 11,
                    Foreground = (Brush)FindResource("AccentBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });
            titleLeft.Children.Add(new TextBlock
            {
                Text = L("Quick Boost & Clean Report", "تقرير التنظيف والتسريع الفوري"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("ForeBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(titleLeft, 0);
            titleBar.Children.Add(titleLeft);

            var titleCloseBtn = new Button
            {
                Content = "\uE8BB",
                Style = (Style)FindResource("TitleBarCloseBtn")
            };
            WindowChrome.SetIsHitTestVisibleInChrome(titleCloseBtn, true);
            titleCloseBtn.Click += (_, __) => dlg.Close();
            Grid.SetColumn(titleCloseBtn, 1);
            titleBar.Children.Add(titleCloseBtn);

            Grid.SetRow(titleBar, 0);
            shellGrid.Children.Add(titleBar);

            // 2) Scrollable Body (strict 4px grid, 8px cards, isolated LTR numbers/units)
            var bodyScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(20, 16, 20, 16)
            };
            var body = new StackPanel();

            // Hero Status Header
            var heroDock = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var checkBadge = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(8),
                Background = (Brush)FindResource("Panel2Brush"),
                BorderBrush = (Brush)FindResource("GoodBrush"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "\uE73E",
                    FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                    FontSize = 16,
                    FontWeight = FontWeights.Bold,
                    Foreground = (Brush)FindResource("GoodBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            DockPanel.SetDock(checkBadge, Dock.Left);
            heroDock.Children.Add(checkBadge);

            var heroText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            heroText.Children.Add(new TextBlock
            {
                Text = L("Quick Boost & Clean completed successfully", "اكتمل التنظيف والتسريع الفوري بنجاح"),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("ForeBrush")
            });
            heroText.Children.Add(new TextBlock
            {
                Text = L("System services and your active foreground window were protected.",
                         "تمت حماية عمليات النظام والأمان والنافذة النشطة أثناء التنظيف."),
                FontSize = 12,
                Foreground = (Brush)FindResource("MutedBrush"),
                Margin = new Thickness(0, 2, 0, 0)
            });
            heroDock.Children.Add(heroText);
            body.Children.Add(heroDock);

            // Helper: Build isolated RTL-safe metric transition line (e.g. "من 21% إلى 17%")
            TextBlock BuildDeltaText(string prefixAr, string prefixEn, string beforeVal, string afterVal)
            {
                var tb = new TextBlock
                {
                    FontSize = 12,
                    Foreground = (Brush)FindResource("MutedBrush"),
                    Margin = new Thickness(0, 4, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                };
                if (ar)
                {
                    if (!string.IsNullOrEmpty(prefixAr)) tb.Inlines.Add(new Run(prefixAr + " "));
                    tb.Inlines.Add(new Run("من "));
                    tb.Inlines.Add(new Run(beforeVal) { FlowDirection = FlowDirection.LeftToRight, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("ForeBrush") });
                    tb.Inlines.Add(new Run(" إلى "));
                    tb.Inlines.Add(new Run(afterVal) { FlowDirection = FlowDirection.LeftToRight, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("GoodBrush") });
                }
                else
                {
                    if (!string.IsNullOrEmpty(prefixEn)) tb.Inlines.Add(new Run(prefixEn + " "));
                    tb.Inlines.Add(new Run(beforeVal) { FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("ForeBrush") });
                    tb.Inlines.Add(new Run(" → "));
                    tb.Inlines.Add(new Run(afterVal) { FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("GoodBrush") });
                }
                return tb;
            }

            // 3 KPI Cards (UniformGrid)
            var kpiGrid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 12) };

            Border MakeKpiCard(string label, string bigLtrValue, Brush valueBrush, UIElement subElement, Thickness margin)
            {
                var card = new Border
                {
                    Style = (Style)FindResource("McCard"),
                    Padding = new Thickness(14, 12, 14, 12),
                    Margin = margin
                };
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock
                {
                    Text = label,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("MutedBrush")
                });
                sp.Children.Add(new TextBlock
                {
                    Text = bigLtrValue,
                    FlowDirection = FlowDirection.LeftToRight,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    FontSize = 20,
                    FontWeight = FontWeights.Bold,
                    Foreground = valueBrush,
                    Margin = new Thickness(0, 6, 0, 2)
                });
                sp.Children.Add(subElement);
                card.Child = sp;
                return card;
            }

            var ramCard = MakeKpiCard(
                L("MEMORY RECLAIMED", "الذاكرة المحررة (RAM)"),
                $"~{res.RamFreedMB:N0} MB",
                (Brush)FindResource("GoodBrush"),
                BuildDeltaText("", "", $"{res.RamPercentBefore}%", $"{res.RamPercentAfter}%"),
                new Thickness(0, 0, 6, 0));

            var diskCard = MakeKpiCard(
                L("DISK SPACE FREED", "مساحة القرص المحررة"),
                SystemEngine.FormatBytes(res.DiskFreedBytes),
                (Brush)FindResource("ForeBrush"),
                new TextBlock
                {
                    Text = L("Safe temp & cache (>24h)", "ملفات مؤقتة وكاش آمن"),
                    FontSize = 12,
                    Foreground = (Brush)FindResource("MutedBrush"),
                    Margin = new Thickness(0, 4, 0, 0)
                },
                new Thickness(3, 0, 3, 0));

            var procCard = MakeKpiCard(
                L("CPU & BACKGROUND", "المعالج والعمليات"),
                ar ? $"{res.TrimmedProcessCount}" : $"{res.TrimmedProcessCount}",
                (Brush)FindResource("ForeBrush"),
                BuildDeltaText(
                    $"عملية محسّنة • المعالج",
                    $"trimmed • CPU",
                    $"{res.CpuPercentBefore:N0}%",
                    $"{res.CpuPercentAfter:N0}%"),
                new Thickness(6, 0, 0, 0));

            kpiGrid.Children.Add(ramCard);
            kpiGrid.Children.Add(diskCard);
            kpiGrid.Children.Add(procCard);
            body.Children.Add(kpiGrid);

            // Status Badges Strip (Standby List, DNS Cache, Power Plan)
            var statusRow = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 12) };
            TextBlock powerPlanValueTxt = null;
            Ellipse powerPlanDot = null;

            Border MakeStatusChip(string title, string val, bool ltrVal, Brush dotBrush, Thickness margin, out TextBlock valRef, out Ellipse dotRef)
            {
                var chip = new Border
                {
                    Background = (Brush)FindResource("CardBrush"),
                    BorderBrush = (Brush)FindResource("BorderBrushSoft"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = margin
                };
                var sp = new StackPanel();
                var topRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                dotRef = new Ellipse
                {
                    Width = 7,
                    Height = 7,
                    Fill = dotBrush,
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                topRow.Children.Add(dotRef);
                topRow.Children.Add(new TextBlock
                {
                    Text = title,
                    FontSize = 11,
                    Foreground = (Brush)FindResource("MutedBrush"),
                    VerticalAlignment = VerticalAlignment.Center
                });
                sp.Children.Add(topRow);

                valRef = new TextBlock
                {
                    Text = val,
                    FlowDirection = ltrVal ? FlowDirection.LeftToRight : dlg.FlowDirection,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("ForeBrush"),
                    Margin = new Thickness(0, 4, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                sp.Children.Add(valRef);
                chip.Child = sp;
                return chip;
            }

            statusRow.Children.Add(MakeStatusChip(
                L("Standby Memory List", "ذاكرة Standby List"),
                res.StandbyListPurged ? L("Purged", "تم التفريغ بنجاح") : L("Unavailable", "غير متاح"),
                false,
                (Brush)FindResource(res.StandbyListPurged ? "GoodBrush" : "MutedBrush"),
                new Thickness(0, 0, 6, 0),
                out _, out _));

            statusRow.Children.Add(MakeStatusChip(
                L("DNS Resolver Cache", "ذاكرة DNS"),
                res.DnsFlushed ? L("Flushed", "تم التحديث") : L("Skipped", "تعذّر"),
                false,
                (Brush)FindResource(res.DnsFlushed ? "GoodBrush" : "WarnBrush"),
                new Thickness(3, 0, 3, 0),
                out _, out _));

            statusRow.Children.Add(MakeStatusChip(
                L("Active Power Plan", "خطة الطاقة الحالية"),
                string.IsNullOrWhiteSpace(res.ActivePowerPlanName) ? "-" : res.ActivePowerPlanName,
                true,
                (Brush)FindResource(res.IsPowerSaverActive ? "WarnBrush" : "GoodBrush"),
                new Thickness(6, 0, 0, 0),
                out powerPlanValueTxt, out powerPlanDot));

            body.Children.Add(statusRow);

            // Conditional Power Saver Throttling Alert Card
            if (res.IsPowerSaverActive)
            {
                var pwrBanner = new Border
                {
                    Background = (Brush)FindResource("CardBrush"),
                    BorderBrush = (Brush)FindResource("WarnBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(14, 10, 14, 10),
                    Margin = new Thickness(0, 0, 0, 12)
                };
                var pwrDock = new DockPanel();
                var switchBtn = MakeBtn(
                    L("Switch to Balanced", "تحويل إلى متوازن"),
                    L("Removes Power Saver CPU throttling", "يزيل إبطاء سرعة المعالج الناتج عن وضع توفير الطاقة"),
                    "safe", () => { }, false, 155);
                switchBtn.Height = 32;
                switchBtn.Margin = new Thickness(12, 0, 0, 0);
                DockPanel.SetDock(switchBtn, Dock.Right);

                switchBtn.Click += async (_, __) =>
                {
                    switchBtn.IsEnabled = false;
                    bool ok = await Task.Run(QuickBoostEngine.SwitchToBalancedPowerPlan);
                    if (ok)
                    {
                        if (powerPlanValueTxt != null) powerPlanValueTxt.Text = "Balanced";
                        if (powerPlanDot != null) powerPlanDot.Fill = (Brush)FindResource("GoodBrush");
                        pwrBanner.Visibility = Visibility.Collapsed;
                        ShowToast(L("Power Plan switched to Balanced.", "تم تحويل خطة الطاقة إلى متوازن (Balanced)."));
                    }
                    else
                    {
                        switchBtn.IsEnabled = true;
                        ShowToast(L("Could not change Power Plan.", "تعذر تغيير خطة الطاقة."), isError: true);
                    }
                };

                pwrDock.Children.Add(switchBtn);
                pwrDock.Children.Add(new TextBlock
                {
                    Text = L("Windows is running on Power Saver, which throttles CPU clock speed.",
                             "الجهاز يعمل حالياً بوضع توفير الطاقة (Power Saver) مما يبطئ سرعة المعالج."),
                    Foreground = (Brush)FindResource("WarnBrush"),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                });
                pwrBanner.Child = pwrDock;
                body.Children.Add(pwrBanner);
            }

            // Side-by-Side Top Resource Consumers Cards (clean LTR process names + LTR metric pills)
            var consumersGrid = new UniformGrid { Columns = 2 };

            Border MakeConsumersCard(string title, List<ProcessResourceSample> items, Func<ProcessResourceSample, string> metricFormatter, Thickness margin)
            {
                var card = new Border
                {
                    Style = (Style)FindResource("McCard"),
                    Padding = new Thickness(14, 12, 14, 12),
                    Margin = margin
                };
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock
                {
                    Text = title,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("ForeBrush"),
                    Margin = new Thickness(0, 0, 0, 8)
                });

                if (items == null || items.Count == 0)
                {
                    sp.Children.Add(new TextBlock
                    {
                        Text = L("No heavy apps detected right now.", "لا توجد برامج تستهلك موارد عالية حالياً."),
                        FontSize = 12,
                        Foreground = (Brush)FindResource("MutedBrush")
                    });
                }
                else
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        var item = items[i];
                        var rowBorder = new Border
                        {
                            BorderBrush = (Brush)FindResource("BorderBrushSoft"),
                            BorderThickness = i < items.Count - 1 ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                            Padding = new Thickness(0, 6, 0, 6)
                        };
                        var rowGrid = new Grid();
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        var nameTxt = new TextBlock
                        {
                            Text = item.Name,
                            FlowDirection = FlowDirection.LeftToRight,
                            HorizontalAlignment = HorizontalAlignment.Left,
                            FontSize = 12,
                            FontWeight = FontWeights.Medium,
                            Foreground = (Brush)FindResource("ForeBrush"),
                            VerticalAlignment = VerticalAlignment.Center,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        };
                        Grid.SetColumn(nameTxt, 0);
                        rowGrid.Children.Add(nameTxt);

                        var metricPill = new Border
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
                                Text = metricFormatter(item),
                                FlowDirection = FlowDirection.LeftToRight,
                                FontFamily = new FontFamily("Segoe UI Variable Text, Consolas"),
                                FontSize = 11,
                                FontWeight = FontWeights.SemiBold,
                                Foreground = (Brush)FindResource("MutedBrush")
                            }
                        };
                        Grid.SetColumn(metricPill, 1);
                        rowGrid.Children.Add(metricPill);

                        rowBorder.Child = rowGrid;
                        sp.Children.Add(rowBorder);
                    }
                }

                card.Child = sp;
                return card;
            }

            consumersGrid.Children.Add(MakeConsumersCard(
                L("Top CPU Consumers", "أكثر البرامج استهلاكاً للمعالج"),
                res.HeavyCpuApps,
                p => $"{p.CpuPercent:N1}%  •  {p.RamMB:N0} MB",
                new Thickness(0, 0, 6, 0)));

            consumersGrid.Children.Add(MakeConsumersCard(
                L("Top RAM Consumers", "أكثر البرامج استهلاكاً للرام"),
                res.HeavyRamApps,
                p => $"{p.RamMB:N0} MB",
                new Thickness(6, 0, 0, 0)));

            body.Children.Add(consumersGrid);
            bodyScroll.Content = body;
            Grid.SetRow(bodyScroll, 1);
            shellGrid.Children.Add(bodyScroll);

            // 3) Fluent Footer Action Bar
            var footer = new Border
            {
                Background = (Brush)FindResource("SideBrush"),
                BorderBrush = (Brush)FindResource("BorderBrushSoft"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 10, 16, 10)
            };
            var footerDock = new DockPanel();

            var footerBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(footerBtns, Dock.Right);

            var copyBtn = new Button
            {
                Content = L("Copy Report", "نسخ التقرير"),
                Style = (Style)FindResource("McButton"),
                Height = 34,
                Padding = new Thickness(14, 4, 14, 4),
                Margin = new Thickness(0, 0, 8, 0)
            };
            copyBtn.Click += (_, __) =>
            {
                try
                {
                    Clipboard.SetText(QuickBoostEngine.FormatBoostSummary(res, ar));
                    copyBtn.Content = L("Copied ✓", "تم النسخ ✓");
                }
                catch { }
            };

            var doneBtn = new Button
            {
                Content = L("Done", "تم"),
                Style = (Style)FindResource("McPrimaryButton"),
                Height = 34,
                MinWidth = 96,
                Padding = new Thickness(18, 4, 18, 4),
                IsDefault = true,
                IsCancel = true
            };
            doneBtn.Click += (_, __) => dlg.Close();

            footerBtns.Children.Add(copyBtn);
            footerBtns.Children.Add(doneBtn);
            footerDock.Children.Add(footerBtns);

            footerDock.Children.Add(new TextBlock
            {
                Text = L("Esc to close", "اضغط Esc للإغلاق"),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            });

            footer.Child = footerDock;
            Grid.SetRow(footer, 2);
            shellGrid.Children.Add(footer);

            outerBorder.Child = shellGrid;
            dlg.Content = outerBorder;
            dlg.ShowDialog();
        }

        private async Task OpenVirtualMemoryAdvisorAsync()
        {
            bool ar = _settings.IsArabic;
            var info = await Task.Run(() =>
            {
                double freeGb = 0;
                try
                {
                    var d = new System.IO.DriveInfo("C");
                    if (d.IsReady) freeGb = d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                }
                catch { }

                double totalMb = 8192;
                int loadPct = 0;
                try
                {
                    var snap = SystemEngine.SampleHardware();
                    if (snap != null)
                    {
                        totalMb = Math.Max(1024, snap.RamTotalGB * 1024.0);
                        loadPct = (int)Math.Round(snap.RamPercent);
                    }
                }
                catch { }

                var rec = PagefileAdvisor.ComputeRecommendation(totalMb, loadPct, freeGb);
                return (totalMb, loadPct, freeGb, rec);
            });

            var rec = info.rec;
            string body = ar
                ? $"تنبيه مهم: لا يمكن زيادة سعة الرام (RAM) الفعلية برمجياً.\n\n" +
                  $"• الرام الحالية: {info.totalMb / 1024.0:N1} GB (الاستخدام: {info.loadPct}%)\n" +
                  $"• المساحة الحرة على C:: {info.freeGb:N1} GB\n" +
                  $"• التوصية للذاكرة الافتراضية (Pagefile): {rec.RecommendedInitialMB} MB – {rec.RecommendedMaxMB} MB\n" +
                  $"• ملاحظة: الذاكرة الافتراضية أبطأ من الرام الفعلية ولا تغني عن ترقية الشرائح.\n\n" +
                  $"هل تريد فتح إعدادات الأداء والذاكرة الافتراضية (sysdm.cpl) الآن؟"
                : $"Note: Physical RAM capacity cannot be increased in software.\n\n" +
                  $"• Installed RAM: {info.totalMb / 1024.0:N1} GB (Load: {info.loadPct}%)\n" +
                  $"• Free space on C:: {info.freeGb:N1} GB\n" +
                  $"• Recommended Pagefile: {rec.RecommendedInitialMB} MB – {rec.RecommendedMaxMB} MB\n" +
                  $"• Note: Pagefile is slower than physical RAM.\n\n" +
                  $"Open System Properties / Virtual Memory (sysdm.cpl) now?";

            if (Confirm(body))
                SystemEngine.RunTool("sysdm.cpl");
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
            var copyMacBtn = MakeBtn(L("Copy MAC", "نسخ MAC"), L("Copies Ethernet MAC address to clipboard", "ينسخ عنوان MAC لكرت الشبكة للحافظة"), "safe", () =>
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
                            $"PC: {id.ComputerName}   |   {(id.IsDomainJoined ? "Domain" : "Workgroup")}: {id.DomainOrWorkgroup}   |   MAC: {id.EthernetMac}   |   IP: {id.PrimaryIp}",
                            $"الجهاز: {id.ComputerName}   |   {(id.IsDomainJoined ? "الدومين" : "مجموعة العمل")}: {id.DomainOrWorkgroup}   |   MAC: {id.EthernetMac}   |   IP: {id.PrimaryIp}");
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

            // Quick Actions Row (1 primary CTA: Quick Boost & Clean)
            var quickRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            quickRow.Children.Add(MakeBtn(L("Quick Boost & Clean", "تنظيف وتسريع فوري"), L("Safely trims idle background RAM, purges Standby List, cleans safe >24h temp files, flushes DNS & reports heavy CPU/RAM apps", "يفرّغ الرام الخاملة وStandby List وينظف الملفات المؤقتة الآمنة (>24 ساعة) ويحدّث DNS ويعرض أكثر البرامج استهلاكاً للمعالج"), "safe", () => _ = RunQuickBoostInteractiveAsync(), true, 205));
            quickRow.Children.Add(MakeBtn(L("Export System Report (HTML)", "تصدير تقرير النظام (HTML)"), L("Generates a full printable system & SMART HTML report", "يصدّر تقريراً شاملاً للجهاز وصحة الأقراص بصيغة HTML"), "safe", () => _ = ExportSystemHtmlReportAsync(), false, 235));
            quickRow.Children.Add(MakeBtn(L("Live DISM + SFC", "الإصلاح الحي DISM+SFC"), L("Open Live System Repair", "فتح أداة الإصلاح الحي"), "safe", () => ShowPage("repair"), false, 195));
            quickRow.Children.Add(MakeBtn(L("App Catalog (WinUtil)", "كتالوج البرامج (WinUtil)"), L("Opens categorized Winget App Catalog", "يفتح كتالوج برامج Winget المصنّف بالتبويبات"), "safe", () => { var w = new WingetCatalogWindow(_settings.IsArabic) { Owner = this }; w.ShowDialog(); }, false, 225));
            quickRow.Children.Add(MakeBtn(L("WinUtil Tweaks", "تحسينات WinUtil"), L("Opens Chris Titus style Windows Tweaks (offline & reversible)", "يفتح قسم تحسينات ويندوز بأسلوب Chris Titus الآمنة والقابلة للتراجع"), "safe", () => ShowPage("tweaks"), false, 190));
            root.Children.Add(quickRow);

            // Health Center Findings
            var fndCard = new Border { Style = (Style)FindResource("McCard") };
            var fndStack = new StackPanel();
            var fndTop = new DockPanel();
            var fixBtn = MakeBtn(L("Fix Selected Issue", "حل المشكلة المحددة"), L("Executes the recommended fix for the selected row", "ينفّذ الحل المباشر للمشكلة المحددة"), "confirm", () =>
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
            DataGridSortHelper.Attach(_homeFindingsGrid);
            fndStack.Children.Add(_homeFindingsGrid);
            fndCard.Child = fndStack;
            root.Children.Add(fndCard);

            return root;
        }
        #endregion

    }
}

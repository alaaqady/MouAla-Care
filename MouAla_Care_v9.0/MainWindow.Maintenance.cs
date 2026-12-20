using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MouAlaCare.Models;
using MouAlaCare.Services;

namespace MouAlaCare
{
    public partial class MainWindow
    {
        private DataGrid _smartDisksGrid;
        private TextBlock _restoreCountLabel;

        // Live Visual Repair (DISM / SFC) persistent state
        private CancellationTokenSource _repairCts;
        private bool _repairRunning = false;
        private double _repairProgress = 0;
        private string _repairStatusText = "";
        private readonly StringBuilder _repairOutputLog = new StringBuilder();
        private ProgressBar _repairProgressBar;
        private TextBlock _repairStatusLabel;
        private TextBlock _repairPctLabel;
        private TextBox _repairConsoleBox;

        #region SECTION 5A: LIVE REPAIR, RESTORE POINTS & BSOD (NO DUPLICATES)
        private UIElement BuildRepairPage()
        {
            var sp = new StackPanel();

            // 1. System Restore Points Manager
            sp.Children.Add(MakeSectionHeader(L("System Restore Points Manager", "إدارة نقاط استعادة النظام (System Restore)")));
            var rpCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var rpStack = new StackPanel();

            var rpInfoRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            _restoreCountLabel = new TextBlock
            {
                Text = L("Checking restore points...", "جارٍ فحص نقاط الاستعادة..."),
                Foreground = (Brush)FindResource("AccentBrush"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_restoreCountLabel, Dock.Right);
            rpInfoRow.Children.Add(_restoreCountLabel);
            rpInfoRow.Children.Add(new TextBlock
            {
                Text = L("Create a safety checkpoint before major repairs or view & restore from existing points.",
                         "أنشئ نقطة استعادة آمنة قبل إجراء التعديلات المهمة، أو اعرض جميع النقاط المحفوظة واستعد منها."),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });
            rpStack.Children.Add(rpInfoRow);

            var rpBtns = new WrapPanel();
            rpBtns.Children.Add(MakeBtn(L("Create Restore Point", "إنشاء نقطة استعادة"), L("Creates a new Windows System Restore checkpoint on C:", "ينشئ نقطة استعادة جديدة للنظام"), "confirm", () => _ = CreateRestorePointInteractiveAsync(), true, 220));
            rpBtns.Children.Add(MakeBtn(L("View Restore Points", "عرض نقاط الاستعادة"), L("Displays all existing System Restore points with dates & restore wizard", "يعرض جدول جميع نقاط الاستعادة الموجودة وتواريخها"), "safe", () => OpenRestorePointsDialog(), false, 215));
            rpBtns.Children.Add(MakeBtn(L("Protection Settings", "إعدادات حماية النظام"), L("Opens SystemPropertiesProtection.exe", "يفتح إعدادات تفعيل ومساحة نقاط الاستعادة"), "safe", () => SystemEngine.RunTool("SystemPropertiesProtection.exe"), false, 200));
            rpStack.Children.Add(rpBtns);
            rpCard.Child = rpStack;
            sp.Children.Add(rpCard);
            _ = RefreshRestorePointCountAsync();

            // 2. Live Visual System Repair (DISM + SFC)
            sp.Children.Add(MakeSectionHeader(L("Live Visual System Repair (DISM & SFC)", "أداة إصلاح ملفات النظام المرئية الحية (DISM & SFC)")));
            var repCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var repStack = new StackPanel();

            var repBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            repBtns.Children.Add(MakeBtn(L("Live Full Repair (DISM + SFC)", "الإصلاح الشامل الحي (DISM + SFC)"), L("Runs DISM /RestoreHealth followed by SFC /scannow with live progress", "يشغّل DISM ثم SFC بالتتابع مع عرض التقدم والمخرجات لحظياً"), "confirm", () => _ = RunVisualRepairAsync("full"), true, 260));
            repBtns.Children.Add(MakeBtn(L("Live DISM RestoreHealth", "إصلاح الصورة DISM (حي)"), L("Runs DISM /Online /Cleanup-Image /RestoreHealth", "يفحص ويصلح صورة نظام ويندوز مباشرة"), "confirm", () => _ = RunVisualRepairAsync("dism"), false, 215));
            repBtns.Children.Add(MakeBtn(L("Live SFC /scannow", "فحص الملفات SFC (حي)"), L("Runs SFC /scannow with real-time progress", "يفحص ويصلح ملفات النظام المحمية لحظياً"), "confirm", () => _ = RunVisualRepairAsync("sfc"), false, 200));
            repBtns.Children.Add(MakeBtn(L("⏹ Stop Repair", "⏹ إيقاف الإصلاح"), L("Cancels the active DISM/SFC scan", "يوقف عملية الفحص الجارية"), "danger", () => StopVisualRepair(), false, 145));
            repBtns.Children.Add(MakeBtn(L("Clear Output", "مسح السجل"), L("Clears the repair console log", "يمسح نافذة مخرجات الإصلاح"), "safe", () => { _repairOutputLog.Clear(); _repairConsoleBox?.Clear(); }, false, 135));
            repStack.Children.Add(repBtns);

            var progHeader = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
            _repairPctLabel = new TextBlock { Text = $"{_repairProgress:N0}%", Foreground = (Brush)FindResource("AccentBrush"), FontSize = 12, FontWeight = FontWeights.Bold };
            DockPanel.SetDock(_repairPctLabel, Dock.Right);
            progHeader.Children.Add(_repairPctLabel);

            _repairStatusLabel = new TextBlock
            {
                Text = string.IsNullOrEmpty(_repairStatusText)
                    ? L("Ready. Select DISM, SFC, or Full Repair to begin.", "جاهز. اختر DISM أو SFC أو الإصلاح الشامل لبدء الفحص الحي.")
                    : _repairStatusText,
                Foreground = (Brush)FindResource("ForeBrush"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            progHeader.Children.Add(_repairStatusLabel);
            repStack.Children.Add(progHeader);

            _repairProgressBar = new ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = _repairProgress,
                Height = 10,
                Margin = new Thickness(0, 0, 0, 8),
                Foreground = (Brush)FindResource("AccentBrush"),
                Background = (Brush)FindResource("Panel2Brush"),
                BorderThickness = new Thickness(0)
            };
            repStack.Children.Add(_repairProgressBar);

            _repairConsoleBox = new TextBox
            {
                Height = 165,
                IsReadOnly = true,
                Background = (Brush)FindResource("BgBrush"),
                Foreground = (Brush)FindResource("ForeBrush"),
                BorderBrush = (Brush)FindResource("BorderBrushSoft"),
                BorderThickness = new Thickness(1),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                TextWrapping = TextWrapping.Wrap,
                Padding = new Thickness(8, 6, 8, 6),
                FlowDirection = FlowDirection.LeftToRight,
                Text = _repairOutputLog.ToString()
            };
            _repairConsoleBox.ScrollToEnd();
            repStack.Children.Add(_repairConsoleBox);

            repCard.Child = repStack;
            sp.Children.Add(repCard);

            // 3. Additional Non-Duplicate Diagnostics
            sp.Children.Add(MakeSectionHeader(L("Boot, Crash & System Diagnostics", "فحص الإقلاع والأعطال والوقت")));
            var extraWp = new WrapPanel();
            extraWp.Children.Add(MakeBtnAsync(L("BSOD & Crash Log", "سجل الشاشة الزرقاء"), L("Scans Event Log & Minidump for crashes (async)", "يفحص سجلات الأعطال وملفات Minidump"), "safe", async () =>
            {
                Log(L("Scanning BSOD & crash logs...", "جارٍ فحص سجلات الشاشة الزرقاء والأعطال..."));
                var crashes = await Task.Run(() => SystemEngine.ScanBsodAndCrashes(_settings.IsArabic));
                if (crashes.Count == 0) { MessageBox.Show(L("No matching diagnostic events or minidumps were found.", "لم يتم العثور على أحداث تشخيص مطابقة أو ملفات تفريغ."), "MouAla Care"); return; }
                var host = new DockPanel { Margin = new Thickness(10) };
                var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                var export = MakeBtn(L("Export CSV", "تصدير CSV"), L("Save diagnostic findings to a CSV report", "حفظ نتائج التشخيص في تقرير CSV"), "safe", () =>
                {
                    try
                    {
                        string path = SystemEngine.ExportDiagnosticsCsv(crashes, _settings.IsArabic);
                        MessageBox.Show(L("Report saved to:\n", "تم حفظ التقرير في:\n") + path, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    catch (Exception ex) { MessageBox.Show(L("Could not export report: ", "تعذر تصدير التقرير: ") + ex.Message, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning); }
                }, false, 125);
                actions.Children.Add(export);
                actions.Children.Add(MakeBtn(L("Reliability Monitor", "مراقب الموثوقية"), L("Open Windows Reliability Monitor", "فتح مراقب موثوقية ويندوز"), "safe", () => SystemEngine.RunTool("perfmon.exe", "/rel"), false, 175));
                actions.Children.Add(MakeBtn(L("Event Viewer", "عارض الأحداث"), L("Open Windows Event Viewer", "فتح عارض أحداث ويندوز"), "safe", () => SystemEngine.RunTool("eventvwr.msc"), false, 145));
                DockPanel.SetDock(actions, Dock.Top);
                host.Children.Add(actions);
                var dg = new DataGrid { Style = (Style)FindResource("McDataGrid"), ItemsSource = crashes, AutoGenerateColumns = false, IsReadOnly = true };
                dg.Columns.Add(new DataGridTextColumn { Header = L("Time", "الوقت"), Binding = new System.Windows.Data.Binding("Time"), Width = 145 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("Severity", "الخطورة"), Binding = new System.Windows.Data.Binding("Severity"), Width = 85 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("Event", "الحدث"), Binding = new System.Windows.Data.Binding("Type"), Width = 185 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("ID", "الرقم"), Binding = new System.Windows.Data.Binding("EventId"), Width = 55 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("Log", "السجل"), Binding = new System.Windows.Data.Binding("LogName"), Width = 95 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("Source", "المصدر"), Binding = new System.Windows.Data.Binding("Source"), Width = 125 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("Assessment", "التقييم"), Binding = new System.Windows.Data.Binding("Assessment"), Width = 245 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("Details", "التفاصيل"), Binding = new System.Windows.Data.Binding("Detail"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            DataGridSortHelper.Attach(dg);
                host.Children.Add(dg);
                var win = new Window { Title = L("Smart Diagnostics & Crash Analyzer", "التشخيص الذكي ومحلل الأعطال"), Width = 1180, Height = 560, MinWidth = 900, MinHeight = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this, FlowDirection = this.FlowDirection, Background = (Brush)FindResource("CardBrush"), Content = host };
                win.ShowDialog();
            }, false, 200));
            extraWp.Children.Add(MakeBtn(L("Boot Config (bcdedit)", "فحص الإقلاع bcdedit"), L("Inspects Boot Manager entries (read-only)", "يعرض إعدادات مدير الإقلاع"), "safe", () => SystemEngine.RunConsoleTool("bcdedit.exe", new[] { "/enum" }, "BCD Config"), false, 195));
            extraWp.Children.Add(MakeBtn(L("WinRE Status (reagentc)", "حالة الاسترداد WinRE"), L("Checks Windows Recovery Environment status", "يفحص حالة بيئة الاسترداد"), "safe", () => SystemEngine.RunConsoleTool("reagentc.exe", new[] { "/info" }, "WinRE"), false, 200));
            extraWp.Children.Add(MakeBtn(L("Sync Time (w32tm)", "مزامنة وقت النظام"), L("Forces Windows Time resync", "مزامنة الساعة فوراً"), "confirm", () => { if (Confirm(L("Resync Windows time?", "مزامنة الوقت الآن؟"))) SystemEngine.RunConsoleTool("w32tm.exe", new[] { "/resync", "/force" }, "Time Sync"); }, false, 180));
            extraWp.Children.Add(MakeBtn(L("Malware Removal (MRT)", "إزالة البرامج الضارة MRT"), L("Launches Microsoft MRT", "يشغّل أداة مايكروسوفت MRT"), "safe", () => SystemEngine.RunTool("mrt.exe"), false, 205));
            extraWp.Children.Add(MakeBtn(L("Windows Update", "تحديث ويندوز"), L("Opens Windows Update settings", "يفتح إعدادات تحديث ويندوز"), "safe", () => SystemEngine.RunTool("ms-settings:windowsupdate"), false, 170));
            sp.Children.Add(extraWp);

            return sp;
        }

        private async Task RefreshRestorePointCountAsync()
        {
            bool ar = _settings.IsArabic;
            var pts = await Task.Run(() => MaintenanceEngine.GetRestorePoints(ar));
            Dispatcher.Invoke(() =>
            {
                if (_restoreCountLabel != null)
                    _restoreCountLabel.Text = L($"Saved Points: {pts.Count}", $"عدد النقاط المحفوظة: {pts.Count}");
            });
        }

        private async Task CreateRestorePointInteractiveAsync()
        {
            string defaultName = $"MouAla Care ({DateTime.Now:yyyy-MM-dd HH:mm})";
            string chosenName = PromptInputDialog(
                L("Create System Restore Point", "إنشاء نقطة استعادة للنظام"),
                L("Enter a description for the new restore point:", "أدخل اسماً أو وصفاً لنقطة الاستعادة الجديدة:"),
                defaultName,
                L("Create Now", "إنشاء الآن"));

            if (chosenName == null) return;

            Log(L("Creating System Restore point... Please wait.", "جارٍ إنشاء نقطة استعادة للنظام... يرجى الانتظار."));
            var result = await MaintenanceEngine.CreateRestorePointAsync(chosenName, _settings.IsArabic);
            Log(result.Message);
            await RefreshRestorePointCountAsync();

            MessageBox.Show(result.Message, "MouAla Care", MessageBoxButton.OK, result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void OpenRestorePointsDialog()
        {
            var win = new Window
            {
                Title = L("System Restore Points Viewer", "عرض وإدارة نقاط استعادة النظام"),
                Width = 880,
                Height = 480,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this.IsVisible ? this : null,
                FlowDirection = this.FlowDirection,
                Background = (Brush)FindResource("CardBrush"),
                Foreground = (Brush)FindResource("ForeBrush")
            };

            var root = new DockPanel { Margin = new Thickness(14) };
            var headerTxt = new TextBlock
            {
                Text = L("Loading Windows System Restore points...", "جارٍ قراءة نقاط استعادة ويندوز..."),
                Foreground = (Brush)FindResource("AccentBrush"),
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            DockPanel.SetDock(headerTxt, Dock.Top);
            root.Children.Add(headerTxt);

            var dg = new DataGrid { Style = (Style)FindResource("McDataGrid"), Margin = new Thickness(0, 0, 0, 10) };
            dg.Columns.Add(new DataGridTextColumn { Header = "#", Binding = new System.Windows.Data.Binding("SequenceNumber"), Width = 65 });
            dg.Columns.Add(new DataGridTextColumn { Header = L("Date & Time", "التاريخ والوقت"), Binding = new System.Windows.Data.Binding("CreatedText"), SortMemberPath = "CreatedDate", Width = 175 });
            DataGridSortHelper.Attach(dg);
            dg.Columns.Add(new DataGridTextColumn { Header = L("Type", "النوع"), Binding = new System.Windows.Data.Binding("TypeText"), Width = 165 });
            dg.Columns.Add(new DataGridTextColumn { Header = L("Description", "الوصف"), Binding = new System.Windows.Data.Binding("Description"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });

            async Task ReloadAsync()
            {
                headerTxt.Text = L("Scanning restore points...", "جارٍ فحص نقاط الاستعادة...");
                bool ar = _settings.IsArabic;
                var pts = await Task.Run(() => MaintenanceEngine.GetRestorePoints(ar));
                dg.ItemsSource = pts;
                headerTxt.Text = pts.Count > 0
                    ? L($"Found {pts.Count} System Restore point(s) on this PC:", $"تم العثور على {pts.Count} نقطة استعادة محفوظة على الجهاز:")
                    : L("No System Restore points found yet.", "لا توجد نقاط استعادة محفوظة حالياً.");
                await RefreshRestorePointCountAsync();
            }

            var btnBar = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            btnBar.Children.Add(MakeBtnAsync(L("Create New Point", "إنشاء نقطة جديدة"), L("Create a restore point now", "إنشاء نقطة استعادة جديدة الآن"), "confirm", async () => { await CreateRestorePointInteractiveAsync(); await ReloadAsync(); }, true, 185));
            btnBar.Children.Add(MakeBtn(L("↩ Launch Restore Wizard", "↩ فتح معالج الاستعادة"), L("Opens rstrui.exe", "يفتح معالج الاستعادة الرسمي rstrui.exe"), "confirm", () => SystemEngine.RunTool("rstrui.exe"), false, 205));
            btnBar.Children.Add(MakeBtn(L("↻ Refresh", "↻ تحديث"), L("Reload restore points list", "إعادة فحص القائمة"), "safe", () => _ = ReloadAsync(), false, 125));

            DockPanel.SetDock(btnBar, Dock.Bottom);
            root.Children.Add(btnBar);
            root.Children.Add(dg);

            win.Content = root;
            win.Loaded += (s, e) => _ = ReloadAsync();
            win.ShowDialog();
        }

        private void AppendRepairLine(string line)
        {
            string entry = $"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}";
            _repairOutputLog.Append(entry);
            Dispatcher.Invoke(() =>
            {
                if (_repairConsoleBox != null)
                {
                    _repairConsoleBox.AppendText(entry);
                    _repairConsoleBox.ScrollToEnd();
                }
            });
        }

        private void SetRepairProgressUi(double pct, string status)
        {
            _repairProgress = Math.Max(0, Math.Min(100, pct));
            _repairStatusText = status;
            Dispatcher.Invoke(() =>
            {
                if (_repairProgressBar != null) _repairProgressBar.Value = _repairProgress;
                if (_repairPctLabel != null) _repairPctLabel.Text = $"{_repairProgress:N0}%";
                if (_repairStatusLabel != null) _repairStatusLabel.Text = _repairStatusText;
            });
        }

        private void StopVisualRepair()
        {
            if (!_repairRunning) return;
            try { _repairCts?.Cancel(); } catch { }
            AppendRepairLine(L("Cancellation requested by user...", "تم طلب إيقاف العملية بواسطة المستخدم..."));
        }

        private async Task RunVisualRepairAsync(string mode)
        {
            if (_repairRunning)
            {
                MessageBox.Show(L("A repair scan is already running.", "هناك عملية إصلاح تعمل بالفعل."), "MouAla Care");
                return;
            }

            string desc = mode == "full" ? "DISM RestoreHealth + SFC /scannow"
                        : mode == "dism" ? "DISM /Online /Cleanup-Image /RestoreHealth"
                        : "SFC /scannow";

            if (!Confirm(L($"Run {desc} live inside MouAla Care?", $"تشغيل {desc} مباشرة داخل البرنامج؟"))) return;

            _repairRunning = true;
            _repairCts = new CancellationTokenSource();
            var ct = _repairCts.Token;

            SetRepairProgressUi(0, L($"Starting {desc}...", $"جارٍ تشغيل {desc}..."));
            AppendRepairLine($"=== START: {desc} ===");
            Log(L("Started live visual repair: ", "بدأ الإصلاح المرئي الحي: ") + desc);

            var failures = new System.Collections.Generic.List<string>();
            try
            {
                if (mode == "dism" || mode == "full")
                {
                    SetRepairProgressUi(2, L("Step 1: Running DISM RestoreHealth...", "المرحلة 1: تشغيل DISM RestoreHealth..."));
                    int code = await MaintenanceEngine.RunLiveCommandAsync(
                        "dism.exe", new[] { "/Online", "/Cleanup-Image", "/RestoreHealth" }, false,
                        line => AppendRepairLine(line),
                        pct => SetRepairProgressUi(mode == "full" ? pct * 0.5 : pct, L($"DISM RestoreHealth: {pct:N0}%", $"تقدم DISM RestoreHealth: {pct:N0}%")),
                        ct);
                    AppendRepairLine($"--- DISM finished (Exit Code: {code}) ---");
                    if (code != 0) failures.Add($"DISM exit code {code}");
                }

                if ((mode == "sfc" || mode == "full") && !ct.IsCancellationRequested)
                {
                    double basePct = mode == "full" ? 50 : 0;
                    SetRepairProgressUi(basePct, L("Running SFC /scannow...", "جارٍ تشغيل SFC /scannow..."));
                    int code = await MaintenanceEngine.RunLiveCommandAsync(
                        "sfc.exe", new[] { "/scannow" }, true,
                        line => AppendRepairLine(line),
                        pct => SetRepairProgressUi(mode == "full" ? 50 + (pct * 0.5) : pct, L($"SFC /scannow: {pct:N0}%", $"تقدم SFC /scannow: {pct:N0}%")),
                        ct);
                    AppendRepairLine($"--- SFC finished (Exit Code: {code}) ---");
                    if (code != 0) failures.Add($"SFC exit code {code}");
                }

                if (failures.Count == 0)
                {
                    SetRepairProgressUi(100, L("Repair completed successfully!", "اكتملت عملية الإصلاح بنجاح!"));
                    AppendRepairLine("=== ALL REPAIR TASKS COMPLETED ===");
                    Log(L("Live repair finished: ", "اكتمل الإصلاح المرئي: ") + desc);
                }
                else
                {
                    string failureText = string.Join(", ", failures);
                    SetRepairProgressUi(_repairProgress, L($"Repair finished with errors: {failureText}", $"انتهى الإصلاح مع أخطاء: {failureText}"));
                    AppendRepairLine("=== REPAIR FINISHED WITH ERRORS: " + failureText + " ===");
                    Log(L("Live repair finished with errors: ", "انتهى الإصلاح المرئي مع أخطاء: ") + failureText);
                    ShowToast(L($"Repair finished with errors: {failureText}", $"انتهى الإصلاح مع أخطاء: {failureText}"), isError: true, durationMs: 6000);
                }
            }
            catch (OperationCanceledException)
            {
                SetRepairProgressUi(_repairProgress, L("⏹ Repair cancelled by user.", "⏹ تم إيقاف عملية الإصلاح."));
                AppendRepairLine("=== REPAIR CANCELLED ===");
            }
            catch (Exception ex)
            {
                SetRepairProgressUi(_repairProgress, L("Repair error: ", "خطأ في الإصلاح: ") + ex.Message);
                AppendRepairLine("ERROR: " + ex.Message);
            }
            finally
            {
                _repairRunning = false;
                _repairCts?.Dispose();
                _repairCts = null;
            }
        }
        #endregion

        #region SECTION 5B: SMART CLEANUP
        private UIElement BuildCleanupPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("⌫ Smart Cleanup & Size Scanner", "⌫ التنظيف الذكي وفحص أحجام الملفات المؤقتة")));

            var cats = SystemEngine.CreateCleanupCategories();
            foreach (var c in cats) c.PathsSummary = _settings.IsArabic ? c.NameAr : c.NameEn;

            bool syncingSelectAll = false;
            var selectAllChk = new CheckBox
            {
                IsThreeState = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = L("Select / Deselect all cleanup categories", "تحديد أو إلغاء تحديد جميع الفئات")
            };

            var summaryTxt = new TextBlock
            {
                Foreground = (Brush)FindResource("AccentBrush"),
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 8)
            };

            void UpdateCleanupSelectionSummary()
            {
                int checkedCount = cats.Count(c => c.IsChecked);
                double selectedBytes = cats.Where(c => c.IsChecked).Sum(c => c.Bytes);
                bool anyMeasured = cats.Any(c => c.SizeText != "-");
                summaryTxt.Text = anyMeasured
                    ? L($"Selected: {checkedCount}/{cats.Count}  •  Total: {SystemEngine.FormatBytes(selectedBytes)}",
                        $"المحدد: {checkedCount}/{cats.Count}  •  الإجمالي: {SystemEngine.FormatBytes(selectedBytes)}")
                    : L($"Selected: {checkedCount}/{cats.Count}",
                        $"المحدد: {checkedCount}/{cats.Count}");

                syncingSelectAll = true;
                try { DataGridSortHelper.SyncSelectAllState(selectAllChk, checkedCount, cats.Count); }
                finally { syncingSelectAll = false; }
            }

            foreach (var c in cats)
            {
                c.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(CleanupCategory.IsChecked) || e.PropertyName == nameof(CleanupCategory.Bytes))
                        Dispatcher.Invoke(UpdateCleanupSelectionSummary);
                };
            }

            selectAllChk.Click += (s, e) =>
            {
                if (syncingSelectAll) return;
                bool allChecked = cats.Count > 0 && cats.All(c => c.IsChecked);
                bool target = !allChecked;
                syncingSelectAll = true;
                try
                {
                    foreach (var c in cats) c.IsChecked = target;
                    selectAllChk.IsChecked = target;
                }
                finally { syncingSelectAll = false; }
                UpdateCleanupSelectionSummary();
            };

            var grid = new DataGrid
            {
                Style = (Style)FindResource("McDataGrid"),
                Height = 320,
                ItemsSource = cats,
                IsReadOnly = true,
                CanUserAddRows = false,
                Margin = new Thickness(0, 0, 0, 10)
            };
            grid.Columns.Add(DataGridSortHelper.CreateCheckBoxColumn("IsChecked", selectAllChk, 54));
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = L("Category", "الفئة"),
                Binding = new System.Windows.Data.Binding("PathsSummary"),
                SortMemberPath = "PathsSummary",
                Width = new DataGridLength(1, DataGridLengthUnitType.Star),
                IsReadOnly = true
            });
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = L("Size", "الحجم"),
                Binding = new System.Windows.Data.Binding("SizeText"),
                SortMemberPath = "Bytes",
                Width = 150,
                IsReadOnly = true
            });
            DataGridSortHelper.Attach(grid);
            sp.Children.Add(grid);

            var wp = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            wp.Children.Add(MakeBtnAsync(L("⌕ Scan Sizes", "⌕ فحص الأحجام"), L("Calculates disk usage for each category", "يحسب المساحة التي تشغلها كل فئة"), "safe", async () =>
            {
                double sum = 0;
                await Task.Run(() =>
                {
                    foreach (var c in cats)
                    {
                        double measured = SystemEngine.MeasureCategoryBytes(c);
                        string formatted = SystemEngine.FormatBytes(measured);
                        Dispatcher.Invoke(() =>
                        {
                            c.Bytes = measured;
                            c.SizeText = formatted;
                        });
                        if (c.IsChecked) sum += measured;
                    }
                });
                DataGridSortHelper.ReapplyActiveSort(grid);
                UpdateCleanupSelectionSummary();
                Log(L("Selected cleanup size: ", "إجمالي حجم الفئات المحددة: ") + SystemEngine.FormatBytes(sum));
            }, true, 175));

            wp.Children.Add(MakeBtnAsync(L("⌫ Clean Selected", "⌫ تنظيف المحدد"), L("Deletes files in checked categories", "ينظف الفئات المحددة بعد تأكيدك"), "confirm", async () =>
            {
                var sel = cats.Where(x => x.IsChecked).ToList();
                if (sel.Count == 0) { MessageBox.Show(L("Select at least one category.", "اختر فئة واحدة على الأقل."), "MouAla Care"); return; }
                if (!Confirm(L($"Clean {sel.Count} selected category(ies)? Temporary/cache files newer than 24 hours are preserved.", $"تنظيف {sel.Count} فئة محددة؟ سيتم الحفاظ على الملفات المؤقتة وملفات الكاش الأحدث من 24 ساعة."))) return;
                double freed = 0;
                await Task.Run(() =>
                {
                    foreach (var c in sel) freed += SystemEngine.CleanCategory(c);
                    // Re-measure only cleaned categories; untouched categories keep their scanned size.
                    foreach (var c in sel)
                    {
                        double measured = SystemEngine.MeasureCategoryBytes(c);
                        string formatted = SystemEngine.FormatBytes(measured);
                        Dispatcher.Invoke(() =>
                        {
                            c.Bytes = measured;
                            c.SizeText = formatted;
                        });
                    }
                });
                DataGridSortHelper.ReapplyActiveSort(grid);
                UpdateCleanupSelectionSummary();
                string msg = L("Freed: ", "المساحة المحررة: ") + SystemEngine.FormatBytes(freed);
                Log(msg);
                MessageBox.Show(msg, "MouAla Care");
            }, false, 185));

            wp.Children.Add(MakeBtn(L("Disk Cleanup (cleanmgr)", "تنظيف القرص (cleanmgr)"), L("Opens cleanmgr.exe", "أداة تنظيف القرص"), "safe", () => SystemEngine.RunTool("cleanmgr.exe"), false, 200));
            wp.Children.Add(MakeBtn(L("Quick Boost (RAM + Cache)", "تسريع فوري (رام + كاش)"), L("Trims idle background RAM, purges Standby List, cleans safe temp files & flushes DNS", "يفرّغ الرام الخاملة وStandby List وينظف الملفات المؤقتة ويحدّث DNS"), "safe", () => _ = RunQuickBoostInteractiveAsync(), false, 215));
            wp.Children.Add(summaryTxt);
            sp.Children.Add(wp);

            UpdateCleanupSelectionSummary();
            return sp;
        }
        #endregion

        #region SECTION 5C: REAL SMART DISK HEALTH (ASYNC)
        private UIElement BuildSmartPage()
        {
            var sp = new StackPanel();
            var hdr = MakeSectionHeader(L("◍ Real SMART Disk Health (Loading...)", "◍ فحص صحة الأقراص الحقيقي SMART (جارٍ التحميل...)"));
            sp.Children.Add(hdr);

            var smartCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var smartStack = new StackPanel();

            _smartDisksGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 220 };
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("Disk", "القرص"), Binding = new System.Windows.Data.Binding("DiskIndex"), SortMemberPath = "DiskNumber", Width = 88 });
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("Drives", "الأقسام"), Binding = new System.Windows.Data.Binding("DriveLetters"), Width = 85 });
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("Model", "الموديل"), Binding = new System.Windows.Data.Binding("Model"), Width = 215 });
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("Type", "النوع"), Binding = new System.Windows.Data.Binding("MediaType"), Width = 92 });
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("Size", "الحجم"), Binding = new System.Windows.Data.Binding("SizeText"), SortMemberPath = "SizeBytes", Width = 92 });
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("Status", "الحالة"), Binding = new System.Windows.Data.Binding("HealthStatus"), Width = 122 });
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("SSD Life / Wear", "العمر المتبقي"), Binding = new System.Windows.Data.Binding("HealthRemainText"), SortMemberPath = "RemainingHealthPercent", Width = 152 });
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("Temp", "الحرارة"), Binding = new System.Windows.Data.Binding("TempText"), SortMemberPath = "TemperatureC", Width = 76 });
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("Power-On", "ساعات العمل"), Binding = new System.Windows.Data.Binding("PowerOnHoursText"), SortMemberPath = "PowerOnHours", Width = 105 });
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("Errors", "الأخطاء"), Binding = new System.Windows.Data.Binding("ErrorsText"), SortMemberPath = "ErrorCount", Width = 75 });
            _smartDisksGrid.Columns.Add(new DataGridTextColumn { Header = L("Source", "المصدر"), Binding = new System.Windows.Data.Binding("Source"), Width = 105 });
            DataGridSortHelper.Attach(_smartDisksGrid);

            async Task ReloadSmartAsync(bool forceRefresh = false)
            {
                bool ar = _settings.IsArabic;
                hdr.Text = L("◍ Real SMART Disk Health (Scanning...)", "◍ فحص صحة الأقراص الحقيقي SMART (جارٍ الفحص...)");
                var disks = await Task.Run(() => MaintenanceEngine.GetDiskSmartInfo(ar, forceRefresh));
                if (_smartDisksGrid != null) { _smartDisksGrid.ItemsSource = disks; DataGridSortHelper.ReapplyActiveSort(_smartDisksGrid); }
                hdr.Text = L($"◍ Real SMART Disk Health ({disks.Count} physical disk(s) — HVCI Compatible)", $"◍ فحص صحة الأقراص الحقيقي SMART ({disks.Count} قرص — متوافق مع HVCI)");
                Log(L($"SMART scan complete: {disks.Count} physical disk(s).", $"اكتمل فحص SMART: {disks.Count} قرص."));
            }

            var topBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            topBar.Children.Add(MakeBtn(L("↻ Refresh SMART Health", "↻ تحديث فحص SMART"), L("Reads real SSD/NVMe temperature, remaining life, power-on hours & errors", "يقرأ صحة وعمر وحرارة وأخطاء الأقراص مباشرة"), "safe", () => _ = ReloadSmartAsync(forceRefresh: true), true, 215));
            topBar.Children.Add(MakeBtnAsync(L("Raw SMART Test", "اختبار SMART الخام"), L("Shows raw NVMe IOCTL / SATA WMI / Storage Reliability sensor output to verify accuracy", "يعرض قراءات الحساسات الخام (NVMe IOCTL و SATA WMI) للتحقق من دقة الأرقام"), "safe", async () =>
            {
                bool ar = _settings.IsArabic;
                string report = await RunWithLoadingAsync(
                    L("Probing raw SMART sensors...", "جاري اختبار حساسات SMART الخام..."),
                    () => Task.Run(() => MaintenanceEngine.GetSmartDiagnosticsReport(ar)));
                var win = new Window
                {
                    Title = L("Raw SMART Sensor Diagnostics", "تقرير اختبار حساسات SMART الخام"),
                    Width = 860,
                    Height = 460,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Owner = this,
                    FlowDirection = this.FlowDirection,
                    Background = (Brush)FindResource("CardBrush"),
                    Foreground = (Brush)FindResource("ForeBrush")
                };
                win.Content = new TextBox
                {
                    Text = report,
                    IsReadOnly = true,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Background = (Brush)FindResource("BgBrush"),
                    Foreground = (Brush)FindResource("ForeBrush"),
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 12,
                    FlowDirection = FlowDirection.LeftToRight,
                    Padding = new Thickness(12),
                    Margin = new Thickness(12)
                };
                win.ShowDialog();
            }, false, 205));
            smartStack.Children.Add(topBar);
            smartStack.Children.Add(_smartDisksGrid);
            smartCard.Child = smartStack;
            sp.Children.Add(smartCard);

            sp.Children.Add(MakeSectionHeader(L("Storage & Encryption Tools", "أدوات الأقراص والتشفير")));
            var wp = new WrapPanel();
            wp.Children.Add(MakeBtn(L("BitLocker Status", "حالة تشفير BitLocker"), L("Checks BitLocker status for all drives", "يعرض حالة التشفير لكل الأقراص"), "safe", () => SystemEngine.RunConsoleTool("manage-bde.exe", new[] { "-status" }, "BitLocker Status"), false, 200));
            wp.Children.Add(MakeBtn(L("Shadow Copies", "نسخ الظل vssadmin"), L("Lists Volume Shadow Copies", "يعرض نسخ الظل ونقاط الاستعادة"), "safe", () => SystemEngine.RunConsoleTool("vssadmin.exe", new[] { "list", "shadows" }, "Shadow Copies"), false, 195));
            wp.Children.Add(MakeBtn(L("Optimize Selected Disk", "تحسين القرص المحدد (TRIM)"), L("Runs TRIM (SSD/NVMe) or Defrag (HDD) on all partitions of the selected disk", "يشغّل التحسين (TRIM للـ SSD أو إلغاء التجزئة للـ HDD) على أقسام الهارد المحدد في الجدول"), "confirm", () =>
            {
                if (_smartDisksGrid?.SelectedItem is MouAlaCare.Models.DiskSmartRow sel)
                {
                    if (string.IsNullOrWhiteSpace(sel.DriveLetters) || sel.DriveLetters == "-")
                    {
                        MessageBox.Show(L($"'{sel.Model}' has no mounted drive letter (e.g. C:, D:) to optimize.", $"القرص '{sel.Model}' لا يحتوي على حرف قسم ظاهر (مثل C: أو D:) لتحسينه."), "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    var driveLetters = System.Text.RegularExpressions.Regex.Matches(sel.DriveLetters, @"[A-Za-z]:")
                        .Cast<System.Text.RegularExpressions.Match>()
                        .Select(m => m.Value.ToUpperInvariant())
                        .Distinct()
                        .ToArray();
                    if (driveLetters.Length == 0)
                    {
                        MessageBox.Show(L("No valid drive letter was found for the selected disk.", "لم يتم العثور على حرف قسم صالح للقرص المحدد."), "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    bool isHdd = string.Equals(sel.MediaType, "HDD", StringComparison.OrdinalIgnoreCase);
                    bool isSsd = string.Equals(sel.MediaType, "SSD", StringComparison.OrdinalIgnoreCase)
                                 || (sel.MediaType ?? "").IndexOf("NVMe", StringComparison.OrdinalIgnoreCase) >= 0;
                    string modeFlag = isHdd ? "/D" : isSsd ? "/O" : "/A";
                    string modeLabelEn = isHdd ? "Defragmentation (/D)" : isSsd ? "SSD/NVMe TRIM Optimize (/O)" : "Analysis only (/A) because media type is unknown";
                    string modeLabelAr = isHdd ? "إلغاء التجزئة للقرص الميكانيكي (/D)" : isSsd ? "تحسين TRIM لقرص SSD/NVMe (/O)" : "تحليل فقط (/A) لأن نوع القرص غير معروف";
                    if (Confirm(L($"Run {modeLabelEn} on {sel.Model} ({string.Join("", driveLetters)}) now?", $"تشغيل {modeLabelAr} على القرص {sel.Model} ({string.Join("", driveLetters)}) الآن؟")))
                    {
                        var commands = driveLetters
                            .Select(letter => ("defrag.exe", new[] { letter, modeFlag, "/U", "/V" }))
                            .ToArray();
                        SystemEngine.RunConsoleTools(commands, $"Optimize {string.Join("", driveLetters)}");
                        Log($"Optimize ({modeFlag}) started for {sel.Model} ({string.Join("", driveLetters)})");
                    }
                }
                else
                {
                    MessageBox.Show(L("Select a disk from the SMART table above first.", "اختر القرص المطلوب من جدول SMART بالأعلى أولاً."), "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }, true, 235));
            wp.Children.Add(MakeBtn(L("Disk Management", "إدارة الأقراص"), L("Opens diskmgmt.msc", "يفتح إدارة الأقراص"), "safe", () => SystemEngine.RunTool("diskmgmt.msc"), false, 180));
            sp.Children.Add(wp);

            _ = ReloadSmartAsync();
            return sp;
        }
        #endregion
    }
}

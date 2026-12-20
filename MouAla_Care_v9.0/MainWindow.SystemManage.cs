using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using MouAlaCare.Models;
using MouAlaCare.Services;

namespace MouAlaCare
{
    public partial class MainWindow
    {
        private List<DriverRow> _cachedDrivers;
        private DateTime _lastDriversFetchUtc = DateTime.MinValue;

        #region SECTION 6: MANAGE, DRIVERS, LICENSE & SETTINGS (ALL ASYNC)
        private async Task<bool> EnsureWingetReadyInteractiveAsync(Action onStateChanged = null)
        {
            bool ar = _settings.IsArabic;
            var status = WingetBootstrapService.CheckStatus(ar);
            if (status.Status == WingetAvailabilityStatus.Ready)
                return true;

            if (status.Status == WingetAvailabilityStatus.UnsupportedOs)
            {
                ShowToast(status.Message, isError: true, durationMs: 5000);
                MessageBox.Show(status.Message, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            // Tier 1: Try instant silent offline registration first (handles new laptops automatically)
            string quickRegistered = await RunWithLoadingAsync(
                L("Detecting & registering Windows App Installer (Winget)...", "جاري فحص وتسجيل Winget المدمج في ويندوز..."),
                () => Task.Run(WingetBootstrapService.TryFastRegisterOffline));

            if (!string.IsNullOrEmpty(quickRegistered))
            {
                string okMsg = L("Winget was automatically registered and is ready!", "تم تفعيل وتسجيل Winget تلقائياً وأصبح جاهزاً!");
                Log(okMsg);
                ShowToast(okMsg);
                onStateChanged?.Invoke();
                return true;
            }

            string prompt = status.HasOfflineBundle
                ? L("Microsoft Winget is not active on this PC, and a local 'WingetOffline' bundle was detected.\n\nInstall Microsoft-signed Winget offline automatically now?",
                    "أداة Winget غير مفعّلة على هذا الجهاز، وتم العثور على حزمة 'WingetOffline' المحلية.\n\nهل تريد تثبيت Winget الموقّعة من Microsoft تلقائياً بدون إنترنت الآن؟")
                : L("Microsoft Winget (App Installer) is missing on this PC.\n\nDownload and install Microsoft's official signed App Installer + required x64 dependencies automatically now?",
                    "أداة Winget (App Installer) غير مثبّتة على هذا الجهاز.\n\nهل تريد تنزيل وتثبيت الحزمة الرسمية الموقّعة من Microsoft مع المكتبات المطلوبة تلقائياً الآن؟");

            if (!Confirm(prompt))
                return false;

            var result = await RunWithLoadingAsync(
                L("Installing official Microsoft Winget...", "جاري تثبيت حزمة Microsoft Winget الرسمية..."),
                () => WingetBootstrapService.EnsureOrInstallWingetAsync(ar, step =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        if (LoadingText != null) LoadingText.Text = step;
                    });
                }));

            Log("Winget Bootstrap: " + result.Message);
            ShowToast(result.Message, isError: !result.Success, durationMs: 5000);
            onStateChanged?.Invoke();

            if (!result.Success)
            {
                var redirectAns = MessageBox.Show(
                    result.Message + "\n\n" + L(
                        "Would you like to be redirected now to download Microsoft App Installer (Winget)?\n• Yes = Open Microsoft Store (App Installer)\n• No = Direct download link in browser (aka.ms/getwinget)\n• Cancel = Close",
                        "هل تريد التحويل التلقائي الآن لتنزيل Microsoft App Installer (Winget)؟\n• نعم (Yes) = فتح صفحة App Installer في متجر مايكروسوفت\n• لا (No) = تنزيل مباشر للملف من المتصفح (aka.ms/getwinget)\n• إلغاء (Cancel) = إغلاق"),
                    "MouAla Care — Winget",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (redirectAns == MessageBoxResult.Yes)
                {
                    WingetBootstrapService.OpenMicrosoftStoreAppInstaller();
                    Log(L("Redirected to Microsoft Store (App Installer).", "تم التحويل إلى متجر مايكروسوفت لتنزيل App Installer (Winget)."));
                }
                else if (redirectAns == MessageBoxResult.No)
                {
                    WingetBootstrapService.OpenOfficialWingetDownloadInBrowser();
                    Log(L("Redirected to official Winget download (aka.ms/getwinget).", "تم التحويل إلى رابط تنزيل Winget الرسمي (aka.ms/getwinget)."));
                }
            }

            return result.Success;
        }

        private UIElement BuildAppsPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("Software & Winget Package Manager", "إدارة البرامج وحزم Winget")));

            // Live Winget Availability & 1-Click Auto-Bootstrap Banner (auto-hidden when Ready)
            var wingetBanner = new Border
            {
                Style = (Style)FindResource("McCard"),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 12),
                BorderBrush = (Brush)FindResource("WarnBrush"),
                Visibility = Visibility.Collapsed
            };
            var bannerDock = new DockPanel();
            var bannerText = new TextBlock
            {
                Foreground = (Brush)FindResource("WarnBrush"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Button bannerInstallBtn = null;
            void RefreshWingetBanner()
            {
                var st = WingetBootstrapService.CheckStatus(_settings.IsArabic);
                if (st.Status == WingetAvailabilityStatus.Ready)
                {
                    wingetBanner.Visibility = Visibility.Collapsed;
                    return;
                }
                bannerText.Text = st.Message;
                bool unsupported = st.Status == WingetAvailabilityStatus.UnsupportedOs;
                wingetBanner.BorderBrush = (Brush)FindResource(unsupported ? "BadBrush" : "WarnBrush");
                bannerText.Foreground = (Brush)FindResource(unsupported ? "BadBrush" : "WarnBrush");
                if (bannerInstallBtn != null)
                    bannerInstallBtn.Visibility = unsupported ? Visibility.Collapsed : Visibility.Visible;
                wingetBanner.Visibility = Visibility.Visible;
            }
            var bannerActions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            bannerInstallBtn = MakeBtnAsync(
                L("⬇ Auto-Install Winget", "⬇ تثبيت Winget تلقائياً"),
                L("Registers built-in App Installer or downloads & installs Microsoft's official signed Winget bundle", "يسجّل App Installer المدمج أو ينزّل ويثبّت حزمة Microsoft Winget الرسمية الموقّعة تلقائياً"),
                "confirm", async () => { await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner); }, true, 195);
            bannerInstallBtn.Margin = new Thickness(6, 2, 0, 2);

            var bannerStoreBtn = MakeBtn(
                L("Microsoft Store", "متجر مايكروسوفت"),
                L("Redirects directly to App Installer (Winget) in Microsoft Store", "يحوّلك مباشرة لصفحة App Installer (Winget) في متجر مايكروسوفت"),
                "safe", () =>
                {
                    WingetBootstrapService.OpenMicrosoftStoreAppInstaller();
                    ShowToast(L("Opened Microsoft Store (App Installer).", "تم التحويل إلى متجر مايكروسوفت (App Installer)."));
                }, false, 160);
            bannerStoreBtn.Margin = new Thickness(6, 2, 0, 2);

            var bannerWebBtn = MakeBtn(
                L("Direct Download", "تنزيل مباشر"),
                L("Opens Microsoft's official direct download link (aka.ms/getwinget) in your browser", "يفتح رابط التنزيل المباشر الرسمي من مايكروسوفت (aka.ms/getwinget) في المتصفح"),
                "safe", () =>
                {
                    WingetBootstrapService.OpenOfficialWingetDownloadInBrowser();
                    ShowToast(L("Opened official Winget download (aka.ms/getwinget).", "تم فتح رابط التنزيل المباشر الرسمي لـ Winget."));
                }, false, 155);
            bannerWebBtn.Margin = new Thickness(6, 2, 0, 2);

            bannerActions.Children.Add(bannerInstallBtn);
            bannerActions.Children.Add(bannerStoreBtn);
            bannerActions.Children.Add(bannerWebBtn);
            DockPanel.SetDock(bannerActions, Dock.Right);
            bannerDock.Children.Add(bannerActions);
            bannerDock.Children.Add(bannerText);
            wingetBanner.Child = bannerDock;
            RefreshWingetBanner();
            sp.Children.Add(wingetBanner);

            var wgWp = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };

            wgWp.Children.Add(MakeBtn(
                L("Winget App Catalog (Tabs)", "كتالوج البرامج المصنّف (تبويبات)"),
                L("Opens categorized Winget app catalog with dedicated tabs & 1-click batch install", "يفتح نافذة كتالوج البرامج المجانية مقسمة في تبويبات مع شرح كل برنامج وتثبيتها دفعة واحدة"),
                "safe", () =>
                {
                    var catWin = new WingetCatalogWindow(_settings.IsArabic) { Owner = this };
                    catWin.ShowDialog();
                    RefreshWingetBanner();
                }, true, 260));

            wgWp.Children.Add(MakeBtnAsync(L("⬆ Winget Upgrade All", "⬆ تحديث كل البرامج (Winget)"), L("Runs winget upgrade --all (known versions only)", "يحدّث البرامج المعروفة الإصدار عبر Winget"), "confirm", async () =>
            {
                if (!await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner)) return;
                if (Confirm(L("Upgrade all installed apps via Winget?", "تحديث كل البرامج عبر Winget؟")))
                    SystemEngine.RunConsoleTool("winget.exe", new[] { "upgrade", "--all", "--accept-package-agreements", "--accept-source-agreements" }, "Winget Upgrade All");
            }, false, 215));

            wgWp.Children.Add(MakeBtn(L("Programs (appwiz.cpl)", "إزالة البرامج (appwiz)"), L("Opens classic Programs & Features", "يفتح البرامج والميزات الكلاسيكية"), "safe", () => SystemEngine.RunTool("control.exe", "appwiz.cpl"), false, 195));

            wgWp.Children.Add(MakeBtnAsync(
                L("Import Apps (JSON)", "تثبيت البرامج من ملف (Import)"),
                L("Reinstalls all apps from a JSON file (winget import -i C:\\programs.json)", "يعيد تثبيت جميع البرامج بعد الفورمات من ملف JSON عبر winget import -i"),
                "confirm", async () =>
                {
                    if (!await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner)) return;
                    var dlg = new OpenFileDialog
                    {
                        Title = L("Select Winget programs JSON file", "اختر ملف البرامج (programs.json)"),
                        Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*",
                        FileName = System.IO.File.Exists(@"C:\programs.json") ? @"C:\programs.json" : "programs.json"
                    };
                    if (dlg.ShowDialog() == true)
                    {
                        var audit = SystemEngine.ReadAndInspectWingetImportFile(dlg.FileName);
                        if (!audit.Valid)
                        {
                            MessageBox.Show(
                                L($"Blocked invalid or unsafe Winget JSON file:\n{audit.Error}", $"تم رفض ملف Winget JSON لأنه غير صالح أو غير آمن:\n{audit.Error}"),
                                "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                        string pkgPreview = string.Join("\n• ", audit.PackageIds.Take(15));
                        if (audit.PackageIds.Count > 15) pkgPreview += $"\n... (+{audit.PackageIds.Count - 15})";
                        string srcList = string.Join(", ", audit.Sources.Distinct());
                        string warnTxt = audit.HasNonOfficialSource
                            ? L("\n\n WARNING: This file references a NON-OFFICIAL package source! Verify carefully before proceeding.",
                                "\n\n تحذير أمني: هذا الملف يحتوي على مصدر حزم غير رسمي! تأكد من موثوقيته قبل المتابعة.")
                            : "";
                        if (Confirm(L(
                            $"Import {audit.PackageIds.Count} app(s) from:\n{dlg.FileName}\n\nSources: {srcList}\n\nPackages:\n• {pkgPreview}{warnTxt}\n\nProceed?",
                            $"استيراد وتثبيت {audit.PackageIds.Count} برنامج من:\n{dlg.FileName}\n\nالمصادر: {srcList}\n\nالحزم:\n• {pkgPreview}{warnTxt}\n\nهل تريد المتابعة؟")))
                        {
                            SystemEngine.RunWingetImportFromValidatedJson(audit.RawJson, "Winget Import");
                            Log($"Started protected winget import ({audit.PackageIds.Count} packages) from: {dlg.FileName}");
                        }
                    }
                }, true, 235));

            wgWp.Children.Add(MakeBtnAsync(
                L("Export Apps (JSON)", "تصدير قائمة البرامج (Export)"),
                L("Saves installed apps list to JSON (winget export -o) before formatting", "يحفظ قائمة برامجك الحالية في ملف JSON قبل الفورمات عبر winget export"),
                "safe", async () =>
                {
                    if (!await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner)) return;
                    var dlg = new SaveFileDialog
                    {
                        Title = L("Save Winget programs list", "حفظ قائمة البرامج"),
                        Filter = "JSON Files (*.json)|*.json",
                        FileName = "programs.json"
                    };
                    if (dlg.ShowDialog() == true)
                    {
                        SystemEngine.RunConsoleTool("winget.exe", new[] { "export", "-o", dlg.FileName }, "Winget Export");
                        Log("Started winget export to: " + dlg.FileName);
                    }
                }, false, 225));

            wgWp.Children.Add(MakeBtnAsync(
                L("Update Sources", "تحديث قاعدة بيانات Winget"),
                L("Runs winget source update to fetch latest packages", "يحدّث قاعدة بيانات ومصادر Winget لجلب أحدث البرامج"),
                "safe", async () =>
                {
                    if (!await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner)) return;
                    SystemEngine.RunConsoleTool("winget.exe", new[] { "source", "update" }, "Winget Source Update");
                }, false, 220));

            wgWp.Children.Add(MakeBtnAsync(
                L("Winget Settings", "إعدادات Winget"),
                L("Opens Winget configuration file (winget settings)", "يفتح ملف إعدادات Winget لتخصيصها"),
                "safe", async () =>
                {
                    if (!await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner)) return;
                    SystemEngine.RunConsoleTool("winget.exe", new[] { "settings" }, "Winget Settings");
                }, false, 185));

            wgWp.Children.Add(MakeBtnAsync(
                L("Winget Help", "مساعدة Winget (--help)"),
                L("Displays all available Winget commands (winget --help)", "يعرض قائمة المساعدة وجميع أوامر Winget المتاحة"),
                "safe", async () =>
                {
                    if (!await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner)) return;
                    SystemEngine.RunConsoleTool("winget.exe", new[] { "--help" }, "Winget Help");
                }, false, 195));

            wgWp.Children.Add(MakeBtnAsync(
                L("Export All Winget (.txt)", "حفظ كل برامج Winget في ملف"),
                L("Exports full winget search list to Documents\\MouAlaCare\\winget_all_apps.txt", "يحفظ قائمة كل برامج Winget المتاحة في ملف نصي لسهولة البحث"),
                "safe", async () =>
                {
                    if (!await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner)) return;
                    string outTxt = System.IO.Path.Combine(SystemEngine.GetReportsDirectory(), "winget_all_apps.txt");
                    var res = await RunWithLoadingAsync(
                        L("Exporting Winget catalog...", "جاري تصدير قائمة برامج Winget..."),
                        () => Task.Run(() => SystemEngine.RunHiddenArgs("winget.exe", new[] { "search", "", "--accept-source-agreements" }, 45000, System.Text.Encoding.UTF8)));
                    System.IO.File.WriteAllText(outTxt, res.StdOut ?? "", new System.Text.UTF8Encoding(true));
                    Log("Exported Winget catalog to: " + outTxt);
                    ShowToast(L("Saved winget_all_apps.txt", "تم حفظ قائمة برامج Winget بنجاح"));
                    SystemEngine.RunConsoleTool("notepad.exe", new[] { outTxt }, "Winget Catalog");
                }, false, 235));

            sp.Children.Add(wgWp);

            // Live Winget Search & Smart Auto-Complete Install Card
            var wgCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var wgStack = new StackPanel();
            var wgStatus = new TextBlock
            {
                Text = L("Type an app name (e.g. chrome, vlc, 7zip) or exact ID (e.g. Google.Chrome) then press Enter or Direct Install.",
                         "اكتب اسم البرنامج (مثل chrome أو vlc أو 7zip) أو الـ ID مباشرة (مثل Google.Chrome) واضغط Enter أو تثبيت مباشر."),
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
            var wgGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 300 };
            wgGrid.Columns.Add(new DataGridTextColumn { Header = L("App Name", "اسم البرنامج"), Binding = new System.Windows.Data.Binding("Name"), Width = 240 });
            wgGrid.Columns.Add(new DataGridTextColumn { Header = "Winget ID", Binding = new System.Windows.Data.Binding("Id"), Width = 240 });
            wgGrid.Columns.Add(new DataGridTextColumn { Header = L("Version", "الإصدار"), Binding = new System.Windows.Data.Binding("Version"), Width = 115 });
            wgGrid.Columns.Add(new DataGridTextColumn { Header = L("Source", "المصدر"), Binding = new System.Windows.Data.Binding("Source"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            DataGridSortHelper.Attach(wgGrid);

            async Task RunWgSearchAsync()
            {
                string q = SystemEngine.SanitizeWingetInput(wgBox.Text);
                if (string.IsNullOrWhiteSpace(q))
                {
                    ShowToast(L("Enter an app name or ID first.", "اكتب اسم البرنامج أو الـ ID أولاً."), isError: true);
                    return;
                }
                if (!await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner)) return;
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

            async Task InstallWingetTargetAsync(string target, bool isExactId)
            {
                if (!await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner)) return;
                string clean = SystemEngine.SanitizeWingetInput(target);
                if (string.IsNullOrWhiteSpace(clean))
                {
                    ShowToast(L("Select an app from the table or type its name/ID.", "اختر برنامجاً من الجدول أو اكتب اسمه/الـ ID."), isError: true);
                    return;
                }
                if (isExactId && !SystemEngine.IsSafeWingetId(clean))
                {
                    ShowToast(L("Invalid Winget package ID.", "معرّف حزمة Winget غير صالح."), isError: true);
                    return;
                }
                string[] args = isExactId
                    ? new[] { "install", "--id", clean, "-e", "--accept-package-agreements", "--accept-source-agreements" }
                    : new[] { "install", clean, "--accept-package-agreements", "--accept-source-agreements" };
                string preview = "winget " + string.Join("", args);
                if (Confirm(L($"Run command:\n{preview}?", $"تنفيذ أمر التثبيت:\n{preview}؟")))
                {
                    SystemEngine.RunConsoleTool("winget.exe", args, "Winget Install - " + clean);
                    Log("Winget install (direct): " + clean);
                }
            }

            async Task DirectInstallFromBoxAsync()
            {
                string raw = SystemEngine.SanitizeWingetInput(wgBox.Text);
                if (string.IsNullOrWhiteSpace(raw))
                {
                    ShowToast(L("Type an app name or Winget ID first.", "اكتب اسم البرنامج أو الـ ID أولاً."), isError: true);
                    return;
                }

                if (!await EnsureWingetReadyInteractiveAsync(RefreshWingetBanner)) return;
                bool isStoreId = raw.Length == 12 && raw.All(char.IsLetterOrDigit) && raw.Any(char.IsDigit) && raw == raw.ToUpperInvariant();
                bool looksLikeId = (raw.Contains('.') && !raw.Contains(' ')) || isStoreId;
                if (looksLikeId)
                {
                    await InstallWingetTargetAsync(raw, true);
                    return;
                }

                wgStatus.Foreground = (Brush)FindResource("AccentBrush");
                wgStatus.Text = L($"Resolving exact Winget ID for '{raw}'...", $"جارٍ البحث عن الـ ID الدقيق للبرنامج '{raw}'...");
                var results = await Task.Run(() => SystemEngine.SearchWingetApps(raw));
                wgGrid.ItemsSource = results;

                if (results.Count == 0)
                {
                    wgStatus.Foreground = (Brush)FindResource("WarnBrush");
                    wgStatus.Text = L($"No Winget package found for '{raw}'. Try 'Update Sources' or a different keyword.",
                                      $"لم يتم العثور على '{raw}' في Winget. جرّب 'تحديث قاعدة بيانات Winget' أو اسماً آخر.");
                    ShowToast(L("No matching Winget package found.", "لم يتم العثور على برنامج مطابق في Winget."), isError: true);
                    return;
                }

                var exactMatch = results.FirstOrDefault(r =>
                    string.Equals(r.Name, raw, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(r.Id, raw, StringComparison.OrdinalIgnoreCase) ||
                    r.Id.EndsWith("." + raw, StringComparison.OrdinalIgnoreCase));

                if (exactMatch != null || results.Count == 1)
                {
                    var target = exactMatch ?? results[0];
                    wgGrid.SelectedItem = target;
                    wgStatus.Foreground = (Brush)FindResource("GoodBrush");
                    wgStatus.Text = L($"Resolved '{raw}' -> {target.Name} ({target.Id}).",
                                      $"تم التعرف على البرنامج: {target.Name} ({target.Id}).");
                    await InstallWingetTargetAsync(target.Id, true);
                }
                else
                {
                    wgGrid.SelectedIndex = 0;
                    wgStatus.Foreground = (Brush)FindResource("WarnBrush");
                    wgStatus.Text = L($"Found {results.Count} matches for '{raw}'. Select the exact app from the table below and click 'Install Selected' (or double-click it).",
                                      $"تم العثور على {results.Count} نتائج لـ '{raw}'. اختر البرنامج المطلوب من الجدول بالأسفل واضغط 'تثبيت المحدد' (أو انقر عليه مرتين).");
                    ShowToast(L("Multiple matches found — select one from the table.", "توجد عدة نتائج — اختر البرنامج من الجدول."));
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
                    _ = InstallWingetTargetAsync(row.Id, true);
            };

            wgRow.Children.Add(wgBox);
            wgRow.Children.Add(MakeBtn(L("Search Winget", "بحث في Winget"), L("Searches Winget and lists matching apps & IDs", "يبحث في Winget ويعرض البرامج المطابقة مع الـ ID الخاص بها"), "safe", () => _ = RunWgSearchAsync(), true, 165));
            wgRow.Children.Add(MakeBtn(L("⬇ Install Selected", "⬇ تثبيت المحدد"), L("Installs the selected app using its exact Winget ID (--id -e)", "يثبّت البرنامج المحدد من الجدول باستخدام كود ID الدقيق"), "confirm", () =>
            {
                if (wgGrid.SelectedItem is WingetAppRow row) _ = InstallWingetTargetAsync(row.Id, true);
                else ShowToast(L("Select a row from the search results first.", "اختر برنامجاً من نتائج البحث أولاً."), isError: true);
            }, false, 175));
            wgRow.Children.Add(MakeBtnAsync(L("Direct Install", "تثبيت مباشر"), L("Resolves app name to exact Winget ID automatically and installs in a kept-open console", "يبحث تلقائياً عن الـ ID الدقيق لاسم البرنامج ويثبّته في نافذة مفتوحة"), "confirm", () => DirectInstallFromBoxAsync(), false, 165));

            wgStack.Children.Add(wgRow);
            wgStack.Children.Add(wgGrid);
            wgCard.Child = wgStack;
            sp.Children.Add(wgCard);

            return sp;
        }

        private UIElement BuildDriversPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("▣ Drivers Maintenance & Backup (WHQL / pnputil)", "▣ صيانة التعريفات والنسخ الاحتياطي (WHQL / pnputil)")));

            var wp = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            wp.Children.Add(MakeBtn(L("Check Driver Updates (Safe)", "فحص التعريفات المتاحة (آمن)"), L("Lists available Windows Update WHQL drivers WITHOUT auto-installing so you can review first", "يعرض قائمة تحديثات التعريفات المتاحة من Windows Update فقط بدون تثبيت إجباري"), "safe", () =>
            {
                SystemEngine.RunPowerShell("$s=New-Object -ComObject Microsoft.Update.Session; $r=$s.CreateUpdateSearcher().Search(\"IsInstalled=0 and Type='Driver'\"); if($r.Updates.Count -eq 0){Write-Host 'All drivers are up to date!' -ForegroundColor Green} else { Write-Host ('Available Drivers (' + $r.Updates.Count + '):') -ForegroundColor Cyan; foreach($u in $r.Updates){ Write-Host (' - ' + $u.Title) -ForegroundColor Yellow }; Write-Host 'Open Windows Optional Updates to install only the drivers you choose.' -ForegroundColor Green }", "Check Driver Updates");
            }, true, 235));
            wp.Children.Add(MakeBtn(L("Optional Driver Updates", "التحديثات الاختيارية لويندوز"), L("Opens Windows Optional Updates so you choose which drivers to install", "يفتح صفحة التحديثات الاختيارية في ويندوز لتختار التعريفات بنفسك"), "safe", () => SystemEngine.RunTool("ms-settings:windowsupdate-optionalupdates"), false, 230));
            wp.Children.Add(MakeBtn(L("Backup All Drivers", "نسخ احتياطي للتعريفات"), L("Exports third-party drivers using pnputil /export-driver", "يصدّر كل التعريفات الخارجية لمجلد تختاره"), "safe", () =>
            {
                var dlg = new OpenFolderDialog { Title = L("Choose destination folder for driver backup", "اختر مجلد حفظ النسخة الاحتياطية للتعريفات") };
                if (dlg.ShowDialog() == true) SystemEngine.RunConsoleTool("pnputil.exe", new[] { "/export-driver", "*", dlg.FolderName }, "Driver Backup");
            }, false, 205));
            wp.Children.Add(MakeBtn(L("Device Manager", "إدارة الأجهزة"), L("Opens devmgmt.msc", "يفتح إدارة الأجهزة"), "safe", () => SystemEngine.RunTool("devmgmt.msc"), false, 165));
            wp.Children.Add(MakeBtn(L("Refresh Drivers List", "تحديث قائمة التعريفات"), L("Reloads installed signed drivers list from WMI", "يعيد تحميل قائمة التعريفات المثبّتة من النظام"), "safe", () =>
            {
                _cachedDrivers = null;
                ShowPage("drivers");
            }, false, 195));
            sp.Children.Add(wp);

            var drvHdr = MakeSectionHeader(L("Installed Signed Drivers (Loading...)", "التعريفات المثبّتة (جارٍ التحميل...)"));
            sp.Children.Add(drvHdr);

            var grid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 440 };
            grid.Columns.Add(new DataGridTextColumn { Header = L("Device", "الجهاز"), Binding = new System.Windows.Data.Binding("Device"), Width = 280 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Signature", "التوقيع"), Binding = new System.Windows.Data.Binding("Status"), Width = 120 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Provider", "المزود"), Binding = new System.Windows.Data.Binding("Provider"), Width = 180 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Version", "الإصدار"), Binding = new System.Windows.Data.Binding("Version"), Width = 120 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Date", "التاريخ"), Binding = new System.Windows.Data.Binding("Date"), Width = 100 });
            grid.Columns.Add(new DataGridTextColumn { Header = "INF", Binding = new System.Windows.Data.Binding("Inf"), Width = 110 });
            DataGridSortHelper.Attach(grid);
            sp.Children.Add(grid);

            if (_cachedDrivers != null && (DateTime.UtcNow - _lastDriversFetchUtc).TotalSeconds < 120)
            {
                grid.ItemsSource = _cachedDrivers;
                drvHdr.Text = L($"Installed Signed Drivers ({_cachedDrivers.Count} drivers)", $"التعريفات المثبّتة ({_cachedDrivers.Count} تعريف)");
            }
            else
            {
                _ = Task.Run(() => SystemEngine.GetDrivers()).ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully)
                    {
                        _cachedDrivers = t.Result;
                        _lastDriversFetchUtc = DateTime.UtcNow;
                        Dispatcher.Invoke(() =>
                        {
                            grid.ItemsSource = t.Result;
                            drvHdr.Text = L($"Installed Signed Drivers ({t.Result.Count} drivers)", $"التعريفات المثبّتة ({t.Result.Count} تعريف)");
                        });
                    }
                });
            }

            return sp;
        }

        private static string BuildSluiErrorGuidance(string output, bool arabic)
        {
            if (string.IsNullOrWhiteSpace(output)) return "";
            if (output.IndexOf("0xC004F069", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return arabic
                    ? "تفسير الخطأ 0xC004F069: المفتاح المدخل لا يطابق إصدار ويندوز الحالي (مثلاً مفتاح Home على Pro أو العكس، أو نسخة/قناة ترخيص غير مدعومة). يمكنك فتح أداة التشخيص الرسمية (slui.exe 0x2a 0xC004F069) أو إعدادات التفعيل (ms-settings:activation)."
                    : "Error 0xC004F069: The product key does not match the installed Windows edition. Open slui.exe 0x2a 0xC004F069 or Activation Settings (ms-settings:activation) to verify edition matching.";
            }
            if (output.IndexOf("0xC004F050", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return arabic
                    ? "تفسير الخطأ 0xC004F050: مفتاح المنتج غير مقبول على إصدار/قناة ويندوز الحالية (مثل إدخال مفتاح KMS/GVLK خاص بـ Pro على Enterprise)."
                    : "Error 0xC004F050: The product key is not valid for the installed Windows edition or licensing channel.";
            }
            return "";
        }

        private UIElement BuildLicensePage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("Windows & Office License Diagnostics & System Reports", "فحص تراخيص ويندوز وأوفيس وتصدير التقارير")));

            var wpAct = new WrapPanel();
            wpAct.Children.Add(MakeBtn(L("Windows License (slmgr)", "تفاصيل ترخيص ويندوز"), L("Runs slmgr.vbs /dlv & /xpr", "يعرض تفاصيل تفعيل ويندوز الرسمية"), "safe",
                () => SystemEngine.RunPowerShell("cscript //nologo \"$env:WINDIR\\System32\\slmgr.vbs\" /dlv; cscript //nologo \"$env:WINDIR\\System32\\slmgr.vbs\" /xpr", "Windows License"), true, 225));
            wpAct.Children.Add(MakeBtn(L("Office Status (OSPP)", "حالة ترخيص أوفيس"), L("Finds OSPP.VBS and checks Office activation", "يفحص تفعيل أوفيس عبر OSPP.VBS"), "safe",
                () => SystemEngine.RunPowerShell("$p=Get-ChildItem 'C:\\Program Files\\Microsoft Office','C:\\Program Files (x86)\\Microsoft Office' -Filter OSPP.VBS -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1; if($p){cscript //nologo $p.FullName /dstatus} else {Write-Host 'OSPP.VBS not found' -ForegroundColor Yellow}", "Office OSPP"), false, 210));
            wpAct.Children.Add(MakeBtn(L("Activation Settings", "إعدادات التفعيل"), L("Opens ms-settings:activation", "يفتح صفحة تفعيل ويندوز"), "safe",
                () => SystemEngine.RunTool("ms-settings:activation"), false, 195));
            wpAct.Children.Add(MakeBtn(L("Client Work Report (HTML)", "تقرير شغل للعميل (HTML)"), L("Exports printable session report for client handover", "يصدّر تقرير شغل احترافي قابل للطباعة لتسليمه للعميل"), "safe", () => _ = ExportClientWorkReportAsync(), false, 225));
            wpAct.Children.Add(MakeBtn(L("Export System Report (HTML)", "تصدير تقرير النظام (HTML)"), L("Exports hardware, identity, health & SMART report as HTML to Documents\\MouAlaCare", "يصدّر تقريراً شاملاً للجهاز بصيغة HTML قابلة للطباعة"), "safe",
                () => _ = ExportSystemHtmlReportAsync(), false, 235));
            wpAct.Children.Add(MakeBtn(L("Open Reports Folder", "فتح مجلد التقارير"), L("Opens Documents\\MouAlaCare", "يفتح مجلد التقارير المحفوظة"), "safe",
                () => SystemEngine.RunTool("explorer.exe", SystemEngine.GetReportsDirectory()), false, 195));
            sp.Children.Add(wpAct);

            var keyRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 12) };
            var keyBox = new TextBox { Style = (Style)FindResource("McTextBox"), Width = 310, Margin = new Thickness(0, 0, 10, 0), Text = "XXXXX-XXXXX-XXXXX-XXXXX-XXXXX" };
            keyRow.Children.Add(keyBox);
            keyRow.Children.Add(MakeBtnAsync(L("Install Product Key", "تثبيت مفتاح رسمي"), L("Runs slmgr /ipk + /ato directly via cscript without writing the key to disk", "يثبّت مفتاح ويندوز الرسمي ويفعّله مباشرة بدون كتابة المفتاح في أي ملف مؤقت"), "confirm", async () =>
            {
                string k = keyBox.Text.Trim().ToUpperInvariant();
                if (!SystemEngine.IsValidWindowsProductKey(k)) { MessageBox.Show(L("Enter a valid 25-character key.", "أدخل مفتاحاً صحيحاً من 25 خانة."), "MouAla Care"); return; }
                var preflight = ProductKeyPreflight.InspectKey(k, ProductKeyPreflight.GetInstalledWindowsEditionSafe());
                if (preflight.HasWarning)
                {
                    var lines = new System.Collections.Generic.List<string>();
                    if (preflight.IsGvlk)
                    {
                        lines.Add(L(
                            $"Notice: This key matches a public KMS/GVLK client key ({preflight.KeyEditionHint}) and will not permanently activate Windows without a KMS server.",
                            $"تنبيه: هذا المفتاح يبدو كمفتاح KMS/GVLK عام ({preflight.KeyEditionHint}) ولن يفعّل ويندوز نهائياً بدون خادم KMS مؤسسي."));
                    }
                    if (preflight.EditionMismatch)
                    {
                        lines.Add(L(
                            $"Edition mismatch: Key targets '{preflight.KeyEditionHint}', while Windows is '{preflight.InstalledEdition}'.",
                            $"عدم تطابق الإصدار: المفتاح مخصص لـ '{preflight.KeyEditionHint}' بينما النسخة الحالية هي '{preflight.InstalledEdition}'."));
                    }
                    lines.Add(L("Continue with slmgr /ipk anyway?", "هل تريد المتابعة وتشغيل slmgr /ipk رغم هذا التنبيه؟"));
                    if (!Confirm(string.Join("\n\n", lines))) return;
                }
                else if (!Confirm(L("Install and activate this Windows product key?", "تثبيت وتفعيل هذا المفتاح؟")))
                {
                    return;
                }

                keyBox.Text = "";
                bool isAr = _settings.IsArabic;
                var result = await RunWithLoadingAsync(
                    L("Installing and activating Windows product key...", "جارٍ تثبيت وتفعيل مفتاح ويندوز..."),
                    () => Task.Run(() =>
                    {
                        string slmgr = System.IO.Path.Combine(SystemEngine.SystemDir, "slmgr.vbs");
                        var ipk = SystemEngine.RunHiddenArgs("cscript.exe", new[] { "//nologo", slmgr, "/ipk", k }, 30000);
                        string ipkMsg = !string.IsNullOrWhiteSpace(ipk.StdOut) ? ipk.StdOut.Trim() : (ipk.StdErr ?? "").Trim();
                        if (ipk.ExitCode != 0)
                        {
                            string rawErr = App.SanitizeLogText(string.IsNullOrWhiteSpace(ipkMsg) ? $"slmgr /ipk failed (Exit Code: {ipk.ExitCode})." : ipkMsg);
                            string hint = BuildSluiErrorGuidance(rawErr, isAr);
                            return (false, string.IsNullOrEmpty(hint) ? rawErr : (rawErr + Environment.NewLine + Environment.NewLine + hint));
                        }

                        var ato = SystemEngine.RunHiddenArgs("cscript.exe", new[] { "//nologo", slmgr, "/ato" }, 45000);
                        string atoMsg = !string.IsNullOrWhiteSpace(ato.StdOut) ? ato.StdOut.Trim() : (ato.StdErr ?? "").Trim();
                        string combined = App.SanitizeLogText(string.IsNullOrWhiteSpace(atoMsg) ? ipkMsg : (ipkMsg + Environment.NewLine + atoMsg));
                        bool ok = ato.ExitCode == 0;
                        if (!ok)
                        {
                            string hint = BuildSluiErrorGuidance(combined, isAr);
                            if (!string.IsNullOrEmpty(hint))
                                combined = combined + Environment.NewLine + Environment.NewLine + hint;
                        }
                        return (ok, combined);
                    }));

                Log(result.Item1
                    ? L("Windows product key installed and activation command completed.", "تم تثبيت مفتاح ويندوز وإكمال أمر التفعيل.")
                    : L("Windows product key installation/activation reported an error.", "أبلغ تثبيت/تفعيل مفتاح ويندوز عن خطأ."));
                ShowToast(result.Item1 ? L("Product key operation finished.", "اكتملت عملية المفتاح.") : L("Product key operation failed.", "فشلت عملية المفتاح."), isError: !result.Item1);
                if (result.Item1)
                {
                    MessageBox.Show(result.Item2, L("Activation Result", "نتيجة التفعيل"), MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else if ((result.Item2 ?? "").IndexOf("0xC004F069", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var diagAns = MessageBox.Show(
                        result.Item2 + "\n\n" + L(
                            "Open Windows Activation Troubleshooter (slui.exe 0x2a 0xC004F069) now?",
                            "هل تريد فتح أداة تشخيص التفعيل الرسمية (slui.exe 0x2a 0xC004F069) الآن؟"),
                        L("Activation Result", "نتيجة التفعيل"),
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);
                    if (diagAns == MessageBoxResult.Yes)
                        SystemEngine.RunTool("slui.exe", "0x2a 0xC004F069");
                }
                else
                {
                    MessageBox.Show(result.Item2, L("Activation Result", "نتيجة التفعيل"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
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
                            bRow.Children.Add(MakeBtn(L("Reveal OEM Key", "إظهار مفتاح OEM"), L("Shows full BIOS OEM key on screen", "يعرض مفتاح OEM الكامل"), "confirm", () => oemTxt.Text = "OEM Key: " + lic.OemKey, false, 175));
                            bRow.Children.Add(MakeBtn(L("Copy OEM Key", "نسخ مفتاح OEM"), L("Copies BIOS OEM key to clipboard", "ينسخ مفتاح OEM للحافظة"), "confirm", () => { Clipboard.SetText(lic.OemKey); Log("OEM key copied."); ShowToast(L("BIOS OEM key copied.", "تم نسخ مفتاح OEM للحافظة.")); }, false, 175));
                        }
                    });
                }
            });

            return sp;
        }

        private async Task ExportClientWorkReportAsync()
        {
            Log(L("Generating printable Client Work Report...", "جارٍ إنشاء تقرير العمليات للعميل..."));
            bool isAr = _settings.IsArabic;
            List<string> snapshotLog;
            lock (_sessionLog) { snapshotLog = new List<string>(_sessionLog); }
            string path = await RunWithLoadingAsync(
                L("Generating Client Work Report...", "جاري إنشاء تقرير عمليات العميل..."),
                () => Task.Run(() =>
                {
                    var id = _cachedIdentity ?? ItEngineerEngine.GetPcIdentitySummary(isAr);
                    return SystemEngine.ExportClientSessionReport(id, snapshotLog, isAr);
                }));
            Log(L("Exported Client Report: ", "تم تصدير تقرير العميل: ") + path);
            ShowToast(L("Client report exported.", "تم تصدير تقرير العميل بنجاح."));
            SystemEngine.RunTool(path);
        }

        private async Task ExportSystemHtmlReportAsync()
        {
            Log(L("Generating full HTML system report...", "جارٍ إنشاء تقرير النظام الشامل (HTML)..."));
            bool isAr = _settings.IsArabic;
            string path = await RunWithLoadingAsync(
                L("Generating System Report (HTML)...", "جاري إنشاء تقرير النظام الشامل (HTML)..."),
                () => Task.Run(() =>
                {
                    var snap = _lastSnap ?? SystemEngine.SampleHardware();
                    var id = _cachedIdentity ?? ItEngineerEngine.GetPcIdentitySummary(isAr);
                    var disks = MaintenanceEngine.GetDiskSmartInfo(isAr);
                    return SystemEngine.ExportFullHtmlReport(snap, id, _lastFindings, disks, isAr);
                }));
            Log(L("Exported system report: ", "تم تصدير تقرير النظام: ") + path);
            ShowToast(L("System HTML report exported.", "تم تصدير تقرير النظام (HTML) بنجاح."));
            SystemEngine.RunTool(path);
        }

        private UIElement BuildSettingsPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("Appearance, Preferences & Utilities", "المظهر والإعدادات والأدوات السريعة")));

            var card = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var inner = new StackPanel();
            bool portableActive = SystemEngine.IsPortableMode;
            string activeDataDir = SystemEngine.GetDataDirectory();
            string activeReportsDir = SystemEngine.GetReportsDirectory();
            inner.Children.Add(new TextBlock { Text = $"MouAla Care v{SystemEngine.AppVersion} (IT Pro — {(portableActive ? "Portable USB Mode" : "Standard Mode")}) • .NET 10 LTS Pure WPF", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("AccentBrush") });
            inner.Children.Add(new TextBlock
            {
                Text = portableActive
                    ? L($"Portable Mode ACTIVE (portable.flag found). Settings, logs & reports stay on this drive:\n• Data: {activeDataDir}\n• Reports: {activeReportsDir}",
                        $"وضع الفلاشة المحمول مفعّل (portable.flag موجود). تُحفظ الإعدادات والسجلات والتقارير على نفس الفلاشة بدون ترك أثر في مجلدات العميل:\n• الإعدادات والسجلات: {activeDataDir}\n• التقارير: {activeReportsDir}")
                    : L($"Standard Mode. Settings & logs: {activeDataDir}  |  Reports: {activeReportsDir}\nTip: Enable Portable Mode (portable.flag) below to keep everything beside MouAla_Care.exe on a technician USB drive.",
                        $"الوضع القياسي. الإعدادات والسجلات: {activeDataDir}  |  التقارير: {activeReportsDir}\nتلميح: فعّل وضع الفلاشة المحمول (portable.flag) بالأسفل لحفظ الإعدادات والتقارير بجانب البرنامج مباشرة على فلاشة الدعم الفني."),
                Foreground = (Brush)FindResource(portableActive ? "GoodBrush" : "MutedBrush"),
                Margin = new Thickness(0, 4, 0, 14),
                TextWrapping = TextWrapping.Wrap
            });

            var wp1 = new WrapPanel();
            wp1.Children.Add(MakeBtn(L("Language: العربية / EN", "اللغة: عربي / EN"), L("Switches UI language and direction", "يبدّل لغة الواجهة واتجاهها فوراً"), "safe", () => LangBtn_Click(null, null), true, 210));
            wp1.Children.Add(MakeBtn(_settings.IsDarkTheme ? L("Switch to Light Theme", "التبديل للمظهر الفاتح") : L("Switch to Dark Theme", "التبديل للمظهر الداكن"), L("Toggles Dark and Light themes", "يبدّل بين الوضع الليلي والنهاري"), "safe", () => ThemeBtn_Click(null, null), false, 215));
            wp1.Children.Add(MakeBtn(
                L($"Portable Mode [{(portableActive ? "ON" : "OFF")}]", $"وضع الفلاشة [{(portableActive ? "مفعّل" : "متوقف")}]"),
                L("Creates or removes portable.flag beside MouAla_Care.exe so settings, error.log and HTML reports stay in .\\PortableData", "ينشئ أو يحذف ملف portable.flag بجانب البرنامج لحفظ الإعدادات والتقارير داخل مجلد PortableData على نفس الفلاشة"),
                "confirm", () =>
                {
                    bool target = !SystemEngine.IsPortableMode;
                    string prompt = target
                        ? L("Enable Portable Mode by creating 'portable.flag' beside MouAla_Care.exe?\nSettings, logs and reports will be saved inside .\\PortableData.",
                            "تفعيل وضع الفلاشة المحمول بإنشاء ملف 'portable.flag' بجانب البرنامج؟\nسيتم حفظ الإعدادات والسجلات والتقارير داخل مجلد PortableData بجانب البرنامج مباشرة.")
                        : L("Disable Portable Mode and remove 'portable.flag'?\nStorage will return to %LOCALAPPDATA%\\MouAlaCare and Documents\\MouAlaCare.",
                            "إيقاف وضع الفلاشة المحمول وحذف ملف 'portable.flag'؟\nسيعود الحفظ إلى مجلدات المستخدم القياسية.");
                    if (!Confirm(prompt)) return;

                    var res = SystemEngine.SetPortableMode(target, _settings.IsArabic, null, _settings);
                    Log(res.Message.Replace("\n", "| "));
                    UpdateTitleVersionBadge();
                    ShowToast(res.Success
                        ? (target ? L("Portable Mode enabled (portable.flag).", "تم تفعيل وضع الفلاشة المحمول (portable.flag).") : L("Portable Mode disabled.", "تم إيقاف وضع الفلاشة المحمول."))
                        : res.Message,
                        isError: !res.Success, durationMs: 4500);
                    ShowPage("settings");
                }, portableActive, 235));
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
            wpMisc.Children.Add(MakeBtn(L("Open Data Folder", "فتح مجلد الإعدادات"), L("Opens %LOCALAPPDATA%\\MouAlaCare", "يفتح مجلد الإعدادات والسجلات"), "safe", () => SystemEngine.RunTool("explorer.exe", SystemEngine.GetDataDirectory()), false, 200));
            wpMisc.Children.Add(MakeBtn(L("Open Reports Folder", "فتح مجلد التقارير"), L("Opens Documents\\MouAlaCare", "يفتح مجلد التقارير"), "safe", () => SystemEngine.RunTool("explorer.exe", SystemEngine.GetReportsDirectory()), false, 200));
            inner.Children.Add(wpMisc);

            card.Child = inner;
            sp.Children.Add(card);

            // Safe PC Setup Card (Desktop Icons/Ext, Separate Private-Only RDP Toggle, Validated Rename PC)
            sp.Children.Add(MakeSectionHeader(L("Quick PC Setup & Remote Desktop (Safe & Reversible)", "إعدادات الجهاز السريعة وسطح المكتب البعيد (آمنة وقابلة للتراجع)")));
            var setupCard = new Border { Style = (Style)FindResource("McCard") };
            var setupStack = new StackPanel();
            var setupWp = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };

            setupWp.Children.Add(MakeBtnAsync(
                L("Post-Format UI Pack (Safe)", "حزمة واجهة ما بعد الفورمات (آمنة)"),
                L("Shows Desktop icons (This PC/Network/Control Panel) & file extensions only (does NOT touch RDP/Firewall)", "يُظهر أيقونات سطح المكتب وامتدادات الملفات فقط بدون المساس بـ RDP أو الجدار الناري"),
                "confirm", async () =>
                {
                    if (!Confirm(L("Apply Safe UI Pack (Desktop Icons + File Extensions)?", "تطبيق حزمة الواجهة الآمنة (أيقونات سطح المكتب + الامتدادات)؟"))) return;
                    bool ar = _settings.IsArabic;
                    string msg = await Task.Run(() => ItEngineerEngine.ApplyPostFormatSafeUiPack(ar));
                    Log(L("Safe Post-Format UI Pack applied.", "تم تطبيق حزمة الواجهة الآمنة."));
                    MessageBox.Show(msg, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
                }, true, 255));

            bool rdpOn = ItEngineerEngine.IsRdpEnabled();
            setupWp.Children.Add(MakeBtnAsync(
                L($"Remote Desktop RDP [{(rdpOn ? "ON - Private" : "OFF")}]", $"سطح المكتب البعيد RDP [{(rdpOn ? "مفعّل - خاص فقط" : "متوقف")}]"),
                L("Toggles RDP strictly on Private/Domain networks (Public profile stays blocked)", "يفعّل أو يوقف RDP على الشبكات الخاصة والدومين فقط مع إبقاء الشبكات العامة مغلقة"),
                "danger", async () =>
                {
                    bool target = !ItEngineerEngine.IsRdpEnabled();
                    if (!Confirm(target
                        ? L("Enable Remote Desktop (RDP) on Private & Domain networks ONLY (Public stays blocked)?", "تفعيل سطح المكتب البعيد (RDP) على الشبكات الخاصة والدومين فقط (الشبكات العامة ستبقى مغلقة)؟")
                        : L("Disable Remote Desktop (RDP) and close its firewall ports?", "إيقاف سطح المكتب البعيد (RDP) وإغلاق منافذه؟"))) return;
                    bool ar = _settings.IsArabic;
                    string msg = await Task.Run(() => ItEngineerEngine.SetRdpEnabled(target, ar));
                    Log(msg);
                    MessageBox.Show(msg, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
                    ShowPage("settings");
                }, rdpOn, 275));

            setupStack.Children.Add(setupWp);

            var renRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            var renBox = new TextBox { Style = (Style)FindResource("McTextBox"), Width = 240, Margin = new Thickness(0, 0, 10, 0), Text = Environment.MachineName };
            renRow.Children.Add(renBox);
            renRow.Children.Add(MakeBtn(L("Rename PC", "تغيير اسم الجهاز"), L("Validates Windows NetBIOS rules (1-15 ASCII chars) and runs Rename-Computer", "يتحقق من صحة الاسم حسب قواعد ويندوز ثم يغيّر اسم الجهاز"), "danger", () =>
            {
                string nn = renBox.Text.Trim();
                if (nn.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                {
                    ShowToast(L("Enter a different computer name first.", "أدخل اسماً جديداً مختلفاً عن الاسم الحالي."), isError: true);
                    return;
                }
                if (!ItEngineerEngine.IsValidComputerName(nn))
                {
                    MessageBox.Show(L("Invalid computer name! Use 1-15 ASCII letters, digits, or hyphens (not all digits).", "اسم غير صالح! استخدم 1-15 حرفاً إنجليزياً أو أرقاماً أو شرطة (-)."), "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (Confirm(L($"Rename this PC to '{nn}'? (Restart required)", $"تغيير اسم الجهاز إلى '{nn}'؟ (سيتطلب إعادة تشغيل)")))
                {
                    SystemEngine.RunPowerShell($"Rename-Computer -NewName '{nn}' -Force; Write-Host 'Renamed! Restart PC to apply.' -ForegroundColor Green", "Rename PC");
                    Log("Rename PC requested: " + nn);
                }
            }, false, 185));
            setupStack.Children.Add(renRow);
            setupCard.Child = setupStack;
            sp.Children.Add(setupCard);
            return sp;
        }
        #endregion

    }
}

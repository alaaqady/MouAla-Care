using System;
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
        private DataGrid _itPrintersGrid;

        #region SECTION 2: PRINTERS & SCANNER HUB
        private UIElement BuildPrintersPage()
        {
            var sp = new StackPanel();

            sp.Children.Add(MakeSectionHeader(L("📁 Local Scan Folder & Scanner Tools", "📁 مجلد السكانر وأدوات المسح الضوئي")));
            var scanCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var scanStack = new StackPanel();
            scanStack.Children.Add(new TextBlock
            {
                Text = L("Creates local C:\\Scan folder (without network sharing) and sets it as the default Windows scanner folder.",
                         "ينشئ مجلد C:\\Scan محلياً فقط (بدون مشاركة على الشبكة) ويضبطه كمجلد افتراضي للسكانر في ويندوز."),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var scanWp = new WrapPanel();
            scanWp.Children.Add(MakeBtnAsync(
                L("📁 Create Scan Folder Only (C:\\Scan)", "📁 إنشاء مجلد Scan فقط (C:\\Scan)"),
                L("Creates local C:\\Scan folder only without SMB network sharing", "ينشئ مجلد C:\\Scan محلياً فقط بدون تفعيل المشاركة الشبكية"),
                "safe", async () =>
                {
                    bool ar = _settings.IsArabic;
                    var res = await Task.Run(() => ItEngineerEngine.CreateScanFolderOnly(ar));
                    if (res.Success && !string.IsNullOrEmpty(res.FolderPath))
                    {
                        try { Clipboard.SetText(res.FolderPath); } catch { }
                        Log("Created local Scan folder: " + res.FolderPath);
                        ShowToast(L("Created C:\\Scan (path copied).", "تم إنشاء مجلد C:\\Scan بنجاح (تم نسخ المسار)."));
                        SystemEngine.RunTool("explorer.exe", res.FolderPath);
                    }
                    else
                    {
                        Log("Scan folder error: " + res.Message);
                        ShowToast(res.Message, isError: true);
                    }
                }, true, 260));

            scanWp.Children.Add(MakeBtn(
                L("📠 Windows Fax & Scan", "📠 فتح Windows Fax & Scan"),
                L("Opens Windows Fax & Scan (wfs.exe) or offers 1-click installation if missing on Windows 11", "يفتح برنامج الفاكس والمسح الضوئي wfs.exe أو يعرض تثبيته تلقائياً إذا كان غير مثبّت في ويندوز 11"),
                "safe", () => LaunchWindowsFaxAndScan(), false, 215));

            scanWp.Children.Add(MakeBtn(
                L("📷 Scanner Wizard (WIA)", "📷 معالج السكانر المباشر"),
                L("Opens wiaacmgr.exe", "يفتح معالج المسح الضوئي المباشر"),
                "safe", () => SystemEngine.RunTool("wiaacmgr.exe"), false, 200));

            scanStack.Children.Add(scanWp);
            scanCard.Child = scanStack;
            sp.Children.Add(scanCard);

            sp.Children.Add(MakeSectionHeader(L("🖨 Printer Maintenance & Quick Tools", "🖨 صيانة الطابعات والأدوات السريعة")));
            var fixCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var fixWp = new WrapPanel();

            fixWp.Children.Add(MakeBtnAsync(
                L("🧹 Clear Stuck Print Queue", "🧹 مسح طابور الطباعة العالق"),
                L("Stops Spooler, clears stuck jobs in System32\\spool\\PRINTERS and restarts Spooler", "يوقف الخدمة ويمسح الأوامر العالقة ويعيد تشغيل الطباعة"),
                "confirm", async () =>
                {
                    bool ar = _settings.IsArabic;
                    string msg = await RunWithLoadingAsync(
                        L("Clearing print spooler queue...", "جاري مسح طابور الطباعة العالق..."),
                        () => Task.Run(() => ItEngineerEngine.ClearPrintSpoolerQueue(ar)));
                    Log(msg);
                    ShowToast(msg);
                }, true, 230));

            fixWp.Children.Add(MakeBtn(L("🖨 Devices & Printers", "🖨 الأجهزة والطابعات الكلاسيكية"), L("Opens classic Devices and Printers", "يفتح الأجهزة والطابعات الكلاسيكية"), "safe",
                () => SystemEngine.RunTool("explorer.exe", "shell:::{A8A91A66-3A7D-4424-8D24-04E180695C7A}"), false, 215));

            fixWp.Children.Add(MakeBtn(L("⚙ Print Management", "⚙ إدارة الطابعات"), L("Opens printmanagement.msc", "يفتح وحدة إدارة الطابعات"), "safe",
                () => SystemEngine.RunTool("printmanagement.msc"), false, 185));

            fixCard.Child = fixWp;
            sp.Children.Add(fixCard);

            var prnHdr = MakeSectionHeader(L("📋 Installed Printers (Loading...)", "📋 الطابعات المثبّتة على الجهاز (جارٍ التحميل...)"));
            sp.Children.Add(prnHdr);

            _itPrintersGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 260 };
            _itPrintersGrid.Columns.Add(new DataGridTextColumn { Header = "★", Binding = new System.Windows.Data.Binding("DefaultText"), Width = 42 });
            _itPrintersGrid.Columns.Add(new DataGridTextColumn { Header = L("Printer Name", "اسم الطابعة"), Binding = new System.Windows.Data.Binding("Name"), Width = 250 });
            _itPrintersGrid.Columns.Add(new DataGridTextColumn { Header = L("Sharing", "المشاركة"), Binding = new System.Windows.Data.Binding("SharedText"), Width = 105 });
            _itPrintersGrid.Columns.Add(new DataGridTextColumn { Header = L("Share Name", "اسم المشاركة"), Binding = new System.Windows.Data.Binding("ShareName"), Width = 145 });
            _itPrintersGrid.Columns.Add(new DataGridTextColumn { Header = L("Port", "المنفذ"), Binding = new System.Windows.Data.Binding("PortName"), Width = 155 });
            _itPrintersGrid.Columns.Add(new DataGridTextColumn { Header = L("Status", "الحالة"), Binding = new System.Windows.Data.Binding("Status"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            sp.Children.Add(_itPrintersGrid);

            async Task ReloadPrintersAsync()
            {
                bool ar = _settings.IsArabic;
                prnHdr.Text = L("📋 Installed Printers (Loading...)", "📋 الطابعات المثبّتة على الجهاز (جارٍ التحميل...)");
                var rows = await Task.Run(() => ItEngineerEngine.GetInstalledPrinters(ar));
                if (_itPrintersGrid != null) _itPrintersGrid.ItemsSource = rows;
                prnHdr.Text = L($"📋 Installed Printers ({rows.Count} found — Share / Default / Test Page)", $"📋 الطابعات المثبّتة ({rows.Count} طابعة — مشاركة / افتراضية / اختبار)");
            }

            var prnBar = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            prnBar.Children.Add(MakeBtnAsync(L("📤 Share Selected Printer", "📤 مشاركة الطابعة المحددة"), L("Shares selected printer on the network", "يفعّل مشاركة الطابعة المحددة على الشبكة"), "confirm", async () =>
            {
                if (_itPrintersGrid?.SelectedItem is PrinterInfoRow p)
                {
                    string shareName = PromptInputDialog(
                        L("Share Printer", "مشاركة الطابعة"),
                        L($"Enter network share name for '{p.Name}':", $"أدخل اسم المشاركة للطابعة '{p.Name}':"),
                        string.IsNullOrWhiteSpace(p.ShareName) || p.ShareName == "-" ? p.Name.Replace(" ", "_") : p.ShareName);
                    if (string.IsNullOrWhiteSpace(shareName)) return;
                    bool ar = _settings.IsArabic;
                    var res = await Task.Run(() => ItEngineerEngine.SetPrinterSharing(p.Name, shareName, true, ar));
                    Log(res.Message);
                    await ReloadPrintersAsync();
                    ShowToast(res.Message, isError: !res.Success);
                }
                else ShowToast(L("Select a printer from the table first.", "اختر طابعة من الجدول أولاً."), isError: true);
            }, true, 215));

            prnBar.Children.Add(MakeBtnAsync(L("🚫 Unshare Printer", "🚫 إلغاء المشاركة"), L("Disables sharing for selected printer", "يوقف مشاركة الطابعة المحددة"), "confirm", async () =>
            {
                if (_itPrintersGrid?.SelectedItem is PrinterInfoRow p)
                {
                    bool ar = _settings.IsArabic;
                    var res = await Task.Run(() => ItEngineerEngine.SetPrinterSharing(p.Name, p.ShareName, false, ar));
                    Log(res.Message);
                    await ReloadPrintersAsync();
                    ShowToast(res.Message, isError: !res.Success);
                }
                else ShowToast(L("Select a printer from the table first.", "اختر طابعة من الجدول أولاً."), isError: true);
            }, false, 165));

            prnBar.Children.Add(MakeBtnAsync(L("⭐ Set Default", "⭐ تعيين كافتراضية"), L("Sets selected printer as default", "يجعل الطابعة المحددة افتراضية"), "safe", async () =>
            {
                if (_itPrintersGrid?.SelectedItem is PrinterInfoRow p)
                {
                    bool ar = _settings.IsArabic;
                    var res = await Task.Run(() => ItEngineerEngine.SetDefaultPrinter(p.Name, ar));
                    Log(res.Message);
                    await ReloadPrintersAsync();
                    ShowToast(res.Message, isError: !res.Success);
                }
                else ShowToast(L("Select a printer from the table first.", "اختر طابعة من الجدول أولاً."), isError: true);
            }, false, 160));

            prnBar.Children.Add(MakeBtn(L("🖨 Test Page", "🖨 صفحة اختبار"), L("Sends a test page to selected printer", "يطبع صفحة اختبار على الطابعة المحددة"), "safe", () =>
            {
                if (_itPrintersGrid?.SelectedItem is PrinterInfoRow p)
                {
                    _ = Task.Run(() => ItEngineerEngine.PrintTestPage(p.Name));
                    Log("Sent test page to: " + p.Name);
                    ShowToast(L("Test page sent.", "تم إرسال صفحة اختبار للطابعة."));
                }
                else ShowToast(L("Select a printer from the table first.", "اختر طابعة من الجدول أولاً."), isError: true);
            }, false, 145));

            prnBar.Children.Add(MakeBtn(L("↻ Refresh", "↻ تحديث"), L("Reloads printer list", "تحديث قائمة الطابعات"), "safe",
                () => _ = ReloadPrintersAsync(), false, 120));

            sp.Children.Add(prnBar);
            _ = ReloadPrintersAsync();
            return sp;
        }

        private void LaunchWindowsFaxAndScan()
        {
            string wfsPath = ItEngineerEngine.FindWindowsFaxAndScanExe();
            if (!string.IsNullOrEmpty(wfsPath))
            {
                SystemEngine.RunTool(wfsPath);
                Log("Launched Windows Fax & Scan: " + wfsPath);
                return;
            }

            // On Windows 11 (22H2+), WFS.exe is an Optional Feature (Print.Fax.Scan~~~~0.0.1.0) not installed by default.
            var answer = MessageBox.Show(
                L("Windows Fax & Scan (WFS.exe) is not installed on this Windows version (it is an Optional Feature in Windows 11).\n\n• Click YES to install Windows Fax & Scan automatically now and launch it.\n• Click NO to open the built-in Scanner Wizard (wiaacmgr.exe) instead.",
                  "ميزة Windows Fax & Scan (WFS.exe) غير مثبّتة افتراضياً في هذه النسخة من ويندوز 11.\n\n• اضغط (نعم) لتثبيتها تلقائياً عبر ميزات ويندوز الاختيارية ثم فتحها.\n• اضغط (لا) لفتح معالج السكانر المباشر (wiaacmgr.exe) كبديل فوري."),
                "MouAla Care", MessageBoxButton.YesNoCancel, MessageBoxImage.Information);

            if (answer == MessageBoxResult.Yes)
            {
                SystemEngine.RunPowerShell(
                    "Write-Host 'Installing Windows Fax & Scan (Print.Fax.Scan~~~~0.0.1.0)...' -ForegroundColor Yellow;" + Environment.NewLine +
                    "Add-WindowsCapability -Online -Name Print.Fax.Scan~~~~0.0.1.0;" + Environment.NewLine +
                    "if (Test-Path \"$env:WINDIR\\System32\\WFS.exe\") { Start-Process \"$env:WINDIR\\System32\\WFS.exe\"; Write-Host 'Windows Fax & Scan installed and launched!' -ForegroundColor Green } else { Write-Host 'Install finished. Reopen Windows Fax & Scan from MouAla Care.' -ForegroundColor Cyan }",
                    "Install Windows Fax & Scan");
                Log("Requested installation of Windows Fax & Scan optional feature.");
            }
            else if (answer == MessageBoxResult.No)
            {
                string wia = SystemEngine.ResolveExe("wiaacmgr.exe");
                if (!string.IsNullOrEmpty(wia))
                {
                    SystemEngine.RunTool(wia);
                    Log("Opened Scanner Wizard (wiaacmgr.exe) as fallback.");
                }
                else
                {
                    SystemEngine.RunTool("ms-settings:optionalfeatures");
                }
            }
        }
        #endregion
    }
}

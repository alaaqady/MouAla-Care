using System;
using System.IO;
using System.Linq;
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
        private DataGrid _itCertsGrid;
        private DataGrid _itToolsGrid;
        private DataGrid _itPrintersGrid;
        private TextBlock _itCertsSummary;

        #region SECTION 2: PC SETUP, 4 CERTIFICATES & DEPLOYMENT WORKFLOW
        private UIElement BuildProvisioningPage()
        {
            var sp = new StackPanel();

            // 1. Network Internet Certificates (4 Certificates 1-Click Installer)
            sp.Children.Add(MakeSectionHeader(L("🔒 Network Internet Certificates Installer (LocalMachine\\Root)", "🔒 تثبيت شهادات الدخول على الإنترنت (الشهادات الـ 4 بضغطة واحدة)")));
            var certCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var certStack = new StackPanel();

            _itCertsSummary = new TextBlock
            {
                Text = L("Scanning Certificates folder...", "جارٍ فحص مجلد الشهادات..."),
                Foreground = (Brush)FindResource("AccentBrush"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            certStack.Children.Add(_itCertsSummary);

            var certBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            certBtns.Children.Add(MakeBtn(
                L("🔒 Install All Certificates (1-Click)", "🔒 تثبيت جميع الشهادات بضغطة واحدة"),
                L("Installs all .cer/.crt files in Certificates folder to Trusted Root (LocalMachine\\Root)", "يثبّت جميع الشهادات الموجودة في مجلد Certificates داخل Trusted Root لتشغيل الإنترنت فوراً"),
                "confirm", async () =>
                {
                    bool ar = _settings.IsArabic;
                    var res = await Task.Run(() => ItEngineerEngine.InstallAllCertificates(ar));
                    Log(res.Summary.Replace("\n", " | "));
                    await RefreshItCertsGridAsync();
                    MessageBox.Show(res.Summary, "MouAla Care", MessageBoxButton.OK, res.Installed > 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
                }, true, 265));

            certBtns.Children.Add(MakeBtn(
                L("➕ Add Certificates (.cer/.crt)", "➕ إضافة شهادات للمجلد"),
                L("Select your certificate files to copy them into the Certificates folder", "اختر ملفات الشهادات لنسخها تلقائياً إلى مجلد Certificates"),
                "safe", async () =>
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog
                    {
                        Title = L("Select Network Certificates", "اختر شهادات الإنترنت"),
                        Filter = "Certificates (*.cer;*.crt;*.der;*.pem)|*.cer;*.crt;*.der;*.pem|All Files (*.*)|*.*",
                        Multiselect = true
                    };
                    if (dlg.ShowDialog() == true)
                    {
                        string dstDir = ItEngineerEngine.GetCertificatesDirectory();
                        foreach (var f in dlg.FileNames)
                            File.Copy(f, Path.Combine(dstDir, Path.GetFileName(f)), true);
                        await RefreshItCertsGridAsync();
                        Log(L($"Added {dlg.FileNames.Length} certificate(s).", $"تمت إضافة {dlg.FileNames.Length} شهادة إلى مجلد Certificates."));
                    }
                }, false, 215));

            certBtns.Children.Add(MakeBtn(L("📂 Open Certs Folder", "📂 فتح مجلد الشهادات"), L("Opens Certificates folder next to MouAla_Care.exe", "يفتح مجلد الشهادات"), "safe",
                () => SystemEngine.RunTool("explorer.exe", ItEngineerEngine.GetCertificatesDirectory()), false, 180));

            certBtns.Children.Add(MakeBtn(L("📜 certlm.msc", "📜 إدارة الشهادات certlm"), L("Opens Local Computer Certificates Manager", "يفتح مدير شهادات الجهاز"), "safe",
                () => SystemEngine.RunTool("certlm.msc"), false, 175));

            certStack.Children.Add(certBtns);

            _itCertsGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 145 };
            _itCertsGrid.Columns.Add(new DataGridTextColumn { Header = L("File", "اسم الملف"), Binding = new System.Windows.Data.Binding("FileName"), Width = 190 });
            _itCertsGrid.Columns.Add(new DataGridTextColumn { Header = L("Status", "الحالة"), Binding = new System.Windows.Data.Binding("StatusText"), Width = 145 });
            _itCertsGrid.Columns.Add(new DataGridTextColumn { Header = L("Subject", "الجهة"), Binding = new System.Windows.Data.Binding("Subject"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            _itCertsGrid.Columns.Add(new DataGridTextColumn { Header = L("Expires", "الانتهاء"), Binding = new System.Windows.Data.Binding("ExpiresText"), Width = 105 });
            certStack.Children.Add(_itCertsGrid);

            certCard.Child = certStack;
            sp.Children.Add(certCard);
            _ = RefreshItCertsGridAsync();

            // 2. Deployment Workflow Launcher (1 -> 2 -> 3 External EXEs in Tools\)
            sp.Children.Add(MakeSectionHeader(L("🚀 PC Deployment Workflow (Step 1 → 2 → 3 from Tools Folder)", "🚀 خطوات تجهيز الجهاز بالترتيب (ملفاتك في مجلد Tools: 1 → 2 → 3)")));
            var toolsCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var toolsStack = new StackPanel();

            var toolRows = ItEngineerEngine.ScanDeploymentTools(_settings.IsArabic);
            var toolBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };

            foreach (var step in toolRows.Take(4))
            {
                var item = step;
                toolBtns.Children.Add(MakeBtn(
                    $"{(item.Exists ? "▶ " : "⚠ ")}{item.Title}",
                    item.FullPath,
                    "confirm",
                    () =>
                    {
                        var r = ItEngineerEngine.LaunchDeploymentTool(item.FullPath, _settings.IsArabic);
                        Log(r.Message);
                        if (!r.Success) MessageBox.Show(r.Message, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                    },
                    item.Exists && item.StepLabel == "1A",
                    280));
            }
            toolsStack.Children.Add(toolBtns);

            var toolsManage = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            toolsManage.Children.Add(MakeBtn(L("➕ Copy EXEs to Tools Folder", "➕ إضافة ملفات التجهيز لمجلد Tools"), L("Select your 1/2/3 .exe files to copy them into Tools folder", "اختر ملفات التجهيز لنسخها داخل مجلد Tools"), "safe", () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = L("Select Deployment Tools (.exe / .cmd / .ps1)", "اختر ملفات التجهيز"),
                    Filter = "Tools (*.exe;*.cmd;*.bat;*.ps1)|*.exe;*.cmd;*.bat;*.ps1|All Files (*.*)|*.*",
                    Multiselect = true
                };
                if (dlg.ShowDialog() == true)
                {
                    string dstDir = ItEngineerEngine.GetToolsDirectory();
                    foreach (var f in dlg.FileNames)
                        File.Copy(f, Path.Combine(dstDir, Path.GetFileName(f)), true);
                    ShowPage("provisioning");
                    Log(L($"Copied {dlg.FileNames.Length} tool(s) to Tools folder.", $"تم نسخ {dlg.FileNames.Length} ملف إلى مجلد Tools."));
                }
            }, false, 235));

            toolsManage.Children.Add(MakeBtn(L("📂 Open Tools Folder", "📂 فتح مجلد Tools"), L("Opens Tools folder next to MouAla_Care.exe", "يفتح مجلد الأدوات بجانب البرنامج"), "safe",
                () => SystemEngine.RunTool("explorer.exe", ItEngineerEngine.GetToolsDirectory()), false, 175));

            toolsManage.Children.Add(MakeBtn(L("▶ Run Selected Tool", "▶ تشغيل الأداة المحددة"), L("Runs selected row from table below as Administrator", "يشغّل الملف المحدد من الجدول بصلاحيات المسؤول"), "confirm", () =>
            {
                if (_itToolsGrid?.SelectedItem is DeploymentToolRow row)
                {
                    var r = ItEngineerEngine.LaunchDeploymentTool(row.FullPath, _settings.IsArabic);
                    Log(r.Message);
                    if (!r.Success) MessageBox.Show(r.Message, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }, false, 180));

            toolsManage.Children.Add(MakeBtn(L("↻ Refresh", "↻ تحديث"), L("Rescans Tools folder", "إعادة فحص المجلد"), "safe", () => ShowPage("provisioning"), false, 115));
            toolsStack.Children.Add(toolsManage);

            _itToolsGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 155, ItemsSource = toolRows };
            _itToolsGrid.MouseDoubleClick += (s, e) =>
            {
                if (_itToolsGrid.SelectedItem is DeploymentToolRow row)
                {
                    var r = ItEngineerEngine.LaunchDeploymentTool(row.FullPath, _settings.IsArabic);
                    Log(r.Message);
                    if (!r.Success) MessageBox.Show(r.Message, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            _itToolsGrid.Columns.Add(new DataGridTextColumn { Header = L("Step", "الخطوة"), Binding = new System.Windows.Data.Binding("StepLabel"), Width = 68 });
            _itToolsGrid.Columns.Add(new DataGridTextColumn { Header = L("Task", "المهمة"), Binding = new System.Windows.Data.Binding("Title"), Width = 285 });
            _itToolsGrid.Columns.Add(new DataGridTextColumn { Header = L("File", "اسم الملف"), Binding = new System.Windows.Data.Binding("FileName"), Width = 230 });
            _itToolsGrid.Columns.Add(new DataGridTextColumn { Header = L("Status", "الحالة"), Binding = new System.Windows.Data.Binding("StatusText"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            toolsStack.Children.Add(_itToolsGrid);

            toolsCard.Child = toolsStack;
            sp.Children.Add(toolsCard);

            // 3. Post-Format Quick Pack & Manual Tools
            sp.Children.Add(MakeSectionHeader(L("✨ Post-Format Quick Setup & Manual Tools", "✨ حزمة ما بعد الفورمات والأدوات اليدوية")));
            var postCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 10) };
            var postStack = new StackPanel();
            var postWp = new WrapPanel();

            postWp.Children.Add(MakeBtn(
                L("✨ Post-Format Quick Pack", "✨ حزمة ما بعد الفورمات (ضغطة واحدة)"),
                L("Shows Desktop icons (This PC/Network/Control Panel), shows file extensions & enables RDP", "يُظهر أيقونات سطح المكتب وامتدادات الملفات ويفعّل RDP واكتشاف الشبكة"),
                "confirm", async () =>
                {
                    if (!Confirm(L("Apply Post-Format Quick Pack (Desktop Icons + File Extensions + RDP)?", "تطبيق حزمة ما بعد الفورمات (أيقونات سطح المكتب + الامتدادات + RDP)؟"))) return;
                    bool ar = _settings.IsArabic;
                    string msg = await Task.Run(() => ItEngineerEngine.ApplyPostFormatQuickPack(ar));
                    Log(L("Post-Format Quick Pack applied.", "تم تطبيق حزمة ما بعد الفورمات."));
                    MessageBox.Show(msg, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
                }, true, 265));

            postWp.Children.Add(MakeBtn(
                L("💻 Rename / Domain (sysdm.cpl)", "💻 الاسم والدومين (sysdm.cpl)"),
                L("Opens classic System Properties (Computer Name & Domain)", "يفتح نافذة تغيير اسم الجهاز والدومين"),
                "safe", () => SystemEngine.RunTool("sysdm.cpl"), false, 225));

            postWp.Children.Add(MakeBtn(
                L("💿 Disk Management (C: & D:)", "💿 تقسيم الهارد (إدارة الأقراص)"),
                L("Opens diskmgmt.msc to shrink C: and create D:", "يفتح إدارة الأقراص لتقسيم C و D"),
                "safe", () => SystemEngine.RunTool("diskmgmt.msc"), false, 220));

            postStack.Children.Add(postWp);

            var renRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            var renBox = new TextBox { Style = (Style)FindResource("McTextBox"), Width = 260, Margin = new Thickness(0, 0, 10, 0), Text = Environment.MachineName };
            renRow.Children.Add(renBox);
            renRow.Children.Add(MakeBtn(L("✏ Rename PC Manually", "✏ تغيير اسم الجهاز يدوياً"), L("Validates Windows NetBIOS rules (1-15 alphanumeric/hyphen) and runs Rename-Computer", "يتحقق من صحة الاسم حسب قواعد ويندوز (1-15 حرفاً إنجليزياً/أرقام/شرطة) ثم يغيّر الاسم"), "danger", () =>
            {
                string nn = renBox.Text.Trim();
                if (nn.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(L("Enter a different computer name first.", "أدخل اسماً جديداً مختلفاً عن الاسم الحالي."), "MouAla Care");
                    return;
                }
                if (!ItEngineerEngine.IsValidComputerName(nn))
                {
                    MessageBox.Show(L(
                        "Invalid Windows computer name!\nRules: 1–15 characters, ASCII letters/digits/hyphens only, cannot start/end with '-', and cannot be all digits.",
                        "اسم الجهاز غير صالح لقواعد ويندوز!\nالشروط: من 1 إلى 15 حرفاً (أحرف إنجليزية وأرقام وشرطة - فقط)، لا يبدأ أو ينتهي بشرطة، ولا يتكون من أرقام فقط."),
                        "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (Confirm(L($"Rename this PC to '{nn}'? (Restart required after rename)", $"تغيير اسم الجهاز إلى '{nn}'؟ (سيتطلب إعادة تشغيل)")))
                {
                    SystemEngine.RunPowerShell($"Rename-Computer -NewName '{nn}' -Force; Write-Host 'Renamed successfully! Restart PC to apply.' -ForegroundColor Green", "Rename PC");
                }
            }, false, 215));
            postStack.Children.Add(renRow);

            postCard.Child = postStack;
            sp.Children.Add(postCard);
            return sp;
        }

        private async Task RefreshItCertsGridAsync()
        {
            bool ar = _settings.IsArabic;
            var rows = await Task.Run(() => ItEngineerEngine.ScanCertificatesFolder(ar));
            if (_itCertsGrid != null) _itCertsGrid.ItemsSource = rows;
            if (_itCertsSummary != null)
            {
                _itCertsSummary.Foreground = (Brush)FindResource(rows.Count > 0 ? "GoodBrush" : "WarnBrush");
                _itCertsSummary.Text = rows.Count > 0
                    ? L($"Found {rows.Count} certificate(s) in Certificates folder ({rows.Count(c => c.IsInstalled)} installed).",
                        $"تم العثور على {rows.Count} شهادة في مجلد Certificates ({rows.Count(c => c.IsInstalled)} مثبّتة حالياً).")
                    : L($"Put your 4 internet certificates (.cer / .crt) into: {ItEngineerEngine.GetCertificatesDirectory()}",
                        $"ضع شهادات الإنترنت الـ 4 (.cer / .crt) داخل مجلد: {ItEngineerEngine.GetCertificatesDirectory()}");
            }
        }
        #endregion

        #region SECTION 3: PRINTERS SHARING & SCANNER HUB (ASYNC)
        private UIElement BuildPrintersPage()
        {
            var sp = new StackPanel();

            sp.Children.Add(MakeSectionHeader(L("📁 Network Scan Folder & Scanner Tools", "📁 إعداد مجلد السكانر ومشاركته وأدوات المسح الضوئي")));
            var scanCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var scanStack = new StackPanel();
            scanStack.Children.Add(new TextBlock
            {
                Text = L("Tip: C:\\Scan is recommended over Desktop\\Scan for cleaner network isolation when granting Everyone Full Access.",
                         "ملاحظة أمنية: يُفضّل مسار C:\\Scan كخيار أكثر أماناً وعزلاً على الشبكة من مجلد سطح المكتب عند منح صلاحية Everyone Full Access."),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var scanWp = new WrapPanel();
            scanWp.Children.Add(MakeBtn(
                L("📁 Create & Share C:\\Scan (Recommended)", "📁 إنشاء ومشاركة C:\\Scan (الأكثر أماناً)"),
                L("Creates C:\\Scan, grants Everyone Full Access & shares as \\\\PC\\Scan", "ينشئ C:\\Scan ويشاركه على الشبكة كـ \\\\PC\\Scan للسكانر"),
                "confirm", () => _ = ExecuteCreateScanFolderAsync(useNeutralCPath: true), true, 275));

            scanWp.Children.Add(MakeBtn(
                L("📁 Create & Share Desktop\\Scan", "📁 إنشاء ومشاركة Desktop\\Scan"),
                L("Creates Desktop\\Scan and shares as \\\\PC\\Scan", "ينشئ مجلد Scan على سطح المكتب ويشاركه على الشبكة"),
                "confirm", () => _ = ExecuteCreateScanFolderAsync(useNeutralCPath: false), false, 240));

            scanWp.Children.Add(MakeBtn(L("📠 Windows Fax & Scan", "📠 فتح Windows Fax & Scan"), L("Opens wfs.exe", "يفتح برنامج الفاكس والمسح الضوئي"), "safe",
                () => SystemEngine.RunTool("wfs.exe"), false, 200));

            scanWp.Children.Add(MakeBtn(L("📷 Scanner Wizard (WIA)", "📷 معالج السكانر المباشر"), L("Opens wiaacmgr.exe", "يفتح معالج المسح الضوئي"), "safe",
                () => SystemEngine.RunTool("wiaacmgr.exe"), false, 195));

            scanStack.Children.Add(scanWp);
            scanCard.Child = scanStack;
            sp.Children.Add(scanCard);

            sp.Children.Add(MakeSectionHeader(L("🖨 Network Printer Sharing & Windows 10/11 Error Fixes", "🖨 مشاركة الطابعات وإصلاح أخطاء الشبكة")));
            var fixCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var fixWp = new WrapPanel();

            fixWp.Children.Add(MakeBtn(
                L("🔧 Safe RPC Fix (0x11b / 0x709 / 0x40)", "🔧 إصلاح RPC الآمن (0x11b / 0x709)"),
                L("Applies RPC privacy/named-pipe fixes, enables Firewall & restarts Print Spooler without disabling PointAndPrint security", "يصلح أخطاء 0x11b / 0x709 / 0x40 ويعيد تشغيل Spooler مع إبقاء حماية PointAndPrint مفعّلة"),
                "confirm", async () =>
                {
                    if (!Confirm(L("Apply safe Windows 10/11 RPC printer sharing fixes and restart Print Spooler?", "تطبيق إصلاحات RPC الآمنة لمشاركة الطابعات وإعادة تشغيل Spooler؟"))) return;
                    bool ar = _settings.IsArabic;
                    string msg = await Task.Run(() => ItEngineerEngine.FixPrinterSharingRpcSafe(ar));
                    Log(msg);
                    MessageBox.Show(msg, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
                }, true, 285));

            fixWp.Children.Add(MakeBtn(
                L("⚠ Legacy PointAndPrint (Optional)", "⚠ تخفيف PointAndPrint (اختياري)"),
                L("Sets RestrictDriverInstallationToAdministrators = 0 (PrintNightmare trade-off; use only if non-admin PCs fail to pull driver)", "يسمح لغير المسؤولين بتثبيت تعريف الطابعة (انتبه: يقلل حماية PrintNightmare — استخدمه فقط عند الضرورة)"),
                "danger", async () =>
                {
                    if (!Confirm(L(
                        "SECURITY WARNING (PrintNightmare):\nSetting RestrictDriverInstallationToAdministrators = 0 allows non-administrators to install printer drivers.\n\nOnly apply this if clients cannot download shared printer drivers after the Safe RPC Fix. Continue?",
                        "تحذير أمني (PrintNightmare):\nتعطيل قيد RestrictDriverInstallationToAdministrators يسمح لغير المسؤولين بتثبيت تعريفات الطابعات.\n\nاستخدم هذا الخيار فقط إذا استمر فشل سحب التعريف بعد الإصلاح الآمن. هل تريد المتابعة؟"))) return;
                    bool ar = _settings.IsArabic;
                    string msg = await Task.Run(() => ItEngineerEngine.RelaxPointAndPrintPolicy(ar));
                    Log(msg);
                    MessageBox.Show(msg, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                }, false, 255));

            fixWp.Children.Add(MakeBtn(
                L("🧹 Clear Stuck Print Queue", "🧹 مسح طابور الطباعة العالق"),
                L("Stops Spooler, clears stuck jobs in System32\\spool\\PRINTERS and restarts Spooler", "يوقف الخدمة ويمسح الأوامر العالقة ويعيد تشغيل الطباعة"),
                "confirm", async () =>
                {
                    bool ar = _settings.IsArabic;
                    string msg = await Task.Run(() => ItEngineerEngine.ClearPrintSpoolerQueue(ar));
                    Log(msg);
                    MessageBox.Show(msg, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
                }, false, 225));

            fixWp.Children.Add(MakeBtn(L("🖨 Devices & Printers", "🖨 الأجهزة والطابعات الكلاسيكية"), L("Opens classic Devices and Printers", "يفتح الأجهزة والطابعات الكلاسيكية"), "safe",
                () => SystemEngine.RunTool("explorer.exe", "shell:::{A8A91A66-3A7D-4424-8D24-04E180695C7A}"), false, 215));

            fixWp.Children.Add(MakeBtn(L("⚙ Print Management", "⚙ إدارة الطابعات (printmanagement)"), L("Opens printmanagement.msc", "يفتح وحدة إدارة الطابعات"), "safe",
                () => SystemEngine.RunTool("printmanagement.msc"), false, 215));

            fixWp.Children.Add(MakeBtn(L("⚙ Printers Settings", "⚙ إعدادات الطابعات"), L("Opens Windows Printers & Scanners settings", "يفتح إعدادات الطابعات في ويندوز"), "safe",
                () => SystemEngine.RunTool("ms-settings:printers"), false, 185));

            fixCard.Child = fixWp;
            sp.Children.Add(fixCard);

            var prnHdr = MakeSectionHeader(L("📋 Installed Printers (Loading...)", "📋 الطابعات المثبّتة على الجهاز (جارٍ التحميل...)"));
            sp.Children.Add(prnHdr);

            _itPrintersGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 230 };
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
            prnBar.Children.Add(MakeBtn(L("📤 Share Selected Printer", "📤 مشاركة الطابعة المحددة"), L("Shares selected printer on the network", "يفعّل مشاركة الطابعة المحددة على الشبكة"), "confirm", async () =>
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
                    MessageBox.Show(res.Message, "MouAla Care");
                }
                else MessageBox.Show(L("Select a printer from the table first.", "اختر طابعة من الجدول أولاً."), "MouAla Care");
            }, true, 215));

            prnBar.Children.Add(MakeBtn(L("🚫 Unshare Printer", "🚫 إلغاء المشاركة"), L("Disables sharing for selected printer", "يوقف مشاركة الطابعة المحددة"), "confirm", async () =>
            {
                if (_itPrintersGrid?.SelectedItem is PrinterInfoRow p)
                {
                    bool ar = _settings.IsArabic;
                    var res = await Task.Run(() => ItEngineerEngine.SetPrinterSharing(p.Name, p.ShareName, false, ar));
                    Log(res.Message);
                    await ReloadPrintersAsync();
                }
            }, false, 165));

            prnBar.Children.Add(MakeBtn(L("⭐ Set Default", "⭐ تعيين كافتراضية"), L("Sets selected printer as default", "يجعل الطابعة المحددة افتراضية"), "safe", async () =>
            {
                if (_itPrintersGrid?.SelectedItem is PrinterInfoRow p)
                {
                    bool ar = _settings.IsArabic;
                    var res = await Task.Run(() => ItEngineerEngine.SetDefaultPrinter(p.Name, ar));
                    Log(res.Message);
                    await ReloadPrintersAsync();
                }
            }, false, 160));

            prnBar.Children.Add(MakeBtn(L("🖨 Test Page", "🖨 صفحة اختبار"), L("Sends a test page to selected printer", "يطبع صفحة اختبار على الطابعة المحددة"), "safe", () =>
            {
                if (_itPrintersGrid?.SelectedItem is PrinterInfoRow p)
                {
                    _ = Task.Run(() => ItEngineerEngine.PrintTestPage(p.Name));
                    Log("Sent test page to: " + p.Name);
                }
            }, false, 145));

            prnBar.Children.Add(MakeBtn(L("↻ Refresh", "↻ تحديث"), L("Reloads printer list", "تحديث قائمة الطابعات"), "safe",
                () => _ = ReloadPrintersAsync(), false, 120));

            sp.Children.Add(prnBar);
            _ = ReloadPrintersAsync();
            return sp;
        }

        private async Task ExecuteCreateScanFolderAsync(bool useNeutralCPath)
        {
            string target = useNeutralCPath ? @"C:\Scan" : @"Desktop\Scan";
            if (!Confirm(L($"Create '{target}' and share it on the network as \\\\{Environment.MachineName}\\Scan (Everyone: Full Control)?",
                           $"إنشاء المجلد '{target}' ومشاركته على الشبكة كـ \\\\{Environment.MachineName}\\Scan بصلاحية Everyone Full Control؟")))
                return;

            bool ar = _settings.IsArabic;
            var res = await Task.Run(() => ItEngineerEngine.SetupAndShareScanFolder(useNeutralCPath, ar));
            if (res.Success && !string.IsNullOrEmpty(res.ShareUncPath))
            {
                try { Clipboard.SetText(res.ShareUncPath); } catch { }
            }
            Log(res.Success ? $"Scan folder shared: {res.ShareUncPath}" : $"Scan folder error: {res.Message}");
            MessageBox.Show(res.Message, "MouAla Care", MessageBoxButton.OK, res.Success ? MessageBoxImage.Information : MessageBoxImage.Error);
        }
        #endregion
    }
}

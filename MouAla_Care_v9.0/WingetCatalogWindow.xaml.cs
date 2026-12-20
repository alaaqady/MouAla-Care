using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using MouAlaCare.Services;

namespace MouAlaCare
{
    public partial class WingetCatalogWindow : Window
    {
        public class CatalogApp : INotifyPropertyChanged
        {
            private bool _isSelected;
            public bool IsSelected
            {
                get => _isSelected;
                set { if (_isSelected != value) { _isSelected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); } }
            }
            public string CatKey { get; set; }
            public string Category { get; set; }
            public string Name { get; set; }
            public string Id { get; set; }
            public string Description { get; set; }
            public bool IsStarter { get; set; }
            public bool IsTop15 { get; set; }

            public event PropertyChangedEventHandler PropertyChanged;
        }

        private readonly bool _ar;
        private readonly List<CatalogApp> _allApps = new List<CatalogApp>();
        private string _activeCat = "all";
        private bool _syncingSelectAll;

        public WingetCatalogWindow(bool isArabic)
        {
            _ar = isArabic;
            InitializeComponent();
            SourceInitialized += (_, __) => { ApplyFluentWindowFrame(); FitCatalogToWorkArea(); };
            FlowDirection = _ar ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

            SeedCatalog();

            Title = _ar ? $" كتالوج برامج Winget الشامل ({_allApps.Count} برنامج)" : $" Winget Curated App Catalog ({_allApps.Count} Apps)";
            TitleTxt.Text = _ar ? $" كتالوج البرامج المصنّف في تبويبات — {_allApps.Count} برنامج" : $" Winget Categorized App Catalog — {_allApps.Count} Apps";
            SubTxt.Text = _ar
                ? "كل مجموعة برامج في تبويب مستقل مع أفضل البرامج المجانية للصيانة والشبكات والإنتاجية — حدّد ما تحتاجه وثبّته بضغطة واحدة."
                : "Dedicated tab per app group with curated free IT, maintenance, network & productivity apps — check what you need and install in 1 click.";
            FilterBox.ToolTip = _ar ? "ابحث بالاسم أو الـ ID أو التخصص..." : "Filter by name, ID, or description...";

            ColName.Header = _ar ? "اسم البرنامج" : "App Name";
            ColCat.Header = _ar ? "التصنيف" : "Category";
            ColDesc.Header = _ar ? "تخصص البرنامج وفائدته" : "What it does";

            Top15Btn.Content = _ar ? "⭐ أهم 15 برنامج IT" : "⭐ Top 15 IT Picks";
            StarterBtn.Content = _ar ? " حزمة ما بعد الفورمات" : " Post-Format Essentials";
            ClearBtn.Content = _ar ? " إلغاء التحديد" : " Clear All";
            SaveJsonBtn.Content = _ar ? " حفظ كملف JSON" : " Export JSON";

            AutoInstallWingetBtn.Content = _ar ? "⬇ تثبيت Winget تلقائياً" : "⬇ Auto-Install Winget";
            OpenStoreWingetBtn.Content = _ar ? " متجر مايكروسوفت" : " Microsoft Store";
            DirectDownloadWingetBtn.Content = _ar ? " تنزيل مباشر" : " Direct Download";
            RefreshWingetStatusBanner();
            SelectAllAppsChk.ToolTip = _ar ? "تحديد أو إلغاء تحديد جميع البرامج الظاهرة" : "Select / Deselect all visible apps";
            DataGridSortHelper.Attach(AppsGrid);
            BuildCategoryTabs();
            ApplyFilter();
            UpdateSelectionCounter();
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private void ApplyFluentWindowFrame()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                bool isDark = true;
                if (TryFindResource("BgBrush") is SolidColorBrush bg)
                    isDark = (bg.Color.R + bg.Color.G + bg.Color.B) < 384;
                int darkVal = isDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, 20, ref darkVal, sizeof(int));
                int roundVal = 2;
                DwmSetWindowAttribute(hwnd, 33, ref roundVal, sizeof(int));
            }
            catch { }
        }

        private void FitCatalogToWorkArea()
        {
            try
            {
                Rect work = SystemParameters.WorkArea;
                var fitted = SystemEngine.ComputeFittedWindowBounds(
                    work.Left, work.Top, work.Width, work.Height,
                    desiredWidth: 1060, desiredHeight: 680,
                    desiredMinWidth: 780, desiredMinHeight: 480,
                    margin: 16);
                MinWidth = fitted.MinWidth;
                MinHeight = fitted.MinHeight;
                Width = fitted.Width;
                Height = fitted.Height;
                Left = fitted.Left;
                Top = fitted.Top;
            }
            catch { }
        }

        private string L(string en, string ar) => _ar ? ar : en;

        private void Add(string catKey, string catEn, string catAr, string name, string id, string descEn, string descAr, bool starter = false, bool top15 = false)
        {
            var item = new CatalogApp
            {
                CatKey = catKey,
                Category = _ar ? catAr : catEn,
                Name = name,
                Id = id,
                Description = _ar ? descAr : descEn,
                IsStarter = starter,
                IsTop15 = top15
            };
            item.PropertyChanged += (s, e) => UpdateSelectionCounter();
            _allApps.Add(item);
        }

        private void SeedCatalog()
        {
            // 1. Maintenance & Hardware Diagnostics (الصيانة وفحص الكمبيوتر)
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "7-Zip", "7zip.7zip", "Fast open-source archive extractor (.zip/.rar/.7z)", "أفضل وأخف برنامج ضغط وفك ضغط الملفات مجاناً", starter: true, top15: true);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Microsoft PowerToys", "Microsoft.PowerToys", "Advanced Windows power tools (FancyZones, OCR, Color Picker)", "أدوات مايكروسوفت المتقدمة لويندوز (تقسيم الشاشة ونسخ النص من الصور)", starter: false, top15: true);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Sysinternals Autoruns", "Microsoft.Sysinternals.Autoruns", "Complete startup, services & scheduled tasks controller", "التحكم الكامل في برامج بدء التشغيل والخدمات المخفية", starter: false, top15: true);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Sysinternals Process Explorer", "Microsoft.Sysinternals.ProcessExplorer", "Advanced Task Manager showing DLLs, handles & VirusTotal", "تحليل العمليات والخدمات المتقدم من مايكروسوفت", starter: false, top15: true);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Sysinternals Process Monitor", "Microsoft.Sysinternals.ProcessMonitor", "Real-time file system, registry & process activity monitor", "مراقبة نشاط النظام والملفات والريجستري لحظياً", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Sysinternals TCPView", "Microsoft.Sysinternals.TCPView", "Live TCP/UDP network endpoints & process monitor", "مراقبة اتصالات الشبكة والبورتات المفتوحة لحظياً", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Sysinternals RAMMap", "Microsoft.Sysinternals.RAMMap", "Detailed physical memory usage analyzer", "تحليل استخدام الرامات بالتفصيل من مايكروسوفت", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "CrystalDiskInfo", "CrystalDewWorld.CrystalDiskInfo", "Detailed SSD/HDD SMART health & temperature monitor", "فحص صحة وعمر وحرارة الأقراص (SSD/HDD)", starter: false, top15: true);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "CrystalDiskMark", "CrystalDewWorld.CrystalDiskMark", "SSD/NVMe/HDD read & write speed benchmark", "قياس سرعة القراءة والكتابة لأقراص SSD و HDD", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "HWiNFO", "REALiX.HWiNFO", "Comprehensive hardware diagnostics & live sensor monitor", "مراقبة حرارة ومكونات وحساسات الجهاز بالكامل", starter: false, top15: true);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "CPU-Z", "CPUID.CPU-Z", "Displays CPU, RAM, motherboard & BIOS specs", "معلومات المعالج والرامات واللوحة الأم بدقة", starter: false, top15: true);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "GPU-Z", "TechPowerUp.GPU-Z", "Detailed graphics card specs, sensors & BIOS info", "معلومات وحساسات كارت الشاشة بالتفصيل", starter: false, top15: true);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "LibreHardwareMonitor", "LibreHardwareMonitor.LibreHardwareMonitor", "Open-source live hardware temperature, voltage & fan monitor", "مراقبة حساسات وحرارة الجهاز مفتوح المصدر", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "BleachBit", "BleachBit.BleachBit", "Open-source system & privacy junk cleaner", "تنظيف الملفات غير الضرورية ومخلفات الخصوصية مجاناً", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "WinDirStat", "WinDirStat.WinDirStat", "Open-source disk usage statistics & treemap viewer", "تحليل استهلاك مساحة التخزين بصرياً", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "WizTree", "AntibodySoftware.WizTree", "Ultra-fast disk space analyzer reading NTFS MFT", "أسرع أداة لتحليل مساحة القرص وإيجاد الملفات الضخمة", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "TreeSize Free", "JAMSoftware.TreeSize.Free", "Visualizes folder sizes to find what fills your disk", "يعرض أحجام المجلدات لمعرفة ما يستهلك مساحة الهارد", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Bulk Crap Uninstaller", "Klocman.BulkCrapUninstaller", "Open-source batch uninstaller with leftover cleanup", "حذف عدة برامج دفعة واحدة مع تنظيف بقاياها", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Revo Uninstaller", "RevoUninstaller.RevoUninstaller", "Deeply removes stubborn apps & leftover registry keys", "حذف البرامج المستعصية من جذورها مع مخلفاتها", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "HWMonitor", "CPUID.HWMonitor", "Simple voltage, fan speed & temperature monitor", "مراقبة درجات الحرارة والفولت وسرعة المراوح", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Core Temp", "ALCPU.CoreTemp", "Lightweight per-core CPU temperature monitor", "برنامج خفيف جداً لمراقبة حرارة كل نواة في المعالج", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "FanControl", "Rem0o.FanControl", "Custom fan curve controller for quiet cooling", "التحكم المخصص في سرعة مراوح الجهاز والتبريد", starter: false, top15: false);

            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Process Lasso", "BitSum.ProcessLasso", "CPU priority optimization & process automation", "تحسين أولويات المعالج ومنع تجمّد النظام", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "GSmartControl", "AlexanderShaduri.GSmartControl", "Advanced graphical SMART disk health inspector", "فحص متقدم لبيانات SMART وصحة الأقراص", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "ConfigureDefender", "AndyFul.ConfigureDefender", "Hardens Microsoft Defender security settings", "ضبط وتشديد إعدادات حماية Microsoft Defender", starter: false, top15: false);
            Add("maint", "Maintenance & Hardware", "الصيانة والفحص", "Zadig", "akeo.ie.Zadig", "Generic USB driver installer (WinUSB / libusb)", "تثبيت تعريفات USB العامة للأجهزة الخاصة", starter: false, top15: false);

            // 2. Network, Security & IT Support (الشبكات والأمن والدعم الفني)
            Add("itnet", "Network & Security", "الشبكات والأمن", "Wireshark", "WiresharkFoundation.Wireshark", "Network packet analyzer & protocol troubleshooter", "تحليل حزم الشبكة واكتشاف أعطال الاتصال المتقدمة", starter: false, top15: true);
            Add("itnet", "Network & Security", "الشبكات والأمن", "Nmap", "Insecure.Nmap", "Network discovery & port security scanner", "فحص الشبكات والمنافذ والأجهزة المتصلة", starter: false, top15: true);
            Add("itnet", "Network & Security", "الشبكات والأمن", "PuTTY", "PuTTY.PuTTY", "SSH, Telnet & Serial console client for switches/servers", "أداة الاتصال بالسيرفرات والسويتشات عبر SSH و Telnet", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "WinSCP", "WinSCP.WinSCP", "Free SFTP/FTP file transfer client for servers", "نقل الملفات من وإلى السيرفرات عبر SFTP/FTP", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "ZeroTier", "ZeroTier.ZeroTierOne", "Virtual LAN & global P2P encrypted network", "إنشاء شبكة افتراضية آمنة لربط الأجهزة عن بُعد", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "simplewall", "Henry++.simplewall", "Lightweight Windows Filtering Platform firewall manager", "التحكم الدقيق في اتصالات التطبيقات بالإنترنت", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "VeraCrypt", "IDRIX.VeraCrypt", "Open-source disk & encrypted container tool", "تشفير الأقراص والملفات الحساسة بأعلى حماية", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "RustDesk", "RustDesk.RustDesk", "Open-source free remote desktop alternative", "بديل مجاني ومفتوح المصدر للتحكم عن بُعد", starter: false, top15: true);
            Add("itnet", "Network & Security", "الشبكات والأمن", "Advanced IP Scanner", "Famatech.AdvancedIPScanner", "Scans local LAN for IPs, MACs & shared folders", "فاحص الشبكة المحلية لاكتشاف الأجهزة والـ IP والـ MAC", starter: true, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "Angry IP Scanner", "angryziber.AngryIPScanner", "Fast open-source IP & port scanner", "فاحص سريع لعناوين IP والبورتات المفتوحة في الشبكة", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "mRemoteNG", "mRemoteNG.mRemoteNG", "Multi-protocol remote connections manager (RDP/SSH/VNC)", "مدير جلسات متعدد لإدارة السيرفرات (RDP و SSH و VNC)", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "FileZilla Client", "TimKosse.FileZilla.Client", "Popular open-source FTP/FTPS/SFTP client", "أشهر برنامج مجاني لنقل الملفات عبر FTP/SFTP", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "Bitwarden", "Bitwarden.Bitwarden", "Open-source cross-platform password manager", "مدير كلمات مرور مفتوح المصدر ومشفر", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "KeePass", "DominikReichl.KeePass", "Classic open-source local password manager", "إدارة كلمات المرور محلياً بتشفير قوي (KeePass)", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "KeePassXC", "KeePassXCTeam.KeePassXC", "Modern offline encrypted password vault", "خزنة كلمات مرور محلية حديثة بدون إنترنت", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "AnyDesk", "AnyDeskSoftwareGmbH.AnyDesk", "Fast remote desktop tool (free for personal use)", "التحكم عن بُعد السريع (مجاني للاستخدام الشخصي)", starter: true, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "TeamViewer", "TeamViewer.TeamViewer", "Remote support & screen sharing (free for personal use)", "الدعم الفني عن بُعد (مجاني للاستخدام الشخصي)", starter: false, top15: false);

            Add("itnet", "Network & Security", "الشبكات والأمن", "NETworkManager", "BornToBeRoot.NETworkManager", "All-in-one IT network, RDP, SSH & WiFi manager", "أداة شاملة لإدارة الشبكات وRDP وSSH وWiFi", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "Windows Firewall Control", "BiniSoft.WindowsFirewallControl", "Lightweight front-end for Windows Filtering Platform", "تحكم متقدم وسهل في جدار حماية ويندوز", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "Bitvise SSH Client", "Bitvise.SSH.Client", "Full-featured SSH, SFTP & port forwarding client", "عميل SSH وSFTP متكامل للسيرفرات", starter: false, top15: false);
            Add("itnet", "Network & Security", "الشبكات والأمن", "iPerf3", "ar51an.iPerf3", "Standard CLI tool for network bandwidth testing", "أداة قياس سرعة وأداء الشبكة المحلية", starter: false, top15: false);

            // 3. Files & Backup (إدارة الملفات والنسخ الاحتياطي)
            Add("files", "Files & Backup", "الملفات والنسخ", "Everything Search", "voidtools.Everything", "Instant filename search across entire PC", "بحث فائق السرعة عن أي ملف في الجهاز خلال أجزاء من الثانية", starter: true, top15: true);
            Add("files", "Files & Backup", "الملفات والنسخ", "FreeFileSync", "FreeFileSync.FreeFileSync", "Open-source folder comparison & file synchronization", "مزامنة الملفات والمجلدات والنسخ الاحتياطي مجاناً", starter: false, top15: false);
            Add("files", "Files & Backup", "الملفات والنسخ", "SyncBackFree", "2BrightSparks.SyncBackFree", "Free scheduled backup & folder sync utility", "أداة مجانية موثوقة للنسخ الاحتياطي والمزامنة", starter: false, top15: false);
            Add("files", "Files & Backup", "الملفات والنسخ", "Ventoy", "Ventoy.Ventoy", "Multi-boot USB creator (just copy ISO files)", "فلاشات إقلاع متعددة الأنظمة بنسخ ملفات ISO مباشرة", starter: false, top15: true);
            Add("files", "Files & Backup", "الملفات والنسخ", "Rufus", "Rufus.Rufus", "Create bootable Windows/Linux USB flash drives", "إنشاء فلاشات إقلاع ويندوز ولينكس بسهولة", starter: false, top15: true);
            Add("files", "Files & Backup", "الملفات والنسخ", "WinMerge", "WinMerge.WinMerge", "Visual file & folder diff / merge tool", "مقارنة الفروقات بين الملفات والمجلدات بدقة", starter: false, top15: false);
            Add("files", "Files & Backup", "الملفات والنسخ", "Syncthing", "Syncthing.Syncthing", "Continuous decentralized P2P file synchronization", "مزامنة الملفات بين الأجهزة مباشرة بدون سحابة", starter: false, top15: false);
            Add("files", "Files & Backup", "الملفات والنسخ", "LocalSend", "LocalSend.LocalSend", "AirDrop-like offline file sharing over local Wi-Fi/LAN", "نقل الملفات بين الأجهزة بدون إنترنت على نفس الشبكة", starter: false, top15: false);
            Add("files", "Files & Backup", "الملفات والنسخ", "PeaZip", "Giorgiotani.Peazip", "Open-source archive manager supporting 200+ formats", "أداة مفتوحة المصدر لفك أكثر من 200 صيغة مضغوطة", starter: false, top15: false);
            Add("files", "Files & Backup", "الملفات والنسخ", "TeraCopy", "CodeSector.TeraCopy", "Fast, resumable file copy with checksum verify", "نسخ الملفات الضخمة بسرعة مع الإيقاف المؤقت والتحقق", starter: false, top15: false);

            Add("files", "Files & Backup", "الملفات والنسخ", "WizFile", "AntibodySoftware.WizFile", "Instant MFT-based file finder across all NTFS drives", "بحث لحظي عن الملفات في كل الأقراص", starter: false, top15: false);
            Add("files", "Files & Backup", "الملفات والنسخ", "File Converter", "AdrienAllard.FileConverter", "Right-click context menu converter for media & docs", "تحويل صيغ الصور والفيديو والملفات بالكليك يمين", starter: false, top15: false);
            Add("files", "Files & Backup", "الملفات والنسخ", "Bandizip", "Bandisoft.Bandizip", "Fast, lightweight archive manager (ZIP/RAR/7Z)", "برنامج سريع وخفيف لفك وضغط الملفات", starter: false, top15: false);
            Add("files", "Files & Backup", "الملفات والنسخ", "Double Commander", "alexx2000.DoubleCommander", "Open-source dual-pane file manager", "مدير ملفات مفتوح المصدر بواجهتين متجاورتين", starter: false, top15: false);
            Add("files", "Files & Backup", "الملفات والنسخ", "AOMEI Backupper Standard", "AOMEI.Backupper.Standard", "Free system, disk & partition backup utility", "نسخ احتياطي مجاني للنظام والأقراص والملفات", starter: false, top15: false);

            // 4. Office & Productivity (البرامج المكتبية والإنتاجية)
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "LibreOffice", "TheDocumentFoundation.LibreOffice", "Free full Office suite (Writer, Calc, Impress)", "بديل مجاني كامل لـ Microsoft Office", starter: false, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "ONLYOFFICE Desktop", "ONLYOFFICE.DesktopEditors", "Modern free Office suite with high DOCX/XLSX compatibility", "بديل أوفيس حديث عالي التوافق مع ملفات مايكروسوفت", starter: false, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "SumatraPDF", "SumatraPDF.SumatraPDF", "Ultra-fast minimal PDF, ePub & comic reader", "قارئ PDF سريع وخفيف جداً على ويندوز", starter: false, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "PDF24 Creator", "geeksoftwareGmbH.PDF24Creator", "Create, merge, split, compress & convert PDF offline", "إنشاء وتعديل ودمج وضغط وتحويل ملفات PDF مجاناً", starter: true, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "PDFgear", "PDFgear.PDFgear", "Free full-featured PDF editor & converter", "محرر ومحوّل PDF مجاني ومتكامل", starter: false, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "Adobe Acrobat Reader", "Adobe.Acrobat.Reader.64-bit", "Official PDF viewer & signer (64-bit)", "قارئ ملفات PDF الرسمي من أدوبي", starter: true, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "ShareX", "ShareX.ShareX", "Open-source screenshot, screen recorder & annotation tool", "تصوير الشاشة فيديو وصور مع أدوات تعديل متقدمة", starter: false, top15: true);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "Greenshot", "Greenshot.Greenshot", "Lightweight screenshot & quick annotation tool", "أداة خفيفة لتصوير الشاشة والكتابة عليها للتقارير", starter: false, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "Notepad++", "Notepad++.Notepad++", "Fast open-source text & code editor", "محرر نصوص وأكواد سريع وخفيف جداً", starter: true, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "Obsidian", "Obsidian.Obsidian", "Local Markdown knowledge base & note taking", "تنظيم الملاحظات والمعرفة بملفات Markdown", starter: false, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "Zotero", "DigitalScholar.Zotero", "Free open-source research & reference manager", "إدارة المراجع والأبحاث العلمية مجاناً", starter: false, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "Notion", "Notion.Notion", "All-in-one workspace for notes, docs & tasks", "مساحة عمل شاملة للملاحظات والمهام والمشاريع", starter: false, top15: false);

            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "AutoHotkey", "AutoHotkey.AutoHotkey", "Powerful Windows automation & hotkey scripting", "أتمتة المهام والاختصارات في ويندوز", starter: false, top15: false);
            Add("office", "Office & Productivity", "المكتبية والإنتاجية", "Fluent Search", "BlastApps.FluentSearch", "Fast launcher for apps, files, tabs & processes", "بحث سريع للتطبيقات والملفات والنوافذ", starter: false, top15: false);

            // 5. Media & Design (الوسائط والتصميم)
            Add("media", "Media & Design", "الوسائط والتصميم", "VLC Media Player", "VideoLAN.VLC", "Plays almost any video/audio format without codecs", "مشغل الفيديو والصوت الشامل لكل الصيغ", starter: true, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "OBS Studio", "OBSProject.OBSStudio", "Free open-source screen recording & live streaming", "تسجيل الشاشة والبث المباشر مجاناً", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "Audacity", "Audacity.Audacity", "Free multi-track audio recorder & editor", "تحرير وتسجيل وتنقية الصوتيات مجاناً", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "GIMP", "GIMP.GIMP", "Free open-source Photoshop alternative", "تحرير الصور الاحترافي المجاني (بديل فوتوشوب)", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "Inkscape", "Inkscape.Inkscape", "Free vector graphics & SVG editor", "التصميم المتجهي والشعارات (بديل إليستريتور)", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "Krita", "KDE.Krita", "Free open-source digital painting & illustration studio", "الرسم الرقمي والتلوين الاحترافي مجاناً", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "Blender", "BlenderFoundation.Blender", "Free open-source 3D modeling, animation & rendering", "التصميم والنمذجة ثلاثية الأبعاد (3D)", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "HandBrake", "HandBrake.HandBrake", "Open-source video transcoder & compressor", "تحويل وضغط الفيديوهات بجودة عالية", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "Kdenlive", "KDE.Kdenlive", "Free open-source multi-track video editor", "مونتاج الفيديو الاحترافي المجاني", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "ImageGlass", "DuongDieuPhap.ImageGlass", "Modern, lightweight open-source image viewer", "عارض صور حديث وسريع وخفيف", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "IrfanView", "IrfanSkiljan.IrfanView", "Ultra-fast image viewer & batch converter", "عارض صور فائق السرعة مع تحويل الصيغ", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "Paint.NET", "dotPDN.PaintDotNet", "Fast, intuitive image editor for Windows", "محرر صور خفيف وقوي بديل للرسام", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "MPC-HC", "clsid2.mpc-hc", "Lightweight classic video player with low CPU usage", "مشغل فيديو كلاسيكي خفيف جداً", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "K-Lite Codec Pack", "CodecGuide.KLiteCodecPack.Standard", "Essential video/audio codecs + MPC-HC player", "حزمة الكوديكس الكاملة لتشغيل كل صيغ الفيديو", starter: false, top15: false);
            Add("media", "Media & Design", "الوسائط والتصميم", "Free Download Manager", "SoftDeluxe.FreeDownloadManager", "Free download & torrent accelerator", "مدير تحميل مجاني وسريع بديل لـ IDM", starter: false, top15: false);

            // 6. Developer Tools & Runtimes (أدوات المطورين وحزم التشغيل)
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "Visual Studio Code", "Microsoft.VisualStudioCode", "Popular lightweight code & script editor", "محرر الأكواد الأشهر للتطوير والبرمجة", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "VSCodium", "VSCodium.VSCodium", "Community open-source build of VS Code without telemetry", "محرر أكواد مفتوح المصدر بديل VS Code بدون تتبع", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "Git", "Git.Git", "Version control system & Git Bash", "إدارة إصدارات المشاريع البرمجية", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "GitHub Desktop", "GitHub.GitHubDesktop", "Visual Git & GitHub desktop client", "واجهة رسومية سهلة لإدارة مشاريع GitHub", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "Python 3.12", "Python.Python.3.12", "Python programming language & pip", "لغة برمجة بايثون للأتمتة والسكربتات", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "Thonny", "AivarAnnamaa.Thonny", "Beginner-friendly Python IDE with built-in debugger", "بيئة تطوير بسيطة ومجانية للغة Python", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "Node.js LTS", "OpenJS.NodeJS.LTS", "JavaScript runtime & npm package manager", "بيئة تشغيل Node.js المستقرة للمطورين", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "DBeaver Community", "DBeaver.DBeaver", "Universal database manager (SQL, MySQL, Postgres, SQLite)", "إدارة قواعد البيانات المختلفة من مكان واحد", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "VirtualBox", "Oracle.VirtualBox", "Free open-source virtualization for running VMs", "تشغيل الأنظمة الافتراضية على ويندوز مجاناً", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "Windows Terminal", "Microsoft.WindowsTerminal", "Modern tabbed terminal for PowerShell, CMD & WSL", "الطرفية الحديثة من مايكروسوفت بتبويبات متعددة", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "PowerShell 7", "Microsoft.PowerShell", "Modern cross-platform PowerShell 7", "إصدار PowerShell 7 الحديث والأسرع", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "VC++ 2015-2022 (x64)", "Microsoft.VCRedist.2015+.x64", "Required C++ runtime for most Windows apps & games", "حزمة C++ الأساسية لتشغيل معظم البرامج بدون أخطاء DLL", starter: true, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "VC++ 2015-2022 (x86)", "Microsoft.VCRedist.2015+.x86", "32-bit C++ runtime for legacy Windows software", "حزمة C++ 32-بت للبرامج القديمة", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", ".NET 10 Desktop Runtime", "Microsoft.DotNet.DesktopRuntime.10", "Runtime for modern WPF & WinForms .NET 10 apps", "بيئة تشغيل برامج .NET 10 الحديثة", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", ".NET 10 SDK", "Microsoft.DotNet.SDK.10", "Full .NET 10 SDK for building C# / WPF projects", "حزمة تطوير .NET 10 لبناء مشاريع C# و WPF", starter: false, top15: false);
            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "Java Runtime (JRE)", "Oracle.JavaRuntimeEnvironment", "Java runtime required for legacy web/enterprise apps", "بيئة تشغيل جافا للبرامج والأنظمة المؤسسية", starter: false, top15: false);

            Add("dev", "Dev & Runtimes", "المطورين والتشغيل", "Visual C++ AIO", "abbodi1406.vcredist", "All-in-one Microsoft Visual C++ Redistributable pack", "حزمة مكتبات Visual C++ الشاملة لكل الإصدارات", starter: true, top15: false);

            // 7. Browsers & Communication (المتصفحات والتواصل)
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Google Chrome", "Google.Chrome", "Fast, standard web browser by Google", "متصفح جوجل كروم السريع والأساسي", starter: true, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Mozilla Firefox", "Mozilla.Firefox", "Privacy-focused open-source web browser", "متصفح فايرفوكس المفتوح المصدر", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Brave Browser", "Brave.Brave", "Chromium browser with built-in ad & tracker blocker", "متصفح بريف مانع للإعلانات والتتبع تلقائياً", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Microsoft Edge", "Microsoft.Edge", "Microsoft's Chromium-based browser", "متصفح مايكروسوفت إيدج الرسمي", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "LibreWolf", "LibreWolf.LibreWolf", "Hardened Firefox fork focused on maximum privacy", "نسخة فايرفوكس معدّلة لأقصى خصوصية وأمان", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Tor Browser", "TorProject.TorBrowser", "Anonymous browsing over the Tor network", "متصفح تور للتصفح المجهول عبر شبكة Tor", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Zoom Workplace", "Zoom.Zoom", "Video meetings & screen sharing client", "برنامج الاجتماعات المرئية زووم", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Microsoft Teams", "Microsoft.Teams", "Work chat, calls & Microsoft 365 meetings", "تطبيق مايكروسوفت تيمز لاجتماعات العمل", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Telegram Desktop", "Telegram.TelegramDesktop", "Fast cloud messaging & file transfer", "تطبيق تيليجرام للكمبيوتر", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "WhatsApp", "9NKSQGP7F2NH", "Official WhatsApp Desktop app (Microsoft Store)", "تطبيق واتساب الرسمي للكمبيوتر", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Discord", "Discord.Discord", "Voice, video & text chat for communities", "تطبيق ديسكورد للمحادثات الصوتية والكتابية", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Mozilla Thunderbird", "Mozilla.Thunderbird", "Free desktop email, calendar & contacts client", "عميل بريد إلكتروني مجاني وقوي بديل لـ Outlook", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "qBittorrent", "qBittorrent.qBittorrent", "Clean, ad-free open-source BitTorrent client", "أفضل برنامج تورنت مجاني بدون إعلانات", starter: false, top15: false);

            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "AB Download Manager", "amir1376.ABDownloadManager", "Modern open-source download manager & accelerator", "مدير تنزيل حديث ومجاني لتسريع التحميل", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "ytDownloader", "aandrew-me.ytDownloader", "Modern GUI downloader for online video & audio", "تطبيق مجاني لتنزيل الفيديو والصوت بواجهة حديثة", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "JDownloader 2", "AppWork.JDownloader", "Open-source link grabber & batch download manager", "مدير تنزيل شامل للروابط والملفات المتعددة", starter: false, top15: false);
            Add("web", "Browsers & Comms", "المتصفحات والتواصل", "Betterbird", "Betterbird.Betterbird", "Enhanced fork of Mozilla Thunderbird email client", "عميل بريد إلكتروني متطور مبني على Thunderbird", starter: false, top15: false);

            // 8. Gaming (الألعاب)
            Add("gaming", "Gaming", "الألعاب", "Steam", "Valve.Steam", "Largest PC gaming platform & store", "منصة الألعاب الأشهر ستيم", starter: false, top15: false);
            Add("gaming", "Gaming", "الألعاب", "Epic Games Launcher", "EpicGames.EpicGamesLauncher", "Epic Games store & weekly free games", "متجر إيبك جيمز للألعاب", starter: false, top15: false);
            Add("gaming", "Gaming", "الألعاب", "GOG Galaxy", "GOG.Galaxy", "DRM-free games store & unified library", "مكتبة ألعاب موحدة ومتجر GOG", starter: false, top15: false);
            Add("gaming", "Gaming", "الألعاب", "Playnite", "Playnite.Playnite", "Open-source unified launcher for all game stores", "تجميع كل ألعابك من جميع المتاجر في واجهة واحدة", starter: false, top15: false);
        }

        private void BuildCategoryTabs()
        {
            CategoryTabs.Items.Clear();
            var cats = new (string Key, string En, string Ar)[]
            {
                ("all",    "All",                    "الكل"),
                ("maint",  "Maintenance & Hardware", "الصيانة والفحص"),
                ("itnet",  "Network & Security",     "الشبكات والأمن"),
                ("files",  "Files & Backup",         "الملفات والنسخ"),
                ("office", "Office & Productivity",  "المكتبية والإنتاجية"),
                ("media",  "Media & Design",         "الوسائط والتصميم"),
                ("dev",    "Dev & Runtimes",          "المطورين والتشغيل"),
                ("web",    "Browsers & Comms",       "المتصفحات والتواصل"),
                ("gaming", "Gaming",                 "الألعاب")
            };

            foreach (var c in cats)
            {
                int cnt = c.Key == "all" ? _allApps.Count : _allApps.Count(a => a.CatKey == c.Key);
                var tab = new TabItem
                {
                    Tag = c.Key,
                    Header = $"{(_ar ? c.Ar : c.En)} ({cnt})"
                };
                CategoryTabs.Items.Add(tab);
            }

            if (CategoryTabs.Items.Count > 0)
                CategoryTabs.SelectedIndex = 0;
        }

        private void CategoryTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CategoryTabs.SelectedItem is TabItem tab && tab.Tag is string key)
            {
                _activeCat = key;
                ApplyFilter();
            }
        }

        private void ApplyFilter()
        {
            if (AppsGrid == null) return;
            string q = (FilterBox?.Text ?? "").Trim().ToLowerInvariant();
            var filtered = _allApps.Where(a =>
                (_activeCat == "all" || a.CatKey == _activeCat) &&
                (string.IsNullOrEmpty(q) ||
                 a.Name.ToLowerInvariant().Contains(q) ||
                 a.Id.ToLowerInvariant().Contains(q) ||
                 a.Description.ToLowerInvariant().Contains(q))
            ).ToList();

            AppsGrid.ItemsSource = filtered;
            DataGridSortHelper.ReapplyActiveSort(AppsGrid);
            UpdateSelectionCounter();
        }

        private void SelectAllAppsChk_Click(object sender, RoutedEventArgs e)
        {
            if (_syncingSelectAll) return;
            var visible = (AppsGrid?.ItemsSource as IEnumerable<CatalogApp>)?.ToList() ?? _allApps;
            bool allChecked = visible.Count > 0 && visible.All(a => a.IsSelected);
            bool target = !allChecked;
            _syncingSelectAll = true;
            try
            {
                foreach (var a in visible) a.IsSelected = target;
                SelectAllAppsChk.IsChecked = target;
            }
            finally { _syncingSelectAll = false; }
            UpdateSelectionCounter();
        }

        private void UpdateSelectionCounter()
        {
            int count = _allApps.Count(a => a.IsSelected);
            SelectedCountTxt.Text = _ar ? $"المحدد: {count} برنامج" : $"{count} selected";
            InstallBtn.Content = _ar ? $"⬇ تثبيت المحدد ({count})" : $"⬇ Install Selected ({count})";
            InstallBtn.IsEnabled = count > 0;

            if (SelectAllAppsChk != null)
            {
                var visible = (AppsGrid?.ItemsSource as IEnumerable<CatalogApp>)?.ToList() ?? _allApps;
                _syncingSelectAll = true;
                try { DataGridSortHelper.SyncSelectAllState(SelectAllAppsChk, visible.Count(a => a.IsSelected), visible.Count); }
                finally { _syncingSelectAll = false; }
            }
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

        private void Top15Btn_Click(object sender, RoutedEventArgs e)
        {
            foreach (var a in _allApps)
                a.IsSelected = a.IsTop15;
            try { AppsGrid.CommitEdit(DataGridEditingUnit.Cell, true); AppsGrid.CommitEdit(DataGridEditingUnit.Row, true); } catch { }
            UpdateSelectionCounter();
        }

        private void StarterBtn_Click(object sender, RoutedEventArgs e)
        {
            foreach (var a in _allApps)
                if (a.IsStarter) a.IsSelected = true;
            try { AppsGrid.CommitEdit(DataGridEditingUnit.Cell, true); AppsGrid.CommitEdit(DataGridEditingUnit.Row, true); } catch { }
            UpdateSelectionCounter();
        }

        private void ClearBtn_Click(object sender, RoutedEventArgs e)
        {
            foreach (var a in _allApps) a.IsSelected = false;
            try { AppsGrid.CommitEdit(DataGridEditingUnit.Cell, true); AppsGrid.CommitEdit(DataGridEditingUnit.Row, true); } catch { }
            UpdateSelectionCounter();
        }

        private void SaveJsonBtn_Click(object sender, RoutedEventArgs e)
        {
            var selected = _allApps.Where(a => a.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show(L("Select at least one app first.", "اختر برنامجاً واحداً على الأقل أولاً."), "MouAla Care");
                return;
            }

            var dlg = new SaveFileDialog
            {
                Title = L("Export Selected Apps as Winget JSON", "حفظ البرامج المحددة كملف Winget JSON"),
                Filter = "JSON Files (*.json)|*.json",
                FileName = "programs.json"
            };
            if (dlg.ShowDialog() != true) return;

            var payload = new
            {
                Schema = "https://aka.ms/winget-packages.schema.2.0.json",
                Sources = new[]
                {
                    new
                    {
                        Packages = selected.Select(s => new { PackageIdentifier = s.Id }).ToArray(),
                        SourceDetails = new
                        {
                            Argument = "https://cdn.winget.microsoft.com/cache",
                            Identifier = "Microsoft.Winget.Source_8wekyb3d8bbwe",
                            Name = "winget",
                            Type = "Microsoft.PreIndexed.Package"
                        }
                    }
                }
            };

            string json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            json = json.Replace("\"Schema\":", "\"$schema\":");
            File.WriteAllText(dlg.FileName, json, new UTF8Encoding(false));
            MessageBox.Show(L($"Saved {selected.Count} app(s) to:\n{dlg.FileName}", $"تم حفظ {selected.Count} برنامج في:\n{dlg.FileName}"), "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void RefreshWingetStatusBanner()
        {
            if (WingetMissingBanner == null) return;
            var st = WingetBootstrapService.CheckStatus(_ar);
            if (st.Status == WingetAvailabilityStatus.Ready)
            {
                WingetMissingBanner.Visibility = Visibility.Collapsed;
                return;
            }
            WingetBannerTxt.Text = st.Message;
            bool unsupported = st.Status == WingetAvailabilityStatus.UnsupportedOs;
            WingetMissingBanner.BorderBrush = (Brush)FindResource(unsupported ? "BadBrush" : "WarnBrush");
            WingetBannerTxt.Foreground = (Brush)FindResource(unsupported ? "BadBrush" : "WarnBrush");
            AutoInstallWingetBtn.Visibility = unsupported ? Visibility.Collapsed : Visibility.Visible;
            OpenStoreWingetBtn.Visibility = unsupported ? Visibility.Collapsed : Visibility.Visible;
            DirectDownloadWingetBtn.Visibility = unsupported ? Visibility.Collapsed : Visibility.Visible;
            WingetMissingBanner.Visibility = Visibility.Visible;
        }

        private void OfferWingetDownloadRedirect(string failureReason)
        {
            var ans = MessageBox.Show(
                failureReason + "\n\n" + (_ar
                    ? "هل تريد التحويل التلقائي الآن لتنزيل Microsoft App Installer (Winget)؟\n• نعم (Yes) = فتح متجر مايكروسوفت (App Installer)\n• لا (No) = تنزيل مباشر للملف من المتصفح (aka.ms/getwinget)\n• إلغاء (Cancel) = إغلاق"
                    : "Would you like to be redirected now to download Microsoft App Installer (Winget)?\n• Yes = Open Microsoft Store (App Installer)\n• No = Direct download link in browser (aka.ms/getwinget)\n• Cancel = Close"),
                "MouAla Care — Winget",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (ans == MessageBoxResult.Yes)
                WingetBootstrapService.OpenMicrosoftStoreAppInstaller();
            else if (ans == MessageBoxResult.No)
                WingetBootstrapService.OpenOfficialWingetDownloadInBrowser();
        }

        private async void AutoInstallWingetBtn_Click(object sender, RoutedEventArgs e)
        {
            AutoInstallWingetBtn.IsEnabled = false;
            InstallBtn.IsEnabled = false;
            try
            {
                var bootRes = await WingetBootstrapService.EnsureOrInstallWingetAsync(_ar, step =>
                {
                    Dispatcher.Invoke(() => SelectedCountTxt.Text = step);
                });
                RefreshWingetStatusBanner();
                UpdateSelectionCounter();
                if (bootRes.Success)
                    MessageBox.Show(bootRes.Message, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
                else
                    OfferWingetDownloadRedirect(bootRes.Message);
            }
            finally
            {
                AutoInstallWingetBtn.IsEnabled = true;
                UpdateSelectionCounter();
            }
        }

        private void OpenStoreWingetBtn_Click(object sender, RoutedEventArgs e)
        {
            WingetBootstrapService.OpenMicrosoftStoreAppInstaller();
            SelectedCountTxt.Text = _ar ? "تم فتح متجر مايكروسوفت (App Installer)..." : "Opened Microsoft Store (App Installer)...";
        }

        private void DirectDownloadWingetBtn_Click(object sender, RoutedEventArgs e)
        {
            WingetBootstrapService.OpenOfficialWingetDownloadInBrowser();
            SelectedCountTxt.Text = _ar ? "تم فتح رابط تنزيل Winget الرسمي (aka.ms/getwinget)..." : "Opened official Winget download (aka.ms/getwinget)...";
        }

        private async void InstallBtn_Click(object sender, RoutedEventArgs e)
        {
            var selected = _allApps.Where(a => a.IsSelected).ToList();
            if (selected.Count == 0) return;

            // SECURITY: IDs come from the catalog; accept only strict winget ID syntax
            var badIds = selected.Where(s => !SystemEngine.IsSafeWingetId(s.Id)).ToList();
            if (badIds.Count > 0)
            {
                MessageBox.Show(_ar
                    ? "تم استبعاد معرّفات غير صالحة:\n" + string.Join("\n", badIds.Select(b => b.Name))
                    : "Refusing to install packages with invalid IDs:\n" + string.Join("\n", badIds.Select(b => b.Name)),
                    "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string wingetPath = SystemEngine.ResolveSystemExe("winget.exe");
            if (string.IsNullOrEmpty(wingetPath))
            {
                var status = WingetBootstrapService.CheckStatus(_ar);
                if (status.Status == WingetAvailabilityStatus.UnsupportedOs)
                {
                    MessageBox.Show(status.Message, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // Try silent fast registration first
                InstallBtn.IsEnabled = false;
                SelectedCountTxt.Text = _ar ? "جارٍ فحص وتسجيل Winget..." : "Checking & registering Winget...";
                wingetPath = await Task.Run(WingetBootstrapService.TryFastRegisterOffline);
                UpdateSelectionCounter();

                if (string.IsNullOrEmpty(wingetPath))
                {
                    string ask = status.HasOfflineBundle
                        ? (_ar
                            ? "Winget غير مفعّل على هذا الجهاز، وتم العثور على حزمة WingetOffline المحلية.\n\nهل تريد تثبيت Winget الموقّعة من Microsoft تلقائياً الآن ثم متابعة تثبيت البرامج؟"
                            : "Microsoft Winget is not active on this PC, and a local WingetOffline bundle was found.\n\nInstall Microsoft-signed Winget offline automatically now and continue?")
                        : (_ar
                            ? "لم يتم العثور على Winget (App Installer) على هذا الجهاز.\n\nهل تريد تنزيل وتثبيت حزمة Microsoft Winget الرسمية الموقّعة تلقائياً الآن ثم متابعة تثبيت البرامج المحددة؟"
                            : "Microsoft Winget (App Installer) was not found on this PC.\n\nDownload and install Microsoft's official signed Winget bundle automatically now and continue installing the selected apps?");

                    var choice = MessageBox.Show(
                        ask + "\n\n" + (_ar
                            ? "• نعم (Yes) = تثبيت Winget تلقائياً داخل البرنامج\n• لا (No) = تحويل مباشر إلى متجر مايكروسوفت لتنزيل App Installer\n• إلغاء (Cancel) = إلغاء"
                            : "• Yes = Auto-install Winget inside MouAla Care\n• No = Redirect directly to Microsoft Store (App Installer)\n• Cancel = Cancel"),
                        "MouAla Care — Winget", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                    if (choice == MessageBoxResult.Cancel) return;
                    if (choice == MessageBoxResult.No)
                    {
                        WingetBootstrapService.OpenMicrosoftStoreAppInstaller();
                        return;
                    }

                    InstallBtn.IsEnabled = false;
                    var bootRes = await WingetBootstrapService.EnsureOrInstallWingetAsync(_ar, step =>
                    {
                        Dispatcher.Invoke(() => SelectedCountTxt.Text = step);
                    });
                    UpdateSelectionCounter();

                    RefreshWingetStatusBanner();
                    if (!bootRes.Success || string.IsNullOrEmpty(bootRes.WingetPath))
                    {
                        OfferWingetDownloadRedirect(bootRes.Message);
                        return;
                    }
                    wingetPath = bootRes.WingetPath;
                }
            }
            string names = string.Join("\n• ", selected.Select(s => $"{s.Name} ({s.Id})"));
            string prompt = _ar
                ? $"سيتم تثبيت البرامج التالية بالتتابع عبر Winget ({selected.Count} برنامج):\n\n• {names}\n\nهل تريد البدء الآن؟"
                : $"Install the following {selected.Count} selected app(s) via Winget?\n\n• {names}";

            if (MessageBox.Show(prompt, "MouAla Care", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            var ps = new StringBuilder();
            ps.AppendLine($"$wg = '{wingetPath.Replace("'", "''")}'");

            ps.AppendLine($"Write-Host 'Installing {selected.Count} selected Winget package(s)...' -ForegroundColor Cyan");
            int idx = 1;
            foreach (var app in selected)
            {
                string safeId = app.Id;   // validated above via IsSafeWingetId
                string safeName = SystemEngine.SanitizeDisplay(app.Name);
                ps.AppendLine($"Write-Host '[{idx}/{selected.Count}] Installing {safeName} ({safeId})...' -ForegroundColor Yellow");
                // Pin the source: Store product IDs use msstore, catalog IDs use the winget source.
                string source = safeId.Length == 12 && !safeId.Contains(".") ? "msstore" : "winget";
                ps.AppendLine($"& $wg install --id '{safeId}' -e --source {source} --accept-package-agreements --accept-source-agreements");
                ps.AppendLine("$ec = $LASTEXITCODE");
                ps.AppendLine($"if ($ec -eq 0) {{ Write-Host '   [OK] Installed {safeName}' -ForegroundColor Green }}");
                ps.AppendLine($"elseif ($ec -eq -1978335189 -or $ec -eq -1978335135) {{ Write-Host '   [OK] {safeName} is already installed and up to date.' -ForegroundColor Cyan }}");
                ps.AppendLine("elseif ($ec -eq -1978335107) {");
                ps.AppendLine($"Write-Host '   [i] {safeName} is a user-scope package — retrying in standard user context...' -ForegroundColor Cyan");
                ps.AppendLine($"$runas = [System.IO.Path]::Combine($env:WINDIR, 'System32', 'runas.exe'); $runasCmd = '\\\"' + $wg + '\\\" install --id {safeId} -e --source {source} --accept-package-agreements --accept-source-agreements'; & $runas /trustlevel:0x20000 $runasCmd");
                ps.AppendLine("}");
                ps.AppendLine("else { Write-Host ('   [!] Finished with Exit Code: ' + $ec) -ForegroundColor Yellow }");
                idx++;
            }
            ps.AppendLine("Write-Host '`nSelected Winget installations finished. Review any [!] exit codes above.' -ForegroundColor Cyan");

            SystemEngine.RunPowerShell(ps.ToString(), "Winget Batch Installer");
        }
    }
}

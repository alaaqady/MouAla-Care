using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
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

            public event PropertyChangedEventHandler PropertyChanged;
        }

        private readonly bool _ar;
        private readonly List<CatalogApp> _allApps = new List<CatalogApp>();
        private string _activeCat = "all";

        public WingetCatalogWindow(bool isArabic)
        {
            _ar = isArabic;
            InitializeComponent();
            FlowDirection = _ar ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

            SeedCatalog();

            Title = _ar ? $"🛒 كتالوج برامج Winget الشامل ({_allApps.Count} برنامج)" : $"🛒 Winget Curated App Catalog ({_allApps.Count} Apps)";
            TitleTxt.Text = _ar ? $"🛒 كتالوج البرامج المصنّف — {_allApps.Count} برنامج (WinUtil Style)" : $"🛒 Winget Curated App Catalog — {_allApps.Count} Apps";
            SubTxt.Text = _ar
                ? "برامج موثوقة ومقسمة في 10 تصنيفات مع شرح وظيفة كل برنامج — حدّد ما تحتاجه وثبّته بضغطة واحدة."
                : "Trusted apps organized across 10 categories with clear descriptions — check what you need and install in 1 click.";
            FilterBox.ToolTip = _ar ? "ابحث بالاسم أو الـ ID أو التخصص..." : "Filter by name, ID, or description...";

            ColName.Header = _ar ? "اسم البرنامج" : "App Name";
            ColCat.Header = _ar ? "التصنيف" : "Category";
            ColDesc.Header = _ar ? "تخصص البرنامج وفائدته" : "What it does";

            StarterBtn.Content = _ar ? "⚡ حزمة ما بعد الفورمات" : "⚡ Post-Format Essentials";
            ClearBtn.Content = _ar ? "☐ إلغاء التحديد" : "☐ Clear All";
            SaveJsonBtn.Content = _ar ? "💾 حفظ كملف JSON" : "💾 Export JSON";

            BuildCategoryPills();
            ApplyFilter();
            UpdateSelectionCounter();
        }

        private string L(string en, string ar) => _ar ? ar : en;

        private void Add(string catKey, string catEn, string catAr, string name, string id, string descEn, string descAr, bool starter = false)
        {
            var item = new CatalogApp
            {
                CatKey = catKey,
                Category = _ar ? catAr : catEn,
                Name = name,
                Id = id,
                Description = _ar ? descAr : descEn,
                IsStarter = starter
            };
            item.PropertyChanged += (s, e) => UpdateSelectionCounter();
            _allApps.Add(item);
        }

        private void SeedCatalog()
        {
            // 1. Browsers (8)
            Add("browsers", "🌐 Browsers", "🌐 المتصفحات", "Google Chrome", "Google.Chrome", "Fast, standard web browser by Google", "متصفح جوجل كروم السريع والأساسي", true);
            Add("browsers", "🌐 Browsers", "🌐 المتصفحات", "Mozilla Firefox", "Mozilla.Firefox", "Privacy-focused open-source web browser", "متصفح فايرفوكس المفتوح المصدر", false);
            Add("browsers", "🌐 Browsers", "🌐 المتصفحات", "Brave Browser", "Brave.Brave", "Chromium browser with built-in ad & tracker blocker", "متصفح بريف مانع للإعلانات والتتبع تلقائياً", false);
            Add("browsers", "🌐 Browsers", "🌐 المتصفحات", "Microsoft Edge", "Microsoft.Edge", "Microsoft's Chromium-based browser", "متصفح مايكروسوفت إيدج الرسمي", false);
            Add("browsers", "🌐 Browsers", "🌐 المتصفحات", "Opera Browser", "Opera.Opera", "Feature-rich browser with sidebar apps & VPN", "متصفح أوبرا بشريط جانبي وVPN مدمج", false);
            Add("browsers", "🌐 Browsers", "🌐 المتصفحات", "Vivaldi", "Vivaldi.Vivaldi", "Highly customizable power-user web browser", "متصفح فيفالدي القابل للتخصيص الكامل", false);
            Add("browsers", "🌐 Browsers", "🌐 المتصفحات", "LibreWolf", "LibreWolf.LibreWolf", "Hardened Firefox fork focused on maximum privacy", "نسخة فايرفوكس معدّلة لأقصى خصوصية وأمان", false);
            Add("browsers", "🌐 Browsers", "🌐 المتصفحات", "Tor Browser", "TorProject.TorBrowser", "Anonymous browsing over the Tor network", "متصفح تور للتصفح المجهول عبر شبكة Tor", false);

            // 2. Office & PDF (10)
            Add("office", "📄 Office & PDF", "📄 الأوفيس والـ PDF", "Adobe Acrobat Reader", "Adobe.Acrobat.Reader.64-bit", "Official PDF viewer & signer (64-bit)", "قارئ ملفات PDF الرسمي من أدوبي", true);
            Add("office", "📄 Office & PDF", "📄 الأوفيس والـ PDF", "Foxit PDF Reader", "Foxit.FoxitReader", "Lightweight & fast PDF reader/annotator", "قارئ PDF خفيف وسريع للتعليق والطباعة", false);
            Add("office", "📄 Office & PDF", "📄 الأوفيس والـ PDF", "SumatraPDF", "SumatraPDF.SumatraPDF", "Ultra-fast minimal PDF, ePub & comic reader", "أسرع وأخف قارئ PDF وكتب إلكترونية على ويندوز", false);
            Add("office", "📄 Office & PDF", "📄 الأوفيس والـ PDF", "PDF24 Creator", "geeksoftwareGmbH.PDF24Creator", "Merge, split, compress & convert PDF files offline", "دمج وتقسيم وضغط وتحويل ملفات PDF مجاناً بدون إنترنت", true);
            Add("office", "📄 Office & PDF", "📄 الأوفيس والـ PDF", "PDFgear", "PDFgear.PDFgear", "Free full-featured PDF editor & converter", "محرر ومحوّل PDF مجاني ومتكامل", false);
            Add("office", "📄 Office & PDF", "📄 الأوفيس والـ PDF", "LibreOffice", "TheDocumentFoundation.LibreOffice", "Free full Office suite (Writer, Calc, Impress)", "بديل أوفيس مجاني كامل (وورد، إكسل، باوربوينت)", false);
            Add("office", "📄 Office & PDF", "📄 الأوفيس والـ PDF", "ONLYOFFICE Desktop", "ONLYOFFICE.DesktopEditors", "Modern free Office suite with high DOCX/XLSX compatibility", "بديل أوفيس حديث عالي التوافق مع ملفات مايكروسوفت", false);
            Add("office", "📄 Office & PDF", "📄 الأوفيس والـ PDF", "Notepad++", "Notepad++.Notepad++", "Fast text & code editor with syntax highlight", "محرر نصوص وأكواد سريع وخفيف جداً", true);
            Add("office", "📄 Office & PDF", "📄 الأوفيس والـ PDF", "Obsidian", "Obsidian.Obsidian", "Local Markdown knowledge base & note taking", "تطبيق تدوين ملاحظات وإدارة معرفة بملفات Markdown", false);
            Add("office", "📄 Office & PDF", "📄 الأوفيس والـ PDF", "Notion", "Notion.Notion", "All-in-one workspace for notes, docs & tasks", "مساحة عمل شاملة للملاحظات والمهام والمشاريع", false);

            // 3. System & Files (15)
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "7-Zip", "7zip.7zip", "Fast open-source archive extractor (.zip/.rar/.7z)", "أفضل وأخف برنامج فك وضغط الملفات مجاناً", true);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "WinRAR", "RARLab.WinRAR", "Popular archive manager for RAR and ZIP", "برنامج ضغط وفك الضغط الشهير WinRAR", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "PeaZip", "Giorgiotani.Peazip", "Modern open-source archive manager (200+ formats)", "أداة حديثة ومفتوحة المصدر لفك أكثر من 200 صيغة مضغوطة", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "Everything Search", "voidtools.Everything", "Instant filename search across entire PC", "بحث فوري عن أي ملف في الجهاز خلال أجزاء من الثانية", true);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "Microsoft PowerToys", "Microsoft.PowerToys", "Windows power tools (FancyZones, OCR, Color Picker)", "حزمة أدوات مايكروسوفت المتقدمة (نسخ النص من الصور وتقسيم الشاشة)", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "TreeSize Free", "JAMSoftware.TreeSize.Free", "Visualizes folder sizes to find what fills your disk", "يعرض أحجام المجلدات لمعرفة ما يستهلك مساحة الهارد", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "WizTree", "AntibodySoftware.WizTree", "Ultra-fast disk space analyzer reading NTFS MFT", "أسرع أداة لتحليل مساحة القرص وإيجاد الملفات الضخمة", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "Revo Uninstaller", "RevoUninstaller.RevoUninstaller", "Deeply removes stubborn apps & leftover registry keys", "حذف البرامج المستعصية من جذورها مع مخلفاتها", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "Bulk Crap Uninstaller", "Klocman.BulkCrapUninstaller", "Batch uninstall multiple programs cleanly at once", "حذف عدة برامج دفعة واحدة مع تنظيف بقاياها", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "Rufus", "Rufus.Rufus", "Create bootable Windows/Linux USB flash drives", "حرق نسخ الويندوز على فلاشة USB بسهولة", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "Ventoy", "Ventoy.Ventoy", "Multi-boot USB creator (just copy ISO files)", "عمل فلاشة إقلاع متعددة الأنظمة بنسخ ملفات ISO مباشرة", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "TeraCopy", "CodeSector.TeraCopy", "Fast, resumable file copy with checksum verify", "نسخ الملفات الضخمة بسرعة مع إمكانية الإيقاف المؤقت والتحقق", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "LocalSend", "LocalSend.LocalSend", "AirDrop-like offline file sharing over local Wi-Fi/LAN", "مشاركة الملفات بين الكمبيوتر والموبايل على نفس الشبكة بدون إنترنت", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "Sysinternals Process Explorer", "Microsoft.Sysinternals.ProcessExplorer", "Advanced Task Manager showing DLLs, handles & VirusTotal", "مدير مهام متقدم من مايكروسوفت يكشف الملفات والعمليات المخفية", false);
            Add("utils", "🛠 System & Files", "🛠 النظام والملفات", "Sysinternals Autoruns", "Microsoft.Sysinternals.Autoruns", "Complete startup, services & scheduled tasks inspector", "أقوى أداة لفحص وإيقاف كل ما يعمل مع بدء تشغيل ويندوز", false);

            // 4. Hardware & Diagnostics (9)
            Add("hardware", "📊 Hardware", "📊 الهاردوير والفحص", "CrystalDiskInfo", "CrystalDewWorld.CrystalDiskInfo", "Detailed SSD/HDD SMART health & temperature monitor", "فحص تفصيلي لصحة وعمر وحرارة الأقراص", false);
            Add("hardware", "📊 Hardware", "📊 الهاردوير والفحص", "CrystalDiskMark", "CrystalDewWorld.CrystalDiskMark", "SSD/NVMe/HDD read & write speed benchmark", "اختبار سرعة القراءة والكتابة للهارد والـ SSD", false);
            Add("hardware", "📊 Hardware", "📊 الهاردوير والفحص", "CPU-Z", "CPUID.CPU-Z", "Displays CPU, RAM, motherboard & BIOS specs", "يعرض مواصفات المعالج والرام واللوحة الأم بدقة", false);
            Add("hardware", "📊 Hardware", "📊 الهاردوير والفحص", "GPU-Z", "TechPowerUp.GPU-Z", "Detailed graphics card specs, sensors & BIOS info", "يعرض مواصفات وحساسات كرت الشاشة بالتفصيل", false);
            Add("hardware", "📊 Hardware", "📊 الهاردوير والفحص", "HWiNFO", "REALiX.HWiNFO", "Comprehensive hardware diagnostics & live sensor monitor", "أشمل أداة لقراءة كل حساسات ومواصفات الهاردوير", false);
            Add("hardware", "📊 Hardware", "📊 الهاردوير والفحص", "HWMonitor", "CPUID.HWMonitor", "Simple voltage, fan speed & temperature monitor", "مراقبة درجات الحرارة والفولت وسرعة المراوح", false);
            Add("hardware", "📊 Hardware", "📊 الهاردوير والفحص", "Speccy", "Piriform.Speccy", "Clean overview of PC hardware specifications", "ملخص مبسط وواضح لمواصفات الجهاز بالكامل", false);
            Add("hardware", "📊 Hardware", "📊 الهاردوير والفحص", "Core Temp", "ALCPU.CoreTemp", "Lightweight per-core CPU temperature monitor", "برنامج خفيف جداً لمراقبة حرارة كل نواة في المعالج", false);
            Add("hardware", "📊 Hardware", "📊 الهاردوير والفحص", "FanControl", "Rem0o.FanControl", "Custom fan curve controller for quiet cooling", "التحكم المخصص في سرعة مراوح الجهاز والتبريد", false);

            // 5. IT & Network (15)
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "AnyDesk", "AnyDeskSoftwareGmbH.AnyDesk", "Fast remote desktop support tool", "برنامج التحكم عن بُعد السريع للدعم الفني", true);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "RustDesk", "RustDesk.RustDesk", "Open-source remote desktop alternative to TeamViewer", "بديل مفتوح المصدر ومجاني للتحكم عن بُعد", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "TeamViewer", "TeamViewer.TeamViewer", "Enterprise remote support & screen sharing", "برنامج الدعم الفني عن بُعد الشهير", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "Advanced IP Scanner", "Famatech.AdvancedIPScanner", "Scans local LAN for IPs, MACs & shared folders", "فاحص الشبكة المحلية لاكتشاف الأجهزة والـ IP والـ MAC", true);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "Angry IP Scanner", "angryziber.AngryIPScanner", "Fast cross-platform IP & port scanner", "فاحص سريع لعناوين IP والبورتات المفتوحة في الشبكة", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "PuTTY", "PuTTY.PuTTY", "SSH, Telnet & Serial console client for switches/servers", "أداة الاتصال بالسيرفرات والسويتشات عبر SSH و Serial", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "MobaXterm", "Mobatek.MobaXterm", "All-in-one SSH, RDP, SFTP & network toolbox", "صندوق أدوات شامل للـ SSH و RDP و SFTP للمهندسين", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "mRemoteNG", "mRemoteNG.mRemoteNG", "Multi-protocol remote connections manager (RDP/SSH/VNC)", "مدير جلسات متعدد لإدارة السيرفرات (RDP و SSH و VNC)", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "WinSCP", "WinSCP.WinSCP", "SFTP/FTP file transfer client for servers", "نقل الملفات من وإلى السيرفرات عبر SFTP/FTP", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "FileZilla Client", "TimKosse.FileZilla.Client", "Popular open-source FTP/FTPS/SFTP client", "أشهر برنامج مجاني لنقل الملفات عبر FTP/SFTP", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "Wireshark", "WiresharkFoundation.Wireshark", "Network packet analyzer & protocol troubleshooter", "تحليل حزم الشبكة واكتشاف أعطال الاتصال المتقدمة", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "Nmap", "Insecure.Nmap", "Network discovery & security auditing scanner", "أداة فحص الشبكات والبورتات والخدمات المتقدمة", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "Tailscale", "Tailscale.Tailscale", "Zero-config Mesh VPN built on WireGuard", "شبكة VPN خاصة وسهلة لربط أجهزتك وسيرفراتك بأمان", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "OpenVPN Connect", "OpenVPNTechnologies.OpenVPNConnect", "Official OpenVPN client for corporate VPNs", "عميل OpenVPN الرسمي للاتصال بشبكات الشركات", false);
            Add("itnet", "🌐 IT & Network", "🌐 الدعم والشبكات", "Cloudflare WARP", "Cloudflare.Warp", "Fast encrypted DNS & tunnel by Cloudflare (1.1.1.1)", "تشفير وتسريع اتصال الإنترنت عبر Cloudflare WARP", false);

            // 6. Media, Graphics & Downloads (16)
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "VLC Media Player", "VideoLAN.VLC", "Plays almost any video/audio format without codecs", "مشغل الفيديو والصوت الشامل لكل الصيغ", true);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "K-Lite Codec Pack", "CodecGuide.KLiteCodecPack.Standard", "Essential video/audio codecs + MPC-HC player", "حزمة الكوديكس الكاملة لتشغيل كل صيغ الفيديو", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "MPC-HC", "clsid2.mpc-hc", "Lightweight classic video player with low CPU usage", "مشغل فيديو كلاسيكي خفيف جداً على الأجهزة", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "Spotify", "Spotify.Spotify", "Music & podcast streaming desktop app", "تطبيق سبوتيفاي للموسيقى والبودكاست", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "OBS Studio", "OBSProject.OBSStudio", "Free screen recording & live streaming studio", "أفضل برنامج مجاني لتسجيل الشاشة والبث المباشر", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "ShareX", "ShareX.ShareX", "Advanced screenshot, screen recorder & annotation tool", "تصوير الشاشة فيديو وصور مع التعديل عليها", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "Greenshot", "Greenshot.Greenshot", "Lightweight screenshot & quick annotation tool", "أداة خفيفة لتصوير الشاشة والكتابة عليها للتقارير", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "Lightshot", "Skillbrains.Lightshot", "Fast region screenshot & quick sharing", "أسرع أداة لأخذ لقطات شاشة وتحديدها بسهولة", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "IrfanView", "IrfanSkiljan.IrfanView", "Ultra-fast image viewer & batch converter", "عارض صور فائق السرعة مع تحويل الصيغ", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "Paint.NET", "dotPDN.PaintDotNet", "Fast, intuitive image & photo editor for Windows", "محرر صور خفيف وقوي بديل لبرنامج الرسام", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "GIMP", "GIMP.GIMP", "Free open-source Photoshop alternative", "بديل فوتوشوب المجاني والمفتوح المصدر", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "Inkscape", "Inkscape.Inkscape", "Free vector graphics & SVG editor (Illustrator alt)", "تصميم الرسوم المتجهة والشعارات (بديل إليستريتور)", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "Audacity", "Audacity.Audacity", "Free multi-track audio recorder & editor", "تسجيل وتعديل وتنقية الصوتيات مجاناً", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "HandBrake", "HandBrake.HandBrake", "Open-source video transcoder & compressor", "ضغط وتحويل صيغ الفيديوهات بجودة عالية", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "Internet Download Manager", "Tonec.InternetDownloadManager", "Accelerated download manager (IDM)", "برنامج تسريع التحميل الشهير IDM", false);
            Add("media", "🎬 Media & Design", "🎬 الميديا والتصميم", "Free Download Manager", "SoftDeluxe.FreeDownloadManager", "Free download & torrent accelerator", "مدير تحميل مجاني وسريع بديل لـ IDM", false);

            // 7. Communication & Cloud (10)
            Add("comms", "💬 Comms & Cloud", "💬 التواصل والسحابة", "Zoom Workplace", "Zoom.Zoom", "Video meetings & screen sharing client", "برنامج الاجتماعات المرئية زووم", false);
            Add("comms", "💬 Comms & Cloud", "💬 التواصل والسحابة", "Microsoft Teams", "Microsoft.Teams", "Work chat, calls & Microsoft 365 meetings", "تطبيق مايكروسوفت تيمز لاجتماعات العمل", false);
            Add("comms", "💬 Comms & Cloud", "💬 التواصل والسحابة", "Telegram Desktop", "Telegram.TelegramDesktop", "Fast cloud messaging & file transfer", "تطبيق تيليجرام للكمبيوتر", false);
            Add("comms", "💬 Comms & Cloud", "💬 التواصل والسحابة", "WhatsApp", "9NKSQGP7F2NH", "Official WhatsApp Desktop app (Microsoft Store)", "تطبيق واتساب الرسمي للكمبيوتر", false);
            Add("comms", "💬 Comms & Cloud", "💬 التواصل والسحابة", "Discord", "Discord.Discord", "Voice, video & text chat for communities", "تطبيق ديسكورد للمحادثات الصوتية والكتابية", false);
            Add("comms", "💬 Comms & Cloud", "💬 التواصل والسحابة", "Slack", "SlackTechnologies.Slack", "Team messaging & workplace collaboration", "تطبيق سلاك لتواصل فرق العمل والشركات", false);
            Add("comms", "💬 Comms & Cloud", "💬 التواصل والسحابة", "Mozilla Thunderbird", "Mozilla.Thunderbird", "Free desktop email, calendar & contacts client", "عميل بريد إلكتروني مجاني وقوي بديل لـ Outlook", false);
            Add("comms", "💬 Comms & Cloud", "💬 التواصل والسحابة", "Google Drive", "Google.GoogleDrive", "Sync & mount Google Drive as a local disk", "مزامنة ملفات جوجل درايف مباشرة على الجهاز", false);
            Add("comms", "💬 Comms & Cloud", "💬 التواصل والسحابة", "Dropbox", "Dropbox.Dropbox", "Cloud file sync & team sharing", "مزامنة وحفظ الملفات السحابية Dropbox", false);
            Add("comms", "💬 Comms & Cloud", "💬 التواصل والسحابة", "qBittorrent", "qBittorrent.qBittorrent", "Clean, ad-free open-source BitTorrent client", "أفضل برنامج تورنت مجاني بدون إعلانات", false);

            // 8. Security & Privacy (6)
            Add("security", "🔒 Security", "🔒 الأمان والخصوصية", "Bitwarden", "Bitwarden.Bitwarden", "Open-source cross-platform password manager", "مدير كلمات مرور مفتوح المصدر ومشفر", false);
            Add("security", "🔒 Security", "🔒 الأمان والخصوصية", "KeePassXC", "KeePassXCTeam.KeePassXC", "Offline encrypted password vault", "خزنة كلمات مرور محلية مشفرة بدون إنترنت", false);
            Add("security", "🔒 Security", "🔒 الأمان والخصوصية", "Malwarebytes", "Malwarebytes.Malwarebytes", "On-demand malware & adware removal scanner", "فاحص قوي لإزالة البرمجيات الخبيثة والإعلانية", false);
            Add("security", "🔒 Security", "🔒 الأمان والخصوصية", "Proton VPN", "Proton.ProtonVPN", "Privacy-focused VPN with free tier", "خدمة VPN آمنة تركز على الخصوصية", false);
            Add("security", "🔒 Security", "🔒 الأمان والخصوصية", "VeraCrypt", "IDRIX.VeraCrypt", "Disk & container encryption tool", "تشفير الأقراص والملفات الحساسة بأعلى حماية", false);
            Add("security", "🔒 Security", "🔒 الأمان والخصوصية", "BleachBit", "BleachBit.BleachBit", "Open-source system & privacy cleaner", "تنظيف مخلفات النظام والخصوصية مفتوح المصدر", false);

            // 9. Gaming (6)
            Add("gaming", "🎮 Gaming", "🎮 الألعاب", "Steam", "Valve.Steam", "Largest PC gaming platform & store", "منصة الألعاب الأشهر ستيم", false);
            Add("gaming", "🎮 Gaming", "🎮 الألعاب", "Epic Games Launcher", "EpicGames.EpicGamesLauncher", "Epic Games store & weekly free games", "متجر إيبك جيمز للألعاب", false);
            Add("gaming", "🎮 Gaming", "🎮 الألعاب", "EA App", "ElectronicArts.EADesktop", "Electronic Arts desktop gaming launcher", "مشغّل ألعاب شركة EA الرسمي", false);
            Add("gaming", "🎮 Gaming", "🎮 الألعاب", "Ubisoft Connect", "Ubisoft.Connect", "Ubisoft PC games launcher & services", "مشغّل ألعاب يوبيسوفت الرسمي", false);
            Add("gaming", "🎮 Gaming", "🎮 الألعاب", "GOG Galaxy", "GOG.Galaxy", "DRM-free games store & unified library", "مكتبة ألعاب موحدة ومتجر GOG", false);
            Add("gaming", "🎮 Gaming", "🎮 الألعاب", "Playnite", "Playnite.Playnite", "Open-source unified launcher for all game stores", "تجميع كل ألعابك من جميع المتاجر في واجهة واحدة", false);

            // 10. Runtimes & Dev (14)
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "VC++ 2015-2022 (x64)", "Microsoft.VCRedist.2015+.x64", "Required C++ runtime for most Windows apps & games", "حزمة C++ الأساسية لتشغيل معظم البرامج بدون أخطاء DLL", true);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "VC++ 2015-2022 (x86)", "Microsoft.VCRedist.2015+.x86", "32-bit C++ runtime for legacy Windows software", "حزمة C++ 32-بت للبرامج القديمة", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", ".NET 8 Desktop Runtime", "Microsoft.DotNet.DesktopRuntime.8", "Runtime for modern WPF & WinForms .NET 8 apps", "بيئة تشغيل برامج .NET 8 الحديثة", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", ".NET 8 SDK", "Microsoft.DotNet.SDK.8", "Full .NET 8 SDK for building C# / WPF projects", "حزمة تطوير .NET 8 لبناء مشاريع C# و WPF", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "Java Runtime (JRE)", "Oracle.JavaRuntimeEnvironment", "Java runtime required for legacy web/enterprise apps", "بيئة تشغيل جافا للبرامج والأنظمة المؤسسية", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "Windows Terminal", "Microsoft.WindowsTerminal", "Modern tabbed terminal for PowerShell, CMD & WSL", "الطرفية الحديثة من مايكروسوفت بتبويبات متعددة", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "PowerShell 7", "Microsoft.PowerShell", "Modern cross-platform PowerShell 7", "إصدار PowerShell 7 الحديث والأسرع", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "Visual Studio Code", "Microsoft.VisualStudioCode", "Popular lightweight code & script editor", "محرر الأكواد الأشهر VS Code", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "Python 3.12", "Python.Python.3.12", "Python programming language & pip", "لغة بايثون للأتمتة والسكربتات", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "Node.js LTS", "OpenJS.NodeJS.LTS", "JavaScript runtime & npm package manager", "بيئة تشغيل Node.js المستقرة للمطورين", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "Git", "Git.Git", "Version control system & Git Bash", "أداة Git لإدارة المشاريع البرمجية", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "GitHub Desktop", "GitHub.GitHubDesktop", "Visual Git & GitHub desktop client", "واجهة رسومية سهلة لإدارة مشاريع GitHub", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "DBeaver Community", "DBeaver.DBeaver", "Universal database manager (SQL, MySQL, Postgres, SQLite)", "إدارة قواعد البيانات المختلفة من مكان واحد", false);
            Add("dev", "⚙ Runtimes & Dev", "⚙ حزم التشغيل والبرمجة", "WinMerge", "WinMerge.WinMerge", "Visual file & folder diff / merge tool", "مقارنة الفروقات بين الملفات والمجلدات بدقة", false);
        }

        private void BuildCategoryPills()
        {
            CategoryBar.Children.Clear();
            var cats = new (string Key, string En, string Ar)[]
            {
                ("all",      "★ All",            "★ الكل"),
                ("browsers", "🌐 Browsers",       "🌐 المتصفحات"),
                ("office",   "📄 Office & PDF",   "📄 الأوفيس وPDF"),
                ("utils",    "🛠 System & Files", "🛠 النظام والملفات"),
                ("hardware", "📊 Hardware",       "📊 الهاردوير"),
                ("itnet",    "🌐 IT & Network",   "🌐 الدعم والشبكات"),
                ("media",    "🎬 Media & Design", "🎬 الميديا والتصميم"),
                ("comms",    "💬 Comms & Cloud",  "💬 التواصل والسحابة"),
                ("security", "🔒 Security",       "🔒 الأمان"),
                ("gaming",   "🎮 Gaming",         "🎮 الألعاب"),
                ("dev",      "⚙ Runtimes & Dev",  "⚙ حزم التشغيل")
            };

            foreach (var c in cats)
            {
                string key = c.Key;
                int cnt = key == "all" ? _allApps.Count : _allApps.Count(a => a.CatKey == key);
                bool active = key == _activeCat;
                var btn = new Button
                {
                    Content = $"{(_ar ? c.Ar : c.En)} ({cnt})",
                    Style = (Style)FindResource(active ? "McPrimaryButton" : "McButton"),
                    Height = 32,
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(0, 0, 6, 6),
                    FontSize = 12
                };
                btn.Click += (s, e) =>
                {
                    _activeCat = key;
                    BuildCategoryPills();
                    ApplyFilter();
                };
                CategoryBar.Children.Add(btn);
            }
        }

        private void ApplyFilter()
        {
            string q = (FilterBox.Text ?? "").Trim().ToLowerInvariant();
            var filtered = _allApps.Where(a =>
                (_activeCat == "all" || a.CatKey == _activeCat) &&
                (string.IsNullOrEmpty(q) ||
                 a.Name.ToLowerInvariant().Contains(q) ||
                 a.Id.ToLowerInvariant().Contains(q) ||
                 a.Description.ToLowerInvariant().Contains(q))
            ).ToList();

            AppsGrid.ItemsSource = filtered;
        }

        private void UpdateSelectionCounter()
        {
            int count = _allApps.Count(a => a.IsSelected);
            SelectedCountTxt.Text = _ar ? $"المحدد: {count} برنامج" : $"{count} selected";
            InstallBtn.Content = _ar ? $"⬇ تثبيت المحدد ({count})" : $"⬇ Install Selected ({count})";
            InstallBtn.IsEnabled = count > 0;
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

        private void StarterBtn_Click(object sender, RoutedEventArgs e)
        {
            foreach (var a in _allApps)
                if (a.IsStarter) a.IsSelected = true;
            AppsGrid.Items.Refresh();
            UpdateSelectionCounter();
        }

        private void ClearBtn_Click(object sender, RoutedEventArgs e)
        {
            foreach (var a in _allApps) a.IsSelected = false;
            AppsGrid.Items.Refresh();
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

        private void InstallBtn_Click(object sender, RoutedEventArgs e)
        {
            var selected = _allApps.Where(a => a.IsSelected).ToList();
            if (selected.Count == 0) return;

            // SECURITY: IDs come from the catalog OR from winget search output; accept only real winget ID syntax
            var badIds = selected.Where(s => !SystemEngine.IsSafeWingetId(s.Id)).ToList();
            if (badIds.Count > 0)
            {
                MessageBox.Show(_ar
                    ? "تم استبعاد معرّفات غير صالحة:\n" + string.Join("\n", badIds.Select(b => b.Name))
                    : "Refusing to install packages with invalid IDs:\n" + string.Join("\n", badIds.Select(b => b.Name)),
                    "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string names = string.Join("\n• ", selected.Select(s => $"{s.Name} ({s.Id})"));
            string prompt = _ar
                ? $"سيتم تثبيت البرامج التالية بالتتابع عبر Winget ({selected.Count} برنامج):\n\n• {names}\n\nهل تريد البدء الآن؟"
                : $"Install the following {selected.Count} selected app(s) via Winget?\n\n• {names}";

            if (MessageBox.Show(prompt, "MouAla Care", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            var ps = new StringBuilder();
            ps.AppendLine($"Write-Host 'Installing {selected.Count} selected Winget package(s)...' -ForegroundColor Cyan");
            int idx = 1;
            foreach (var app in selected)
            {
                string safeId = app.Id;   // validated above
                string safeName = SystemEngine.SanitizeDisplay(app.Name);
                ps.AppendLine($"Write-Host '[{idx}/{selected.Count}] Installing {safeName} ({safeId})...' -ForegroundColor Yellow");
                ps.AppendLine($"winget install --id '{safeId}' -e --accept-package-agreements --accept-source-agreements");
                idx++;
            }
            ps.AppendLine("Write-Host 'All selected Winget installations finished!' -ForegroundColor Green");

            SystemEngine.RunPowerShell(ps.ToString(), "Winget Batch Installer");
        }
    }
}

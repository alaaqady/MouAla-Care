using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using MouAlaCare.Models;

namespace MouAlaCare.Services
{
    /// <summary>
    /// Offline, Defender-friendly, fully reversible Windows Tweaks engine inspired by Chris Titus Tech's WinUtil.
    /// Every tweak supports both Apply and Undo (Restore Windows Default) plus live state detection.
    /// </summary>
    public static class TweaksEngine
    {
        private static readonly string[] NonEssentialServices =
        {
            "DiagTrack",
            "dmwappushservice",
            "MapsBroker",
            "lfsvc",
            "RetailDemo",
            "WerSvc",
            "Fax",
            "XblAuthManager",
            "XblGameSave",
            "XboxNetApiSvc",
            "XboxGipSvc",
            "WMPNetworkSvc",
            "RemoteRegistry"
        };

        private static readonly string[] TelemetryTasks =
        {
            @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser",
            @"\Microsoft\Windows\Application Experience\ProgramDataUpdater",
            @"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator",
            @"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip",
            @"\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector"
        };

        private static void EnsureProcessSuccess((int ExitCode, string StdOut, string StdErr) result, string action)
        {
            if (result.ExitCode != 0)
            {
                string detail = string.IsNullOrWhiteSpace(result.StdErr) ? result.StdOut : result.StdErr;
                throw new InvalidOperationException($"Failed to {action} (exit code {result.ExitCode}). {detail}".Trim());
            }
        }

        public static List<TweakItem> GetCatalog(bool arabic, bool refreshStates = true)
        {
            string L(string en, string ar) => arabic ? ar : en;
            string RiskText(string r) => r switch
            {
                "danger"  => L("System", "تعديل نظام"),
                "confirm" => L("Moderate", "متوسط"),
                _         => L("Safe", "آمن")
            };

            var list = new List<TweakItem>();
            void Add(string id, string catKey, string catEn, string catAr, string nameEn, string nameAr,
                     string descEn, string descAr, string risk, bool desktop, bool laptop, bool privUi, bool explorerRestart = false)
            {
                list.Add(new TweakItem
                {
                    Id = id,
                    CatKey = catKey,
                    Category = L(catEn, catAr),
                    Name = L(nameEn, nameAr),
                    Description = L(descEn, descAr),
                    Risk = risk,
                    RiskLabel = RiskText(risk),
                    IsDesktopPreset = desktop,
                    IsLaptopPreset = laptop,
                    IsPrivacyUiPreset = privUi,
                    RequiresExplorerRestart = explorerRestart
                });
            }

            // 1. Privacy & Telemetry
            Add("telemetry", "privacy", "🔒 Privacy & Telemetry", "🔒 الخصوصية والقياس",
                "Disable Telemetry & Diagnostics", "إيقاف تتبع وقياس ويندوز (Telemetry)",
                "Sets AllowTelemetry=0, disables DiagTrack & CEIP scheduled tasks", "يضبط AllowTelemetry=0 ويوقف خدمة DiagTrack ومهام CEIP المجدولة",
                "confirm", true, true, true);

            Add("activity_history", "privacy", "🔒 Privacy & Telemetry", "🔒 الخصوصية والقياس",
                "Disable Activity History", "إيقاف سجل النشاط (Activity History)",
                "Stops Windows from collecting and syncing local activity history", "يمنع ويندوز من جمع ومزامنة سجل نشاطك اليومي",
                "safe", true, true, true);

            Add("location", "privacy", "🔒 Privacy & Telemetry", "🔒 الخصوصية والقياس",
                "Disable Location Tracking", "إيقاف تتبع الموقع الجغرافي",
                "Disables Windows location sensors and app location access", "يعطّل حساسات الموقع الجغرافي وصلاحية الوصول للموقع",
                "safe", true, false, true);

            Add("consumer_features", "privacy", "🔒 Privacy & Telemetry", "🔒 الخصوصية والقياس",
                "Disable Suggested Apps & Start Ads", "منع التطبيقات المقترحة وإعلانات ابدأ",
                "Prevents silent installation of sponsored apps and Start menu suggestions", "يمنع التثبيت التلقائي للتطبيقات الدعائية واقتراحات قائمة ابدأ",
                "safe", true, true, true);

            Add("advertising_id", "privacy", "🔒 Privacy & Telemetry", "🔒 الخصوصية والقياس",
                "Disable Advertising ID & Tailored Tips", "إيقاف معرّف الإعلانات والتجارب المخصصة",
                "Disables personalized Windows advertising ID and diagnostic tips", "يعطّل معرّف الإعلانات المخصص واقتراحات التشخيص",
                "safe", true, true, true);

            Add("copilot_recall", "privacy", "🔒 Privacy & Telemetry", "🔒 الخصوصية والقياس",
                "Disable Windows Copilot & AI Recall", "تعطيل Copilot وميزة Recall",
                "Turns off Windows Copilot policy and disables Recall AI snapshots", "يعطّل سياسة Windows Copilot وميزة لقطات Recall",
                "confirm", true, true, true, true);

            Add("bing_search", "privacy", "🔒 Privacy & Telemetry", "🔒 الخصوصية والقياس",
                "Disable Bing Web Search in Start Menu", "إيقاف بحث Bing داخل قائمة ابدأ",
                "Makes Start Menu search local-only (faster and cleaner results)", "يجعل البحث في قائمة ابدأ محلياً فقط لأداء أسرع ونتائج أدق",
                "safe", true, true, true, true);

            // 2. Performance & Services
            Add("services_manual", "perf", "⚡ Performance & Services", "⚡ الأداء والخدمات",
                "Set Non-Essential Services to Manual", "تحويل الخدمات غير الأساسية للوضع اليدوي",
                "Sets safe background services (Maps, Xbox, Fax, RetailDemo, DiagTrack) to Manual; keeps Defender, Print & Update intact",
                "يحوّل الخدمات غير الضرورية للوضع اليدوي مع الحفاظ الكامل على Defender والطباعة والتحديثات",
                "confirm", true, true, false);

            Add("gamedvr", "perf", "⚡ Performance & Services", "⚡ الأداء والخدمات",
                "Disable GameDVR & Background Capture", "إيقاف التسجيل الخلفي للألعاب (GameDVR)",
                "Disables Xbox Game Bar background screen capture to reduce GPU/CPU overhead", "يوقف التسجيل الخلفي في Game Bar لتخفيف الحمل عن المعالج وكرت الشاشة",
                "safe", true, true, false);

            Add("background_apps", "perf", "⚡ Performance & Services", "⚡ الأداء والخدمات",
                "Disable Background UWP Apps", "إيقاف تطبيقات المتجر في الخلفية",
                "Prevents unused Microsoft Store apps from running silently in the background", "يمنع تطبيقات المتجر غير المستخدمة من استهلاك الذاكرة في الخلفية",
                "safe", true, true, false);

            Add("hibernation", "perf", "⚡ Performance & Services", "⚡ الأداء والخدمات",
                "Disable Hibernation (Free C: Space)", "إيقاف السبات (Hibernation) لتوفير مساحة C:",
                "Removes hiberfil.sys via powercfg -h off (recommended for Desktops, not Laptops)", "يحذف ملف hiberfil.sys لتوفير عدة جيجابايت (موصى به للمكتبي فقط)",
                "danger", true, false, false);

            Add("ultimate_power", "perf", "⚡ Performance & Services", "⚡ الأداء والخدمات",
                "Enable Ultimate Performance Power Plan", "تفعيل خطة الأداء الأقصى (Ultimate Performance)",
                "Unlocks and activates Microsoft's hidden Ultimate Performance power scheme", "يفعّل خطة الطاقة المخفية للأداء الأقصى في ويندوز",
                "confirm", true, false, false);

            Add("prefer_ipv4", "perf", "⚡ Performance & Services", "⚡ الأداء والخدمات",
                "Prefer IPv4 over IPv6", "تفضيل IPv4 على IPv6",
                "Sets Tcpip6 DisabledComponents=0x20 so Windows prioritizes IPv4 without breaking IPv6", "يجعل ويندوز يفضّل IPv4 مع إبقاء IPv6 صالحاً للنظام",
                "confirm", false, false, false);

            // 3. Windows 11 UI & Explorer
            Add("classic_context", "ui", "🎨 Windows UI & Explorer", "🎨 واجهة ويندوز والمستكشف",
                "Classic Right-Click Context Menu (Win 11)", "قائمة الزر الأيمن الكلاسيكية (ويندوز 11)",
                "Restores the full Windows 10 right-click menu directly without clicking 'Show more options'", "يعيد قائمة الزر الأيمن الكاملة مباشرة بدون الحاجة لـ Show more options",
                "safe", true, true, true, true);

            Add("show_ext", "ui", "🎨 Windows UI & Explorer", "🎨 واجهة ويندوز والمستكشف",
                "Show File Extensions", "إظهار امتدادات الملفات",
                "Displays .exe, .docx, .pdf extensions in File Explorer for security and clarity", "يُظهر امتدادات الملفات مثل .exe و .pdf في مستكشف الملفات",
                "safe", true, true, true, true);

            Add("show_hidden", "ui", "🎨 Windows UI & Explorer", "🎨 واجهة ويندوز والمستكشف",
                "Show Hidden Files & Folders", "إظهار الملفات والمجلدات المخفية",
                "Shows hidden files and AppData folders in File Explorer", "يُظهر الملفات والمجلدات المخفية في المستكشف",
                "safe", false, false, false, true);

            Add("end_task_bar", "ui", "🎨 Windows UI & Explorer", "🎨 واجهة ويندوز والمستكشف",
                "Enable 'End Task' in Taskbar Right-Click", "إظهار 'إنهاء المهمة' في شريط المهام (Win 11)",
                "Adds an instant 'End Task' option when right-clicking any app icon on the taskbar", "يضيف خيار إنهاء المهمة فوراً عند النقر بالزر الأيمن على أي تطبيق بشريط المهام",
                "safe", true, true, true);

            Add("taskbar_left", "ui", "🎨 Windows UI & Explorer", "🎨 واجهة ويندوز والمستكشف",
                "Align Taskbar to Left (Win 11)", "محاذاة شريط المهام لليسار (ويندوز 11)",
                "Moves Start button and taskbar icons to the classic left alignment", "ينقل زر ابدأ وأيقونات شريط المهام إلى اليسار",
                "safe", false, false, false);

            Add("dark_mode", "ui", "🎨 Windows UI & Explorer", "🎨 واجهة ويندوز والمستكشف",
                "Enable Windows Dark Mode", "تفعيل الوضع الداكن لويندوز والتطبيقات",
                "Switches both Windows system UI and apps to Dark Mode", "يحوّل واجهة ويندوز والتطبيقات إلى الوضع الداكن",
                "safe", false, false, false);

            // 4. Input & System QoL
            Add("sticky_keys", "system", "🛠 System & Input", "🛠 التحكم والنظام",
                "Disable Sticky Keys Popup (5x Shift)", "إيقاف نافذة Sticky Keys المزعجة",
                "Prevents the Sticky Keys prompt when pressing Shift 5 times", "يمنع ظهور نافذة Sticky Keys عند الضغط على Shift 5 مرات",
                "safe", true, true, true);

            Add("mouse_accel", "system", "🛠 System & Input", "🛠 التحكم والنظام",
                "Disable Mouse Acceleration", "إيقاف تسريع الماوس (دقة المؤشر)",
                "Turns off 'Enhance pointer precision' for consistent 1:1 mouse movement", "يعطّل تسريع المؤشر لحركة ماوس دقيقة وثابتة",
                "safe", false, false, false);

            Add("numlock_boot", "system", "🛠 System & Input", "🛠 التحكم والنظام",
                "Enable NumLock on Startup", "تفعيل NumLock تلقائياً عند الإقلاع",
                "Turns NumLock ON automatically on the Windows login screen", "يفعّل زر NumLock تلقائياً في شاشة تسجيل الدخول",
                "safe", true, false, false);

            Add("verbose_logon", "system", "🛠 System & Input", "🛠 التحكم والنظام",
                "Enable Detailed Startup/Shutdown Status", "إظهار تفاصيل التشغيل والإغلاق (Verbose)",
                "Shows exact service/policy messages during Windows boot and shutdown (great for IT diagnostics)", "يعرض تفاصيل الخدمات والسياسات أثناء الإقلاع والإغلاق (مفيد جداً للدعم الفني)",
                "safe", false, false, false);

            if (refreshStates)
            {
                RefreshStates(list, arabic);
            }
            else
            {
                string checking = arabic ? "جاري الفحص..." : "Checking...";
                foreach (var item in list) item.StatusText = checking;
            }
            return list;
        }

        public static void RefreshStates(List<TweakItem> items, bool arabic)
        {
            foreach (var item in items)
            {
                bool applied = IsTweakApplied(item.Id);
                item.IsApplied = applied;
                item.StatusText = applied
                    ? (arabic ? "✔ مفعّل" : "✔ Applied")
                    : (arabic ? "افتراضي" : "Default");
            }
        }

        public static bool IsTweakApplied(string id)
        {
            try
            {
                switch (id)
                {
                    case "telemetry":
                        return ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry") == 0;
                    case "activity_history":
                        return ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities") == 0;
                    case "location":
                        return ReadDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}", "SensorPermissionState") == 0;
                    case "consumer_features":
                        return ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures") == 1;
                    case "advertising_id":
                        return ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled") == 0;
                    case "copilot_recall":
                        return ReadDword(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot") == 1;
                    case "bing_search":
                        return ReadDword(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions") == 1;
                    case "services_manual":
                        return ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\MapsBroker", "Start") >= 3
                            && ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\RetailDemo", "Start") >= 3;
                    case "gamedvr":
                        return ReadDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled") == 0;
                    case "background_apps":
                        return ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled") == 1;
                    case "hibernation":
                        return ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled") == 0;
                    case "ultimate_power":
                    {
                        var res = SystemEngine.RunHiddenArgs("powercfg.exe", new[] { "/getactivescheme" }, 5000);
                        return (res.StdOut ?? "").IndexOf("Ultimate Performance", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                    case "prefer_ipv4":
                        return ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents") == 32;
                    case "classic_context":
                        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"))
                            return k != null;
                    case "show_ext":
                        return ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt") == 0;
                    case "show_hidden":
                        return ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden") == 1;
                    case "end_task_bar":
                        return ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings", "TaskbarEndTask") == 1;
                    case "taskbar_left":
                        return ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl") == 0;
                    case "dark_mode":
                        return ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme") == 0;
                    case "sticky_keys":
                        return string.Equals(ReadString(Registry.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags"), "506", StringComparison.Ordinal);
                    case "mouse_accel":
                        return string.Equals(ReadString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseSpeed"), "0", StringComparison.Ordinal);
                    case "numlock_boot":
                    {
                        string v = ReadString(Registry.Users, @".DEFAULT\Control Panel\Keyboard", "InitialKeyboardIndicators");
                        return string.Equals(v, "2147483650", StringComparison.Ordinal) || string.Equals(v, "2", StringComparison.Ordinal);
                    }
                    case "verbose_logon":
                        return ReadDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "VerboseStatus") == 1;
                    default:
                        return false;
                }
            }
            catch { return false; }
        }

        public static (bool Success, string Message) ApplyTweak(string id, bool arabic)
        {
            try
            {
                switch (id)
                {
                    case "telemetry":
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0);
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", 0);
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications", 1);
                        EnsureProcessSuccess(SystemEngine.RunHiddenArgs("sc.exe", new[] { "config", "DiagTrack", "start=", "disabled" }, 8000), "configure DiagTrack");
                        SystemEngine.RunHiddenArgs("sc.exe", new[] { "stop", "DiagTrack" }, 8000);
                        EnsureProcessSuccess(SystemEngine.RunHiddenArgs("sc.exe", new[] { "config", "dmwappushservice", "start=", "disabled" }, 8000), "configure dmwappushservice");
                        foreach (var task in TelemetryTasks)
                            SystemEngine.RunHiddenArgs("schtasks.exe", new[] { "/Change", "/TN", task, "/Disable" }, 5000);
                        break;

                    case "activity_history":
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", 0);
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0);
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0);
                        break;

                    case "location":
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}", "SensorPermissionState", 0);
                        SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\lfsvc\Service\Configuration", "Status", 0);
                        SetString(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", "Deny");
                        break;

                    case "consumer_features":
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "ContentDeliveryAllowed", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0);
                        break;

                    case "advertising_id":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0);
                        break;

                    case "copilot_recall":
                        SetDword(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                        SetDword(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1);
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1);
                        break;

                    case "bing_search":
                        SetDword(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0);
                        break;

                    case "services_manual":
                        BackupNonEssentialServicesIfNeeded();
                        foreach (var svc in NonEssentialServices)
                            SystemEngine.RunHiddenArgs("sc.exe", new[] { "config", svc, "start=", "demand" }, 5000);
                        break;

                    case "gamedvr":
                        SetDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0);
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0);
                        break;

                    case "background_apps":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0);
                        break;

                    case "hibernation":
                        EnsureProcessSuccess(SystemEngine.RunHiddenArgs("powercfg.exe", new[] { "-h", "off" }, 10000), "disable hibernation");
                        break;

                    case "ultimate_power":
                    {
                        var dup = SystemEngine.RunHiddenArgs("powercfg.exe", new[] { "-duplicatescheme", "e9a42b02-d5df-448d-aa00-03f14749eb61" }, 10000);
                        EnsureProcessSuccess(dup, "create Ultimate Performance scheme");
                        // Extract GUID from output or fallback to known GUID
                        var match = System.Text.RegularExpressions.Regex.Match(dup.StdOut ?? "", @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                        string guid = match.Success ? match.Value : "e9a42b02-d5df-448d-aa00-03f14749eb61";
                        EnsureProcessSuccess(SystemEngine.RunHiddenArgs("powercfg.exe", new[] { "-setactive", guid }, 8000), "activate Ultimate Performance");
                        break;
                    }

                    case "prefer_ipv4":
                        SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", 32);
                        break;

                    case "classic_context":
                        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"))
                            k?.SetValue("", "", RegistryValueKind.String);
                        break;

                    case "show_ext":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0);
                        break;

                    case "show_hidden":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 1);
                        break;

                    case "end_task_bar":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings", "TaskbarEndTask", 1);
                        break;

                    case "taskbar_left":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl", 0);
                        break;

                    case "dark_mode":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
                        break;

                    case "sticky_keys":
                        SetString(Registry.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags", "506");
                        break;

                    case "mouse_accel":
                        SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "0");
                        SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", "0");
                        SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", "0");
                        break;

                    case "numlock_boot":
                        SetString(Registry.Users, @".DEFAULT\Control Panel\Keyboard", "InitialKeyboardIndicators", "2147483650");
                        break;

                    case "verbose_logon":
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "VerboseStatus", 1);
                        break;

                    default:
                        return (false, arabic ? "تحسين غير معروف." : "Unknown tweak.");
                }
                return (true, "OK");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static (bool Success, string Message) UndoTweak(string id, bool arabic)
        {
            try
            {
                switch (id)
                {
                    case "telemetry":
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry");
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry");
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications");
                        EnsureProcessSuccess(SystemEngine.RunHiddenArgs("sc.exe", new[] { "config", "DiagTrack", "start=", "auto" }, 8000), "restore DiagTrack");
                        EnsureProcessSuccess(SystemEngine.RunHiddenArgs("sc.exe", new[] { "config", "dmwappushservice", "start=", "demand" }, 8000), "restore dmwappushservice");
                        foreach (var task in TelemetryTasks)
                            SystemEngine.RunHiddenArgs("schtasks.exe", new[] { "/Change", "/TN", task, "/Enable" }, 5000);
                        break;

                    case "activity_history":
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed");
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities");
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities");
                        break;

                    case "location":
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}", "SensorPermissionState", 1);
                        SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\lfsvc\Service\Configuration", "Status", 1);
                        SetString(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", "Allow");
                        break;

                    case "consumer_features":
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures");
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "ContentDeliveryAllowed", 1);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 1);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 1);
                        break;

                    case "advertising_id":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 1);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 1);
                        break;

                    case "copilot_recall":
                        DeleteValue(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                        DeleteValue(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis");
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis");
                        break;

                    case "bing_search":
                        DeleteValue(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions");
                        DeleteValue(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled");
                        break;

                    case "services_manual":
                        RestoreNonEssentialServices();
                        break;

                    case "gamedvr":
                        SetDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 1);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 1);
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR");
                        break;

                    case "background_apps":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 1);
                        break;

                    case "hibernation":
                        EnsureProcessSuccess(SystemEngine.RunHiddenArgs("powercfg.exe", new[] { "-h", "on" }, 10000), "enable hibernation");
                        break;

                    case "ultimate_power":
                        // Balanced plan standard GUID
                        EnsureProcessSuccess(SystemEngine.RunHiddenArgs("powercfg.exe", new[] { "-setactive", "381b4222-f694-41f0-9685-ff5bb260df2e" }, 8000), "restore Balanced power plan");
                        break;

                    case "prefer_ipv4":
                        DeleteValue(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents");
                        break;

                    case "classic_context":
                        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", false); } catch { }
                        break;

                    case "show_ext":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 1);
                        break;

                    case "show_hidden":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 2);
                        break;

                    case "end_task_bar":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings", "TaskbarEndTask", 0);
                        break;

                    case "taskbar_left":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl", 1);
                        break;

                    case "dark_mode":
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 1);
                        break;

                    case "sticky_keys":
                        SetString(Registry.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags", "510");
                        break;

                    case "mouse_accel":
                        SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "1");
                        SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", "6");
                        SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", "10");
                        break;

                    case "numlock_boot":
                        SetString(Registry.Users, @".DEFAULT\Control Panel\Keyboard", "InitialKeyboardIndicators", "2147483648");
                        break;

                    case "verbose_logon":
                        DeleteValue(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "VerboseStatus");
                        break;

                    default:
                        return (false, arabic ? "تحسين غير معروف." : "Unknown tweak.");
                }
                return (true, "OK");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        private static int? ReadDword(RegistryKey root, string subKey, string name)
        {
            using (var k = root.OpenSubKey(subKey))
            {
                var v = k?.GetValue(name);
                return v != null ? Convert.ToInt32(v) : (int?)null;
            }
        }

        private static string ReadString(RegistryKey root, string subKey, string name)
        {
            using (var k = root.OpenSubKey(subKey))
                return k?.GetValue(name)?.ToString();
        }

        private static void SetDword(RegistryKey root, string subKey, string name, int value)
        {
            using (var k = root.CreateSubKey(subKey))
                k?.SetValue(name, value, RegistryValueKind.DWord);
        }

        private static void SetString(RegistryKey root, string subKey, string name, string value)
        {
            using (var k = root.CreateSubKey(subKey))
                k?.SetValue(name, value, RegistryValueKind.String);
        }

        private static readonly Dictionary<string, string> DefaultServiceStartModes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["DiagTrack"]        = "auto",
            ["dmwappushservice"] = "demand",
            ["MapsBroker"]       = "delayed-auto",
            ["lfsvc"]            = "demand",
            ["RetailDemo"]       = "demand",
            ["WerSvc"]           = "demand",
            ["Fax"]              = "demand",
            ["XblAuthManager"]   = "demand",
            ["XblGameSave"]      = "demand",
            ["XboxNetApiSvc"]    = "demand",
            ["XboxGipSvc"]       = "demand",
            ["WMPNetworkSvc"]    = "demand",
            ["RemoteRegistry"]   = "disabled"
        };

        private static readonly HashSet<string> AllowedServiceStartModes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "auto",
            "delayed-auto",
            "demand",
            "disabled"
        };

        // SECURITY (v9.4.0): Prevent sc.exe argument injection (e.g. injected binPath=) from tampered backup files
        public static bool IsAllowedServiceStartMode(string mode)
        {
            return !string.IsNullOrWhiteSpace(mode) && AllowedServiceStartModes.Contains(mode.Trim());
        }

        private static string GetServicesBackupPath() => Path.Combine(SystemEngine.GetProtectedDirectory(), "services_backup.json");

        private static void BackupNonEssentialServicesIfNeeded()
        {
            try
            {
                string path = GetServicesBackupPath();
                if (File.Exists(path)) return;
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var svc in NonEssentialServices)
                {
                    int? start = ReadDword(Registry.LocalMachine, $@"SYSTEM\CurrentControlSet\Services\{svc}", "Start");
                    int? delayed = ReadDword(Registry.LocalMachine, $@"SYSTEM\CurrentControlSet\Services\{svc}", "DelayedAutostart");
                    if (!start.HasValue) continue;
                    string mode = start.Value switch
                    {
                        2 => delayed == 1 ? "delayed-auto" : "auto",
                        3 => "demand",
                        4 => "disabled",
                        _ => "demand"
                    };
                    map[svc] = mode;
                }
                if (map.Count > 0)
                    File.WriteAllText(path, JsonSerializer.Serialize(map, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }

        private static void RestoreNonEssentialServices()
        {
            Dictionary<string, string> saved = null;
            try
            {
                string path = GetServicesBackupPath();
                if (!File.Exists(path))
                {
                    // Legacy fallback (read-only) — every value is still strictly allowlist-validated below
                    string legacy = Path.Combine(SystemEngine.GetDataDirectory(), "services_backup.json");
                    if (File.Exists(legacy) && !SystemEngine.IsReparsePoint(legacy)) path = legacy;
                }
                if (File.Exists(path) && !SystemEngine.IsReparsePoint(path))
                    saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
            }
            catch { }

            foreach (var svc in NonEssentialServices)
            {
                if (!ItEngineerEngine.IsSafeServiceName(svc)) continue;

                string mode = null;
                if (saved != null && saved.TryGetValue(svc, out var orig) && IsAllowedServiceStartMode(orig))
                    mode = orig.Trim().ToLowerInvariant();
                else if (DefaultServiceStartModes.TryGetValue(svc, out var def) && IsAllowedServiceStartMode(def))
                    mode = def;
                else
                    mode = "demand";

                SystemEngine.RunHiddenArgs("sc.exe", new[] { "config", svc, "start=", mode }, 5000);
            }
        }

        private static void DeleteValue(RegistryKey root, string subKey, string name)
        {
            using (var k = root.OpenSubKey(subKey, true))
                k?.DeleteValue(name, false);
        }
    }
}

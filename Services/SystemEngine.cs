using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;
using MouAlaCare.Models;

namespace MouAlaCare.Services
{
    public static class SystemEngine
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME { public uint Low; public uint High; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        private const uint ES_CONTINUOUS = 0x80000000;
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;
        private const uint ES_DISPLAY_REQUIRED = 0x00000002;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SetThreadExecutionState(uint esFlags);

        private static ulong _prevIdle, _prevKernel, _prevUser;
        private static string _cachedCpuName, _cachedGpuName, _cachedOs, _cachedBoard;
        private static bool _staticLoaded;
        private static readonly object _staticLock = new object();

        public static bool SetCoffeeAwake(bool enable)
        {
            uint flags = enable
                ? (ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED)
                : ES_CONTINUOUS;
            return SetThreadExecutionState(flags) != 0;
        }

        private static ulong ToUInt64(FILETIME ft) => ((ulong)ft.High << 32) | ft.Low;

        public static string GetDataDirectory()
        {
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MouAlaCare");
            Directory.CreateDirectory(d);
            return d;
        }

        public static string GetReportsDirectory()
        {
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MouAlaCare");
            Directory.CreateDirectory(d);
            return d;
        }

        public static AppSettings LoadSettings()
        {
            try
            {
                string p = Path.Combine(GetDataDirectory(), "settings.json");
                if (!File.Exists(p))
                {
                    // Migrate settings seamlessly from legacy folder if present
                    string legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VortexFix", "settings.json");
                    if (File.Exists(legacy)) p = legacy;
                }
                if (File.Exists(p))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(p, Encoding.UTF8));
                    if (s != null) return s;
                }
            }
            catch { }
            return new AppSettings();
        }

        public static void SaveSettings(AppSettings settings)
        {
            try
            {
                string p = Path.Combine(GetDataDirectory(), "settings.json");
                string tmp = p + ".tmp";
                string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(tmp, json, Encoding.UTF8);
                File.Move(tmp, p, true);
            }
            catch { }
        }

        private static void EnsureStaticHardwareInfo()
        {
            if (_staticLoaded) return;
            lock (_staticLock)
            {
                if (_staticLoaded) return;
                _cachedCpuName = QueryFirstWmi("Win32_Processor", "Name") ?? "Processor";
                _cachedGpuName = QueryFirstWmi("Win32_VideoController", "Name") ?? "Graphics Adapter";
                _cachedOs = QueryFirstWmi("Win32_OperatingSystem", "Caption") ?? Environment.OSVersion.VersionString;
                string mfg = QueryFirstWmi("Win32_BaseBoard", "Manufacturer") ?? "";
                string prod = QueryFirstWmi("Win32_BaseBoard", "Product") ?? "";
                _cachedBoard = (mfg + " " + prod).Trim();
                if (string.IsNullOrWhiteSpace(_cachedBoard)) _cachedBoard = "Motherboard";
                _staticLoaded = true;
            }
        }

        public static string QueryFirstWmi(string wmiClass, string prop, string ns = @"root\cimv2")
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(ns, "SELECT " + prop + " FROM " + wmiClass))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        var val = obj[prop];
                        if (val != null) return val.ToString().Trim();
                    }
                }
            }
            catch { }
            return null;
        }

        public static double ReadCpuUsagePercent()
        {
            if (!GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user)) return 0;
            ulong i = ToUInt64(idle), k = ToUInt64(kernel), u = ToUInt64(user);
            if (_prevKernel == 0 && _prevUser == 0)
            {
                _prevIdle = i; _prevKernel = k; _prevUser = u;
                return 0;
            }
            ulong id = i - _prevIdle;
            ulong kd = k - _prevKernel;
            ulong ud = u - _prevUser;
            _prevIdle = i; _prevKernel = k; _prevUser = u;
            ulong total = kd + ud;
            if (total == 0) return 0;
            double pct = (1.0 - (double)id / total) * 100.0;
            return Math.Max(0, Math.Min(100, pct));
        }

        public static HardwareSnapshot SampleHardware()
        {
            EnsureStaticHardwareInfo();
            var snap = new HardwareSnapshot
            {
                CpuName = _cachedCpuName,
                GpuName = _cachedGpuName,
                OsCaption = _cachedOs,
                BoardName = _cachedBoard,
                CpuLoad = ReadCpuUsagePercent()
            };

            var mem = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(mem))
            {
                snap.RamTotalGB = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                double availGB = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                snap.RamUsedGB = Math.Max(0, snap.RamTotalGB - availGB);
                snap.RamPercent = mem.dwMemoryLoad;
            }

            try
            {
                string sysDrive = Path.GetPathRoot(Environment.SystemDirectory);
                var di = new DriveInfo(sysDrive);
                if (di.IsReady && di.TotalSize > 0)
                {
                    snap.DriveName = string.IsNullOrWhiteSpace(di.VolumeLabel)
                        ? ("Local Disk (" + di.Name.TrimEnd('\\') + ")")
                        : (di.VolumeLabel + " (" + di.Name.TrimEnd('\\') + ")");
                    snap.DriveTotalGB = di.TotalSize / (1024.0 * 1024.0 * 1024.0);
                    snap.DriveFreeGB = di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                    snap.DrivePercent = ((snap.DriveTotalGB - snap.DriveFreeGB) / snap.DriveTotalGB) * 100.0;
                }
            }
            catch { }

            TimeSpan up = TimeSpan.FromMilliseconds(Environment.TickCount64);
            snap.UptimeText = $"{up.Days}d {up.Hours}h {up.Minutes}m";
            return snap;
        }

        public static (int Score, List<HealthFinding> Findings) RunHealthAudit(bool arabic)
        {
            int score = 100;
            var list = new List<HealthFinding>();
            var snap = SampleHardware();

            if (snap.DrivePercent >= 92)
            {
                score -= 22;
                list.Add(new HealthFinding
                {
                    Level = "CRITICAL",
                    Title = arabic ? "مساحة قرص النظام شبه ممتلئة" : "System drive critically full",
                    Detail = $"{snap.DriveFreeGB:N1} GB free ({snap.DrivePercent:N0}% used)",
                    FixKey = "cleanup",
                    ActionLabel = arabic ? "تنظيف المؤقتات" : "Clean Temp"
                });
            }
            else if (snap.DrivePercent >= 82)
            {
                score -= 10;
                list.Add(new HealthFinding
                {
                    Level = "WARNING",
                    Title = arabic ? "مساحة قرص النظام منخفضة" : "System drive space is low",
                    Detail = $"{snap.DriveFreeGB:N1} GB free ({snap.DrivePercent:N0}% used)",
                    FixKey = "cleanup",
                    ActionLabel = arabic ? "تنظيف المؤقتات" : "Clean Temp"
                });
            }
            else
            {
                list.Add(new HealthFinding
                {
                    Level = "OK",
                    Title = arabic ? "مساحة قرص النظام سليمة" : "System drive space healthy",
                    Detail = $"{snap.DriveFreeGB:N1} GB free",
                    FixKey = "",
                    ActionLabel = arabic ? "سليم" : "Healthy"
                });
            }

            if (snap.RamPercent >= 85)
            {
                score -= 12;
                list.Add(new HealthFinding
                {
                    Level = "WARNING",
                    Title = arabic ? "ضغط مرتفع على الذاكرة RAM" : "High RAM utilization",
                    Detail = $"{snap.RamPercent:N0}% used ({snap.RamUsedGB:N1}/{snap.RamTotalGB:N1} GB)",
                    FixKey = "processes",
                    ActionLabel = arabic ? "فحص العمليات" : "Inspect Processes"
                });
            }
            else
            {
                list.Add(new HealthFinding
                {
                    Level = "OK",
                    Title = arabic ? "استهلاك الرام ضمن الطبيعي" : "Memory load is normal",
                    Detail = $"{snap.RamPercent:N0}% used ({snap.RamUsedGB:N1}/{snap.RamTotalGB:N1} GB)",
                    FixKey = "",
                    ActionLabel = arabic ? "سليم" : "Healthy"
                });
            }

            bool rebootPending = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") != null
                              || Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") != null;
            if (rebootPending)
            {
                score -= 6;
                list.Add(new HealthFinding
                {
                    Level = "WARNING",
                    Title = arabic ? "إعادة تشغيل معلّقة لإكمال التحديثات" : "System restart pending for updates",
                    Detail = arabic ? "أعد التشغيل لتطبيق التحديثات المعلّقة" : "Restart PC to complete pending updates",
                    FixKey = "reboot",
                    ActionLabel = arabic ? "إعادة التشغيل" : "Restart PC"
                });
            }

            try
            {
                int badCount = 0;
                using (var s = new ManagementObjectSearcher("SELECT ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        int code = Convert.ToInt32(o["ConfigManagerErrorCode"]);
                        if (code != 22 && code != 45) badCount++;
                    }
                }
                if (badCount > 0)
                {
                    score -= Math.Min(15, badCount * 5);
                    list.Add(new HealthFinding
                    {
                        Level = "WARNING",
                        Title = arabic ? $"يوجد {badCount} جهاز به خطأ تعريف" : $"{badCount} device(s) report driver errors",
                        Detail = arabic ? "راجع تبويب التعريفات" : "Review in Drivers tab",
                        FixKey = "drivers",
                        ActionLabel = arabic ? "فحص التعريفات" : "Inspect Drivers"
                    });
                }
                else
                {
                    list.Add(new HealthFinding
                    {
                        Level = "OK",
                        Title = arabic ? "جميع تعريفات الأجهزة تعمل بدون أخطاء" : "All PnP devices report working status",
                        Detail = "ConfigManagerErrorCode = 0",
                        FixKey = "",
                        ActionLabel = arabic ? "سليم" : "Healthy"
                    });
                }
            }
            catch { }

            MaintenanceEngine.AppendSmartHealthFindings(ref score, list, arabic);
            return (Math.Max(0, score), list);
        }

        public static List<StartupAppRow> GetStartupApps(bool arabic)
        {
            var list = new List<StartupAppRow>();
            void ReadHive(RegistryKey root, string runSub, string approvedSub, bool isHkcu)
            {
                try
                {
                    using var rk = root.OpenSubKey(runSub);
                    if (rk == null) return;
                    using var ak = root.OpenSubKey(approvedSub);
                    foreach (string name in rk.GetValueNames())
                    {
                        bool dis = false;
                        if (ak?.GetValue(name) is byte[] b && b.Length > 0 && (b[0] & 1) == 1) dis = true;
                        list.Add(new StartupAppRow
                        {
                            Name = name,
                            Command = rk.GetValue(name)?.ToString() ?? "",
                            Scope = isHkcu ? (arabic ? "المستخدم الحالي" : "Current User") : (arabic ? "كل المستخدمين" : "All Users"),
                            State = dis ? (arabic ? "متوقف" : "Disabled") : (arabic ? "مفعّل" : "Enabled"),
                            IsHkcu = isHkcu,
                            IsDisabled = dis
                        });
                    }
                }
                catch { }
            }
            ReadHive(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true);
            ReadHive(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", false);
            return list;
        }

        public static void SetStartupAppDisabled(StartupAppRow item, bool disable)
        {
            RegistryKey root = item.IsHkcu ? Registry.CurrentUser : Registry.LocalMachine;
            using var ak = root.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            byte[] data = new byte[12];
            data[0] = (byte)(disable ? 3 : 2);
            ak.SetValue(item.Name, data, RegistryValueKind.Binary);
        }

        public static List<ProcessRow> GetTopProcesses()
        {
            var list = new List<ProcessRow>();
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == 0) continue;
                    list.Add(new ProcessRow
                    {
                        Pid = p.Id,
                        Name = p.ProcessName,
                        MemoryMB = p.WorkingSet64 / (1024.0 * 1024.0),
                        Threads = p.Threads.Count
                    });
                }
                catch { }
            }
            return list.OrderByDescending(x => x.MemoryMB).Take(80).ToList();
        }

        public static List<ServiceRow> GetServices()
        {
            var list = new List<ServiceRow>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, DisplayName, State, StartMode FROM Win32_Service"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        list.Add(new ServiceRow
                        {
                            Name = o["Name"]?.ToString() ?? "",
                            DisplayName = o["DisplayName"]?.ToString() ?? "",
                            State = o["State"]?.ToString() ?? "",
                            StartMode = o["StartMode"]?.ToString() ?? ""
                        });
                    }
                }
            }
            catch { }
            return list.OrderByDescending(x => x.State == "Running").ThenBy(x => x.DisplayName).ToList();
        }

        public static List<DriverRow> GetDrivers()
        {
            var list = new List<DriverRow>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT DeviceName, DriverProviderName, DriverVersion, DriverDate, InfName, IsSigned FROM Win32_PnPSignedDriver"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = o["DeviceName"]?.ToString();
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        string rawDate = o["DriverDate"]?.ToString() ?? "";
                        string dt = rawDate.Length >= 8 ? rawDate.Substring(0, 4) + "-" + rawDate.Substring(4, 2) + "-" + rawDate.Substring(6, 2) : "";
                        bool signed = o["IsSigned"] != null && Convert.ToBoolean(o["IsSigned"]);
                        list.Add(new DriverRow
                        {
                            Device = name,
                            Status = signed ? "Signed" : "Unsigned/Unknown",
                            Provider = o["DriverProviderName"]?.ToString() ?? "",
                            Version = o["DriverVersion"]?.ToString() ?? "",
                            Date = dt,
                            Inf = o["InfName"]?.ToString() ?? ""
                        });
                    }
                }
            }
            catch { }
            return list.OrderBy(x => x.Device).ToList();
        }

        public static List<AdapterRow> GetNetworkAdapters()
        {
            var list = new List<AdapterRow>();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var ipv4 = nic.GetIPProperties().UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.Address.ToString() ?? "-";
                string speed = nic.Speed > 0 ? (nic.Speed / 1_000_000) + " Mbps" : "-";
                byte[] macBytes = nic.GetPhysicalAddress().GetAddressBytes();
                string mac = macBytes.Length > 0 ? string.Join(":", macBytes.Select(b => b.ToString("X2"))) : "-";
                list.Add(new AdapterRow
                {
                    Name = nic.Name,
                    Status = nic.OperationalStatus.ToString(),
                    Speed = speed,
                    IPv4 = ipv4,
                    Mac = mac
                });
            }
            return list;
        }

        public static LicenseInfo GetLicenseInfo()
        {
            var info = new LicenseInfo
            {
                WindowsEdition = QueryFirstWmi("Win32_OperatingSystem", "Caption") ?? "Windows",
                OemKey = QueryFirstWmi("SoftwareLicensingService", "OA3xOriginalProductKey") ?? ""
            };
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, LicenseStatus, PartialProductKey FROM SoftwareLicensingProduct WHERE PartialProductKey IS NOT NULL"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string n = o["Name"]?.ToString() ?? "";
                        if (n.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            int st = o["LicenseStatus"] != null ? Convert.ToInt32(o["LicenseStatus"]) : 0;
                            info.WindowsStatus = st == 1 ? "Licensed (Activated)" : ("Status Code: " + st);
                            info.PartialKey = o["PartialProductKey"]?.ToString() ?? "N/A";
                            break;
                        }
                    }
                }
            }
            catch { }
            return info;
        }

        public static string RunQuickPing(string host)
        {
            if (!ItEngineerEngine.IsValidHostOrIp(host))
                return "Invalid hostname or IP address.";

            var sb = new StringBuilder();
            using (var ping = new Ping())
            {
                var times = new List<long>();
                int lost = 0;
                for (int i = 1; i <= 4; i++)
                {
                    try
                    {
                        var r = ping.Send(host, 1200);
                        if (r.Status == IPStatus.Success)
                        {
                            times.Add(r.RoundtripTime);
                            sb.AppendLine($"Reply from {r.Address}: time={r.RoundtripTime} ms TTL={r.Options?.Ttl}");
                        }
                        else { lost++; sb.AppendLine($"Sample {i}: {r.Status}"); }
                    }
                    catch (Exception ex) { lost++; sb.AppendLine($"Sample {i}: {ex.Message}"); }
                }
                if (times.Count > 0)
                    sb.AppendLine($"Summary: min={times.Min()}ms | avg={times.Average():N1}ms | max={times.Max()}ms | loss={lost}/4");
            }
            return sb.ToString();
        }

        public static List<CleanupCategory> CreateCleanupCategories()
        {
            string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string wd = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return new List<CleanupCategory>
            {
                new CleanupCategory { Key = "utemp", NameEn = "User Temporary Files (%TEMP%)", NameAr = "ملفات المستخدم المؤقتة (%TEMP%)", Paths = new[] { Path.GetTempPath() }, IsChecked = true },
                new CleanupCategory { Key = "wtemp", NameEn = "Windows Temp Folder", NameAr = "ملفات ويندوز المؤقتة (Windows\\Temp)", Paths = new[] { Path.Combine(wd, "Temp") }, IsChecked = true },
                new CleanupCategory { Key = "shader", NameEn = "DirectX & GPU Shader Cache", NameAr = "ذاكرة الشيدر للكروت (Shader Cache)", Paths = new[] { Path.Combine(la, "D3DSCache"), Path.Combine(la, @"NVIDIA\DXCache"), Path.Combine(la, @"NVIDIA\GLCache"), Path.Combine(la, @"AMD\DxCache") }, IsChecked = true },
                new CleanupCategory { Key = "thumb", NameEn = "Explorer Thumbnail Cache", NameAr = "ذاكرة الصور المصغّرة (Thumbnails)", Paths = new[] { Path.Combine(la, @"Microsoft\Windows\Explorer") }, Filter = "thumbcache_*.db", IsChecked = true },
                new CleanupCategory { Key = "wer", NameEn = "Windows Error Reporting (WER)", NameAr = "تقارير أخطاء ويندوز (WER)", Paths = new[] { Path.Combine(pd, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(pd, @"Microsoft\Windows\WER\ReportQueue") }, IsChecked = true },
                new CleanupCategory { Key = "edge", NameEn = "Microsoft Edge Cache", NameAr = "ذاكرة متصفح Edge المؤقتة", Paths = new[] { Path.Combine(la, @"Microsoft\Edge\User Data\Default\Cache\Cache_Data") }, IsChecked = false },
                new CleanupCategory { Key = "chrome", NameEn = "Google Chrome Cache", NameAr = "ذاكرة متصفح Chrome المؤقتة", Paths = new[] { Path.Combine(la, @"Google\Chrome\User Data\Default\Cache\Cache_Data") }, IsChecked = false },
                new CleanupCategory { Key = "recycle", NameEn = "Recycle Bin (All Drives)", NameAr = "سلة المحذوفات (جميع الأقراص)", Paths = Array.Empty<string>(), IsRecycleBin = true, IsChecked = false }
            };
        }

        public static string FormatBytes(double bytes)
        {
            if (bytes >= 1099511627776.0) return (bytes / 1099511627776.0).ToString("N2") + " TB";
            if (bytes >= 1073741824.0) return (bytes / 1073741824.0).ToString("N2") + " GB";
            if (bytes >= 1048576.0) return (bytes / 1048576.0).ToString("N1") + " MB";
            if (bytes >= 1024.0) return (bytes / 1024.0).ToString("N0") + " KB";
            return bytes.ToString("N0") + " B";
        }

        public static double MeasureCategoryBytes(CleanupCategory cat)
        {
            if (cat.IsRecycleBin)
            {
                double total = 0;
                foreach (var di in DriveInfo.GetDrives())
                {
                    if (!di.IsReady) continue;
                    string rb = Path.Combine(di.RootDirectory.FullName, "$Recycle.Bin");
                    if (Directory.Exists(rb)) total += MeasureDirectorySafe(rb, null);
                }
                return total;
            }
            double sum = 0;
            if (cat.Paths != null)
            {
                foreach (var p in cat.Paths)
                {
                    if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                        sum += MeasureDirectorySafe(p, cat.Filter);
                }
            }
            return sum;
        }

        private static double MeasureDirectorySafe(string root, string filter)
        {
            double bytes = 0;
            try
            {
                var opts = new System.IO.EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = string.IsNullOrEmpty(filter) };
                string pat = string.IsNullOrEmpty(filter) ? "*" : filter;
                foreach (var file in Directory.EnumerateFiles(root, pat, opts))
                {
                    try { bytes += new FileInfo(file).Length; } catch { }
                }
            }
            catch { }
            return bytes;
        }

        public static double CleanCategory(CleanupCategory cat)
        {
            double before = MeasureCategoryBytes(cat);
            if (cat.IsRecycleBin)
            {
                RunHiddenPowerShellScript("Clear-RecycleBin -Force -ErrorAction SilentlyContinue", 15000);
                return before;
            }
            if (cat.Paths != null)
            {
                foreach (var p in cat.Paths)
                {
                    if (string.IsNullOrWhiteSpace(p) || !Directory.Exists(p)) continue;
                    try
                    {
                        var opts = new System.IO.EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false };
                        if (!string.IsNullOrEmpty(cat.Filter))
                        {
                            foreach (var f in Directory.EnumerateFiles(p, cat.Filter, opts))
                            {
                                try { File.Delete(f); } catch { }
                            }
                        }
                        else
                        {
                            foreach (var f in Directory.EnumerateFiles(p, "*", opts))
                            {
                                try { File.Delete(f); } catch { }
                            }
                            foreach (var d in Directory.EnumerateDirectories(p, "*", opts))
                            {
                                try { Directory.Delete(d, true); } catch { }
                            }
                        }
                    }
                    catch { }
                }
            }
            double after = MeasureCategoryBytes(cat);
            return Math.Max(0, before - after);
        }

        public static List<BsodCrashRow> ScanBsodAndCrashes()
        {
            var rows = new List<BsodCrashRow>();
            try
            {
                using (var searcher = new ManagementObjectSearcher(@"root\cimv2",
                    "SELECT TimeGenerated, EventCode, SourceName, Message FROM Win32_NTLogEvent WHERE Logfile='System' AND (EventCode=41 OR EventCode=1001 OR EventCode=6008)"))
                {
                    int count = 0;
                    foreach (ManagementObject o in searcher.Get())
                    {
                        if (count++ >= 40) break;
                        int code = Convert.ToInt32(o["EventCode"]);
                        string type = code == 41 ? "Kernel-Power 41 (Unexpected Reboot)"
                                    : code == 1001 ? "BugCheck 1001 (BSOD Crash)"
                                    : "Event 6008 (Unexpected Shutdown)";
                        string rawTime = o["TimeGenerated"]?.ToString() ?? "";
                        string dt = rawTime.Length >= 14 ? $"{rawTime.Substring(0, 4)}-{rawTime.Substring(4, 2)}-{rawTime.Substring(6, 2)} {rawTime.Substring(8, 2)}:{rawTime.Substring(10, 2)}" : rawTime;
                        string msg = (o["Message"]?.ToString() ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                        rows.Add(new BsodCrashRow { Time = dt, Type = type, Source = o["SourceName"]?.ToString() ?? "", Detail = msg });
                    }
                }
            }
            catch { }

            string dumpDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Minidump");
            if (Directory.Exists(dumpDir))
            {
                foreach (var dmp in Directory.EnumerateFiles(dumpDir, "*.dmp"))
                {
                    var fi = new FileInfo(dmp);
                    rows.Add(new BsodCrashRow { Time = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"), Type = "Minidump (.dmp)", Source = fi.Name, Detail = fi.FullName });
                }
            }
            return rows;
        }

        public static string ExportFullHtmlReport(HardwareSnapshot snap, PcIdentitySummary id, List<HealthFinding> findings, List<DiskSmartRow> disks)
        {
            string file = Path.Combine(GetReportsDirectory(), $"MouAlaCare_Report_{DateTime.Now:yyyyMMdd_HHmmss}.html");
            var sb = new StringBuilder();
            sb.AppendLine("<!doctype html><html><head><meta charset='utf-8'><title>MouAla Care IT Pro Report</title>");
            sb.AppendLine("<style>body{font-family:Segoe UI,Arial;background:#0b0e17;color:#f0f4fc;margin:28px}h1,h2{color:#22d3ee}table{border-collapse:collapse;width:100%;margin-bottom:22px;background:#131826}th,td{border:1px solid #263048;padding:8px;text-align:left}th{background:#1b2234;color:#22d3ee}</style></head><body>");
            sb.AppendLine($"<h1>MouAla Care v8.0 IT Pro — System Report</h1><p><b>Computer:</b> {WebUtility.HtmlEncode(Environment.MachineName)} | <b>Generated:</b> {DateTime.Now:yyyy-MM-dd HH:mm:ss}</p>");
            if (id != null)
            {
                sb.AppendLine("<h2>Network &amp; Identity</h2><table><tr><th>Field</th><th>Value</th></tr>");
                sb.AppendLine($"<tr><td>Domain / Workgroup</td><td>{WebUtility.HtmlEncode(id.DomainOrWorkgroup)}</td></tr>");
                sb.AppendLine($"<tr><td>Ethernet MAC</td><td>{WebUtility.HtmlEncode(id.EthernetMac)}</td></tr>");
                sb.AppendLine($"<tr><td>Primary IP</td><td>{WebUtility.HtmlEncode(id.PrimaryIp)}</td></tr>");
                sb.AppendLine($"<tr><td>Disks</td><td>{WebUtility.HtmlEncode(id.DiskSummary)}</td></tr></table>");
            }
            if (snap != null)
            {
                sb.AppendLine("<h2>Hardware Summary</h2><table><tr><th>Component</th><th>Details</th></tr>");
                sb.AppendLine($"<tr><td>CPU</td><td>{WebUtility.HtmlEncode(snap.CpuName)} ({snap.CpuLoad:N1}%)</td></tr>");
                sb.AppendLine($"<tr><td>GPU</td><td>{WebUtility.HtmlEncode(snap.GpuName)}</td></tr>");
                sb.AppendLine($"<tr><td>RAM</td><td>{snap.RamUsedGB:N1} / {snap.RamTotalGB:N1} GB ({snap.RamPercent:N0}%)</td></tr>");
                sb.AppendLine($"<tr><td>OS / Board</td><td>{WebUtility.HtmlEncode(snap.OsCaption)} | {WebUtility.HtmlEncode(snap.BoardName)}</td></tr>");
                sb.AppendLine($"<tr><td>Uptime</td><td>{WebUtility.HtmlEncode(snap.UptimeText)}</td></tr></table>");
            }
            if (findings != null && findings.Count > 0)
            {
                sb.AppendLine("<h2>Health Findings</h2><table><tr><th>Level</th><th>Finding</th><th>Details</th></tr>");
                foreach (var f in findings)
                    sb.AppendLine($"<tr><td>{WebUtility.HtmlEncode(f.Level)}</td><td>{WebUtility.HtmlEncode(f.Title)}</td><td>{WebUtility.HtmlEncode(f.Detail)}</td></tr>");
                sb.AppendLine("</table>");
            }
            if (disks != null && disks.Count > 0)
            {
                sb.AppendLine("<h2>SMART Disk Health</h2><table><tr><th>Disk</th><th>Model</th><th>Type</th><th>Size</th><th>Status</th><th>Life</th><th>Temp</th><th>Hours</th><th>Errors</th></tr>");
                foreach (var d in disks)
                    sb.AppendLine($"<tr><td>{WebUtility.HtmlEncode(d.DiskIndex)}</td><td>{WebUtility.HtmlEncode(d.Model)}</td><td>{WebUtility.HtmlEncode(d.MediaType)}</td><td>{WebUtility.HtmlEncode(d.SizeText)}</td><td>{WebUtility.HtmlEncode(d.HealthStatus)}</td><td>{WebUtility.HtmlEncode(d.HealthRemainText)}</td><td>{WebUtility.HtmlEncode(d.TempText)}</td><td>{WebUtility.HtmlEncode(d.PowerOnHoursText)}</td><td>{WebUtility.HtmlEncode(d.ErrorsText)}</td></tr>");
                sb.AppendLine("</table>");
            }
            sb.AppendLine("</body></html>");
            File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
            return file;
        }

        // Deadlock-free hidden process runner (concurrently drains stdout & stderr)
        public static (int ExitCode, string StdOut, string StdErr) RunHidden(string fileName, string args, int timeoutMs = 15000, Encoding outputEncoding = null)
        {
            var psi = new ProcessStartInfo(fileName, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            if (outputEncoding != null)
            {
                psi.StandardOutputEncoding = outputEncoding;
                psi.StandardErrorEncoding = outputEncoding;
            }

            using (var p = Process.Start(psi))
            {
                Task<string> outTask = p.StandardOutput.ReadToEndAsync();
                Task<string> errTask = p.StandardError.ReadToEndAsync();

                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(true); } catch { }
                }

                try { Task.WaitAll(new Task[] { outTask, errTask }, 3000); } catch { }

                string stdout = outTask.IsCompletedSuccessfully ? outTask.Result : "";
                string stderr = errTask.IsCompletedSuccessfully ? errTask.Result : "";
                int code = p.HasExited ? p.ExitCode : -1;
                return (code, stdout, stderr);
            }
        }

        // Defender & EDR-safe hidden PowerShell runner using a temporary UTF-8 .ps1 file (zero -EncodedCommand)
        public static (int ExitCode, string StdOut, string StdErr) RunHiddenPowerShellScript(string script, int timeoutMs = 20000)
        {
            string tmpFile = Path.Combine(Path.GetTempPath(), $"mouala_tmp_{Guid.NewGuid():N}.ps1");
            try
            {
                string full = "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8" + Environment.NewLine + script;
                File.WriteAllText(tmpFile, full, new UTF8Encoding(true));
                return RunHidden("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{tmpFile}\"", timeoutMs, Encoding.UTF8);
            }
            finally
            {
                try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch { }
            }
        }

        public static string SanitizeWingetInput(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            // Strip shell metacharacters to prevent command injection
            var sb = new StringBuilder();
            foreach (char ch in input.Trim())
            {
                if (char.IsLetterOrDigit(ch) || ch == '.' || ch == '-' || ch == '_' || ch == '+' || ch == ' ')
                    sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        public static List<WingetAppRow> SearchWingetApps(string query)
        {
            var rows = new List<WingetAppRow>();
            string clean = SanitizeWingetInput(query);
            if (string.IsNullOrWhiteSpace(clean)) return rows;

            var res = RunHidden("winget.exe", $"search \"{clean}\" --accept-source-agreements", 25000, Encoding.UTF8);
            string output = res.StdOut ?? "";
            if (string.IsNullOrWhiteSpace(output)) return rows;

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int sepIdx = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("---"))
                {
                    sepIdx = i;
                    break;
                }
            }
            if (sepIdx <= 0) return rows;

            string header = lines[sepIdx - 1];
            int idCol = header.IndexOf("Id", StringComparison.OrdinalIgnoreCase);
            int verCol = header.IndexOf("Version", StringComparison.OrdinalIgnoreCase);
            int srcCol = header.IndexOf("Source", StringComparison.OrdinalIgnoreCase);

            for (int i = sepIdx + 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line) || line.Length < 10) continue;

                // Fixed-column slice when columns align, fallback to multi-space split
                if (idCol > 0 && verCol > idCol && line.Length > idCol)
                {
                    string name = line.Substring(0, Math.Min(idCol, line.Length)).Trim();
                    string id = line.Length > idCol
                        ? line.Substring(idCol, Math.Min(verCol - idCol, line.Length - idCol)).Trim()
                        : "";
                    string ver = (line.Length > verCol)
                        ? (srcCol > verCol && line.Length > verCol
                            ? line.Substring(verCol, Math.Min(srcCol - verCol, line.Length - verCol)).Trim()
                            : line.Substring(verCol).Trim())
                        : "";
                    string src = (srcCol > verCol && line.Length > srcCol) ? line.Substring(srcCol).Trim() : "winget";

                    // Handle cases where long Unicode Name shifts columns slightly
                    if (string.IsNullOrWhiteSpace(id) || id.Contains(' '))
                    {
                        var parts = System.Text.RegularExpressions.Regex.Split(line.Trim(), @"\s{2,}");
                        if (parts.Length >= 3)
                        {
                            name = parts[0].Trim();
                            id = parts[1].Trim();
                            ver = parts[2].Trim();
                            src = parts.Length >= 4 ? parts[^1].Trim() : "winget";
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(id) && !id.Contains(' '))
                    {
                        rows.Add(new WingetAppRow { Name = name, Id = id, Version = ver, Source = src });
                    }
                }
            }
            return rows.Take(80).ToList();
        }

        public static void RunCmd(string command, string title)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/k title MouAla Care - " + title + " & " + command,
                UseShellExecute = true
            });
        }

        public static void RunPowerShell(string script, string title)
        {
            string safeTitle = (title ?? "Task").Replace("'", "");
            string tmpFile = Path.Combine(Path.GetTempPath(), $"mouala_ps_{Guid.NewGuid():N}.ps1");
            string fullScript =
                $"Write-Host '=== MouAla Care - {safeTitle} ===' -ForegroundColor Cyan{Environment.NewLine}" +
                $"try {{{Environment.NewLine}{script}{Environment.NewLine}}} finally {{ Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue }}{Environment.NewLine}";
            File.WriteAllText(tmpFile, fullScript, new UTF8Encoding(true));

            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NoExit -ExecutionPolicy Bypass -File \"{tmpFile}\"",
                UseShellExecute = true
            });
        }

        public static void RunTool(string target, string args = "")
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                Arguments = args,
                UseShellExecute = true
            });
        }
    }
}

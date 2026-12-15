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
    public static partial class SystemEngine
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

        // PERF/CORRECTNESS: the 5-second telemetry poll and the health scan both sample CPU.
        // They share the previous-sample state, so access must be serialized or readings are wrong.
        private static readonly object _cpuLock = new object();
        private static readonly object _gpuLock = new object();
        private static double? _cachedGpuPct;
        private static DateTime _lastGpuSampleUtc = DateTime.MinValue;
        private static readonly object _processCpuLock = new object();
        private static readonly Dictionary<int, (TimeSpan Cpu, long Stamp)> _processCpuSamples = new Dictionary<int, (TimeSpan, long)>();

        public static double ReadCpuUsagePercent()
        {
            lock (_cpuLock) { return ReadCpuUsagePercentCore(); }
        }

        private static double ReadCpuUsagePercentCore()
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

        // GPU Engine counters are supplied by Windows on supported WDDM drivers.
        // Null means the driver/OS does not expose a usable counter; never fabricate a value.
        public static double? ReadGpuUsagePercent(bool forceRefresh = false)
        {
            lock (_gpuLock)
            {
                if (!forceRefresh && (DateTime.UtcNow - _lastGpuSampleUtc).TotalSeconds < 20)
                    return _cachedGpuPct;
                _lastGpuSampleUtc = DateTime.UtcNow;
                try
                {
                    // Task Manager reports the busiest GPU engine type. Sum instances within
                    // each engine type (3D/Copy/Video/etc.), then take the maximum type total.
                    var byEngineType = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                    using (var searcher = new ManagementObjectSearcher(
                        @"root\cimv2", "SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine"))
                    using (var results = searcher.Get())
                    {
                        foreach (ManagementObject item in results)
                        {
                            if (item["UtilizationPercentage"] == null) continue;
                            double value = Convert.ToDouble(item["UtilizationPercentage"]);
                            if (value < 0 || value > 1000) continue;
                            string name = item["Name"]?.ToString() ?? "";
                            string engineType = "unknown";
                            int marker = name.IndexOf("engtype_", StringComparison.OrdinalIgnoreCase);
                            if (marker >= 0)
                                engineType = name.Substring(marker + "engtype_".Length);
                            byEngineType.TryGetValue(engineType, out double current);
                            byEngineType[engineType] = current + value;
                        }
                    }
                    _cachedGpuPct = byEngineType.Count > 0
                        ? (double?)Math.Max(0, Math.Min(100, byEngineType.Values.Max()))
                        : null;
                }
                catch { _cachedGpuPct = null; }
                return _cachedGpuPct;
            }
        }

        private static bool RegistryKeyExists(string subKey)
        {
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(subKey))
                    return key != null;
            }
            catch { return false; }
        }

        public static HardwareSnapshot SampleHardware()
        {
            EnsureStaticHardwareInfo();
            var snap = new HardwareSnapshot
            {
                CpuName = _cachedCpuName,
                GpuName = _cachedGpuName,
                GpuLoadPercent = ReadGpuUsagePercent(),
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

            bool rebootPending = RegistryKeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")
                              || RegistryKeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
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

        // PERF: p.Threads enumerates every thread of every process (slow on ~300 processes),
        // so we rank by memory first and read thread counts only for the rows we display.
        // Process handles are disposed to avoid leaking them on every refresh.
        public static List<ProcessRow> GetTopProcesses()
        {
            Process[] all = Process.GetProcesses();
            try
            {
                var ranked = new List<(Process P, double Mb, double? Cpu)>();
                long now = Stopwatch.GetTimestamp();
                lock (_processCpuLock)
                {
                    var liveIds = new HashSet<int>(all.Select(p => { try { return p.Id; } catch { return -1; } }));
                    foreach (int stale in _processCpuSamples.Keys.Where(id => !liveIds.Contains(id)).ToList())
                        _processCpuSamples.Remove(stale);

                    foreach (var p in all)
                    {
                        try
                        {
                            if (p.Id == 0) continue;
                            double mb = p.WorkingSet64 / (1024.0 * 1024.0);
                            TimeSpan cpu = p.TotalProcessorTime;
                            double? cpuPct = null;
                            if (_processCpuSamples.TryGetValue(p.Id, out var previous))
                            {
                                double elapsed = (now - previous.Stamp) / (double)Stopwatch.Frequency;
                                double cpuSeconds = (cpu - previous.Cpu).TotalSeconds;
                                if (elapsed > 0 && cpuSeconds >= 0)
                                    cpuPct = Math.Max(0, Math.Min(100, cpuSeconds / elapsed / Math.Max(1, Environment.ProcessorCount) * 100.0));
                            }
                            _processCpuSamples[p.Id] = (cpu, now);
                            ranked.Add((p, mb, cpuPct));
                        }
                        catch { }
                    }
                }

                var list = new List<ProcessRow>();
                foreach (var r in ranked.OrderByDescending(x => x.Mb).Take(80))
                {
                    try
                    {
                        list.Add(new ProcessRow
                        {
                            Pid = r.P.Id,
                            Name = r.P.ProcessName,
                            MemoryMB = r.Mb,
                            CpuPercent = r.Cpu,
                            Threads = SafeThreadCount(r.P)
                        });
                    }
                    catch { }
                }
                return list;
            }
            finally
            {
                foreach (var p in all) { try { p.Dispose(); } catch { } }
            }
        }

        private static int SafeThreadCount(Process p)
        {
            try { return p.Threads.Count; } catch { return 0; }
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

    }
}

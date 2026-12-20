using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MouAlaCare.Models;

namespace MouAlaCare.Services
{
    public sealed class ProcessResourceSample
    {
        public int Pid { get; set; }
        public string Name { get; set; }
        public double CpuPercent { get; set; }
        public double RamMB { get; set; }
    }

    public sealed class QuickBoostResult
    {
        public double RamUsedBeforeMB { get; set; }
        public double RamUsedAfterMB { get; set; }
        public double RamTotalMB { get; set; }
        public int RamPercentBefore { get; set; }
        public int RamPercentAfter { get; set; }
        public double RamFreedMB => Math.Max(0, RamUsedBeforeMB - RamUsedAfterMB);

        public int TrimmedProcessCount { get; set; }
        public bool StandbyListPurged { get; set; }
        public double DiskFreedBytes { get; set; }
        public bool DnsFlushed { get; set; }

        public double CpuPercentBefore { get; set; }
        public double CpuPercentAfter { get; set; }
        public string ActivePowerPlanName { get; set; } = "";
        public bool IsPowerSaverActive { get; set; }

        public List<ProcessResourceSample> HeavyCpuApps { get; set; } = new List<ProcessResourceSample>();
        public List<ProcessResourceSample> HeavyRamApps { get; set; } = new List<ProcessResourceSample>();
    }

    /// <summary>
    /// Safe, transparent 1-click PC boost engine (no fake RAM meters, no blind process killing):
    /// 1. Selectively trims working sets of idle background user processes (skipping kernel/system/security/foreground apps).
    /// 2. Purges Windows Standby Memory List via NtSetSystemInformation (Sysinternals RAMMap method).
    /// 3. Cleans safe >24h temporary & cache categories via SystemEngine's allowlisted cleanup paths.
    /// 4. Flushes stale Windows DNS resolver cache.
    /// 5. Detects Power Saver CPU throttling & reports real top CPU/RAM consumers with Before/After metrics.
    /// </summary>
    public static class QuickBoostEngine
    {
        private const uint PROCESS_SET_QUOTA = 0x0100;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        private const uint TOKEN_QUERY = 0x0008;
        private const uint SE_PRIVILEGE_ENABLED = 0x00000002;
        private const int SystemMemoryListInformation = 80;
        private const int MemoryPurgeStandbyList = 4;
        private const int MemoryPurgeLowPriorityStandbyList = 5;

        private const string BalancedSchemeGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
        private const string HighPerfSchemeGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        private const string PowerSaverSchemeGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";

        private static readonly HashSet<string> ProtectedProcessNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System", "Idle", "Registry", "Memory Compression",
            "smss", "csrss", "wininit", "services", "lsass", "lsm", "winlogon",
            "svchost", "dwm", "fontdrvhost", "sihost", "explorer", "ShellExperienceHost",
            "StartMenuExperienceHost", "Taskmgr", "conhost", "audiodg", "WmiPrvSE",
            "MsMpEng", "NisSrv", "SecurityHealthService", "SecurityHealthSystray",
            "SgrmBroker", "SearchIndexer", "ctfmon", "spoolsv", "MouAla_Care"
        };

        private static readonly HashSet<string> SafeQuickCleanupKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "utemp", "wtemp", "shader", "thumb", "wer"
        };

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

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TOKEN_PRIVILEGES
        {
            public uint PrivilegeCount;
            public LUID Luid;
            public uint Attributes;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessWorkingSetSizeEx(
            IntPtr hProcess,
            IntPtr dwMinimumWorkingSetSize,
            IntPtr dwMaximumWorkingSetSize,
            uint flags);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out LUID lpLuid);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AdjustTokenPrivileges(
            IntPtr TokenHandle,
            [MarshalAs(UnmanagedType.Bool)] bool DisableAllPrivileges,
            ref TOKEN_PRIVILEGES NewState,
            uint BufferLength,
            IntPtr PreviousState,
            IntPtr ReturnLength);

        [DllImport("ntdll.dll")]
        private static extern int NtSetSystemInformation(int SystemInformationClass, ref int SystemInformation, int SystemInformationLength);

        public static bool IsProtectedProcessName(string processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return true;
            string clean = processName.Trim();
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                clean = clean.Substring(0, clean.Length - 4);
            return ProtectedProcessNames.Contains(clean);
        }

        public static (string Name, bool IsPowerSaver) ParsePowerSchemeOutput(string output)
        {
            if (string.IsNullOrWhiteSpace(output))
                return ("Unknown", false);

            bool isSaver = output.IndexOf(PowerSaverSchemeGuid, StringComparison.OrdinalIgnoreCase) >= 0
                || output.IndexOf("Power saver", StringComparison.OrdinalIgnoreCase) >= 0;

            int lp = output.IndexOf('(');
            int rp = lp >= 0 ? output.IndexOf(')', lp + 1) : -1;
            string name = (lp >= 0 && rp > lp + 1)
                ? output.Substring(lp + 1, rp - lp - 1).Trim()
                : output.Trim();

            return (name, isSaver);
        }

        private static (double UsedMB, double TotalMB, int LoadPercent) ReadMemorySnapshot()
        {
            var ms = new MEMORYSTATUSEX();
            if (!GlobalMemoryStatusEx(ms) || ms.ullTotalPhys == 0)
                return (0, 0, 0);

            double totalMb = ms.ullTotalPhys / (1024.0 * 1024.0);
            double usedMb = (ms.ullTotalPhys - ms.ullAvailPhys) / (1024.0 * 1024.0);
            return (usedMb, totalMb, (int)ms.dwMemoryLoad);
        }

        private static bool EnablePrivilege(string privilegeName)
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out token))
                    return false;
                if (!LookupPrivilegeValue(null, privilegeName, out LUID luid))
                    return false;
                var tp = new TOKEN_PRIVILEGES
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = SE_PRIVILEGE_ENABLED
                };
                if (!AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero))
                    return false;
                return Marshal.GetLastWin32Error() == 0;
            }
            catch { return false; }
            finally
            {
                if (token != IntPtr.Zero) CloseHandle(token);
            }
        }

        private static bool TryPurgeStandbyList()
        {
            try
            {
                if (!EnablePrivilege("SeProfileSingleProcessPrivilege"))
                    return false;

                int lowCmd = MemoryPurgeLowPriorityStandbyList;
                int st1 = NtSetSystemInformation(SystemMemoryListInformation, ref lowCmd, sizeof(int));

                int stdCmd = MemoryPurgeStandbyList;
                int st2 = NtSetSystemInformation(SystemMemoryListInformation, ref stdCmd, sizeof(int));

                return st1 == 0 || st2 == 0;
            }
            catch { return false; }
        }

        private static int GetForegroundProcessId()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return -1;
                GetWindowThreadProcessId(hwnd, out uint pid);
                return unchecked((int)pid);
            }
            catch { return -1; }
        }

        private static int TrimIdleBackgroundWorkingSets()
        {
            int currentPid = Process.GetCurrentProcess().Id;
            int fgPid = GetForegroundProcessId();
            int trimmed = 0;

            Process[] all;
            try { all = Process.GetProcesses(); }
            catch { return 0; }

            foreach (var p in all)
            {
                try
                {
                    int pid = p.Id;
                    if (pid <= 4 || pid == currentPid || pid == fgPid) continue;
                    if (p.SessionId == 0) continue; // Never touch Session 0 Windows services
                    if (IsProtectedProcessName(p.ProcessName)) continue;

                    IntPtr hProc = OpenProcess(PROCESS_SET_QUOTA | PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                    if (hProc == IntPtr.Zero) continue;
                    try
                    {
                        if (SetProcessWorkingSetSizeEx(hProc, (IntPtr)(-1), (IntPtr)(-1), 0))
                            trimmed++;
                    }
                    finally
                    {
                        CloseHandle(hProc);
                    }
                }
                catch { }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }

            // Trim MouAla Care's own managed heap cleanly
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            catch { }

            return trimmed;
        }

        private static (List<ProcessResourceSample> TopCpu, List<ProcessResourceSample> TopRam) SampleHeavyConsumers(int maxCount = 3)
        {
            var startTimes = new Dictionary<int, (string Name, TimeSpan Cpu)>();
            Process[] snap1 = Array.Empty<Process>();
            try { snap1 = Process.GetProcesses(); } catch { }

            foreach (var p in snap1)
            {
                try
                {
                    if (p.Id <= 4) continue;
                    startTimes[p.Id] = (p.ProcessName, p.TotalProcessorTime);
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }

            var sw = Stopwatch.StartNew();
            Thread.Sleep(350);
            sw.Stop();
            double elapsedMs = Math.Max(1.0, sw.Elapsed.TotalMilliseconds);
            int cores = Math.Max(1, Environment.ProcessorCount);

            var samples = new List<ProcessResourceSample>();
            Process[] snap2 = Array.Empty<Process>();
            try { snap2 = Process.GetProcesses(); } catch { }

            foreach (var p in snap2)
            {
                try
                {
                    if (p.Id <= 4) continue;
                    double cpuPct = 0;
                    if (startTimes.TryGetValue(p.Id, out var prev))
                    {
                        double deltaMs = (p.TotalProcessorTime - prev.Cpu).TotalMilliseconds;
                        cpuPct = Math.Max(0, Math.Min(100, (deltaMs / (elapsedMs * cores)) * 100.0));
                    }
                    double ramMb = p.WorkingSet64 / (1024.0 * 1024.0);
                    samples.Add(new ProcessResourceSample
                    {
                        Pid = p.Id,
                        Name = p.ProcessName,
                        CpuPercent = cpuPct,
                        RamMB = ramMb
                    });
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }

            // Aggregate by process name (e.g. Chrome/Edge multi-process tabs combined clearly)
            var grouped = samples
                .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => new ProcessResourceSample
                {
                    Pid = g.First().Pid,
                    Name = g.Key,
                    CpuPercent = Math.Min(100, g.Sum(x => x.CpuPercent)),
                    RamMB = g.Sum(x => x.RamMB)
                })
                .ToList();

            var topCpu = grouped
                .Where(x => x.CpuPercent >= 0.5)
                .OrderByDescending(x => x.CpuPercent)
                .Take(maxCount)
                .ToList();

            var topRam = grouped
                .OrderByDescending(x => x.RamMB)
                .Take(maxCount)
                .ToList();

            return (topCpu, topRam);
        }

        public static bool SwitchToBalancedPowerPlan()
        {
            var r = SystemEngine.RunHiddenArgs("powercfg.exe", new[] { "/setactive", BalancedSchemeGuid }, 8000);
            return r.ExitCode == 0;
        }

        public static bool SwitchToHighPerformancePowerPlan()
        {
            var r = SystemEngine.RunHiddenArgs("powercfg.exe", new[] { "/setactive", HighPerfSchemeGuid }, 8000);
            if (r.ExitCode == 0) return true;
            return SwitchToBalancedPowerPlan();
        }

        public static QuickBoostResult RunQuickBoost(Action<string> onProgress, bool arabic)
        {
            var res = new QuickBoostResult();

            // Capture Before metrics
            var memBefore = ReadMemorySnapshot();
            res.RamUsedBeforeMB = memBefore.UsedMB;
            res.RamTotalMB = memBefore.TotalMB;
            res.RamPercentBefore = memBefore.LoadPercent;
            res.CpuPercentBefore = SystemEngine.ReadCpuUsagePercent();

            // Step 1: Trim idle background user apps (skipping critical system & active foreground window)
            onProgress?.Invoke(arabic
                ? "1/5 تقليص استهلاك الذاكرة الخاملة في الخلفية بأمان..."
                : "1/5 Safely trimming idle background memory...");
            res.TrimmedProcessCount = TrimIdleBackgroundWorkingSets();

            // Step 2: Purge Windows Standby List (Sysinternals RAMMap method)
            onProgress?.Invoke(arabic
                ? "2/5 تفريغ الذاكرة المؤقتة (Standby List)..."
                : "2/5 Purging Windows Standby Memory List...");
            res.StandbyListPurged = TryPurgeStandbyList();

            // Step 3: Safe >24h Temp/Cache Disk Cleanup
            onProgress?.Invoke(arabic
                ? "3/5 تنظيف الملفات المؤقتة والكاش الآمن (>24 ساعة)..."
                : "3/5 Cleaning safe temporary & cache folders (>24h)...");
            double freedBytes = 0;
            foreach (var cat in SystemEngine.CreateCleanupCategories())
            {
                if (SafeQuickCleanupKeys.Contains(cat.Key))
                    freedBytes += SystemEngine.CleanCategory(cat);
            }
            res.DiskFreedBytes = freedBytes;

            // Step 4: Flush stale DNS Cache + Check Power Plan CPU Throttling
            onProgress?.Invoke(arabic
                ? "4/5 تحديث ذاكرة DNS وفحص خطة الطاقة للمعالج..."
                : "4/5 Flushing DNS cache & checking CPU power plan...");
            var dnsRes = SystemEngine.RunHiddenArgs("ipconfig.exe", new[] { "/flushdns" }, 10000);
            res.DnsFlushed = dnsRes.ExitCode == 0;

            var pwrRes = SystemEngine.RunHiddenArgs("powercfg.exe", new[] { "/getactivescheme" }, 8000);
            var parsedPwr = ParsePowerSchemeOutput(pwrRes.StdOut);
            res.ActivePowerPlanName = parsedPwr.Name;
            res.IsPowerSaverActive = parsedPwr.IsPowerSaver;

            // Step 5: Measure After metrics & identify actual top CPU/RAM consumers
            onProgress?.Invoke(arabic
                ? "5/5 قياس النتائج وفحص أكثر البرامج استهلاكاً الآن..."
                : "5/5 Measuring results & sampling top resource consumers...");
            var consumers = SampleHeavyConsumers(3);
            res.HeavyCpuApps = consumers.TopCpu;
            res.HeavyRamApps = consumers.TopRam;

            var memAfter = ReadMemorySnapshot();
            res.RamUsedAfterMB = memAfter.UsedMB;
            res.RamPercentAfter = memAfter.LoadPercent;
            res.CpuPercentAfter = SystemEngine.ReadCpuUsagePercent();

            return res;
        }

        public static string FormatBoostSummary(QuickBoostResult r, bool arabic)
        {
            if (r == null) return "";
            var sb = new StringBuilder();

            if (arabic)
            {
                const string RLM = "\u200F";
                static string Ltr(string s) => "\u2066" + s + "\u2069";

                sb.AppendLine(RLM + "اكتمل التنظيف والتسريع الفوري بنجاح:");
                sb.AppendLine();
                sb.AppendLine(RLM + $"• الذاكرة ({Ltr("RAM")}): من {Ltr(r.RamPercentBefore + "%")} إلى {Ltr(r.RamPercentAfter + "%")} (تم تحرير {Ltr($"~{r.RamFreedMB:N0} MB")})");
                sb.AppendLine(RLM + $"• عمليات الخلفية المحسّنة: {Ltr(r.TrimmedProcessCount.ToString())} عملية (مع حماية النظام والنافذة النشطة)");
                sb.AppendLine(RLM + $"• تفريغ {Ltr("Standby List")}: {(r.StandbyListPurged ? "تم بنجاح" : "غير متاح")}");
                sb.AppendLine(RLM + $"• مساحة القرص المحررة: {Ltr(SystemEngine.FormatBytes(r.DiskFreedBytes))}");
                sb.AppendLine(RLM + $"• ذاكرة {Ltr("DNS")}: {(r.DnsFlushed ? "تم التحديث" : "تعذّر")}");
                sb.AppendLine(RLM + $"• المعالج ({Ltr("CPU")}): من {Ltr($"{r.CpuPercentBefore:N0}%")} إلى {Ltr($"{r.CpuPercentAfter:N0}%")}");
                if (!string.IsNullOrWhiteSpace(r.ActivePowerPlanName))
                    sb.AppendLine(RLM + $"• خطة الطاقة الحالية: {Ltr(r.ActivePowerPlanName)}");

                if (r.HeavyCpuApps != null && r.HeavyCpuApps.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine(RLM + "أكثر البرامج استهلاكاً للمعالج حالياً:");
                    foreach (var p in r.HeavyCpuApps)
                        sb.AppendLine(RLM + $"  - {Ltr(p.Name)}: {Ltr($"{p.CpuPercent:N1}% CPU ({p.RamMB:N0} MB RAM)")}");
                }
                if (r.HeavyRamApps != null && r.HeavyRamApps.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine(RLM + "أكثر البرامج استهلاكاً للرام حالياً:");
                    foreach (var p in r.HeavyRamApps)
                        sb.AppendLine(RLM + $"  - {Ltr(p.Name)}: {Ltr($"{p.RamMB:N0} MB RAM")}");
                }
                if (r.IsPowerSaverActive)
                {
                    sb.AppendLine();
                    sb.AppendLine(RLM + $"تنبيه: الجهاز يعمل بوضع توفير الطاقة ({Ltr("Power Saver")}) مما يبطئ سرعة المعالج.");
                }
            }
            else
            {
                sb.AppendLine("Quick Boost & Clean completed:");
                sb.AppendLine();
                sb.AppendLine($"• Memory (RAM): {r.RamPercentBefore}% -> {r.RamPercentAfter}% (~{r.RamFreedMB:N0} MB reclaimed)");
                sb.AppendLine($"• Background Processes Trimmed: {r.TrimmedProcessCount} (system & foreground protected)");
                sb.AppendLine($"• Standby List Purge: {(r.StandbyListPurged ? "Completed" : "Unavailable")}");
                sb.AppendLine($"• Disk Space Freed: {SystemEngine.FormatBytes(r.DiskFreedBytes)}");
                sb.AppendLine($"• DNS Cache: {(r.DnsFlushed ? "Flushed" : "Skipped")}");
                sb.AppendLine($"• Processor (CPU): {r.CpuPercentBefore:N0}% -> {r.CpuPercentAfter:N0}%");
                if (!string.IsNullOrWhiteSpace(r.ActivePowerPlanName))
                    sb.AppendLine($"• Active Power Plan: {r.ActivePowerPlanName}");

                if (r.HeavyCpuApps != null && r.HeavyCpuApps.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Top CPU consumers right now:");
                    foreach (var p in r.HeavyCpuApps)
                        sb.AppendLine($"  - {p.Name}: {p.CpuPercent:N1}% CPU  ({p.RamMB:N0} MB RAM)");
                }
                if (r.HeavyRamApps != null && r.HeavyRamApps.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Top RAM consumers right now:");
                    foreach (var p in r.HeavyRamApps)
                        sb.AppendLine($"  - {p.Name}: {p.RamMB:N0} MB RAM");
                }
                if (r.IsPowerSaverActive)
                {
                    sb.AppendLine();
                    sb.AppendLine("Notice: Windows is on Power Saver, which throttles CPU clock speed.");
                }
            }

            return sb.ToString().TrimEnd();
        }
    }

    public sealed class PagefileRecommendation
    {
        public int RecommendedInitialMB { get; set; }
        public int RecommendedMaxMB { get; set; }
        public bool ShouldRecommendExpansion { get; set; }
        public string ReasonKey { get; set; }
    }

    public static class PagefileAdvisor
    {
        public static PagefileRecommendation ComputeRecommendation(double ramTotalMB, int ramLoadPercent, double driveFreeGB)
        {
            double safeRam = Math.Max(1024, ramTotalMB);
            int baseInitial = (int)Math.Round(Math.Min(safeRam * 1.5, 16384));
            int baseMax = (int)Math.Round(Math.Min(safeRam * 3.0, 32768));

            if (driveFreeGB < 16)
            {
                baseInitial = Math.Min(baseInitial, 2048);
                baseMax = Math.Min(baseMax, 4096);
            }

            bool highPressure = ramLoadPercent >= 80 || safeRam <= 8192;
            return new PagefileRecommendation
            {
                RecommendedInitialMB = Math.Max(1024, baseInitial),
                RecommendedMaxMB = Math.Max(baseInitial, baseMax),
                ShouldRecommendExpansion = highPressure && driveFreeGB >= 16,
                ReasonKey = driveFreeGB < 16
                    ? "low_disk"
                    : (highPressure ? "high_ram_pressure" : "healthy")
            };
        }
    }
}

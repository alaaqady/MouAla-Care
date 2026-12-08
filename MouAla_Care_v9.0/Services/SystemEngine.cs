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
        public static string AppVersion
        {
            get
            {
                var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                return v != null ? $"{v.Major}.{v.Minor}.{v.Build}" : "9.3.1";
            }
        }

        public static string GetDataDirectory()
        {
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MouAlaCare");
            Directory.CreateDirectory(d);
            return d;
        }

        public static string GetScriptsDirectory()
        {
            string d = Path.Combine(GetDataDirectory(), "Scripts");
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

        public static List<BsodCrashRow> ScanBsodAndCrashes(bool arabic = false)
        {
            var rows = new List<BsodCrashRow>();
            // Deliberately limited to actionable System/Application events. Event IDs are constants,
            // and the result cap prevents an unexpectedly large WMI query from flooding the UI.
            try
            {
                string cutoff = ManagementDateTimeConverter.ToDmtfDateTime(DateTime.Now.AddDays(-30));
                string query = "SELECT TimeGenerated, EventCode, SourceName, Logfile, Message FROM Win32_NTLogEvent WHERE (Logfile='System' OR Logfile='Application') AND TimeGenerated >= '" + cutoff + "' AND (EventCode=7 OR EventCode=11 OR EventCode=17 OR EventCode=18 OR EventCode=19 OR EventCode=20 OR EventCode=41 OR EventCode=51 OR EventCode=55 OR EventCode=1000 OR EventCode=1001 OR EventCode=1002 OR EventCode=129 OR EventCode=153 OR EventCode=157 OR EventCode=6008 OR EventCode=7000 OR EventCode=7001 OR EventCode=219)";
                using (var searcher = new ManagementObjectSearcher(@"root\cimv2", query))
                {
                    int count = 0;
                    foreach (ManagementObject o in searcher.Get())
                    {
                        if (count++ >= 500) break;
                        int code;
                        if (!int.TryParse(o["EventCode"]?.ToString(), out code)) continue;
                        string source = o["SourceName"]?.ToString() ?? "";
                        string logName = o["Logfile"]?.ToString() ?? "";
                        string message = (o["Message"]?.ToString() ?? "").Trim();
                        string rawTime = o["TimeGenerated"]?.ToString() ?? "";
                        string dt = rawTime.Length >= 14
                            ? $"{rawTime.Substring(0, 4)}-{rawTime.Substring(4, 2)}-{rawTime.Substring(6, 2)} {rawTime.Substring(8, 2)}:{rawTime.Substring(10, 2)}:{rawTime.Substring(12, 2)}"
                            : rawTime;
                        string type, severity, assessment;
                        ClassifyDiagnosticEvent(code, source, logName, arabic, out type, out severity, out assessment);
                        string detail = message.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                        rows.Add(new BsodCrashRow
                        {
                            Time = dt, Type = type, Source = source, LogName = logName, EventId = code.ToString(),
                            Severity = severity, Assessment = assessment, Detail = detail
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                rows.Add(new BsodCrashRow
                {
                    Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    Type = arabic ? "تعذر قراءة سجل الأحداث" : "Event log query unavailable",
                    Source = "WMI", LogName = "—", EventId = "—", Severity = arabic ? "معلومات" : "Info",
                    Assessment = arabic ? "تحقق من صلاحيات المستخدم وخدمة WMI" : "Check user permissions and WMI service",
                    Detail = ex.GetType().Name + ": " + ex.Message
                });
            }

            try
            {
                string dumpDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Minidump");
                if (Directory.Exists(dumpDir))
                {
                    foreach (var dmp in Directory.EnumerateFiles(dumpDir, "*.dmp").OrderByDescending(f => File.GetLastWriteTimeUtc(f)).Take(30))
                    {
                        var fi = new FileInfo(dmp);
                        rows.Add(new BsodCrashRow
                        {
                            Time = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"),
                            Type = arabic ? "ملف تفريغ شاشة زرقاء" : "BSOD Minidump",
                            Source = fi.Name, LogName = "Minidump", EventId = "DMP", Severity = arabic ? "تحليل مطلوب" : "Review",
                            Assessment = arabic ? "احتفظ بالملف لتحليل سبب التوقف" : "Keep the dump for bugcheck analysis",
                            Detail = fi.FullName
                        });
                    }
                }
            }
            catch { /* Minidump folder may be inaccessible; event log results remain useful. */ }

            return rows.OrderByDescending(r => r.Time, StringComparer.Ordinal).Take(150).ToList();
        }

        private static void ClassifyDiagnosticEvent(int id, string source, string logName, bool ar,
            out string type, out string severity, out string assessment)
        {
            type = ar ? "حدث نظام" : "System event";
            severity = ar ? "تحقق" : "Review";
            assessment = ar ? "راجع تفاصيل الحدث قبل اتخاذ إجراء" : "Review event details before taking action";
            switch (id)
            {
                case 41:
                    type = "Kernel-Power 41"; severity = ar ? "تحذير" : "Warning";
                    assessment = ar ? "إعادة تشغيل غير متوقعة؛ افحص الطاقة والحرارة وسجل الأعطال" : "Unexpected restart; inspect power, thermals and crash history"; break;
                case 1001:
                {
                    bool isSystemBugCheck = string.Equals(logName, "System", StringComparison.OrdinalIgnoreCase)
                        && (source.IndexOf("BugCheck", StringComparison.OrdinalIgnoreCase) >= 0
                            || source.IndexOf("WER-SystemErrorReporting", StringComparison.OrdinalIgnoreCase) >= 0);
                    type = isSystemBugCheck ? "BugCheck / BSOD 1001" : "Windows Error Reporting 1001";
                    severity = ar ? "تحليل" : "Analyze";
                    assessment = ar ? "راجع رمز الخطأ وملف التفريغ إن وُجد" : "Review bugcheck code and dump file if available";
                    break;
                }
                case 6008:
                    type = "Unexpected Shutdown 6008"; severity = ar ? "تحذير" : "Warning";
                    assessment = ar ? "إيقاف تشغيل غير سليم؛ اربطه بالأحداث السابقة" : "Unclean shutdown; correlate with preceding events"; break;
                case 17: case 18: case 19: case 20:
                    if (source.IndexOf("WHEA", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        type = "WHEA Hardware Error"; severity = id == 18 ? (ar ? "حرج" : "Critical") : (ar ? "تحذير" : "Warning");
                        assessment = ar ? "خطأ مُبلّغ عنه من العتاد؛ افحص CPU/RAM/PCIe والتعريفات" : "Hardware-reported error; inspect CPU/RAM/PCIe and drivers";
                    }
                    break;
                case 7: case 11: case 51: case 55: case 129: case 153: case 157:
                    if (source.IndexOf("disk", StringComparison.OrdinalIgnoreCase) >= 0
                        || source.IndexOf("stor", StringComparison.OrdinalIgnoreCase) >= 0
                        || source.IndexOf("ntfs", StringComparison.OrdinalIgnoreCase) >= 0
                        || source.IndexOf("iaStor", StringComparison.OrdinalIgnoreCase) >= 0
                        || source.IndexOf("partmgr", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        type = ar ? "خطأ تخزين / قرص" : "Storage / Disk event"; severity = ar ? "تحذير" : "Warning";
                        assessment = ar ? "تحقق من SMART والكابلات ووحدة التخزين وتعريف المتحكم" : "Check SMART, cabling, storage device and controller driver";
                    }
                    break;
                case 1000: case 1002:
                    type = id == 1000 ? (ar ? "تعطل تطبيق" : "Application Crash") : (ar ? "توقف استجابة تطبيق" : "Application Hang");
                    severity = ar ? "معلومات" : "Info";
                    assessment = ar ? "راجع اسم التطبيق والوحدة المتسببة وإصدارها" : "Review the application, faulting module and version"; break;
                case 7000: case 7001: case 219:
                    type = ar ? "خطأ خدمة / تعريف" : "Service / Driver event"; severity = ar ? "تحقق" : "Review";
                    assessment = ar ? "راجع اسم الخدمة أو الجهاز وتوافق التعريف" : "Review service/device name and driver compatibility"; break;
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

    }
}

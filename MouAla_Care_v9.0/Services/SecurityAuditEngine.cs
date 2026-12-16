using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MouAlaCare.Models;

namespace MouAlaCare.Services
{
    public static class SecurityAuditEngine
    {
        // 1. Local Administrators Group Audit via native WMI (SID S-1-5-32-544, zero PowerShell startup overhead)
        public static List<AdminMemberRow> GetLocalAdministrators()
        {
            var rows = new List<AdminMemberRow>();
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\cimv2", "SELECT * FROM Win32_Group WHERE LocalAccount=True AND SID='S-1-5-32-544'"))
                {
                    foreach (ManagementObject grp in s.Get())
                    {
                        foreach (ManagementObject member in grp.GetRelated("Win32_Account"))
                        {
                            string dom = member["Domain"]?.ToString() ?? "";
                            string name = member["Name"]?.ToString() ?? "";
                            string sid = member["SID"]?.ToString() ?? "";
                            bool isLocal = member["LocalAccount"] != null && Convert.ToBoolean(member["LocalAccount"]);
                            string cls = member.ClassPath?.ClassName ?? "Account";
                            string objClass = cls.IndexOf("Group", StringComparison.OrdinalIgnoreCase) >= 0 ? "Group" : "User";

                            rows.Add(new AdminMemberRow
                            {
                                Name = string.IsNullOrEmpty(dom) ? name : $"{dom}\\{name}",
                                ObjectClass = objClass,
                                PrincipalSource = isLocal ? "Local" : "Domain / AzureAD",
                                Sid = sid
                            });
                        }
                        break;
                    }
                }
            }
            catch { }
            return rows;
        }

        // 2. Security Log Audit via native wevtutil.exe XML (Event IDs: 4625, 4720, 4732 — zero PowerShell overhead)
        public static List<SecurityEventRow> GetSecurityAuditEvents(bool arabic)
        {
            var rows = new List<SecurityEventRow>();
            try
            {
                var res = SystemEngine.RunHiddenArgs("wevtutil.exe", new[]
                {
                    "qe", "Security",
                    "/q:*[System[(EventID=4625 or EventID=4720 or EventID=4732)]]",
                    "/c:50", "/rd:true", "/f:RenderedXml"
                }, 15000, Encoding.UTF8);

                string xmlText = (res.StdOut ?? "").Trim();
                if (string.IsNullOrWhiteSpace(xmlText)) return rows;

                var doc = XDocument.Parse("<Events>" + xmlText + "</Events>");
                foreach (var ev in doc.Root.Elements())
                {
                    var sysEl = ev.Elements().FirstOrDefault(x => x.Name.LocalName == "System");
                    if (sysEl == null) continue;

                    string idStr = sysEl.Elements().FirstOrDefault(x => x.Name.LocalName == "EventID")?.Value ?? "0";
                    int.TryParse(idStr, out int id);

                    string rawTime = sysEl.Elements().FirstOrDefault(x => x.Name.LocalName == "TimeCreated")?.Attribute("SystemTime")?.Value ?? "";
                    string time = DateTime.TryParse(rawTime, out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") : rawTime;

                    var rendEl = ev.Elements().FirstOrDefault(x => x.Name.LocalName == "RenderingInfo");
                    string msg = rendEl?.Elements().FirstOrDefault(x => x.Name.LocalName == "Message")?.Value ?? "";

                    var parsed = ParseSecurityEvent(id, time, msg, arabic);
                    rows.Add(new SecurityEventRow
                    {
                        Time = time,
                        EventId = id,
                        EventLabel = parsed.Label,
                        Summary = parsed.Summary,
                        FullMessage = parsed.ReadableHeader + Environment.NewLine +
                                      "================================================================" + Environment.NewLine +
                                      (arabic ? "النص الأصلي من سجل ويندوز:" : "Original Windows Event Log:") + Environment.NewLine +
                                      "================================================================" + Environment.NewLine +
                                      msg
                    });
                }
            }
            catch { }
            return rows;
        }

        private static (string Label, string Summary, string ReadableHeader) ParseSecurityEvent(int id, string time, string msg, bool arabic)
        {
            string ExtractField(string sectionPattern, string key)
            {
                string scope = msg;
                if (!string.IsNullOrEmpty(sectionPattern))
                {
                    var sm = Regex.Match(msg, sectionPattern + @"([\s\S]*?)(?:\r?\n\r?\n|\z)", RegexOptions.IgnoreCase);
                    if (sm.Success) scope = sm.Groups[1].Value;
                }
                var fm = Regex.Match(scope, @"^\s*" + Regex.Escape(key) + @"\s*:\s*(.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                return fm.Success ? fm.Groups[1].Value.Trim() : "";
            }

            if (id == 4625)
            {
                string logonType = ExtractField("", "Logon Type");
                string targetUser = ExtractField(@"Account For Which Logon Failed:", "Account Name");
                if (string.IsNullOrEmpty(targetUser)) targetUser = ExtractField("", "Account Name");
                string subStatus = ExtractField("", "Sub Status");
                string reason = ExtractField("", "Failure Reason");
                string srcIp = ExtractField("", "Source Network Address");

                bool isLocalIp = string.IsNullOrEmpty(srcIp) || srcIp == "-" || srcIp == "127.0.0.1" || srcIp == "::1";
                bool isRemoteType = logonType == "3" || logonType == "10" || logonType == "8";
                bool isRisky = isRemoteType || !isLocalIp;

                string logonDesc = logonType switch
                {
                    "2" => arabic ? "دخول محلي من الكيبورد (Interactive)" : "Local Keyboard (Type 2)",
                    "3" => arabic ? "دخول عبر الشبكة (Network / SMB)" : "Network Logon (Type 3)",
                    "7" => arabic ? "فتح شاشة القفل (Unlock)" : "Screen Unlock (Type 7)",
                    "10" => arabic ? "سطح المكتب البعيد (RDP)" : "Remote Desktop RDP (Type 10)",
                    "11" => arabic ? "دخول بكاش الدومين (Cached)" : "Cached Interactive (Type 11)",
                    _ => arabic ? $"نوع الدخول ({logonType})" : $"Logon Type {logonType}"
                };

                string reasonDesc = subStatus.Equals("0xC000006A", StringComparison.OrdinalIgnoreCase)
                    ? (arabic ? "كلمة المرور غير صحيحة" : "Wrong Password")
                    : subStatus.Equals("0xC0000064", StringComparison.OrdinalIgnoreCase)
                    ? (arabic ? "اسم المستخدم غير موجود" : "Unknown Username")
                    : subStatus.Equals("0xC0000234", StringComparison.OrdinalIgnoreCase)
                    ? (arabic ? "الحساب مقفول (Locked Out)" : "Account Locked Out")
                    : subStatus.Equals("0xC000006E", StringComparison.OrdinalIgnoreCase)
                    ? (arabic ? "الحساب معطّل أو مقيّد" : "Account Restricted/Disabled")
                    : (string.IsNullOrEmpty(reason) ? "-" : reason);

                string ipDisplay = isLocalIp ? (arabic ? "محلي (نفس الجهاز)" : "Localhost (127.0.0.1)") : srcIp;
                string badge = isRisky ? "🔴" : "🟢";
                string riskText = isRisky
                    ? (arabic ? "⚠ تنبيه: محاولة دخول عبر الشبكة أو من عنوان خارجي — يُنصح بمراجعة المصدر!" : "⚠ ALERT: Network/Remote login attempt — verify the source IP!")
                    : (arabic ? "✔ طبيعي وآمن: محاولة كتابة كلمة مرور خاطئة على الجهاز نفسه (ليست اختراقاً خارجياً)." : "✔ Normal/Local: Wrong password typed directly on this PC (not an external hack).");

                string label = isRisky
                    ? (arabic ? "🔴 محاولة دخول شبكية فاشلة (4625)" : "🔴 Remote Failed Logon (4625)")
                    : (arabic ? "🟢 دخول محلي فاشل (4625)" : "🟢 Local Failed Logon (4625)");

                string summary = arabic
                    ? $"{badge} {logonDesc} • الحساب: {targetUser} • السبب: {reasonDesc} • المصدر: {ipDisplay}"
                    : $"{badge} {logonDesc} • User: {targetUser} • {reasonDesc} • Source: {ipDisplay}";

                var sb = new StringBuilder();
                if (arabic)
                {
                    sb.AppendLine("📌 الملخص التنفيذي للحدث (ترجمة مبسطة):");
                    sb.AppendLine($"   • التقييم الأمني : {riskText}");
                    sb.AppendLine($"   • وقت الحدث      : {time}");
                    sb.AppendLine($"   • اسم الحساب     : {targetUser}");
                    sb.AppendLine($"   • طريقة الدخول   : {logonDesc}");
                    sb.AppendLine($"   • سبب الفشل      : {reasonDesc} ({subStatus})");
                    sb.AppendLine($"   • مصدر المحاولة  : {(string.IsNullOrEmpty(srcIp) ? "-" : srcIp)} ({ipDisplay})");
                }
                else
                {
                    sb.AppendLine("📌 Executive Event Summary:");
                    sb.AppendLine($"   • Assessment   : {riskText}");
                    sb.AppendLine($"   • Time         : {time}");
                    sb.AppendLine($"   • Account      : {targetUser}");
                    sb.AppendLine($"   • Logon Method : {logonDesc}");
                    sb.AppendLine($"   • Reason       : {reasonDesc} ({subStatus})");
                    sb.AppendLine($"   • Source IP    : {(string.IsNullOrEmpty(srcIp) ? "-" : srcIp)}");
                }

                return (label, summary, sb.ToString());
            }

            if (id == 4720)
            {
                string actor = ExtractField(@"Subject:", "Account Name");
                string newAcc = ExtractField(@"New Account:", "Account Name");
                string label = arabic ? "🚨 إنشاء حساب مستخدم (4720)" : "🚨 User Created (4720)";
                string summary = arabic
                    ? $"🚨 تم إنشاء حساب جديد: {newAcc} • بواسطة: {actor}"
                    : $"🚨 New user created: {newAcc} • By: {actor}";
                string header = arabic
                    ? $"📌 ملخص الحدث:\n   • التقييم: 🚨 تم إنشاء حساب مستخدم جديد على الجهاز ({newAcc}) بواسطة ({actor}). تأكد أنك من قام بهذا الإجراء."
                    : $"📌 Summary:\n   • Assessment: 🚨 A new user account ({newAcc}) was created by ({actor}). Verify this was authorized.";
                return (label, summary, header);
            }

            if (id == 4732)
            {
                string actor = ExtractField(@"Subject:", "Account Name");
                string member = ExtractField(@"Member:", "Account Name");
                if (string.IsNullOrEmpty(member)) member = ExtractField(@"Member:", "Security ID");
                string group = ExtractField(@"Group:", "Group Name");
                string label = arabic ? "🚨 إضافة لمجموعة محلية (4732)" : "🚨 Added to Local Group (4732)";
                string summary = arabic
                    ? $"🚨 إضافة العضو ({member}) إلى مجموعة ({group}) • بواسطة: {actor}"
                    : $"🚨 Member ({member}) added to group ({group}) • By: {actor}";
                string header = arabic
                    ? $"📌 ملخص الحدث:\n   • التقييم: 🚨 تم منح صلاحيات جديدة بإضافة ({member}) إلى المجموعة ({group}) بواسطة ({actor}). راجع صلاحيات المسؤولين إذا لم تتعرف عليه."
                    : $"📌 Summary:\n   • Assessment: 🚨 Member ({member}) was added to local group ({group}) by ({actor}). Review Administrators if unexpected.";
                return (label, summary, header);
            }

            string firstLine = msg.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            return ("Event " + id, firstLine, "");
        }

        // 3. Active ESTABLISHED Network Connections (deadlock-free netstat -ano + PID resolution)
        public static List<ActiveConnectionRow> GetEstablishedConnections()
        {
            var rows = new List<ActiveConnectionRow>();
            try
            {
                var procMap = new Dictionary<int, string>();
                Process[] procs = Process.GetProcesses();
                try
                {
                    foreach (var p in procs)
                    {
                        try { procMap[p.Id] = p.ProcessName; } catch { }
                    }
                }
                finally
                {
                    foreach (var p in procs) { try { p.Dispose(); } catch { } }
                }

                var res = SystemEngine.RunHiddenArgs("netstat.exe", new[] { "-ano" }, 10000);
                string output = res.StdOut ?? "";

                foreach (var rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (rawLine.IndexOf("ESTABLISHED", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var parts = rawLine.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 5) continue;

                    string proto = parts[0];
                    string local = parts[1];
                    string remote = parts[2];
                    string state = parts[3];
                    int.TryParse(parts[4], out int pid);

                    string pName = pid == 0 ? "System Idle"
                                 : pid == 4 ? "System"
                                 : procMap.TryGetValue(pid, out string found) ? found : "Unknown";

                    rows.Add(new ActiveConnectionRow
                    {
                        Protocol = proto,
                        LocalAddress = local,
                        RemoteAddress = remote,
                        RemoteIpOnly = ExtractIp(remote),
                        State = state,
                        Pid = pid,
                        ProcessName = pName
                    });
                }
            }
            catch { }
            return rows.OrderBy(r => r.ProcessName).ThenBy(r => r.RemoteAddress).ToList();
        }

        private static string ExtractIp(string endpoint)
        {
            if (string.IsNullOrWhiteSpace(endpoint)) return "";
            if (endpoint.StartsWith("["))
            {
                int close = endpoint.IndexOf(']');
                return close > 1 ? endpoint.Substring(1, close - 1) : endpoint;
            }
            int colon = endpoint.LastIndexOf(':');
            return colon > 0 ? endpoint.Substring(0, colon) : endpoint;
        }

        private static readonly HashSet<string> ProtectedSystemProcessNames =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "System", "Idle", "System Idle", "Registry", "smss", "csrss", "wininit",
                "services", "lsass", "lsaiso", "winlogon", "svchost", "dwm", "fontdrvhost",
                "Memory Compression", "Secure System", "MsMpEng", "NisSrv",
                "SecurityHealthService", "MouAla_Care"
            };

        public static bool IsProtectedSystemProcessName(string processName)
            => string.IsNullOrWhiteSpace(processName) || ProtectedSystemProcessNames.Contains(processName.Trim());

        // SECURITY (v9.9.1): Verify PID still belongs to the expected non-critical process before terminating.
        public static (bool Success, string Message) TryTerminateConnectionProcess(int pid, string expectedProcessName, bool arabic)
        {
            if (pid <= 4 || pid == Environment.ProcessId)
                return (false, arabic ? "لا يمكن إنهاء عملية نظام أساسية أو عملية البرنامج نفسها." : "Cannot terminate a core system process or MouAla Care itself.");

            if (IsProtectedSystemProcessName(expectedProcessName))
                return (false, arabic ? $"تم حظر إنهاء عملية النظام المحمية '{expectedProcessName}'." : $"Blocked termination of protected system process '{expectedProcessName}'.");

            try
            {
                using (var proc = Process.GetProcessById(pid))
                {
                    string actualName = proc.ProcessName ?? "";
                    if (IsProtectedSystemProcessName(actualName))
                        return (false, arabic ? $"تم حظر إنهاء عملية النظام المحمية '{actualName}'." : $"Blocked termination of protected system process '{actualName}'.");

                    if (!string.Equals(actualName, expectedProcessName?.Trim(), StringComparison.OrdinalIgnoreCase))
                        return (false, arabic
                            ? $"تم إلغاء الإنهاء: رقم العملية PID {pid} تغيّر من '{expectedProcessName}' إلى '{actualName}'."
                            : $"Termination aborted: PID {pid} no longer matches '{expectedProcessName}' (now '{actualName}').");

                    proc.Kill();
                    return (true, arabic
                        ? $"تم إنهاء العملية '{actualName}' (PID {pid}) بنجاح."
                        : $"Terminated '{actualName}' (PID {pid}).");
                }
            }
            catch (ArgumentException)
            {
                return (false, arabic ? $"العملية (PID {pid}) لم تعد تعمل." : $"Process (PID {pid}) has already exited.");
            }
            catch (Exception ex)
            {
                return (false, (arabic ? "تعذّر إنهاء العملية: " : "Failed to terminate process: ") + ex.Message);
            }
        }

    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MouAlaCare.Models;

namespace MouAlaCare.Services
{
    public static class SecurityAuditEngine
    {
        private static string GetJsonString(JsonElement el, string prop)
        {
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v))
            {
                if (v.ValueKind == JsonValueKind.String) return v.GetString() ?? "";
                if (v.ValueKind == JsonValueKind.Null || v.ValueKind == JsonValueKind.Undefined) return "";
                return v.ToString();
            }
            return "";
        }

        private static int GetJsonInt(JsonElement el, string prop)
        {
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v))
            {
                if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n)) return n;
                if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out int n2)) return n2;
            }
            return 0;
        }

        // 1. Local Administrators Group Audit (SID S-1-5-32-544, Defender/EDR-safe temp .ps1)
        public static List<AdminMemberRow> GetLocalAdministrators()
        {
            var rows = new List<AdminMemberRow>();
            try
            {
                string ps =
                    "$g = Get-LocalGroup -SID 'S-1-5-32-544' -ErrorAction SilentlyContinue; " +
                    "$m = if ($g) { Get-LocalGroupMember -Group $g -ErrorAction SilentlyContinue } else { Get-LocalGroupMember -Group 'Administrators' -ErrorAction SilentlyContinue }; " +
                    "if ($m) { $m | ForEach-Object { [PSCustomObject]@{ Name=$_.Name; ObjectClass=[string]$_.ObjectClass; PrincipalSource=[string]$_.PrincipalSource; Sid=if($_.SID){$_.SID.Value}else{''} } } | ConvertTo-Json -Compress }";

                var res = SystemEngine.RunHiddenPowerShellScript(ps, 20000);
                string json = (res.StdOut ?? "").Trim();
                if (string.IsNullOrWhiteSpace(json)) return rows;

                void ParseOne(JsonElement el)
                {
                    rows.Add(new AdminMemberRow
                    {
                        Name = GetJsonString(el, "Name"),
                        ObjectClass = GetJsonString(el, "ObjectClass"),
                        PrincipalSource = GetJsonString(el, "PrincipalSource"),
                        Sid = GetJsonString(el, "Sid")
                    });
                }

                using (var doc = JsonDocument.Parse(json))
                {
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                        foreach (var el in doc.RootElement.EnumerateArray()) ParseOne(el);
                    else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                        ParseOne(doc.RootElement);
                }
            }
            catch { }
            return rows;
        }

        // 2. Security Log Audit (Event IDs: 4625, 4720, 4732 — Smart Arabic/English parser)
        public static List<SecurityEventRow> GetSecurityAuditEvents(bool arabic)
        {
            var rows = new List<SecurityEventRow>();
            try
            {
                string ps =
                    "$ev = Get-WinEvent -FilterHashtable @{LogName='Security'; Id=4720,4732,4625} -MaxEvents 50 -ErrorAction SilentlyContinue; " +
                    "if ($ev) { $ev | ForEach-Object { [PSCustomObject]@{ Time=$_.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss'); Id=$_.Id; Message=[string]$_.Message } } | ConvertTo-Json -Compress }";

                var res = SystemEngine.RunHiddenPowerShellScript(ps, 25000);
                string json = (res.StdOut ?? "").Trim();
                if (string.IsNullOrWhiteSpace(json)) return rows;

                void ParseOne(JsonElement el)
                {
                    int id = GetJsonInt(el, "Id");
                    string time = GetJsonString(el, "Time");
                    string msg = GetJsonString(el, "Message");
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

                using (var doc = JsonDocument.Parse(json))
                {
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                        foreach (var el in doc.RootElement.EnumerateArray()) ParseOne(el);
                    else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                        ParseOne(doc.RootElement);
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

                var res = SystemEngine.RunHidden("netstat.exe", "-ano", 10000);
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
    }
}

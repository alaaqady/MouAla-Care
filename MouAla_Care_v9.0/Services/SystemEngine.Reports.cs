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
        public static string ExportDiagnosticsCsv(List<BsodCrashRow> rows, bool arabic)
        {
            string path = Path.Combine(GetReportsDirectory(), $"MouAlaCare_Diagnostics_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            string[] headers = arabic
                ? new[] { "الوقت", "النوع", "السجل", "المصدر", "رقم الحدث", "الخطورة", "التقييم", "التفاصيل" }
                : new[] { "Time", "Type", "Log", "Source", "Event ID", "Severity", "Assessment", "Details" };
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", headers.Select(CsvEscape)));
            foreach (var r in rows ?? new List<BsodCrashRow>())
                sb.AppendLine(string.Join(",", new[] { r.Time, r.Type, r.LogName, r.Source, r.EventId, r.Severity, r.Assessment, r.Detail }.Select(CsvEscape)));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return path;
        }

        // SECURITY (v9.4.0): Neutralize CSV / Excel Formula Injection (=, +, -, @, TAB, CR)
        public static string CsvEscape(string value)
        {
            string v = value ?? "";
            string trimmedStart = v.TrimStart(' ');
            if (v.Length > 0 && ("=+-@\t\r".IndexOf(v[0]) >= 0 || (trimmedStart.Length > 0 && "=+-@\t\r".IndexOf(trimmedStart[0]) >= 0)))
            {
                v = "'" + v;
            }
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }

        // ─────────────────────────────────────────────────────────────────────
        // v10 report design system: one shared, print-ready look for every HTML report.
        // ─────────────────────────────────────────────────────────────────────
        private const string RptStyles = @"
:root{--ink:#0f172a;--ink2:#334155;--muted:#64748b;--line:#e2e8f0;--panel:#f8fafc;--card:#ffffff;--accent:#0e7490;--good:#15803d;--goodbg:#dcfce7;--warn:#b45309;--warnbg:#fef3c7;--bad:#b91c1c;--badbg:#fee2e2;--mutedbg:#f1f5f9}
*{box-sizing:border-box}
html{background:#e9eef4}
body{margin:0;padding:28px 16px 40px;font-family:'Segoe UI',Tahoma,Arial,sans-serif;color:var(--ink);font-size:13px;line-height:1.55;-webkit-print-color-adjust:exact;print-color-adjust:exact}
.toolbar{max-width:1000px;margin:0 auto 12px;display:flex;justify-content:flex-end}
.btn{background:var(--accent);color:#fff;border:0;border-radius:10px;padding:9px 18px;font:600 12.5px 'Segoe UI',Tahoma,Arial,sans-serif;cursor:pointer}
.page{max-width:1000px;margin:0 auto;background:var(--card);border-radius:18px;overflow:hidden;box-shadow:0 12px 40px rgba(15,23,42,.12)}
.hero{background:linear-gradient(135deg,#0b1220 0%,#0e3b47 58%,#0e7490 100%);color:#f8fafc;padding:30px 36px 26px}
.kicker{display:inline-flex;align-items:center;gap:8px;font-size:11px;letter-spacing:.14em;text-transform:uppercase;color:#a5f3fc;font-weight:700}
.kicker i{display:inline-block;width:8px;height:8px;border-radius:50%;background:#22d3ee;box-shadow:0 0 0 4px rgba(34,211,238,.18)}
.hero h1{margin:10px 0 4px;font-size:27px;font-weight:700;letter-spacing:-.01em}
.hero .sub{color:#cbd5e1;font-size:13px}
.verdict{display:inline-block;margin-top:14px;padding:6px 14px;border-radius:999px;font-weight:700;font-size:12.5px}
.v-good{background:#dcfce7;color:#14532d}.v-warn{background:#fef3c7;color:#78350f}.v-bad{background:#fee2e2;color:#7f1d1d}.v-muted{background:#e2e8f0;color:#334155}
.chips{display:flex;flex-wrap:wrap;gap:8px;margin-top:16px}
.chip{background:rgba(255,255,255,.10);border:1px solid rgba(255,255,255,.16);color:#e2e8f0;border-radius:999px;padding:4px 12px;font-size:12px}
.chip b{color:#fff;font-weight:600}
.body{padding:24px 36px 6px}
.kpis{display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:12px}
.kpi{border:1px solid var(--line);border-radius:14px;padding:14px 16px;background:var(--panel)}
.kpi .k{font-size:11px;color:var(--muted);text-transform:uppercase;letter-spacing:.06em;font-weight:700}
.kpi .v{font-size:24px;font-weight:700;margin-top:4px;letter-spacing:-.02em;color:var(--ink)}
.kpi .s{font-size:12px;color:var(--muted);margin-top:2px;overflow-wrap:anywhere}
.bar{height:6px;border-radius:99px;background:#e2e8f0;margin-top:10px;overflow:hidden}
.bar>i{display:block;height:100%;border-radius:99px;background:var(--accent)}
.t-good{color:var(--good)!important}.t-warn{color:var(--warn)!important}.t-bad{color:var(--bad)!important}
.bar>i.t-good{background:var(--good)}.bar>i.t-warn{background:#f59e0b}.bar>i.t-bad{background:var(--bad)}
.section{margin:24px 0 8px;page-break-inside:avoid}
.sec-h{display:flex;align-items:center;justify-content:space-between;margin:0 0 10px}
.sec-h h2{margin:0;font-size:15px;font-weight:700}
.count{font-size:11.5px;font-weight:700;color:var(--muted);background:var(--panel);border:1px solid var(--line);border-radius:999px;padding:2px 10px}
.scroll{overflow-x:auto}
table{width:100%;border-collapse:separate;border-spacing:0;border:1px solid var(--line);border-radius:12px;overflow:hidden;font-size:12.5px}
th{background:var(--panel);color:var(--muted);font-weight:700;font-size:11px;text-transform:uppercase;letter-spacing:.05em;text-align:start;padding:9px 12px;border-bottom:1px solid var(--line)}
td{padding:9px 12px;border-bottom:1px solid var(--line);text-align:start;vertical-align:top;color:var(--ink2)}
tr:last-child td{border-bottom:0}
td.k{width:30%;color:var(--ink);font-weight:600;background:#fcfdfe}
.mono{font-family:Consolas,'Courier New',monospace;font-size:12px}
.badge{display:inline-block;padding:2px 10px;border-radius:999px;font-size:11.5px;font-weight:700;white-space:nowrap}
.b-good{color:var(--good);background:var(--goodbg)}.b-warn{color:var(--warn);background:var(--warnbg)}.b-bad{color:var(--bad);background:var(--badbg)}.b-muted{color:var(--muted);background:var(--mutedbg)}
.num{display:inline-flex;align-items:center;justify-content:center;width:26px;height:26px;border-radius:8px;background:#e0f2f1;color:var(--accent);font-weight:700;font-size:12px}
.foot{display:flex;justify-content:space-between;gap:12px;flex-wrap:wrap;padding:16px 36px 22px;margin-top:14px;border-top:1px solid var(--line);color:var(--muted);font-size:11.5px}
@page{size:A4;margin:12mm}
@media print{html,body{background:#fff}body{padding:0}.toolbar{display:none}.page{box-shadow:none;border-radius:0;max-width:none}.section{page-break-inside:avoid}tr{page-break-inside:avoid}}
@media (max-width:640px){.body,.hero{padding-left:20px;padding-right:20px}}
";

        private static string RptEsc(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "—" : WebUtility.HtmlEncode(value.Trim());
        }

        private static string RptBadge(string text, string tone)
        {
            return "<span class='badge b-" + tone + "'>" + RptEsc(text) + "</span>";
        }

        private static string RptPctTone(double pct)
        {
            if (double.IsNaN(pct)) return "good";
            return pct >= 85 ? "bad" : pct >= 60 ? "warn" : "good";
        }

        private static string RptLevelTone(string level)
        {
            string l = (level ?? "").ToUpperInvariant();
            if (l.Contains("CRIT")) return "bad";
            if (l.Contains("WARN")) return "warn";
            if (l == "OK") return "good";
            return "muted";
        }

        private static string RptLevelText(string level, bool ar)
        {
            string l = (level ?? "").ToUpperInvariant();
            if (l.Contains("CRIT")) return ar ? "حرج" : "Critical";
            if (l.Contains("WARN")) return ar ? "تحذير" : "Warning";
            if (l == "OK") return ar ? "سليم" : "OK";
            return string.IsNullOrWhiteSpace(level) ? "—" : level;
        }

        private static string RptSmartTone(string status)
        {
            string s = (status ?? "").ToLowerInvariant();
            if (s.Contains("bad") || s.Contains("fail") || s.Contains("critical") || s.Contains("replace")) return "bad";
            if (s.Contains("caution") || s.Contains("warn") || s.Contains("predict")) return "warn";
            if (s.Contains("good") || s.Contains("healthy") || s == "ok") return "good";
            return "muted";
        }

        private static string RptKpi(string label, string value, string sub, double? percent, string tone)
        {
            var sb = new StringBuilder();
            sb.Append("<div class='kpi'><div class='k'>").Append(RptEsc(label)).Append("</div>");
            sb.Append("<div class='v t-").Append(tone).Append("'>").Append(RptEsc(value)).Append("</div>");
            sb.Append("<div class='s'>").Append(RptEsc(sub)).Append("</div>");
            if (percent.HasValue && !double.IsNaN(percent.Value))
            {
                int width = (int)Math.Round(Math.Max(0, Math.Min(100, percent.Value)));
                sb.Append("<div class='bar'><i class='t-").Append(tone).Append("' style='width:").Append(width).Append("%'></i></div>");
            }
            sb.Append("</div>");
            return sb.ToString();
        }

        private static string RptHero(string kicker, string title, string subtitle, string verdictHtml, List<(string Label, string Value)> chips)
        {
            var sb = new StringBuilder("<header class='hero'>");
            sb.Append("<span class='kicker'><i></i>").Append(RptEsc(kicker)).Append("</span>");
            sb.Append("<h1>").Append(RptEsc(title)).Append("</h1>");
            if (!string.IsNullOrWhiteSpace(subtitle))
                sb.Append("<div class='sub'>").Append(RptEsc(subtitle)).Append("</div>");
            if (!string.IsNullOrEmpty(verdictHtml))
                sb.Append(verdictHtml);
            if (chips != null && chips.Count > 0)
            {
                sb.Append("<div class='chips'>");
                foreach (var c in chips)
                    sb.Append("<span class='chip'>").Append(RptEsc(c.Label)).Append(": <b>").Append(RptEsc(c.Value)).Append("</b></span>");
                sb.Append("</div>");
            }
            return sb.Append("</header>").ToString();
        }

        private static string RptSection(string title, string countText, string innerHtml)
        {
            string count = string.IsNullOrEmpty(countText) ? "" : "<span class='count'>" + RptEsc(countText) + "</span>";
            return "<section class='section'><div class='sec-h'><h2>" + RptEsc(title) + "</h2>" + count + "</div>" + innerHtml + "</section>";
        }

        // Rows arrive with values already HTML-encoded by the caller.
        private static string RptKv(IEnumerable<(string Key, string ValueHtml)> rows)
        {
            var sb = new StringBuilder("<table>");
            foreach (var r in rows)
                sb.Append("<tr><td class='k'>").Append(RptEsc(r.Key)).Append("</td><td>").Append(r.ValueHtml).Append("</td></tr>");
            return sb.Append("</table>").ToString();
        }

        private static string RptDocument(string title, bool ar, string heroHtml, string bodyHtml, string footerLeft)
        {
            var sb = new StringBuilder();
            sb.Append("<!doctype html><html dir='").Append(ar ? "rtl" : "ltr").Append("' lang='").Append(ar ? "ar" : "en").Append("'>");
            sb.Append("<head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>");
            sb.Append("<title>").Append(RptEsc(title)).Append("</title>");
            sb.Append("<style>").Append(RptStyles).Append("</style></head><body>");
            sb.Append("<div class='toolbar'><button class='btn' onclick='window.print()'>")
              .Append(ar ? "طباعة التقرير" : "Print report").Append("</button></div>");
            sb.Append("<main class='page'>").Append(heroHtml);
            sb.Append("<div class='body'>").Append(bodyHtml).Append("</div>");
            sb.Append("<footer class='foot'><span>").Append(RptEsc(footerLeft)).Append("</span>");
            sb.Append("<span>").Append(ar ? "أُنشئ محلياً على هذا الجهاز" : "Generated locally on this computer").Append("</span></footer>");
            sb.Append("</main></body></html>");
            return sb.ToString();
        }

        public static string ExportClientSessionReport(PcIdentitySummary id, List<string> actions, bool arabic)
        {
            string file = Path.Combine(GetReportsDirectory(), $"MouAlaCare_ClientReport_{DateTime.Now:yyyyMMdd_HHmmss}.html");
            bool ar = arabic;
            int count = actions?.Count ?? 0;

            var chips = new List<(string Label, string Value)>
            {
                (ar ? "الجهاز" : "Computer", Environment.MachineName),
                (ar ? "المستخدم / الفني" : "Technician / User", Environment.UserName),
                (ar ? "التاريخ" : "Date", DateTime.Now.ToString("yyyy-MM-dd HH:mm"))
            };

            string countLabel = ar ? count + " إجراء مُنفّذ" : count + " action(s) completed";
            string hero = RptHero(
                "MouAla Care v" + AppVersion + " · IT Pro",
                ar ? "تقرير الصيانة والعمليات" : "IT Maintenance & Session Report",
                ar ? "ملخص الجهاز والشبكة وسجل الإجراءات المنفّذة خلال الجلسة" : "Device and network summary with the actions completed this session",
                "<span class='verdict v-good'>" + RptEsc(countLabel) + "</span>",
                chips);

            var body = new StringBuilder();
            if (id != null)
            {
                body.Append(RptSection(ar ? "بيانات الجهاز والشبكة" : "PC & network", null, RptKv(new[]
                {
                    (ar ? "النطاق / مجموعة العمل" : "Domain / Workgroup", RptEsc(id.DomainOrWorkgroup)),
                    (ar ? "عنوان IP" : "Primary IP", "<span class='mono'>" + RptEsc(id.PrimaryIp) + "</span>"),
                    ("MAC", "<span class='mono'>" + RptEsc(id.EthernetMac) + "</span>"),
                    (ar ? "الأقراص" : "Disks", RptEsc(id.DiskSummary))
                })));
            }

            var rows = new StringBuilder();
            rows.Append("<div class='scroll'><table><tr><th style='width:64px'>#</th><th>")
                .Append(ar ? "الإجراء والوقت" : "Action & time").Append("</th></tr>");
            if (actions != null)
            {
                for (int i = 0; i < actions.Count; i++)
                    rows.Append("<tr><td><span class='num'>").Append(i + 1).Append("</span></td><td>")
                        .Append(RptEsc(actions[i])).Append("</td></tr>");
            }
            if (count == 0)
                rows.Append("<tr><td colspan='2' style='text-align:center;color:var(--muted)'>")
                    .Append(ar ? "لم تُنفّذ أي إجراءات في هذه الجلسة" : "No actions were completed in this session")
                    .Append("</td></tr>");
            rows.Append("</table></div>");
            body.Append(RptSection(ar ? "سجل الإجراءات المنفّذة" : "Completed actions", count + (ar ? " إجراء" : " action(s)"), rows.ToString()));

            string title = ar ? "تقرير عمل العميل" : "Client Work Report";
            string html = RptDocument(title, ar, hero, body.ToString(), "MouAla Care v" + AppVersion);
            File.WriteAllText(file, html, new UTF8Encoding(true));
            return file;
        }

        // SECURITY (v9.5.0): Removed elevated headless browser PDF generation; exports clean printable HTML directly.
        public static string ExportFullHtmlReport(HardwareSnapshot snap, PcIdentitySummary id, List<HealthFinding> findings, List<DiskSmartRow> disks, bool arabic = false)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string htmlFile = Path.Combine(GetReportsDirectory(), $"MouAlaCare_Report_{stamp}.html");
            bool ar = arabic;

            var findingList = findings ?? new List<HealthFinding>();
            int critical = findingList.Count(f => RptLevelTone(f.Level) == "bad");
            int warnings = findingList.Count(f => RptLevelTone(f.Level) == "warn");
            int oks = findingList.Count(f => RptLevelTone(f.Level) == "good");

            string verdictText;
            string verdictTone;
            if (findingList.Count == 0) { verdictText = ar ? "لا توجد نتائج لعرضها" : "No findings to report"; verdictTone = "muted"; }
            else if (critical > 0) { verdictText = ar ? "يحتاج إلى تدخل فوري" : "Needs immediate attention"; verdictTone = "bad"; }
            else if (warnings > 0) { verdictText = ar ? "يُنصح بمراجعة الملاحظات" : "Review recommended"; verdictTone = "warn"; }
            else { verdictText = ar ? "الجهاز بحالة جيدة" : "System looks healthy"; verdictTone = "good"; }

            var chips = new List<(string Label, string Value)>
            {
                (ar ? "الجهاز" : "Computer", Environment.MachineName),
                (ar ? "تاريخ التقرير" : "Generated", DateTime.Now.ToString("yyyy-MM-dd HH:mm"))
            };
            if (id != null && !string.IsNullOrWhiteSpace(id.DomainOrWorkgroup))
                chips.Add((ar ? "النطاق / مجموعة العمل" : "Domain / Workgroup", id.DomainOrWorkgroup));

            string title = ar ? "تقرير فحص النظام الشامل" : "Full System Health Report";
            string hero = RptHero(
                "MouAla Care v" + AppVersion + " · IT Pro",
                title,
                ar ? "حالة الهاردوير والشبكة والأقراص وأهم الملاحظات" : "Hardware, network, disk health and key findings",
                "<span class='verdict v-" + verdictTone + "'>" + RptEsc(verdictText) + "</span>",
                chips);

            var body = new StringBuilder();

            if (snap != null || findingList.Count > 0)
            {
                body.Append("<div class='kpis'>");
                if (snap != null)
                {
                    body.Append(RptKpi(ar ? "المعالج" : "CPU load", snap.CpuLoad.ToString("N1") + "%", snap.CpuName, snap.CpuLoad, RptPctTone(snap.CpuLoad)));
                    body.Append(RptKpi(ar ? "الذاكرة" : "Memory", snap.RamPercent.ToString("N0") + "%",
                        snap.RamUsedGB.ToString("N1") + " / " + snap.RamTotalGB.ToString("N1") + " GB", snap.RamPercent, RptPctTone(snap.RamPercent)));
                    body.Append(RptKpi(ar ? "استخدام قرص النظام" : "System drive used", snap.DrivePercent.ToString("N0") + "%",
                        ar ? "متاح " + snap.DriveFreeGB.ToString("N1") + " GB من " + snap.DriveTotalGB.ToString("N1") + " GB"
                           : snap.DriveFreeGB.ToString("N1") + " GB free of " + snap.DriveTotalGB.ToString("N1") + " GB",
                        snap.DrivePercent, RptPctTone(snap.DrivePercent)));
                }
                body.Append(RptKpi(ar ? "نتائج حرجة" : "Critical findings", critical.ToString(),
                    ar ? warnings + " تحذير · " + oks + " سليم" : warnings + " warnings · " + oks + " OK", null, critical > 0 ? "bad" : "good"));
                body.Append("</div>");
            }

            if (id != null)
            {
                body.Append(RptSection(ar ? "الشبكة والهوية" : "Network & identity", null, RptKv(new[]
                {
                    (ar ? "النطاق / مجموعة العمل" : "Domain / Workgroup", RptEsc(id.DomainOrWorkgroup)),
                    (ar ? "عنوان IP الأساسي" : "Primary IP", "<span class='mono'>" + RptEsc(id.PrimaryIp) + "</span>"),
                    ("MAC", "<span class='mono'>" + RptEsc(id.EthernetMac) + "</span>"),
                    (ar ? "الأقراص" : "Disks", RptEsc(id.DiskSummary))
                })));
            }

            if (snap != null)
            {
                body.Append(RptSection(ar ? "ملخص الهاردوير" : "Hardware summary", null, RptKv(new[]
                {
                    ("CPU", RptEsc(snap.CpuName)),
                    ("GPU", RptEsc(snap.GpuName)),
                    ("RAM", RptEsc(snap.RamUsedGB.ToString("N1") + " / " + snap.RamTotalGB.ToString("N1") + " GB (" + snap.RamPercent.ToString("N0") + "%)")),
                    (ar ? "النظام / اللوحة الأم" : "OS / Board", RptEsc(snap.OsCaption + " | " + snap.BoardName)),
                    (ar ? "مدة التشغيل" : "Uptime", RptEsc(snap.UptimeText))
                })));
            }

            if (findingList.Count > 0)
            {
                var rows = new StringBuilder();
                rows.Append("<div class='scroll'><table><tr><th style='width:110px'>")
                    .Append(ar ? "المستوى" : "Level").Append("</th><th>")
                    .Append(ar ? "الملاحظة" : "Finding").Append("</th><th>")
                    .Append(ar ? "التفاصيل" : "Details").Append("</th></tr>");
                foreach (var f in findingList)
                {
                    rows.Append("<tr><td>").Append(RptBadge(RptLevelText(f.Level, ar), RptLevelTone(f.Level)))
                        .Append("</td><td><b>").Append(RptEsc(f.Title)).Append("</b></td><td>")
                        .Append(RptEsc(f.Detail)).Append("</td></tr>");
                }
                rows.Append("</table></div>");
                body.Append(RptSection(ar ? "نتائج فحص صحة الجهاز" : "Health findings", findingList.Count + (ar ? " نتيجة" : " item(s)"), rows.ToString()));
            }

            if (disks != null && disks.Count > 0)
            {
                string[] heads = ar
                    ? new[] { "القرص", "الموديل", "النوع", "الحجم", "الحالة", "العمر المتبقي", "الحرارة", "ساعات العمل", "الأخطاء" }
                    : new[] { "Disk", "Model", "Type", "Size", "Status", "Life left", "Temp", "Hours", "Errors" };
                var rows = new StringBuilder();
                rows.Append("<div class='scroll'><table><tr>");
                foreach (var h in heads) rows.Append("<th>").Append(RptEsc(h)).Append("</th>");
                rows.Append("</tr>");
                foreach (var d in disks)
                {
                    rows.Append("<tr><td>").Append(RptEsc(d.DiskIndex)).Append("</td><td>").Append(RptEsc(d.Model))
                        .Append("</td><td>").Append(RptEsc(d.MediaType)).Append("</td><td>").Append(RptEsc(d.SizeText))
                        .Append("</td><td>").Append(RptBadge(d.HealthStatus, RptSmartTone(d.HealthStatus)))
                        .Append("</td><td>").Append(RptEsc(d.HealthRemainText)).Append("</td><td>").Append(RptEsc(d.TempText))
                        .Append("</td><td>").Append(RptEsc(d.PowerOnHoursText)).Append("</td><td>").Append(RptEsc(d.ErrorsText))
                        .Append("</td></tr>");
                }
                rows.Append("</table></div>");
                body.Append(RptSection(ar ? "صحة الأقراص SMART" : "SMART disk health", disks.Count + (ar ? " قرص" : " disk(s)"), rows.ToString()));
            }

            string html = RptDocument(title, ar, hero, body.ToString(), "MouAla Care v" + AppVersion);
            File.WriteAllText(htmlFile, html, new UTF8Encoding(true));
            return htmlFile;
        }

    }
}

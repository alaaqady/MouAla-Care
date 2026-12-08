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

        private static string CsvEscape(string value)
        {
            string v = value ?? "";
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }

        public static string ExportClientSessionReport(PcIdentitySummary id, List<string> actions, bool arabic)
        {
            string file = Path.Combine(GetReportsDirectory(), $"MouAlaCare_ClientReport_{DateTime.Now:yyyyMMdd_HHmmss}.html");
            var sb = new StringBuilder();
            string dirAttr = arabic ? "rtl" : "ltr";
            sb.AppendLine($"<!doctype html><html dir='{dirAttr}'><head><meta charset='utf-8'><title>MouAla Care — Client Work Report</title>");
            sb.AppendLine("<style>body{font-family:Segoe UI,Arial;background:#f8fafc;color:#0f172a;margin:32px;max-width:920px}h1{color:#0284c7;margin-bottom:4px}h2{color:#0f172a;border-bottom:2px solid #e2e8f0;padding-bottom:6px;margin-top:24px}.meta{color:#475569;font-size:13px;margin-bottom:18px}.btn{background:#0284c7;color:#fff;border:none;padding:9px 18px;border-radius:8px;cursor:pointer;font-weight:bold;font-size:13px}table{border-collapse:collapse;width:100%;margin-top:10px;background:#fff;box-shadow:0 1px 3px rgba(0,0,0,.08)}th,td{border:1px solid #cbd5e1;padding:9px 12px;text-align:start;font-size:13px}th{background:#f1f5f9;color:#0f172a}@media print{.no-print{display:none}body{margin:12px}}</style></head><body>");
            sb.AppendLine($"<div class='no-print' style='float:{(arabic ? "left" : "right")}'><button class='btn' onclick='window.print()'>{(arabic ? "🖨 طباعة / حفظ كـ PDF" : "🖨 Print / Save as PDF")}</button></div>");
            sb.AppendLine($"<h1>{(arabic ? "تقرير الصيانة والعمليات — MouAla Care v{AppVersion} IT Pro" : "IT Maintenance & Session Report — MouAla Care v{AppVersion} IT Pro")}</h1>");
            sb.AppendLine($"<div class='meta'><b>{(arabic ? "التاريخ:" : "Date:")}</b> {DateTime.Now:yyyy-MM-dd HH:mm:ss} &nbsp;|&nbsp; <b>{(arabic ? "اسم الجهاز:" : "Computer:")}</b> {WebUtility.HtmlEncode(Environment.MachineName)} &nbsp;|&nbsp; <b>{(arabic ? "المستخدم:" : "Technician/User:")}</b> {WebUtility.HtmlEncode(Environment.UserName)}</div>");
            if (id != null)
            {
                sb.AppendLine($"<h2>{(arabic ? "بيانات الجهاز والشبكة" : "PC & Network Summary")}</h2><table>");
                sb.AppendLine($"<tr><th>{(arabic ? "النطاق / مجموعة العمل" : "Domain / Workgroup")}</th><td>{WebUtility.HtmlEncode(id.DomainOrWorkgroup)}</td></tr>");
                sb.AppendLine($"<tr><th>{(arabic ? "عنوان الشبكة IP" : "Primary IP")}</th><td>{WebUtility.HtmlEncode(id.PrimaryIp)}</td></tr>");
                sb.AppendLine($"<tr><th>MAC</th><td>{WebUtility.HtmlEncode(id.EthernetMac)}</td></tr>");
                sb.AppendLine($"<tr><th>{(arabic ? "الأقراص" : "Disks")}</th><td>{WebUtility.HtmlEncode(id.DiskSummary)}</td></tr></table>");
            }
            sb.AppendLine($"<h2>{(arabic ? "سجل الإجراءات المنفّذة خلال الجلسة" : "Completed Actions Log")} ({actions?.Count ?? 0})</h2>");
            sb.AppendLine($"<table><tr><th style='width:55px'>#</th><th>{(arabic ? "الإجراء والوقت" : "Timestamp & Action")}</th></tr>");
            if (actions != null)
            {
                for (int i = 0; i < actions.Count; i++)
                    sb.AppendLine($"<tr><td>{i + 1}</td><td>{WebUtility.HtmlEncode(actions[i])}</td></tr>");
            }
            sb.AppendLine("</table></body></html>");
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
            return file;
        }

        public static string ExportFullHtmlReport(HardwareSnapshot snap, PcIdentitySummary id, List<HealthFinding> findings, List<DiskSmartRow> disks)
        {
            string file = Path.Combine(GetReportsDirectory(), $"MouAlaCare_Report_{DateTime.Now:yyyyMMdd_HHmmss}.html");
            var sb = new StringBuilder();
            sb.AppendLine("<!doctype html><html><head><meta charset='utf-8'><title>MouAla Care IT Pro Report</title>");
            sb.AppendLine("<style>body{font-family:Segoe UI,Arial;background:#0b0e17;color:#f0f4fc;margin:28px}h1,h2{color:#22d3ee}table{border-collapse:collapse;width:100%;margin-bottom:22px;background:#131826}th,td{border:1px solid #263048;padding:8px;text-align:left}th{background:#1b2234;color:#22d3ee}</style></head><body>");
            sb.AppendLine($"<h1>MouAla Care v{AppVersion} IT Pro — System Report</h1><p><b>Computer:</b> {WebUtility.HtmlEncode(Environment.MachineName)} | <b>Generated:</b> {DateTime.Now:yyyy-MM-dd HH:mm:ss}</p>");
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


        private static string FindChromiumBrowser()
        {
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string la   = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] candidates =
            {
                Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(pf64, @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(pf64, @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(la,   @"Google\Chrome\Application\chrome.exe")
            };
            foreach (var c in candidates)
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            return null;
        }

        public static (string FilePath, bool IsPdf) ExportFullPdfReport(HardwareSnapshot snap, PcIdentitySummary id, List<HealthFinding> findings, List<DiskSmartRow> disks, bool arabic)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string pdfFile = Path.Combine(GetReportsDirectory(), $"MouAlaCare_Report_{stamp}.pdf");
            string tmpHtml = Path.Combine(GetReportsDirectory(), $"MouAlaCare_Report_{stamp}.html");

            string dirAttr = arabic ? "rtl" : "ltr";
            var sb = new StringBuilder();
            sb.AppendLine($"<!doctype html><html dir='{dirAttr}'><head><meta charset='utf-8'><title>MouAla Care IT Pro Report</title>");
            sb.AppendLine("<style>@page{size:A4;margin:14mm}body{font-family:'Segoe UI',Arial,sans-serif;background:#ffffff;color:#0f172a;margin:20px;line-height:1.45}h1{color:#0284c7;margin:0 0 6px 0;font-size:22px}h2{color:#0f172a;border-bottom:2px solid #e2e8f0;padding-bottom:4px;margin:18px 0 8px 0;font-size:15px}.meta{color:#475569;font-size:12.5px;margin-bottom:14px}table{border-collapse:collapse;width:100%;margin-bottom:14px;font-size:12px}th,td{border:1px solid #cbd5e1;padding:7px 9px;text-align:start}th{background:#f1f5f9;color:#0f172a;font-weight:600}.btn{background:#0284c7;color:#fff;border:none;padding:8px 16px;border-radius:6px;cursor:pointer;font-weight:bold;font-size:12.5px}@media print{.no-print{display:none}body{margin:0}}</style></head><body>");
            sb.AppendLine($"<div class='no-print' style='float:{(arabic ? "left" : "right")}'><button class='btn' onclick='window.print()'>{(arabic ? "🖨 طباعة / حفظ كـ PDF" : "🖨 Print / Save as PDF")}</button></div>");
            sb.AppendLine($"<h1>{(arabic ? $"تقرير فحص النظام الشامل — MouAla Care v{AppVersion} IT Pro" : $"MouAla Care v{AppVersion} IT Pro — System Report")}</h1>");
            sb.AppendLine($"<div class='meta'><b>{(arabic ? "اسم الجهاز:" : "Computer:")}</b> {WebUtility.HtmlEncode(Environment.MachineName)} &nbsp;|&nbsp; <b>{(arabic ? "التاريخ:" : "Generated:")}</b> {DateTime.Now:yyyy-MM-dd HH:mm:ss}</div>");

            if (id != null)
            {
                sb.AppendLine($"<h2>{(arabic ? "بيانات الجهاز والشبكة" : "Network & Identity")}</h2><table><tr><th>{(arabic ? "البند" : "Field")}</th><th>{(arabic ? "القيمة" : "Value")}</th></tr>");
                sb.AppendLine($"<tr><td>{(arabic ? "الدومين / مجموعة العمل" : "Domain / Workgroup")}</td><td>{WebUtility.HtmlEncode(id.DomainOrWorkgroup)}</td></tr>");
                sb.AppendLine($"<tr><td>MAC</td><td>{WebUtility.HtmlEncode(id.EthernetMac)}</td></tr>");
                sb.AppendLine($"<tr><td>{(arabic ? "العنوان IP" : "Primary IP")}</td><td>{WebUtility.HtmlEncode(id.PrimaryIp)}</td></tr>");
                sb.AppendLine($"<tr><td>{(arabic ? "الأقراص" : "Disks")}</td><td>{WebUtility.HtmlEncode(id.DiskSummary)}</td></tr></table>");
            }
            if (snap != null)
            {
                sb.AppendLine($"<h2>{(arabic ? "ملخص الهاردوير" : "Hardware Summary")}</h2><table><tr><th>{(arabic ? "المكوّن" : "Component")}</th><th>{(arabic ? "التفاصيل" : "Details")}</th></tr>");
                sb.AppendLine($"<tr><td>{(arabic ? "المعالج CPU" : "CPU")}</td><td>{WebUtility.HtmlEncode(snap.CpuName)} ({snap.CpuLoad:N1}%)</td></tr>");
                sb.AppendLine($"<tr><td>{(arabic ? "كارت الشاشة GPU" : "GPU")}</td><td>{WebUtility.HtmlEncode(snap.GpuName)}</td></tr>");
                sb.AppendLine($"<tr><td>{(arabic ? "الذاكرة RAM" : "RAM")}</td><td>{snap.RamUsedGB:N1} / {snap.RamTotalGB:N1} GB ({snap.RamPercent:N0}%)</td></tr>");
                sb.AppendLine($"<tr><td>{(arabic ? "النظام / اللوحة الأم" : "OS / Board")}</td><td>{WebUtility.HtmlEncode(snap.OsCaption)} | {WebUtility.HtmlEncode(snap.BoardName)}</td></tr>");
                sb.AppendLine($"<tr><td>{(arabic ? "مدة التشغيل" : "Uptime")}</td><td>{WebUtility.HtmlEncode(snap.UptimeText)}</td></tr></table>");
            }
            if (findings != null && findings.Count > 0)
            {
                sb.AppendLine($"<h2>{(arabic ? "نتائج فحص صحة الجهاز" : "Health Findings")}</h2><table><tr><th>{(arabic ? "المستوى" : "Level")}</th><th>{(arabic ? "الملاحظة" : "Finding")}</th><th>{(arabic ? "التفاصيل" : "Details")}</th></tr>");
                foreach (var f in findings)
                    sb.AppendLine($"<tr><td>{WebUtility.HtmlEncode(f.Level)}</td><td>{WebUtility.HtmlEncode(f.Title)}</td><td>{WebUtility.HtmlEncode(f.Detail)}</td></tr>");
                sb.AppendLine("</table>");
            }
            if (disks != null && disks.Count > 0)
            {
                sb.AppendLine($"<h2>{(arabic ? "صحة الأقراص SMART" : "SMART Disk Health")}</h2><table><tr><th>{(arabic ? "القرص" : "Disk")}</th><th>{(arabic ? "الموديل" : "Model")}</th><th>{(arabic ? "النوع" : "Type")}</th><th>{(arabic ? "الحجم" : "Size")}</th><th>{(arabic ? "الحالة" : "Status")}</th><th>{(arabic ? "العمر المتبقي" : "Life")}</th><th>{(arabic ? "الحرارة" : "Temp")}</th><th>{(arabic ? "ساعات العمل" : "Hours")}</th><th>{(arabic ? "الأخطاء" : "Errors")}</th></tr>");
                foreach (var d in disks)
                    sb.AppendLine($"<tr><td>{WebUtility.HtmlEncode(d.DiskIndex)}</td><td>{WebUtility.HtmlEncode(d.Model)}</td><td>{WebUtility.HtmlEncode(d.MediaType)}</td><td>{WebUtility.HtmlEncode(d.SizeText)}</td><td>{WebUtility.HtmlEncode(d.HealthStatus)}</td><td>{WebUtility.HtmlEncode(d.HealthRemainText)}</td><td>{WebUtility.HtmlEncode(d.TempText)}</td><td>{WebUtility.HtmlEncode(d.PowerOnHoursText)}</td><td>{WebUtility.HtmlEncode(d.ErrorsText)}</td></tr>");
                sb.AppendLine("</table>");
            }
            sb.AppendLine("</body></html>");
            File.WriteAllText(tmpHtml, sb.ToString(), new UTF8Encoding(true));

            string browser = FindChromiumBrowser();
            if (!string.IsNullOrEmpty(browser))
            {
                try
                {
                    string fileUri = new Uri(tmpHtml).AbsoluteUri;
                    var psi = new ProcessStartInfo
                    {
                        FileName = browser,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    psi.ArgumentList.Add("--headless");
                    psi.ArgumentList.Add("--disable-gpu");
                    psi.ArgumentList.Add("--no-pdf-header-footer");
                    psi.ArgumentList.Add("--print-to-pdf=" + pdfFile);
                    psi.ArgumentList.Add(fileUri);

                    using (var p = Process.Start(psi))
                    {
                        if (p != null && !p.WaitForExit(20000))
                        {
                            try { p.Kill(true); } catch { }
                        }
                    }

                    if (File.Exists(pdfFile) && new FileInfo(pdfFile).Length > 1024)
                    {
                        try { File.Delete(tmpHtml); } catch { }
                        return (pdfFile, true);
                    }
                }
                catch { }
            }

            // Graceful fallback if no Chromium engine is present
            return (tmpHtml, false);
        }

    }
}

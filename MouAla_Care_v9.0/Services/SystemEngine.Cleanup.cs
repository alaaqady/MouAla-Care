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

        // Cleanup may only touch folders UNDER these roots and never a root itself.
        // Protects against a misconfigured TEMP (e.g. pointing at the profile or Desktop).
        private static bool IsSafeCleanupPath(string path)
        {
            try
            {
                string full = Path.GetFullPath(path).TrimEnd('\\');
                foreach (var root in new[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    WindowsDir
                })
                {
                    if (string.IsNullOrEmpty(root)) continue;
                    string r = Path.GetFullPath(root).TrimEnd('\\');
                    if (full.Length > r.Length &&
                        full.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
            catch { return false; }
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
                    if (!IsSafeCleanupPath(p)) continue;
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

    }
}

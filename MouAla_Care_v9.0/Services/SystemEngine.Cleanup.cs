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
                new CleanupCategory { Key = "utemp", NameEn = "User Temporary Files (%TEMP%)", NameAr = "ملفات المستخدم المؤقتة (%TEMP%)", Paths = new[] { Path.GetTempPath() }, MinAgeHours = 24, IsChecked = true },
                new CleanupCategory { Key = "wtemp", NameEn = "Windows Temp Folder", NameAr = "ملفات ويندوز المؤقتة (Windows\\Temp)", Paths = new[] { Path.Combine(wd, "Temp") }, MinAgeHours = 24, IsChecked = true },
                new CleanupCategory { Key = "shader", NameEn = "DirectX & GPU Shader Cache", NameAr = "ذاكرة الشيدر للكروت (Shader Cache)", Paths = new[] { Path.Combine(la, "D3DSCache"), Path.Combine(la, @"NVIDIA\DXCache"), Path.Combine(la, @"NVIDIA\GLCache"), Path.Combine(la, @"AMD\DxCache") }, MinAgeHours = 24, IsChecked = true },
                new CleanupCategory { Key = "thumb", NameEn = "Explorer Thumbnail Cache", NameAr = "ذاكرة الصور المصغّرة (Thumbnails)", Paths = new[] { Path.Combine(la, @"Microsoft\Windows\Explorer") }, Filter = "thumbcache_*.db", IsChecked = true },
                new CleanupCategory { Key = "wer", NameEn = "Windows Error Reporting (WER)", NameAr = "تقارير أخطاء ويندوز (WER)", Paths = new[] { Path.Combine(pd, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(pd, @"Microsoft\Windows\WER\ReportQueue") }, MinAgeHours = 24, IsChecked = true },
                new CleanupCategory { Key = "edge", NameEn = "Microsoft Edge Cache", NameAr = "ذاكرة متصفح Edge المؤقتة", Paths = new[] { Path.Combine(la, @"Microsoft\Edge\User Data\Default\Cache\Cache_Data") }, MinAgeHours = 24, IsChecked = false },
                new CleanupCategory { Key = "chrome", NameEn = "Google Chrome Cache", NameAr = "ذاكرة متصفح Chrome المؤقتة", Paths = new[] { Path.Combine(la, @"Google\Chrome\User Data\Default\Cache\Cache_Data") }, MinAgeHours = 24, IsChecked = false },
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
                    if (Directory.Exists(rb)) total += MeasureDirectorySafe(rb, null, null);
                }
                return total;
            }
            double sum = 0;
            if (cat.Paths != null)
            {
                foreach (var p in cat.Paths)
                {
                    if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                        sum += MeasureDirectorySafe(p, cat.Filter, CleanupCutoffUtc(cat));
                }
            }
            return sum;
        }

        private static DateTime? CleanupCutoffUtc(CleanupCategory cat)
            => cat != null && cat.MinAgeHours > 0 ? DateTime.UtcNow.AddHours(-cat.MinAgeHours) : (DateTime?)null;

        private static double MeasureDirectorySafe(string root, string filter, DateTime? cutoffUtc)
        {
            double bytes = 0;
            try
            {
                var opts = new System.IO.EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    RecurseSubdirectories = string.IsNullOrEmpty(filter),
                    AttributesToSkip = FileAttributes.ReparsePoint
                };
                string pat = string.IsNullOrEmpty(filter) ? "*" : filter;
                foreach (var file in Directory.EnumerateFiles(root, pat, opts))
                {
                    try
                    {
                        var info = new FileInfo(file);
                        if (cutoffUtc.HasValue && info.LastWriteTimeUtc > cutoffUtc.Value) continue;
                        bytes += info.Length;
                    }
                    catch { }
                }
            }
            catch { }
            return bytes;
        }

        // Delete eligible files without ever crossing a reparse point at any depth.
        // Directories are removed only when they become empty, so recent/active files are preserved.
        private static double DeleteDirectoryContentsSafe(string root, DateTime? cutoffUtc)
        {
            double deleted = 0;
            var opts = new System.IO.EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = false,
                AttributesToSkip = FileAttributes.ReparsePoint
            };

            foreach (var file in Directory.EnumerateFiles(root, "*", opts))
            {
                try
                {
                    if (IsReparsePoint(file)) continue;
                    var info = new FileInfo(file);
                    if (cutoffUtc.HasValue && info.LastWriteTimeUtc > cutoffUtc.Value) continue;
                    long length = info.Length;
                    File.Delete(file);
                    deleted += length;
                }
                catch { }
            }

            foreach (var dir in Directory.EnumerateDirectories(root, "*", opts))
            {
                try
                {
                    if (IsReparsePoint(dir)) continue;
                    deleted += DeleteDirectoryContentsSafe(dir, cutoffUtc);
                    // Non-recursive delete: succeeds only if the directory is now empty.
                    Directory.Delete(dir, false);
                }
                catch { }
            }
            return deleted;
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
            if (cat.IsRecycleBin)
            {
                double before = MeasureCategoryBytes(cat);
                var res = RunHiddenPowerShellScript(
                    "try { Clear-RecycleBin -Force -ErrorAction Stop; Write-Output 'RECYCLE_OK' } catch { Write-Error $_; exit 1 }",
                    30000);
                double after = MeasureCategoryBytes(cat);
                double freed = Math.Max(0, before - after);
                // If the command failed and nothing changed, report zero rather than the pre-clean size.
                return res.ExitCode == 0 || freed > 0 ? freed : 0;
            }

            double deleted = 0;
            DateTime? cutoffUtc = CleanupCutoffUtc(cat);
            if (cat.Paths != null)
            {
                foreach (var p in cat.Paths)
                {
                    if (string.IsNullOrWhiteSpace(p) || !Directory.Exists(p)) continue;
                    if (!IsSafeCleanupPath(p)) continue;
                    try
                    {
                        if (IsReparsePoint(p)) continue;
                        if (!string.IsNullOrEmpty(cat.Filter))
                        {
                            var opts = new System.IO.EnumerationOptions
                            {
                                IgnoreInaccessible = true,
                                RecurseSubdirectories = false,
                                AttributesToSkip = FileAttributes.ReparsePoint
                            };
                            foreach (var f in Directory.EnumerateFiles(p, cat.Filter, opts))
                            {
                                try
                                {
                                    if (IsReparsePoint(f)) continue;
                                    var info = new FileInfo(f);
                                    if (cutoffUtc.HasValue && info.LastWriteTimeUtc > cutoffUtc.Value) continue;
                                    long length = info.Length;
                                    File.Delete(f);
                                    deleted += length;
                                }
                                catch { }
                            }
                        }
                        else
                        {
                            deleted += DeleteDirectoryContentsSafe(p, cutoffUtc);
                        }
                    }
                    catch { }
                }
            }
            return deleted;
        }
    }
}

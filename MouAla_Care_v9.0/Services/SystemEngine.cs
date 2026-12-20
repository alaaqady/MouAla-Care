using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;
using MouAlaCare.Models;

namespace MouAlaCare.Services
{
    public static partial class SystemEngine
    {
        // UI/DPI (v9.9.5): Computes safe window bounds strictly inside the monitor WorkArea
        // so high-DPI laptops (e.g. 1920x1080 @ 150% = 1280x672, 1366x768) never clip the Title Bar.
        public static (double Left, double Top, double Width, double Height, double MinWidth, double MinHeight) ComputeFittedWindowBounds(
            double workLeft, double workTop, double workWidth, double workHeight,
            double desiredWidth, double desiredHeight,
            double desiredMinWidth, double desiredMinHeight,
            double margin = 16.0)
        {
            double safeWorkW = Math.Max(320.0, workWidth);
            double safeWorkH = Math.Max(240.0, workHeight);

            double availW = Math.Max(320.0, safeWorkW - (margin * 2.0));
            double availH = Math.Max(240.0, safeWorkH - (margin * 2.0));

            double effMinW = Math.Min(desiredMinWidth, availW);
            double effMinH = Math.Min(desiredMinHeight, availH);

            double width = Math.Max(effMinW, Math.Min(desiredWidth, availW));
            double height = Math.Max(effMinH, Math.Min(desiredHeight, availH));

            double left = workLeft + Math.Max(0.0, (safeWorkW - width) / 2.0);
            double top = workTop + Math.Max(0.0, (safeWorkH - height) / 2.0);

            return (Math.Floor(left), Math.Floor(top), Math.Floor(width), Math.Floor(height), Math.Floor(effMinW), Math.Floor(effMinH));
        }

        // Ctrl+K (v9.9.10): Multi-token Arabic/English keyword matcher for the Quick Command Launcher.
        public static bool MatchesCommandQuery(string title, string category, string keywords, string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            string haystack = ((title ?? "") + " " + (category ?? "") + " " + (keywords ?? "")).ToLowerInvariant();
            string[] tokens = query.Trim().ToLowerInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string token in tokens)
            {
                if (haystack.IndexOf(token, StringComparison.Ordinal) < 0)
                    return false;
            }
            return true;
        }

        public static string AppVersion
        {
            get
            {
                var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                return v != null ? $"{v.Major}.{v.Minor}.{v.Build}" : "11.0.0";
            }
        }

        public const string PortableFlagFileName = "portable.flag";

        public static bool IsPortableMode => IsPortableModeEnabled(AppContext.BaseDirectory);

        public static bool IsPortableModeEnabled(string appBaseDir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(appBaseDir)) return false;
                string fullBase = Path.GetFullPath(appBaseDir);
                if (HasReparsePointInExistingPath(fullBase)) return false;
                string flag = Path.Combine(fullBase, PortableFlagFileName);
                return File.Exists(flag) && !IsReparsePoint(flag);
            }
            catch { return false; }
        }

        public static (bool IsPortable, string DataDir, string ReportsDir) ResolveStoragePaths(string appBaseDir)
        {
            if (IsPortableModeEnabled(appBaseDir))
            {
                string fullBase = Path.GetFullPath(appBaseDir);
                string dataDir = Path.Combine(fullBase, "PortableData");
                string reportsDir = Path.Combine(dataDir, "Reports");
                return (true, dataDir, reportsDir);
            }

            string defaultData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MouAlaCare");
            string defaultReports = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MouAlaCare");
            return (false, defaultData, defaultReports);
        }

        public static (bool Success, string Message) SetPortableMode(bool enable, bool arabic, string appBaseDir = null, AppSettings currentSettings = null)
        {
            try
            {
                string root = Path.GetFullPath(string.IsNullOrWhiteSpace(appBaseDir) ? AppContext.BaseDirectory : appBaseDir);
                if (HasReparsePointInExistingPath(root))
                {
                    return (false, arabic
                        ? "تعذّر تغيير وضع الفلاشة المحمول لأن مجلد البرنامج يحتوي على رابط رمزي."
                        : "Refusing to toggle Portable Mode inside a reparse-point directory.");
                }

                string flagPath = Path.Combine(root, PortableFlagFileName);
                if (enable)
                {
                    string portableData = Path.Combine(root, "PortableData");
                    string portableReports = Path.Combine(portableData, "Reports");
                    Directory.CreateDirectory(portableData);
                    Directory.CreateDirectory(portableReports);
                    File.WriteAllText(
                        flagPath,
                        "# MouAla Care Portable Mode flag - settings, logs and reports are stored in .\\PortableData" + Environment.NewLine,
                        new UTF8Encoding(false));

                    if (currentSettings != null)
                    {
                        string portableSettings = Path.Combine(portableData, "settings.json");
                        string tmp = portableSettings + ".tmp";
                        string json = JsonSerializer.Serialize(currentSettings, new JsonSerializerOptions { WriteIndented = true });
                        File.WriteAllText(tmp, json, Encoding.UTF8);
                        File.Move(tmp, portableSettings, true);
                    }

                    return (true, arabic
                        ? $"تم تفعيل وضع الفلاشة المحمول (portable.flag). سيتم حفظ الإعدادات والتقارير داخل:\n{portableData}"
                        : $"Portable Mode enabled (portable.flag). Settings, logs and reports will be stored in:\n{portableData}");
                }
                else
                {
                    if (File.Exists(flagPath))
                        File.Delete(flagPath);

                    return (true, arabic
                        ? "تم إيقاف وضع الفلاشة المحمول وحذف ملف portable.flag. عاد الحفظ إلى مجلدات المستخدم القياسية."
                        : "Portable Mode disabled (portable.flag removed). Storage returned to standard user folders.");
                }
            }
            catch (Exception ex)
            {
                return (false, (arabic
                    ? "تعذّر تعديل ملف portable.flag (قد يكون القرص للقراءة فقط): "
                    : "Could not update portable.flag (media may be read-only): ") + ex.Message);
            }
        }

        public static string GetDataDirectory()
        {
            var resolved = ResolveStoragePaths(AppContext.BaseDirectory);
            try
            {
                Directory.CreateDirectory(resolved.DataDir);
                return resolved.DataDir;
            }
            catch
            {
                string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MouAlaCare");
                Directory.CreateDirectory(fallback);
                return fallback;
            }
        }

        public static bool IsReparsePoint(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            catch { return true; }
        }

        // SECURITY (v9.6.0): Fail-closed protected storage under ProgramData.
        // Creates new protected directories atomically with restricted ACLs (SYSTEM + Administrators only),
        // verifies owner, DACL protection, and explicit rules, and rejects any reparse point along the path.
        private static void EnsureNoReparsePointInPath(string path)
        {
            string fullPath = Path.GetFullPath(path);
            string root = Path.GetPathRoot(fullPath);
            if (string.IsNullOrWhiteSpace(root))
                throw new UnauthorizedAccessException("Could not determine protected storage path root.");

            string current = root;
            foreach (string part in fullPath.Substring(root.Length).Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                if (IsReparsePoint(current))
                    throw new UnauthorizedAccessException("Refusing to use a protected path containing a reparse point: " + current);
            }
        }

        private static DirectorySecurity BuildProtectedDirectorySecurity()
        {
            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var sec = new DirectorySecurity();
            sec.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            sec.SetOwner(adminsSid);
            sec.AddAccessRule(new FileSystemAccessRule(
                systemSid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(
                adminsSid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            return sec;
        }

        private static bool HasOnlyAdminOrSystemRules(DirectorySecurity security)
        {
            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>().ToList();
            if (rules.Count == 0) return false;
            bool hasAdminOrSystem = false;
            foreach (var r in rules)
            {
                if (r.AccessControlType == AccessControlType.Deny) continue;
                bool isPriv = r.IdentityReference.Equals(systemSid) || r.IdentityReference.Equals(adminsSid);
                if (!isPriv) return false; // non-admin SID has Allow access -> unsafe
                if (r.FileSystemRights.HasFlag(FileSystemRights.FullControl)) hasAdminOrSystem = true;
            }
            return hasAdminOrSystem;
        }

        public static bool IsAdminOrSystemOwner(DirectorySecurity security)
        {
            var owner = security?.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            if (owner == null) return false;
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            return owner.Equals(adminsSid) || owner.Equals(systemSid);
        }

        public static bool HasNonAdminWriteRule(DirectorySecurity security, bool allowInheritedProgramDataAppend = false)
        {
            if (security == null) return true;
            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var creatorOwnerSid = new SecurityIdentifier(WellKnownSidType.CreatorOwnerSid, null);
            var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

            // Atomic write/delete/ACL bits only (never composite FullControl/Modify which include Read bits).
            const uint atomicWriteOrControlMask =
                (uint)FileSystemRights.WriteData |
                (uint)FileSystemRights.AppendData |
                (uint)FileSystemRights.WriteExtendedAttributes |
                (uint)FileSystemRights.WriteAttributes |
                (uint)FileSystemRights.DeleteSubdirectoriesAndFiles |
                (uint)FileSystemRights.Delete |
                (uint)FileSystemRights.ChangePermissions |
                (uint)FileSystemRights.TakeOwnership |
                0x50000000u; // GENERIC_WRITE | GENERIC_ALL

            const uint destructiveOrControlMask =
                (uint)FileSystemRights.DeleteSubdirectoriesAndFiles |
                (uint)FileSystemRights.Delete |
                (uint)FileSystemRights.ChangePermissions |
                (uint)FileSystemRights.TakeOwnership |
                0x10000000u; // GENERIC_ALL

            foreach (FileSystemAccessRule r in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (r.AccessControlType != AccessControlType.Allow) continue;
                bool isPriv = r.IdentityReference.Equals(systemSid) || r.IdentityReference.Equals(adminsSid);
                if (isPriv) continue;
                if (r.IdentityReference.Equals(creatorOwnerSid) && r.IsInherited) continue;

                uint mask = unchecked((uint)r.FileSystemRights);

                // Default Windows C:\ProgramData inherits BUILTIN\Users:(CI)(WD,AD,WEA,WA) without Delete/Modify/FullControl.
                // Permit safe one-time hardening of an already admin-owned legacy C:\ProgramData\MouAlaCare root.
                if (allowInheritedProgramDataAppend && r.IsInherited && r.IdentityReference.Equals(usersSid))
                {
                    if ((mask & destructiveOrControlMask) != 0)
                        return true;
                    continue;
                }

                if ((mask & atomicWriteOrControlMask) != 0)
                    return true;
            }
            return false;
        }

        private static void ApplyAndVerifyProtectedDirectoryAcl(string path, bool allowLegacyReadOnlyUpgrade = false)
        {
            EnsureNoReparsePointInPath(path);
            var dirInfo = new DirectoryInfo(path);
            var desired = BuildProtectedDirectorySecurity();

            if (dirInfo.Exists)
            {
                var existing = FileSystemAclExtensions.GetAccessControl(dirInfo);
                if (!HasOnlyAdminOrSystemRules(existing))
                {
                    bool safeLegacyUpgrade = allowLegacyReadOnlyUpgrade
                        && IsAdminOrSystemOwner(existing)
                        && !HasNonAdminWriteRule(existing, allowInheritedProgramDataAppend: true);
                    if (!safeLegacyUpgrade)
                        throw new UnauthorizedAccessException("Existing protected directory grants access to non-admin accounts: " + path);
                }
                FileSystemAclExtensions.SetAccessControl(dirInfo, desired);
            }
            else
            {
                dirInfo.Create(desired);
                FileSystemAclExtensions.SetAccessControl(new DirectoryInfo(path), desired);
            }

            var verified = FileSystemAclExtensions.GetAccessControl(new DirectoryInfo(path));
            if (!verified.AreAccessRulesProtected || !HasOnlyAdminOrSystemRules(verified))
                throw new UnauthorizedAccessException("Protected directory ACL verification failed: " + path);

            if (!IsAdminOrSystemOwner(verified))
                throw new UnauthorizedAccessException("Protected directory has an unexpected owner: " + path);

            EnsureNoReparsePointInPath(path);
        }

        public static string GetProtectedDirectory()
        {
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (string.IsNullOrWhiteSpace(programData))
                throw new UnauthorizedAccessException("Windows ProgramData directory could not be resolved.");

            string appRoot = Path.Combine(programData, "MouAlaCare");
            string protectedDir = Path.Combine(appRoot, "Protected");
            EnsureNoReparsePointInPath(programData);

            var appRootInfo = new DirectoryInfo(appRoot);
            if (!appRootInfo.Exists)
                appRootInfo.Create(BuildProtectedDirectorySecurity());

            ApplyAndVerifyProtectedDirectoryAcl(appRoot, allowLegacyReadOnlyUpgrade: true);
            ApplyAndVerifyProtectedDirectoryAcl(protectedDir, allowLegacyReadOnlyUpgrade: false);
            return protectedDir;
        }

        public static string GetScriptsDirectory()
        {
            string scriptsDir = Path.Combine(GetProtectedDirectory(), "Scripts");
            ApplyAndVerifyProtectedDirectoryAcl(scriptsDir, allowLegacyReadOnlyUpgrade: false);
            return scriptsDir;
        }

        public const long MaxWingetImportBytes = 1024 * 1024; // 1 MB cap
        public const long MaxSettingsFileBytes = 256 * 1024;  // 256 KB cap

        private static readonly System.Text.RegularExpressions.Regex WindowsProductKeyRegex =
            new System.Text.RegularExpressions.Regex(@"^[A-Z0-9]{5}(?:-[A-Z0-9]{5}){4}$",
                System.Text.RegularExpressions.RegexOptions.Compiled);

        public static bool IsValidWindowsProductKey(string key)
            => !string.IsNullOrWhiteSpace(key) && WindowsProductKeyRegex.IsMatch(key.Trim().ToUpperInvariant());

        // SECURITY (v9.9.1): Validate file path, reparse points, and size cap before reading Winget JSON.
        public static (bool Valid, string RawJson, List<string> PackageIds, List<string> Sources, bool HasNonOfficialSource, string Error) ReadAndInspectWingetImportFile(string filePath)
        {
            var emptyPkgs = new List<string>();
            var emptySrcs = new List<string>();
            if (string.IsNullOrWhiteSpace(filePath) || !Path.IsPathRooted(filePath) || !File.Exists(filePath))
                return (false, "", emptyPkgs, emptySrcs, false, "JSON file was not found.");
            if (HasReparsePointInExistingPath(filePath))
                return (false, "", emptyPkgs, emptySrcs, false, "Refusing to read a Winget JSON file through a reparse point.");
            try
            {
                var fi = new FileInfo(filePath);
                if (fi.Length <= 0 || fi.Length > MaxWingetImportBytes)
                    return (false, "", emptyPkgs, emptySrcs, false, "JSON file is empty or exceeds the 1 MB safety limit.");
                string rawJson = File.ReadAllText(filePath, Encoding.UTF8);
                var audit = InspectWingetImportJson(rawJson);
                return (audit.Valid, rawJson, audit.PackageIds, audit.Sources, audit.HasNonOfficialSource, audit.Error);
            }
            catch (Exception ex)
            {
                return (false, "", emptyPkgs, emptySrcs, false, "Could not read JSON file: " + ex.Message);
            }
        }

        // SECURITY (v9.4.0): Inspect Winget import JSON before running elevated `winget import -i`
        public static (bool Valid, List<string> PackageIds, List<string> Sources, bool HasNonOfficialSource, string Error) InspectWingetImportJson(string jsonContent)
        {
            var packages = new List<string>();
            var sources = new List<string>();
            bool nonOfficial = false;
            if (string.IsNullOrWhiteSpace(jsonContent))
                return (false, packages, sources, false, "JSON file is empty.");

            try
            {
                using (var doc = JsonDocument.Parse(jsonContent))
                {
                    if (!doc.RootElement.TryGetProperty("Sources", out var srcsEl) || srcsEl.ValueKind != JsonValueKind.Array)
                        return (false, packages, sources, false, "Missing 'Sources' array in Winget JSON.");

                    foreach (var src in srcsEl.EnumerateArray())
                    {
                        string srcName = "unknown";
                        string srcArg = "";
                        if (src.TryGetProperty("SourceDetails", out var sd) && sd.ValueKind == JsonValueKind.Object)
                        {
                            if (sd.TryGetProperty("Name", out var nEl)) srcName = nEl.GetString() ?? "unknown";
                            if (sd.TryGetProperty("Argument", out var aEl)) srcArg = aEl.GetString() ?? "";
                        }
                        sources.Add(string.IsNullOrWhiteSpace(srcArg) ? srcName : $"{srcName} ({srcArg})");

                        bool isOfficial = string.Equals(srcName, "winget", StringComparison.OrdinalIgnoreCase)
                                       || string.Equals(srcName, "msstore", StringComparison.OrdinalIgnoreCase);
                        if (!isOfficial) nonOfficial = true;
                        if (!string.IsNullOrWhiteSpace(srcArg) &&
                            !srcArg.StartsWith("https://cdn.winget.microsoft.com/", StringComparison.OrdinalIgnoreCase) &&
                            !srcArg.StartsWith("https://storeedgefd.dsx.mp.microsoft.com/", StringComparison.OrdinalIgnoreCase))
                        {
                            nonOfficial = true;
                        }

                        if (src.TryGetProperty("Packages", out var pkgsEl) && pkgsEl.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var pkg in pkgsEl.EnumerateArray())
                            {
                                if (pkg.TryGetProperty("PackageIdentifier", out var idEl))
                                {
                                    string id = (idEl.GetString() ?? "").Trim();
                                    if (!IsSafeWingetId(id))
                                        return (false, packages, sources, nonOfficial, $"Invalid package identifier in JSON: '{id}'");
                                    packages.Add(id);
                                }
                            }
                        }
                    }
                }
                if (packages.Count == 0)
                    return (false, packages, sources, nonOfficial, "No packages found in Winget JSON.");
                return (true, packages, sources, nonOfficial, "");
            }
            catch (Exception ex)
            {
                return (false, packages, sources, nonOfficial, "Invalid JSON format: " + ex.Message);
            }
        }

        public static string GetReportsDirectory()
        {
            var resolved = ResolveStoragePaths(AppContext.BaseDirectory);
            try
            {
                Directory.CreateDirectory(resolved.ReportsDir);
                return resolved.ReportsDir;
            }
            catch
            {
                string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MouAlaCare");
                Directory.CreateDirectory(fallback);
                return fallback;
            }
        }

        public static AppSettings LoadSettings()
        {
            try
            {
                string dataDir = GetDataDirectory();
                if (HasReparsePointInExistingPath(dataDir))
                    return new AppSettings();

                string p = Path.Combine(dataDir, "settings.json");
                if (!File.Exists(p))
                {
                    // Migrate settings seamlessly from legacy folder if present
                    string legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VortexFix", "settings.json");
                    if (File.Exists(legacy) && !HasReparsePointInExistingPath(legacy)) p = legacy;
                }
                if (File.Exists(p) && !HasReparsePointInExistingPath(p))
                {
                    var fi = new FileInfo(p);
                    if (fi.Length > 0 && fi.Length <= MaxSettingsFileBytes)
                    {
                        var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(p, Encoding.UTF8));
                        if (s != null) return s;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public static void SaveSettings(AppSettings settings)
        {
            try
            {
                string dataDir = GetDataDirectory();
                if (HasReparsePointInExistingPath(dataDir)) return;

                string p = Path.Combine(dataDir, "settings.json");
                string tmp = p + ".tmp";
                if (IsReparsePoint(p) || IsReparsePoint(tmp)) return;

                string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(tmp, json, Encoding.UTF8);
                if (IsReparsePoint(p))
                {
                    try { File.Delete(tmp); } catch { }
                    return;
                }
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

            var res = RunHiddenArgs("winget.exe", new[] { "search", clean, "--accept-source-agreements" }, 25000, Encoding.UTF8);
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

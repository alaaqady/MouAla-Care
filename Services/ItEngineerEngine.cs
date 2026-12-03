using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;
using MouAlaCare.Models;

namespace MouAlaCare.Services
{
    public static class ItEngineerEngine
    {
        private static readonly Regex HostnameRegex = new Regex(
            @"^(?=.{1,253}$)(?:[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?\.)*[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?$",
            RegexOptions.Compiled);

        private static readonly Regex PcNameRegex = new Regex(
            @"^[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,13}[a-zA-Z0-9])?$",
            RegexOptions.Compiled);

        public static bool IsValidHostOrIp(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return false;
            string s = input.Trim();
            if (IPAddress.TryParse(s, out _)) return true;
            return HostnameRegex.IsMatch(s);
        }

        public static bool IsValidComputerName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string s = name.Trim();
            if (s.Length > 15) return false;
            if (s.All(char.IsDigit)) return false;
            return PcNameRegex.IsMatch(s);
        }

        public static string GetAppRootDirectory()
        {
            try
            {
                string exe = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exe))
                {
                    string dir = Path.GetDirectoryName(exe);
                    if (!string.IsNullOrWhiteSpace(dir)) return dir;
                }
            }
            catch { }
            return AppContext.BaseDirectory;
        }

        public static string GetToolsDirectory()
        {
            string d = Path.Combine(GetAppRootDirectory(), "Tools");
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }

        public static string GetCertificatesDirectory()
        {
            string d = Path.Combine(GetAppRootDirectory(), "Certificates");
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }

        public static PcIdentitySummary GetPcIdentitySummary(bool arabic)
        {
            var info = new PcIdentitySummary
            {
                ComputerName = Environment.MachineName,
                DomainOrWorkgroup = "WORKGROUP",
                IsDomainJoined = false,
                EthernetMac = arabic ? "غير متصل" : "Not detected",
                PrimaryIp = "-",
                DiskSummary = ""
            };

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Domain, PartOfDomain FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        info.DomainOrWorkgroup = o["Domain"]?.ToString() ?? "WORKGROUP";
                        info.IsDomainJoined = o["PartOfDomain"] != null && Convert.ToBoolean(o["PartOfDomain"]);
                        break;
                    }
                }
            }
            catch { }

            try
            {
                var nics = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                    .ToList();

                var chosen = nics.FirstOrDefault(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                          ?? nics.FirstOrDefault(n => n.OperationalStatus == OperationalStatus.Up)
                          ?? nics.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet);

                if (chosen != null)
                {
                    byte[] macBytes = chosen.GetPhysicalAddress().GetAddressBytes();
                    if (macBytes.Length > 0)
                        info.EthernetMac = string.Join(":", macBytes.Select(b => b.ToString("X2")));

                    var ip = chosen.GetIPProperties().UnicastAddresses
                        .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
                    if (ip != null) info.PrimaryIp = ip.Address.ToString();
                }
            }
            catch { }

            try
            {
                var drives = DriveInfo.GetDrives()
                    .Where(d => d.IsReady && d.DriveType == DriveType.Fixed)
                    .Select(d => $"{d.Name.TrimEnd('\\')} ({d.AvailableFreeSpace / 1073741824.0:N0}/{d.TotalSize / 1073741824.0:N0} GB)");
                info.DiskSummary = string.Join("  |  ", drives);
            }
            catch { }

            return info;
        }

        // ====================================================================
        // 1. NETWORK / INTERNET CERTIFICATES MANAGER (.NET 8 LTS compatible)
        // ====================================================================
        public static List<CertificateFileRow> ScanCertificatesFolder(bool arabic)
        {
            var rows = new List<CertificateFileRow>();
            string dir = GetCertificatesDirectory();

            var installedThumbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine))
                {
                    store.Open(OpenFlags.ReadOnly);
                    foreach (var c in store.Certificates)
                    {
                        if (!string.IsNullOrEmpty(c.Thumbprint))
                            installedThumbs.Add(c.Thumbprint);
                    }
                }
            }
            catch { }

            if (!Directory.Exists(dir)) return rows;

            var exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".cer", ".crt", ".der", ".pem" };
            var files = Directory.EnumerateFiles(dir, "*.*")
                .Where(f => exts.Contains(Path.GetExtension(f)))
                .OrderBy(f => Path.GetFileName(f))
                .ToList();

            foreach (var f in files)
            {
                var row = new CertificateFileRow
                {
                    FileName = Path.GetFileName(f),
                    FilePath = f,
                    Subject = "-",
                    Issuer = "-",
                    Thumbprint = "-",
                    ExpiresText = "-",
                    IsInstalled = false,
                    StatusText = arabic ? "غير مثبّتة" : "Not Installed"
                };

                try
                {
                    using (var cert = new X509Certificate2(f))
                    {
                        row.Subject = cert.GetNameInfo(X509NameType.SimpleName, false) ?? cert.Subject;
                        row.Issuer = cert.GetNameInfo(X509NameType.SimpleName, true) ?? cert.Issuer;
                        row.Thumbprint = cert.Thumbprint ?? "";
                        row.ExpiresText = cert.NotAfter.ToString("yyyy-MM-dd");
                        row.IsInstalled = !string.IsNullOrEmpty(row.Thumbprint) && installedThumbs.Contains(row.Thumbprint);
                        row.StatusText = row.IsInstalled
                            ? (arabic ? "✔ مثبّتة ومفعّلة" : "✔ Installed")
                            : (arabic ? "⏳ جاهزة للتثبيت" : "⏳ Pending Install");
                    }
                }
                catch (Exception ex)
                {
                    row.Subject = ex.Message;
                    row.StatusText = arabic ? "⚠ صيغة غير مدعومة" : "⚠ Invalid Cert";
                }

                rows.Add(row);
            }

            return rows;
        }

        public static (int Installed, int Failed, string Summary) InstallAllCertificates(bool arabic)
        {
            string dir = GetCertificatesDirectory();
            var exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".cer", ".crt", ".der", ".pem" };
            var files = Directory.Exists(dir)
                ? Directory.EnumerateFiles(dir, "*.*").Where(f => exts.Contains(Path.GetExtension(f))).OrderBy(f => f).ToList()
                : new List<string>();

            if (files.Count == 0)
            {
                return (0, 0, arabic
                    ? $"لم يتم العثور على شهادات (.cer / .crt) داخل المجلد:\n{dir}\n\nانسخ الشهادات الـ 4 إلى هذا المجلد ثم أعد المحاولة."
                    : $"No certificate files (.cer / .crt) found in:\n{dir}\n\nCopy your 4 certificates into this folder and try again.");
            }

            int ok = 0, fail = 0;
            var errLog = new StringBuilder();

            using (var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine))
            {
                store.Open(OpenFlags.ReadWrite);
                foreach (var f in files)
                {
                    try
                    {
                        using (var cert = new X509Certificate2(f))
                        {
                            store.Add(cert);
                            ok++;
                        }
                    }
                    catch (Exception ex)
                    {
                        fail++;
                        errLog.AppendLine($"{Path.GetFileName(f)}: {ex.Message}");
                    }
                }
            }

            string msg = arabic
                ? $"تم تثبيت {ok} شهادة بنجاح في Trusted Root (LocalMachine\\Root)." + (fail > 0 ? $"\nفشل تثبيت {fail}:\n{errLog}" : "\nيمكنك الآن فتح المتصفح والدخول على الإنترنت وجوجل مباشرة.")
                : $"Successfully installed {ok} certificate(s) to LocalMachine\\Root." + (fail > 0 ? $"\nFailed ({fail}):\n{errLog}" : "\nBrowsers will now trust HTTPS internet access.");

            return (ok, fail, msg);
        }

        // ====================================================================
        // 2. DEPLOYMENT TOOLS LAUNCHER (1 -> 2 -> 3 External Workflow)
        // ====================================================================
        public static List<DeploymentToolRow> ScanDeploymentTools(bool arabic)
        {
            string dir = GetToolsDirectory();
            var list = new List<DeploymentToolRow>();

            var known = new (string Step, string TitleEn, string TitleAr, string[] CandidateFiles)[]
            {
                ("1A", "Step 1A: Register MAC (Head Office)", "الخطوة 1A: تسجيل MAC (الإدارة / HO)", new[] { "1-NEW_HO_MAC.exe", "HO_MAC.exe" }),
                ("1B", "Step 1B: Register MAC (Schools)",     "الخطوة 1B: تسجيل MAC (المدارس / School)", new[] { "1--NEW_SCHOOL_MAC.exe", "SCHOOL_MAC.exe" }),
                ("2",  "Step 2: Split D: & Rename PC",        "الخطوة 2: تقسيم D وتغيير اسم الجهاز", new[] { "2-NEW_Change_computerName.exe" }),
                ("3",  "Step 3: Join Domain (Auto OU)",       "الخطوة 3: إدخال الجهاز الدومين تلقائياً", new[] { "3-NEW_JOIN_Domain.exe" })
            };

            var matchedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in known)
            {
                string chosenName = k.CandidateFiles[0];
                string chosenPath = Path.Combine(dir, chosenName);
                bool exists = false;

                foreach (var cand in k.CandidateFiles)
                {
                    string p = Path.Combine(dir, cand);
                    if (File.Exists(p))
                    {
                        chosenName = cand;
                        chosenPath = p;
                        exists = true;
                        break;
                    }
                }

                foreach (var cand in k.CandidateFiles) matchedNames.Add(cand);

                list.Add(new DeploymentToolRow
                {
                    StepLabel = k.Step,
                    Title = arabic ? k.TitleAr : k.TitleEn,
                    FileName = chosenName,
                    FullPath = chosenPath,
                    Exists = exists,
                    StatusText = exists
                        ? (arabic ? "✔ جاهز للتشغيل" : "✔ Ready")
                        : (arabic ? "ضع الملف في مجلد Tools" : "Place file in Tools folder")
                });
            }

            if (Directory.Exists(dir))
            {
                var exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".exe", ".cmd", ".bat", ".ps1" };
                foreach (var f in Directory.EnumerateFiles(dir, "*.*").OrderBy(x => x))
                {
                    string name = Path.GetFileName(f);
                    if (matchedNames.Contains(name) || !exts.Contains(Path.GetExtension(f))) continue;
                    list.Add(new DeploymentToolRow
                    {
                        StepLabel = "+",
                        Title = Path.GetFileNameWithoutExtension(name),
                        FileName = name,
                        FullPath = f,
                        Exists = true,
                        StatusText = arabic ? "✔ أداة إضافية" : "✔ Custom Tool"
                    });
                }
            }

            return list;
        }

        public static (bool Success, string Message) LaunchDeploymentTool(string filePath, bool arabic)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return (false, arabic
                    ? $"الملف غير موجود:\n{filePath}\n\nانسخ ملفات التجهيز إلى مجلد Tools بجانب MouAla_Care.exe."
                    : $"File not found:\n{filePath}\n\nCopy your deployment tools into the Tools folder beside MouAla_Care.exe.");
            }

            try
            {
                string ext = Path.GetExtension(filePath);
                if (ext.Equals(".ps1", StringComparison.OrdinalIgnoreCase))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoProfile -ExecutionPolicy Bypass -NoExit -File \"{filePath}\"",
                        WorkingDirectory = Path.GetDirectoryName(filePath),
                        UseShellExecute = true,
                        Verb = "runas"
                    });
                }
                else
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = filePath,
                        WorkingDirectory = Path.GetDirectoryName(filePath),
                        UseShellExecute = true,
                        Verb = "runas"
                    });
                }
                return (true, arabic ? $"تم تشغيل: {Path.GetFileName(filePath)}" : $"Launched: {Path.GetFileName(filePath)}");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        // ====================================================================
        // 3. PRINTERS & SCAN FOLDER AUTOMATION
        // ====================================================================
        public static (bool Success, string ShareUncPath, string Message) SetupAndShareScanFolder(bool useNeutralCPath, bool arabic)
        {
            try
            {
                string scanDir = useNeutralCPath
                    ? @"C:\Scan"
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Scan");
                Directory.CreateDirectory(scanDir);

                SystemEngine.RunHidden("icacls.exe", $"\"{scanDir}\" /grant *S-1-1-0:(OI)(CI)F /T /C /Q");
                SystemEngine.RunHidden("net.exe", "share Scan /delete /y");
                SystemEngine.RunHidden("net.exe", $"share \"Scan={scanDir}\" /GRANT:Everyone,FULL");
                SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"File and Printer Sharing\" new enable=Yes");

                try
                {
                    using (var wf = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\WIA\Scan"))
                    {
                        wf?.SetValue("DefaultFolder", scanDir, RegistryValueKind.String);
                    }
                }
                catch { }

                string unc = $@"\\{Environment.MachineName}\Scan";
                string msg = arabic
                    ? $"تم إنشاء ومشاركة مجلد السكانر على الشبكة بنجاح!\n\nالمسار المحلي: {scanDir}\nمسار الشبكة (SMB): {unc}\n\n(تم نسخ مسار الشبكة للحافظة تلقائياً)"
                    : $"Scan folder created and shared successfully!\n\nLocal Path: {scanDir}\nNetwork SMB Path: {unc}\n\n(UNC path copied to clipboard)";
                return (true, unc, msg);
            }
            catch (Exception ex)
            {
                return (false, "", ex.Message);
            }
        }

        public static List<PrinterInfoRow> GetInstalledPrinters(bool arabic)
        {
            var list = new List<PrinterInfoRow>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PortName, DriverName, Shared, ShareName, WorkOffline, Default FROM Win32_Printer"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        bool isShared = o["Shared"] != null && Convert.ToBoolean(o["Shared"]);
                        bool isDef = o["Default"] != null && Convert.ToBoolean(o["Default"]);
                        bool offline = o["WorkOffline"] != null && Convert.ToBoolean(o["WorkOffline"]);

                        list.Add(new PrinterInfoRow
                        {
                            Name = o["Name"]?.ToString() ?? "",
                            PortName = o["PortName"]?.ToString() ?? "",
                            DriverName = o["DriverName"]?.ToString() ?? "",
                            Shared = isShared,
                            SharedText = isShared ? (arabic ? "✔ مشتركة" : "✔ Shared") : (arabic ? "محلية" : "Local"),
                            ShareName = o["ShareName"]?.ToString() ?? "-",
                            Status = offline ? (arabic ? "غير متصلة" : "Offline") : (arabic ? "جاهزة" : "Ready"),
                            IsDefault = isDef,
                            DefaultText = isDef ? "★" : ""
                        });
                    }
                }
            }
            catch { }
            return list.OrderByDescending(p => p.IsDefault).ThenBy(p => p.Name).ToList();
        }

        public static (bool Success, string Message) SetPrinterSharing(string printerName, string shareName, bool enableShare, bool arabic)
        {
            try
            {
                string safeName = printerName.Replace("'", "''");
                string safeShare = string.IsNullOrWhiteSpace(shareName)
                    ? new string(printerName.Where(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-').ToArray())
                    : shareName.Replace("'", "''");
                if (string.IsNullOrWhiteSpace(safeShare)) safeShare = "SharedPrinter";

                string ps = enableShare
                    ? $"Set-Printer -Name '{safeName}' -Shared $true -ShareName '{safeShare}' -ErrorAction Stop"
                    : $"Set-Printer -Name '{safeName}' -Shared $false -ErrorAction Stop";

                var res = SystemEngine.RunHiddenPowerShellScript(ps, 15000);
                if (res.ExitCode == 0)
                {
                    string unc = $@"\\{Environment.MachineName}\{safeShare}";
                    return (true, enableShare
                        ? (arabic ? $"تمت مشاركة الطابعة بنجاح:\n{unc}" : $"Printer shared successfully:\n{unc}")
                        : (arabic ? "تم إيقاف مشاركة الطابعة." : "Printer sharing disabled."));
                }
                string err = !string.IsNullOrWhiteSpace(res.StdErr) ? res.StdErr.Trim() : res.StdOut.Trim();
                return (false, err);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static (bool Success, string Message) SetDefaultPrinter(string printerName, bool arabic)
        {
            try
            {
                var res = SystemEngine.RunHidden("rundll32.exe", $"printui.dll,PrintUIEntry /y /n \"{printerName}\"");
                return (res.ExitCode == 0, arabic ? $"تم تعيين '{printerName}' كطابعة افتراضية." : $"Set '{printerName}' as default printer.");
            }
            catch (Exception ex) { return (false, ex.Message); }
        }

        public static void PrintTestPage(string printerName)
        {
            SystemEngine.RunHidden("rundll32.exe", $"printui.dll,PrintUIEntry /k /n \"{printerName}\"");
        }

        // Safe RPC fix for 0x0000011b / 0x00000709 / 0x00000040 (does NOT disable RestrictDriverInstallationToAdministrators)
        public static string FixPrinterSharingRpcSafe(bool arabic)
        {
            using (var k1 = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Print"))
            {
                k1?.SetValue("RpcAuthnLevelPrivacyEnabled", 0, RegistryValueKind.DWord);
            }
            using (var k2 = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows NT\Printers\RPC"))
            {
                k2?.SetValue("RpcUseNamedPipeProtocol", 1, RegistryValueKind.DWord);
                k2?.SetValue("RpcProtocols", 7, RegistryValueKind.DWord);
                k2?.SetValue("ForceKerberosForRpc", 0, RegistryValueKind.DWord);
            }

            SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"File and Printer Sharing\" new enable=Yes");
            SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"Network Discovery\" new enable=Yes");
            SystemEngine.RunHidden("net.exe", "stop spooler");
            SystemEngine.RunHidden("net.exe", "start spooler");

            return arabic
                ? "تم تطبيق إصلاحات مشاركة الطابعات الآمنة (0x0000011b / 0x00000709 / 0x00000040) وتفعيل الجدار الناري وإعادة تشغيل Print Spooler بنجاح (مع إبقاء حماية PointAndPrint مفعّلة)."
                : "Applied safe printer sharing fixes (0x0000011b / 0x00000709 / 0x00000040), enabled Firewall rules & restarted Print Spooler (PointAndPrint admin protection kept intact).";
        }

        // Explicit opt-in for legacy environments requiring non-admin PointAndPrint driver install
        public static string RelaxPointAndPrintPolicy(bool arabic)
        {
            using (var k3 = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows NT\Printers\PointAndPrint"))
            {
                k3?.SetValue("RestrictDriverInstallationToAdministrators", 0, RegistryValueKind.DWord);
            }
            SystemEngine.RunHidden("net.exe", "stop spooler");
            SystemEngine.RunHidden("net.exe", "start spooler");

            return arabic
                ? "تم السماح بتثبيت تعريفات الطابعات لغير المسؤولين (PointAndPrint = 0) وإعادة تشغيل Print Spooler."
                : "Disabled PointAndPrint admin restriction (RestrictDriverInstallationToAdministrators = 0) and restarted Print Spooler.";
        }

        public static string ClearPrintSpoolerQueue(bool arabic)
        {
            SystemEngine.RunHidden("net.exe", "stop spooler");
            int deleted = 0;
            string spoolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\spool\PRINTERS");
            if (Directory.Exists(spoolDir))
            {
                foreach (var f in Directory.EnumerateFiles(spoolDir))
                {
                    try { File.Delete(f); deleted++; } catch { }
                }
            }
            SystemEngine.RunHidden("net.exe", "start spooler");
            return arabic
                ? $"تم مسح {deleted} ملف عالق في طابور الطباعة وإعادة تشغيل Print Spooler."
                : $"Cleared {deleted} stuck spool file(s) and restarted Print Spooler.";
        }

        // ====================================================================
        // 4. POST-FORMAT QUICK PACK & NETWORK PORT TESTER
        // ====================================================================
        public static string ApplyPostFormatQuickPack(bool arabic)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel"))
            {
                k?.SetValue("{20D04FE0-3AEA-1069-A2D8-08002B30309D}", 0, RegistryValueKind.DWord);
                k?.SetValue("{59031a47-3f72-44a7-89c5-5595fe6b30ee}", 0, RegistryValueKind.DWord);
                k?.SetValue("{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", 0, RegistryValueKind.DWord);
                k?.SetValue("{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}", 0, RegistryValueKind.DWord);
            }
            using (var adv = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
            {
                adv?.SetValue("HideFileExt", 0, RegistryValueKind.DWord);
            }
            using (var rdp = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server"))
            {
                rdp?.SetValue("fDenyTSConnections", 0, RegistryValueKind.DWord);
            }
            SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"Remote Desktop\" new enable=Yes");
            SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"Network Discovery\" new enable=Yes");
            SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"File and Printer Sharing\" new enable=Yes");

            return arabic
                ? "تم تطبيق حزمة ما بعد الفورمات بنجاح:\n• إظهار أيقونات سطح المكتب (جهاز الكمبيوتر، الشبكة، لوحة التحكم، ملفات المستخدم)\n• إظهار امتدادات الملفات\n• تفعيل سطح المكتب البعيد (RDP) واكتشاف الشبكة\n(اضغط F5 على سطح المكتب لتحديث الأيقونات)"
                : "Post-Format Quick Pack applied:\n• Desktop Icons enabled (This PC, Network, Control Panel, User Files)\n• File Extensions visible\n• Remote Desktop (RDP) & Network Discovery enabled";
        }

        public static async Task<string> TestTcpPortsAsync(string host, int[] ports)
        {
            if (!IsValidHostOrIp(host))
                return "Invalid hostname or IP address.";

            var sb = new StringBuilder();
            sb.AppendLine($"Target: {host}");
            foreach (int port in ports)
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    using (var client = new TcpClient())
                    {
                        var connectTask = client.ConnectAsync(host, port);
                        var completed = await Task.WhenAny(connectTask, Task.Delay(1800));
                        sw.Stop();
                        if (completed == connectTask && client.Connected)
                            sb.AppendLine($"  [OPEN ✔]  Port {port,-5}  ({sw.ElapsedMilliseconds} ms)");
                        else
                            sb.AppendLine($"  [CLOSED/TIMEOUT]  Port {port}");
                    }
                }
                catch
                {
                    sb.AppendLine($"  [CLOSED]  Port {port}");
                }
            }
            return sb.ToString();
        }
    }
}

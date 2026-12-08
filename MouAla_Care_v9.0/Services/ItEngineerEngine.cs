using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Security.Principal;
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

        // Service names are passed to sc.exe; accept only the SCM identifier character set.
        private static readonly Regex ServiceNameRegex = new Regex(@"^[A-Za-z0-9_.-]{1,256}$", RegexOptions.Compiled);

        public static bool IsSafeServiceName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && ServiceNameRegex.IsMatch(name);
        }

        public static bool IsValidComputerName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string s = name.Trim();
            if (s.Length > 15) return false;
            if (s.All(char.IsDigit)) return false;
            return PcNameRegex.IsMatch(s);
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
        // 1. PRINTERS & HARDENED SCAN FOLDER AUTOMATION (WITH UNDO)
        // ====================================================================
        public static (bool Success, string ShareUncPath, string Message) SetupAndShareScanFolder(bool useNeutralCPath, bool arabic)
        {
            try
            {
                string scanDir = useNeutralCPath
                    ? @"C:\Scan"
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Scan");
                Directory.CreateDirectory(scanDir);

                // SECURITY: identities are referenced by SID so this works on every Windows language
                // (account names are localized; a hard-coded "Everyone" can fail on non-English Windows).
                string authUsers = SidToAccountName("S-1-5-11");   // Authenticated Users (no anonymous / guest)

                // Remove the over-broad "Everyone" ACE that older builds of this tool left behind
                SystemEngine.RunHidden("icacls.exe", $"\"{scanDir}\" /remove *S-1-1-0 /T /C /Q");

                // NTFS: authenticated users may read, create files and create folders.
                // They may NOT delete or modify existing files, and cannot change ACLs or ownership.
                SystemEngine.RunHidden("icacls.exe", $"\"{scanDir}\" /grant *S-1-5-11:(OI)(CI)(RX,AD,WD) /T /C /Q");

                // Share permission: Change for authenticated users only (ACL on NTFS is the real limit)
                SystemEngine.RunHidden("net.exe", "share Scan /delete /y");
                SystemEngine.RunHidden("net.exe", $"share \"Scan={scanDir}\" /GRANT:\"{authUsers},CHANGE\"");

                // Enable File & Printer Sharing on Private & Domain profiles ONLY (never Public)
                SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"File and Printer Sharing\" profile=domain,private new enable=Yes");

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
                    ? $"تم إنشاء مجلد السكانر ومشاركته للمستخدمين المصادَق عليهم فقط (قراءة وإضافة ملفات جديدة، بدون حذف أو تعديل الملفات الموجودة):\n\nالمسار المحلي: {scanDir}\nمسار الشبكة (SMB): {unc}\n\n(تم نسخ مسار الشبكة للحافظة تلقائياً)"
                    : $"Scan folder created and shared for authenticated users only (read, add new files; no delete or overwrite of existing files):\n\nLocal Path: {scanDir}\nNetwork SMB Path: {unc}\n\n(UNC path copied to clipboard)";
                return (true, unc, msg);
            }
            catch (Exception ex)
            {
                return (false, "", ex.Message);
            }
        }

        // Translate a well-known SID to the account name of the current Windows language
        private static string SidToAccountName(string sidString)
        {
            try { return new SecurityIdentifier(sidString).Translate(typeof(NTAccount)).Value; }
            catch { return "Authenticated Users"; }
        }

        public static string UnshareScanFolder(bool arabic)
        {
            var res = SystemEngine.RunHidden("net.exe", "share Scan /delete /y");
            return res.ExitCode == 0
                ? (arabic ? "تم إلغاء مشاركة مجلد Scan من الشبكة بنجاح (الملفات المحلية ما زالت محفوظة)." : "Network share 'Scan' removed successfully (local files preserved).")
                : (arabic ? "مشاركة Scan غير موجودة حالياً أو تم إلغاؤها مسبقاً." : "Share 'Scan' was not active or already removed.");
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

        // Share names: letters, digits, '_' and '-' only (max 80)
        private static readonly Regex ShareNameRegex = new Regex(@"^[A-Za-z0-9_\-]{1,80}$", RegexOptions.Compiled);

        // Printer names are passed into PowerShell and rundll32. Reject anything that could act as a
        // quote, separator or escape, including Unicode quotes that PowerShell treats as single quotes.
        public static bool IsSafePrinterName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 260) return false;
            foreach (char ch in name)
            {
                if (char.IsControl(ch)) return false;
                if ("'\"`$;&|<>^%".IndexOf(ch) >= 0) return false;
                // U+2018..U+201F: curly single/double quotes (PowerShell treats the single ones as quotes)
                if (ch >= '\u2018' && ch <= '\u201F') return false;
            }
            return true;
        }

        public static (bool Success, string Message) SetPrinterSharing(string printerName, string shareName, bool enableShare, bool arabic)
        {
            try
            {
                if (!IsSafePrinterName(printerName))
                    return (false, arabic ? "اسم الطابعة يحتوي على رموز غير مسموحة." : "Printer name contains unsafe characters.");

                string safeShare = string.IsNullOrWhiteSpace(shareName)
                    ? new string(printerName.Where(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-').ToArray())
                    : shareName.Trim();
                if (string.IsNullOrWhiteSpace(safeShare)) safeShare = "SharedPrinter";
                if (enableShare && !ShareNameRegex.IsMatch(safeShare))
                    return (false, arabic ? "اسم المشاركة يجب أن يحتوي على أحرف إنجليزية وأرقام و _ و - فقط." : "Share name may only contain letters, digits, '_' and '-'.");

                string safeName = printerName.Replace("'", "''");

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
            if (!IsSafePrinterName(printerName))
                return (false, arabic ? "اسم الطابعة غير صالح." : "Invalid printer name.");
            try
            {
                var res = SystemEngine.RunHidden("rundll32.exe", $"printui.dll,PrintUIEntry /y /n \"{printerName}\"");
                return (res.ExitCode == 0, arabic ? $"تم تعيين '{printerName}' كطابعة افتراضية." : $"Set '{printerName}' as default printer.");
            }
            catch (Exception ex) { return (false, ex.Message); }
        }

        public static void PrintTestPage(string printerName)
        {
            if (!IsSafePrinterName(printerName)) return;
            SystemEngine.RunHidden("rundll32.exe", $"printui.dll,PrintUIEntry /k /n \"{printerName}\"");
        }

        // Safe RPC fix for 0x0000011b / 0x00000709 / 0x00000040 (Private/Domain Firewall only)
        public static string FixPrinterSharingRpcSafe(bool arabic)
        {
            // Do NOT set RpcAuthnLevelPrivacyEnabled=0: that legacy workaround weakens
            // RPC packet privacy. Keep Microsoft's privacy default and use the scoped
            // named-pipe / protocol settings below instead.
            using (var k2 = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows NT\Printers\RPC"))
            {
                k2?.SetValue("RpcUseNamedPipeProtocol", 1, RegistryValueKind.DWord);
                k2?.SetValue("RpcProtocols", 7, RegistryValueKind.DWord);
                k2?.SetValue("ForceKerberosForRpc", 0, RegistryValueKind.DWord);
            }

            SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"File and Printer Sharing\" profile=domain,private new enable=Yes");
            SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"Network Discovery\" profile=domain,private new enable=Yes");
            SystemEngine.RunHidden("net.exe", "stop spooler");
            SystemEngine.RunHidden("net.exe", "start spooler");

            return arabic
                ? "تم تطبيق إعدادات RPC البديلة دون خفض خصوصية RPC، مع تفعيل قواعد المشاركة على الشبكات الخاصة والدومين فقط وإعادة تشغيل Print Spooler. قد لا يعالج ذلك كل بيئات الخطأ القديمة."
                : "Applied alternative RPC settings without lowering RPC privacy; sharing firewall rules are scoped to Private/Domain profiles. Legacy environments may still require additional troubleshooting.";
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
                ? "تم السماح بتثبيت تعريفات الطابعات لغير المسؤولين (PointAndPrint = 0) وإعادة تشغيل Print Spooler. يمكنك التراجع في أي وقت بزر استعادة الإعدادات الأصلية."
                : "Disabled PointAndPrint admin restriction (RestrictDriverInstallationToAdministrators = 0) and restarted Print Spooler. Use 'Restore Defaults (Undo)' anytime to revert.";
        }

        // Undo button: restores Microsoft default Print Spooler & PointAndPrint security
        public static string RestorePrinterSharingDefaults(bool arabic)
        {
            try
            {
                using (var k1 = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Print", true))
                {
                    k1?.DeleteValue("RpcAuthnLevelPrivacyEnabled", false);
                }
            }
            catch { }
            try { Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\Policies\Microsoft\Windows NT\Printers\RPC", false); } catch { }
            try
            {
                using (var k3 = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows NT\Printers\PointAndPrint", true))
                {
                    k3?.DeleteValue("RestrictDriverInstallationToAdministrators", false);
                }
            }
            catch { }

            SystemEngine.RunHidden("net.exe", "stop spooler");
            SystemEngine.RunHidden("net.exe", "start spooler");

            return arabic
                ? "تمت استعادة إعدادات أمان الطباعة الافتراضية من مايكروسوفت (حذف تعديلات RPC وPointAndPrint) وإعادة تشغيل Print Spooler بنجاح!"
                : "Restored Microsoft default Print Spooler security settings (removed RPC & PointAndPrint overrides) and restarted Print Spooler!";
        }

        public static string ClearPrintSpoolerQueue(bool arabic)
        {
            SystemEngine.RunHidden("net.exe", "stop spooler");
            int deleted = 0;
            try
            {
                string spoolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\spool\PRINTERS");
                if (Directory.Exists(spoolDir))
                {
                    foreach (var f in Directory.EnumerateFiles(spoolDir))
                    {
                        try { File.Delete(f); deleted++; } catch { }
                    }
                }
            }
            finally
            {
                // Never leave the spooler stopped, even if deletion throws
                SystemEngine.RunHidden("net.exe", "start spooler");
            }
            return arabic
                ? $"تم مسح {deleted} ملف عالق في طابور الطباعة وإعادة تشغيل Print Spooler."
                : $"Cleared {deleted} stuck spool file(s) and restarted Print Spooler.";
        }

        // ====================================================================
        // 2. SAFE POST-FORMAT UI PACK & SEPARATE PRIVATE-ONLY RDP TOGGLE
        // ====================================================================
        public static string ApplyPostFormatSafeUiPack(bool arabic)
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

            return arabic
                ? "تم تطبيق إعدادات الواجهة الآمنة لما بعد الفورمات:\n• إظهار أيقونات سطح المكتب (جهاز الكمبيوتر، الشبكة، لوحة التحكم، ملفات المستخدم)\n• إظهار امتدادات الملفات\n(لم يتم تعديل RDP أو الجدار الناري — اضغط F5 على سطح المكتب للتحديث)"
                : "Applied Safe Post-Format UI Pack:\n• Desktop Icons enabled (This PC, Network, Control Panel, User Files)\n• File Extensions visible\n(RDP and Firewall were NOT modified)";
        }

        public static bool IsRdpEnabled()
        {
            try
            {
                using (var rdp = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server"))
                {
                    var v = rdp?.GetValue("fDenyTSConnections");
                    return v != null && Convert.ToInt32(v) == 0;
                }
            }
            catch { return false; }
        }

        // Remote scope for RDP firewall rules. "localsubnet" = only the same LAN.
        // Change to "any" only if you RDP across VPNs/routed subnets on purpose.
        private const string RdpRemoteScope = "localsubnet";

        public static string SetRdpEnabled(bool enable, bool arabic)
        {
            using (var rdp = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server"))
            {
                rdp?.SetValue("fDenyTSConnections", enable ? 0 : 1, RegistryValueKind.DWord);
            }
            // SECURITY: require Network Level Authentication (the client authenticates BEFORE a session is created)
            using (var tcp = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp"))
            {
                tcp?.SetValue("UserAuthentication", 1, RegistryValueKind.DWord);
            }
            if (enable)
            {
                // Strictly allow RDP on Domain & Private profiles ONLY — keep Public blocked!
                SystemEngine.RunHidden("netsh.exe", $"advfirewall firewall set rule group=\"Remote Desktop\" profile=domain,private new enable=Yes remoteip={RdpRemoteScope}");
                SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"Remote Desktop\" profile=public new enable=No");
            }
            else
            {
                SystemEngine.RunHidden("netsh.exe", "advfirewall firewall set rule group=\"Remote Desktop\" new enable=No");
            }

            return enable
                ? (arabic ? "تم تفعيل سطح المكتب البعيد (RDP) على الشبكات الخاصة والدومين فقط (مع إبقائه مغلقاً على الشبكات العامة Public)." : "Remote Desktop (RDP) enabled for Private & Domain networks ONLY (Public profile remains blocked).")
                : (arabic ? "تم إيقاف سطح المكتب البعيد (RDP) وإغلاق منافذه في الجدار الناري بالكامل." : "Remote Desktop (RDP) disabled and Firewall rules closed.");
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

        public static (bool Success, string FolderPath, string Message) CreateScanFolderOnly(bool arabic)
        {
            try
            {
                string scanDir = @"C:\Scan";
                Directory.CreateDirectory(scanDir);
                try
                {
                    using (var wf = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\WIA\Scan"))
                    {
                        wf?.SetValue("DefaultFolder", scanDir, RegistryValueKind.String);
                    }
                }
                catch { }

                string msg = arabic
                    ? $"تم إنشاء مجلد السكانر المحلي بنجاح (بدون مشاركة شبكية):\n{scanDir}"
                    : $"Local Scan folder created successfully (no network sharing):\n{scanDir}";
                return (true, scanDir, msg);
            }
            catch (Exception ex)
            {
                return (false, "", ex.Message);
            }
        }

        public static string FindWindowsFaxAndScanExe()
        {
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string[] candidates =
            {
                Path.Combine(sys, "WFS.exe"),
                Path.Combine(win, "WFS.exe")
            };
            foreach (var c in candidates)
                if (File.Exists(c)) return c;
            return null;
        }

        public static bool IsSafeAdapterName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128) return false;
            foreach (char ch in name)
            {
                if (char.IsControl(ch)) return false;
                if ("'\"`$;&|<>^%".IndexOf(ch) >= 0) return false;
                if (ch >= '\u2018' && ch <= '\u201F') return false;
            }
            return true;
        }

        public static (bool Success, string Message) SwitchToNetworkAdapter(string adapterName, bool arabic)
        {
            if (!IsSafeAdapterName(adapterName))
                return (false, arabic ? "اسم كرت الشبكة غير صالح." : "Invalid network adapter name.");
            try
            {
                string safe = adapterName.Replace("'", "''");
                string ps =
                    $"$target = Get-NetAdapter -Name '{safe}' -ErrorAction Stop;" + Environment.NewLine +
                    "Enable-NetAdapter -Name $target.Name -Confirm:$false -ErrorAction Stop;" + Environment.NewLine +
                    "$others = Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne $target.Name -and $_.Status -ne 'Disabled' };" + Environment.NewLine +
                    "foreach ($o in $others) { Disable-NetAdapter -Name $o.Name -Confirm:$false -ErrorAction SilentlyContinue };" + Environment.NewLine +
                    "Write-Output 'SWITCH_OK'";

                var res = SystemEngine.RunHiddenPowerShellScript(ps, 25000);
                if (res.ExitCode == 0 && (res.StdOut ?? "").Contains("SWITCH_OK"))
                {
                    return (true, arabic
                        ? $"تم التبديل بنجاح إلى كرت الشبكة: {adapterName}"
                        : $"Switched active network adapter to: {adapterName}");
                }
                string err = !string.IsNullOrWhiteSpace(res.StdErr) ? res.StdErr.Trim() : (res.StdOut ?? "").Trim();
                return (false, string.IsNullOrWhiteSpace(err)
                    ? (arabic ? "تعذّر تبديل كرت الشبكة." : "Failed to switch network adapter.")
                    : err);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

    }
}

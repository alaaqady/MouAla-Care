using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace MouAlaCare.Services
{
    public sealed class ExternalDependencySpec
    {
        public string Key { get; set; }
        public string DisplayNameEn { get; set; }
        public string DisplayNameAr { get; set; }
        public string WingetId { get; set; }
        public string WingetSource { get; set; } = "winget";
        public string FallbackUri { get; set; }
        public string NativeToolExe { get; set; }
        public string NativeToolArgs { get; set; }
        public string NavPageKey { get; set; }
    }

    public static class ExternalDependencyRouter
    {
        private static readonly HashSet<string> AllowedFallbackUris = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ms-windows-store://pdp/?productid=9NBLGGH4NNS1",
            "https://aka.ms/getwinget",
            "https://apps.microsoft.com/detail/9NBLGGH4NNS1",
            "https://learn.microsoft.com/windows/package-manager/winget/",
            "https://learn.microsoft.com/sysinternals/"
        };

        private static readonly Dictionary<string, ExternalDependencySpec> Registry =
            new Dictionary<string, ExternalDependencySpec>(StringComparer.OrdinalIgnoreCase)
            {
                ["winget"] = new ExternalDependencySpec
                {
                    Key = "winget",
                    DisplayNameEn = "Microsoft Winget (App Installer)",
                    DisplayNameAr = "Microsoft Winget (مثبّت التطبيقات)",
                    WingetId = "Microsoft.AppInstaller",
                    WingetSource = "winget",
                    FallbackUri = "ms-windows-store://pdp/?productid=9NBLGGH4NNS1",
                    NavPageKey = "apps"
                },
                ["wireshark"] = new ExternalDependencySpec
                {
                    Key = "wireshark",
                    DisplayNameEn = "Wireshark",
                    DisplayNameAr = "Wireshark (تحليل الشبكات)",
                    WingetId = "WiresharkFoundation.Wireshark",
                    WingetSource = "winget",
                    FallbackUri = "https://learn.microsoft.com/windows/package-manager/winget/",
                    NavPageKey = "network"
                },
                ["nmap"] = new ExternalDependencySpec
                {
                    Key = "nmap",
                    DisplayNameEn = "Nmap",
                    DisplayNameAr = "Nmap (فحص المنافذ والشبكة)",
                    WingetId = "Insecure.Nmap",
                    WingetSource = "winget",
                    FallbackUri = "https://learn.microsoft.com/windows/package-manager/winget/",
                    NavPageKey = "network"
                },
                ["iperf3"] = new ExternalDependencySpec
                {
                    Key = "iperf3",
                    DisplayNameEn = "iPerf3",
                    DisplayNameAr = "iPerf3 (اختبار سرعة الشبكة)",
                    WingetId = "ar51an.iPerf3",
                    WingetSource = "winget",
                    FallbackUri = "https://learn.microsoft.com/windows/package-manager/winget/",
                    NavPageKey = "network"
                },
                ["sysinternals"] = new ExternalDependencySpec
                {
                    Key = "sysinternals",
                    DisplayNameEn = "Microsoft Sysinternals Suite",
                    DisplayNameAr = "حزمة Microsoft Sysinternals",
                    WingetId = "Microsoft.Sysinternals.Suite",
                    WingetSource = "winget",
                    FallbackUri = "https://learn.microsoft.com/sysinternals/",
                    NavPageKey = "repair"
                },
                ["vcredist"] = new ExternalDependencySpec
                {
                    Key = "vcredist",
                    DisplayNameEn = "Visual C++ Redistributable AIO",
                    DisplayNameAr = "حزمة Visual C++ AIO",
                    WingetId = "abbodi1406.vcredist",
                    WingetSource = "winget",
                    FallbackUri = "https://learn.microsoft.com/windows/package-manager/winget/",
                    NavPageKey = "apps"
                }
            };

        public static bool TryGetSpec(string key, out ExternalDependencySpec spec)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                spec = null;
                return false;
            }
            return Registry.TryGetValue(key.Trim(), out spec);
        }

        public static bool IsAllowedFallbackUri(string uri)
        {
            if (string.IsNullOrWhiteSpace(uri)) return false;
            string clean = uri.Trim();
            if (AllowedFallbackUris.Contains(clean)) return true;
            if (Uri.TryCreate(clean, UriKind.Absolute, out Uri parsed)
                && string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(parsed.Host)
                && (parsed.Host.Equals("learn.microsoft.com", StringComparison.OrdinalIgnoreCase)
                    || parsed.Host.Equals("apps.microsoft.com", StringComparison.OrdinalIgnoreCase)))
                return true;
            return false;
        }

        public static bool OpenFallbackUriNonElevated(string uri)
        {
            if (!IsAllowedFallbackUri(uri)) return false;
            try
            {
                string explorer = SystemEngine.ResolveSystemExe("explorer.exe");
                if (string.IsNullOrEmpty(explorer)) return false;
                var psi = new ProcessStartInfo
                {
                    FileName = explorer,
                    UseShellExecute = false,
                    WorkingDirectory = SystemEngine.SystemDir
                };
                psi.ArgumentList.Add(uri.Trim());
                Process.Start(psi);
                return true;
            }
            catch { return false; }
        }

        public static void InstallViaWingetConsole(string wingetExePath, ExternalDependencySpec spec)
        {
            if (spec == null || string.IsNullOrWhiteSpace(spec.WingetId)) return;
            if (!SystemEngine.IsSafeWingetId(spec.WingetId)) return;

            string wg = !string.IsNullOrWhiteSpace(wingetExePath)
                ? wingetExePath
                : SystemEngine.ResolveSystemExe("winget.exe");

            if (string.IsNullOrWhiteSpace(wg)) return;

            string source = string.Equals(spec.WingetSource, "msstore", StringComparison.OrdinalIgnoreCase)
                ? "msstore"
                : "winget";

            string args =
                "& " + QuotePsSingle(wg) +
                " install --id " + QuotePsSingle(spec.WingetId) +
                " -e --source " + source +
                " --accept-package-agreements --accept-source-agreements";

            SystemEngine.RunPowerShell(args, "Install " + spec.DisplayNameEn);
        }

        private static string QuotePsSingle(string value)
            => "'" + (value ?? string.Empty).Replace("'", "''") + "'";
    }

    public sealed class KeyPreflightWarning
    {
        public bool IsGvlk { get; set; }
        public string KeyEditionHint { get; set; }
        public string InstalledEdition { get; set; }
        public bool EditionMismatch { get; set; }
        public bool HasWarning => IsGvlk || EditionMismatch;
    }

    public static class ProductKeyPreflight
    {
        private static readonly Dictionary<string, string> KnownGvlkEditions =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["W269N-WFGWX-YVC9B-4J6C9-T83GX"] = "Professional",
                ["MH37W-N47XK-V7XM9-C7227-GCQG9"] = "Professional N",
                ["NW6C2-QMPVW-D7KKK-3GKT6-VCFB2"] = "Education",
                ["2WH4N-8QGBV-H22JP-CT43Q-MDWWJ"] = "Education N",
                ["NPPR9-FWDCX-D2C8J-H872K-2YT43"] = "Enterprise",
                ["DPH2V-TTNVB-4X9Q3-TJR4H-KHJW4"] = "Enterprise N",
                ["TX9XD-98N7V-6WMQ6-BX7FG-H8Q99"] = "Home",
                ["3KHY7-NRV63-VT68G-9FKT6-W9862"] = "Home N",
                ["7HNRX-D7KGG-3K4RQ-4WPJ4-YTDFH"] = "Home Single Language",
                ["PVMJN-6DFY6-9CCP6-7BKTT-D3WVR"] = "Home Country Specific"
            };

        public static string NormalizeEditionName(string rawEdition)
        {
            if (string.IsNullOrWhiteSpace(rawEdition)) return "";
            string trimmed = rawEdition.Trim();
            switch (trimmed)
            {
                case "Professional":        return "Professional";
                case "ProfessionalN":       return "Professional N";
                case "Enterprise":          return "Enterprise";
                case "EnterpriseN":         return "Enterprise N";
                case "Education":           return "Education";
                case "EducationN":          return "Education N";
                case "Core":                return "Home";
                case "CoreN":               return "Home N";
                case "CoreSingleLanguage":  return "Home Single Language";
                case "CoreCountrySpecific": return "Home Country Specific";
            }

            string[] words = trimmed.ToLowerInvariant()
                .Split(new[] { ' ', '-', '_', '/' }, StringSplitOptions.RemoveEmptyEntries);
            bool hasN = words.Contains("n");
            if (words.Contains("enterprise"))
                return hasN ? "Enterprise N" : "Enterprise";
            if (words.Contains("education"))
                return hasN ? "Education N" : "Education";
            if (words.Contains("pro") || words.Contains("professional"))
                return hasN ? "Professional N" : "Professional";
            if (words.Contains("home"))
                return hasN ? "Home N" : "Home";

            return trimmed;
        }

        public static KeyPreflightWarning InspectKey(string productKey, string installedEditionRaw)
        {
            var warn = new KeyPreflightWarning
            {
                InstalledEdition = NormalizeEditionName(installedEditionRaw)
            };
            if (string.IsNullOrWhiteSpace(productKey)) return warn;

            string normKey = productKey.Trim().ToUpperInvariant();
            if (KnownGvlkEditions.TryGetValue(normKey, out string keyEd))
            {
                warn.IsGvlk = true;
                warn.KeyEditionHint = keyEd;
            }

            if (!string.IsNullOrWhiteSpace(warn.KeyEditionHint) && !string.IsNullOrWhiteSpace(warn.InstalledEdition))
            {
                warn.EditionMismatch = !string.Equals(warn.KeyEditionHint, warn.InstalledEdition, StringComparison.OrdinalIgnoreCase);
            }

            return warn;
        }

        public static string GetInstalledWindowsEditionSafe()
        {
            try
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                string edId = k?.GetValue("EditionID") as string;
                if (!string.IsNullOrWhiteSpace(edId)) return edId;
                return k?.GetValue("ProductName") as string ?? "";
            }
            catch { return ""; }
        }
    }
}

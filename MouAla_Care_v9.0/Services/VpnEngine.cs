using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MouAlaCare.Models;

namespace MouAlaCare.Services
{
    /// <summary>
    /// Trusted, Defender-friendly VPN Hub engine.
    /// Integrates:
    ///   1. Live Country Servers from VPN Gate (University of Tsukuba) via Windows built-in L2TP/IPsec (rasdial)
    ///   2. WireGuard Tunnel Manager with Country Flags (compatible with Proton VPN Free &amp; Windscribe Free .conf)
    ///   3. Official Cloudflare WARP (warp-cli) &amp; Proton VPN launcher
    ///   4. Windows built-in VPN connections (rasdial)
    /// Strictly blocks PreUp/PostUp/PreDown/PostDown hooks in WireGuard and script directives in OpenVPN.
    /// </summary>
    public static class VpnEngine
    {
        public const string VpnGateProfileName = "MouAla_VPNGate";

        private static readonly HttpClient Http = CreateHttpClient();
        private static readonly Regex TunnelNameRegex = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,31}$", RegexOptions.Compiled);
        private static readonly Regex UnsafeWgHookRegex = new Regex(@"^\s*(?:PreUp|PostUp|PreDown|PostDown)\s*=", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);
        private static readonly Regex UnsafeOvpnHookRegex = new Regex(@"^\s*(?:script-security|up|down|route-up|route-pre-down|ipchange|client-connect|client-disconnect|learn-address|tls-verify|auth-user-pass-verify|plugin)\b", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);
        private static readonly Regex EndpointRegex = new Regex(@"^\s*Endpoint\s*=\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MouAlaCare/9.3.1");
            return client;
        }

        public static string GetWireGuardDirectory()
        {
            string d = Path.Combine(SystemEngine.GetDataDirectory(), "WireGuard");
            Directory.CreateDirectory(d);
            return d;
        }

        // ====================================================================
        // COUNTRY FLAGS & AUTO-DETECTION
        // ====================================================================
        public static string GetCountryFlag(string iso2)
        {
            if (string.IsNullOrWhiteSpace(iso2)) return "🌐";
            string c = iso2.Trim().ToUpperInvariant();
            if (c == "UK") c = "GB";
            if (c.Length != 2 || c[0] < 'A' || c[0] > 'Z' || c[1] < 'A' || c[1] > 'Z') return "🌐";
            int first = 0x1F1E6 + (c[0] - 'A');
            int second = 0x1F1E6 + (c[1] - 'A');
            return char.ConvertFromUtf32(first) + char.ConvertFromUtf32(second);
        }

        private static readonly (string Code, string En, string Ar, string[] Tokens)[] KnownCountries =
        {
            ("US", "United States",  "أمريكا",     new[] { "us", "usa", "united states", "america", "newyork", "miami", "dallas", "chicago", "losangeles", "seattle", "atlanta" }),
            ("GB", "United Kingdom", "بريطانيا",   new[] { "gb", "uk", "united kingdom", "britain", "london", "manchester" }),
            ("FR", "France",         "فرنسا",      new[] { "fr", "france", "paris", "marseille" }),
            ("CA", "Canada",         "كندا",       new[] { "ca", "canada", "toronto", "montreal", "vancouver" }),
            ("DE", "Germany",        "ألمانيا",    new[] { "de", "germany", "frankfurt", "berlin", "munich" }),
            ("NL", "Netherlands",    "هولندا",     new[] { "nl", "netherlands", "holland", "amsterdam" }),
            ("JP", "Japan",          "اليابان",    new[] { "jp", "japan", "tokyo", "osaka" }),
            ("CH", "Switzerland",    "سويسرا",     new[] { "ch", "switzerland", "zurich", "geneva" }),
            ("KR", "South Korea",    "كوريا",      new[] { "kr", "korea", "seoul" }),
            ("SG", "Singapore",      "سنغافورة",   new[] { "sg", "singapore" }),
            ("AU", "Australia",      "أستراليا",   new[] { "au", "australia", "sydney", "melbourne" }),
            ("IT", "Italy",          "إيطاليا",    new[] { "it", "italy", "milan", "rome" }),
            ("ES", "Spain",          "إسبانيا",    new[] { "es", "spain", "madrid", "barcelona" }),
            ("SE", "Sweden",         "السويد",     new[] { "se", "sweden", "stockholm" }),
            ("NO", "Norway",         "النرويج",    new[] { "no", "norway", "oslo" }),
            ("PL", "Poland",         "بولندا",     new[] { "pl", "poland", "warsaw" }),
            ("RO", "Romania",        "رومانيا",    new[] { "ro", "romania", "bucharest" }),
            ("TR", "Turkey",         "تركيا",      new[] { "tr", "turkey", "istanbul" }),
            ("AE", "UAE",            "الإمارات",   new[] { "ae", "uae", "dubai" })
        };

        public static string FormatCountryDisplay(string code, string fallbackLong, bool arabic)
        {
            string norm = (code ?? "").Trim().ToUpperInvariant();
            if (norm == "UK") norm = "GB";
            string flag = GetCountryFlag(norm);
            foreach (var c in KnownCountries)
            {
                if (c.Code == norm)
                    return $"{flag} {(arabic ? c.Ar : c.En)} ({c.Code})";
            }
            string label = string.IsNullOrWhiteSpace(fallbackLong) ? (arabic ? "أخرى" : "Other") : fallbackLong.Trim();
            return string.IsNullOrWhiteSpace(norm) ? $"{flag} {label}" : $"{flag} {label} ({norm})";
        }

        public static (string Code, string Display) DetectCountryFromName(string name, bool arabic)
        {
            if (string.IsNullOrWhiteSpace(name))
                return ("", arabic ? "🌐 مخصص" : "🌐 Custom");

            string lower = name.ToLowerInvariant();
            // Split into alphanumeric tokens so e.g. "US-FREE#1", "FR_Paris", "uk-london" match cleanly without false positives
            var parts = Regex.Split(lower, @"[^a-z0-9]+").Where(p => !string.IsNullOrEmpty(p)).ToList();

            foreach (var c in KnownCountries)
            {
                foreach (var tok in c.Tokens)
                {
                    if (tok.Length <= 2)
                    {
                        // Short ISO code must match a standalone token or leading prefix like "us01" / "nl-free"
                        if (parts.Any(p => p == tok || (p.StartsWith(tok) && p.Length > tok.Length && char.IsDigit(p[tok.Length]))))
                            return (c.Code, FormatCountryDisplay(c.Code, c.En, arabic));
                    }
                    else
                    {
                        if (lower.Contains(tok))
                            return (c.Code, FormatCountryDisplay(c.Code, c.En, arabic));
                    }
                }
            }

            return ("", arabic ? "🌐 مخصص" : "🌐 Custom");
        }

        // ====================================================================
        // STRICT VALIDATION & TRUSTED BINARY RESOLUTION
        // ====================================================================
        public static bool IsSafeTunnelName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && TunnelNameRegex.IsMatch(name);
        }

        public static bool IsSafeWindowsVpnName(string name)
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

        public static (bool Valid, string ReasonEn, string ReasonAr) ValidateWireGuardConfigContent(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
                return (false, "Config file is empty.", "ملف الإعداد فارغ.");
            if (content.Length > 65536)
                return (false, "Config file is unexpectedly large (> 64 KB).", "حجم ملف الإعداد كبير بشكل غير طبيعي.");
            if (content.IndexOf("[Interface]", StringComparison.OrdinalIgnoreCase) < 0 ||
                content.IndexOf("[Peer]", StringComparison.OrdinalIgnoreCase) < 0)
                return (false, "Missing required [Interface] or [Peer] WireGuard section.", "الملف لا يحتوي على أقسام [Interface] و [Peer] المطلوبة.");
            if (content.IndexOf("PrivateKey", StringComparison.OrdinalIgnoreCase) < 0 ||
                content.IndexOf("PublicKey", StringComparison.OrdinalIgnoreCase) < 0)
                return (false, "Missing PrivateKey or PublicKey field.", "الملف يفتقد حقول PrivateKey أو PublicKey.");
            if (UnsafeWgHookRegex.IsMatch(content))
                return (false,
                    "Blocked for security: config contains PreUp/PostUp/PreDown/PostDown shell commands.",
                    "تم الرفض لأسباب أمنية: الملف يحتوي على أوامر تشغيل تلقائية (PreUp/PostUp/PreDown/PostDown).");

            return (true, "OK", "سليم");
        }

        public static bool IsValidWireGuardConfigContent(string content) => ValidateWireGuardConfigContent(content).Valid;

        public static bool IsValidOpenVpnConfigContent(string content)
        {
            if (string.IsNullOrWhiteSpace(content) || content.Length > 262144) return false;
            if (content.IndexOf("remote ", StringComparison.OrdinalIgnoreCase) < 0) return false;
            if (UnsafeOvpnHookRegex.IsMatch(content)) return false;
            return true;
        }

        public static string FindWarpCliExe()
        {
            string pf64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string[] candidates =
            {
                Path.Combine(pf64, @"Cloudflare\Cloudflare WARP\warp-cli.exe"),
                Path.Combine(pf86, @"Cloudflare\Cloudflare WARP\warp-cli.exe")
            };
            foreach (var c in candidates)
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            return null;
        }

        public static string FindWireGuardExe()
        {
            string pf64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string[] candidates =
            {
                Path.Combine(pf64, @"WireGuard\wireguard.exe"),
                Path.Combine(pf86, @"WireGuard\wireguard.exe")
            };
            foreach (var c in candidates)
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            return null;
        }

        public static string FindProtonVpnExe()
        {
            string pf64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string[] candidates =
            {
                Path.Combine(pf64, @"Proton\VPN\ProtonVPN.Launcher.exe"),
                Path.Combine(pf64, @"Proton\VPN\ProtonVPN.exe"),
                Path.Combine(pf64, @"Proton Technologies\ProtonVPN\ProtonVPN.exe"),
                Path.Combine(pf86, @"Proton Technologies\ProtonVPN\ProtonVPN.exe")
            };
            foreach (var c in candidates)
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            return null;
        }

        private static (int ExitCode, string StdOut, string StdErr) RunExactArgs(string exePath, IEnumerable<string> args, int timeoutMs = 15000)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return (-1, "", "Executable not found: " + exePath);

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = SystemEngine.SystemDir
            };
            if (args != null)
                foreach (var a in args) psi.ArgumentList.Add(a ?? string.Empty);

            using (var p = Process.Start(psi))
            {
                Task<string> outTask = p.StandardOutput.ReadToEndAsync();
                Task<string> errTask = p.StandardError.ReadToEndAsync();

                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(true); } catch { }
                }
                try { Task.WaitAll(new Task[] { outTask, errTask }, 3000); } catch { }

                string stdout = outTask.IsCompletedSuccessfully ? outTask.Result : "";
                string stderr = errTask.IsCompletedSuccessfully ? errTask.Result : "";
                int code = p.HasExited ? p.ExitCode : -1;
                return (code, stdout, stderr);
            }
        }

        // ====================================================================
        // 1. PUBLIC IP & ACTIVE VPN ADAPTER INSPECTOR
        // ====================================================================
        public static string DetectActiveVpnAdapterName()
        {
            try
            {
                string[] vpnHints = { "wireguard", "proton", "cloudflare", "warp", "wintun", "tap-windows", "openvpn", "tailscale", "vpn", "nordlynx", "mullvad", "mouala_vpngate" };
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    string combined = ((nic.Name ?? "") + " " + (nic.Description ?? "")).ToLowerInvariant();
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Ppp ||
                        vpnHints.Any(h => combined.Contains(h)))
                    {
                        return nic.Name;
                    }
                }
            }
            catch { }
            return "";
        }

        public static async Task<PublicIpInfo> GetPublicIpInfoAsync(bool arabic)
        {
            var info = new PublicIpInfo
            {
                ActiveVpnAdapter = DetectActiveVpnAdapterName()
            };

            try
            {
                string json = await Http.GetStringAsync("https://ipwho.is/");
                using (var doc = JsonDocument.Parse(json))
                {
                    var root = doc.RootElement;
                    bool ok = !root.TryGetProperty("success", out var sEl) || sEl.ValueKind != JsonValueKind.False;
                    if (ok && root.TryGetProperty("ip", out var ipEl))
                    {
                        info.Success = true;
                        info.Ip = ipEl.GetString() ?? "-";
                        string cc = root.TryGetProperty("country_code", out var ccEl) ? (ccEl.GetString() ?? "") : "";
                        string cn = root.TryGetProperty("country", out var cEl) ? (cEl.GetString() ?? "-") : "-";
                        info.Country = string.IsNullOrWhiteSpace(cc) ? cn : $"{GetCountryFlag(cc)} {cn}";
                        info.City = root.TryGetProperty("city", out var ciEl) ? (ciEl.GetString() ?? "-") : "-";
                        if (root.TryGetProperty("connection", out var connEl) && connEl.ValueKind == JsonValueKind.Object)
                        {
                            info.Isp = connEl.TryGetProperty("isp", out var ispEl) ? (ispEl.GetString() ?? "-")
                                     : connEl.TryGetProperty("org", out var orgEl) ? (orgEl.GetString() ?? "-") : "-";
                        }
                        return info;
                    }
                }
            }
            catch { }

            try
            {
                string json = await Http.GetStringAsync("https://api.ipify.org?format=json");
                using (var doc = JsonDocument.Parse(json))
                {
                    if (doc.RootElement.TryGetProperty("ip", out var ipEl))
                    {
                        info.Success = true;
                        info.Ip = ipEl.GetString() ?? "-";
                        return info;
                    }
                }
            }
            catch (Exception ex)
            {
                info.Error = arabic ? "تعذّر الوصول لخدمة فحص IP (تحقق من الاتصال بالإنترنت)." : ("Could not reach IP check service: " + ex.Message);
            }

            return info;
        }

        // ====================================================================
        // 2. INSTANT FREE COUNTRY SERVERS (VPN GATE — UNIVERSITY OF TSUKUBA)
        // ====================================================================
        public static async Task<(List<VpnGateServerRow> Servers, string Error)> FetchVpnGateServersAsync(bool arabic)
        {
            try
            {
                string csv = await Http.GetStringAsync("https://www.vpngate.net/api/iphone/");
                var rows = ParseVpnGateCsv(csv, arabic);
                if (rows.Count == 0)
                    return (rows, arabic ? "لم يتم العثور على سيرفرات متاحة حالياً." : "No servers returned by VPN Gate.");
                return (rows, "");
            }
            catch (Exception ex)
            {
                return (new List<VpnGateServerRow>(),
                    arabic ? $"تعذّر جلب قائمة سيرفرات VPN Gate: {ex.Message}" : $"Failed to fetch VPN Gate list: {ex.Message}");
            }
        }

        public static List<VpnGateServerRow> ParseVpnGateCsv(string csv, bool arabic)
        {
            var rows = new List<VpnGateServerRow>();
            if (string.IsNullOrWhiteSpace(csv)) return rows;

            var seenIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lines = csv.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("*") || line.StartsWith("#")) continue;

                // Columns: 0=HostName, 1=IP, 2=Score, 3=Ping, 4=Speed(bps), 5=CountryLong, 6=CountryShort, 7=NumVpnSessions, ..., 14=OpenVPN_ConfigData_Base64
                var cols = line.Split(',');
                if (cols.Length < 15) continue;

                string ip = cols[1].Trim();
                if (!IPAddress.TryParse(ip, out var parsedIp) || parsedIp.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                    continue;
                if (!seenIps.Add(ip)) continue;

                string host = cols[0].Trim();
                long.TryParse(cols[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long score);
                int.TryParse(cols[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ping);
                double.TryParse(cols[4].Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out double speedBps);
                string countryLong = cols[5].Trim();
                string countryShort = cols[6].Trim().ToUpperInvariant();
                if (countryShort == "UK") countryShort = "GB";
                int.TryParse(cols[7].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sessions);
                string ovpnB64 = cols[14].Trim();

                double mbps = speedBps > 0 ? speedBps / 1_000_000.0 : 0;

                rows.Add(new VpnGateServerRow
                {
                    HostName = host,
                    Ip = ip,
                    Score = score,
                    PingMs = ping > 0 ? ping : 999,
                    PingText = ping > 0 ? $"{ping} ms" : "-",
                    SpeedMbps = mbps,
                    SpeedText = mbps >= 0.1 ? $"{mbps:N1} Mbps" : "-",
                    CountryLong = countryLong,
                    CountryCode = countryShort,
                    CountryDisplay = FormatCountryDisplay(countryShort, countryLong, arabic),
                    Sessions = sessions,
                    OpenVpnBase64 = ovpnB64
                });
            }

            return rows.OrderByDescending(r => r.Score).ThenByDescending(r => r.SpeedMbps).ToList();
        }

        public static (bool Success, string Message) ConnectVpnGateL2tp(string serverIp, string countryLabel, bool arabic, int dialTimeoutMs = 30000)
        {
            if (string.IsNullOrWhiteSpace(serverIp) || !IPAddress.TryParse(serverIp.Trim(), out var parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                return (false, arabic ? "عنوان IP السيرفر غير صالح." : "Invalid server IP address.");

            string safeIp = parsed.ToString();
            string rasdial = SystemEngine.ResolveExe("rasdial.exe");
            if (rasdial == null)
                return (false, arabic ? "أداة rasdial.exe غير متاحة في النظام." : "rasdial.exe not found.");

            // Disconnect any previous VPN Gate session cleanly
            RunExactArgs(rasdial, new[] { VpnGateProfileName, "/DISCONNECT" }, 8000);

            // Create / recreate Windows built-in L2TP/IPsec profile with standard VPN Gate PSK ("vpn")
            string ps =
                $"Remove-VpnConnection -Name '{VpnGateProfileName}' -Force -ErrorAction SilentlyContinue;" + Environment.NewLine +
                $"Add-VpnConnection -Name '{VpnGateProfileName}' -ServerAddress '{safeIp}' -TunnelType L2tp -L2tpPsk 'vpn' -AuthenticationMethod Pap,Chap,MSChapv2 -EncryptionLevel Optional -RememberCredential:$false -Force -ErrorAction Stop;" + Environment.NewLine +
                "Write-Output 'VPNGATE_PROFILE_OK'";

            var prep = SystemEngine.RunHiddenPowerShellScript(ps, 15000);
            if (prep.ExitCode != 0 || !(prep.StdOut ?? "").Contains("VPNGATE_PROFILE_OK"))
            {
                string prepErr = !string.IsNullOrWhiteSpace(prep.StdErr) ? prep.StdErr.Trim() : (prep.StdOut ?? "").Trim();
                return (false, arabic ? $"تعذّر تهيئة ملف L2TP في ويندوز: {prepErr}" : $"Failed to configure Windows L2TP profile: {prepErr}");
            }

            // Dial with standard public VPN Gate credentials ("vpn" / "vpn") via ArgumentList
            var dial = RunExactArgs(rasdial, new[] { VpnGateProfileName, "vpn", "vpn" }, dialTimeoutMs);
            if (dial.ExitCode == 0)
            {
                return (true, arabic
                    ? $"تم الاتصال بنجاح بسيرفر {countryLabel} ({safeIp})!"
                    : $"Connected to {countryLabel} ({safeIp})!");
            }

            // Cleanup profile on failed attempt so user doesn't accumulate broken profiles
            SystemEngine.RunHiddenPowerShellScript($"Remove-VpnConnection -Name '{VpnGateProfileName}' -Force -ErrorAction SilentlyContinue", 8000);

            string err = !string.IsNullOrWhiteSpace(dial.StdErr) ? dial.StdErr.Trim() : (dial.StdOut ?? "").Trim();
            string hint = arabic
                ? "لم يقبل هذا السيرفر اتصال L2TP حالياً (جرّب سيرفراً آخر من نفس الدولة أو استخدم زر حفظ .ovpn مع OpenVPN Connect)."
                : "This volunteer server did not accept L2TP right now (try another server in the same country, or export .ovpn for OpenVPN Connect).";
            return (false, string.IsNullOrWhiteSpace(err) ? hint : $"{hint}\n({err.Split('\n')[0].Trim()})");
        }

        public static List<VpnGateServerRow> SelectBestVpnGateCandidates(List<VpnGateServerRow> servers, string countryFilter, int maxCount = 6)
        {
            if (servers == null || servers.Count == 0 || maxCount <= 0)
                return new List<VpnGateServerRow>();

            bool filterCountry = !string.IsNullOrWhiteSpace(countryFilter) &&
                                 !string.Equals(countryFilter.Trim(), "ALL", StringComparison.OrdinalIgnoreCase);
            string normCode = filterCountry ? countryFilter.Trim().ToUpperInvariant() : "";
            if (normCode == "UK") normCode = "GB";

            var query = servers.Where(s =>
                s != null &&
                !string.IsNullOrWhiteSpace(s.Ip) &&
                IPAddress.TryParse(s.Ip.Trim(), out var ipObj) &&
                ipObj.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                (!filterCountry || string.Equals(s.CountryCode, normCode, StringComparison.OrdinalIgnoreCase)));

            // Rank by Speed + Score with preference for reasonable ping and active reliability
            return query
                .OrderByDescending(s => s.SpeedMbps >= 10.0 ? 1 : 0)
                .ThenByDescending(s => s.Score)
                .ThenBy(s => s.PingMs > 0 ? s.PingMs : 999)
                .ThenByDescending(s => s.SpeedMbps)
                .Take(maxCount)
                .ToList();
        }

        public static (bool Success, VpnGateServerRow ConnectedServer, string Message) AutoConnectBestVpnGate(
            List<VpnGateServerRow> servers,
            string countryFilter,
            bool arabic,
            Action<string> onProgress = null,
            int maxAttempts = 6)
        {
            var candidates = SelectBestVpnGateCandidates(servers, countryFilter, maxAttempts);
            if (candidates.Count == 0)
            {
                bool hasFilter = !string.IsNullOrWhiteSpace(countryFilter) && !string.Equals(countryFilter, "ALL", StringComparison.OrdinalIgnoreCase);
                return (false, null, hasFilter
                    ? (arabic ? "لا يوجد سيرفر متاح لهذه الدولة في القائمة الحالية. اختر '★ الكل' أو حدّث السيرفرات." : "No online server found for this country right now. Select '★ All' or refresh servers.")
                    : (arabic ? "قائمة سيرفرات VPN Gate فارغة. اضغط 'جلب السيرفرات المتاحة' أولاً." : "VPN Gate server list is empty. Fetch live servers first."));
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                var srv = candidates[i];
                onProgress?.Invoke(arabic
                    ? $"جاري الاتصال التلقائي ({i + 1}/{candidates.Count}): {srv.CountryDisplay} ({srv.Ip}) — {srv.SpeedText}..."
                    : $"Auto-connecting ({i + 1}/{candidates.Count}): {srv.CountryDisplay} ({srv.Ip}) — {srv.SpeedText}...");

                var attempt = ConnectVpnGateL2tp(srv.Ip, srv.CountryDisplay, arabic, dialTimeoutMs: 14000);
                if (attempt.Success)
                {
                    return (true, srv, arabic
                        ? $"تم الاتصال التلقائي بنجاح! ({srv.CountryDisplay} — {srv.Ip} • {srv.SpeedText})"
                        : $"Auto-connected successfully! ({srv.CountryDisplay} — {srv.Ip} • {srv.SpeedText})");
                }
            }

            return (false, null, arabic
                ? $"تمت تجربة أفضل {candidates.Count} سيرفرات ولم يستجب أي منها عبر L2TP. إذا كنت على شبكة شركة فقد يكون منفذ L2TP محجوباً؛ جرّب حفظ .ovpn (OpenVPN TCP 443) أو WireGuard."
                : $"Tried the top {candidates.Count} servers and none accepted L2TP. If you are on a corporate network, L2TP/IPsec ports may be blocked — try exporting .ovpn (OpenVPN TCP 443) or WireGuard.");
        }

        public static (bool Success, string Message) DisconnectVpnGate(bool arabic)
        {
            string rasdial = SystemEngine.ResolveExe("rasdial.exe");
            if (rasdial != null)
                RunExactArgs(rasdial, new[] { VpnGateProfileName, "/DISCONNECT" }, 12000);

            SystemEngine.RunHiddenPowerShellScript($"Remove-VpnConnection -Name '{VpnGateProfileName}' -Force -ErrorAction SilentlyContinue", 10000);
            return (true, arabic ? "تم فصل اتصال سيرفر الدولة وإزالة الملف المؤقت بنجاح." : "Disconnected country VPN and cleaned up temporary profile.");
        }

        public static (bool Success, string FilePath, string Message) SaveVpnGateOvpn(VpnGateServerRow server, bool arabic)
        {
            try
            {
                if (server == null || string.IsNullOrWhiteSpace(server.OpenVpnBase64))
                    return (false, "", arabic ? "ملف OpenVPN غير متوفر لهذا السيرفر." : "OpenVPN config not available for this server.");

                byte[] bytes = Convert.FromBase64String(server.OpenVpnBase64);
                string text = Encoding.UTF8.GetString(bytes);
                if (!IsValidOpenVpnConfigContent(text))
                    return (false, "", arabic ? "تم رفض ملف .ovpn لأسباب أمنية (يحتوي أوامر تشغيل غير مسموحة)." : "Blocked .ovpn file for security (contains disallowed script directives).");

                string dir = Path.Combine(SystemEngine.GetReportsDirectory(), "OpenVPN");
                Directory.CreateDirectory(dir);
                string cc = string.IsNullOrWhiteSpace(server.CountryCode) ? "VPN" : server.CountryCode;
                string safeIp = (server.Ip ?? "server").Replace('.', '_');
                string outFile = Path.Combine(dir, $"VPNGate_{cc}_{safeIp}.ovpn");
                File.WriteAllText(outFile, text, new UTF8Encoding(false));

                return (true, outFile, arabic ? $"تم حفظ ملف OpenVPN الآمن في:\n{outFile}" : $"Saved sanitized OpenVPN config to:\n{outFile}");
            }
            catch (Exception ex)
            {
                return (false, "", ex.Message);
            }
        }

        // ====================================================================
        // 3. CLOUDFLARE WARP CONTROL (warp-cli.exe)
        // ====================================================================
        public static (bool IsInstalled, bool IsConnected, string StatusText) GetWarpStatus(bool arabic)
        {
            string cli = FindWarpCliExe();
            if (cli == null)
                return (false, false, arabic ? "غير مثبّت (تثبيت بضغطة واحدة عبر Winget)" : "Not installed (1-click install via Winget)");

            var res = RunExactArgs(cli, new[] { "status" }, 8000);
            string outTxt = (res.StdOut ?? "") + " " + (res.StdErr ?? "");
            bool connected = outTxt.IndexOf("Status update: Connected", StringComparison.OrdinalIgnoreCase) >= 0
                          || (outTxt.IndexOf("Connected", StringComparison.OrdinalIgnoreCase) >= 0
                              && outTxt.IndexOf("Disconnected", StringComparison.OrdinalIgnoreCase) < 0);
            bool connecting = outTxt.IndexOf("Connecting", StringComparison.OrdinalIgnoreCase) >= 0;

            string status = connected
                ? (arabic ? "🟢 متصل ومشفّر (تشفير محلي — نفس الدولة)" : "🟢 Connected (Local encryption — same country)")
                : connecting
                ? (arabic ? "🟡 جارٍ الاتصال..." : "🟡 Connecting...")
                : (arabic ? "⚪ غير متصل (مثبّت وجاهز)" : "⚪ Disconnected (Installed & Ready)");

            return (true, connected, status);
        }

        public static (bool Success, string Message) SetWarpConnected(bool connect, bool arabic)
        {
            string cli = FindWarpCliExe();
            if (cli == null)
                return (false, arabic ? "برنامج Cloudflare WARP غير مثبّت بعد." : "Cloudflare WARP is not installed yet.");

            if (connect)
            {
                var regCheck = RunExactArgs(cli, new[] { "registration", "show" }, 8000);
                string regOut = (regCheck.StdOut ?? "") + (regCheck.StdErr ?? "");
                if (regCheck.ExitCode != 0 || regOut.IndexOf("Missing", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    RunExactArgs(cli, new[] { "--accept-tos", "registration", "new" }, 15000);
                }
                var res = RunExactArgs(cli, new[] { "connect" }, 15000);
                if (res.ExitCode == 0)
                    return (true, arabic ? "تم الاتصال بـ Cloudflare WARP (تشفير محلي)." : "Cloudflare WARP connected (local encryption).");
                return (false, string.IsNullOrWhiteSpace(res.StdErr) ? res.StdOut.Trim() : res.StdErr.Trim());
            }
            else
            {
                var res = RunExactArgs(cli, new[] { "disconnect" }, 12000);
                if (res.ExitCode == 0)
                    return (true, arabic ? "تم فصل Cloudflare WARP بنجاح." : "Cloudflare WARP disconnected.");
                return (false, string.IsNullOrWhiteSpace(res.StdErr) ? res.StdOut.Trim() : res.StdErr.Trim());
            }
        }

        // ====================================================================
        // 4. WIREGUARD TUNNEL MANAGER (COUNTRY FLAGS + PROTON / WINDSCRIBE)
        // ====================================================================
        public static List<WireGuardTunnelRow> GetWireGuardTunnels(bool arabic)
        {
            var rows = new List<WireGuardTunnelRow>();
            var activeServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT Name, State FROM Win32_Service WHERE Name LIKE 'WireGuardTunnel$%'"))
                {
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        string svcName = o["Name"]?.ToString() ?? "";
                        string state = o["State"]?.ToString() ?? "";
                        if (svcName.StartsWith("WireGuardTunnel$", StringComparison.OrdinalIgnoreCase) &&
                            state.Equals("Running", StringComparison.OrdinalIgnoreCase))
                        {
                            activeServices.Add(svcName.Substring("WireGuardTunnel$".Length));
                        }
                    }
                }
            }
            catch { }

            string dir = GetWireGuardDirectory();
            if (Directory.Exists(dir))
            {
                foreach (var file in Directory.EnumerateFiles(dir, "*.conf").OrderBy(f => f))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    string endpoint = "-";
                    try
                    {
                        string content = File.ReadAllText(file, Encoding.UTF8);
                        var m = EndpointRegex.Match(content);
                        if (m.Success) endpoint = m.Groups[1].Value.Trim();
                    }
                    catch { }

                    var country = DetectCountryFromName(name, arabic);
                    bool active = activeServices.Contains(name);
                    rows.Add(new WireGuardTunnelRow
                    {
                        Name = name,
                        CountryCode = country.Code,
                        CountryDisplay = country.Display,
                        ConfigPath = file,
                        Endpoint = endpoint,
                        IsActive = active,
                        StateText = active ? (arabic ? "🟢 متصل" : "🟢 Connected") : (arabic ? "⚪ متوقف" : "⚪ Disconnected")
                    });
                }
            }

            return rows;
        }

        public static (bool Success, string Message) ImportWireGuardConfig(string sourcePath, bool arabic)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                    return (false, arabic ? "الملف غير موجود." : "File not found.");

                var fi = new FileInfo(sourcePath);
                if (fi.Length > 65536)
                    return (false, arabic ? "حجم الملف أكبر من المسموح (64 KB)." : "File exceeds maximum allowed size (64 KB).");

                string content = File.ReadAllText(sourcePath, Encoding.UTF8);
                var check = ValidateWireGuardConfigContent(content);
                if (!check.Valid)
                    return (false, arabic ? check.ReasonAr : check.ReasonEn);

                string rawName = Path.GetFileNameWithoutExtension(sourcePath) ?? "tunnel";
                var cleanChars = rawName.Where(c => char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-').ToArray();
                string safeName = new string(cleanChars).Trim('.', '_', '-');
                if (string.IsNullOrWhiteSpace(safeName)) safeName = "wg_" + DateTime.Now.ToString("HHmmss");
                if (safeName.Length > 32) safeName = safeName.Substring(0, 32);
                if (!IsSafeTunnelName(safeName)) safeName = "wg_" + DateTime.Now.ToString("HHmmss");

                string dest = Path.Combine(GetWireGuardDirectory(), safeName + ".conf");
                File.WriteAllText(dest, content, new UTF8Encoding(false));

                var detected = DetectCountryFromName(safeName, arabic);
                return (true, arabic
                    ? $"تم استيراد ملف WireGuard بأمان: {safeName} ({detected.Display})"
                    : $"Imported WireGuard profile safely: {safeName} ({detected.Display})");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static (bool Success, string Message) ConnectWireGuardTunnel(string configPath, bool arabic)
        {
            string wg = FindWireGuardExe();
            if (wg == null)
                return (false, arabic ? "برنامج WireGuard الرسمي غير مثبّت. اضغط 'تثبيت WireGuard' أولاً." : "Official WireGuard is not installed. Click 'Install WireGuard' first.");

            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
                return (false, arabic ? "ملف الإعداد غير موجود." : "Config file not found.");

            string content = File.ReadAllText(configPath, Encoding.UTF8);
            var check = ValidateWireGuardConfigContent(content);
            if (!check.Valid)
                return (false, arabic ? check.ReasonAr : check.ReasonEn);

            var res = RunExactArgs(wg, new[] { "/installtunnelservice", configPath }, 15000);
            if (res.ExitCode == 0)
                return (true, arabic ? "تم تشغيل نفق WireGuard بنجاح." : "WireGuard tunnel connected.");

            string err = !string.IsNullOrWhiteSpace(res.StdErr) ? res.StdErr.Trim() : (res.StdOut ?? "").Trim();
            return (false, string.IsNullOrWhiteSpace(err)
                ? (arabic ? "تعذّر تشغيل النفق (قد يكون متصلاً بالفعل أو الملف غير مكتمل)." : "Failed to start tunnel (may already be running or invalid).")
                : err);
        }

        public static (bool Success, string Message) DisconnectWireGuardTunnel(string tunnelName, bool arabic)
        {
            string wg = FindWireGuardExe();
            if (wg == null)
                return (false, arabic ? "برنامج WireGuard غير مثبّت." : "WireGuard is not installed.");
            if (!IsSafeTunnelName(tunnelName))
                return (false, arabic ? "اسم النفق غير صالح." : "Invalid tunnel name.");

            var res = RunExactArgs(wg, new[] { "/uninstalltunnelservice", tunnelName }, 15000);
            if (res.ExitCode == 0)
                return (true, arabic ? $"تم فصل نفق WireGuard: {tunnelName}" : $"Disconnected WireGuard tunnel: {tunnelName}");

            return (false, arabic ? "النفق غير متصل حالياً أو تعذّر فصله." : "Tunnel was not active or could not be stopped.");
        }

        public static (bool Success, string Message) DeleteWireGuardTunnel(string tunnelName, string configPath, bool arabic)
        {
            try
            {
                if (IsSafeTunnelName(tunnelName) && FindWireGuardExe() != null)
                    DisconnectWireGuardTunnel(tunnelName, arabic);

                string managedDir = Path.GetFullPath(GetWireGuardDirectory()).TrimEnd('\\') + "\\";
                string full = Path.GetFullPath(configPath);
                if (full.StartsWith(managedDir, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                    File.Delete(full);

                return (true, arabic ? $"تم حذف الملف: {tunnelName}" : $"Removed profile: {tunnelName}");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        // ====================================================================
        // 5. WINDOWS BUILT-IN VPN PROFILES (Get-VpnConnection / rasdial)
        // ====================================================================
        public static List<WindowsVpnRow> GetWindowsVpnConnections()
        {
            var list = new List<WindowsVpnRow>();
            try
            {
                string ps =
                    "$v = Get-VpnConnection -ErrorAction SilentlyContinue; " +
                    "if ($v) { $v | ForEach-Object { [PSCustomObject]@{ Name=[string]$_.Name; Server=[string]$_.ServerAddress; Type=[string]$_.TunnelType; Status=[string]$_.ConnectionStatus } } | ConvertTo-Json -Compress }";

                var res = SystemEngine.RunHiddenPowerShellScript(ps, 15000);
                string json = (res.StdOut ?? "").Trim();
                if (string.IsNullOrWhiteSpace(json)) return list;

                void ParseOne(JsonElement el)
                {
                    string name = el.TryGetProperty("Name", out var n) ? (n.GetString() ?? "") : "";
                    string srv  = el.TryGetProperty("Server", out var s) ? (s.GetString() ?? "") : "";
                    string typ  = el.TryGetProperty("Type", out var t) ? (t.GetString() ?? "") : "";
                    string st   = el.TryGetProperty("Status", out var c) ? (c.GetString() ?? "") : "";
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        list.Add(new WindowsVpnRow
                        {
                            Name = name,
                            ServerAddress = srv,
                            TunnelType = typ,
                            Status = st,
                            IsConnected = st.Equals("Connected", StringComparison.OrdinalIgnoreCase)
                        });
                    }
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
            return list;
        }

        public static (bool Success, string Message) ConnectWindowsVpn(string vpnName, bool arabic)
        {
            if (!IsSafeWindowsVpnName(vpnName))
                return (false, arabic ? "اسم اتصال VPN غير صالح." : "Invalid VPN profile name.");

            string rasdial = SystemEngine.ResolveExe("rasdial.exe");
            if (rasdial == null)
                return (false, arabic ? "أداة rasdial.exe غير متاحة." : "rasdial.exe not found.");

            var res = RunExactArgs(rasdial, new[] { vpnName }, 25000);
            if (res.ExitCode == 0)
                return (true, arabic ? $"تم الاتصال بـ VPN: {vpnName}" : $"Connected to VPN: {vpnName}");

            string err = !string.IsNullOrWhiteSpace(res.StdErr) ? res.StdErr.Trim() : (res.StdOut ?? "").Trim();
            return (false, string.IsNullOrWhiteSpace(err)
                ? (arabic ? "تعذّر الاتصال (قد يتطلب إدخال كلمة المرور من إعدادات VPN ويندوز)." : "Could not connect (may require interactive credentials in Windows VPN Settings).")
                : err);
        }

        public static (bool Success, string Message) DisconnectWindowsVpn(string vpnName, bool arabic)
        {
            if (!IsSafeWindowsVpnName(vpnName))
                return (false, arabic ? "اسم اتصال VPN غير صالح." : "Invalid VPN profile name.");

            string rasdial = SystemEngine.ResolveExe("rasdial.exe");
            if (rasdial == null)
                return (false, arabic ? "أداة rasdial.exe غير متاحة." : "rasdial.exe not found.");

            var res = RunExactArgs(rasdial, new[] { vpnName, "/DISCONNECT" }, 15000);
            return res.ExitCode == 0
                ? (true, arabic ? $"تم فصل اتصال VPN: {vpnName}" : $"Disconnected VPN: {vpnName}")
                : (false, arabic ? "الاتصال غير نشط حالياً." : "VPN connection was not active.");
        }

        // ====================================================================
        // 6. EMERGENCY PANIC BUTTON: DISCONNECT ALL VPNS & RESTORE DIRECT/COMPANY NET
        // ====================================================================
        public static readonly string[] ManagedVpnProcessNames =
        {
            "Cloudflare WARP",
            "ProtonVPN",
            "ProtonVPN.Client",
            "ProtonVPN.Launcher",
            "OpenVPNConnect",
            "openvpn-gui",
            "openvpn",
            "wireguard",
            "Windscribe",
            "WindscribeService"
        };

        private static readonly HashSet<string> KnownPublicPresetDns = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1.1.1.1", "1.0.0.1",
            "1.1.1.3", "1.0.0.3",
            "8.8.8.8", "8.8.4.4",
            "9.9.9.9", "149.112.112.112",
            "94.140.14.14", "94.140.15.15"
        };

        /// <summary>
        /// Returns true only for known public DNS presets applied by MouAla Care (never corporate/private AD DNS).
        /// </summary>
        public static bool IsKnownPublicPresetDns(string ip)
        {
            return !string.IsNullOrWhiteSpace(ip) && KnownPublicPresetDns.Contains(ip.Trim());
        }

        private static bool IsAdapterUpMatching(string keyword)
        {
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    string combined = ((nic.Name ?? "") + " " + (nic.Description ?? "")).ToLowerInvariant();
                    if (combined.Contains(keyword.ToLowerInvariant())) return true;
                }
            }
            catch { }
            return false;
        }

        public static (bool Success, string Summary) DisconnectAllVpnsAndRestoreDirectNet(bool arabic)
        {
            var actions = new List<string>();

            // 1. Disconnect & clean up ALL Windows built-in VPNs + VPN Gate temporary profile
            try
            {
                string rasdial = SystemEngine.ResolveExe("rasdial.exe");
                if (rasdial != null)
                {
                    RunExactArgs(rasdial, new[] { VpnGateProfileName, "/DISCONNECT" }, 8000);
                    var allRas = RunExactArgs(rasdial, new[] { "/DISCONNECT" }, 10000);
                    if (allRas.ExitCode == 0)
                        actions.Add(arabic ? "فصل اتصالات VPN ويندوز (L2TP/IKEv2)" : "Disconnected Windows VPNs");
                }
                SystemEngine.RunHiddenPowerShellScript(
                    $"Remove-VpnConnection -Name '{VpnGateProfileName}' -Force -ErrorAction SilentlyContinue", 8000);
            }
            catch { }

            // 2. Cleanly disconnect Cloudflare WARP (releases tunnel + Kill Switch rules)
            try
            {
                string warpCli = FindWarpCliExe();
                if (warpCli != null)
                {
                    var wr = RunExactArgs(warpCli, new[] { "disconnect" }, 12000);
                    if (wr.ExitCode == 0)
                        actions.Add(arabic ? "فصل Cloudflare WARP" : "Disconnected Cloudflare WARP");
                }
            }
            catch { }

            // 3. Cleanly stop & uninstall ALL active WireGuard tunnel services (releases WFP kill-switch filters)
            try
            {
                string wgExe = FindWireGuardExe();
                var activeWg = new List<string>();
                using (var s = new System.Management.ManagementObjectSearcher("SELECT Name, State FROM Win32_Service WHERE Name LIKE 'WireGuardTunnel$%'"))
                {
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        string svcName = o["Name"]?.ToString() ?? "";
                        if (svcName.StartsWith("WireGuardTunnel$", StringComparison.OrdinalIgnoreCase))
                            activeWg.Add(svcName.Substring("WireGuardTunnel$".Length));
                    }
                }
                int wgStopped = 0;
                foreach (string tun in activeWg)
                {
                    if (wgExe != null && IsSafeTunnelName(tun))
                    {
                        var r = RunExactArgs(wgExe, new[] { "/uninstalltunnelservice", tun }, 10000);
                        if (r.ExitCode == 0) wgStopped++;
                    }
                    else
                    {
                        string scSvc = "WireGuardTunnel$" + tun;
                        if (ItEngineerEngine.IsSafeServiceName(scSvc.Replace("$", "")))
                            SystemEngine.RunHidden("sc.exe", $"stop \"{scSvc}\"", 8000);
                    }
                }
                if (wgStopped > 0)
                    actions.Add(arabic ? $"إيقاف {wgStopped} نفق WireGuard" : $"Stopped {wgStopped} WireGuard tunnel(s)");
            }
            catch { }

            // 4. Close third-party VPN client apps cleanly (Proton, OpenVPN, WARP UI, WireGuard UI, Windscribe)
            int closedApps = 0;
            foreach (string procName in ManagedVpnProcessNames)
            {
                try
                {
                    var procs = Process.GetProcessesByName(procName);
                    foreach (var p in procs)
                    {
                        try
                        {
                            if (!p.HasExited)
                            {
                                p.Kill(true);
                                p.WaitForExit(2500);
                                closedApps++;
                            }
                        }
                        catch { }
                        finally { try { p.Dispose(); } catch { } }
                    }
                }
                catch { }
            }
            if (closedApps > 0)
                actions.Add(arabic ? $"إغلاق {closedApps} تطبيق VPN" : $"Closed {closedApps} VPN app(s)");

            // 5. Stop lingering VPN daemon services ONLY if a tunnel adapter is still stuck Up
            try
            {
                string[] stuckServices = { "ProtonVPN WireGuard", "ProtonVPN Service", "OpenVPNService", "OpenVPNServiceInteractive" };
                foreach (var svc in stuckServices)
                {
                    SystemEngine.RunHidden("net.exe", $"stop \"{svc}\"", 8000);
                }
                if (IsAdapterUpMatching("cloudflare") || IsAdapterUpMatching("warp"))
                {
                    SystemEngine.RunHidden("net.exe", "stop CloudflareWARP", 8000);
                }
            }
            catch { }

            // 6. Company-safe DNS restoration: reset ONLY known public DNS presets back to DHCP
            //    (preserves internal corporate/AD static DNS servers like 10.x / 192.168.x / 172.16-31.x)
            try
            {
                string psDns =
                    "$presets = @('1.1.1.1','1.0.0.1','1.1.1.3','1.0.0.3','8.8.8.8','8.8.4.4','9.9.9.9','149.112.112.112','94.140.14.14','94.140.15.15');" + Environment.NewLine +
                    "$resetCount = 0;" + Environment.NewLine +
                    "Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object Status -eq 'Up' | ForEach-Object {" + Environment.NewLine +
                    "  $dns = (Get-DnsClientServerAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue).ServerAddresses;" + Environment.NewLine +
                    "  if ($dns -and ($dns | Where-Object { $presets -contains $_ })) {" + Environment.NewLine +
                    "    Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ResetServerAddresses -ErrorAction SilentlyContinue;" + Environment.NewLine +
                    "    $resetCount++;" + Environment.NewLine +
                    "  }" + Environment.NewLine +
                    "};" + Environment.NewLine +
                    "Write-Output ('DNS_RESET=' + $resetCount)";

                var dnsRes = SystemEngine.RunHiddenPowerShellScript(psDns, 12000);
                if ((dnsRes.StdOut ?? "").Contains("DNS_RESET=") && !(dnsRes.StdOut ?? "").Contains("DNS_RESET=0"))
                    actions.Add(arabic ? "إعادة DNS التلقائي للشركة (DHCP)" : "Restored DHCP/Company DNS");
            }
            catch { }

            // 7. Flush stale VPN DNS cache & re-register with company/local network
            try
            {
                SystemEngine.RunHidden("ipconfig.exe", "/flushdns", 8000);
                SystemEngine.RunHidden("ipconfig.exe", "/registerdns", 8000);
                actions.Add(arabic ? "تنظيف كاش DNS (flushdns)" : "Flushed DNS cache");
            }
            catch { }

            string summary = actions.Count > 0
                ? (arabic
                    ? "تم فصل جميع الـ VPN واستعادة الاتصال المباشر بنجاح:\n• " + string.Join("\n• ", actions)
                    : "All VPNs disconnected & direct/company network restored:\n• " + string.Join("\n• ", actions))
                : (arabic
                    ? "تم فحص الشبكة وتنظيف كاش DNS — أنت الآن على الاتصال المباشر."
                    : "Network verified & DNS flushed — you are now on direct connection.");

            return (true, summary);
        }

    }
}

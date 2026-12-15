using System.Linq;
using MouAlaCare.Services;
using Xunit;

namespace MouAlaCare.Tests
{
    public class SecurityAndEngineTests
    {
        [Theory]
        [InlineData("HP LaserJet Pro M404dn", true)]
        [InlineData("Canon_MF445dw-Floor2", true)]
        [InlineData("", false)]
        [InlineData("   ", false)]
        [InlineData("Printer'; calc.exe", false)]
        [InlineData("Printer & whoami", false)]
        [InlineData("Printer | net user", false)]
        [InlineData("Printer\u2018Inject", false)]
        public void IsSafePrinterName_ValidatesProperly(string input, bool expected)
        {
            Assert.Equal(expected, ItEngineerEngine.IsSafePrinterName(input));
        }

        [Theory]
        [InlineData("Spooler", true)]
        [InlineData("wuauserv", true)]
        [InlineData("DiagTrack", true)]
        [InlineData("My_Service-1.0", true)]
        [InlineData("", false)]
        [InlineData("Spooler & calc", false)]
        [InlineData("Spooler;whoami", false)]
        [InlineData("bad name", false)]
        public void IsSafeServiceName_ValidatesProperly(string input, bool expected)
        {
            Assert.Equal(expected, ItEngineerEngine.IsSafeServiceName(input));
        }

        [Theory]
        [InlineData("192.168.1.1", true)]
        [InlineData("8.8.8.8", true)]
        [InlineData("fileserver.corp.local", true)]
        [InlineData("PC-01", true)]
        [InlineData("", false)]
        [InlineData("192.168.1.1 & calc", false)]
        [InlineData("bad host", false)]
        public void IsValidHostOrIp_ValidatesProperly(string input, bool expected)
        {
            Assert.Equal(expected, ItEngineerEngine.IsValidHostOrIp(input));
        }

        [Theory]
        [InlineData("IT-WORKSTATION", true)]
        [InlineData("PC01", true)]
        [InlineData("123456", false)]           // all digits not allowed
        [InlineData("THIS-NAME-IS-WAY-TOO-LONG", false)] // > 15 chars
        [InlineData("BAD_NAME", false)]         // underscore invalid in NetBIOS
        [InlineData("", false)]
        public void IsValidComputerName_ValidatesProperly(string input, bool expected)
        {
            Assert.Equal(expected, ItEngineerEngine.IsValidComputerName(input));
        }

        [Theory]
        [InlineData("Google.Chrome", true)]
        [InlineData("Microsoft.VCRedist.2015+.x64", true)]
        [InlineData("7zip.7zip", true)]
        [InlineData("9NKSQGP7F2NH", true)]
        [InlineData("", false)]
        [InlineData("Google.Chrome; calc.exe", false)]
        [InlineData("Google.Chrome & whoami", false)]
        [InlineData("-badstart", false)]
        public void IsSafeWingetId_ValidatesProperly(string input, bool expected)
        {
            Assert.Equal(expected, SystemEngine.IsSafeWingetId(input));
        }

        [Fact]
        public void SanitizeDisplay_StripsShellMetacharacters()
        {
            string cleaned = SystemEngine.SanitizeDisplay("Winget & Install | (Test) $PATH ^%OS%");
            Assert.DoesNotContain("&", cleaned);
            Assert.DoesNotContain("|", cleaned);
            Assert.DoesNotContain("$", cleaned);
            Assert.DoesNotContain("%", cleaned);
            Assert.DoesNotContain("^", cleaned);
        }

        [Fact]
        public void SanitizeWingetInput_StripsUnsafeCharacters()
        {
            string cleaned = SystemEngine.SanitizeWingetInput("Google.Chrome; rm -rf / && calc");
            Assert.DoesNotContain(";", cleaned);
            Assert.DoesNotContain("&", cleaned);
            Assert.DoesNotContain("/", cleaned);
            Assert.Contains("Google.Chrome", cleaned);
        }

        [Theory]
        [InlineData(512, "512 B")]
        [InlineData(2048, "2 KB")]
        [InlineData(1048576, "1.0 MB")]
        public void FormatBytes_FormatsReadableUnits(double bytes, string expected)
        {
            Assert.Equal(expected, SystemEngine.FormatBytes(bytes));
        }

        [Fact]
        public void TweaksCatalog_HasUniqueIdsAndValidPresets()
        {
            var en = TweaksEngine.GetCatalog(arabic: false, refreshStates: false);
            var ar = TweaksEngine.GetCatalog(arabic: true, refreshStates: false);

            Assert.True(en.Count >= 20);
            Assert.Equal(en.Count, ar.Count);
            Assert.Equal(en.Count, en.Select(x => x.Id).Distinct().Count());
            Assert.Contains(en, x => x.IsDesktopPreset);
            Assert.Contains(en, x => x.IsLaptopPreset);
            Assert.Contains(en, x => x.IsPrivacyUiPreset);
            Assert.All(en, item =>
            {
                Assert.False(string.IsNullOrWhiteSpace(item.Name));
                Assert.False(string.IsNullOrWhiteSpace(item.Description));
            });
        }

        [Theory]
        [InlineData("Ethernet", true)]
        [InlineData("Wi-Fi", true)]
        [InlineData("Ethernet 2", true)]
        [InlineData("", false)]
        [InlineData("Wi-Fi'; calc.exe", false)]
        [InlineData("Ethernet & whoami", false)]
        public void IsSafeAdapterName_ValidatesProperly(string input, bool expected)
        {
            Assert.Equal(expected, ItEngineerEngine.IsSafeAdapterName(input));
        }


        [Theory]
        [InlineData("Proton-NL-Free", true)]
        [InlineData("wg_office.1", true)]
        [InlineData("", false)]
        [InlineData("-badstart", false)]
        [InlineData("bad name with spaces", false)]
        [InlineData("tunnel;whoami", false)]
        [InlineData("../escape", false)]
        [InlineData("this_tunnel_name_is_far_too_long_for_wireguard_33", false)]
        public void IsSafeTunnelName_ValidatesProperly(string input, bool expected)
        {
            Assert.Equal(expected, VpnEngine.IsSafeTunnelName(input));
        }

        [Theory]
        [InlineData("Corp-VPN", true)]
        [InlineData("Work IKEv2", true)]
        [InlineData("", false)]
        [InlineData("VPN & calc.exe", false)]
        [InlineData("VPN'; whoami", false)]
        public void IsSafeWindowsVpnName_ValidatesProperly(string input, bool expected)
        {
            Assert.Equal(expected, VpnEngine.IsSafeWindowsVpnName(input));
        }

        [Fact]
        public void ValidateWireGuardConfig_AcceptsCleanConfigAndRejectsShellHooks()
        {
            string cleanConfig = "[Interface]\nPrivateKey = AAAA\nAddress = 10.2.0.2/32\n\n[Peer]\nPublicKey = BBBB\nEndpoint = 185.159.157.1:51820\nAllowedIPs = 0.0.0.0/0\n";
            Assert.True(VpnEngine.IsValidWireGuardConfigContent(cleanConfig));

            string maliciousConfig = "[Interface]\nPrivateKey = AAAA\nPostUp = calc.exe\n\n[Peer]\nPublicKey = BBBB\nEndpoint = 1.2.3.4:51820\n";
            Assert.False(VpnEngine.IsValidWireGuardConfigContent(maliciousConfig));

            string missingPeer = "[Interface]\nPrivateKey = AAAA\n";
            Assert.False(VpnEngine.IsValidWireGuardConfigContent(missingPeer));
        }


        [Theory]
        [InlineData("US-FREE#1", "US")]
        [InlineData("FR_Paris_WG", "FR")]
        [InlineData("CA-Toronto-01", "CA")]
        [InlineData("UK-London", "GB")]
        [InlineData("DE-Frankfurt", "DE")]
        [InlineData("NL-FREE#2", "NL")]
        [InlineData("JP-Tokyo", "JP")]
        [InlineData("my_custom_home", "")]
        public void DetectCountryFromName_DetectsMajorCountries(string name, string expectedCode)
        {
            var res = VpnEngine.DetectCountryFromName(name, arabic: false);
            Assert.Equal(expectedCode, res.Code);
            Assert.False(string.IsNullOrWhiteSpace(res.Display));
        }

        [Fact]
        public void ParseVpnGateCsv_ParsesValidRowsAndRejectsInvalidIps()
        {
            string csv =
                "*vpn_servers\n" +
                "#HostName,IP,Score,Ping,Speed,CountryLong,CountryShort,NumVpnSessions,Uptime,TotalUsers,TotalTraffic,LogType,Operator,Message,OpenVPN_ConfigData_Base64\n" +
                "vpn1,198.51.100.10,500000,45,85000000,United States,US,12,1000,500,999999,2weeks,op,msg,Y2xpZW50\n" +
                "vpn2,198.51.100.20,900000,25,120000000,France,FR,8,2000,400,888888,2weeks,op,msg,Y2xpZW50\n" +
                "badhost,198.51.100.30;calc,999999,10,999999999,Japan,JP,1,100,10,100,2weeks,op,msg,Y2xpZW50\n" +
                "*\n";
            var rows = VpnEngine.ParseVpnGateCsv(csv, arabic: false);
            Assert.Equal(2, rows.Count);
            Assert.Equal("FR", rows[0].CountryCode); // Higher score sorted first
            Assert.Equal("198.51.100.20", rows[0].Ip);
            Assert.Equal("US", rows[1].CountryCode);
        }

        [Fact]
        public void IsValidOpenVpnConfigContent_BlocksShellDirectives()
        {
            string safe = "client\ndev tun\nproto tcp\nremote 198.51.100.10 443\n";
            Assert.True(VpnEngine.IsValidOpenVpnConfigContent(safe));

            string unsafeScript = "client\nremote 198.51.100.10 443\nscript-security 2\nup calc.exe\n";
            Assert.False(VpnEngine.IsValidOpenVpnConfigContent(unsafeScript));

            string unsafePlugin = "client\nremote 198.51.100.10 443\nplugin evil.dll\n";
            Assert.False(VpnEngine.IsValidOpenVpnConfigContent(unsafePlugin));
        }


        [Theory]
        [InlineData("1.1.1.1", true)]
        [InlineData("1.1.1.3", true)]
        [InlineData("8.8.8.8", true)]
        [InlineData("9.9.9.9", true)]
        [InlineData("94.140.14.14", true)]
        [InlineData("10.0.0.5", false)]        // corporate AD DNS must NOT be treated as preset
        [InlineData("192.168.1.1", false)]     // local router/corporate DNS must NOT be reset
        [InlineData("172.16.10.2", false)]     // private DNS must NOT be reset
        [InlineData("", false)]
        public void IsKnownPublicPresetDns_PreservesCorporatePrivateDns(string ip, bool expected)
        {
            Assert.Equal(expected, VpnEngine.IsKnownPublicPresetDns(ip));
        }


        [Fact]
        public void SelectBestVpnGateCandidates_FiltersByCountryAndRanksProperly()
        {
            var servers = new System.Collections.Generic.List<MouAlaCare.Models.VpnGateServerRow>
            {
                new MouAlaCare.Models.VpnGateServerRow { Ip = "198.51.100.1", CountryCode = "US", Score = 300000, SpeedMbps = 5.0,  PingMs = 40 },
                new MouAlaCare.Models.VpnGateServerRow { Ip = "198.51.100.2", CountryCode = "US", Score = 800000, SpeedMbps = 90.0, PingMs = 60 },
                new MouAlaCare.Models.VpnGateServerRow { Ip = "198.51.100.3", CountryCode = "FR", Score = 950000, SpeedMbps = 120.0, PingMs = 30 },
                new MouAlaCare.Models.VpnGateServerRow { Ip = "invalid_ip",   CountryCode = "US", Score = 999999, SpeedMbps = 500.0, PingMs = 5 }
            };

            var usBest = VpnEngine.SelectBestVpnGateCandidates(servers, "US", maxCount: 6);
            Assert.Equal(2, usBest.Count);
            Assert.Equal("198.51.100.2", usBest[0].Ip); // Fast + higher score first, invalid IP excluded

            var allBest = VpnEngine.SelectBestVpnGateCandidates(servers, "ALL", maxCount: 2);
            Assert.Equal(2, allBest.Count);
            Assert.Equal("198.51.100.3", allBest[0].Ip);
        }

        // ====================================================================
        // v9.4.0 SECURITY HARDENING REGRESSION TESTS
        // ====================================================================
        [Theory]
        [InlineData("auto", true)]
        [InlineData("delayed-auto", true)]
        [InlineData("demand", true)]
        [InlineData("disabled", true)]
        [InlineData("auto binPath= C:\\evil.exe", false)]
        [InlineData("demand obj= LocalSystem", false)]
        [InlineData("", false)]
        [InlineData("auto; calc.exe", false)]
        public void IsAllowedServiceStartMode_BlocksScArgumentInjection(string mode, bool expected)
        {
            Assert.Equal(expected, TweaksEngine.IsAllowedServiceStartMode(mode));
        }

        [Fact]
        public void SanitizeRestorePointDescription_StripsUnicodeQuotesAndShellChars()
        {
            string input = "Before Update\u2018; calc.exe; $env:TEMP `whoami`";
            string cleaned = MaintenanceEngine.SanitizeRestorePointDescription(input);
            Assert.DoesNotContain("\u2018", cleaned);
            Assert.DoesNotContain("'", cleaned);
            Assert.DoesNotContain(";", cleaned);
            Assert.DoesNotContain("$", cleaned);
            Assert.DoesNotContain("`", cleaned);
            Assert.StartsWith("Before Update", cleaned);
        }

        [Fact]
        public void IsValidOpenVpnConfigContent_StrictAllowlistBlocksConfigAndUnknownDirectives()
        {
            string safe = "client\ndev tun\nproto tcp\nremote 198.51.100.10 443\nnobind\n<ca>\nCERTDATA\n</ca>\n";
            Assert.True(VpnEngine.IsValidOpenVpnConfigContent(safe));

            string configInclude = "client\nremote 198.51.100.10 443\nconfig C:\\evil\\hooks.ovpn\n";
            Assert.False(VpnEngine.IsValidOpenVpnConfigContent(configInclude));

            string mgmt = "client\nremote 198.51.100.10 443\nmanagement 127.0.0.1 7505\n";
            Assert.False(VpnEngine.IsValidOpenVpnConfigContent(mgmt));

            string setenv = "client\nremote 198.51.100.10 443\nsetenv EVIL 1\n";
            Assert.False(VpnEngine.IsValidOpenVpnConfigContent(setenv));
        }

        [Fact]
        public void ValidateWireGuardConfig_StrictAllowlistBlocksUnknownKeysAndSections()
        {
            string unknownKey = "[Interface]\nPrivateKey = AAAA\nSaveConfig = true\n\n[Peer]\nPublicKey = BBBB\nEndpoint = 1.2.3.4:51820\n";
            Assert.False(VpnEngine.IsValidWireGuardConfigContent(unknownKey));

            string unknownSection = "[Interface]\nPrivateKey = AAAA\n[Peer]\nPublicKey = BBBB\n[Malicious]\nCmd = calc\n";
            Assert.False(VpnEngine.IsValidWireGuardConfigContent(unknownSection));
        }

        [Fact]
        public void ParseVpnGateCsv_SanitizesPathTraversalCountryCode()
        {
            string csv =
                "*vpn_servers\n" +
                "#HostName,IP,Score,Ping,Speed,CountryLong,CountryShort,NumVpnSessions,Uptime,TotalUsers,TotalTraffic,LogType,Operator,Message,OpenVPN_ConfigData_Base64\n" +
                "vpn1,198.51.100.10,500000,45,85000000,Evil,../../etc,12,1000,500,999999,2weeks,op,msg,Y2xpZW50\n";
            var rows = VpnEngine.ParseVpnGateCsv(csv, arabic: false);
            Assert.Single(rows);
            Assert.Equal("", rows[0].CountryCode);
        }

        [Theory]
        [InlineData("=CMD|' /C calc'!A0", "\"'=CMD|' /C calc'!A0\"")]
        [InlineData("+1+1", "\"'+1+1\"")]
        [InlineData("-2+3", "\"'-2+3\"")]
        [InlineData("@SUM(A1:A2)", "\"'@SUM(A1:A2)\"")]
        [InlineData("Normal text", "\"Normal text\"")]
        public void CsvEscape_NeutralizesFormulaInjection(string input, string expected)
        {
            Assert.Equal(expected, SystemEngine.CsvEscape(input));
        }

        [Fact]
        public void InspectWingetImportJson_DetectsPackagesAndNonOfficialSources()
        {
            string officialJson = "{\"Sources\":[{\"SourceDetails\":{\"Name\":\"winget\",\"Argument\":\"https://cdn.winget.microsoft.com/cache\"},\"Packages\":[{\"PackageIdentifier\":\"7zip.7zip\"}]}]}";
            var ok = SystemEngine.InspectWingetImportJson(officialJson);
            Assert.True(ok.Valid);
            Assert.False(ok.HasNonOfficialSource);
            Assert.Single(ok.PackageIds);

            string customSrcJson = "{\"Sources\":[{\"SourceDetails\":{\"Name\":\"custom\",\"Argument\":\"https://untrusted.example/repo\"},\"Packages\":[{\"PackageIdentifier\":\"Vendor.App\"}]}]}";
            var warn = SystemEngine.InspectWingetImportJson(customSrcJson);
            Assert.True(warn.Valid);
            Assert.True(warn.HasNonOfficialSource);

            string badIdJson = "{\"Sources\":[{\"SourceDetails\":{\"Name\":\"winget\"},\"Packages\":[{\"PackageIdentifier\":\"7zip.7zip; calc.exe\"}]}]}";
            var bad = SystemEngine.InspectWingetImportJson(badIdJson);
            Assert.False(bad.Valid);
        }

        [Fact]
        public void SanitizeLogText_RedactsProductKeysAndPrivateKeys()
        {
            string raw = "Activation failed for ABCDE-12345-FGHIJ-67890-KLMNO and PrivateKey = supersecretbase64==";
            string clean = MouAlaCare.App.SanitizeLogText(raw);
            Assert.DoesNotContain("ABCDE-12345", clean);
            Assert.DoesNotContain("supersecretbase64", clean);
            Assert.Contains("[REDACTED]", clean);
        }

        [Fact]
        public void VerifyAuthenticodeSignature_RejectsMissingAndUnsignedPaths()
        {
            Assert.False(SystemEngine.VerifyAuthenticodeSignature(""));
            Assert.False(SystemEngine.VerifyAuthenticodeSignature(@"C:\NonExistent\fake_binary.exe"));
        }

        [Fact]
        public void ResolveSystemExe_RejectsUntrustedArbitraryExePaths()
        {
            Assert.Null(SystemEngine.ResolveSystemExe(@"C:\Temp\evil.exe"));
            Assert.Null(SystemEngine.ResolveSystemExe("unknown_nonexistent_tool.exe"));
        }


        [Fact]
        public void ResolveSystemExe_RejectsExecutablesOutsideTrustedWindowsAndProgramFilesRoots()
        {
            string userTempExe = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mouala-untrusted-test.exe");
            try
            {
                System.IO.File.WriteAllText(userTempExe, "not an executable");
                Assert.False(SystemEngine.IsTrustedInstalledExecutablePath(userTempExe));
                Assert.Null(SystemEngine.ResolveSystemExe(userTempExe));
            }
            finally
            {
                try { if (System.IO.File.Exists(userTempExe)) System.IO.File.Delete(userTempExe); } catch { }
            }

            string systemCmd = System.IO.Path.Combine(SystemEngine.SystemDir, "cmd.exe");
            Assert.True(SystemEngine.IsTrustedInstalledExecutablePath(systemCmd));
        }

        [Fact]
        public void IsValidOpenVpnConfigContent_RejectsInvalidRemoteAndNestedInlineBlocks()
        {
            Assert.False(VpnEngine.IsValidOpenVpnConfigContent("client\nremote\n"));
            Assert.False(VpnEngine.IsValidOpenVpnConfigContent("client\nremote vpn.example 70000\n"));
            Assert.False(VpnEngine.IsValidOpenVpnConfigContent("client\nremote vpn.example 443\n<ca>\n<key>\nDATA\n</key>\n</ca>\n"));
            Assert.False(VpnEngine.IsValidOpenVpnConfigContent("client\nremote vpn.example 443\n<ca>\nDATA\n</key>\n"));
        }

        [Fact]
        public void ValidateWireGuardConfig_RejectsDuplicateKeysAndInterfaceSections()
        {
            string duplicateKey = "[Interface]\nPrivateKey = AAAA\nPrivateKey = BBBB\n[Peer]\nPublicKey = CCCC\n";
            Assert.False(VpnEngine.IsValidWireGuardConfigContent(duplicateKey));

            string duplicateInterface = "[Interface]\nPrivateKey = AAAA\n[Interface]\nPrivateKey = BBBB\n[Peer]\nPublicKey = CCCC\n";
            Assert.False(VpnEngine.IsValidWireGuardConfigContent(duplicateInterface));

            string peerWithoutKey = "[Interface]\nPrivateKey = AAAA\n[Peer]\nAllowedIPs = 0.0.0.0/0\n[Peer]\nPublicKey = CCCC\n";
            Assert.False(VpnEngine.IsValidWireGuardConfigContent(peerWithoutKey));
        }

        [Fact]
        public void LegacyShellInterfaces_AreRemoved()
        {
            Assert.Null(typeof(SystemEngine).GetMethod("RunCmd"));
            Assert.Null(typeof(SystemEngine).GetMethod("RunHidden"));
            Assert.Null(typeof(ItEngineerEngine).GetMethod("RelaxPointAndPrintPolicy"));
            Assert.Null(typeof(TweaksEngine).GetMethod("RestartExplorer"));
        }

        [Fact]
        public void CleanupCategories_PreserveRecentTemporaryFiles()
        {
            var categories = SystemEngine.CreateCleanupCategories();
            Assert.All(
                categories.Where(c => c.Key == "utemp" || c.Key == "wtemp" || c.Key == "edge" || c.Key == "chrome"),
                c => Assert.True(c.MinAgeHours >= 24));
        }

    }
}

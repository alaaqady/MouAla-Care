using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using MouAlaCare.Models;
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
        [InlineData("123456", false)]
        [InlineData("THIS-NAME-IS-WAY-TOO-LONG", false)]
        [InlineData("BAD_NAME", false)]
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
            string userTempExe = Path.Combine(Path.GetTempPath(), "mouala-untrusted-test.exe");
            try
            {
                File.WriteAllText(userTempExe, "not an executable");
                Assert.False(SystemEngine.IsTrustedInstalledExecutablePath(userTempExe));
                Assert.Null(SystemEngine.ResolveSystemExe(userTempExe));
            }
            finally
            {
                try { if (File.Exists(userTempExe)) File.Delete(userTempExe); } catch { }
            }

            string systemCmd = Path.Combine(SystemEngine.SystemDir, "cmd.exe");
            Assert.True(SystemEngine.IsTrustedInstalledExecutablePath(systemCmd));
        }

        [Fact]
        public void RemovedAttackSurfacesAndDeadCode_AreAbsent()
        {
            Assert.Null(typeof(SystemEngine).Assembly.GetType("MouAlaCare.Services.VpnEngine"));
            Assert.Null(typeof(SystemEngine).GetMethod("RunCmd"));
            Assert.Null(typeof(SystemEngine).GetMethod("RunHidden"));
            Assert.Null(typeof(SystemEngine).GetMethod("GetStartupApps"));
            Assert.Null(typeof(SystemEngine).GetMethod("GetTopProcesses"));
            Assert.Null(typeof(SystemEngine).GetMethod("GetServices"));
            Assert.Null(typeof(ItEngineerEngine).GetMethod("RelaxPointAndPrintPolicy"));
            Assert.Null(typeof(ItEngineerEngine).GetMethod("FixPrinterSharingRpcSafe"));
            Assert.Null(typeof(ItEngineerEngine).GetMethod("RestorePrinterSharingDefaults"));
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

        [Fact]
        public void IsSafeCleanupPath_AllowsKnownTempAndCacheAndRejectsUnsafeRoots()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

            Assert.True(SystemEngine.IsSafeCleanupPath(Path.Combine(localAppData, "Temp")));
            Assert.True(SystemEngine.IsSafeCleanupPath(Path.Combine(localAppData, @"Temp\2")));
            Assert.True(SystemEngine.IsSafeCleanupPath(Path.Combine(windowsDir, "Temp")));
            Assert.True(SystemEngine.IsSafeCleanupPath(Path.Combine(localAppData, @"NVIDIA\DXCache")));

            Assert.False(SystemEngine.IsSafeCleanupPath(""));
            Assert.False(SystemEngine.IsSafeCleanupPath(@"relative\Temp"));
            Assert.False(SystemEngine.IsSafeCleanupPath(localAppData));
            Assert.False(SystemEngine.IsSafeCleanupPath(Path.Combine(localAppData, "Programs")));
            Assert.False(SystemEngine.IsSafeCleanupPath(Path.Combine(windowsDir, "System32")));
            Assert.False(SystemEngine.IsSafeCleanupPath(Environment.GetFolderPath(Environment.SpecialFolder.Desktop)));
        }

        [Fact]
        public void ProtectedDirectoryAclUpgrade_AllowsReadOnlyLegacyAndRejectsNonAdminWrite()
        {
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

            var legacyReadOnly = new DirectorySecurity();
            legacyReadOnly.SetOwner(adminsSid);
            legacyReadOnly.AddAccessRule(new FileSystemAccessRule(
                adminsSid, FileSystemRights.FullControl, AccessControlType.Allow));
            legacyReadOnly.AddAccessRule(new FileSystemAccessRule(
                usersSid, FileSystemRights.ReadAndExecute, AccessControlType.Allow));

            Assert.True(SystemEngine.IsAdminOrSystemOwner(legacyReadOnly));
            Assert.False(SystemEngine.HasNonAdminWriteRule(legacyReadOnly));

            var unsafeModify = new DirectorySecurity();
            unsafeModify.SetOwner(adminsSid);
            unsafeModify.AddAccessRule(new FileSystemAccessRule(
                usersSid, FileSystemRights.Modify, AccessControlType.Allow));
            Assert.True(SystemEngine.HasNonAdminWriteRule(unsafeModify));

            var unsafeWrite = new DirectorySecurity();
            unsafeWrite.SetOwner(adminsSid);
            unsafeWrite.AddAccessRule(new FileSystemAccessRule(
                usersSid, FileSystemRights.CreateFiles, AccessControlType.Allow));
            Assert.True(SystemEngine.HasNonAdminWriteRule(unsafeWrite));

            var unsafeDelete = new DirectorySecurity();
            unsafeDelete.SetOwner(adminsSid);
            unsafeDelete.AddAccessRule(new FileSystemAccessRule(
                usersSid, FileSystemRights.Delete, AccessControlType.Allow));
            Assert.True(SystemEngine.HasNonAdminWriteRule(unsafeDelete, allowInheritedProgramDataAppend: true));
        }

        [Fact]
        public void PortableMode_DetectsFlagTogglesCleanlyAndResolvesPortableDataPaths()
        {
            string usbRoot = Path.Combine(Path.GetTempPath(), "mouala_usb_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(usbRoot);
            try
            {
                Assert.False(SystemEngine.IsPortableModeEnabled(usbRoot));
                var stdPaths = SystemEngine.ResolveStoragePaths(usbRoot);
                Assert.False(stdPaths.IsPortable);

                var settings = new AppSettings { IsArabic = true, IsDarkTheme = false, AccentColor = "Emerald" };
                var enableRes = SystemEngine.SetPortableMode(true, arabic: false, appBaseDir: usbRoot, currentSettings: settings);
                Assert.True(enableRes.Success);
                Assert.True(SystemEngine.IsPortableModeEnabled(usbRoot));
                Assert.True(File.Exists(Path.Combine(usbRoot, SystemEngine.PortableFlagFileName)));
                Assert.True(File.Exists(Path.Combine(usbRoot, "PortableData", "settings.json")));

                var portPaths = SystemEngine.ResolveStoragePaths(usbRoot);
                Assert.True(portPaths.IsPortable);
                Assert.Equal(Path.Combine(usbRoot, "PortableData"), portPaths.DataDir);
                Assert.Equal(Path.Combine(usbRoot, "PortableData", "Reports"), portPaths.ReportsDir);

                var disableRes = SystemEngine.SetPortableMode(false, arabic: false, appBaseDir: usbRoot);
                Assert.True(disableRes.Success);
                Assert.False(SystemEngine.IsPortableModeEnabled(usbRoot));
                Assert.False(File.Exists(Path.Combine(usbRoot, SystemEngine.PortableFlagFileName)));
            }
            finally
            {
                try { if (Directory.Exists(usbRoot)) Directory.Delete(usbRoot, true); } catch { }
            }
        }

        // ====================================================================
        // v9.9.1 SECURITY HARDENING REGRESSION TESTS
        // ====================================================================
        [Fact]
        public void ResolveExe_RejectsHttpsUrlsAfterVpnRemoval()
        {
            Assert.Null(SystemEngine.ResolveExe("https://example.com/"));
            Assert.NotNull(SystemEngine.ResolveExe("ms-settings:windowsupdate"));
            Assert.NotNull(SystemEngine.ResolveExe("windowsdefender:"));
        }

        [Theory]
        [InlineData("lsass", true)]
        [InlineData("csrss", true)]
        [InlineData("svchost", true)]
        [InlineData("MsMpEng", true)]
        [InlineData("MouAla_Care", true)]
        [InlineData("", true)]
        [InlineData("notepad", false)]
        [InlineData("chrome", false)]
        public void IsProtectedSystemProcessName_BlocksCriticalWindowsProcesses(string procName, bool expected)
        {
            Assert.Equal(expected, SecurityAuditEngine.IsProtectedSystemProcessName(procName));
        }

        [Fact]
        public void TryTerminateConnectionProcess_RejectsSelfSystemAndMismatchedPid()
        {
            var selfRes = SecurityAuditEngine.TryTerminateConnectionProcess(Environment.ProcessId, "dotnet", arabic: false);
            Assert.False(selfRes.Success);

            var sysRes = SecurityAuditEngine.TryTerminateConnectionProcess(4, "System", arabic: false);
            Assert.False(sysRes.Success);

            var protRes = SecurityAuditEngine.TryTerminateConnectionProcess(999999, "lsass", arabic: false);
            Assert.False(protRes.Success);
        }

        [Fact]
        public void ReadAndInspectWingetImportFile_RejectsMissingAndOversizedFiles()
        {
            var missing = SystemEngine.ReadAndInspectWingetImportFile(@"C:\NonExistent\programs.json");
            Assert.False(missing.Valid);

            string tmpFile = Path.Combine(Path.GetTempPath(), "mouala_big_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(tmpFile, new string(' ', (int)SystemEngine.MaxWingetImportBytes + 16));
                var big = SystemEngine.ReadAndInspectWingetImportFile(tmpFile);
                Assert.False(big.Valid);
            }
            finally
            {
                try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch { }
            }
        }

        [Theory]
        [InlineData("ABCDE-12345-FGHIJ-67890-KLMNO", true)]
        [InlineData("abcde-12345-fghij-67890-klmno", true)]
        [InlineData("ABCDE-12345-FGHIJ-67890-KLMNO; calc", false)]
        [InlineData("SHORT-KEY", false)]
        [InlineData("", false)]
        public void IsValidWindowsProductKey_ValidatesProperly(string key, bool expected)
        {
            Assert.Equal(expected, SystemEngine.IsValidWindowsProductKey(key));
        }
    }
}

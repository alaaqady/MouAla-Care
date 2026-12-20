using System;
using System.Collections.Generic;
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

        // ====================================================================
        // v9.9.3 AUTO-WINGET BOOTSTRAP SECURITY & COMPATIBILITY TESTS
        // ====================================================================
        [Theory]
        [InlineData(17762, false)]
        [InlineData(14393, false)]
        [InlineData(17763, true)]
        [InlineData(19045, true)]
        [InlineData(22631, true)]
        [InlineData(26100, true)]
        public void WingetBootstrap_IsWindowsBuildSupported_Enforces1809Minimum(int build, bool expected)
        {
            Assert.Equal(expected, WingetBootstrapService.IsWindowsBuildSupported(build));
        }

        [Theory]
        [InlineData("https://aka.ms/getwinget", true)]
        [InlineData("https://aka.ms/Microsoft.VCLibs.x64.14.00.Desktop.appx", true)]
        [InlineData("https://github.com/microsoft/winget-cli/releases/latest/download/DesktopAppInstaller_Dependencies.zip", true)]
        [InlineData("https://objects.githubusercontent.com/github-production-release-asset-2e65be/test.msixbundle", true)]
        [InlineData("https://release-assets.githubusercontent.com/github-production-release-asset/test.msixbundle", true)]
        [InlineData("https://download.microsoft.com/download/test.appx", true)]
        [InlineData("http://aka.ms/getwinget", false)]
        [InlineData("https://github.com/untrusted-user/winget-cli/releases/latest/download/evil.msixbundle", false)]
        [InlineData("https://evil.example/Microsoft.DesktopAppInstaller.msixbundle", false)]
        [InlineData("https://aka.ms:8443/getwinget", false)]
        [InlineData("https://user@aka.ms/getwinget", false)]
        public void WingetBootstrap_IsAllowedDownloadUri_EnforcesStrictMicrosoftAllowlist(string url, bool expected)
        {
            Assert.Equal(expected, WingetBootstrapService.IsAllowedDownloadUri(new Uri(url)));
        }

        [Theory]
        [InlineData("x64/Microsoft.UI.Xaml.2.8_8.2310.30001.0_x64__8wekyb3d8bbwe.appx", true)]
        [InlineData("x64/Microsoft.VCLibs.140.00.UWPDesktop_14.0.33728.0_x64__8wekyb3d8bbwe.appx", true)]
        [InlineData("Microsoft.VCLibs.x64.14.00.Desktop.appx", true)]
        [InlineData("../x64/evil.appx", false)]
        [InlineData("arm64/Microsoft.UI.Xaml.2.8.appx", false)]
        [InlineData("x86/Microsoft.VCLibs.appx", false)]
        [InlineData("x64/payload.exe", false)]
        [InlineData("/abs/x64/pkg.appx", false)]
        [InlineData("", false)]
        public void WingetBootstrap_IsSafeDependencyZipEntry_BlocksZipSlipAndNonX64(string entry, bool expected)
        {
            Assert.Equal(expected, WingetBootstrapService.IsSafeDependencyZipEntry(entry));
        }

        [Fact]
        public void WingetBootstrap_FindOfflineBundleFiles_LocatesLocalBundleAndDeps()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "mouala_wg_off_" + Guid.NewGuid().ToString("N"));
            string offDir = Path.Combine(tempRoot, "WingetOffline");
            Directory.CreateDirectory(offDir);
            try
            {
                string bundle = Path.Combine(offDir, "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle");
                string dep = Path.Combine(offDir, "Microsoft.VCLibs.x64.14.00.Desktop.appx");
                File.WriteAllText(bundle, "placeholder");
                File.WriteAllText(dep, "placeholder");

                var found = WingetBootstrapService.FindOfflineBundleFiles(tempRoot);
                Assert.Equal(bundle, found.BundlePath);
                Assert.Single(found.DependencyPaths);
                Assert.Equal(dep, found.DependencyPaths[0]);
            }
            finally
            {
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        [Theory]
        [InlineData("ms-windows-store://pdp/?productid=9NBLGGH4NNS1", true)]
        [InlineData("https://aka.ms/getwinget", true)]
        [InlineData("https://apps.microsoft.com/detail/9NBLGGH4NNS1", true)]
        [InlineData("https://evil.example/winget", false)]
        [InlineData("ms-windows-store://pdp/?productid=FAKEID", false)]
        [InlineData("cmd.exe", false)]
        [InlineData("", false)]
        public void WingetBootstrap_IsAllowedRedirectTarget_OnlyAllowsOfficialMicrosoftTargets(string target, bool expected)
        {
            Assert.Equal(expected, WingetBootstrapService.IsAllowedRedirectTarget(target));
        }

        [Fact]
        public void WingetBootstrap_AllowsCdnWingetMicrosoftCom()
        {
            Assert.True(WingetBootstrapService.IsAllowedDownloadUri(new Uri("https://cdn.winget.microsoft.com/cache/pkg.appx")));
        }

        // ====================================================================
        // v9.9.5 LAPTOP HIGH-DPI WINDOW FIT TESTS
        // ====================================================================
        [Theory]
        [InlineData(0, 0, 1280, 672)]   // 1920x1080 @ 150% DPI laptop
        [InlineData(0, 0, 1366, 728)]   // 1366x768 @ 100% laptop
        [InlineData(0, 0, 1092, 576)]   // 1366x768 @ 125% DPI laptop
        [InlineData(0, 0, 1536, 816)]   // 1920x1080 @ 125% DPI laptop
        [InlineData(0, 0, 1920, 1040)]  // 1920x1080 @ 100% desktop
        [InlineData(1920, 0, 1280, 680)] // Secondary laptop monitor offset
        public void ComputeFittedWindowBounds_NeverClipsTitleBarOrEdgesOnAnyLaptopResolution(
            double workLeft, double workTop, double workWidth, double workHeight)
        {
            var r = SystemEngine.ComputeFittedWindowBounds(
                workLeft, workTop, workWidth, workHeight,
                desiredWidth: 1220, desiredHeight: 740,
                desiredMinWidth: 820, desiredMinHeight: 520,
                margin: 12);

            Assert.True(r.Left >= workLeft, $"Left {r.Left} < workLeft {workLeft}");
            Assert.True(r.Top >= workTop, $"Top {r.Top} < workTop {workTop}");
            Assert.True(r.Left + r.Width <= workLeft + workWidth, "Window width overflowed right edge");
            Assert.True(r.Top + r.Height <= workTop + workHeight, "Window height overflowed bottom edge");
            Assert.True(r.MinWidth <= r.Width, "MinWidth exceeded fitted Width");
            Assert.True(r.MinHeight <= r.Height, "MinHeight exceeded fitted Height");
        }

        // ====================================================================
        // v9.9.6 DATAGRID SORTING & SELECT-ALL TESTS
        // ====================================================================
        [Theory]
        [InlineData("⚡ الأداء", "الأداء")]
        [InlineData("🔒 Privacy", "Privacy")]
        [InlineData("🛠 الصيانة والفحص", "الصيانة والفحص")]
        [InlineData("✔ مفعّل", "مفعّل")]
        [InlineData("   Normal Text  ", "Normal Text")]
        public void NaturalPropertyComparer_NormalizeSortText_StripsLeadingEmojisAndSymbols(string raw, string expected)
        {
            Assert.Equal(expected, NaturalPropertyComparer.NormalizeSortText(raw));
        }

        [Fact]
        public void NaturalPropertyComparer_SortsCleanupCategoriesNumericallyByBytesNotSizeText()
        {
            var items = new System.Collections.Generic.List<CleanupCategory>
            {
                new CleanupCategory { Key = "wtemp",   PathsSummary = "ملفات ويندوز المؤقتة",  Bytes = 166.6 * 1048576,    SizeText = "166.6 MB" },
                new CleanupCategory { Key = "utemp",   PathsSummary = "ملفات المستخدم المؤقتة", Bytes = 2.70 * 1073741824,  SizeText = "2.70 GB" },
                new CleanupCategory { Key = "recycle", PathsSummary = "سلة المحذوفات",          Bytes = 702.4 * 1048576,    SizeText = "702.4 MB" },
                new CleanupCategory { Key = "edge",    PathsSummary = "ذاكرة Edge",             Bytes = 0,                  SizeText = "0 B" },
                new CleanupCategory { Key = "thumb",   PathsSummary = "ذاكرة الصور",            Bytes = 8.0 * 1048576,      SizeText = "8.0 MB" },
                new CleanupCategory { Key = "wer",     PathsSummary = "تقارير أخطاء ويندوز",    Bytes = 1.2 * 1048576,      SizeText = "1.2 MB" },
            };

            var asc = items.ToList();
            asc.Sort((a, b) => new NaturalPropertyComparer("Bytes", System.ComponentModel.ListSortDirection.Ascending).Compare(a, b));
            Assert.Equal(new[] { "edge", "wer", "thumb", "wtemp", "recycle", "utemp" }, asc.Select(x => x.Key).ToArray());

            var desc = items.ToList();
            desc.Sort((a, b) => new NaturalPropertyComparer("Bytes", System.ComponentModel.ListSortDirection.Descending).Compare(a, b));
            Assert.Equal(new[] { "utemp", "recycle", "wtemp", "thumb", "wer", "edge" }, desc.Select(x => x.Key).ToArray());
        }

        [Fact]
        public void NaturalPropertyComparer_SortsArabicCategoriesAndEmojiCategoriesAlphabetically()
        {
            var tweaks = new System.Collections.Generic.List<TweakItem>
            {
                new TweakItem { Id = "sys",  Category = "🛠 النظام" },
                new TweakItem { Id = "perf", Category = "⚡ الأداء" },
                new TweakItem { Id = "ui",   Category = "🎨 الواجهة" },
                new TweakItem { Id = "priv", Category = "🔒 الخصوصية" },
            };

            tweaks.Sort((a, b) => new NaturalPropertyComparer("Category", System.ComponentModel.ListSortDirection.Ascending).Compare(a, b));
            Assert.Equal("perf", tweaks[0].Id); // الأداء starts with ا
            Assert.Equal("priv", tweaks[1].Id); // الخصوصية starts with ا+ل+خ
            Assert.Equal("sys",  tweaks[2].Id); // النظام starts with ا+ل+ن
            Assert.Equal("ui",   tweaks[3].Id); // الواجهة starts with ا+ل+و
        }

        [Fact]
        public void NaturalPropertyComparer_KeepsNullNumericMetricsAtBottomAndSortsNaturalNumbers()
        {
            Assert.True(NaturalPropertyComparer.CompareNaturalStrings("Disk 2", "Disk 10") < 0);

            var disks = new System.Collections.Generic.List<DiskSmartRow>
            {
                new DiskSmartRow { DiskIndex = "Disk 0", TemperatureC = null },
                new DiskSmartRow { DiskIndex = "Disk 1", TemperatureC = 45 },
                new DiskSmartRow { DiskIndex = "Disk 2", TemperatureC = 32 },
            };

            var asc = disks.ToList();
            asc.Sort((a, b) => new NaturalPropertyComparer("TemperatureC", System.ComponentModel.ListSortDirection.Ascending).Compare(a, b));
            Assert.Equal(32, asc[0].TemperatureC);
            Assert.Equal(45, asc[1].TemperatureC);
            Assert.Null(asc[2].TemperatureC);

            var desc = disks.ToList();
            desc.Sort((a, b) => new NaturalPropertyComparer("TemperatureC", System.ComponentModel.ListSortDirection.Descending).Compare(a, b));
            Assert.Equal(45, desc[0].TemperatureC);
            Assert.Equal(32, desc[1].TemperatureC);
            Assert.Null(desc[2].TemperatureC);
        }

        // ====================================================================
        // v9.9.10 CTRL+K QUICK COMMAND KEYWORD SEARCH TESTS
        // ====================================================================
        [Theory]
        [InlineData("Clear Print Spooler Queue", "Action", "printer spooler طباعة علق", "", true)]
        [InlineData("Clear Print Spooler Queue", "Action", "printer spooler طباعة علق", "spooler", true)]
        [InlineData("Clear Print Spooler Queue", "Action", "printer spooler طباعة علق", "طباعة علق", true)]
        [InlineData("Device Manager (devmgmt.msc)", "Windows", "drivers devmgmt ادارة الاجهزة", "devmgmt win", true)]
        [InlineData("Set DNS: Cloudflare (1.1.1.1)", "Action", "dns cloudflare 1.1.1.1 نت", "1.1.1.1", true)]
        [InlineData("Set DNS: Cloudflare (1.1.1.1)", "Action", "dns cloudflare 1.1.1.1 نت", "google", false)]
        public void MatchesCommandQuery_MatchesMultiTokenArabicAndEnglishKeywords(
            string title, string category, string keywords, string query, bool expected)
        {
            Assert.Equal(expected, SystemEngine.MatchesCommandQuery(title, category, keywords, query));
        }

        // ====================================================================
        // v9.9.11 QUICK BOOST & CLEAN ENGINE TESTS
        // ====================================================================
        [Theory]
        [InlineData("lsass", true)]
        [InlineData("csrss.exe", true)]
        [InlineData("dwm", true)]
        [InlineData("MsMpEng", true)]
        [InlineData("explorer", true)]
        [InlineData("MouAla_Care", true)]
        [InlineData("", true)]
        [InlineData("chrome", false)]
        [InlineData("msedge", false)]
        [InlineData("notepad", false)]
        public void QuickBoost_IsProtectedProcessName_GuardsCriticalWindowsProcesses(string procName, bool expectedProtected)
        {
            Assert.Equal(expectedProtected, QuickBoostEngine.IsProtectedProcessName(procName));
        }

        [Fact]
        public void QuickBoost_ParsePowerSchemeOutput_DetectsPowerSaverAndBalanced()
        {
            var saver = QuickBoostEngine.ParsePowerSchemeOutput(
                "Power Scheme GUID: a1841308-3541-4fab-bc81-f71556f20b4a  (Power saver)");
            Assert.True(saver.IsPowerSaver);
            Assert.Equal("Power saver", saver.Name);

            var balanced = QuickBoostEngine.ParsePowerSchemeOutput(
                "Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)");
            Assert.False(balanced.IsPowerSaver);
            Assert.Equal("Balanced", balanced.Name);
        }

        [Fact]
        public void QuickBoost_FormatBoostSummary_IncludesBeforeAfterMetricsAndTopConsumers()
        {
            var r = new QuickBoostResult
            {
                RamUsedBeforeMB = 9200,
                RamUsedAfterMB = 7950,
                RamTotalMB = 16384,
                RamPercentBefore = 56,
                RamPercentAfter = 48,
                TrimmedProcessCount = 14,
                StandbyListPurged = true,
                DiskFreedBytes = 150 * 1048576.0,
                DnsFlushed = true,
                CpuPercentBefore = 35,
                CpuPercentAfter = 18,
                ActivePowerPlanName = "Power saver",
                IsPowerSaverActive = true,
                HeavyCpuApps = new System.Collections.Generic.List<ProcessResourceSample>
                {
                    new ProcessResourceSample { Name = "chrome", CpuPercent = 21.4, RamMB = 1420 }
                },
                HeavyRamApps = new System.Collections.Generic.List<ProcessResourceSample>
                {
                    new ProcessResourceSample { Name = "chrome", CpuPercent = 21.4, RamMB = 1420 }
                }
            };

            Assert.Equal(1250, r.RamFreedMB);
            string arSummary = QuickBoostEngine.FormatBoostSummary(r, arabic: true);
            Assert.Contains("56%", arSummary);
            Assert.Contains("48%", arSummary);
            Assert.Contains("chrome", arSummary);
            Assert.Contains("Power Saver", arSummary);

            string enSummary = QuickBoostEngine.FormatBoostSummary(r, arabic: false);
            Assert.Contains("1,250 MB", enSummary);
            Assert.Contains("Standby List Purge: Completed", enSummary);
        }

        [Fact]
        public void QuickBoost_FormatBoostSummary_ArabicUsesRtlMarksAndIsolatesLatinUnits()
        {
            var r = new QuickBoostResult
            {
                RamUsedBeforeMB = 6000,
                RamUsedAfterMB = 3365,
                RamPercentBefore = 21,
                RamPercentAfter = 17,
                TrimmedProcessCount = 75,
                StandbyListPurged = true,
                DiskFreedBytes = 5.0 * 1048576.0,
                DnsFlushed = true,
                CpuPercentBefore = 20,
                CpuPercentAfter = 4,
                ActivePowerPlanName = "Ultimate Performance"
            };

            string ar = QuickBoostEngine.FormatBoostSummary(r, arabic: true);
            Assert.Contains("\u200F", ar); // Right-to-Left Mark for Arabic lines
            Assert.Contains("\u2066~2,635 MB\u2069", ar); // Isolated LTR numeric unit
            Assert.Contains("\u2066Ultimate Performance\u2069", ar);
            Assert.Contains("من \u206621%\u2069 إلى \u206617%\u2069", ar);
        }

        // ====================================================================
        // v9.9.14 EXTERNAL DEPENDENCY ROUTER TESTS
        // ====================================================================
        [Theory]
        [InlineData("winget", "Microsoft.AppInstaller")]
        [InlineData("wireshark", "WiresharkFoundation.Wireshark")]
        [InlineData("nmap", "Insecure.Nmap")]
        [InlineData("iperf3", "ar51an.iPerf3")]
        [InlineData("sysinternals", "Microsoft.Sysinternals.Suite")]
        [InlineData("vcredist", "abbodi1406.vcredist")]
        public void ExternalDependencyRouter_TryGetSpec_ResolvesKnownTools(string key, string expectedWingetId)
        {
            Assert.True(ExternalDependencyRouter.TryGetSpec(key, out var spec));
            Assert.Equal(expectedWingetId, spec.WingetId);
            Assert.True(SystemEngine.IsSafeWingetId(spec.WingetId));
        }

        [Theory]
        [InlineData("ms-windows-store://pdp/?productid=9NBLGGH4NNS1", true)]
        [InlineData("https://aka.ms/getwinget", true)]
        [InlineData("https://learn.microsoft.com/sysinternals/", true)]
        [InlineData("https://evil.example/payload", false)]
        [InlineData("file:///C:/Windows/System32/cmd.exe", false)]
        public void ExternalDependencyRouter_IsAllowedFallbackUri_EnforcesAllowlist(string uri, bool expected)
        {
            Assert.Equal(expected, ExternalDependencyRouter.IsAllowedFallbackUri(uri));
        }

        // ====================================================================
        // v9.9.15 PRODUCT KEY PREFLIGHT TESTS
        // ====================================================================
        [Fact]
        public void ProductKeyPreflight_InspectKey_FlagsGvlkAndEditionMismatch()
        {
            var w = ProductKeyPreflight.InspectKey("W269N-WFGWX-YVC9B-4J6C9-T83GX", "Enterprise");
            Assert.True(w.IsGvlk);
            Assert.True(w.EditionMismatch);
            Assert.True(w.HasWarning);
            Assert.Equal("Professional", w.KeyEditionHint);
            Assert.Equal("Enterprise", w.InstalledEdition);
        }

        [Fact]
        public void ProductKeyPreflight_InspectKey_AllowsMatchingRetailKeyWithoutWarning()
        {
            var w = ProductKeyPreflight.InspectKey("AAAAA-BBBBB-CCCCC-DDDDD-EEEEE", "Professional");
            Assert.False(w.IsGvlk);
            Assert.False(w.EditionMismatch);
            Assert.False(w.HasWarning);
        }

        [Theory]
        [InlineData("Professional", "Professional")]
        [InlineData("ProfessionalN", "Professional N")]
        [InlineData("Enterprise", "Enterprise")]
        [InlineData("EnterpriseN", "Enterprise N")]
        [InlineData("Core", "Home")]
        [InlineData("CoreSingleLanguage", "Home Single Language")]
        [InlineData("Windows 11 Pro", "Professional")]
        [InlineData("Windows 10 Enterprise", "Enterprise")]
        public void ProductKeyPreflight_NormalizeEditionName_AvoidsFalseNMatches(string raw, string expected)
        {
            Assert.Equal(expected, ProductKeyPreflight.NormalizeEditionName(raw));
        }

        [Fact]
        public void PagefileAdvisor_ComputeRecommendation_RespectsLowDiskAndHighPressure()
        {
            var lowDisk = PagefileAdvisor.ComputeRecommendation(8192, 85, 10.0);
            Assert.False(lowDisk.ShouldRecommendExpansion);
            Assert.Equal("low_disk", lowDisk.ReasonKey);
            Assert.True(lowDisk.RecommendedMaxMB <= 4096);

            var healthy = PagefileAdvisor.ComputeRecommendation(16384, 40, 120.0);
            Assert.False(healthy.ShouldRecommendExpansion);
            Assert.Equal("healthy", healthy.ReasonKey);
        }

        // ====================================================================
        // PHASE 2 REGRESSION TESTS: REPORTS, CSV, PAGEFILE & PREFLIGHT
        // ====================================================================
        [Fact]
        public void SystemEngine_ExportFullHtmlReport_EscapesHtmlAndSupportsRtl()
        {
            var snap = new HardwareSnapshot
            {
                CpuName = "Intel Core i7 <script>alert(1)</script>",
                CpuLoad = 42.5,
                RamPercent = 65.0,
                RamUsedGB = 10.4,
                RamTotalGB = 16.0
            };
            var id = new PcIdentitySummary
            {
                ComputerName = "PC-<TEST>&01",
                DomainOrWorkgroup = "CORP",
                IsDomainJoined = true,
                PrimaryIp = "10.0.0.5",
                EthernetMac = "AA-BB-CC-DD-EE-FF",
                DiskSummary = "C: 256 GB"
            };
            var findings = new List<HealthFinding>
            {
                new HealthFinding { Level = "Warning", Title = "<b>Unsafe</b>", Detail = "Check & verify" }
            };
            var disks = new List<DiskSmartRow>
            {
                new DiskSmartRow { DiskNumber = 0, Model = "NVMe SSD", MediaType = "SSD", SizeText = "512 GB", HealthStatus = "Good", HealthRemainText = "98%" }
            };

            string path = SystemEngine.ExportFullHtmlReport(snap, id, findings, disks, arabic: true);
            try
            {
                Assert.True(File.Exists(path));
                string html = File.ReadAllText(path);
                Assert.Contains("dir='rtl'", html, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("<script>alert(1)</script>", html);
                Assert.DoesNotContain("<b>Unsafe</b>", html);
                Assert.Contains("&lt;b&gt;Unsafe&lt;/b&gt;", html);
                Assert.Contains("Check &amp; verify", html);
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
        }

        [Fact]
        public void SystemEngine_ExportClientSessionReport_EscapesHtmlAndWritesActions()
        {
            var id = new PcIdentitySummary
            {
                ComputerName = "CLIENT-01",
                DomainOrWorkgroup = "WORKGROUP",
                PrimaryIp = "192.168.1.10",
                EthernetMac = "11-22-33-44-55-66"
            };
            var actions = new List<string> { "Cleaned <temp> & flushed DNS" };

            string path = SystemEngine.ExportClientSessionReport(id, actions, arabic: false);
            try
            {
                Assert.True(File.Exists(path));
                string html = File.ReadAllText(path);
                Assert.Contains("192.168.1.10", html);
                Assert.DoesNotContain("<temp>", html);
                Assert.Contains("&lt;temp&gt;", html);
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
        }

        [Theory]
        [InlineData("normal", "normal")]
        [InlineData("a,b", "\"a,b\"")]
        [InlineData("=cmd|' /C calc'!A0", "'=cmd|' /C calc'!A0")]
        public void SystemEngine_CsvEscape_NeutralizesCommasAndFormulas(string input, string expectedSubstr)
        {
            string escaped = SystemEngine.CsvEscape(input);
            Assert.Contains(expectedSubstr.Trim('"'), escaped);
            if (input.StartsWith("="))
                Assert.False(escaped.Trim('"').StartsWith("="));
        }

        [Fact]
        public void PagefileAdvisor_ComputeRecommendation_RecommendsExpansionUnderHighPressure()
        {
            var rec = PagefileAdvisor.ComputeRecommendation(8192, 88, 80.0);
            Assert.True(rec.ShouldRecommendExpansion);
            Assert.Equal("high_ram_pressure", rec.ReasonKey);
            Assert.True(rec.RecommendedMaxMB >= rec.RecommendedInitialMB);
        }

        [Fact]
        public void ProductKeyPreflight_InspectKey_NoFalseMismatchOnMatchingProGvlk()
        {
            var w = ProductKeyPreflight.InspectKey("W269N-WFGWX-YVC9B-4J6C9-T83GX", "Professional");
            Assert.True(w.IsGvlk);
            Assert.False(w.EditionMismatch);
        }
    }
}

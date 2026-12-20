using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MouAlaCare.Services
{
    public enum WingetAvailabilityStatus
    {
        Ready = 0,
        MissingCanInstall = 1,
        UnsupportedOs = 2
    }

    public sealed class WingetAvailabilityInfo
    {
        public WingetAvailabilityStatus Status { get; set; }
        public string WingetPath { get; set; } = "";
        public int OsBuild { get; set; }
        public bool HasOfflineBundle { get; set; }
        public string Message { get; set; } = "";
    }

    public sealed class WingetBootstrapResult
    {
        public bool Success { get; set; }
        public bool AlreadyInstalled { get; set; }
        public bool UnsupportedOs { get; set; }
        public bool RepairedOffline { get; set; }
        public string WingetPath { get; set; } = "";
        public string Message { get; set; } = "";
    }

    /// <summary>
    /// Automatically detects, repairs, or installs official Microsoft Winget (Microsoft.DesktopAppInstaller)
    /// on Windows 10 (1809+, Build 17763+) and Windows 11 PCs where winget.exe is missing or unregistered.
    /// Security controls:
    ///  - Never falls back to PATH.
    ///  - Stages all packages strictly inside admin-only %ProgramData%\MouAlaCare\Protected\WingetSetup_*.
    ///  - Enforces HTTPS + per-hop redirect host allowlist + 250 MB download cap.
    ///  - Protects dependency ZIP extraction against Zip-Slip & non-x64/non-appx files.
    ///  - Verifies WinVerifyTrust + Microsoft Authenticode signer before every Add-AppxPackage call.
    /// </summary>
    public static class WingetBootstrapService
    {
        public const int MinSupportedWindowsBuild = 17763; // Windows 10 1809+
        public const long MaxDownloadBytes = 250L * 1024 * 1024; // 250 MB cap
        public const long MaxZipEntryBytes = 100L * 1024 * 1024; // 100 MB per dependency
        public const int MaxZipEntries = 20;

        public const string OfficialWingetBundleUrl = "https://aka.ms/getwinget";
        public const string OfficialWingetDepsZipUrl = "https://github.com/microsoft/winget-cli/releases/latest/download/DesktopAppInstaller_Dependencies.zip";
        public const string OfficialVcLibsUrl = "https://aka.ms/Microsoft.VCLibs.x64.14.00.Desktop.appx";
        public const string MicrosoftStoreAppInstallerUri = "ms-windows-store://pdp/?productid=9NBLGGH4NNS1";
        public const string OfficialStoreWebUrl = "https://apps.microsoft.com/detail/9NBLGGH4NNS1";

        private static readonly HashSet<string> AllowedDownloadHosts =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "aka.ms",
                "github.com",
                "objects.githubusercontent.com",
                "release-assets.githubusercontent.com",
                "download.microsoft.com",
                "download.visualstudio.microsoft.com",
                "cdn.winget.microsoft.com",
                "go.microsoft.com"
            };

        private static readonly HashSet<string> AllowedRedirectTargets =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                MicrosoftStoreAppInstallerUri,
                OfficialWingetBundleUrl,
                OfficialStoreWebUrl
            };

        public static bool IsAllowedRedirectTarget(string uri)
            => !string.IsNullOrWhiteSpace(uri) && AllowedRedirectTargets.Contains(uri.Trim());

        private static bool OpenAllowedRedirectNonElevated(string targetUri)
        {
            if (!IsAllowedRedirectTarget(targetUri)) return false;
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
                psi.ArgumentList.Add(targetUri);
                Process.Start(psi);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Opens the official Microsoft Store App Installer (Winget) page non-elevated.</summary>
        public static bool OpenMicrosoftStoreAppInstaller()
            => OpenAllowedRedirectNonElevated(MicrosoftStoreAppInstallerUri);

        /// <summary>Opens Microsoft's official direct Winget download (https://aka.ms/getwinget) in the default browser non-elevated.</summary>
        public static bool OpenOfficialWingetDownloadInBrowser()
            => OpenAllowedRedirectNonElevated(OfficialWingetBundleUrl);

        public static bool IsWindowsBuildSupported(int osBuild)
            => osBuild >= MinSupportedWindowsBuild;

        public static bool IsAllowedDownloadUri(Uri uri)
        {
            if (uri == null || !uri.IsAbsoluteUri) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            if (!uri.IsDefaultPort) return false;
            if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
            if (string.IsNullOrWhiteSpace(uri.Host) || !AllowedDownloadHosts.Contains(uri.Host)) return false;

            // Restrict github.com downloads strictly to the official microsoft/winget-cli repository.
            if (string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            {
                if (!uri.AbsolutePath.StartsWith("/microsoft/winget-cli/", StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        public static bool IsSafeDependencyZipEntry(string entryFullName)
        {
            if (string.IsNullOrWhiteSpace(entryFullName)) return false;
            string normalized = entryFullName.Replace('\\', '/').Trim();
            if (normalized.StartsWith("/") || normalized.Contains("..") || normalized.Contains(":"))
                return false;

            string fileName = Path.GetFileName(normalized);
            if (string.IsNullOrWhiteSpace(fileName)) return false;

            string ext = Path.GetExtension(fileName);
            if (!string.Equals(ext, ".appx", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(ext, ".msix", StringComparison.OrdinalIgnoreCase))
                return false;

            string lower = normalized.ToLowerInvariant();
            if (lower.StartsWith("arm/") || lower.StartsWith("arm64/") || lower.StartsWith("x86/"))
                return false;
            if (lower.Contains("/arm/") || lower.Contains("/arm64/") || lower.Contains("/x86/"))
                return false;
            if (lower.Contains("_arm_") || lower.Contains("_arm64_") || lower.Contains("_x86_"))
                return false;

            return lower.StartsWith("x64/") || lower.Contains("/x64/") || lower.Contains("x64");
        }

        public static (string BundlePath, List<string> DependencyPaths) FindOfflineBundleFiles(string appBaseDir)
        {
            var deps = new List<string>();
            if (string.IsNullOrWhiteSpace(appBaseDir))
                return (null, deps);

            string[] candidateFolders =
            {
                Path.Combine(appBaseDir, "WingetOffline"),
                Path.Combine(appBaseDir, "PortableData", "WingetOffline")
            };

            foreach (var folder in candidateFolders)
            {
                try
                {
                    if (!Directory.Exists(folder) || SystemEngine.HasReparsePointInExistingPath(folder))
                        continue;

                    var opts = new EnumerationOptions
                    {
                        IgnoreInaccessible = true,
                        RecurseSubdirectories = false,
                        AttributesToSkip = FileAttributes.ReparsePoint
                    };

                    string bundle = Directory.EnumerateFiles(folder, "*.msixbundle", opts)
                        .FirstOrDefault(f => Path.GetFileName(f).IndexOf("DesktopAppInstaller", StringComparison.OrdinalIgnoreCase) >= 0
                                          && !SystemEngine.IsReparsePoint(f));
                    if (string.IsNullOrEmpty(bundle))
                        continue;

                    foreach (var f in Directory.EnumerateFiles(folder, "*.*", opts))
                    {
                        if (SystemEngine.IsReparsePoint(f)) continue;
                        string ext = Path.GetExtension(f);
                        if (string.Equals(ext, ".appx", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(ext, ".msix", StringComparison.OrdinalIgnoreCase))
                        {
                            deps.Add(f);
                        }
                    }

                    return (bundle, deps);
                }
                catch { }
            }
            return (null, deps);
        }

        public static WingetAvailabilityInfo CheckStatus(bool arabic)
        {
            int build = Environment.OSVersion.Version.Build;
            string wg = SystemEngine.ResolveSystemExe("winget.exe");
            if (!string.IsNullOrEmpty(wg))
            {
                return new WingetAvailabilityInfo
                {
                    Status = WingetAvailabilityStatus.Ready,
                    WingetPath = wg,
                    OsBuild = build,
                    Message = arabic ? "Winget مثبّت وجاهز للعمل." : "Winget is installed and ready."
                };
            }

            if (!IsWindowsBuildSupported(build))
            {
                return new WingetAvailabilityInfo
                {
                    Status = WingetAvailabilityStatus.UnsupportedOs,
                    OsBuild = build,
                    Message = arabic
                        ? $"إصدار ويندوز الحالي (Build {build}) لا يدعم Winget (يتطلب Windows 10 1809 Build {MinSupportedWindowsBuild} أو أحدث)."
                        : $"This Windows build ({build}) does not support Winget (requires Windows 10 1809 Build {MinSupportedWindowsBuild} or newer)."
                };
            }

            var offline = FindOfflineBundleFiles(AppContext.BaseDirectory);
            bool hasOffline = !string.IsNullOrEmpty(offline.BundlePath);
            return new WingetAvailabilityInfo
            {
                Status = WingetAvailabilityStatus.MissingCanInstall,
                OsBuild = build,
                HasOfflineBundle = hasOffline,
                Message = arabic
                    ? (hasOffline
                        ? "Winget غير مفعّل حالياً — تم العثور على حزمة WingetOffline المحلية للتثبيت التلقائي بدون إنترنت."
                        : "Winget (App Installer) غير مثبّت أو غير مسجّل على هذا الجهاز — يمكن تثبيته وإصلاحه تلقائياً بحزمة Microsoft الرسمية الموقّعة.")
                    : (hasOffline
                        ? "Winget is not active yet — local WingetOffline bundle found for automatic offline installation."
                        : "Winget (App Installer) is missing or unregistered on this PC — click to auto-repair or install Microsoft's official signed package.")
            };
        }

        /// <summary>
        /// Fast offline registration (~2s) for new laptops where Microsoft.DesktopAppInstaller
        /// is already provisioned in WindowsApps but not yet registered for the active user profile.
        /// </summary>
        public static string TryFastRegisterOffline()
        {
            string existing = SystemEngine.ResolveSystemExe("winget.exe");
            if (!string.IsNullOrEmpty(existing)) return existing;

            string ps =
                "$ErrorActionPreference = 'SilentlyContinue'" + Environment.NewLine +
                "try { Add-AppxPackage -RegisterByFamilyName -MainPackage 'Microsoft.DesktopAppInstaller_8wekyb3d8bbwe' -ErrorAction SilentlyContinue | Out-Null } catch {}" + Environment.NewLine +
                "try {" + Environment.NewLine +
                "  $pkgs = Get-AppxPackage -AllUsers -Name 'Microsoft.DesktopAppInstaller' -ErrorAction SilentlyContinue | Sort-Object Version -Descending" + Environment.NewLine +
                "  foreach ($p in $pkgs) {" + Environment.NewLine +
                "    $manifest = Join-Path $p.InstallLocation 'AppxManifest.xml'" + Environment.NewLine +
                "    if (Test-Path -LiteralPath $manifest) {" + Environment.NewLine +
                "      Add-AppxPackage -DisableDevelopmentMode -Register $manifest -ErrorAction SilentlyContinue | Out-Null" + Environment.NewLine +
                "      break" + Environment.NewLine +
                "    }" + Environment.NewLine +
                "  }" + Environment.NewLine +
                "} catch {}";

            SystemEngine.RunHiddenPowerShellScript(ps, 20000);
            Thread.Sleep(600);
            return SystemEngine.ResolveSystemExe("winget.exe");
        }

        public static async Task<WingetBootstrapResult> EnsureOrInstallWingetAsync(
            bool arabic,
            Action<string> onProgress = null,
            CancellationToken ct = default)
        {
            int build = Environment.OSVersion.Version.Build;
            if (!IsWindowsBuildSupported(build))
            {
                return new WingetBootstrapResult
                {
                    Success = false,
                    UnsupportedOs = true,
                    Message = arabic
                        ? $"هذا الجهاز يعمل بإصدار ويندوز أقدم من الحد المدعوم (Build {build}). يتطلب Winget نظام Windows 10 1809 (Build {MinSupportedWindowsBuild}) أو Windows 11."
                        : $"This device is running Windows Build {build}. Microsoft Winget requires Windows 10 1809 (Build {MinSupportedWindowsBuild}) or Windows 11."
                };
            }

            string existing = SystemEngine.ResolveSystemExe("winget.exe");
            if (!string.IsNullOrEmpty(existing))
            {
                return new WingetBootstrapResult
                {
                    Success = true,
                    AlreadyInstalled = true,
                    WingetPath = existing,
                    Message = arabic ? "Winget مثبّت وجاهز بالفعل." : "Winget is already installed and ready."
                };
            }

            // Tier 1: Fast offline registration (new laptops / fresh user profiles)
            onProgress?.Invoke(arabic
                ? "جارٍ محاولة تسجيل App Installer المدمج في ويندوز..."
                : "Registering built-in Windows App Installer...");
            string registered = await Task.Run(TryFastRegisterOffline, ct).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(registered))
            {
                return new WingetBootstrapResult
                {
                    Success = true,
                    RepairedOffline = true,
                    WingetPath = registered,
                    Message = arabic
                        ? "تم تفعيل وتسجيل Winget المدمج في ويندوز تلقائياً بنجاح!"
                        : "Built-in Windows Winget was registered and enabled automatically!"
                };
            }

            string stageDir = Path.Combine(SystemEngine.GetProtectedDirectory(), $"WingetSetup_{Guid.NewGuid():N}");
            Directory.CreateDirectory(stageDir);

            try
            {
                // Tier 2: Local Offline USB Bundle (.\WingetOffline or .\PortableData\WingetOffline)
                var offline = FindOfflineBundleFiles(AppContext.BaseDirectory);
                if (!string.IsNullOrEmpty(offline.BundlePath))
                {
                    onProgress?.Invoke(arabic
                        ? "جارٍ التحقق من توقيع Microsoft وتثبيت حزمة WingetOffline المحلية..."
                        : "Verifying Microsoft signature and installing local WingetOffline bundle...");

                    var stagedDeps = new List<string>();
                    foreach (var dep in offline.DependencyPaths)
                    {
                        string dstDep = Path.Combine(stageDir, Path.GetFileName(dep));
                        File.Copy(dep, dstDep, true);
                        stagedDeps.Add(dstDep);
                    }

                    string stagedBundle = Path.Combine(stageDir, Path.GetFileName(offline.BundlePath));
                    File.Copy(offline.BundlePath, stagedBundle, true);

                    var offlineRes = await Task.Run(() => InstallVerifiedAppxPackages(stagedBundle, stagedDeps, arabic), ct).ConfigureAwait(false);
                    if (offlineRes.Success)
                    {
                        string wgNow = await Task.Run(TryFastRegisterOffline, ct).ConfigureAwait(false);
                        if (!string.IsNullOrEmpty(wgNow))
                        {
                            return new WingetBootstrapResult
                            {
                                Success = true,
                                RepairedOffline = true,
                                WingetPath = wgNow,
                                Message = arabic
                                    ? "تم تثبيت Winget بنجاح من الحزمة المحلية الموقّعة من Microsoft!"
                                    : "Installed Winget successfully from the local Microsoft-signed bundle!"
                            };
                        }
                    }
                }

                // Tier 3: Official Microsoft Signed Download (works on Windows 10/11 & LTSC without Store)
                onProgress?.Invoke(arabic
                    ? "جارٍ تنزيل حزمة Microsoft App Installer (Winget) الرسمية الموقّعة..."
                    : "Downloading official Microsoft-signed App Installer (Winget) bundle...");

                string bundleFile = Path.Combine(stageDir, "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle");
                await DownloadFromAllowedMicrosoftUrlAsync(OfficialWingetBundleUrl, bundleFile, ct).ConfigureAwait(false);

                onProgress?.Invoke(arabic
                    ? "جارٍ التحقق من التوقيع الرقمي وتثبيت Winget..."
                    : "Verifying Microsoft digital signature and installing Winget...");

                var firstInstall = await Task.Run(() => InstallVerifiedAppxPackages(bundleFile, null, arabic), ct).ConfigureAwait(false);

                if (!firstInstall.Success)
                {
                    // Missing framework dependencies (common on fresh Win10 / LTSC: VCLibs & Microsoft.UI.Xaml 2.8)
                    onProgress?.Invoke(arabic
                        ? "جارٍ تنزيل وتثبيت مكتبات Microsoft المطلوبة (VCLibs / UI.Xaml)..."
                        : "Downloading and installing required Microsoft dependencies (VCLibs / UI.Xaml)...");

                    var depFiles = new List<string>();
                    try
                    {
                        string depsZip = Path.Combine(stageDir, "DesktopAppInstaller_Dependencies.zip");
                        await DownloadFromAllowedMicrosoftUrlAsync(OfficialWingetDepsZipUrl, depsZip, ct).ConfigureAwait(false);
                        string depsDir = Path.Combine(stageDir, "deps");
                        Directory.CreateDirectory(depsDir);
                        depFiles.AddRange(ExtractSafeX64Dependencies(depsZip, depsDir));
                    }
                    catch { }

                    // Ensure Microsoft.VCLibs.x64.14.00.Desktop.appx is also available as backup
                    if (!depFiles.Any(f => Path.GetFileName(f).IndexOf("VCLibs", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        try
                        {
                            string vcLibsFile = Path.Combine(stageDir, "Microsoft.VCLibs.x64.14.00.Desktop.appx");
                            await DownloadFromAllowedMicrosoftUrlAsync(OfficialVcLibsUrl, vcLibsFile, ct).ConfigureAwait(false);
                            depFiles.Add(vcLibsFile);
                        }
                        catch { }
                    }

                    onProgress?.Invoke(arabic
                        ? "جارٍ إعادة تثبيت حزمة Winget مع المكتبات الموقّعة..."
                        : "Re-installing Winget with verified Microsoft dependencies...");

                    var secondInstall = await Task.Run(() => InstallVerifiedAppxPackages(bundleFile, depFiles, arabic), ct).ConfigureAwait(false);
                    if (!secondInstall.Success)
                    {
                        return new WingetBootstrapResult
                        {
                            Success = false,
                            Message = secondInstall.Message
                        };
                    }
                }

                onProgress?.Invoke(arabic
                    ? "جارٍ التحقق النهائي من مسار winget.exe..."
                    : "Verifying winget.exe registration...");

                string finalWg = await Task.Run(TryFastRegisterOffline, ct).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(finalWg))
                {
                    return new WingetBootstrapResult
                    {
                        Success = true,
                        WingetPath = finalWg,
                        Message = arabic
                            ? "تم تنزيل وتثبيت Microsoft Winget بنجاح وأصبح جاهزاً للعمل!"
                            : "Microsoft Winget was downloaded, verified, and installed successfully!"
                    };
                }

                return new WingetBootstrapResult
                {
                    Success = false,
                    Message = arabic
                        ? "اكتمل تثبيت حزمة App Installer لكن لم يظهر مسار winget.exe بعد. أعد تشغيل البرنامج أو افتح إعدادات App Execution Aliases في ويندوز."
                        : "App Installer package completed, but winget.exe is not yet exposed. Restart MouAla Care or verify App Execution Aliases in Windows Settings."
                };
            }
            catch (OperationCanceledException)
            {
                return new WingetBootstrapResult
                {
                    Success = false,
                    Message = arabic ? "تم إلغاء تثبيت Winget." : "Winget installation was cancelled."
                };
            }
            catch (Exception ex)
            {
                return new WingetBootstrapResult
                {
                    Success = false,
                    Message = (arabic
                        ? "تعذّر تنزيل أو تثبيت Winget تلقائياً (تحقّق من اتصال الإنترنت أو ضع حزمة App Installer داخل مجلد WingetOffline): "
                        : "Automatic Winget installation failed (check internet connection or place App Installer in WingetOffline folder): ") + ex.Message
                };
            }
            finally
            {
                try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
            }
        }

        private static async Task DownloadFromAllowedMicrosoftUrlAsync(string initialUrl, string destinationPath, CancellationToken ct)
        {
            var currentUri = new Uri(initialUrl, UriKind.Absolute);
            if (!IsAllowedDownloadUri(currentUri))
                throw new UnauthorizedAccessException("Blocked non-Microsoft download URL: " + initialUrl);

            using var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            using var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromMinutes(3)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MouAlaCare-WingetBootstrap/11.0.0");

            for (int hop = 0; hop < 8; hop++)
            {
                if (!IsAllowedDownloadUri(currentUri))
                    throw new UnauthorizedAccessException("Blocked redirect to untrusted host: " + currentUri.Host);

                using var req = new HttpRequestMessage(HttpMethod.Get, currentUri);
                using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

                int code = (int)resp.StatusCode;
                if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                {
                    if (resp.Headers.Location == null)
                        throw new InvalidOperationException("Redirect response missing Location header.");
                    currentUri = resp.Headers.Location.IsAbsoluteUri
                        ? resp.Headers.Location
                        : new Uri(currentUri, resp.Headers.Location);
                    continue;
                }

                resp.EnsureSuccessStatusCode();

                if (resp.Content.Headers.ContentLength.HasValue && resp.Content.Headers.ContentLength.Value > MaxDownloadBytes)
                    throw new InvalidOperationException("Downloaded package exceeds 250 MB safety cap.");

                using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                using var dst = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                byte[] buf = new byte[81920];
                long total = 0;
                int n;
                while ((n = await src.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                {
                    total += n;
                    if (total > MaxDownloadBytes)
                        throw new InvalidOperationException("Downloaded package exceeded 250 MB safety cap.");
                    await dst.WriteAsync(buf, 0, n, ct).ConfigureAwait(false);
                }

                if (total < 1024)
                    throw new InvalidOperationException("Downloaded package file was unexpectedly empty.");
                return;
            }

            throw new InvalidOperationException("Too many HTTP redirects while downloading Winget.");
        }

        private static List<string> ExtractSafeX64Dependencies(string zipPath, string destDir)
        {
            var extracted = new List<string>();
            string fullDest = Path.GetFullPath(destDir);
            if (!fullDest.EndsWith(Path.DirectorySeparatorChar.ToString()))
                fullDest += Path.DirectorySeparatorChar;

            using var archive = ZipFile.OpenRead(zipPath);
            int count = 0;
            foreach (var entry in archive.Entries)
            {
                if (count >= MaxZipEntries) break;
                if (!IsSafeDependencyZipEntry(entry.FullName)) continue;
                if (entry.Length <= 0 || entry.Length > MaxZipEntryBytes) continue;

                string safeFileName = Path.GetFileName(entry.FullName);
                string targetPath = Path.GetFullPath(Path.Combine(fullDest, safeFileName));
                if (!targetPath.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
                    continue;

                using (var inStream = entry.Open())
                using (var outStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[81920];
                    long copied = 0;
                    int read;
                    while ((read = inStream.Read(buf, 0, buf.Length)) > 0)
                    {
                        copied += read;
                        if (copied > MaxZipEntryBytes)
                            throw new InvalidOperationException("ZIP entry exceeded safety limit.");
                        outStream.Write(buf, 0, read);
                    }
                }

                extracted.Add(targetPath);
                count++;
            }
            return extracted;
        }

        private static (bool Success, string Message) InstallVerifiedAppxPackages(
            string bundlePath,
            List<string> dependencyPaths,
            bool arabic)
        {
            if (string.IsNullOrWhiteSpace(bundlePath) || !File.Exists(bundlePath) || SystemEngine.HasReparsePointInExistingPath(bundlePath))
                return (false, arabic ? "ملف حزمة Winget غير موجود أو غير آمن." : "Winget bundle file was not found or is unsafe.");

            var validDeps = new List<string>();
            if (dependencyPaths != null)
            {
                foreach (var dep in dependencyPaths)
                {
                    if (string.IsNullOrWhiteSpace(dep) || !File.Exists(dep) || SystemEngine.HasReparsePointInExistingPath(dep)) continue;
                    validDeps.Add(dep);
                }
            }

            // Layer 2: Verify Microsoft Corporation signer certificate + install via Add-AppxPackage
            string Quote(string s) => "'" + (s ?? "").Replace("'", "''") + "'";
            string depExpr = validDeps.Count > 0
                ? "@(" + string.Join(", ", validDeps.Select(Quote)) + ")"
                : "@()";

            string ps =
                "$ErrorActionPreference = 'Stop'" + Environment.NewLine +
                "function Assert-MicrosoftSigned([string]$p) {" + Environment.NewLine +
                "  $sig = Get-AuthenticodeSignature -LiteralPath $p" + Environment.NewLine +
                "  if ($sig.Status -ne 'Valid' -or -not $sig.SignerCertificate -or ($sig.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation')) {" + Environment.NewLine +
                "    throw ('Untrusted package signature on ' + [System.IO.Path]::GetFileName($p) + ': ' + $sig.Status)" + Environment.NewLine +
                "  }" + Environment.NewLine +
                "}" + Environment.NewLine +
                "$bundle = " + Quote(bundlePath) + Environment.NewLine +
                "$deps = " + depExpr + Environment.NewLine +
                "try {" + Environment.NewLine +
                "  Assert-MicrosoftSigned $bundle" + Environment.NewLine +
                "  foreach ($d in $deps) {" + Environment.NewLine +
                "    Assert-MicrosoftSigned $d" + Environment.NewLine +
                "    try { Add-AppxPackage -Path $d -ErrorAction SilentlyContinue | Out-Null } catch {}" + Environment.NewLine +
                "  }" + Environment.NewLine +
                "  if ($deps.Count -gt 0) {" + Environment.NewLine +
                "    Add-AppxPackage -Path $bundle -DependencyPath $deps -ForceApplicationShutdown -ErrorAction Stop | Out-Null" + Environment.NewLine +
                "  } else {" + Environment.NewLine +
                "    Add-AppxPackage -Path $bundle -ForceApplicationShutdown -ErrorAction Stop | Out-Null" + Environment.NewLine +
                "  }" + Environment.NewLine +
                "  Write-Output 'WINGET_INSTALL_OK'" + Environment.NewLine +
                "} catch { Write-Error $_; exit 1 }";

            var res = SystemEngine.RunHiddenPowerShellScript(ps, 180000);
            if (res.ExitCode == 0 && (res.StdOut ?? "").Contains("WINGET_INSTALL_OK"))
                return (true, "OK");

            string err = !string.IsNullOrWhiteSpace(res.StdErr) ? res.StdErr.Trim() : (res.StdOut ?? "").Trim();
            return (false, (arabic ? "فشل تثبيت حزمة App Installer: " : "App Installer installation failed: ") + err);
        }
    }
}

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
using Microsoft.Win32.SafeHandles;
using MouAlaCare.Models;

namespace MouAlaCare.Services
{
    public static partial class SystemEngine
    {
        // ====================================================================
        // SECURITY: executable resolution
        // The app is portable and runs elevated. Windows searches the APPLICATION'S
        // OWN FOLDER before System32 for bare names, so a planted netsh.exe next to
        // MouAla_Care.exe would run as administrator. Every bare name is therefore
        // resolved to an absolute path under the Windows directories, and anything
        // unknown is refused instead of being searched for.
        // ====================================================================
        public static readonly string SystemDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
        public static readonly string WindowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        private static readonly string[] AllowedSystemRoots = { SystemDir, WindowsDir };

        // ====================================================================
        // SECURITY (v9.4.1): Authenticode digital signature verification (WinVerifyTrust)
        // ====================================================================
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public string pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
        private static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, ref WINTRUST_DATA pWVTData);

        public static bool VerifyAuthenticodeSignature(string filePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath) || IsReparsePoint(filePath))
                    return false;

                var actionId = new Guid("{00AAC56B-CD44-11d0-8CC2-00C04FC295EE}"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
                var fileInfo = new WINTRUST_FILE_INFO
                {
                    cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
                    pcwszFilePath = Path.GetFullPath(filePath),
                    hFile = IntPtr.Zero,
                    pgKnownSubject = IntPtr.Zero
                };

                IntPtr pFileInfo = Marshal.AllocCoTaskMem(Marshal.SizeOf<WINTRUST_FILE_INFO>());
                try
                {
                    Marshal.StructureToPtr(fileInfo, pFileInfo, false);
                    var wtd = new WINTRUST_DATA
                    {
                        cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
                        dwUIChoice = 2,          // WTD_UI_NONE
                        fdwRevocationChecks = 0, // WTD_REVOKE_NONE (fast & offline-safe)
                        dwUnionChoice = 1,       // WTD_CHOICE_FILE
                        pFile = pFileInfo,
                        dwStateAction = 0,       // WTD_STATEACTION_IGNORE
                        dwProvFlags = 0x00000010 // WTD_REVOCATION_CHECK_NONE
                    };
                    int status = WinVerifyTrust(IntPtr.Zero, actionId, ref wtd);
                    return status == 0;
                }
                finally
                {
                    Marshal.FreeCoTaskMem(pFileInfo);
                }
            }
            catch { return false; }
        }

        public static bool HasReparsePointInExistingPath(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                string root = Path.GetPathRoot(full);
                if (string.IsNullOrWhiteSpace(root)) return true;
                string current = root;
                foreach (string part in full.Substring(root.Length).Split(
                    new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                    StringSplitOptions.RemoveEmptyEntries))
                {
                    current = Path.Combine(current, part);
                    if ((File.Exists(current) || Directory.Exists(current)) && IsReparsePoint(current))
                        return true;
                }
                return false;
            }
            catch { return true; }
        }

        public static bool IsTrustedInstalledExecutablePath(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) || !File.Exists(path)) return false;
                string full = Path.GetFullPath(path);
                string[] trustedRoots =
                {
                    SystemDir,
                    WindowsDir,
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                };
                bool underTrustedRoot = trustedRoots.Where(r => !string.IsNullOrWhiteSpace(r)).Any(root =>
                {
                    string normalizedRoot = Path.GetFullPath(root).TrimEnd('\\') + "\\";
                    return full.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
                });
                return underTrustedRoot && !HasReparsePointInExistingPath(full);
            }
            catch { return false; }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(
            string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
            uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(
            SafeFileHandle device, uint controlCode, IntPtr inBuffer, uint inBufferSize,
            [Out] byte[] outBuffer, uint outBufferSize, out uint bytesReturned, IntPtr overlapped);

        // App Execution Aliases are special Windows reparse points (IO_REPARSE_TAG_APPEXECLINK).
        // Do not trust a normal user-created winget.exe in LocalAppData; verify both the tag and
        // the App Installer package family embedded in the alias metadata before elevated launch.
        private static bool IsOfficialWingetAppExecutionAlias(string aliasPath)
        {
            try
            {
                string expectedDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Microsoft\WindowsApps");
                string expectedPath = Path.Combine(expectedDirectory, "winget.exe");
                if (!string.Equals(Path.GetFullPath(aliasPath), Path.GetFullPath(expectedPath), StringComparison.OrdinalIgnoreCase))
                    return false;
                if (!IsReparsePoint(aliasPath)) return false;

                const uint FILE_READ_ATTRIBUTES = 0x00000080;
                const uint FILE_SHARE_ALL = 0x00000007;
                const uint OPEN_EXISTING = 3;
                const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
                const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
                const uint FSCTL_GET_REPARSE_POINT = 0x000900A8;
                const uint IO_REPARSE_TAG_APPEXECLINK = 0x8000001B;

                using (SafeFileHandle handle = CreateFileW(aliasPath, FILE_READ_ATTRIBUTES, FILE_SHARE_ALL,
                    IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero))
                {
                    if (handle == null || handle.IsInvalid) return false;
                    byte[] buffer = new byte[16 * 1024];
                    if (!DeviceIoControl(handle, FSCTL_GET_REPARSE_POINT, IntPtr.Zero, 0,
                        buffer, (uint)buffer.Length, out uint bytesReturned, IntPtr.Zero) || bytesReturned < 12)
                        return false;

                    uint tag = BitConverter.ToUInt32(buffer, 0);
                    if (tag != IO_REPARSE_TAG_APPEXECLINK) return false;
                    string metadata = Encoding.Unicode.GetString(buffer, 8, checked((int)bytesReturned - 8));
                    return metadata.IndexOf("Microsoft.DesktopAppInstaller_8wekyb3d8bbwe", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        private static string FindPackagedWingetExe()
        {
            var candidates = new List<string>();
            try
            {
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if (!string.IsNullOrWhiteSpace(pf))
                {
                    string winApps = Path.Combine(pf, "WindowsApps");
                    if (Directory.Exists(winApps))
                    {
                        try
                        {
                            foreach (var dir in Directory.GetDirectories(winApps, "Microsoft.DesktopAppInstaller_*_8wekyb3d8bbwe")
                                .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase))
                            {
                                candidates.Add(Path.Combine(dir, "winget.exe"));
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            // Fallback when C:\Program Files\WindowsApps denies directory listing on fresh laptops:
            // read the official AppModel package root folder directly from Windows Registry.
            void CollectFromRegistry(RegistryKey hive, string subKeyPath)
            {
                try
                {
                    using var root = hive.OpenSubKey(subKeyPath);
                    if (root == null) return;
                    foreach (string name in root.GetSubKeyNames()
                        .Where(n => n.StartsWith("Microsoft.DesktopAppInstaller_", StringComparison.OrdinalIgnoreCase)
                                 && n.EndsWith("_8wekyb3d8bbwe", StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(n => n, StringComparer.OrdinalIgnoreCase))
                    {
                        try
                        {
                            using var pkgKey = root.OpenSubKey(name);
                            string folder = pkgKey?.GetValue("PackageRootFolder") as string;
                            if (string.IsNullOrWhiteSpace(folder))
                            {
                                string manifestPath = pkgKey?.GetValue("Path") as string;
                                if (!string.IsNullOrWhiteSpace(manifestPath))
                                    folder = Path.GetDirectoryName(manifestPath);
                            }
                            if (!string.IsNullOrWhiteSpace(folder))
                                candidates.Add(Path.Combine(folder, "winget.exe"));
                        }
                        catch { }
                    }
                }
                catch { }
            }

            CollectFromRegistry(Registry.CurrentUser, @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
            CollectFromRegistry(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications");

            foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (IsTrustedInstalledExecutablePath(candidate) && VerifyAuthenticodeSignature(candidate))
                        return candidate;
                }
                catch { }
            }
            return null;
        }

        // Strict resolver for elevated process execution (RunHidden / RunHiddenArgs / RunConsoleTool):
        // allows ONLY Windows system executables, path-checked Program Files binaries, or the verified winget AppExecLink alias.
        public static string ResolveSystemExe(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = name.Trim();

            if (Path.IsPathRooted(name))
            {
                return (IsTrustedInstalledExecutablePath(name) && !IsReparsePoint(name))
                    ? Path.GetFullPath(name)
                    : null;
            }

            if (name.IndexOf('\\') >= 0 || name.IndexOf('/') >= 0 || name.IndexOf(':') >= 0)
                return null;

            if (string.Equals(name, "powershell.exe", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(SystemDir, @"WindowsPowerShell\v1.0\powershell.exe");

            if (string.Equals(name, "winget.exe", StringComparison.OrdinalIgnoreCase))
            {
                string alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                            @"Microsoft\WindowsApps\winget.exe");
                if (IsOfficialWingetAppExecutionAlias(alias)) return alias;

                // Verified fallback: official packaged Microsoft.DesktopAppInstaller under Program Files\WindowsApps
                string packaged = FindPackagedWingetExe();
                if (!string.IsNullOrEmpty(packaged)) return packaged;

                return null;
            }

            foreach (var root in AllowedSystemRoots)
            {
                string candidate = Path.Combine(root, name);
                if (IsTrustedInstalledExecutablePath(candidate)) return candidate;
            }
            return null;
        }

        private static readonly string[] AllowedShellUriPrefixes =
        {
            "ms-settings:",
            "windowsdefender:",
            "shell:::"
        };

        public static string ResolveExe(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = name.Trim();

            string sysExe = ResolveSystemExe(name);
            if (sysExe != null) return sysExe;

            // Shell URIs & safe HTTPS links for RunTool only
            foreach (var prefix in AllowedShellUriPrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return name;
            }

            // Explicit full path to a non-executable document or folder (e.g. HTML/CSV report)
            if (Path.IsPathRooted(name))
            {
                if (Directory.Exists(name) && !HasReparsePointInExistingPath(name)) return Path.GetFullPath(name);
                if (File.Exists(name) && !HasReparsePointInExistingPath(name))
                {
                    string ext = Path.GetExtension(name).ToLowerInvariant();
                    if (ext == ".html" || ext == ".htm" || ext == ".csv" || ext == ".txt")
                        return Path.GetFullPath(name);
                }
            }

            return null; // unknown -> refuse (never fall back to PATH / app folder / untrusted EXE)
        }

        // Titles and labels are shown in consoles; strip shell metacharacters before display
        public static string SanitizeDisplay(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder();
            foreach (char ch in s)
            {
                if (char.IsControl(ch)) continue;
                if ("'\"`$;&|<>^%()".IndexOf(ch) >= 0) continue;
                sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        // winget package IDs, e.g. "Microsoft.WindowsTerminal", "7zip.7zip", "9NKSQGP7F2NH"
        private static readonly System.Text.RegularExpressions.Regex WingetIdRegex =
            new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9][A-Za-z0-9._+\-]{0,127}$",
                System.Text.RegularExpressions.RegexOptions.Compiled);

        public static bool IsSafeWingetId(string id)
        {
            return !string.IsNullOrEmpty(id) && WingetIdRegex.IsMatch(id);
        }

        // Deadlock-free hidden process runner with discrete ArgumentList (no shell/command-line splitting)
        public static (int ExitCode, string StdOut, string StdErr) RunHiddenArgs(string fileName, IEnumerable<string> arguments, int timeoutMs = 15000, Encoding outputEncoding = null)
        {
            string exe = ResolveSystemExe(fileName);
            if (exe == null) return (-1, "", "Executable not found or not allowed: " + fileName);

            var psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = SystemDir
            };
            if (arguments != null)
                foreach (string arg in arguments) psi.ArgumentList.Add(arg ?? string.Empty);
            if (outputEncoding != null)
            {
                psi.StandardOutputEncoding = outputEncoding;
                psi.StandardErrorEncoding = outputEncoding;
            }

            using (var p = Process.Start(psi))
            {
                Task<string> outTask = ReadCappedAsync(p.StandardOutput);
                Task<string> errTask = ReadCappedAsync(p.StandardError);

                bool timedOut = !p.WaitForExit(timeoutMs);
                if (timedOut)
                {
                    try { p.Kill(true); } catch { }
                    try { p.WaitForExit(3000); } catch { }
                }

                try { Task.WaitAll(new Task[] { outTask, errTask }, 3000); } catch { }

                string stdout = outTask.IsCompletedSuccessfully ? outTask.Result : "";
                string stderr = errTask.IsCompletedSuccessfully ? errTask.Result : "";
                if (timedOut)
                {
                    string timeoutMessage = $"Process timed out after {timeoutMs} ms and was terminated.";
                    stderr = string.IsNullOrWhiteSpace(stderr) ? timeoutMessage : stderr + Environment.NewLine + timeoutMessage;
                    return (-2, stdout, stderr);
                }
                int code = p.HasExited ? p.ExitCode : -1;
                return (code, stdout, stderr);
            }
        }

        // Drain a redirected stream fully (to avoid pipe deadlock) while retaining only a bounded prefix.
        private static async Task<string> ReadCappedAsync(System.IO.StreamReader reader, int maxChars = 4_000_000)
        {
            var sb = new StringBuilder();
            char[] buffer = new char[8192];
            bool truncated = false;
            int read;
            while ((read = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
            {
                int remaining = maxChars - sb.Length;
                if (remaining > 0)
                    sb.Append(buffer, 0, Math.Min(read, remaining));
                if (read > remaining)
                    truncated = true;
            }
            if (truncated)
                sb.AppendLine().AppendLine("[Output truncated by MouAla Care]");
            return sb.ToString();
        }

        // Defender & EDR-safe hidden PowerShell runner using a temporary UTF-8 .ps1 file (zero -EncodedCommand)
        public static (int ExitCode, string StdOut, string StdErr) RunHiddenPowerShellScript(string script, int timeoutMs = 20000)
        {
            string tmpFile = Path.Combine(GetScriptsDirectory(), $"mouala_tmp_{Guid.NewGuid():N}.ps1");
            try
            {
                string full = "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8" + Environment.NewLine + script;
                File.WriteAllText(tmpFile, full, new UTF8Encoding(true));
                // RemoteSigned + ArgumentList inside admin-only protected directory
                return RunHiddenArgs("powershell.exe", new[] { "-NoProfile", "-ExecutionPolicy", "RemoteSigned", "-File", tmpFile }, timeoutMs, Encoding.UTF8);
            }
            finally
            {
                try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch { }
            }
        }

        public static void RunPowerShell(string script, string title)
        {
            // The script body is authored by MouAla Care; never pass user text as a script body
            // without validating it at the feature boundary. ArgumentList prevents path quoting bugs.
            string safeTitle = (title ?? "Task").Replace("'", "''");
            safeTitle = new string(safeTitle.Where(ch => !char.IsControl(ch)).ToArray());
            string tmpFile = null;
            string fullScript =
                $"Write-Host '=== MouAla Care - {safeTitle} ===' -ForegroundColor Cyan{Environment.NewLine}" +
                $"try {{{Environment.NewLine}{script ?? string.Empty}{Environment.NewLine}}} finally {{ Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue }}{Environment.NewLine}";

            try
            {
                tmpFile = Path.Combine(GetScriptsDirectory(), $"mouala_ps_{Guid.NewGuid():N}.ps1");
                File.WriteAllText(tmpFile, fullScript, new UTF8Encoding(true));
                string psExe = ResolveExe("powershell.exe");
                if (psExe == null) return;

                var psi = new ProcessStartInfo
                {
                    FileName = psExe,
                    UseShellExecute = false,
                    CreateNoWindow = false,
                    WorkingDirectory = SystemDir
                };
                psi.ArgumentList.Add("-NoProfile");
                psi.ArgumentList.Add("-NoExit");
                psi.ArgumentList.Add("-ExecutionPolicy");
                psi.ArgumentList.Add("RemoteSigned");
                psi.ArgumentList.Add("-File");
                psi.ArgumentList.Add(tmpFile);
                Process.Start(psi);
                tmpFile = null; // PowerShell's finally block owns cleanup after a successful launch.
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    "Could not start PowerShell: " + ex.Message,
                    "MouAla Care", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
            finally
            {
                // Prevent orphaned scripts when PowerShell is missing or process creation fails.
                if (!string.IsNullOrEmpty(tmpFile))
                {
                    try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch { }
                }
            }
        }

        private static string QuotePsSingle(string value)
            => "'" + (value ?? string.Empty).Replace("'", "''") + "'";

        private static readonly HashSet<string> GuiExecutables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "notepad.exe", "explorer.exe", "mspaint.exe", "calc.exe", "mmc.exe", "regedit.exe", "taskmgr.exe"
        };

        // Launch a trusted Windows executable with discrete arguments (no cmd.exe parsing).
        // Console tools run inside a kept-open PowerShell host (& $exe @args) so errors and results stay visible.
        public static void RunConsoleTool(string executable, IEnumerable<string> arguments, string title)
        {
            string exe = ResolveSystemExe(executable);
            if (exe == null)
            {
                System.Windows.MessageBox.Show(
                    executable + " was not found on this Windows installation.",
                    "MouAla Care", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            string exeName = Path.GetFileName(exe);
            if (GuiExecutables.Contains(exeName))
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = exe,
                        UseShellExecute = false,
                        CreateNoWindow = false,
                        WorkingDirectory = SystemDir
                    };
                    if (arguments != null)
                        foreach (string argument in arguments) psi.ArgumentList.Add(argument ?? string.Empty);
                    Process.Start(psi);
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show(
                        "Could not start " + executable + ": " + ex.Message,
                        "MouAla Care", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
                return;
            }

            var argList = (arguments ?? Enumerable.Empty<string>()).Select(QuotePsSingle).ToList();
            string argsExpr = argList.Count > 0 ? "@(" + string.Join(", ", argList) + ")" : "@()";
            var sb = new StringBuilder();
            sb.AppendLine("$exe = " + QuotePsSingle(exe));
            sb.AppendLine("$toolArgs = " + argsExpr);
            sb.AppendLine("Write-Host ('> ' + $exe + ' ' + ($toolArgs -join ' ')) -ForegroundColor DarkGray");
            sb.AppendLine("& $exe @toolArgs");
            sb.AppendLine("$ec = $LASTEXITCODE");
            sb.AppendLine("if ($ec -eq 0) { Write-Host '[OK] Completed successfully (Exit Code: 0).' -ForegroundColor Green } elseif ($ec -eq -1978335189 -or $ec -eq -1978335135) { Write-Host '[OK] Already installed and up to date.' -ForegroundColor Cyan } elseif ($ec -eq -1978335107) { Write-Host '[i] This is a user-scope Winget package (cannot install elevated). Run the command in a normal non-admin PowerShell window.' -ForegroundColor Cyan } else { Write-Host ('[!] Finished with Exit Code: ' + $ec) -ForegroundColor Yellow }");
            RunPowerShell(sb.ToString(), string.IsNullOrWhiteSpace(title) ? exeName : title);
        }


        // Run several trusted console tools sequentially in one visible PowerShell host.
        // Every executable is resolved to a trusted absolute path and every argument is quoted as data.
        public static void RunConsoleTools(IEnumerable<(string Executable, string[] Arguments)> commands, string title)
        {
            var sb = new StringBuilder();
            bool any = false;
            foreach (var command in commands ?? Enumerable.Empty<(string Executable, string[] Arguments)>())
            {
                string exe = ResolveSystemExe(command.Executable);
                if (exe == null)
                {
                    System.Windows.MessageBox.Show(
                        command.Executable + " was not found on this Windows installation.",
                        "MouAla Care", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }
                var argList = (command.Arguments ?? Array.Empty<string>()).Select(QuotePsSingle).ToList();
                string argsExpr = argList.Count > 0 ? "@(" + string.Join(", ", argList) + ")" : "@()";
                sb.AppendLine("$exe = " + QuotePsSingle(exe));
                sb.AppendLine("$toolArgs = " + argsExpr);
                sb.AppendLine("Write-Host ('> ' + $exe + ' ' + ($toolArgs -join ' ')) -ForegroundColor DarkGray");
                sb.AppendLine("& $exe @toolArgs");
                sb.AppendLine("$ec = $LASTEXITCODE");
                sb.AppendLine("if ($ec -eq 0) { Write-Host '[OK] Completed successfully (Exit Code: 0).' -ForegroundColor Green } else { Write-Host ('[!] Finished with Exit Code: ' + $ec) -ForegroundColor Yellow }");
                any = true;
            }
            if (any)
                RunPowerShell(sb.ToString(), string.IsNullOrWhiteSpace(title) ? "Console Tools" : title);
        }

        // SECURITY (v9.9.1): Stage inspected Winget JSON into admin-only Protected storage
        // so the file cannot be swapped between audit confirmation and elevated `winget import -i`.
        public static void RunWingetImportFromValidatedJson(string validatedJson, string title = "Winget Import")
        {
            if (string.IsNullOrWhiteSpace(validatedJson)) return;

            string wg = ResolveSystemExe("winget.exe");
            if (string.IsNullOrEmpty(wg))
            {
                System.Windows.MessageBox.Show(
                    "A trusted Microsoft Winget executable was not found.",
                    "MouAla Care", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }
            if (ResolveSystemExe("powershell.exe") == null) return;

            string stagedJson = Path.Combine(GetProtectedDirectory(), $"winget_import_{Guid.NewGuid():N}.json");
            File.WriteAllText(stagedJson, validatedJson, new UTF8Encoding(false));

            var sb = new StringBuilder();
            sb.AppendLine("$wg = " + QuotePsSingle(wg));
            sb.AppendLine("$staged = " + QuotePsSingle(stagedJson));
            sb.AppendLine("try {");
            sb.AppendLine("  $toolArgs = @('import', '-i', $staged, '--accept-package-agreements', '--accept-source-agreements')");
            sb.AppendLine("  Write-Host ('> ' + $wg + ' ' + ($toolArgs -join ' ')) -ForegroundColor DarkGray");
            sb.AppendLine("  & $wg @toolArgs");
            sb.AppendLine("  $ec = $LASTEXITCODE");
            sb.AppendLine("  if ($ec -eq 0) { Write-Host '[OK] Winget import completed successfully (Exit Code: 0).' -ForegroundColor Green } else { Write-Host ('[!] Finished with Exit Code: ' + $ec) -ForegroundColor Yellow }");
            sb.AppendLine("} finally {");
            sb.AppendLine("  Remove-Item -LiteralPath $staged -Force -ErrorAction SilentlyContinue");
            sb.AppendLine("}");

            RunPowerShell(sb.ToString(), string.IsNullOrWhiteSpace(title) ? "Winget Import" : title);
        }

        private static bool IsNonExecutableDocumentOrFolder(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) return false;
            if (Directory.Exists(path)) return true;
            if (File.Exists(path))
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                return ext == ".html" || ext == ".htm" || ext == ".csv" || ext == ".txt";
            }
            return false;
        }

        public static void RunTool(string target, string args = "")
        {
            string exe = ResolveExe(target);
            if (exe == null) return;
            string safeArgs = args ?? "";

            // SECURITY (v9.9.1): Open documents (.html/.csv/.txt) and folders via explorer.exe with ArgumentList
            // so the desktop Explorer shell opens browsers/folders non-elevated without UseShellExecute elevation leaks.
            if (IsNonExecutableDocumentOrFolder(exe))
            {
                string explorer = ResolveSystemExe("explorer.exe");
                if (explorer == null) return;
                var psiDoc = new ProcessStartInfo
                {
                    FileName = explorer,
                    UseShellExecute = false,
                    WorkingDirectory = SystemDir
                };
                psiDoc.ArgumentList.Add(exe);
                Process.Start(psiDoc);
                return;
            }

            if (string.Equals(Path.GetFileName(exe), "explorer.exe", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(safeArgs))
            {
                var psiExp = new ProcessStartInfo
                {
                    FileName = exe,
                    UseShellExecute = false,
                    WorkingDirectory = SystemDir
                };
                psiExp.ArgumentList.Add(safeArgs.Trim('"'));
                Process.Start(psiExp);
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = safeArgs,
                UseShellExecute = true,
                WorkingDirectory = SystemDir
            });
        }
    }
}

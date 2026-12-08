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

        public static string ResolveExe(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = name.Trim();

            // Explicit full path (e.g. a file the user just picked) or a shell URI / shell namespace
            if (Path.IsPathRooted(name) || name.IndexOf('\\') >= 0 || name.IndexOf('/') >= 0) return name;
            if (name.IndexOf(':') >= 0) return name;              // ms-settings:, shell:::{GUID}

            if (string.Equals(name, "powershell.exe", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(SystemDir, @"WindowsPowerShell\v1.0\powershell.exe");

            if (string.Equals(name, "winget.exe", StringComparison.OrdinalIgnoreCase))
            {
                // winget is an App Execution Alias installed per user
                string alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                            @"Microsoft\WindowsApps\winget.exe");
                return File.Exists(alias) ? alias : null;
            }

            foreach (var root in AllowedSystemRoots)
            {
                string candidate = Path.Combine(root, name);
                if (File.Exists(candidate)) return candidate;
            }
            return null; // unknown -> refuse (never fall back to PATH / app folder)
        }

        // Titles and labels are shown in cmd /k; strip characters that would break out of the command line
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

        // Deadlock-free hidden process runner (concurrently drains stdout & stderr)
        public static (int ExitCode, string StdOut, string StdErr) RunHidden(string fileName, string args, int timeoutMs = 15000, Encoding outputEncoding = null)
        {
            string exe = ResolveExe(fileName);
            if (exe == null) return (-1, "", "Executable not found or not allowed: " + fileName);

            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = SystemDir   // never search the current folder
            };
            if (outputEncoding != null)
            {
                psi.StandardOutputEncoding = outputEncoding;
                psi.StandardErrorEncoding = outputEncoding;
            }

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

        // Defender & EDR-safe hidden PowerShell runner using a temporary UTF-8 .ps1 file (zero -EncodedCommand)
        public static (int ExitCode, string StdOut, string StdErr) RunHiddenPowerShellScript(string script, int timeoutMs = 20000)
        {
            string tmpFile = Path.Combine(GetScriptsDirectory(), $"mouala_tmp_{Guid.NewGuid():N}.ps1");
            try
            {
                string full = "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8" + Environment.NewLine + script;
                File.WriteAllText(tmpFile, full, new UTF8Encoding(true));
                // RemoteSigned: the app's own temp scripts carry no Mark-of-the-Web, so they run;
                // anything downloaded would still be blocked.
                return RunHidden("powershell.exe", $"-NoProfile -ExecutionPolicy RemoteSigned -File \"{tmpFile}\"", timeoutMs, Encoding.UTF8);
            }
            finally
            {
                try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch { }
            }
        }

        public static void RunCmd(string command, string title)
        {
            string exe = ResolveExe("cmd.exe");
            if (exe == null) return;
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "/k title MouAla Care - " + SanitizeDisplay(title) + " & " + command,
                UseShellExecute = true,
                WorkingDirectory = SystemDir
            });
        }

        public static void RunPowerShell(string script, string title)
        {
            // The script body is authored by MouAla Care; never pass user text as a script body
            // without validating it at the feature boundary. ArgumentList prevents path quoting bugs.
            string safeTitle = (title ?? "Task").Replace("'", "''");
            safeTitle = new string(safeTitle.Where(ch => !char.IsControl(ch)).ToArray());
            string tmpFile = Path.Combine(GetScriptsDirectory(), $"mouala_ps_{Guid.NewGuid():N}.ps1");
            string fullScript =
                $"Write-Host '=== MouAla Care - {safeTitle} ===' -ForegroundColor Cyan{Environment.NewLine}" +
                $"try {{{Environment.NewLine}{script ?? string.Empty}{Environment.NewLine}}} finally {{ Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue }}{Environment.NewLine}";

            try
            {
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

        // Launch a trusted Windows executable with discrete arguments (no cmd.exe parsing).
        // Use this for any command that includes a user-selected path or other dynamic argument.
        public static void RunConsoleTool(string executable, IEnumerable<string> arguments, string title)
        {
            string exe = ResolveExe(executable);
            if (exe == null)
            {
                System.Windows.MessageBox.Show(
                    executable + " was not found on this Windows installation.",
                    "MouAla Care", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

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
        }

        public static void RunTool(string target, string args = "")
        {
            string exe = ResolveExe(target);
            if (exe == null) return;
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args ?? "",
                UseShellExecute = true,
                WorkingDirectory = SystemDir
            });
        }
    }
}

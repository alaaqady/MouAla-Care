# Security Policy & Architecture

## Security Hardening in MouAla Care

MouAla Care runs elevated (`requireAdministrator`) to perform legitimate IT administration tasks (SMART IOCTL queries, DISM/SFC, firewall rules, print spooler management, and registry tweaks). To minimize risk, the application enforces strict defensive boundaries:

1. **Executable Hijacking Prevention (`ResolveExe`):** Bare executable names are resolved strictly to absolute paths under `%SystemRoot%\System32` or `%SystemRoot%` (plus the per-user `winget.exe` App Execution Alias) with `WorkingDirectory = System32`. Unknown executables are refused.
2. **Argument-Safe Process Launching (`RunConsoleTool`):** Dynamic paths and user-selected arguments (Winget install/import/export, `pnputil /export-driver`, `defrag.exe`) are passed via `ProcessStartInfo.ArgumentList` without `cmd.exe` parsing.
3. **Strict Input Validation:**
   * Printer names (`IsSafePrinterName`) reject quotes, shell metacharacters, control characters, and Unicode curly quotes.
   * Service names (`IsSafeServiceName`), Winget IDs (`IsSafeWingetId`), DNS servers (`IPAddress.TryParse`), hostnames (`IsValidHostOrIp`), and computer names (`IsValidComputerName`) are validated before execution.
4. **Hardened Network Sharing & RDP:**
   * The `Scan` share uses well-known SID `S-1-5-11` (`Authenticated Users`), grants NTFS add-only permissions (`RX,AD,WD` — no delete/overwrite of existing files), removes legacy `Everyone` ACEs, and scopes firewall rules to Private/Domain profiles only.
   * RDP enforces Network Level Authentication (`UserAuthentication = 1`) and scopes firewall rules to `localsubnet` on Private/Domain profiles (Public stays blocked).
5. **Safe Cleanup Boundaries (`IsSafeCleanupPath`):** Automated cleanup only touches subdirectories under `LocalAppData`, `ProgramData`, or `Windows`, never a root directory.
6. **Trusted VPN & WireGuard Hook Blocking (`VpnEngine`):** Only official installed binaries under `%ProgramFiles%` (`warp-cli.exe`, `wireguard.exe`, `ProtonVPN`) and Windows `rasdial.exe` are invoked via `ArgumentList`. Imported WireGuard `.conf` files are strictly validated and rejected if they contain `PreUp`/`PostUp`/`PreDown`/`PostDown` command execution directives. Live academic VPN Gate country servers are fetched strictly on demand from `vpngate.net/api/iphone/`, validated with `IPAddress.TryParse`, connected via Windows native `rasdial.exe` L2TP/IPsec with automatic profile cleanup, and exported `.ovpn` files are stripped/rejected if they contain `script-security`, `up`/`down`, or `plugin` directives.
7. **Transparent Builds:** Official releases are compiled directly from source via GitHub Actions (`windows-latest`) with published `SHA256SUMS.txt`.

## Reporting a Vulnerability

If you discover a security vulnerability, please **do not** open a public issue with exploit details. Report it privately via GitHub Security Advisories on this repository so it can be investigated and patched promptly.

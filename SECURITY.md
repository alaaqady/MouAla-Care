# Security Policy & Architecture

## Security hardening in MouAla Care 9.8.1

MouAla Care currently requests Administrator elevation (`requireAdministrator`) because it performs system-administration tasks. This broad privilege model remains a known architectural risk; splitting the UI from a narrowly scoped privileged helper is still recommended.

Current controls include:

1. **Protected elevated-script storage:** Temporary PowerShell scripts, service backups, and WireGuard profiles are stored under `%ProgramData%\MouAlaCare\Protected`. ACL application is fail-closed: the application refuses to use the directory if ACL hardening, owner verification, explicit SYSTEM/Administrators access verification, or reparse-point checks fail. The `Scripts` directory receives its own verified ACL.
2. **Executable path & Authenticode restrictions:** Windows tools are resolved to absolute paths. Installed VPN executables (`warp-cli.exe`, `wireguard.exe`, `ProtonVPN`) are accepted only under Windows or Program Files roots with zero reparse points AND a valid Authenticode digital signature verified via `WinVerifyTrust`. The `winget.exe` App Execution Alias is accepted only when it is a Windows `AppExecLink` reparse point whose metadata identifies the official `Microsoft.DesktopAppInstaller_8wekyb3d8bbwe` package family.
3. **Argument-safe execution:** `RunHiddenArgs`, `RunConsoleTool`, and `RunConsoleTools` pass discrete arguments using `ProcessStartInfo.ArgumentList` or PowerShell array splatting with trusted absolute executable paths. Legacy `RunCmd` and string-argument `RunHidden` interfaces were removed in v9.8.1, and Winget has no PATH fallback.
4. **Strict input validation:** Printer names, service names, Winget package IDs, DNS servers, hostnames, and computer names are validated before use.
5. **VPN config validation:** OpenVPN directives and WireGuard keys use allowlists. OpenVPN remote host/port/protocol fields are checked, nested or malformed inline blocks are rejected, and duplicate WireGuard keys / duplicate Interface sections are rejected.
6. **Data handling & browser-free reporting:** Elevated headless browser PDF generation has been removed in favor of clean, self-contained HTML reports. CSV formula prefixes are neutralized, `HttpClient` enforces an 8 MB response cap, and diagnostic logging redacts product keys and VPN private keys.
7. **Dependency auditing:** Application and test projects enable NuGet auditing; moderate and higher vulnerability advisories are treated as build errors.
8. **Build validation:** GitHub Actions runs source validation, NuGet restore/audit, tests, and Windows x64 publishing. SHA-256 output supports integrity comparison but does not authenticate the publisher; Authenticode signing is still recommended.

## Known limitations before public release

- The application still runs its full UI and engine elevated.
- Windows ACL behavior and actual process execution must be tested on supported Windows versions.
- CI actions are referenced by major tags rather than immutable commit SHAs.
- VPN Gate remains a volunteer-server L2TP option with a public pre-shared key and optional encryption; it is not a privacy guarantee and requires explicit user confirmation.
- The package has not been Authenticode-signed.

## Reporting a vulnerability

Please do not publish exploit details in a public issue. Report vulnerabilities privately through the repository's GitHub Security Advisories.

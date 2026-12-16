# MouAla Care — Changelog Archive (v9.8.1 and older)

## v9.8.1 — Unified GitHub Release (v9.7.3 P0 Hardening + v9.8.0 Smart Winget) (2026-12-14)
* **Unified Release:** Combines all `v9.7.3` security & reliability hardening (complete removal of `RunCmd`/`RunHidden`, capped process output with `-2` timeout code, 24h safe cleanup without crossing reparse points, GPU engine-type aggregation, SSD `Wear = 0%` & SMART error deduplication, zero auto-telemetry on VPN tab, VPN Gate risk confirmation, source-pinned Winget catalog, and solution-root `global.json`) with `v9.8.0` smart Winget exit-code handling.
* **Smart Winget Exit-Code Handling (`WingetCatalogWindow.xaml.cs`, `ProcessRunner.cs`):** Displays Winget exit codes `-1978335189` / `-1978335135` cleanly as `[OK] Already installed and up to date`, and automatically retries user-scope packages (`-1978335107`, e.g. Sysinternals Autoruns / Process Explorer) in standard user context via `runas.exe /trustlevel:0x20000` with pinned `--source`.

## v9.7.3 — Safety, Honest Results & Performance Fixes (2026-12-13)
* **Process execution:** Removed legacy `RunCmd` and string-argument `RunHidden`; all built-in tools now use trusted absolute paths with discrete arguments. Removed the Winget PATH fallback and pinned catalog installs to the `winget`/`msstore` source. Hidden process output is capped and timeouts return a distinct `-2` result.
* **Honest success reporting:** DISM/SFC, DNS apply/reset, Defender signature update, Recycle Bin cleanup, selected Tweaks, and Disconnect All VPNs now check exit codes/results instead of always reporting success.
* **Safer cleanup:** Temporary/cache categories preserve files newer than 24 hours, recursive deletion never crosses reparse points at any depth, directories are removed only when empty, and freed space is calculated during deletion.
* **Printer/Explorer safety:** Removed the Point-and-Print driver-installation relaxation, narrowed printer-policy restore to MouAla Care values only, and stopped killing/relaunching Explorer from the elevated process.
* **VPN privacy:** Opening the VPN page no longer contacts public-IP or VPN Gate services automatically. VPN Gate connect/auto-connect requires an explicit risk confirmation. Disconnect All verifies VPN app path/signature before closing processes and reports partial failures.
* **Correctness:** Optimize Disk now passes each drive letter separately and uses analysis-only mode for unknown media. Restore points no longer permanently disable Windows' creation-frequency safeguard and use the actual system drive. GPU usage groups engine types like Task Manager; SMART accepts 0% wear on new SSDs and avoids double-counting uncorrected errors.
* **Repository hygiene:** Moved `global.json` to the solution root, removed the duplicate build/source-export batch script, corrected the Winget catalog count in README, and added validator regression guards.

## v9.7.0 — Tabbed Free App Catalog & Winget Execution Fix (2026-12-13)
* **Fixed Winget Resolution & Kept-Open Console Execution (`ProcessRunner.cs`):** Added `FILE_FLAG_BACKUP_SEMANTICS` when verifying the `winget.exe` AppExecLink reparse point plus a verified Authenticode fallback under `%ProgramFiles%\WindowsApps\Microsoft.DesktopAppInstaller_*`. Updated `RunConsoleTool` to run console tools via a kept-open PowerShell host (`& $exe @args`) so output, progress, and errors never flash and disappear.
* **Fixed Direct Install by App Name (`MainWindow.SystemManage.cs`, `SystemEngine.cs`):** Typing a friendly app name (e.g. `vlc`, `chrome`, `7zip`, `wireshark`) now automatically resolves the exact Winget package ID before installing (`--id <Id> -e`) instead of failing with `Multiple packages found matching input criteria`, and `SearchWingetApps` now uses `RunHiddenArgs`.
* **Dedicated Category Tabs & Curated Free Software Catalog (`WingetCatalogWindow`):** Replaced flat filter pills with a `TabControl` giving each app group its own tab (Maintenance & Hardware, Network & Security, Files & Backup, Office & Productivity, Media & Design, Dev & Runtimes, Browsers & Comms, Gaming), added the missing free IT/maintenance/dev apps (Process Monitor, TCPView, RAMMap, LibreHardwareMonitor, WinDirStat, WireGuard, ZeroTier, simplewall, FreeFileSync, SyncBackFree, Syncthing, Zotero, KeePass, Krita, Blender, Kdenlive, ImageGlass, VSCodium, Thonny, VirtualBox), and added a 1-click **Top 15 IT Picks** preset button.

## v9.6.0 — Unified Security Hardening, Performance & Feature Cleanup (2026-12-13)
* **Unified Branch Merge (v9.4.1 + v9.4.2 + v9.5.1):** Consolidated all security hardening, performance optimizations, and feature removals into a single clean `.NET 10 LTS` release.
* **Scan Folder Feature Fully Removed:** Removed the “Create Scan Folder Only (`C:\Scan`)” UI button plus all unused backend Scan-folder creation and SMB sharing methods (`CreateScanFolderOnly`, `SetupAndShareScanFolder`, `UnshareScanFolder`), keeping only **Windows Fax & Scan** and **WIA Scanner Wizard**.
* **Elevated PDF Export Fully Removed:** Removed headless Edge/Chrome PDF generation (`ExportFullPdfReport`, `FindChromiumBrowser`) completely in favor of clean, self-contained bilingual printable HTML reports (`ExportFullHtmlReport`).
* **Fail-Closed Protected Storage & AppExecLink Defense:** Atomic NTFS ACL creation (`SYSTEM` & `Administrators` only) with owner/DACL/reparse-point verification under `%ProgramData%\MouAlaCare\Protected`, plus `IO_REPARSE_TAG_APPEXECLINK` verification for `winget.exe` (`Microsoft.DesktopAppInstaller_8wekyb3d8bbwe`) and `WinVerifyTrust` Authenticode validation for VPN binaries.
* **Strict WireGuard & OpenVPN Parsers:** Enforced allowlists, rejected duplicate `[Interface]` sections and duplicate/empty keys, validated OpenVPN `remote` host/port/protocol, and blocked nested or duplicate inline certificate blocks.
* **Native Performance & Caching:** Replaced heavy `powershell.exe` calls with native WMI (`Win32_Group`), `wevtutil.exe`, and `rasphone.pbk` + `rasdial.exe`; added GPU sampling throttle (20s) and in-memory caches for SMART (60s), VPN Gate servers (90s), and Signed Drivers (120s).
* **Supply-Chain & Regression Guards:** Enforced `WarningsAsErrors` for NuGet advisories (`NU1901–NU1904`) across app and test projects, merged the full xUnit security test suite, and added source-validator guards preventing Scan-folder or PDF-export regressions.

## v9.5.0 — Native Speed & Browser-Free Reports (2026-12-08)
* **Security — Removed Elevated Browser PDF Generation (`SystemEngine.Reports.cs`):** Replaced headless Chromium PDF export with clean, self-contained printable HTML reports (`ExportFullHtmlReport`) so `msedge.exe`/`chrome.exe` are never launched elevated.
* **Performance — Native Security Audit (`SecurityAuditEngine.cs`):** Replaced `powershell.exe` calls with native WMI (`Win32_Group` SID `S-1-5-32-544`) for Local Administrators and `wevtutil.exe` RenderedXml + `XDocument` for Security Events (`4625`/`4720`/`4732`).
* **Performance — Native Windows VPN Discovery (`VpnEngine.cs`):** Replaced `powershell.exe` `Get-VpnConnection` with direct `rasphone.pbk` INI parsing + `rasdial.exe` status check.
* **Performance — SMART Disk Cache (`MaintenanceEngine.cs`):** Cached `GetDiskSmartInfo` results for 60 seconds with explicit `forceRefresh` on the Refresh button and Diagnostics dialog.


## v9.4.1 — Performance Optimization & Authenticode Hardening (2026-12-08)
* **Performance — GPU WMI Throttling (`SystemEngine.Hardware.cs`):** Cached `ReadGpuUsagePercent()` for 20 seconds so 5-second UI telemetry polling no longer triggers heavy `Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine` WMI queries every cycle.
* **Performance — Smart UI Caching (`MainWindow.Vpn.cs`, `MainWindow.SystemManage.cs`):** Cached VPN Gate server lists (90s) and signed driver inventories (120s) across tab switches to eliminate redundant network/WMI stalls.
* **Security — Authenticode Verification (`ProcessRunner.cs`, `VpnEngine.cs`, `Reports.cs`):** Added `WinVerifyTrust` Authenticode signature validation for external binaries (`warp-cli.exe`, `wireguard.exe`, `ProtonVPN`, Chromium PDF browsers, and non-alias `winget.exe`).
* **Security — Network & Argument Hardening:** Added an 8 MB `MaxResponseContentBufferSize` cap to `VpnEngine`'s `HttpClient`, sanitized VPN Gate `HostName` display strings, and migrated `rundll32.exe` / `ping -t` to `ArgumentList`.


## v9.4.0 — Security Hardening & .NET 10 LTS Upgrade (2026-12-08)
* **P0 Fix — `sc.exe` Argument Injection (`TweaksEngine.cs`):** Enforced strict service start-mode allowlist (`auto`, `delayed-auto`, `demand`, `disabled`), switched to `ArgumentList` (`RunHiddenArgs`), and moved `services_backup.json` to an admin-only `%ProgramData%\MouAlaCare\Protected` directory.
* **P1 Fix — Protected Execution Directory & WireGuard TOCTOU (`SystemEngine.cs`, `ProcessRunner.cs`, `VpnEngine.cs`):** Moved temporary elevated PowerShell scripts and WireGuard `.conf` profiles out of user-writable `%LOCALAPPDATA%` into an NTFS ACL-protected directory (`SYSTEM` & `Administrators` FullControl only) with `ReparsePoint` rejection and `ArgumentList` execution.
* **P1 Fix — Restore Point Unicode Quote Sanitization (`MaintenanceEngine.cs`):** Added `SanitizeRestorePointDescription` stripping Unicode curly quotes (`U+2018..U+201F`), control chars, and PowerShell metacharacters.
* **P1 Fix — OpenVPN & WireGuard Strict Allowlist Parsers + Path Traversal Fix (`VpnEngine.cs`):** Replaced blacklists with strict directive/key allowlists (blocking `config`, `management`, `setenv`, and unknown directives/keys) and strictly validated VPN Gate `CountryCode` (`^[A-Z]{2}$`) + output path containment.
* **P1 Fix — PDF Browser Hardening & CSV Formula Injection (`SystemEngine.Reports.cs`):** Removed user-writable `%LOCALAPPDATA%` from `FindChromiumBrowser`, neutralized CSV formula injection (`=`, `+`, `-`, `@`, `\t`, `\r`), and fixed the literal `v{AppVersion}` formatting bug in Client Session Reports.
* **P2 Fix — Cleanup ReparsePoint Protection, Winget JSON Audit & Log Redaction (`Cleanup.cs`, `MainWindow.SystemManage.cs`, `App.xaml.cs`):** Added `AttributesToSkip = FileAttributes.ReparsePoint` before cleanup deletion, added pre-import Winget JSON package/source auditing, and added product-key/PrivateKey redaction in `error.log`.
* **Supply Chain & CI/CD (`.NET 10 LTS`, `ci-release.yml`):** Upgraded target framework from EOL .NET 8 to **.NET 10 LTS** (`net10.0-windows`), enabled `NuGetAudit` & lockfile support, restricted top-level GitHub Actions permissions to `contents: read`, and isolated `contents: write` to the `release` job on `v*` tags.
* **Expanded Security xUnit Suite:** Added regression tests covering `sc.exe` mode allowlist, Unicode quote sanitization, OpenVPN/WireGuard allowlists, VPN Gate path traversal, CSV formula injection, Winget JSON inspection, and log redaction.


## License Change (2026-12-08)
* Project license changed from MIT to **GNU GPL-3.0**. Copyright holder: Alaa Alkady.

## v9.3.1 — 1-Click Auto-Connect Best VPN Gate Server (2026-12-07)
* **1-Click Auto-Connect (`⚡ Auto-Connect Best (VPN Gate)`):** Automatically fetches live servers if needed, ranks the fastest & highest-scoring candidates for the active country pill (or `★ All`), and tries up to 6 servers sequentially (14s per attempt) with real-time progress in the loading overlay until one connects — then highlights the connected server and refreshes public IP/Location.
* **Quick Command Integration:** Added `⚡ Auto-Connect Best VPN Gate Server` to `Ctrl+K`.
* **Unit Tests:** Added `SelectBestVpnGateCandidates_FiltersByCountryAndRanksProperly` to `MouAlaCare.Tests`.

## v9.3.0 — 1-Click Emergency Disconnect All VPNs & Restore Company Net (2026-12-07)
* **Emergency Panic Button (`🛑 Disconnect ALL VPNs & Restore Net`):** Available at the top of **VPN Hub**, inside **Network & Ports**, and in **Quick Command (`Ctrl+K`)**.
  * Cleanly disconnects Windows built-in VPNs (`rasdial /DISCONNECT`), removes temporary `MouAla_VPNGate` profile, disconnects **Cloudflare WARP** (`warp-cli disconnect`), uninstalls active **WireGuard** tunnel services (releasing WFP Kill Switch rules), and closes running VPN apps (Proton, OpenVPN, WARP, WireGuard, Windscribe).
  * **Company-Safe DNS Restore:** Resets only known public DNS presets (`1.1.1.1`, `1.1.1.3`, `8.8.8.8`, `9.9.9.9`, `94.140.14.14`) back to DHCP while preserving internal corporate/Active Directory static DNS servers, then runs `ipconfig /flushdns` and `/registerdns`.
* **Expanded xUnit Coverage:** Added `IsKnownPublicPresetDns_PreservesCorporatePrivateDns` test.

## v9.2.9 — Instant Country Changer & WireGuard Country Flags (2026-12-07)
* **Instant Free Country Servers (VPN Gate Academic):** Added live country server browser (`vpngate.net/api/iphone/`) with country filter pills (🇺🇸 USA, 🇫🇷 France, 🇨🇦 Canada, 🇬🇧 UK, 🇩🇪 Germany, 🇳🇱 Netherlands, 🇯🇵 Japan, 🇰🇷 Korea), direct Windows L2TP/IPsec connection (`rasdial.exe`), automatic temporary profile cleanup on disconnect, sanitized `.ovpn` export (blocks `script-security`/`up`/`down`/`plugin`), and a clear volunteer-server privacy notice.
* **WireGuard Country Flags:** Added automatic country & flag detection (`CountryDisplay`) for imported Proton VPN Free / Windscribe Free `.conf` profiles plus a built-in guide.
* **Clearer Cloudflare WARP Labeling:** Clarified that WARP provides fast local encryption without changing country IP.
* **Manifest & Test Hardening:** Added automated `app.manifest` XML 1.0 header validation to `tools/validate_source.py` and unit tests for VPN Gate CSV parsing, country detection, and OpenVPN script-hook blocking.

## v9.2.8 — Trusted VPN Hub & GitHub Release Ready (2026-12-07)
* **Trusted VPN Hub (`Network & Security → VPN Hub`):**
  * Added live **Public IP, Location, ISP & Active VPN Adapter** status card.
  * Added 1-click **Cloudflare WARP** connect/disconnect (`warp-cli.exe`) and official **Proton VPN** launcher/Winget installer.
  * Added **WireGuard Tunnel Manager** supporting **Proton VPN Free `.conf`** files with strict security validation blocking `PreUp`/`PostUp`/`PreDown`/`PostDown` command hooks.
  * Added **Windows Built-in VPN** (`rasdial.exe`) connect/disconnect panel.
* **Expanded xUnit Coverage:** Added unit tests for `VpnEngine` tunnel names, Windows VPN profile names, and WireGuard config shell-hook rejection.

## v9.2.7 — Streamlined UI, PDF Reports & SMART Hardening (2026-12-06)
* **Direct PDF System Reports:** Replaced HTML export on Home & License pages with direct A4 PDF generation (via headless Edge/Chrome with printable HTML fallback).
* **Network Upgrades:** Added **Family Safe DNS (`1.1.1.3`)**, **AdBlock DNS (AdGuard)**, and **Switch to Selected Network Adapter**.
* **Printers & Scan Polish:** Simplified Scan button to local `C:\Scan` creation only, removed legacy RPC/PointAndPrint clutter, and fixed **Windows Fax & Scan** on Windows 11 with automatic optional-feature install / WIA fallback.
* **SMART Sensor Hardening:** Separated NVMe IOCTL input/output buffers, rejected empty/zero payloads, prevented SSD wear formulas from running on HDDs, and added a **Source** column + **Raw SMART Test** diagnostics window.
* **Cleaner Manage & License Section:** Removed redundant Processes, Startup, Services tabs and `sysdm.cpl` shortcut.

## v9.2.6 — WinUtil Tweaks, UI Polish & Modular Refactor
* Added 23 reversible Chris Titus (WinUtil) offline tweaks with automatic service startup backup (`services_backup.json`), animated Toast notifications, Loading Overlay, `MakeBtnAsync`, dynamic `AppVersion`, and modular partial-class architecture.

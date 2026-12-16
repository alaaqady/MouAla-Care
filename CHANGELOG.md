## v9.9.2 — Windows 11 Fluent UI Redesign (Pure WPF) (2026-12-16)

- **Windows 11 Fluent Design System (`App.xaml`, `MainWindow.xaml.cs`):** Upgraded to a refined WinUI 3 Mica-inspired Dark & Light color system with WCAG-tuned Accent colors (Fluent Blue `#4CC2FF`/`#0067C0`, Violet, Emerald, Orange), native Windows 11 DWM rounded corners & dark mode (`DwmSetWindowAttribute`), custom slim `ScrollBar`, rounded `ProgressBar`, Fluent `CheckBox`, themed `ToolTip`, pill `TabItem`, and hover/selection-styled `DataGridRow`/`DataGridCell`.
- **Fluent Navigation Shell & Collapsible Activity Log (`MainWindow.xaml`, `MainWindow.xaml.cs`):** Redesigned title bar (`42px`) with Segoe Fluent Icons caption buttons (with red Close hover), live telemetry pill, quick `Ctrl+K` launcher, NavigationView sidebar with animated leading 3×18px Accent Indicator Pill, segmented SubTab pill bar, smooth `140ms` page fade-in, and a sleek status bar with a collapsible **Activity Log Drawer** (with Copy & Clear buttons).
- **Circular Fluent Health Ring & Metric Cards (`HealthThermometerControl`, `MainWindow.Home.cs`):** Replaced the vertical thermometer with a smooth vector circular `ArcSegment` Health Ring and redesigned the 5 live metric cards with Segoe Fluent Icons badges and interactive hover borders.
- **Unified Fluent Winget Catalog (`WingetCatalogWindow.xaml/.cs`):** Upgraded header, search box, pill tabs, and bottom action bar to match the Fluent system across Dark and Light themes.

## v9.9.1 — Final Security Hardening & Lean Cleanup (2026-12-16)

- **Winget JSON Import TOCTOU Fix (`SystemEngine.cs`, `ProcessRunner.cs`, `MainWindow.SystemManage.cs`):** Added `ReadAndInspectWingetImportFile` (1 MB size cap + full reparse-point check) and `RunWingetImportFromValidatedJson` to stage the inspected JSON into admin-only `%ProgramData%\MouAlaCare\Protected` before launching `winget import -i`, deleting the staged file in `finally`.
- **Eliminated `PATH` Lookup in `runas` Fallback (`WingetCatalogWindow.xaml.cs`):** Passed the verified `$wg` path inside `runas /trustlevel:0x20000` instead of bare `winget`.
- **Protected Process Termination Guard (`SecurityAuditEngine.cs`, `MainWindow.NetworkSecurity.cs`):** Replaced direct `Process.GetProcessById(row.Pid).Kill()` with `TryTerminateConnectionProcess`, enforcing a critical Windows process blocklist (`lsass`, `csrss`, `svchost`, `MsMpEng`, `MouAla_Care`, etc.), PID/name verification against PID reuse, and proper handle disposal.
- **Hardened `RunTool` & Removed Unused `https://` Prefix (`SystemEngine.ProcessRunner.cs`):** Removed unused `"https://"` from `AllowedShellUriPrefixes`, and routed `.html`/`.htm`/`.csv`/`.txt` reports and folders through `explorer.exe` via `ArgumentList` (`UseShellExecute = false`) to avoid launching browsers elevated.
- **Print Spooler Reparse-Point Guard (`ItEngineerEngine.cs`):** Hardened `ClearPrintSpoolerQueue` with ancestor reparse-point verification and `AttributesToSkip = FileAttributes.ReparsePoint`.
- **Disk-Free Windows Product Key Activation (`MainWindow.SystemManage.cs`):** Replaced temporary `.ps1` script execution for `slmgr.vbs /ipk` & `/ato` with direct `RunHiddenArgs("cscript.exe", ...)` and immediate textbox clearing so product keys are never written to disk.
- **Settings & Single-Instance Defense-in-Depth (`SystemEngine.cs`, `App.xaml.cs`):** Added reparse-point & 256 KB size checks to `LoadSettings`/`SaveSettings` and `error.log`, and switched `Mutex`/`EventWaitHandle` to `MutexAcl`/`EventWaitHandleAcl` (SYSTEM + Administrators) with graceful `UnauthorizedAccessException` fallback against local DoS.
- **Expanded xUnit Coverage:** Added 16 new security test cases (total: 89 xUnit tests).

### Included Lean Cleanup

- **Dead code removed:** `GetJsonInt`, `GetJsonString` (SecurityAuditEngine), `GetPortableFlagPath` (SystemEngine), and the unused `IsUnderTrustedSystemOrProgramFiles` wrapper.
- **Elevated shell shortcuts removed:** "Open Admin CMD" and "Open Admin PowerShell" buttons were dropped; the app already runs elevated, so they only added an extra shell entry point.
- **Duplicate Coffee Awake button removed from Settings** (the command-palette entry remains).
- **VPN clients removed from the Winget catalog:** WireGuard, Tailscale, OpenVPN Connect, Cloudflare WARP, Proton VPN (109 curated apps remain).
- **GitHub Actions pinned to commit SHAs** (with version comments) in `ci-release.yml`.
- **Cleanup of stale comments and indentation** (`App.xaml.cs`, `ItEngineerEngine.cs`).
- **Changelog trimmed:** versions older than 9.8.2 moved to `CHANGELOG_ARCHIVE.md`.

## v9.9.0 — Lean & Hardened Single-EXE Edition (Zero-VPN + Portable Mode + Legacy ACL Fix) (2026-12-16)

- **Attack-Surface Reduction — VPN Module Completely Removed:** Removed `VpnEngine.cs`, `MainWindow.Vpn.cs`, VPN models, VPN sub-tab, and VPN quick commands — eliminating all built-in HTTP clients, volunteer L2TP endpoints, and third-party tunnel configuration parsers from the elevated executable.
- **Dead Code Cleanup:** Removed unused legacy methods (`GetStartupApps`, `SetStartupAppDisabled`, `GetTopProcesses`, `GetServices`, `FixPrinterSharingRpcSafe`, `RestorePrinterSharingDefaults`) and unused model classes (`StartupAppRow`, `ProcessRow`, `ServiceRow`).
- **USB Portable Mode (`portable.flag`):** Added 1-click **🎒 Portable Mode** toggle in Settings (and automatic detection of `portable.flag` beside `MouAla_Care.exe`) storing `settings.json`, `error.log`, and exported HTML/CSV reports in `.\PortableData` without leaving files on client PCs, while keeping elevated scripts/backups strictly inside NTFS `%ProgramData%\MouAlaCare\Protected`.
- **Safe Legacy `ProgramData` Root ACL Upgrade (`SystemEngine.cs`):** Fixed upgrades from older v9.x installations by safely hardening existing admin-owned `C:\ProgramData\MouAlaCare` root folders using atomic `FileSystemRights` write/delete bitmasks while still failing closed on any non-admin owner or write/modify/delete rule.
- **SMART Enhancements (`MaintenanceEngine.cs`):** Added WD/SanDisk SATA SSD wear attribute `230` fallback and `GENERIC_READ` NVMe `CreateFile` fallback.
- **Build & Validator Hygiene:** Saved `1_CLICK_TEST_AND_BUILD.bat` without UTF-8 BOM, upgraded `tools/validate_source.py` with `.csproj` XML, BOM, control-character, C# delimiter, C# string/escape, and removed-VPN regression checks, and verified **73 xUnit tests**.

## v9.8.2 — Cleanup Allowlist & ProgramData Root ACL Hardening (2026-12-15)

- **Strict Cleanup Path Allowlist (`SystemEngine.Cleanup.cs`):** Replaced broad `%LOCALAPPDATA%` / `%WINDIR%` prefix checks in `IsSafeCleanupPath` with an explicit allowlist of known temp/cache directories and full ancestor reparse-point chain verification (`HasReparsePointInExistingPath`).
- **ProgramData Root ACL Verification (`SystemEngine.cs`):** Enforced `ApplyAndVerifyProtectedDirectoryAcl` on `%ProgramData%\MouAlaCare` in addition to `Protected` and `Scripts` on both fresh and upgraded installations.
- **CI/CD Hardening (`.github/workflows/ci-release.yml`):** Added explicit job timeouts, `persist-credentials: false` on checkout, and conditional `--locked-mode` restore when `packages.lock.json` is present.
- **Regression Coverage:** Added xUnit tests for `IsSafeCleanupPath` and structural validator guards in `validate_source.py`.


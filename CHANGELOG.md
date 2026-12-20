## v11.0.0 — Final Release (2026-12-20)

- **Verified Test Baseline:** Confirmed **186/186** passing `xUnit` security and engine tests on Windows (`.NET 10 LTS`, `net10.0-windows`, `win-x64`).
- **Canonical Repository Links (`README.md`, `SECURITY.md`, `RELEASE_CHECKLIST_v11.md`):** Bound all GitHub Actions badge and Releases links to `https://github.com/alaaqady/MouAla-Care`.
- **Included Features & Hardening:** Unified v10 Fluent UI, `QuickBoostEngine` + `PagefileAdvisor` (Virtual RAM), `ProductKeyPreflight` with exact `EditionID` normalization, `ExternalDependencyRouter`, `Ctrl+K` launcher, and single-source version validation (`tools/validate_source.py`).

## v11.0.0-RC1 — Release Candidate Branch & Verification Gates (2026-12-20)

- **Version Promotion (`10.2.0` -> `11.0.0`):** Promoted authoritative version in `MouAlaCare.csproj` and synchronized `app.manifest`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `SystemEngine.cs`, `SystemEngine.Reports.cs`, `WingetBootstrapService.cs`, `BUILD_RELEASE.ps1`, `1_CLICK_TEST_AND_BUILD.bat`, `README.md`, and `SECURITY.md`.
- **Release Gates (`RELEASE_CHECKLIST_v11.md`):** Added Windows 10/11 x64 verification checklist covering lockfiles, vulnerability auditing, RTL/High-DPI UI checks, and rollback to `v10.2.0`.
- **Structural Verification:** Passed all dynamic single-source version and source hygiene checks in `tools/validate_source.py`.

## v10.2.0 — Phase 2 Regression Test Coverage (Pre-v11.0.0) (2026-12-20)

- **Expanded xUnit Regression Suite (`MouAlaCare.Tests/SecurityAndEngineTests.cs`):** Added automated regression tests for `ExportFullHtmlReport` (Arabic RTL + HTML/XSS escaping), `ExportClientSessionReport`, `CsvEscape` formula neutralization, `PagefileAdvisor` high-RAM-pressure expansion, and `ProductKeyPreflight` matching GVLK behavior.

## v10.2.0 — Phase 1 Baseline Hygiene (Pre-v11.0.0) (2026-12-20)

- **Baseline Freeze:** Preserved `MouAla_Care_v10_2_0_UNIFIED_PATCH.zip` (SHA-256: `16b5a813328a9df9...`) with zero runtime behavior changes.
- **README Hygiene (`README.md`):** Fixed invalid `0x0B` control character in `tools\validate_source.py` command path (repository `alaaqady` placeholders intentionally retained until repo URL is confirmed).
- **Single-Source Version & Doc Validator (`tools/validate_source.py`):** Removed stale `9.9.0` diagnostic message, read `<Version>` dynamically from `MouAlaCare.csproj`, added cross-file version checks (`app.manifest`, `SystemEngine.cs`, `WingetBootstrapService.cs`, `BUILD_RELEASE.ps1`, `1_CLICK_TEST_AND_BUILD.bat`), and added control-character validation for `README.md`.
- **CI Lockfile & Vulnerability Gate (`.github/workflows/ci-release.yml`):** Checked `packages.lock.json` for both app and test projects before `--locked-mode` and enforced CI failure on vulnerable NuGet packages.

## v10.2.0 — Unified v10 UI + Preserved Features Patch (2026-12-20)

- **Patch-Based UI Reconciliation:** Applied `v10` visual styling (`App.xaml`, `MainWindow.xaml`, `ApplyThemeAndAccent`, and `SystemEngine.Reports.cs`) as a targeted patch without overwriting `MainWindow.Home.cs`, `QuickBoostEngine`, `PagefileAdvisor`, `ProductKeyPreflight`, `ExternalDependencyRouter`, or `Ctrl+K`.
- **WCAG AA & EditionID Fix:** Set Light-theme `MutedBrush` to `#566173` and kept exact `EditionID` normalization in `ExternalDependencyRouter.cs`.

## Virtual Memory (Pagefile) Advisor (2026-12-20)

- **PagefileAdvisor (`Services/QuickBoostEngine.cs`, `MainWindow.Home.cs`, `MainWindow.xaml.cs`):** Added a transparent Virtual Memory (`Pagefile`) recommendation action (with explicit notice that physical RAM cannot be increased in software) and a shortcut to open `sysdm.cpl`.

## v9.9.15 (Reconciled with v10 UI Redesign) — 2026-12-20

- **UI & Report Reconciliation:** Merged `App.xaml`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Home.cs`, `MainWindow.UiPolish.cs`, and `Services/SystemEngine.Reports.cs` from `MouAla_Care_v10_UI_Redesign.zip` while preserving `QuickBoostEngine`, `ExternalDependencyRouter`, `ProductKeyPreflight`, `slui.exe 0xC004F069/0xC004F050` guidance, and all 170 `xUnit` tests.

## v9.9.15 — Windows Product Key Preflight Check (GVLK & Edition Mismatch) (2026-12-20)

- **Key Preflight Warning (`Services/ExternalDependencyRouter.cs`, `MainWindow.SystemManage.cs`):** Added `ProductKeyPreflight.InspectKey` to detect known KMS/GVLK client keys and compare the key's target edition against the installed Windows edition (`EditionID`) before running `slmgr /ipk`, letting the user cancel or confirm.
- **Automated Coverage:** Added 2 tests in `SecurityAndEngineTests.cs` (total: 170 xUnit tests).

## v9.9.14 — 0xC004F069 / 0xC004F050 License Guidance & External Dependency Auto-Router (2026-12-20)

- **License Key Error Guidance (`MainWindow.SystemManage.cs`):** Added edition/channel mismatch explanations for `0xC004F069` and `0xC004F050` plus a direct prompt to launch `slui.exe 0x2a 0xC004F069`.
- **External Dependency Auto-Router (`Services/ExternalDependencyRouter.cs`, `MainWindow.xaml.cs`):** Added centralized routing for missing external tools (`winget`, `wireshark`, `nmap`, `iperf3`, `sysinternals`, `vcredist`) to auto-bootstrap Winget and install via `winget.exe` or open allowlisted official download pages.
- **Automated Coverage:** Added 11 tests in `SecurityAndEngineTests.cs` (total: 168 xUnit tests).

## v9.9.13 — Option A UX Redesign: Collapsible Workspace Rail + Action-First Home Split & WCAG AA Accessibility (2026-12-20)

- **Collapsible Navigation Rail (`MainWindow.xaml`, `MainWindow.xaml.cs`):** Added a 1-click sidebar toggle (`224px` expanded <-> `64px` icon rail) with automatic compact collapse on narrow laptop displays (`< 1040px`) and inline Page Header + SubTabBar to reclaim workspace for wide tables.
- **Action-First Split Home Layout (`MainWindow.Home.cs`):** Reorganized Home & Health into a 68%/32% split placing PC Identity (fixed reserved height), the single Primary CTA (**Quick Boost & Clean**), and **Health Center Findings** directly above the fold alongside a compact live telemetry rail (`Health Ring + CPU/RAM/Disk/GPU/Uptime`).
- **Accessibility & Contrast (`App.xaml`, `MainWindow.xaml`, `MainWindow.xaml.cs`):** Verified WCAG AA ≥ `4.5:1` text contrast across all Dark and Light theme pairs, added visible keyboard `FocusVisualStyle` (`McFocusVisual`) on buttons and navigation items, and added `AutomationProperties.Name` to all icon-only controls.

## v9.9.12 — Fluent Quick Boost Report Dialog & Arabic RTL/BiDi Fix (2026-12-20)

- **Replaced Legacy Win32 `MessageBox` with Native Fluent Report Dialog (`MainWindow.Home.cs`):**
  - Built `ShowQuickBoostReportDialog` matching MouAla Care's exact Light/Dark theme, 40px Fluent title bar with DWM rounded corners, 4px grid, and 8px clean 1px-border cards.
  - Fixed mixed Arabic/English text scrambling by setting dialog `FlowDirection` to RTL while isolating numeric metrics (`~2,635 MB`, `5.0 MB`, `21%`, `17%`), process names, and Power Plan names in explicit LTR blocks (`FlowDirection.LeftToRight`), plus clear Arabic phrasing (`من 21% إلى 17%`).
  - Added 3 KPI cards (Memory Reclaimed, Disk Space Freed, CPU & Background Processes), 3 status chips (`Standby List`, `DNS`, `Power Plan`), side-by-side Top CPU & Top RAM consumer cards, inline **Switch to Balanced** banner when Power Saver is detected, and a **Copy Report** button.
- **Plain-Text RTL BiDi Isolation (`Services/QuickBoostEngine.cs`):** Updated `FormatBoostSummary` with Unicode RLM (`\u200F`) and LRI/PDI (`\u2066...\u2069`) isolates so copied reports also read properly in Arabic.
- **Automated Coverage:** Added BiDi regression test in `SecurityAndEngineTests.cs` (total: 157 xUnit tests).

## v9.9.11 — Real 1-Click Quick Boost & Clean (RAM, Standby List, Safe Temp, DNS & CPU Diagnostics) (2026-12-20)

- **New `QuickBoostEngine` (`Services/QuickBoostEngine.cs`):** Implements a transparent, zero-snake-oil 1-click PC boost wired into **Home & Health**, **Smart Cleanup**, and **`Ctrl+K`**:
  - Selectively trims working sets of idle background user processes while strictly protecting Session 0 services, critical Windows system/security processes (`IsProtectedProcessName`), MouAla Care, and the active foreground window.
  - Purges the Windows Standby Memory List via `NtSetSystemInformation` (`SystemMemoryListInformation`, `SeProfileSingleProcessPrivilege`)—the same mechanism used by Sysinternals RAMMap.
  - Cleans the 5 allowlisted safe >24h temporary/cache categories (`utemp`, `wtemp`, `shader`, `thumb`, `wer`) and flushes the Windows DNS resolver cache (`ipconfig.exe /flushdns`).
  - Checks active Windows Power Plan (`powercfg.exe /getactivescheme`) to catch **Power Saver** CPU throttling and offers 1-click switch to Balanced, while reporting live Before/After RAM/CPU metrics and the top 3 CPU & RAM consumers.
- **Automated Coverage:** Added 12 new Quick Boost tests in `SecurityAndEngineTests.cs` (total: 156 xUnit tests).

## v9.9.10 — Pro Ctrl+K Command Palette (36 Commands, Keyword Aliases & Fluent UI) (2026-12-20)

- **Expanded `Ctrl+K` Quick Command Launcher (`MainWindow.xaml.cs`, `SystemEngine.cs`):**
  - Added **15 instant IT actions** (Clear Print Spooler, Copy PC Identity to Clipboard, Cloudflare/Google/DHCP DNS presets, Winget Upgrade All, Auto-Install/Repair Winget, Run Health Scan, Create Restore Point, Export HTML Report, Toggle Portable Mode, Coffee Awake, Theme, Language, Log Drawer).
  - Added **9 Windows Administrative Tool shortcuts** (`devmgmt.msc`, `services.msc`, `diskmgmt.msc`, `eventvwr.msc`, `ncpa.cpl`, `appwiz.cpl`, `msinfo32`, `resmon`, `taskmgr`) plus all **12 navigation targets** (36 commands total).
  - Added bilingual multi-token keyword search (`SystemEngine.MatchesCommandQuery`), category pills (`Action` / `Windows` / `Navigate`), DWM dark rounded window frame, and full keyboard navigation (`↑` / `↓` / `Enter` / `Esc`).
- **Automated Coverage:** Added 6 keyword-matching tests in `SecurityAndEngineTests.cs` (total: 144 xUnit tests).

## v9.9.9 — Modern Windows 11 Fluent DataGrid Redesign (All Tabs) (2026-12-20)

- **Complete `McDataGrid` Visual Overhaul (`App.xaml`):** Replaced the classic squared zebra-striped DataGrid across every tab (Printers, Network, Security Audit, Cleanup, SMART, Tweaks, Drivers, Winget Catalog) with a modern Windows 11 ListView-inspired design:
  - Rounded `8px` outer surface container with integrated `SideBrush` header strip.
  - Removed dated alternating row fills and heavy full-width gridlines in favor of clean `40px` rows with subtle inset hairlines (`38%` opacity).
  - Added floating rounded (`6px`) row hover pills, accented selection highlight with a leading `3×18px` Windows 11 accent indicator bar, and removed dotted focus rectangles.

## v9.9.8 — Unslop Pass 2 (Emoji-Free Crisp Fluent UI) + 20 New Curated Winget Apps (129 Total) (2026-12-20)

- **Expanded Winget App Catalog to 129 Curated Apps (`WingetCatalogWindow.xaml.cs`):** Added 20 verified free IT, maintenance, network, file, and productivity tools from `winget_all_apps.txt` (`Process Lasso`, `GSmartControl`, `ConfigureDefender`, `Zadig`, `NETworkManager`, `Windows Firewall Control`, `Bitvise SSH Client`, `iPerf3`, `WizFile`, `File Converter`, `Bandizip`, `Double Commander`, `AOMEI Backupper Standard`, `AutoHotkey`, `Fluent Search`, `Visual C++ AIO`, `AB Download Manager`, `ytDownloader`, `JDownloader 2`, `Betterbird`).
- **Unslop Pass 2 — Visible UI Cleanup (`MainWindow.*.cs`, `WingetCatalogWindow.xaml/.cs`):**
  - Removed colored emoji clutter across all page buttons, section headers, category tabs, and quick commands for a calm, native Windows 11 Settings / Sysinternals look.
  - Refined Dark (`#14161B` canvas / `#1C1F26` cards / `#60CDFF` Fluent Blue) and Light (`#F3F4F6` canvas / `#FFFFFF` cards / `#005FB8` Fluent Blue) surface contrast.

## v9.9.7 — Unslop Pass 1: Fluent Design System Tightening (2026-12-20)

- **Strict 4px Grid & 3-Tier Corner Radii (`App.xaml`, `MainWindow.xaml`, `MainWindow.xaml.cs`):** Standardized paddings, margins, title bar height (`40px`), sidebar width (`224px` / `196px`), and corner radii (`4` small, `6` controls, `8` cards).
- **Color & Surface Restraint (`App.xaml`, `MainWindow.xaml`):** Removed `DropShadowEffect` haze from `McCard` in favor of clean 1px surface borders, restricted `AccentBrush` to the active navigation indicator and primary CTAs, and moved section headers and log drawer titles to neutral `ForeBrush`.
- **Cleaner Title Bar, Status Bar & Typography (`MainWindow.xaml`, `MainWindow.xaml.cs`):** Consolidated typography to a 5-step scale (`11 / 12 / 13 / 14 / 20`), simplified the wordmark and version badge, and removed emoji clutter from the Copy, Clear, and Theme buttons.

## v9.9.6 — Select-All Header CheckBoxes & Accurate Numeric/Arabic DataGrid Sorting (2026-12-20)

- **Tri-State Select-All Header CheckBoxes (`Smart Cleanup`, `WinUtil Tweaks`, `Winget App Catalog`):** Replaced 2-click `DataGridCheckBoxColumn` with single-click `DataGridTemplateColumn` checkboxes and added a native Fluent tri-state Select-All `CheckBox` (`☐` / `⊟` / `☑`) directly in the `✔` column header, plus live selected count and total cleanup size display.
- **Fixed Broken / Random DataGrid Sorting (`Services/DataGridSortHelper.cs`, `App.xaml`, `Models/AppModels.cs`):**
  - Added `NaturalPropertyComparer` and `DataGridSortHelper` across all tables so formatted sizes (`2.70 GB` vs `702.4 MB` vs `166.6 MB`) sort strictly numerically by `Bytes` (`SortMemberPath = "Bytes"`), SMART columns sort numerically (`DiskNumber`, `SizeBytes`, `RemainingHealthPercent`, `TemperatureC`, `PowerOnHours`, `ErrorCount`), and Arabic/English categories & names strip leading decorative emojis (`⚡`, `🔒`, `🎨`, `🛠`, `✔`) before culture-aware alphabetical comparison.
  - Eliminated WPF DataGrid edit-mode sort locking and the empty ghost bottom row by setting `CanUserAddRows="False"` globally in `McDataGrid` and implementing `INotifyPropertyChanged` on `CleanupCategory`.
  - Upgraded `DataGridColumnHeader` in `App.xaml` with clear Accent-colored sort direction indicators (`▲` / `▼`) and hover feedback.
- **Automated Coverage:** Added 8 new sorting regression tests in `SecurityAndEngineTests.cs` (total: 138 xUnit tests).

## v9.9.5 — Laptop & High-DPI Screen Auto-Fit + WindowChrome Maximize Fix (2026-12-20)

- **Fixed Clipped Title Bar & Caption Buttons on Laptop Screens (`MainWindow.xaml`, `MainWindow.xaml.cs`, `SystemEngine.cs`):**
  - Replaced oversized fixed startup size (`1340×850`, `MinHeight=680`) that caused negative `Top`/`Left` positioning on `1366×768` and `1920×1080 @ 150% DPI` (`1280×672` logical) laptop displays with DPI-aware `ComputeFittedWindowBounds` + Win32 `MonitorFromWindow`/`GetMonitorInfo` WorkArea clamping.
  - Added exact Win10/11 `WindowChrome` maximized frame inset compensation (`UpdateMaximizedChromeInset` via `SM_CXSIZEFRAME + SM_CXPADDEDBORDER`) so maximizing never clips the top title bar or Minimize/Maximize/Close buttons.
  - Rebuilt the Title Bar as a 3-column non-overlapping grid (`Brand | Telemetry + Ctrl+K | Caption Buttons`) with responsive sidebar width (`SidebarCol`) and adaptive telemetry visibility on narrow displays, and moved the segmented SubTabBar cleanly below the page title.
- **Winget Catalog Laptop Fit (`WingetCatalogWindow.xaml/.cs`):** Applied WorkArea clamping and lower minimum dimensions (`780×480`) so the catalog window fits cleanly on compact laptops.
- **Automated Coverage:** Added 6 laptop/high-DPI resolution tests in `SecurityAndEngineTests.cs` (total: 130 xUnit tests).

## v9.9.4 — Seamless Auto-Winget Install + Automatic Store/Browser Redirect (2026-12-17)

- **MSIX/APPX Signature Verification Fix (`Services/WingetBootstrapService.cs`):** Removed the PE-oriented `WinVerifyTrust` call on `.msixbundle`/`.appx` files that could falsely reject Microsoft's signed App Installer bundle on fresh laptops, relying on reparse-point checks + PowerShell AppX SIP `Get-AuthenticodeSignature` (`Status == Valid` and `O=Microsoft Corporation`) + kernel-enforced `Add-AppxPackage`. Added `cdn.winget.microsoft.com` to the download host allowlist.
- **Automatic Redirect to Microsoft Store / Direct Download (`WingetBootstrapService.cs`):** Added non-elevated `explorer.exe` redirect helpers (`OpenMicrosoftStoreAppInstaller` -> `ms-windows-store://pdp/?productid=9NBLGGH4NNS1` and `OpenOfficialWingetDownloadInBrowser` -> `https://aka.ms/getwinget`) with a strict 3-URI allowlist (`IsAllowedRedirectTarget`).
- **Full Coverage in Winget Catalog & Apps Tab (`WingetCatalogWindow.xaml/.cs`, `MainWindow.SystemManage.cs`):** Added a live missing-Winget banner inside `WingetCatalogWindow` with 1-click **⬇ Auto-Install Winget**, **🛍 Microsoft Store**, and **🌐 Direct Download** buttons; wired `InstallWingetTargetAsync` (Install Selected & double-click) to auto-install Winget; and automatically offer immediate Store/Browser redirect whenever in-app installation is blocked or declined.
- **Automated Coverage:** Added 8 new xUnit tests (total: 124 xUnit tests).

## v9.9.3 — Automatic Microsoft-Signed Winget Bootstrap & Fresh-Laptop Repair (2026-12-17)

- **Automatic Winget Detection, Repair & Installation (`Services/WingetBootstrapService.cs`):**
  - Detects OS compatibility (`Windows 10 1809+ / Build 17763+`) and clearly reports unsupported legacy Windows builds.
  - **Tier 1 (Instant Offline Registration):** Silently runs `Add-AppxPackage -RegisterByFamilyName` + `AppxManifest.xml` re-registration on fresh laptops/profiles where App Installer is already provisioned.
  - **Tier 2 (Air-Gapped USB Bundle):** Automatically detects `Microsoft.DesktopAppInstaller*.msixbundle` + `.appx` dependencies inside `.\WingetOffline` or `.\PortableData\WingetOffline` (reparse-point checked) for offline field installs.
  - **Tier 3 (Verified Official Microsoft Download):** Downloads Microsoft's official `Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle` (and x64 `DesktopAppInstaller_Dependencies.zip` / `VCLibs` if needed) with per-hop HTTPS host allowlisting, 250 MB cap, Zip-Slip protection, admin-only `%ProgramData%\MouAlaCare\Protected` staging, and dual `WinVerifyTrust` + `O=Microsoft Corporation` Authenticode signature checks.
- **Registry Package-Root Discovery (`SystemEngine.ProcessRunner.cs`):** Enhanced `FindPackagedWingetExe` with read-only AppModel Registry lookup so packaged `winget.exe` is resolved cleanly even when `C:\Program Files\WindowsApps` denies `ListDirectory`.
- **Seamless UI Integration (`MainWindow.SystemManage.cs`, `WingetCatalogWindow.xaml.cs`):** Added a live Fluent Winget status banner with 1-click **⬇ Auto-Install / Repair Winget** and automatic pre-flight checks across all Winget buttons and the 109-app catalog.
- **Expanded xUnit Coverage:** Added 27 new security & compatibility tests for `WingetBootstrapService` (total: 116 xUnit tests).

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


# MouAla Care 11.0.0 (IT Pro — Lean & Hardened Edition)

[![Build & Release](https://github.com/alaaqady/MouAla-Care/actions/workflows/ci-release.yml/badge.svg)](https://github.com/alaaqady/MouAla-Care/actions/workflows/ci-release.yml)
[![.NET 10 LTS](https://img.shields.io/badge/.NET-10.0%20LTS-512BD4)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0078D6)]()
[![UI: Windows 11 Fluent](https://img.shields.io/badge/UI-Windows%2011%20Fluent%20WPF-0078D4)]()
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

**MouAla Care** is a lean, portable, single-file C# WPF desktop utility built on **.NET 10 LTS** with a modern **Windows 11 Fluent UI** for IT engineers and system administrators. It combines live hardware telemetry, a circular health score ring, hardened NVMe/SATA SMART disk monitoring, network & DNS management, Windows security auditing, printer & scanner tools, live DISM/SFC repair, a categorized Winget app catalog, offline reversible Windows tweaks (WinUtil style), and USB Portable Mode (`portable.flag`) — with **zero outbound telemetry or VPN attack surface**, full **English & Arabic (RTL)** support, and Mica-inspired Dark/Light themes.

**MouAla Care** أداة صيانة ودعم فني محمولة بملف تنفيذي واحد مبنية بـ **C# WPF (.NET 10 LTS)** بواجهة **Windows 11 Fluent** عصرية، تجمع فحص الهاردوير وحلقة مؤشر الصحة وأقراص SMART، إدارة الشبكة وDNS، فحص الأمان والاختراق، إدارة الطابعات والسكانر، الإصلاح الحي (DISM/SFC)، كتالوج برامج Winget، تحسينات ويندوز القابلة للتراجع بأسلوب WinUtil، ووضع الفلاشة المحمول (`portable.flag`) — **بدون أي اتصالات خارجية أو وحدة VPN** لتقليل سطح الهجوم، وبدعم كامل للعربية (RTL) والإنجليزية والوضعين الداكن والفاتح.

---

## Key Features / أبرز الميزات

* **Windows 11 Fluent UI (Pure WPF):** Mica-inspired Dark/Light themes with 4 WCAG-tuned accent colors, native DWM rounded corners, NavigationView sidebar with active accent pill, segmented sub-tabs, slim scrollbars, quick command palette (`Ctrl+K`), and a collapsible **Session Activity Log Drawer** (Copy & Clear).
* **Home & Health Dashboard + Printable HTML Reports:** Vector circular **PC Health Score Ring**, real-time CPU, RAM, System Drive, and GPU telemetry cards (never fabricates unavailable sensors), PC Identity banner (Hostname, Domain/Workgroup, MAC, IP), and self-contained bilingual **HTML System & Client Work Reports** (browser-free).
* **Printers & Scanner Hub:** Smart **Windows Fax & Scan** launcher (with Windows 11 optional feature installer or WIA fallback), Print Spooler queue cleaner (reparse-point safe), printer sharing/unsharing, default printer selection, and test-page printing.
* **Network & Security Audit:** Physical adapter switcher, fast DNS presets (**Cloudflare**, **Google**, **Quad9**, **Family Safe 1.1.1.3**, **AdBlock AdGuard**, **DHCP**), TCP port tester (`80`/`443`/`445`/`3389`/`9100`), Local Administrators WMI audit, native `wevtutil` Security Event Log triage (`4625`, `4720`, `4732`), and active `ESTABLISHED` connections viewer with critical-process termination guards.
* **Live Visual Repair, Smart Cleanup & Hardened SMART:**
  * Real-time **DISM /RestoreHealth** & **SFC /scannow** progress console, System Restore Points manager, and 30-day BSOD/Minidump analyzer with CSV export.
  * Strict allowlisted **Smart Cleanup** preserving files newer than 24 hours without crossing reparse points.
  * 3-tier HVCI-compatible **SMART Disk Health** (Direct NVMe IOCTL Log Page `0x02`, SATA ATAPI WMI with WD/SanDisk attr `230`, and Storage Reliability Counters), **Raw SMART Test**, and per-drive TRIM/Defrag optimization.
* **Chris Titus (WinUtil) Offline Tweaks:** 23 reversible Windows 10/11 tweaks across 4 categories with Desktop / Laptop / Privacy presets, live state detection, automatic service startup backup, and full **Undo**.
* **Drivers & Curated Winget Catalog:** Dedicated **9-tab Winget App Catalog** (`★ All` + 8 categories, **129 curated apps**) with **Top 15 IT Picks**, Post-Format Essentials, smart exit-code handling (`-1978335189`/`-1978335135` up-to-date and `-1978335107` user-scope retry via `runas /trustlevel:0x20000` with verified executable path), protected JSON import staging & export, **automatic Microsoft-signed Winget installer/repair** (offline `RegisterByFamilyName`, local `WingetOffline\` USB bundle, or verified Microsoft online download + x64 dependencies for fresh laptops & LTSC), WHQL driver check, and `pnputil` driver backup.
* **License, Settings & USB Portable Mode (`portable.flag`):** Disk-free Windows product key activation (`cscript`/`slmgr.vbs`), local Windows & Office (`OSPP`) diagnostics, BIOS OEM key viewer, Private/Domain-scoped RDP toggle, validated NetBIOS PC rename, Coffee Awake (`Ctrl+K`), and 1-click **USB Portable Mode** keeping `settings.json`, `error.log`, and reports inside `.\PortableData` beside `MouAla_Care.exe`.

---

## Requirements / متطلبات التشغيل

* **OS:** Windows 10 (1809+) or Windows 11 (64-bit / `win-x64`).
* **Runtime:** None required for the published single-file `MouAla_Care.exe` (self-contained `.NET 10 LTS`).
* **Privileges:** Runs as a single elevated executable (`requireAdministrator`) for full direct access to SMART IOCTL, DISM/SFC, Security Event Log, Print Spooler, Firewall, and Registry operations.

---

## Download & Verify / التحميل والتحقق

Download `MouAla_Care.exe` and `SHA256SUMS.txt` from the **[Releases](https://github.com/alaaqady/MouAla-Care/releases)** page and verify the checksum in PowerShell:

```powershell
Get-FileHash .\MouAla_Care.exe -Algorithm SHA256
Get-Content .\SHA256SUMS.txt
```

To use **USB Portable Mode**, place an empty `portable.flag` file beside `MouAla_Care.exe` (or toggle **🎒 Portable Mode** inside *License & Settings → Settings*).

---

## Build & Test from Source / البناء والاختبار من الكود المصدري

Requires **[.NET 10 LTS SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)** on Windows 10/11 x64.

**1-Click Build (Recommended):** Double-click **`1_CLICK_TEST_AND_BUILD.bat`** at the repository root to clean caches, restore NuGet packages, run all **186 xUnit tests**, publish `MouAla_Care.exe`, and copy it to `%USERPROFILE%\Desktop\MouAla_Care`.

**Manual CLI Build:**
```powershell
python MouAla_Care_v9.0	ools\validate_source.py
dotnet restore MouAlaCare.sln
dotnet test MouAlaCare.sln -c Release --no-restore
Set-ExecutionPolicy -Scope Process Bypass
.\MouAla_Care_v9.0\BUILD_RELEASE.ps1 -Configuration Release
```

---

## Project Structure

```text
MouAla-Care/
├── .github/workflows/ci-release.yml   # Automated CI validation, xUnit tests & GitHub Release pipeline
├── .gitattributes                     # Cross-platform line-ending policy
├── .gitignore                         # Ignores build outputs and local PortableData/portable.flag
├── 1_CLICK_TEST_AND_BUILD.bat         # Windows 1-click clean, test & single-file EXE build script
├── global.json                        # .NET 10 SDK version policy
├── MouAlaCare.sln                     # Solution linking MouAlaCare + MouAlaCare.Tests
├── MouAla_Care_v9.0/                  # WPF Application (.NET 10 LTS, win-x64, single-file EXE)
│   ├── Controls/                      # Custom WPF controls (Circular Health Ring)
│   ├── Models/                        # Data models (AppModels.cs)
│   ├── Services/                      # Modular engines (System, Hardware, Cleanup, Reports, ProcessRunner, Tweaks, Maintenance, SecurityAudit, ItEngineer)
│   ├── tools/validate_source.py       # Structural, XML, BOM, control-char, C# syntax & regression validator
│   └── BUILD_RELEASE.ps1              # Official Windows build & SHA-256 script
└── MouAlaCare.Tests/                  # 186 xUnit automated security & engine tests
```

---

## Security & License

* Security architecture, hardening controls, and vulnerability reporting are documented in [SECURITY.md](SECURITY.md).
* Released under the [MIT License](LICENSE).

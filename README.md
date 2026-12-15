# MouAla Care 9.8.1 (IT Pro)

[![Build & Release](https://github.com/alaaqady/MouAla-Care/actions/workflows/ci-release.yml/badge.svg)](https://github.com/alaaqady/MouAla-Care/actions/workflows/ci-release.yml)
[![.NET 10 LTS](https://img.shields.io/badge/.NET-10.0%20LTS-512BD4)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0078D6)]()
[![License: GPL-3.0](https://img.shields.io/badge/License-GPL--3.0-blue.svg)](LICENSE)

**MouAla Care** is a portable, single-file C# WPF desktop utility built on **.NET 10 LTS** for IT engineers, system administrators, and power users. It combines live hardware diagnostics, hardened NVMe/SATA SMART monitoring, network & VPN management (Cloudflare WARP, WireGuard / Proton VPN `.conf`, Windows VPN), printer & scanner tools, Windows security auditing, DISM/SFC live repair, a categorized Winget app catalog, and offline reversible Windows tweaks (WinUtil style) — with full **English & Arabic (RTL)** support and Dark/Light themes.

**MouAla Care** أداة صيانة ودعم فني محمولة بملف تنفيذي واحد مبنية بـ **C# WPF (.NET 10 LTS)**، تجمع فحص الهاردوير وأقراص SMART، مركز الـ VPN الموثوق (Cloudflare WARP و WireGuard المتوافق مع ملفات Proton VPN المجانية و VPN ويندوز)، إدارة الطابعات والسكانر، فحص الشبكة والأمان، الإصلاح الحي (DISM/SFC)، كتالوج برامج Winget، وتحسينات ويندوز القابلة للتراجع بأسلوب WinUtil — بدعم كامل للعربية (RTL) والإنجليزية والوضعين الداكن والفاتح.

---

## Key Features / أبرز الميزات

* **System Overview & Printable HTML Reports:** Real-time CPU, RAM, System Drive, and GPU telemetry (never fabricates unavailable sensors), dynamic color-coded status bars, and self-contained bilingual **HTML System Reports** (browser-free generation).
* **Trusted VPN Hub & Country Changer (`Network & Security → VPN Hub`):**
  * Live **Public IP, Country Flag, City, ISP & Active VPN Adapter** inspector.
  * **Instant Free Country Servers & 1-Click Auto-Connect (VPN Gate — University of Tsukuba):** Live country picker (🇺🇸 USA, 🇫🇷 France, 🇨🇦 Canada, 🇬🇧 UK, 🇩🇪 Germany, 🇳🇱 Netherlands, 🇯🇵 Japan, 🇰🇷 Korea) with **⚡ Auto-Connect Best** (automatically retries top fast servers for the selected country until connected), direct Windows built-in L2TP/IPsec (`rasdial.exe`), sanitized `.ovpn` export, and clear volunteer-server privacy notice.
  * **WireGuard Tunnel Manager with Auto Country Flags:** Compatible with **Proton VPN Free** & **Windscribe Free `.conf`** exports — strictly blocks `PreUp`/`PostUp`/`PreDown`/`PostDown` command hooks for elevated safety.
  * **Emergency 1-Click Kill All VPNs & Restore Company/Direct Net:** Cleanly disconnects WARP, WireGuard, VPN Gate & Windows VPNs, closes running VPN apps, resets only public DNS presets (preserving corporate internal AD DNS), and flushes/re-registers DNS.
  * **Official Apps & Windows VPN:** 1-click **Cloudflare WARP** (local encryption), **Proton VPN** launcher/installer, and corporate Windows VPN (`rasdial.exe`) profiles.
* **Network & Security Audit:** Adapter switcher (`Switch to Selected Adapter`), fast DNS presets (**Cloudflare**, **Google**, **Quad9**, **Family Safe 1.1.1.3**, **AdBlock AdGuard**, **DHCP**), TCP port tester, Local Administrators audit, Security Event Log triage (`4625`, `4720`, `4732`), and active `ESTABLISHED` connections viewer.
* **Hardened SMART Disk Health (HVCI-Compatible):** 3-tier telemetry (Direct NVMe IOCTL Log Page `0x02`, SATA ATAPI WMI, and Storage Reliability Counters) with strict signal validation, `Source` column, **Raw SMART Test** diagnostics, and per-drive TRIM / Defrag optimization.
* **Chris Titus (WinUtil) Offline Tweaks:** 23 reversible Windows 10/11 tweaks across 4 categories with Desktop / Laptop / Privacy presets, async live state detection, automatic service startup backup, and full **Undo**.
* **Winget Package Manager & Curated Catalog:** 114 curated apps across 8 categories with 1-click Post-Format essentials, live Winget search, direct installation via `ArgumentList` (no `cmd.exe`), and JSON import/export.
* **Printers & Scanner Tools:** smart **Windows Fax & Scan** launcher (with 1-click Windows 11 optional feature installer or WIA fallback), spooler queue cleaner, and printer sharing/default/test-page controls.
* **Live Visual Repair & Diagnostics:** Real-time `DISM` & `SFC` progress console, System Restore Points manager, and 30-day BSOD/Crash & Minidump analyzer with CSV export.

---

## Requirements / متطلبات التشغيل

* **OS:** Windows 10 (1809+) or Windows 11 (64-bit / `win-x64`)
* **Runtime:** None required for the published single-file `MouAla_Care.exe` (self-contained `.NET 10 LTS`)
* **Privileges:** Current release requests Administrator elevation (`requireAdministrator`) for system repair, SMART IOCTL, WireGuard tunnel services, firewall, and registry operations.

---

## Download & Verify / التحميل والتحقق

Download the latest `MouAla_Care.exe` and `SHA256SUMS.txt` from the **[Releases](https://github.com/alaaqady/MouAla-Care/releases)** page.

Verify the file hash in PowerShell before running:
```powershell
Get-FileHash .\MouAla_Care.exe -Algorithm SHA256
```

---

## Build from Source / البناء من الكود المصدري

Requires **[.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)** on Windows 10/11 x64:

```powershell
# 1. Run structural checks and unit tests
python MouAla_Care_v9.0\tools\validate_source.py
dotnet test MouAlaCare.sln -c Release

# 2. Build & publish self-contained single-file EXE with SHA-256 hash
Set-ExecutionPolicy -Scope Process Bypass
.\MouAla_Care_v9.0\BUILD_RELEASE.ps1
```

The standalone executable will be generated at `MouAla_Care_v9.0\artifacts\publish\MouAla_Care.exe`.

---

## Project Structure

```text
MouAla-Care/
├── .github/workflows/ci-release.yml   # Automated CI test & GitHub Release pipeline
├── MouAlaCare.sln                     # Solution linking App + Unit Tests
├── MouAla_Care_v9.0/                  # WPF Application (.NET 10 LTS, win-x64)
│   ├── Controls/                      # Custom WPF controls (HealthThermometer)
│   ├── Models/                        # Data models (AppModels.cs)
│   ├── Services/                      # Modular engines (System, Hardware, Cleanup, Reports, ProcessRunner, VpnEngine, Tweaks, Maintenance, SecurityAudit, ItEngineer)
│   ├── tools/validate_source.py       # Dependency-free XML/XAML/encoding validator
│   └── BUILD_RELEASE.ps1              # Official Windows build & SHA-256 script
└── MouAlaCare.Tests/                  # xUnit automated unit tests
```

---

## Security & License

* Security architecture, hardening details, and vulnerability reporting are documented in [SECURITY.md](SECURITY.md).
* Copyright (C) 2026 Alaa Alkady. Released under the [GNU GPL-3.0 License](LICENSE) (see [NOTICE](NOTICE)).

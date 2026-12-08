# Changelog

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

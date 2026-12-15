<p align="center">
  <a href="README.md">Português (Brasil)</a> • <strong>English</strong> • <a href="README.es.md">Español</a>
</p>

<p align="center">
  <img src="assets/logo.png" alt="DLD Disk Logo" width="128" height="128" />
</p>

<h1 align="center">DLD Disk — <em>Don't Let Die Disk</em></h1>

<p align="center">
  <strong>Ultra-lightweight Windows 10/11 desktop widget that monitors live disk activity, free space, and real SMART/NVMe health (including <em>Available Spare</em>) before your SSD locks into <em>Read-Only</em> mode.</strong>
</p>

<p align="center">
  <img alt="Platform" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20(x64)-0F172A?style=flat-square&logo=windows" />
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8.0%20WPF-34D399?style=flat-square" />
  <img alt="License" src="https://img.shields.io/badge/License-MIT-1E293B?style=flat-square" />
  <img alt="Offline" src="https://img.shields.io/badge/Privacy-100%25%20Offline-059669?style=flat-square" />
</p>

---

## Why DLD Disk Exists

Modern NVMe and SATA SSDs can silently exhaust their **spare blocks (*Available Spare*)** and suddenly lock into **Read-Only mode** without any early warning from Windows. Even when a drive is already degraded or Read-Only, Windows' built-in storage status (`MSFT_PhysicalDisk`) frequently continues reporting **`Healthy / OK`**.

**DLD Disk** (*Don't Let Die Disk*) solves this with a compact, low-overhead desktop widget that reads real hardware SMART/NVMe logs directly via Win32 APIs and alerts you early.

---

## Screenshots

<p align="center">
  <img src="assets/screenshots/DLD_Disk_Widget.png" alt="DLD Disk Floating Widget" width="320" />
</p>

| Disk Health | Optimizer (Longevity) |
| :---: | :---: |
| ![Disk Health](assets/screenshots/DLD_Disk_Aba1.png) | ![Optimizer](assets/screenshots/DLD_Disk_Aba2.png) |
| **Settings** | **About** |
| ![Settings](assets/screenshots/DLD_Disk_Aba3.png) | ![About](assets/screenshots/DLD_Disk_Aba4.png) |

---

## Key Features

- **Compact, elegant & repositionable widget:** docks to the top-right corner by default, supports free dragging, corner/monitor presets, position locking, **13 visual themes** (Dark, Light, Windows, Carbon & Red, Graphite & Amber, Gamer Pink, White & Pink, Black & Green, Vice City Neon, and more), adjustable opacity (40%–100%), desktop-bottom pinning, and **click-through mode** for gaming or focused work.
- **Minimal RAM & CPU footprint:** native C#/.NET 8 WPF + Win32 P/Invoke (`DeviceIoControl` and `Pdh.dll`). Live disk activity updates every 1.5s without Administrator privileges; free space every 30s; **SMART/NVMe health runs only at startup, once per hour (opt-in), and on demand**.
- **Honest Composite Health (no false reassurance):** combines NVMe `PercentageUsed`, `AvailableSpare` vs `AvailableSpareThreshold`, `MediaErrors`, and `CriticalWarning` (including Read-Only); on SATA checks SSD wear plus reallocated, pending, and uncorrectable sectors. When direct SMART is inaccessible, it transparently shows **`N/A`** — never a fake `100%`.
- **Media Error Trend & Read-Only NTFS Integrity Check:** tracks whether historical NVMe media errors are stable or rising over time, and offers an on-demand online `chkdsk /scan` (no reboot, read-only) directly from the Disk Health tab.
- **100% Opt-In Reversible SSD Longevity Optimizer:** TRIM scheduling, Hibernation (`hiberfil.sys`), NTFS Last Access timestamp, instant secondary-SSD Search exclusion (`ISearchCrawlScopeManager`, protecting `C:`), and SysMain — every tweak saves the original Windows value first for 1-click revert.
- **Multi-language live switching (8 languages):** Português (Brasil), English, Español, Français, Italiano, Deutsch, 日本語, and Русский (auto-follows Windows or switches instantly in Settings).
- **100% offline & zero telemetry:** no network traffic, no ads, no personal data collected.

---

## Installation

### Option 1 — GitHub Releases (Portable ZIP — Free)
1. Download `DLD-Disk-*-win-x64-portable.zip` from the [Releases](https://github.com/gusavior/DLD_Disk/releases) page (self-contained — no separate .NET install needed).
2. Extract to a permanent folder (on multi-user PCs, prefer a protected folder such as `C:\Program Files\DLD_Disk` if enabling the hourly scheduled task) and run `DLD.Widget.exe`.
3. Click **Enable** on the widget banner (or **Settings → Enable 1h Auto-Monitoring**) to authorize hardware SMART/NVMe reads.

### Option 2 — Microsoft Store
You can also download and install **DLD Disk** for free directly from the **Microsoft Store** on Windows 10/11 (1-click install and automatic updates) — just search for **`DLD Disk`** in the Store.

### Build from Source

Prerequisites: Windows 10/11 (x64) and [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
git clone https://github.com/gusavior/DLD_Disk.git
cd DLD_Disk
dotnet test DLD_Disk.sln
powershell -NoProfile -ExecutionPolicy Bypass -File packaging\build-release.ps1 -Version 1.3.0
```

---

## Support the Project (Ko-fi & LivePix)

**DLD Disk** is free, ad-free, and open-source under the MIT License, maintained independently. If it helped protect your SSDs and data, consider supporting development via the cards below:

<p align="center">
  <a href="https://ko-fi.com/gusame" target="_blank">
    <img src="assets/cards/apoio-kofi.png" alt="Support on Ko-fi (Worldwide)" width="270" />
  </a>
  &nbsp;
  <a href="https://livepix.gg/gusame" target="_blank">
    <img src="assets/cards/apoio-unico.png" alt="One-Time Support — LivePix (Brazil)" width="270" />
  </a>
  &nbsp;
  <a href="https://livepix.gg/gusame/assinatura" target="_blank">
    <img src="assets/cards/apoio-mensal.png" alt="Monthly Support — LivePix (Brazil)" width="270" />
  </a>
</p>

- **Worldwide Support (Ko-fi):** https://ko-fi.com/gusame
- **One-time support (LivePix — Brazil):** https://livepix.gg/gusame
- **Monthly subscription (LivePix — Brazil):** https://livepix.gg/gusame/assinatura

---

## License

Licensed under the **MIT License**. See [LICENSE](LICENSE) and [PRIVACY.md](PRIVACY.md).

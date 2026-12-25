<p align="center">
  <img src="src/NothingX.App/Assets/app.png" alt="Nothing X for Windows Icon" width="112" />
</p>

<h1 align="center">Nothing X for Windows (Unofficial)</h1>

<p align="center">
  A modern, Nothing OS–styled Windows 10/11 desktop companion for <strong>Nothing</strong> and <strong>CMF by Nothing</strong> audio devices — built in <strong>C# / .NET 10</strong> with native <strong>WinRT Bluetooth Classic RFCOMM</strong>, <strong>WebView2</strong>, frameless window controls, live auto-detection, and both <strong>Portable</strong> &amp; <strong>NSIS Standalone Installer</strong> builds.
</p>

<p align="center">
  <img alt="Version" src="https://img.shields.io/badge/version-v1.3.1-d71921?style=flat-square" />
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20(x64)-16161a?style=flat-square" />
  <img alt="Framework" src="https://img.shields.io/badge/.NET-10.0-16161a?style=flat-square" />
  <img alt="License" src="https://img.shields.io/badge/license-AGPL--3.0-16161a?style=flat-square" />
</p>

<p align="center">
  <a href="https://damian-hijack.github.io/nothing-x-windows/"><strong>Live UI Preview</strong></a> ·
  <a href="https://damian-hijack.github.io/nothing-x-windows/tray-preview.html"><strong>System Tray Preview</strong></a> ·
  <a href="https://github.com/Damian-hijack/nothing-x-windows/releases/latest"><strong>Download v1.3.1</strong></a> ·
  <a href="#supported-devices"><strong>Supported Devices (20)</strong></a> ·
  <a href="#build--run"><strong>Build Instructions</strong></a>
</p>

> **Disclaimer:** Unofficial community companion app — not affiliated with, sponsored by, or endorsed by Nothing Technology Limited.

---

## Preview

Interactive browser previews built from the real UI assets with sample telemetry (no live Bluetooth required):

- **[Open Live Desktop UI Preview](https://damian-hijack.github.io/nothing-x-windows/)** *(toggle Obsidian Dark / Chalk Light, click `□` to test Maximize scaling, drag the EQ curve, or click **Switch** to swap between form factors)*
- **[Open Modern System Tray Flyout Preview](https://damian-hijack.github.io/nothing-x-windows/tray-preview.html)** *(Option 04 **Glass Bento Stack** — native frameless WPF floating islands, `v1.3.1`)*

| Obsidian Dark | Chalk Light |
| :---: | :---: |
| ![Nothing X for Windows — Dark Mode](docs/preview-dark.png) | ![Nothing X for Windows — Light Mode](docs/preview-light.png) |

<p align="center">
  <img src="docs/preview-tray.png" alt="Nothing X for Windows v1.3.1 — Glass Bento Stack System Tray Flyout (Dark & Light)" width="820" />
</p>

---

## Overview

**Nothing X for Windows** brings the core everyday controls from the Nothing X Android app directly to your Windows 10/11 PC in a single-screen, zero-scroll desktop cockpit inspired by **Nothing OS**.

- **Live Bluetooth Only:** Automatically scans paired Windows Bluetooth devices, detects the connected Nothing/CMF model via `0xC01C` Model ID priority, and keeps controls synchronized over native WinRT `StreamSocket` RFCOMM SPP (no demo/mock fallback in the desktop executable).
- **Windows-First Feature Scope:** Features that do not work reliably on stock Windows — LDAC/LHDC codec switching, ear-tip fit test, gesture write-back, firmware OTA, Mimi calibration wizard, ChatGPT hooks, and CMF Watch BLE sync — are intentionally omitted so every control in the app corresponds to a working Windows SPP feature.
- **Offline Typography & Custom Artwork:** Bundles the **Doto** circular dot-matrix font (by Oliver Lalan, **SIL OFL 1.1**, `Doto-Bold.woff2`) and dual-theme transparent Glyph Matrix hero renders (`cmf_buds`, `nothing_ear`, `headphone`, `open_ear`, `neckband`) with zero external CDN dependencies.

---

## Features

### Audio & Device Controls
- **Battery Telemetry:** Real-time Left, Right, Case, or single Over-Ear/Neckband (`0x06`) percentages, charging states, closed-case single-bud inference, and dynamic System Tray battery-dot icon.
- **Noise Control:** Switch between **Off**, **Transparency**, and **ANC** (`Low`, `Mid`, `High`, `Adaptive`), plus **Personalized ANC** (`0xF011`) on supported models.
- **Equalizer Studio:**
  - Classic Nothing & CMF Listening Modes (`B184` no-Dirac guard so CMF Buds 2 Plus defaults to `Balanced` / `Pop` instead of Dirac Opteo).
  - Interactive drag-on-canvas **3-band Custom EQ** (`0xF041`, IEEE-754 LE `float32`).
  - **8-band Advanced Parametric EQ** (`0xF050`) on supported flagships.
- **Acoustics & Spatial Audio:** **Ultra Bass / Bass Enhance** (`5-step` & `3-stage`) and **Spatial Audio** (`Off`, `Fixed`, `Head Tracked` where supported).
- **Device Preferences:** In-Ear Detection, **Low Latency Mode** (remembered per MAC on reconnect), **Find My Device** chirp (`0xF002`), Case LED (`B181`), Super Mic (`B173`), Call Transparency, Long Power Mode, and Personal Sound Profile toggle (shown only when a saved profile exists on the earbuds).
- **Controls & Smart Dial:** Read-only current mapping grid (`0xC018`), including CMF Buds Pro 2 Charging Case Smart Dial actions.

### Dual Connection & Busy-Channel Recovery
- Verified wire protocol for **Dual Connection** (`0xC027` / `0x4027` / `0xF01A` / `0xE006`) and paginated **Multipoint Host Switching** (`0xC028 [offset]` / `0x4028` / `0xF01B` / `0xE00E`).
- Hardened WinRT RFCOMM connector with serialized `ConnectWithTransportAsync` locking, direct `RfcommDeviceService.GetDeviceSelector` discovery, `10s` connect timeout, `ProtectionLevel` fallback, `1.8s` teardown delay on `0x80072740` (`WSAEADDRINUSE`), and `6s → 10s → 15s → 20s → 30s` backoff with paused SDP scans.

### Modern Frameless Desktop Shell (`v1.3.1`)
- **Obsidian Dark & Chalk Light Themes:** Tuned for **WCAG AA/AAA** legibility across all muted text, borders, sliders, warning states, and diagnostics terminal output.
- **Embedded Window Controls:** Borderless `WindowChrome` shell with circular `— □ ×` buttons inside the pill header, drag-to-move titlebar with double-click maximize/restore, taskbar-safe maximize bounds (`WM_GETMINMAXINFO`), and Windows 11 corner switching (`DWMWCP_DONOTROUND` when maximized, `DWMWCP_ROUND` when restored).
- **Maximized & Widescreen Scaling:** Expands smoothly past the compact `1280px` cockpit cap on maximized windows and `1400px+` / `1680px+` monitors — enlarging hero renders, battery rings, toggles, and the EQ canvas, and expanding the gesture grid to **4–5 columns**.
- **Glass Bento Stack System Tray Flyout (`v1.3.1`, Option 04):** Replaces the legacy WinForms context menu with detached translucent floating WPF islands (`TrayPopupWindow.xaml`) — pill header, 3 split battery bar cards (`L / C / R` or single `0x06` over-ear/neckband), `ANC + EQ` cycler island, native sliding toggle switches (`Low Latency`, `In-Ear Detection`, `Spatial Audio`, `Dual Connection`), floating `Open Nothing X / Ring / Quit` footer pill, offline **`Doto Black Rounded`** dot-matrix typography, live Dark/Light theme syncing, Per-Monitor DPI cursor placement, and cached status-dot tray icons (red = connected, amber = ≤20% battery).
- **Switch / Paired Hub:** Connection scanner attached directly to the **Switch** button (no cluttered Hub tab).
- **Autostart & Tray Minimize:** Closes cleanly to the notification area with per-user `HKCU\...\Run\NothingXForWindows` autostart (off by default) and `--minimized` launch support.
- **SPP Diagnostics Console:** Live timestamped `OPEN / AUTH / TX / RX / ACK / PUSH / WARN / CLOSE` log with copy/clear controls and raw hex payloads.

---

## Supported Devices

20 built-in profiles in [`DeviceCatalog.cs`](src/NothingX.Core/Devices/DeviceCatalog.cs), resolved in priority order: **1) `0xC01C` Model ID**, **2) serial prefix** (e.g., `M3`), **3) serial SKU offset `[4..6]`**, **4) longest Bluetooth device name match**.

### Nothing Audio (11)
| Model | Code(s) | Form Factor | Status |
|---|---|---|---|
| Nothing Ear (1) | `B181` | In-Ear TWS | Community-verified |
| Nothing Ear (stick) | `B157` | Half In-Ear TWS | Community-verified |
| Nothing Ear (2) | `B155` | In-Ear TWS | Hardware-verified |
| Nothing Ear | `B171` | In-Ear TWS | Community-verified |
| Nothing Ear (a) | `B162` | In-Ear TWS | Hardware-verified |
| Nothing Ear (open) | `B174` | Open-Ear | Community-derived |
| Nothing Ear (3) | `B173` | In-Ear TWS | Hardware-verified |
| Nothing Ear (3a) | `B189` | In-Ear TWS | Hardware-verified (nadamas) |
| Nothing Headphone (1) | `B170` | Over-Ear | Partially verified |
| Nothing Headphone (a) | `B192` | Over-Ear | Community-derived |
| Nothing Headphone (1) Pro | `B186` | Over-Ear | Community-derived |

### CMF by Nothing (9)
| Model | Code(s) | Form Factor | Status |
|---|---|---|---|
| CMF Buds Pro | `B163` | In-Ear TWS | Community-verified |
| CMF Buds | `B168` | In-Ear TWS | Community-verified |
| CMF Neckband Pro | `B164` | Neckband | Community-verified |
| CMF Buds Pro 2 | `B172`, `B187` | In-Ear TWS | Hardware-verified (`B172` & `B187`) |
| CMF Buds 2 | `B179` | In-Ear TWS | Hardware-verified |
| CMF Buds 2 Plus | `B184` | In-Ear TWS | Hardware-verified (`BudsLink#14`) |
| CMF Buds 2a | `B185` | In-Ear TWS | Community-verified |
| CMF Headphone Pro | `B175` | Over-Ear | Partially verified |
| CMF Clip Pro | `B195` | Open-Ear | Community-derived |

> **Pluggable JSON Overrides:** Drop custom device JSON override files into `.\data\profiles\` (Portable) or `%LocalAppData%\NothingX\profiles\` (Installed) to tweak feature flags or add new model IDs without recompiling.

---

## Release Variants (`v1.3.1`)

| Variant | File | Runtime Needed | Data Location |
|---|---|---|---|
| **Portable (Self-Contained)** | `NothingX-Portable-win-x64.exe` / `.zip` | None (bundled) | `.\data\` beside the EXE |
| **Portable (Lite)** | `NothingX-Portable-win-x64-lite.zip` | .NET 10 Desktop Runtime (x64) | `.\data\` beside the EXE |
| **Standalone Installer (Self-Contained)** | `NothingX-Setup-win-x64.exe` | None (bundled) | `%LocalAppData%\NothingX\` |
| **Standalone Installer (Lite)** | `NothingX-Setup-win-x64-lite.exe` | .NET 10 Desktop Runtime (x64) | `%LocalAppData%\NothingX\` |

- The **per-user NSIS installer** ([`packaging/installer/NothingX.nsi`](packaging/installer/NothingX.nsi)) requires **no administrator UAC prompt**, installs to `%LocalAppData%\Programs\NothingX\`, creates Start Menu & optional Desktop shortcuts, writes `installed.mode`, registers Windows Add/Remove Programs (`Uninstall.exe`), stops any running tray instance on upgrade/uninstall, removes the autostart Run entry on uninstall, and preserves `%LocalAppData%\NothingX\`.
- Both variants require the **Microsoft Edge WebView2 Runtime** (preinstalled on Windows 11 and most updated Windows 10 PCs).
- If Dual Connection shows *SPP channel busy* (`0x80072740`), close the Nothing X app on your phone or any other Nothing/ear-tray app on the PC, then click **Connect**.

---

## Architecture

```text
nothing-x-windows/
├── src/
│   ├── NothingX.Core/               # Cross-platform protocol codec, CRC-16/ARC, session, catalog, bridge, settings
│   ├── NothingX.Bluetooth.Windows/  # Native WinRT StreamSocket RFCOMM transport & 0x80072740 recovery
│   ├── NothingX.App/                # .NET 10 WPF + WinForms Tray + WebView2 shell & embedded WebAssets
│   └── NothingX.Tests/              # xUnit test suite (38 tests covering CRC, payloads, dual-connect, locking)
├── packaging/installer/NothingX.nsi # Per-user NSIS 3.x standalone & lite installer script
├── scripts/build-windows.ps1        # Local Windows build & packaging script
├── .github/workflows/windows-build.yml # CI: Ubuntu tests + windows-latest builds
└── docs/index.html                  # Self-contained interactive UI preview (GitHub Pages)
```

---

## Build & Run

### Run Core Unit Tests (Linux, macOS, or Windows)
```bash
dotnet test src/NothingX.Tests/NothingX.Tests.csproj -c Release
```

### Build Portable & Standalone Installer (Windows, with NSIS installed)
```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-windows.ps1
```
Artifacts and `SHA256SUMS.txt` are written to `dist/windows/`. Pushing to `main` also triggers [`.github/workflows/windows-build.yml`](.github/workflows/windows-build.yml) to run tests on Ubuntu and compile all Windows artifacts on `windows-latest`.

### Launch Flags
- *(Default)* — **Portable Mode** (`.\data\` next to EXE), or **Installed Mode** (`%LocalAppData%\NothingX\`) when located under `Program Files`, `%LocalAppData%\Programs\NothingX\`, or accompanied by `installed.mode`
- `--installed` — Forces `%LocalAppData%\NothingX\` data storage
- `--portable` — Forces `.\data\` data storage beside the EXE
- `--minimized` — Launches silently to the Windows System Tray

---

## Open-Source Credits

| Project | License | What Was Integrated |
|---|---|---|
| [`radiance-project/ear-web`](https://github.com/radiance-project/ear-web) | AGPL-3.0 | `0x55 0x60 0x01` SPP command map, serialized `0xF0xx` write queue with 2s ACK timeout, IEEE-754 LE `float32` Custom & 8-band Advanced EQ, Ring/Dual/Spatial encoders & paginated `0xC028` host list |
| [`MR-1124/Nothing-Ear-PC`](https://github.com/MR-1124/Nothing-Ear-PC) | GPL/AGPL-3.0 | .NET 10 + WPF + WebView2 desktop shell, 20-model device catalog, `HKCU\...\Run` autostart, single-instance mutex, diagnostics log structure |
| [`Vadim-Karpenko/ear-tray`](https://github.com/Vadim-Karpenko/ear-tray) | Personal | WinRT `StreamSocket` RFCOMM path (avoids Winsock `WSAEADDRNOTAVAIL` rejections), dynamic battery-dot tray icon, per-MAC remembered Low Latency |
| [`maniacx/BudsLink`](https://github.com/maniacx/BudsLink) | GPL-3.0 | Live CMF Buds Pro 2 (`B187`) & Buds 2 Plus (`B184`) captures: `0xC01C` Model ID priority, 6-byte ANC payload, `0x55 0x00` no-CRC pushes, dual full/payload CRC-16/ARC verification, B184 no-Dirac guard, `0xE006` / `0xE00E` dual-connect events |
| [`ezvk/nadamas`](https://github.com/ezvk/nadamas) | MIT | Pluggable JSON model override files & read-only gesture mapping (`0xC018`) |
| [`DaanHessen/earctl`](https://github.com/DaanHessen/earctl) & [`Zyrecx/noctalia-plugins`](https://github.com/Zyrecx/noctalia-plugins) | AGPL-3.0 | `0x06` over-ear headphone battery reporting, `M3` Headphone (1) serial prefix, single-bud closed-case wear inference |

## License
Distributed under **AGPL-3.0** (see [`LICENSE`](LICENSE)). Bundled **Doto** font is licensed under **SIL OFL 1.1** (see [`Doto-OFL.txt`](src/NothingX.App/WebAssets/fonts/Doto-OFL.txt)).

<p align="center">
  <img src="src/NothingX.App/Assets/app.png" alt="Nothing X for Windows" width="104" />
</p>

<h1 align="center">Nothing X for Windows</h1>

<p align="center">
  A simple, unofficial Windows 10/11 app for your <strong>Nothing</strong> and <strong>CMF by Nothing</strong> earbuds and headphones.<br />
  Built with .NET 10, native Bluetooth RFCOMM, and WebView2 — styled after Nothing OS.
</p>

<p align="center">
  <a href="https://github.com/Damian-hijack/nothing-X-unofficial/releases/latest"><strong>Download v1.3.3</strong></a> ·
  <a href="https://damian-hijack.github.io/nothing-X-unofficial/"><strong>Try the Web Preview</strong></a> ·
  <a href="https://damian-hijack.github.io/nothing-X-unofficial/tray-preview.html"><strong>Tray Popup Preview</strong></a> ·
  <a href="#supported-devices"><strong>Supported Devices</strong></a>
</p>

> Just a heads-up: this is an unofficial community project and isn't affiliated with Nothing Technology Limited.

---

## What it looks like

I made this so I wouldn't have to keep grabbing my phone just to switch ANC, check battery levels, or toggle Low Latency while working on my PC. Everything sits on one screen with both Dark and Light modes, and the UI stretches nicely when you maximize the window.

*(The screenshots below are rendered from the real app UI using sample battery/device data so you can see how it looks on Windows 11 — you can also click around in the [live web preview](https://damian-hijack.github.io/nothing-X-unofficial/).)*

| Dark Mode | Light Mode |
| :---: | :---: |
| ![Nothing X for Windows in Dark Mode](docs/preview-dark.png) | ![Nothing X for Windows in Light Mode](docs/preview-light.png) |

### System tray popup

Right-click or left-click the tray icon next to the clock to check L/C/R battery, switch ANC modes, cycle your EQ preset, toggle Low Latency / In-Ear Detection / Spatial Audio / Dual Connection, or ring misplaced earbuds without opening the full window. The tiny dot on the tray icon turns red when connected and amber when battery drops to 20% or below.

| Dark Mode | Light Mode |
| :---: | :---: |
| ![System tray flyout in Dark Mode](docs/preview-tray-dark.png) | ![System tray flyout in Light Mode](docs/preview-tray-light.png) |

---

## What works on Windows

Every button in the app controls something that actually works over Bluetooth SPP on stock Windows. Features that don't work reliably on Windows (LDAC/LHDC codec switching, ear-tip fit test, gesture editing, firmware updates, Mimi setup wizard, ChatGPT triggers, and CMF Watch sync) were left out on purpose instead of showing dead toggles.

- **Automatic detection:** Scans your paired Windows Bluetooth devices and identifies your model automatically by its `0xC01C` Model ID.
- **Battery levels:** Left, Right, Case, or single Over-Ear / Neckband readings, charging status, and tray icon status dots.
- **Noise control:** Off, Transparency, and ANC (Low, Mid, High, Adaptive), plus Personalized ANC on models that support it.
- **Equalizer:** Nothing Classic presets, CMF Listening Modes (with a guard so CMF Buds 2 Plus doesn't wrongly show Dirac Opteo), a draggable 3-band Custom EQ, and 8-band Advanced EQ on supported models.
- **Sound & extras:** Ultra Bass / Bass Enhance, Spatial Audio (Off / Fixed / Head Tracked), In-Ear Detection, Low Latency Mode (remembered per device), Find My Device ring, Case LED (Ear 1), Super Mic (Ear 3), Call Transparency, Long Power Mode, and Personal Sound Profile toggle (only shown if your earbuds already have one saved).
- **Dual connection & multipoint:** Toggle Dual Connection on/off and view or switch paired hosts. If Windows reports *SPP channel busy* (`0x80072740`), it backs off cleanly instead of spamming reconnects — closing the Nothing X phone app usually frees the link right away.
- **Smart Dial & gestures:** Read-only view of your current tap, pinch, and Smart Dial mappings.
- **Desktop basics:** Frameless window with built-in minimize/maximize/close buttons, closes to the tray, optional launch on startup (off by default), dark/light mode, a connection switcher under **Switch**, and a live Bluetooth log tab when you need to troubleshoot.

---

## Downloads (v1.3.3)

Grab the latest build from the **[Releases page](https://github.com/Damian-hijack/nothing-X-unofficial/releases/latest)**:

| Build | File | Good if... | Settings saved in |
|---|---|---|---|
| **Portable** | `NothingX-Portable-win-x64.exe` / `.zip` | You want one file with zero install (bundles .NET 10) | `.\data\` beside the `.exe` |
| **Portable (Lite)** | `NothingX-Portable-win-x64-lite.zip` | You already have the .NET 10 Desktop Runtime (x64) | `.\data\` beside the `.exe` |
| **Installer** | `NothingX-Setup-win-x64.exe` | You want Start Menu / Desktop shortcuts & uninstall (no admin needed) | `%LocalAppData%\NothingX\` |
| **Installer (Lite)** | `NothingX-Setup-win-x64-lite.exe` | Smaller installer for PCs with .NET 10 Desktop Runtime (x64) | `%LocalAppData%\NothingX\` |

You'll need **Windows 10 (19041+) or Windows 11 (x64)** and the **Microsoft Edge WebView2 Runtime** (already included on Windows 11 and most updated Windows 10 PCs).

> **Tip:** Pair and connect your earbuds in Windows Bluetooth settings first, take them out of the case, and open the app. If you see *SPP channel busy* with Dual Connection turned on, close Nothing X on your phone or any other tray app for Nothing earbuds on your PC, then hit **Connect**.

---

## Supported Devices

20 models are built in ([`DeviceCatalog.cs`](src/NothingX.Core/Devices/DeviceCatalog.cs)). Detection checks `0xC01C` Model ID first, then serial prefix, then SKU code, then the Bluetooth name.

**Nothing Audio (11)**

| Model | Code | Type | Status |
|---|---|---|---|
| Nothing Ear (1) | `B181` | Earbuds | Community-verified |
| Nothing Ear (stick) | `B157` | Half in-ear | Community-verified |
| Nothing Ear (2) | `B155` | Earbuds | Hardware-verified |
| Nothing Ear | `B171` | Earbuds | Community-verified |
| Nothing Ear (a) | `B162` | Earbuds | Hardware-verified |
| Nothing Ear (open) | `B174` | Open-ear | Community-derived |
| Nothing Ear (3) | `B173` | Earbuds | Hardware-verified |
| Nothing Ear (3a) | `B189` | Earbuds | Hardware-verified (nadamas) |
| Nothing Headphone (1) | `B170` | Over-ear | Partially verified |
| Nothing Headphone (a) | `B192` | Over-ear | Community-derived |
| Nothing Headphone (1) Pro | `B186` | Over-ear | Community-derived |

**CMF by Nothing (9)**

| Model | Code | Type | Status |
|---|---|---|---|
| CMF Buds Pro | `B163` | Earbuds | Community-verified |
| CMF Buds | `B168` | Earbuds | Community-verified |
| CMF Neckband Pro | `B164` | Neckband | Community-verified |
| CMF Buds Pro 2 | `B172`, `B187` | Earbuds | Hardware-verified (`B172` & `B187`) |
| CMF Buds 2 | `B179` | Earbuds | Hardware-verified |
| CMF Buds 2 Plus | `B184` | Earbuds | Hardware-verified (`BudsLink#14`) |
| CMF Buds 2a | `B185` | Earbuds | Community-verified |
| CMF Headphone Pro | `B175` | Over-ear | Partially verified |
| CMF Clip Pro | `B195` | Open-ear | Community-derived |

Want to tweak a profile or test a new model without rebuilding? Drop a JSON override file into `.\data\profiles\` (Portable) or `%LocalAppData%\NothingX\profiles\` (Installed). There's an example in [`src/NothingX.Core/Devices/profiles/`](src/NothingX.Core/Devices/profiles/cmf_buds_pro_2.example.json).

---

## Building from source

```text
src/
├── NothingX.Core/              # Protocol frames, CRC-16/ARC, commands, catalog, settings
├── NothingX.Bluetooth.Windows/ # WinRT StreamSocket RFCOMM transport
├── NothingX.App/               # WPF + WebView2 desktop app & system tray flyout
└── NothingX.Tests/             # xUnit tests (38 passing)
packaging/installer/NothingX.nsi
scripts/build-windows.ps1
docs/                           # GitHub Pages web previews & screenshots
```

Run the unit tests on Linux, macOS, or Windows:

```bash
dotnet test src/NothingX.Tests/NothingX.Tests.csproj -c Release
```

Build both Portable and NSIS installer packages on Windows (requires NSIS):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-windows.ps1
```

Outputs and `SHA256SUMS.txt` land in `dist\windows\`. Pushing a `v*` tag triggers [`.github/workflows/windows-build.yml`](.github/workflows/windows-build.yml) to run tests on Ubuntu, build on Windows, and publish the release automatically.

### Launch flags
- `--installed` — Force `%LocalAppData%\NothingX\` storage
- `--portable` — Force `.\data\` storage next to the `.exe`
- `--minimized` — Start tucked away in the system tray

---

## Credits

This project wouldn't exist without the open-source Nothing audio community:

- [`radiance-project/ear-web`](https://github.com/radiance-project/ear-web) (AGPL-3.0) — SPP framing, command map, write queue, EQ/ANC/Dual Connection encoders
- [`MR-1124/Nothing-Ear-PC`](https://github.com/MR-1124/Nothing-Ear-PC) — .NET 10 + WPF + WebView2 structure, model catalog, autostart, logs
- [`Vadim-Karpenko/ear-tray`](https://github.com/Vadim-Karpenko/ear-tray) — WinRT `StreamSocket` RFCOMM approach and per-MAC Low Latency memory
- [`maniacx/BudsLink`](https://github.com/maniacx/BudsLink) (GPL-3.0) — Real CMF Buds Pro 2 (`B187`) and Buds 2 Plus (`B184`) captures, CRC fix, dual-connection push events
- [`ezvk/nadamas`](https://github.com/ezvk/nadamas) (MIT) — JSON override idea & read-only gesture mapping
- [`DaanHessen/earctl`](https://github.com/DaanHessen/earctl) & [`Zyrecx/noctalia-plugins`](https://github.com/Zyrecx/noctalia-plugins) (AGPL-3.0) — `0x06` headphone battery & `M3` serial prefix handling
- **Doto** font by Oliver Lalan ([SIL OFL 1.1](src/NothingX.App/WebAssets/fonts/Doto-OFL.txt))

## License

**AGPL-3.0** — see [`LICENSE`](LICENSE).

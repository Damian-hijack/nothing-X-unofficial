## What's Changed in v1.3.5

### All Changes Made Today (December 29, 2026)

#### Window & Public UI (`v1.3.5`)
- **Disabled maximize & removed maximize button:** Set `ResizeMode="CanMinimize"` and `ResizeBorderThickness="0"`, stripped `WS_MAXIMIZEBOX`, removed `#winMaxBtn`, and blocked title-bar double-click maximize and `SC_MAXIMIZE` / snap maximize so the dashboard stays at its clean fixed desktop layout. Minimize, close-to-tray, and title-bar dragging still work normally.
- **Removed Logs tab from public builds:** Removed the **Logs** tab from both **Portable** and **Standalone Installer** builds, stopped forwarding packet logs to WebView2 in standard builds, and trimmed internal Logs references from user-facing hints and error toasts.
- **Synced web preview & docs:** Updated the [interactive web preview](https://damian-hijack.github.io/nothing-X-unofficial/) and `README.md` to match `v1.3.5` (no maximize button, no Logs tab).

#### EXE Icon & Live Tray Dot (`v1.3.4`)
- **Windows-spec hybrid EXE icon (`app.ico`):** Rebuilt `app.ico` with strict Microsoft icon headers (`planes=1, bpp=32`), using uncompressed 32-bit BGRA **DIB + AND mask** frames for `16, 24, 32, 48, 64, 128 px` and PNG only for `256 px` so the icon displays reliably on both Portable and Standalone Installer `.exe` files in Windows Explorer / NSIS. *(If Windows Explorer shows a cached icon for an old filename, run `ie4uinit.exe -show` or restart Explorer.)*
- **Crisp live red dot on system tray icon:** Enlarged and brightened the connected status dot (`#FF242E`, `r=2.85` on a `24×24` grid), lifted the mini-bud stems slightly for clear separation, and replaced `Bitmap.GetHicon()` with lossless managed 32-bit DIB ICO encoding (`CreateDibIconFromBitmap`) so the live dot stays crisp at `16–20 px` DPI scaling.

#### App Logo & Blended System Tray Icon (`v1.3.3`)
- **Updated app logo:** Replaced the app artwork with the new Glyph-styled earbud icon across the executable, taskbar button, window title bar, installer/uninstaller, `README.md`, and web/preview favicons.
- **Blended Windows 11 system tray icon (Option 17 — Dual Solid Mini-Buds):** Vector-rendered at exact `SystemInformation.SmallIconSize`:
  - Auto-adapts live to Windows Dark/Light taskbar themes (`SystemUsesLightTheme` + `UserPreferenceChanged`).
  - Dimmed when idle/disconnected, solid with a centered Nothing Red dot when connected, amber (`#F5A524`) on whichever bud drops to `≤20%` battery (or both for over-ear/neckband), and individual dimming if one bud is offline.
  - Cached `Icon` handles with proper disposal and event cleanup.

#### Tray Flyout, Equalizer, Ring & Installer Polish (`v1.3.2`)
- **System tray flyout capsule corners (teardrop fix):** Replaced WPF `CornerRadius="999"` with true stadium capsule radii (`min(width, height) / 2`) across pills, battery bars, toggle switches, and footer buttons.
- **Equalizer Studio wave & presets:** Fixed the EQ curve staying flat when switching presets. All 10 built-in presets (`Balanced`, `Voice`, `More Treble`, `More Bass`, `Dirac Opteo`, `Rock`, `Electronic`, `Pop`, `Enhance Vocals`, `Classical`) smoothly morph the curve and sync sliders/readouts, display `PRESET PREVIEW` vs `CUSTOM`, and auto-switch to **Custom** when dragging nodes or sliders.
- **Ring Left / Right reliability & state sync:** Added `0x4002` (`ReadFindState`) decoding and polling, awaited `0x7002` ACKs with automatic rollback + disconnect guard and failure toasts, and serialized Left / Right ring commands from the system tray flyout.
- **Cleaner standalone installer header:** Removed the `INSTALLED` badge and version prefix from the standalone installer build (`PORTABLE` badge remains on portable builds only).
- **Repository links:** Updated repository and release references to `Damian-hijack/nothing-X-unofficial`.

### Downloads
- **`NothingX-Portable-win-x64.exe`** — Single-file portable app (self-contained, no install)
- **`NothingX-Portable-win-x64.zip`** — Zipped portable app
- **`NothingX-Portable-win-x64-lite.zip`** — Compact portable build (requires .NET 10 Desktop Runtime)
- **`NothingX-Setup-win-x64.exe`** — Per-user Windows standalone installer (self-contained)
- **`NothingX-Setup-win-x64-lite.exe`** — Compact standalone installer (requires .NET 10 Desktop Runtime)
- **`SHA256SUMS.txt`** — Checksums for all release binaries

Interactive preview: https://damian-hijack.github.io/nothing-X-unofficial/

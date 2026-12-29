## What's Changed in v1.3.2

### Fixes
- **System tray flyout pills (teardrop shape fix):** Replaced WPF's distorted `CornerRadius="999"` with a true stadium capsule radius (`min(width, height) / 2`) across the header pill, ANC selector, equalizer button, battery bars, toggle switches, and footer buttons (`Open Nothing X`, `Ring`, `Quit`) so they render with clean rounded caps at any DPI.
- **Equalizer Studio wave & presets:** Fixed the EQ curve staying flat when switching between presets. All built-in presets (`Balanced`, `Voice`, `More Treble`, `More Bass`, `Dirac Opteo`, `Rock`, `Electronic`, `Pop`, `Enhance Vocals`, `Classical`) now smoothly morph the curve and sync the Bass / Mid / Treble sliders and readouts, with a `PRESET PREVIEW` / `CUSTOM` indicator (since earbud firmware reports only the preset index). Dragging a node or slider while on a built-in preset seeds from the current curve and automatically switches to **Custom**.
- **Ring Left / Right reliability & state sync:** Added `0x4002` (`ReadFindState`) decoding and refresh polling, awaited `0x7002` ACKs with automatic rollback + `WARN` log diagnostics (and toast notifications) if the earbuds do not acknowledge, guarded rollback against mid-write disconnects, and serialized Left / Right ring commands from the system tray flyout.
- **Cleaner standalone installer header:** Removed the `INSTALLED` badge from the standalone installer build (and removed `INSTALLED` from the Settings version chip), keeping the `PORTABLE` badge exclusively for portable builds.

### Downloads
- **`NothingX-Portable-win-x64.exe`** — Single-file portable app (self-contained, no install)
- **`NothingX-Portable-win-x64.zip`** — Zipped portable app
- **`NothingX-Portable-win-x64-lite.zip`** — Compact portable build (requires .NET 10 Desktop Runtime)
- **`NothingX-Setup-win-x64.exe`** — Per-user Windows standalone installer (self-contained)
- **`NothingX-Setup-win-x64-lite.exe`** — Compact standalone installer (requires .NET 10 Desktop Runtime)
- **`SHA256SUMS.txt`** — Checksums for all release binaries

Interactive preview: https://damian-hijack.github.io/nothing-X-unofficial/

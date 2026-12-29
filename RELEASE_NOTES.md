## What's Changed in v1.3.3

### New & Updated
- **Updated app logo:** Replaced the app icon with the new Glyph-styled earbud artwork across the executable, taskbar button, window title bar, installer/uninstaller (`7`-frame `app.ico` from `16` to `256 px`), `README.md`, and web/preview favicons.
- **Blended Windows 11 system tray icon (Option 17 — Dual Solid Mini-Buds):** Replaced the detailed tray bitmap + heavy corner dot with crisp, native monochrome vector mini-buds rendered at exact `SystemInformation.SmallIconSize`:
  - Auto-adapts live to Windows Dark/Light taskbar themes (`SystemUsesLightTheme` + `UserPreferenceChanged`) — crisp white on dark taskbars, charcoal on light taskbars.
  - Per-bud status states: dimmed when idle/disconnected, solid with a centered Nothing Red dot when connected, amber (`#F5A524`) on whichever bud drops to `≤20%` (or both for over-ear/neckband), and individual dimming if one bud is offline.
  - Cached `Icon` handles with proper disposal and event cleanup.

*(Includes all `v1.3.2` fixes: stadium capsule tray flyout corners, Equalizer Studio preset curves & auto-switch to Custom, Ring L/R `0x4002` sync & ACK rollback, and clean standalone installer header.)*

### Downloads
- **`NothingX-Portable-win-x64.exe`** — Single-file portable app (self-contained, no install)
- **`NothingX-Portable-win-x64.zip`** — Zipped portable app
- **`NothingX-Portable-win-x64-lite.zip`** — Compact portable build (requires .NET 10 Desktop Runtime)
- **`NothingX-Setup-win-x64.exe`** — Per-user Windows standalone installer (self-contained)
- **`NothingX-Setup-win-x64-lite.exe`** — Compact standalone installer (requires .NET 10 Desktop Runtime)
- **`SHA256SUMS.txt`** — Checksums for all release binaries

Interactive preview: https://damian-hijack.github.io/nothing-X-unofficial/

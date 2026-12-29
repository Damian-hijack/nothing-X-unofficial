## What's Changed in v1.3.5

### Changes
- **Disabled maximize & removed maximize button:** Window now uses `ResizeMode="CanMinimize"`, strips `WS_MAXIMIZEBOX`, removes `#winMaxBtn`, blocks double-click title-bar maximize, and blocks `SC_MAXIMIZE` / snap maximize so the dashboard stays at its clean fixed desktop layout. Minimize, close-to-tray, and title-bar dragging still work normally.
- **Cleaner public UI (Logs tab removed):** Removed the **Logs** diagnostics tab from both the **Portable** and **Standalone Installer** builds, stopped forwarding packet logs to WebView2 in standard builds, and trimmed internal Logs references from user-facing hints and error toasts.

### Downloads
- **`NothingX-Portable-win-x64.exe`** — Single-file portable app (self-contained, no install)
- **`NothingX-Portable-win-x64.zip`** — Zipped portable app
- **`NothingX-Portable-win-x64-lite.zip`** — Compact portable build (requires .NET 10 Desktop Runtime)
- **`NothingX-Setup-win-x64.exe`** — Per-user Windows standalone installer (self-contained)
- **`NothingX-Setup-win-x64-lite.exe`** — Compact standalone installer (requires .NET 10 Desktop Runtime)
- **`SHA256SUMS.txt`** — Checksums for all release binaries

Interactive preview: https://damian-hijack.github.io/nothing-X-unofficial/

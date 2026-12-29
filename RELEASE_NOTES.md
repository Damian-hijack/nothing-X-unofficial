## What's Changed in v1.3.4

### Fixes
- **Windows-spec hybrid EXE icon (`app.ico`):** Rebuilt `src/NothingX.App/Assets/app.ico` with strict Microsoft icon headers (`planes=1, bpp=32`), using uncompressed 32-bit BGRA **DIB + AND mask** frames for `16, 24, 32, 48, 64, 128 px` and PNG only for `256 px`. Fixes Windows Explorer / Shell / NSIS compatibility issues caused by `planes=0` and PNG-encoded small icon frames. *(If Windows Explorer still displays a cached icon for the old filename, run `ie4uinit.exe -show` or restart Windows Explorer to flush the icon cache.)*
- **Crisp, unmistakable live red dot on the system tray icon:** Enlarged and brightened the connected status dot (`#FF242E`, `r=2.85` on a `24×24` grid), lifted the Option 17 mini-bud stems slightly for clear separation, and replaced `Bitmap.GetHicon()` with lossless managed 32-bit DIB ICO encoding (`CreateDibIconFromBitmap`) so the live dot never gets dropped or dulled at `16–20 px` DPI scaling.

### Downloads
- **`NothingX-Portable-win-x64.exe`** — Single-file portable app (self-contained, no install)
- **`NothingX-Portable-win-x64.zip`** — Zipped portable app
- **`NothingX-Portable-win-x64-lite.zip`** — Compact portable build (requires .NET 10 Desktop Runtime)
- **`NothingX-Setup-win-x64.exe`** — Per-user Windows standalone installer (self-contained)
- **`NothingX-Setup-win-x64-lite.exe`** — Compact standalone installer (requires .NET 10 Desktop Runtime)
- **`SHA256SUMS.txt`** — Checksums for all release binaries

Interactive preview: https://damian-hijack.github.io/nothing-X-unofficial/

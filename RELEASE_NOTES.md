Big day of polish and bug fixes (December 29, 2026) — here's everything included in **v1.3.5**.

### What's new & fixed today

**Window & cleaner layout (`v1.3.5`)**
- Removed the maximize button and locked window maximizing (including double-clicking the title bar and Windows snap-to-maximize), so the app always stays at its clean desktop layout. Minimize, close-to-tray, and dragging the window still work just like before.
- Removed the **Logs** tab from the Portable and Standalone Installer builds to keep things simple and clutter-free, and cleaned up any error messages that pointed to it.
- Updated the [live web preview](https://damian-hijack.github.io/nothing-X-unofficial/) and README to match.

**App icon & live tray dot (`v1.3.4`)**
- Fixed the new app icon not showing up on the Portable and Standalone Installer `.exe` files in Windows Explorer. *(If Windows still shows the old icon for you, it's usually just cached — run `ie4uinit.exe -show` or restart Windows Explorer to refresh it.)*
- Made the live red dot on the system tray icon bigger, brighter, and sharper so you can actually tell at a glance when your earbuds are connected, even on smaller taskbar icons.

**New logo & Windows 11 tray icon (`v1.3.3`)**
- Swapped in the new Glyph-style earbud logo across the app, taskbar, title bar, installer, and web previews.
- Redesigned the system tray icon to blend in better with the rest of Windows 11. It automatically switches between white and dark to match your taskbar theme, dims when disconnected, lights up with a red dot when connected, and turns amber on whichever bud drops to 20% or below.

**Tray popup, equalizer, ring & installer fixes (`v1.3.2`)**
- Fixed the slightly weird teardrop corners on the system tray popup pills, battery bars, toggles, and buttons — everything is properly rounded now.
- Fixed the **Equalizer Studio** wave staying flat when switching presets. All 10 built-in presets now smoothly animate the curve and keep the sliders in sync. Dragging a dot or slider automatically switches you to **Custom** without jumping.
- Fixed **Ring Left / Right** reliability — the app now waits for confirmation from the earbuds, rolls back the button state with a quick heads-up if they don't respond, and handles left/right taps from the tray popup cleanly.
- Removed the extra `INSTALLED` label from the standalone installer header so it looks cleaner. (The `PORTABLE` label is still there on the portable build.)
- Updated project and download links to the new repo name (`Damian-hijack/nothing-X-unofficial`).

### Which file should I download?
- **`NothingX-Portable-win-x64.exe`** — Just download and run, no install needed (everything bundled)
- **`NothingX-Portable-win-x64.zip`** — Same portable app in a zip file
- **`NothingX-Portable-win-x64-lite.zip`** — Smaller portable build if you already have the .NET 10 Desktop Runtime
- **`NothingX-Setup-win-x64.exe`** — Standard Windows installer with shortcuts and uninstall (no admin needed)
- **`NothingX-Setup-win-x64-lite.exe`** — Smaller installer if you already have the .NET 10 Desktop Runtime
- **`SHA256SUMS.txt`** — File checksums if you want to verify your download

You can also click around in the [interactive web preview](https://damian-hijack.github.io/nothing-X-unofficial/) before downloading.

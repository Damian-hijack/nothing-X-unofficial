Small bug-fix release (**v1.3.6**) to smooth out two annoying things with startup and the system tray.

### What's fixed
- **Startup on boot now works properly:** Fixed a few Windows quirks that could stop Nothing X from opening when you sign in. Turning on **Launch on Windows Startup** now writes a clean startup entry (with the right portable/installer flag), clears any old disabled entry stuck in Windows Startup settings, and keeps the path updated if you ever move or replace the app. If Windows blocks saving the setting for any reason, the toggle flips back instead of acting like it worked.
- **Tray icon picks up your earbuds automatically:** Before this fix, the app didn't start watching Bluetooth until you opened the main window at least once. Now it starts listening in the background right away — even if Nothing X starts minimized in the tray — so the red dot and battery levels show up as soon as your earbuds connect.
- **Tray icon doesn't disappear after boot:** If Nothing X starts up before the Windows taskbar finishes loading (or if Explorer restarts), the tray icon now pops right back in instead of vanishing.

> **Heads-up:** After updating, flip **Launch on Windows Startup** off and back on once in **Settings** so Windows saves the fresh startup entry.

### Downloads
- **`NothingX-Portable-win-x64.exe`** — Download and run, nothing to install (everything's bundled)
- **`NothingX-Portable-win-x64.zip`** — Same portable build in a zip
- **`NothingX-Portable-win-x64-lite.zip`** — Smaller portable build if you already have the .NET 10 Desktop Runtime
- **`NothingX-Setup-win-x64.exe`** — Regular Windows installer with shortcuts and uninstall (no admin needed)
- **`NothingX-Setup-win-x64-lite.exe`** — Smaller installer if you already have the .NET 10 Desktop Runtime
- **`SHA256SUMS.txt`** — Checksums if you want to double-check your download

Want to look around first? Check out the [live web preview](https://damian-hijack.github.io/nothing-X-unofficial/).

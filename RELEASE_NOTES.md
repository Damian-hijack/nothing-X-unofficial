Quick bug-fix update (**v1.3.6**) focused on startup and background tray behavior!

### What's fixed
- **Launch on Windows startup actually works reliably now:** Fixed a few edge cases that could stop Nothing X from launching when you sign in to Windows. It now creates the Windows startup entry cleanly, includes the right portable/installer mode flag, clears any leftover disabled flag in Windows Startup settings when you turn the toggle on, and automatically updates the path if you move or replace the app. If saving the startup setting ever fails, the toggle now flips back instead of pretending it worked.
- **System tray spots your earbuds right away (even without opening the app):** Previously, background Bluetooth scanning didn't kick in until you opened the main window at least once. Now it starts immediately in the background as soon as Nothing X launches — even when minimized to the tray on boot — so the red dot and battery tooltip update as soon as your earbuds connect.
- **Tray icon stays visible after boot:** Added a safeguard so the tray icon automatically reappears if Nothing X starts before the Windows taskbar finishes loading (or if Explorer restarts).

> **Quick tip:** After updating, toggle **Launch on Windows Startup** off and back on once in **Settings** so Windows picks up the fresh startup entry.

### Which file should I download?
- **`NothingX-Portable-win-x64.exe`** — Just download and run, no install needed (everything bundled)
- **`NothingX-Portable-win-x64.zip`** — Same portable app in a zip file
- **`NothingX-Portable-win-x64-lite.zip`** — Smaller portable build if you already have the .NET 10 Desktop Runtime
- **`NothingX-Setup-win-x64.exe`** — Standard Windows installer with shortcuts and uninstall (no admin needed)
- **`NothingX-Setup-win-x64-lite.exe`** — Smaller installer if you already have the .NET 10 Desktop Runtime
- **`SHA256SUMS.txt`** — File checksums if you want to verify your download

You can also try the [interactive web preview](https://damian-hijack.github.io/nothing-X-unofficial/) before downloading.

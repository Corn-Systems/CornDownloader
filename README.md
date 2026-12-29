# 🌽 Corn Downloader

> A fast, open-source Windows app installer built in C# / WinForms by **Corn Systems**.
> Drop it on a fresh Windows install, pick your apps, and hit install — winget handles the rest.

**Version:** `1.4.3`
**Platform:** Windows 10 (1809+) / 11, 64-bit
**Runtime:** none required — ships as a self-contained single exe
**License:** MIT

---

## Install

### Installer (recommended)

1. Download `CornDownloader-Setup-<version>.exe` from [Releases](https://github.com/Corn-Systems/CornDownloader/releases).
2. Run it. Installs per-machine to `C:\Program Files\Corn Downloader`, adds Start Menu + Desktop shortcuts, and registers in *Apps & features* for clean uninstall.

### Portable

Grab `CornDownloader.exe` from the same release and run it from anywhere. No install, no .NET runtime needed.

---

## Features

### ⬇ Dual Install Methods
Apps install through **winget** (preferred, silent). Entries that also carry a **direct URL** can be downloaded and installed without winget — untick *prefer winget*, or run on a machine where winget is missing. Corn Downloader locates winget at launch, including when the per-user alias is missing (elevated launches, other accounts). Direct installs are silent (`/S /passive /norestart`, or a per-app override) and request UAC once each, one at a time.

### 🔍 Installed App Detection
On startup the catalog is matched against `winget export` — a single JSON parse, no per-app queries.

### ⬆ One-Click Upgrade
A background `winget upgrade` scan surfaces an **⬆ Update N Apps** button when catalog apps have updates. Truncated IDs in winget's table output are matched by unique prefix so long package names aren't missed.

### 🔁 Resumable, Verified Downloads
Direct downloads write to a `.part` file and resume with an HTTP `Range` request if interrupted. The server's ETag / Last-Modified is sent back as `If-Range`, so a "latest" link that has moved to a newer build restarts cleanly instead of producing a corrupt file. A link that returns a web page instead of an installer is rejected. A stalled connection (no bytes for 60 s) fails fast instead of hanging. Entries with a pinned `Sha256` are verified before the installer runs.

### ⚡ Parallel Downloads, Serialised Installs
Up to **3 downloads** run at once. winget calls and installer launches are serialised (winget holds an install lock; MSI packages share the Windows Installer mutex), so you get throughput without "another install is in progress" failures or three UAC prompts at once.

### ✗ Cancel at Any Time
In-flight processes are stopped, queued apps are skipped, partial downloads are kept for resume. A direct installer that is already running as admin may have to finish or be closed by hand; its real result is reported. The summary still reports what succeeded.

### 🔁 Force Reinstall
Right-click an installed tile → **Force Reinstall / Repair** re-queues it with `--force` (orange border). The same menu copies the winget id or a ready-to-paste `winget install` command.

### 🖥 Per-Monitor DPI
The whole UI — layout, fonts, tiles, the summary dialog, the taskbar badge — re-scales when the window moves between monitors with different scaling (100% laptop ↔ 150% external, etc.), and opens at the right size on a secondary monitor. Window size is remembered in DPI-independent units.

### 🎯 Presets
One-click selections — 🎮 Gaming PC, 💻 Dev Machine, 🎓 Student, 🔐 Security Lab — on the strip above the grid. **＋ SAVE** turns the current selection into your own preset button. Presets are plain `.corn` packs in `%AppData%\CornSystems\CornDownloader\presets`, so they work with Import and `--pack` too.

### 🧹 Uninstall
Right-click an installed tile → **Uninstall...** (winget, silent, with a confirmation).

### 🔎 Show Filters
**ALL · INSTALLED · UPDATES · NOT INSTALLED · SELECTED** chips with live counts, combined with the category sidebar and search.

### 🌑 Dark Window Chrome
Dark title bar (Windows 10 1809+, palette-coloured on Windows 11) and thin themed scrollbars throughout.

### ⌨ Keyboard
**Ctrl+F** search · **Esc** clear search · **Ctrl+A** select everything in view · **Ctrl+Enter** install.

### 📌 Version Pinning
Each winget tile has a **ver ▾** picker fed by `winget show --versions`. Pins are saved in exported packs.

### 📋 Export / Import Packs
Save your selection as a `.corn` (JSON) pack and re-import it on the next machine — or feed it to headless mode (below).

### 📟 Live Log Panel + Persistent Logs
A toggleable terminal-style panel streams winget/installer output. Everything is also written to `%AppData%\CornSystems\CornDownloader\logs\YYYY-MM-DD.log` (14-day retention). **📁 OPEN LOGS** in the panel jumps to the folder.

### ⬆ Update Check
On launch the app checks [GitHub Releases](https://github.com/Corn-Systems/CornDownloader/releases) and shows an **⬆ vX.Y.Z available** link in the top bar when a newer build exists. Disable with `"CheckForUpdates": false` in `settings.json`.

### 🔒 Single Instance
A second launch focuses the running window instead of racing it for `settings.json` and winget.

### 💾 Persistent Settings
Window size/state, download folder, winget preference and scope are saved to `%AppData%\CornSystems\CornDownloader\settings.json`. Settings from pre-1.3.0 installs are migrated automatically on first run.

---

## Headless / CLI mode

For fresh-install scripts. `CornDownloader.exe` is a GUI exe, so wrap it with `start /wait` (cmd) or `Start-Process -Wait` (PowerShell) if you need the exit code.

```
CornDownloader.exe --pack my-setup.corn --silent
CornDownloader.exe --apps Git.Git,VideoLAN.VLC,Mozilla.Firefox --silent
CornDownloader.exe --pack my-setup.corn            (GUI, pack pre-selected)
```

| Option | Meaning |
|---|---|
| `--pack <file>` | Load a `.corn` / `.json` selection pack exported from the app |
| `--apps <id,id,…>` | Select catalog entries by Id (the winget Id where one exists) |
| `--silent` | Headless: install the selection and exit, no windows |
| `--folder <dir>` | Download folder for direct-URL installers |
| `--no-winget` | Force direct-URL installs even if winget is present |
| `--scope user\|machine` | Pass `--scope` to winget (default: winget decides) |
| `--check-update` | Print whether a newer release exists and exit |
| `--version` / `--help` | Print and exit |

Exit codes: `0` all succeeded · `1` one or more failed or cancelled · `2` bad arguments · `3` already running · `4` nothing to install.

PowerShell example:

```powershell
$p = Start-Process "C:\Program Files\Corn Downloader\CornDownloader.exe" `
       -ArgumentList '--pack','C:\setup\dev.corn','--silent' -Wait -PassThru
exit $p.ExitCode
```

---

## App Catalog

**260 apps** across 8 categories:

| Category | Apps |
|---|---|
| 🌐 Browsers | Firefox, Chrome, Brave, Chromium, Ungoogled Chromium, Opera GX, Tor Browser, Mullvad Browser, Waterfox, LibreWolf, Min, Zen, Vivaldi, Floorp |
| 💻 Dev Tools | VS Code, VSCodium, Cursor, Visual Studio 2026, Visual Studio 2022, VS Build Tools, .NET 10 SDK, Git, GitHub CLI, lazygit, Node.js, pnpm, Bun, Deno, Python, uv, Java 25 (Temurin), Ollama, LM Studio, Godot, Unity Hub, Podman Desktop, MobaXterm, Windows Terminal, GitHub Desktop, Postman, Bruno, Insomnia, Docker, PowerShell 7, Oh My Posh, JetBrains Toolbox, Zed, Sublime Text, Neovim, WSL, HeidiSQL, DBeaver, WinMerge, PuTTY, WinSCP, CMake, Blockbench, PyPy, Rust, Go, Android Studio |
| 🎬 Media & Entertainment | VLC, Spotify, OBS, Audacity, HandBrake, MPC-HC, iTunes, Plex, Kodi, Stremio, foobar2000, ImageGlass, FreeTube, yt-dlp, GIMP, Krita, Inkscape, Paint.NET, Kdenlive, Shotcut, Streamlink Twitch GUI, Blender, mpv, Jellyfin, ScreenToGif, Upscayl, IrfanView, darktable, REAPER, Voicemeeter, Stream Deck, and more |
| 📋 Productivity | Notion, Obsidian, Joplin, Logseq, Zotero, Anki, Slack, Zoom, Signal, Telegram, LibreOffice, ONLYOFFICE, SumatraPDF, Notepad++, ShareX, Thunderbird, Stretchly, Greenshot, WhatsApp Desktop, Ferdium, Flow Launcher, Espanso, Claude Desktop, ChatGPT, Teams, Element, Google Drive, Dropbox, Proton Drive, draw.io, PDF24, calibre, Xournal++, and more |
| 🎮 Gaming | Steam, Epic Games, GOG Galaxy, EA App, Ubisoft Connect, Discord, MSI Afterburner, RivaTuner, Playnite, RetroArch, Minecraft, Prism Launcher, Heroic, Xbox App, Sunshine, Moonlight, Parsec, Medal, Itch.io, Battle.net, Rockstar Games Launcher, Vortex, Mod Organizer 2, CapFrameX, Modrinth App, CurseForge, Amazon Games, GeForce NOW, PCSX2, PPSSPP, DuckStation, Cemu, SteelSeries GG, Corsair iCUE, OpenRGB, SignalRGB, Mumble |
| 🔧 Utilities & System Tools | 7-Zip, NanaZip, Everything Search, CPU-Z, HWiNFO, HWMonitor, CrystalDiskInfo, CrystalDiskMark, WinDirStat, WizTree, Autoruns, Process Explorer, PowerToys, GPU-Z, DDU, Revo Uninstaller, Bulk Crap Uninstaller, Microsoft PC Manager, BleachBit, Bulk Rename Utility, System Informer, Ventoy, Rufus, Ditto, AutoHotkey, LocalSend, RustDesk, qBittorrent, Tailscale, Sysinternals Suite, Fan Control, Libre Hardware Monitor, OCCT, PeaZip, Files, TeraCopy, TreeSize, QuickLook, f.lux, Sandboxie Plus, balenaEtcher, Raspberry Pi Imager, AnyDesk, TeamViewer, Angry IP Scanner, and more |
| 🎨 Customization | Rainmeter, Lively Wallpaper, TranslucentTB, StartAllBack, EarTrumpet, Windhawk, YASB, Komorebi, GlazeWM, Zebar, ExplorerPatcher, FancyZones (PowerToys), Auto Dark Mode, Nilesoft Shell, Twinkle Tray, Seelen UI, Open-Shell, Mica For Everyone, WinDynamicDesktop |
| 🛡️ Security & Privacy | Bitwarden, KeePassXC, VeraCrypt, Cryptomator, Malwarebytes, Wireshark, Burp Suite Community, HxD, simplewall, Portmaster, O&O ShutUp10++, ProtonVPN, Mullvad VPN, WireGuard, OpenVPN, VirtualBox, x64dbg, ImHex, dnSpyEx, Autopsy, ZAP, mitmproxy, Fiddler Classic, Process Monitor, Sysmon, Gpg4win, KeePass, Proton Pass, Ente Auth, Yubico Authenticator |

---

## Requirements

- Windows 10 1809+ or Windows 11, 64-bit
- [winget](https://aka.ms/getwinget) *(recommended — the direct-URL fallback works without it)*

---

## Build from Source

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
2. Clone and build:
   ```
   git clone https://github.com/Corn-Systems/CornDownloader.git
   cd CornDownloader
   dotnet build -c Release
   ```
   Output: `CornDownloader\bin\Release\net10.0-windows\win-x64\CornDownloader.exe`
3. Publish the single-file exe (all single-file / self-contained settings live in the `.csproj`):
   ```
   cd CornDownloader
   dotnet publish -c Release
   ```
   Output: `bin\Release\net10.0-windows\win-x64\publish\CornDownloader.exe`
4. Build the installer with [Inno Setup 7](https://jrsoftware.org/isinfo.php) (6 also works):
   ```
   ISCC.exe CornDownloader.iss
   ```
   Output: `installer_output\CornDownloader-Setup-<version>.exe`

### Project layout

```
CornDownloader/
├─ Program.cs          entry point, single-instance guard, CLI dispatch, crash handler
├─ MainForm.cs         main window
├─ AppTile.cs          catalog tile control + category divider (SectionHeader)
├─ SummaryForm.cs      post-run summary dialog
├─ AppCatalog.cs       the app list (edit this to add apps)
├─ Presets.cs          built-in presets + loading/saving user presets (.corn)
├─ DownloadManager.cs  install / upgrade / download logic
├─ WingetRunner.cs     winget discovery, single process runner, exit-code table
├─ UpdateChecker.cs    GitHub Releases version check
├─ CliRunner.cs        argument parser + --silent headless runner
├─ AppInfo.cs          name / version / repo constants + every on-disk path
├─ AppSettings.cs      settings model + load/save, .corn selection-pack format
├─ SessionLog.cs       persistent daily log
├─ Theme.cs            shared: Corn Systems palette + DPI-correct (pixel-sized, cached) fonts
├─ UiHelpers.cs        flat buttons + dark log boxes
├─ Dpi.cs              shared PerMonitorV2 helper (identical across Corn Systems repos)
├─ DpiLayout.cs        re-runs layout steps when the window changes monitor DPI
├─ DarkTitleBar.cs     shared: dark / palette-coloured title bar via DWM
├─ CornScrollBar.cs    shared: themed overlay scrollbar (CornScrollHost + CornScrollBar)
├─ AppIcons.cs         window icon (embedded .ico, drawn fallback) + taskbar overlay badge
├─ Assets/CornDownloader.ico
├─ App.manifest
└─ CornDownloader.iss  Inno Setup script
```

---

## Notes

- Winget installs are fully silent — no installer windows appear.
- Direct-URL installs launch the installer with silent flags and request elevation via UAC once, sequentially.
- A successfully-run installer file is deleted; a failed one is kept next to the log so you can inspect or run it by hand.
- Exit code 1641 / 3010 (and winget's reboot codes) are treated as success and flagged **restart required** in the summary.
- Settings and logs: `%AppData%\CornSystems\CornDownloader\`
- Crash log: `%AppData%\CornSystems\CornDownloader\crash.log`

---

## License

MIT — see [LICENSE](LICENSE)

---

## AI Disclosure

> ⚠ This project contains code written with the assistance of **Claude by Anthropic** (claude.ai).
> Portions of the UI, download logic, and app catalog were developed with Claude. All code has been reviewed and tested by the project maintainer.

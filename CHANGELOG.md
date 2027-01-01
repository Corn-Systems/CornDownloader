# Changelog

All notable changes to Corn Downloader from **1.3.0** onward. Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [1.5.1] - Unreleased

### Fixed
- The summary after **Update All** talked about installs ("All apps installed!"). It now says what was updated.
- "All apps installed!" was shown even when some apps were skipped. It now says how many were installed.
- When several versions of winget were left on the PC and its usual shortcut was missing, an older one could be picked. winget is now also found this way on ARM PCs.
- Rebuilding the preset buttons kept the old ones in memory.

## [1.5.0] - 2026-12-30

The Win11 Optimizer look, a Settings page, a privacy policy and Discord Rich Presence.

### Added
- **Start-up window.** The first launch shows the Corn Systems privacy policy, which has to be accepted to use the app, and asks two things: whether to check online for updates, and whether to use Discord Rich Presence. Both are off until you turn them on. Nothing is scanned or contacted before you accept.
- **⚙ Settings**, top right: the two online options, a **Check Now** button for updates and the privacy policy.
- **Discord Rich Presence** (optional). Shows Corn Downloader, its version, how long it's been open and a button to the Corn Systems website. It talks only to the Discord app on your PC and never sends the apps you pick or PC details.
- **⭐ Recommended** is now a preset, and tiles have a **Choose Version...** right-click option.
- The privacy policy as a PDF: `Corn_Systems_privacy_policy.pdf`.

### Changed
- **Same look as Win11 Optimizer:** bigger text and buttons, the same tiles, sidebar, preset strip, top bar and bottom bar, and the same hover tooltip, which shows the winget command. Tiles widen to fill the row at any window size.
- **The update check now needs your permission.** It used to contact GitHub at every launch. If you're upgrading, it's off until you turn it on.
- Export and Import moved to the bottom bar, and the show filters to the search row. **ver ▾** shows on tiles you've selected.
- `MainForm.cs` is split into one file per part of the window, as in Win11 Optimizer.

### Fixed
- `crash.log` is now deleted after 14 days like the other logs. It used to be kept forever.
- Moving the window to a monitor with different scaling froze it for a long time while every tile was laid out again.

## [1.4.3] - 2026-12-29

The Corn Systems palette, dark scrollbars in the logs, and code that matches the other Corn Systems apps.

### Changed
- **New colours:** deep field green, a dusk purple title bar and corn gold, the same palette as the Corn Systems website.
- **Log panels** have dark scrollbars instead of light-grey ones.
- `build-release.cmd` finds Inno Setup 7 as well as 6.
- **Naming:** types and members are camelCase, as in Win11 Optimizer. `settings.json` and `.corn` packs keep their existing keys, so nothing needs migrating.
- **Shared files:** `Theme.cs`, `Dpi.cs`, `DarkTitleBar.cs` and `CornScrollBar.cs` are identical in every Corn Systems app.
- Version bumped to **1.4.3** (`CornDownloader.csproj`, `App.manifest`, README).

## [1.4.2] - 2026-12-27

Bug fixes, easier-to-read tiles, and a refactor that cuts the code by about a quarter.

### Fixed
- **Tailscale** could never install: the catalog had its winget id in the wrong case (`tailscale.tailscale` → `Tailscale.Tailscale`) and `--exact` is case-sensitive.
- **Updates that did nothing were reported as successful** for apps whose installed version winget can't read. They now upgrade (`--include-unknown`), and "no applicable update" shows as skipped.
- **Crash at launch** when a copy was already running as administrator or under another Windows user. It now says so instead.
- **Cancel** during a direct install reported "Cancelled" even if the installer went on to finish. The real result is now shown, with a message when Windows won't let the app stop an elevated installer.
- **`--silent`** exited with 0 after being cancelled; it now exits with 1.
- **Right-click menu:** the first right-click on a tile did nothing, and right-clicking also toggled the tile.
- **Tile status** ("✘ Failed", "✔ Installed", download percentage) was hidden as soon as the first log line arrived. It now sits next to the log button.
- Update batches now show progress on the taskbar.
- "Waiting for background scan to finish..." no longer stays in the sidebar after the scan ends.

### Changed
- **Readability:** brighter muted text, a dark tick on gold, and no text smaller than 7 pt.
- **Faster bulk selection:** ALL, NONE, RECOMMENDED, CLEAR and presets recount once per click instead of once per tile.
- Tile badges use the sidebar's short category names, and "MEDIA & ENTERTAIN." is now "MEDIA & ENT." so it fits on one line.
- **Refactor:** the catalog is one short entry per app, install / retry / update share one code path, and repeated button, error and file helpers are merged. Catalog `Id`s are unchanged, so existing packs still match.
- Version bumped to **1.4.2** (`CornDownloader.csproj`, `App.manifest`, README).

## [1.4.1] - 2026-12-16

Catalog health pass, a winget → direct-download fallback, two picker fixes and 84 new apps.

### Fixed
- **Broken catalog entries:** Auto Dark Mode's winget id was renamed (`Armin2208.WindowsAutoNightMode` → `ArminOsaj.AutoDarkMode`), so it could never install. RustDesk was pulled from winget-pkgs in March 2026 and Medal's winget installer link now 404s; both have a direct download as a fallback.
- **winget failures with a working direct link:** when winget can't find the package, can't download the installer, hits a stale hash or has no installer for the machine, apps that also have a direct URL (Firefox, Chrome, Steam, Discord, Spotify and others) now fall back to it automatically instead of failing.
- **Version picker:** for an app pinned by a pack or `--pack`, opening "ver ▾" never loaded winget's version list, and when winget returned no versions it quietly dropped the pin.
- **Turkish (and other) locales:** category badges, sidebar labels and section headers used culture-sensitive upper-casing ("MEDİA"). They now use invariant casing.

### Changed
- Python now installs **3.15** (3.12 is security-fix-only and has no new Windows installers) and Java installs **Temurin 25 LTS** (was 21). Their Ids are unchanged, so existing packs and presets still match.
- NVIDIA App direct link bumped to **11.0.9.603**.
- Removed **ModernFlyouts**: the project is archived and its last release was in 2021.
- Version bumped to **1.4.1** (`CornDownloader.csproj`, `App.manifest`, README).
- Pack reading and writing (Import, Export, presets and `--pack`) share one code path and cached JSON options; downloads use the `Memory<byte>` stream overloads.

### Added
- **84 apps** (catalog is now 260). New: Mullvad Browser, Ungoogled Chromium, Cursor, VSCodium, VS Build Tools 2026, uv, pnpm, Deno, lazygit, Godot, Unity Hub, Ollama, LM Studio, Podman Desktop, MobaXterm, mpv, Jellyfin Media Player, ScreenToGif, Upscayl, IrfanView, darktable, REAPER, Voicemeeter Banana, Elgato Stream Deck, Microsoft Teams, Element, ChatGPT Desktop, Google Drive, Dropbox, Proton Drive, draw.io, PDF24 Creator, calibre, Xournal++, Modrinth App, CurseForge, Amazon Games, GeForce NOW, PCSX2, PPSSPP, DuckStation, Cemu, SteelSeries GG, Corsair iCUE, OpenRGB, SignalRGB, Mumble, Sysinternals Suite, Fan Control, Libre Hardware Monitor, OCCT, PeaZip, Files, TeraCopy, TreeSize Free, QuickLook, f.lux, Sandboxie Plus, balenaEtcher, Raspberry Pi Imager, AnyDesk, TeamViewer, Angry IP Scanner, Seelen UI, Open-Shell, Mica For Everyone, WinDynamicDesktop, Zebar, VirtualBox, x64dbg, ImHex, dnSpyEx, Autopsy, ZAP, mitmproxy, Fiddler Classic, Process Monitor, Sysmon, Gpg4win, KeePass, Proton Pass, Ente Auth, Yubico Authenticator, Mullvad VPN.

## [1.4.0] - 2026-11-26

Presets, uninstall, status filters, a darker window, a per-monitor DPI pass, a round of bug fixes and 57 new catalog apps.

### Fixed
- **Per-monitor DPI:** moving the window to a monitor with different scaling only resized the four outer panels — every button, label, tile and font stayed at the old size. All chrome, tiles, section headers and the summary dialog now re-lay out on `DpiChanged`, and the window re-checks its DPI when it is first shown (opening on a secondary monitor) and when it regains focus.
- **Fonts on mixed-DPI setups:** point-size fonts rasterise at the system DPI captured at logon, so text was the wrong size on a secondary monitor even after the layout scaled. Fonts are now built in pixels for the current monitor (`Theme.Font`) and cached (one shared instance per size instead of ~1,800 per launch).
- **Per-app log drawer opened empty:** the log `RichTextBox` was created hidden inside the drawer and never shown, so "log ▸" revealed a blank panel.
- **Cancelled / skipped apps stuck on "⏳ Installing..."** with their progress bar visible until restart (`SetStatus` had no `Skipped` case). They now show "⊘ Skipped".
- **Sidebar categories rendered as "MEDIA  ENTERTAIN."** with an underlined E — `&` was treated as a mnemonic. Same fix for tile category badges, section headers and summary rows ("O&O ShutUp10++").
- **Sidebar clipped at the minimum window height** (and at 150%+ scaling): Export/Import and the scan status fell off the bottom. The sidebar now scrolls vertically.
- **Summary dialog:** the anchored Close button could end up off-screen (anchor computed against the footer's default 200 px width); rows ignored the panel padding; long errors overlapped the app name. Skipped apps are now listed too.
- **Update badge / button out of date** after an install or upgrade succeeded through the normal Install flow.
- **Cancel** could be clicked repeatedly and gave no feedback; it now disables itself and says it is waiting for the running installer.
- **Install/Update buttons** were briefly clickable while waiting for the background scan to finish.
- **MSI `SilentArgs` were ignored** even though the catalog docs said they applied.
- **"Another install is in progress"** (winget `0x8A150102` / MSI 1618 caused by Windows Update or another installer) failed immediately; winget installs now wait 30 s and retry once.
- **Update check** could report a phantom update for a `v1.4.0` tag against a `1.4` build (missing version components compared as -1).
- **Import:** a pack entry without a pinned version kept a pin left over from earlier in the session; already-installed apps in a pack were reported as "not found in the catalog".
- **Window size** was saved in raw pixels, so a size saved at 100% opened too small at 150% (and vice versa). It is now stored in logical pixels and clamped to the screen's working area (old settings are migrated once).
- **Section headers** were wider than the grid's display area (padding not subtracted), which could add a horizontal scrollbar, and kept an event subscription alive after being disposed.
- Tile hover flickered when the cursor moved over a label inside the tile; clicking the method badge / status text didn't toggle the tile.
- The window and taskbar icon were the 32 px frame upscaled at high DPI; the taskbar selection badge was a fixed 16 px.
- Long winget status lines ran underneath the Cancel/Clear buttons; the status text now ellipsises.

### Added
- **Preset strip:** one-click selections for 🎮 Gaming PC, 💻 Dev Machine, 🎓 Student and 🔐 Security Lab. **＋ SAVE** stores the current selection as your own preset; presets are ordinary `.corn` packs in `%AppData%\CornSystems\CornDownloader\presets` (share them, edit them, or pass them to `--pack`). Hover a preset to see what it selects.
- **Uninstall:** right-click an installed tile → **Uninstall...** runs `winget uninstall --exact --silent` after a confirmation, then flips the tile back to installable.
- **Show filters:** ALL · ✔ INSTALLED · ⬆ UPDATES · ○ NOT INSTALLED · ☑ SELECTED chips with live counts, combined with the category and search. Importing a pack or picking a preset jumps to ☑ SELECTED so you can review it.
- **Dark title bar** on every window (Windows 10 1809+), coloured to match the top bar on Windows 11.
- **Themed scrollbars:** the app grid, sidebar and summary dialog use a thin Corn Systems scrollbar instead of the light-grey native one.
- **57 apps** (catalog is now 177) and a new **🛡️ Security & Privacy** category. New: Vivaldi, Floorp, Visual Studio 2026, .NET 10 SDK, GitHub CLI, Zed, Sublime Text 4, Bruno, DBeaver, WinMerge, Oh My Posh, PuTTY, WinSCP, CMake, Temurin JDK 21, Bun, Kdenlive, Shotcut, Krita, Inkscape, Paint.NET, Kodi, yt-dlp, Joplin, Logseq, Zotero, Anki, SumatraPDF, ONLYOFFICE, Signal, Telegram, Flow Launcher, Espanso, RetroArch, Moonlight, RivaTuner Statistics Server, Process Explorer, WizTree, Bulk Crap Uninstaller, CrystalDiskMark, Display Driver Uninstaller, Ditto, AutoHotkey, LocalSend, RustDesk, qBittorrent, Tailscale, Auto Dark Mode, Nilesoft Shell, Twinkle Tray, KeePassXC, VeraCrypt, Cryptomator, Burp Suite Community, HxD, simplewall, Portmaster.
- Taskbar progress bar during install / update batches.
- Tile right-click: **Copy winget id** and **Copy install command**.
- Summary dialog: **Copy report** button; Esc / Enter close it.
- **OPEN** button next to the download folder; search also matches category names, is debounced, and shows a "no apps match" message.
- Shortcuts: Ctrl+F, Esc (clear search), Ctrl+A, Ctrl+Enter.
- Clearer messages for more winget exit codes (package not found, app is running, disk full, blocked by policy, downgrade, ...).

### Changed
- **Faster startup:** winget is located in the background, so the window appears immediately instead of after `winget --version` returned (up to ~20 s per candidate on a cold machine). Install waits for detection if you click it early.
- Bitwarden, Malwarebytes, Wireshark, O&O ShutUp10++, ProtonVPN, WireGuard and OpenVPN moved to **Security & Privacy**. Catalog `Id`s are unchanged, so existing packs still match.
- Version bumped to **1.4.0** (`CornDownloader.csproj`, `App.manifest`, README).

## [1.3.1] - 2026-11-13

Audit pass on top of 1.3.0: every catalog link and winget ID was checked against the live sources, and the bugs that turned up along the way were fixed. No new features.

### Fixed
- **Double-click on Install / Update** could start two batches at once: the "busy" flag was only set after waiting for the background scan.
- **`--check-update` without `--silent`** opened the main window instead of printing the result and exiting, and was refused with "already running" while the GUI was open.
- **Tile badges overlapped:** an installed app with an update drew "✔ Installed" and "⬆ update available" on top of each other.
- **Update summary had a dead Retry button** (only the install flow ever acted on it). A run where nothing succeeded or failed no longer says "All apps installed!".
- **Saved settings:** a launch where winget wasn't found permanently switched *prefer winget* off, and `--folder` / `--no-winget` leaked into `settings.json`.
- **Exit-code names:** 1641 and 3010 were swapped (1641 is "reboot initiated", 3010 is "reboot required"), so the log described them the wrong way round.
- **Resume could corrupt a download** when a "latest" link moved to a newer build between attempts. The partial file's ETag / Last-Modified is now stored (`.part.meta`) and sent as `If-Range`; without a validator the download restarts.
- **Dead links ran as installers:** a link that returns an HTML page is now rejected instead of being saved as `Setup.exe` and launched.
- **Ghost catalog links:** VLC (directory listing, direct link dropped — winget only), Slack (landing page → real installer redirect), K-Lite Codec Pack (404 → winget `CodecGuide.K-LiteCodecPack.Basic`).
- **Dead winget IDs** (checked against the live source with `winget show --exact`): Medal, Proton VPN, Bulk Rename Utility, Min, FreeTube, Streamlink Twitch GUI, itch, Rockstar Games Launcher, Mod Organizer 2 and PyPy moved to their current IDs; Xbox App, WhatsApp and Microsoft PC Manager now use their Microsoft Store product IDs. Catalog `Id`s are unchanged, so exported packs still match.
- **`--silent` with a bad argument popped an error dialog** when the bad argument came before `--silent` (parsing stopped before the flag was seen), hanging unattended scripts. Headless is now decided before parsing, and the dialog is also skipped whenever a console is attached.
- A missing or unreadable `--pack` file in headless mode exits with code 2 (bad arguments) instead of 1.
- Top bar: the upgrade button no longer sits under the update link on narrow windows.
- Tiles are marked installed as soon as an install succeeds instead of on the next launch.

### Changed
- Version bumped to **1.3.1** in `CornDownloader.csproj`, `App.manifest` and the README. The title bar, `--version`, the User-Agent, the update check and the installer file name all read it from the build.
- README: the app count is now 120, the catalog lists match the catalog, and it no longer claims every entry has a direct-URL fallback (only the entries that carry a direct URL do).

### Removed
- **Seven catalog apps that can no longer be installed** (no winget package, no working direct link): Overwolf, Valorant Tracker, CDBurnerXP, FileZilla, EqualizerAPO, DaVinci Resolve, Genshin Impact. The catalog is now 120 apps; packs that reference them import with a "not found in the catalog" notice.
- Dead code: `UpdateInfo.AssetUrl`.
- Leftovers: the `!bin/Release/**/*.exe` exception and unused patterns in `.gitignore`, the no-op `[UninstallDelete]` section in the installer script.

### Project structure
- File and folder names are now PascalCase in git as well as on disk (1.3.0 only renamed them on disk): the `CornDownloader/` folder, `MainForm.cs`, `Program.cs`, `DownloadManager.cs`, `AppCatalog.cs`, `App.manifest`, `CornDownloader.csproj`, `CornDownloader.sln`.

[1.4.3]: https://github.com/Corn-Systems/CornDownloader/compare/v1.4.2...v1.4.3
[1.4.2]: https://github.com/Corn-Systems/CornDownloader/compare/v1.4.1...v1.4.2
[1.4.1]: https://github.com/Corn-Systems/CornDownloader/compare/v1.4.0...v1.4.1
[1.4.0]: https://github.com/Corn-Systems/CornDownloader/compare/v1.3.1...v1.4.0
[1.3.1]: https://github.com/Corn-Systems/CornDownloader/compare/v1.3.0...v1.3.1

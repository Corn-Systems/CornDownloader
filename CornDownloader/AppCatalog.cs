using System;
using System.Collections.Generic;
using System.Linq;

namespace CornDownloader
{
    public class appEntry
    {
        // Matches entries across app versions (export/import packs), so it must never change
        // once assigned. Convention: the winget id if there is one, else a slug of the name.
        public string id            { get; init; }
        public string name          { get; init; }
        public string description   { get; init; }
        public string category      { get; set; }
        public string iconChar      { get; init; }
        public string wingetId      { get; init; }   // null = not on winget
        public string directUrl     { get; init; }   // null = no direct download
        public string fileName      { get; init; }   // file name for the direct download
        public bool   isRecommended { get; init; }

        // Set when the app only ships inside another one (FancyZones in PowerToys): the
        // parent's winget id. Such an entry can't be installed on its own.
        public string isBundledWith { get; init; }

        // Replaces the default silent switches of a direct-URL .exe or .msi (see
        // downloadManager.runInstallerAsync). Ignored for winget installs.
        public string silentArgs    { get; init; }

        // Optional SHA-256 (hex) of the direct download, checked before it runs. Only for
        // version-pinned URLs: a "latest" link changes content.
        public string sha256        { get; init; }

        // Set by the user at runtime.
        public string pinnedVersion  { get; set; }   // null = latest
        public bool   forceReinstall { get; set; }

        public bool isBundled        => !string.IsNullOrEmpty(isBundledWith);
        public bool hasWinget        => !string.IsNullOrEmpty(wingetId);
        public bool hasDirect        => !string.IsNullOrEmpty(directUrl) && !string.IsNullOrEmpty(fileName);
        public bool hasInstallMethod => isBundled || hasWinget || hasDirect;
    }

    public static class appCatalog
    {
        // Match by stable Id first, then by Name (for packs exported before Id existed).
        public static appEntry find(string id, string name = null) =>
            findBy(a => a.id, id) ?? findBy(a => a.name, name);

        private static appEntry findBy(Func<appEntry, string> key, string value) =>
            string.IsNullOrEmpty(value) ? null
            : all.FirstOrDefault(a => string.Equals(key(a), value, StringComparison.OrdinalIgnoreCase));

        // To add an app, add a line to its section:
        //   App(id, name, icon, description)            the id is also the winget id
        //   winget: "Other.id"                          the winget id differs from the id; "" = not on winget
        //   url: "...", file: "Setup.exe", args: "/S"   direct download, and its silent switches if the defaults don't work
        private static appEntry app(string id, string name, string icon, string description,
            string winget = null, string url = null, string file = null, string args = null,
            string bundledWith = null, bool recommended = false) => new appEntry
        {
            id = id, name = name, iconChar = icon, description = description,
            wingetId = winget == "" ? null : winget ?? id,
            directUrl = url, fileName = file, silentArgs = args,
            isBundledWith = bundledWith, isRecommended = recommended
        };

        private static appEntry[] section(string category, params appEntry[] apps)
        {
            foreach (var app in apps) app.category = category;
            return apps;
        }

        public static readonly List<appEntry> all = new[]
        {
            appCatalog.section("Browsers",
                app("Mozilla.Firefox", "Mozilla Firefox", "🦊", "Privacy-focused open-source browser", recommended: true,
                    url: "https://download.mozilla.org/?product=firefox-latest&os=win64&lang=en-US", file: "FirefoxSetup.exe"),
                app("Hibbiki.Chromium", "Chromium", "🔵", "Open-source base browser behind Chrome"),
                app("Brave.Brave", "Brave Browser", "🦁", "Privacy-first browser with ad-blocking",
                    url: "https://laptop-updates.brave.com/latest/winx64", file: "BraveSetup.exe"),
                app("Waterfox.Waterfox", "Waterfox", "🌊", "Privacy-focused Firefox-based browser"),
                app("Google.Chrome", "Google Chrome", "🌐", "Fast, secure web browser by Google",
                    url: "https://dl.google.com/chrome/install/ChromeStandaloneSetup64.exe", file: "ChromeSetup.exe"),
                app("Opera.OperaGX", "Opera GX", "🎲", "Gaming browser with CPU/RAM limiters"),
                app("TorProject.TorBrowser", "Tor Browser", "🧅", "Privacy browser that routes traffic through the Tor network"),
                app("LibreWolf.LibreWolf", "LibreWolf", "🐾", "Hardened Firefox fork with enhanced privacy and security"),
                app("minbrowser.min", "Min Browser", "◻️", "Minimal, distraction-free web browser", winget: "MinBrowser.Min"),
                app("Zen-Team.Zen-Browser", "Zen Browser", "☯️", "Firefox-based browser with a clean, modern UI"),
                app("Vivaldi.Vivaldi", "Vivaldi", "🎼", "Power-user browser with tab stacks, panels and built-in mail"),
                app("Ablaze.Floorp", "Floorp", "🌸", "Highly customizable Firefox-based browser"),
                app("MullvadVPN.MullvadBrowser", "Mullvad Browser", "🕶️", "Tor Project-built privacy browser, no Tor network required"),
                app("eloston.ungoogled-chromium", "Ungoogled Chromium", "⚪", "Chromium with Google web services stripped out")),

            appCatalog.section("Dev Tools",
                app("Microsoft.VisualStudioCode", "Visual Studio Code", "💙", "Lightweight code editor by Microsoft", recommended: true,
                    url: "https://code.visualstudio.com/sha/download?build=stable&os=win32-x64-user", file: "VSCodeSetup.exe"),
                app("Git.Git", "Git", "🔀", "Distributed version control system", recommended: true),
                app("OpenJS.NodeJS.LTS", "Node.js (LTS)", "🟢", "JavaScript runtime for server-side development"),
                // Id stays "3.12" so existing packs/presets keep matching; wingetId tracks the current release.
                // 3.12 is security-fix-only now and its last winget installer was 3.12.10 (Apr 2025).
                app("Python.Python.3.12", "Python 3", "🐍", "Popular general-purpose scripting language (3.15)", winget: "Python.Python.3.15"),
                app("Microsoft.WindowsTerminal", "Windows Terminal", "⬛", "Modern terminal with tabs, GPU acceleration"),
                app("GitHub.GitHubDesktop", "GitHub Desktop", "🐙", "GUI client for GitHub repositories",
                    url: "https://central.github.com/deployments/desktop/desktop/latest/win32", file: "GitHubDesktopSetup.exe"),
                app("Postman.Postman", "Postman", "📮", "API testing and development platform"),
                app("Docker.DockerDesktop", "Docker Desktop", "🐳", "Container platform for developers"),
                app("Microsoft.PowerShell", "PowerShell 7", "🔷", "Cross-platform task automation shell"),
                app("PyPy.PyPy", "PyPy", "🐇", "Fast, JIT-compiled Python interpreter", winget: "PyPy.PyPy.3.11"),
                app("JetBrains.Toolbox", "JetBrains Toolbox", "🧰", "Manage all JetBrains IDEs in one place"),
                app("JannisX11.Blockbench", "BlockBench", "🟫", "3D model editor for Minecraft and low-poly art"),
                app("Neovim.Neovim", "Neovim", "🖊️", "Hyperextensible Vim-based text editor"),
                app("Microsoft.WSL", "WSL (Windows Subsystem for Linux)", "🐧", "Run Linux distributions natively on Windows"),
                app("Insomnia.Insomnia", "Insomnia", "😴", "Open source API client and design platform"),
                app("HeidiSQL.HeidiSQL", "HeidiSQL", "🗄️", "Lightweight GUI for MySQL, MariaDB, PostgreSQL and more"),
                app("Microsoft.VisualStudio.2022.Community", "Visual Studio 2022 Community", "🟣", "Microsoft's full-featured IDE for .NET, C++, and more"),
                app("Rustlang.Rustup", "Rust (rustup)", "🦀", "Rust language toolchain installer and version manager"),
                app("GoLang.Go", "Go (Golang)", "🐹", "Google's fast, statically typed compiled language"),
                app("Google.AndroidStudio", "Android Studio", "🤖", "Google's official IDE for Android development"),
                app("Microsoft.VisualStudio.Community", "Visual Studio 2026 Community", "♾️", "Microsoft's full IDE for .NET, C++ and more (current release)"),
                app("Microsoft.DotNet.SDK.10", ".NET 10 SDK", "🟪", "SDK for building C#, F# and WinForms/WPF apps"),
                app("GitHub.cli", "GitHub CLI", "🐈", "Work with GitHub issues, PRs and releases from the terminal"),
                app("ZedIndustries.Zed", "Zed", "🏎️", "Fast, GPU-accelerated code editor written in Rust"),
                app("SublimeHQ.SublimeText.4", "Sublime Text 4", "🟧", "Fast, lightweight text and code editor"),
                app("Bruno.Bruno", "Bruno", "🐶", "Offline, Git-friendly open-source API client"),
                app("DBeaver.DBeaver.Community", "DBeaver Community", "🦫", "Universal database client for SQL and NoSQL"),
                app("WinMerge.WinMerge", "WinMerge", "⚖️", "Visual diff and merge for files and folders"),
                app("JanDeDobbeleer.OhMyPosh", "Oh My Posh", "💲", "Prompt theme engine for PowerShell, cmd and bash"),
                app("PuTTY.PuTTY", "PuTTY", "🐚", "Classic SSH, telnet and serial console client"),
                app("WinSCP.WinSCP", "WinSCP", "📤", "SFTP, SCP and FTP file transfer client"),
                app("Kitware.CMake", "CMake", "🔺", "Cross-platform build system generator"),
                // Id kept for pack compatibility; JDK 25 is the current LTS.
                app("EclipseAdoptium.Temurin.21.JDK", "Java 25 (Temurin JDK)", "☕", "Free OpenJDK 25 LTS build from Eclipse Adoptium", winget: "EclipseAdoptium.Temurin.25.JDK"),
                app("Oven-sh.Bun", "Bun", "🥟", "All-in-one JavaScript runtime, bundler and package manager"),
                app("Anysphere.Cursor", "Cursor", "🖱️", "AI-first code editor built on VS Code"),
                app("VSCodium.VSCodium", "VSCodium", "💠", "Telemetry-free, MIT-licensed build of VS Code"),
                app("Microsoft.VisualStudio.BuildTools", "VS Build Tools 2026", "🏗️", "MSVC compilers and MSBuild without the full IDE"),
                app("astral-sh.uv", "uv", "⚡", "Extremely fast Python package and project manager"),
                app("pnpm.pnpm", "pnpm", "📦", "Fast, disk-efficient Node.js package manager"),
                app("DenoLand.Deno", "Deno", "🦕", "Secure JavaScript and TypeScript runtime"),
                app("JesseDuffield.lazygit", "lazygit", "🦥", "Terminal UI for Git commands"),
                app("GodotEngine.GodotEngine", "Godot Engine", "🤖", "Open-source 2D and 3D game engine"),
                app("Unity.UnityHub", "Unity Hub", "🧊", "Install and manage Unity editor versions"),
                app("Ollama.Ollama", "Ollama", "🦙", "Run large language models locally"),
                app("ElementLabs.LMStudio", "LM Studio", "🧠", "Download and chat with local LLMs in a GUI"),
                app("RedHat.Podman-Desktop", "Podman Desktop", "🦭", "Daemonless container engine with a desktop UI"),
                app("Mobatek.MobaXterm", "MobaXterm", "🖥️", "Tabbed SSH/RDP client with built-in X11 server")),

            appCatalog.section("Media & Entertainment",
                // No directUrl: VideoLAN only publishes versioned file names, there is no stable "latest" exe link.
                app("VideoLAN.VLC", "VLC Media Player", "🎬", "Universal media player, plays everything", recommended: true),
                app("Spotify.Spotify", "Spotify", "🎵", "Music and podcast streaming service",
                    url: "https://download.scdn.co/SpotifySetup.exe", file: "SpotifySetup.exe"),
                app("OBSProject.OBSStudio", "OBS Studio", "📹", "Free streaming and screen recording software"),
                app("Audacity.Audacity", "Audacity", "🎙️", "Free multi-track audio editor and recorder"),
                app("HandBrake.HandBrake", "HandBrake", "📼", "Open-source video transcoder"),
                app("clsid2.mpc-hc", "MPC-HC", "▶️", "Lightweight, open-source media player"),
                // The old version-pinned codecguide.com link 404s; the Basic pack is on winget.
                app("k-lite-codec-pack", "K-Lite Codec Pack", "🎞️", "Complete codec pack for media playback", winget: "CodecGuide.K-LiteCodecPack.Basic"),
                app("Apple.iTunes", "iTunes", "🎶", "Apple's media player and device manager"),
                app("Plex.Plex", "Plex", "📺", "Media server and player for your personal collection"),
                app("Stremio.Stremio", "Stremio", "📡", "Streaming aggregator for movies, shows and web channels"),
                app("PeterPawlowski.foobar2000", "foobar2000", "🎛️", "Highly customizable audiophile music player"),
                app("DuongDieuPhap.ImageGlass", "ImageGlass", "🪞", "Lightweight, versatile image viewer for Windows"),
                app("FreeTubeApp.FreeTube", "FreeTube", "🔴", "Private, open-source YouTube desktop client", winget: "FreeTube.FreeTube"),
                app("GIMP.GIMP", "GIMP", "🖌️", "GNU Image Manipulation Program — free Photoshop alternative"),
                app("streamlink.streamlink-twitch-gui", "Streamlink Twitch GUI", "💜", "Watch Twitch streams natively without a browser", winget: "Streamlink.Streamlink.TwitchGui"),
                app("BlenderFoundation.Blender", "Blender", "🧊", "Open-source 3D modeling, animation, and rendering suite"),
                app("KDE.Kdenlive", "Kdenlive", "🎥", "Open-source multi-track video editor"),
                app("Meltytech.Shotcut", "Shotcut", "✂️", "Free cross-platform video editor"),
                app("KDE.Krita", "Krita", "🖍️", "Professional open-source digital painting"),
                app("Inkscape.Inkscape", "Inkscape", "🖋️", "Open-source vector graphics editor (SVG)"),
                app("dotPDN.PaintDotNet", "Paint.NET", "🌈", "Fast, simple image and photo editor with layers"),
                app("XBMCFoundation.Kodi", "Kodi", "🍿", "Open-source media center for your library"),
                app("yt-dlp.yt-dlp", "yt-dlp", "📥", "Command-line video and audio downloader"),
                app("shinchiro.mpv", "mpv", "🎞️", "Minimal, scriptable, high-quality media player"),
                app("Jellyfin.JellyfinMediaPlayer", "Jellyfin Media Player", "🪼", "Desktop client for your Jellyfin media server"),
                app("NickeManarin.ScreenToGif", "ScreenToGif", "🎥", "Record the screen to GIF/video with a built-in editor"),
                app("Upscayl.Upscayl", "Upscayl", "🔍", "Free AI image upscaler"),
                app("IrfanSkiljan.IrfanView", "IrfanView", "🖼️", "Fast, tiny image viewer and batch converter"),
                app("darktable.darktable", "darktable", "📷", "Open-source RAW photo editor (Lightroom alternative)"),
                app("Cockos.REAPER", "REAPER", "🎚️", "Full-featured digital audio workstation"),
                app("VB-Audio.Voicemeeter.Banana", "Voicemeeter Banana", "🍌", "Virtual audio mixer for streaming and calls"),
                app("Elgato.StreamDeck", "Elgato Stream Deck", "🎛️", "Configure Stream Deck keys, actions and plugins")),

            appCatalog.section("Productivity",
                app("Notion.Notion", "Notion", "📓", "All-in-one notes, docs, and project management"),
                app("Obsidian.Obsidian", "Obsidian", "🔮", "Markdown-based knowledge management app"),
                app("SlackTechnologies.Slack", "Slack", "💬", "Team messaging and collaboration platform",
                    url: "https://slack.com/api/desktop.latestRelease?arch=x64&variant=exe&redirect=true", file: "SlackSetup.exe"),
                app("Zoom.Zoom", "Zoom", "📞", "Video conferencing and online meetings",
                    url: "https://zoom.us/client/latest/ZoomInstallerFull.exe", file: "ZoomSetup.exe"),
                app("TheDocumentFoundation.LibreOffice", "LibreOffice", "📄", "Free open-source Office suite alternative"),
                app("Notepad++.Notepad++", "Notepad++", "📝", "Advanced text editor for Windows", recommended: true),
                app("ShareX.ShareX", "ShareX", "📸", "Powerful screenshot and screen recording tool"),
                app("FxSound.FxSound", "FxSound", "🎚️", "Audio enhancer and equalizer for Windows"),
                app("Anthropic.Claude", "Claude Desktop", "🧠", "Anthropic's Claude AI assistant desktop app"),
                app("Ferdium.Ferdium", "Ferdium", "📬", "All-in-one messaging app (Slack, WhatsApp, etc.)"),
                app("Mozilla.Thunderbird", "Thunderbird", "⚡", "Free and open source email client by Mozilla"),
                app("Stretchly.Stretchly", "Stretchly", "🧘", "Break time reminder app to reduce eye strain"),
                app("Greenshot.Greenshot", "Greenshot", "📷", "Lightweight screenshot tool with annotation support"),
                app("WhatsApp.WhatsApp", "WhatsApp Desktop", "💚", "Official WhatsApp client for Windows", winget: "9NKSQGP7F2NH"),
                app("Joplin.Joplin", "Joplin", "🗒️", "Open-source Markdown notes with encrypted sync"),
                app("Logseq.Logseq", "Logseq", "🪢", "Privacy-first outliner and knowledge base"),
                app("DigitalScholar.Zotero", "Zotero", "🎓", "Collect, organize and cite research sources"),
                app("Anki.Anki", "Anki", "🃏", "Spaced-repetition flashcards for studying"),
                app("SumatraPDF.SumatraPDF", "SumatraPDF", "📕", "Tiny, fast PDF, ePub and comic reader"),
                app("ONLYOFFICE.DesktopEditors", "ONLYOFFICE", "🧾", "Office suite with strong Word/Excel compatibility"),
                app("OpenWhisperSystems.Signal", "Signal", "📨", "End-to-end encrypted messaging and calls"),
                app("Telegram.TelegramDesktop", "Telegram", "✈️", "Fast cloud-based messenger"),
                app("Flow-Launcher.Flow-Launcher", "Flow Launcher", "🔎", "Keyboard launcher for apps, files and web search"),
                app("Espanso.Espanso", "Espanso", "✍️", "Open-source text expander for snippets"),
                app("Microsoft.Teams", "Microsoft Teams", "👥", "Chat, meetings and classes for school and work"),
                app("Element.Element", "Element", "💬", "Encrypted Matrix chat client"),
                app("OpenAI.ChatGPT", "ChatGPT Desktop", "✨", "OpenAI's desktop app for ChatGPT and Codex"),
                app("Google.GoogleDrive", "Google Drive", "📁", "Sync Google Drive files to File Explorer"),
                app("Dropbox.Dropbox", "Dropbox", "🗃️", "Cloud file sync and sharing"),
                app("Proton.ProtonDrive", "Proton Drive", "☁️", "End-to-end encrypted cloud storage"),
                app("JGraph.Draw", "draw.io", "📐", "Diagrams, flowcharts and network maps offline"),
                app("geeksoftwareGmbH.PDF24Creator", "PDF24 Creator", "📄", "Free toolbox to merge, split, compress and convert PDFs"),
                app("calibre.calibre", "calibre", "📚", "E-book library manager, converter and reader"),
                app("Xournal++.Xournal++", "Xournal++", "✍️", "Handwritten notes and PDF annotation (great with a pen)")),

            appCatalog.section("Gaming",
                app("Valve.Steam", "Steam", "🎮", "Valve's PC gaming platform and storefront", recommended: true,
                    url: "https://cdn.akamai.steamstatic.com/client/installer/SteamSetup.exe", file: "SteamSetup.exe"),
                app("EpicGames.EpicGamesLauncher", "Epic Games Launcher", "🚀", "Epic Games store and launcher",
                    url: "https://launcher-public-service-prod06.ol.epicgames.com/launcher/api/installer/download/EpicGamesLauncherInstaller.msi", file: "EpicGamesSetup.msi"),
                app("GOG.Galaxy", "GOG Galaxy", "⭐", "DRM-free game platform by CD Projekt"),
                app("ElectronicArts.EADesktop", "EA App", "🕹️", "EA's game launcher (replaces Origin)"),
                app("Ubisoft.Connect", "Ubisoft Connect", "🟦", "Ubisoft's game launcher and storefront"),
                app("Discord.Discord", "Discord", "🎧", "Voice, video, and text chat for gamers", recommended: true,
                    url: "https://discord.com/api/downloads/distributions/app/installers/latest?channel=stable&platform=win&arch=x64", file: "DiscordSetup.exe"),
                app("Guru3D.Afterburner", "MSI Afterburner", "🔥", "GPU overclocking and monitoring utility"),
                app("Playnite.Playnite", "Playnite", "📚", "Unified game library manager"),
                // winget manifest is stuck on 4.2309 (Jan 2024) and its installer URL now 404s;
                // the direct link always redirects to the current build.
                app("Medal.Medal", "Medal", "🥇", "Clip and share your best gaming moments", winget: "MedalB.V.Medal",
                    url: "https://install.medal.tv/MedalSetup.exe", file: "MedalSetup.exe"),
                app("PrismLauncher.PrismLauncher", "Prism Launcher", "🟩", "Open-source Minecraft launcher with mod support"),
                app("Mojang.MinecraftLauncher", "Minecraft Launcher", "⛏️", "Official Minecraft Java & Bedrock launcher"),
                app("Parsec.Parsec", "Parsec", "💻", "Low-latency remote desktop for gaming"),
                app("LizardByte.Sunshine", "Sunshine", "☀️", "Self-hosted game streaming host (pairs with Moonlight/Parsec)"),
                app("Microsoft.GamingApp", "Xbox App", "🏆", "Microsoft's official Xbox PC gaming app", winget: "9MV0B5HZVK9Z"),
                app("HeroicGamesLauncher.HeroicGamesLauncher", "Heroic Games Launcher", "🦸", "Open source Epic Games and GOG launcher alternative"),
                app("itch.itch", "Itch.io", "🎪", "Indie game store and launcher", winget: "ItchIo.Itch"),
                app("Blizzard.BattleNet", "Battle.net", "⚔️", "Blizzard's game launcher for WoW, Overwatch, and more",
                    url: "https://www.battle.net/download/getInstallerForGame?os=win&locale=enUS&version=LIVE&gameProgram=BATTLENET_APP", file: "BattleNetSetup.exe"),
                app("Rockstar.RockstarGamesLauncher", "Rockstar Games Launcher", "🌟", "Rockstar's launcher for GTA, RDR2, and more", winget: "RockstarGames.Launcher"),
                app("NexusMods.Vortex", "Vortex Mod Manager", "🌀", "Nexus Mods' official mod manager for hundreds of games"),
                app("ModOrganizer2.ModOrganizer2", "Mod Organizer 2", "🗂️", "Advanced mod manager for Bethesda games (Skyrim, Fallout, etc.)", winget: "ModOrganizer2.modorganizer"),
                app("CXWorld.CapFrameX", "CapFrameX", "📈", "Frame time analysis and GPU benchmarking tool"),
                app("Libretro.RetroArch", "RetroArch", "👾", "All-in-one front-end for emulators and game engines"),
                app("MoonlightGameStreamingProject.Moonlight", "Moonlight", "🌙", "Stream games from your PC (pairs with Sunshine)"),
                app("Guru3D.RTSS", "RivaTuner Statistics Server", "⏱️", "Frame-rate limiter and on-screen performance stats"),
                app("Modrinth.ModrinthApp", "Modrinth App", "🟢", "Open-source Minecraft launcher for Modrinth modpacks"),
                app("Overwolf.CurseForge", "CurseForge", "🔥", "Mod and modpack manager for Minecraft and more"),
                app("Amazon.Games", "Amazon Games", "📦", "Launcher for Prime Gaming and Amazon games"),
                app("Nvidia.GeForceNow", "GeForce NOW", "☁️", "Stream your PC game library from the cloud"),
                app("PCSX2Team.PCSX2", "PCSX2", "🕹️", "PlayStation 2 emulator"),
                app("PPSSPPTeam.PPSSPP", "PPSSPP", "🎮", "PSP emulator"),
                app("Stenzek.DuckStation", "DuckStation", "🦆", "Fast PlayStation 1 emulator"),
                app("Cemu.Cemu", "Cemu", "🍄", "Wii U emulator"),
                app("SteelSeries.GG", "SteelSeries GG", "⚙️", "Settings and Sonar audio for SteelSeries gear"),
                app("Corsair.iCUE.5", "Corsair iCUE", "🌈", "Lighting, fans and macros for Corsair hardware"),
                app("OpenRGB.OpenRGB", "OpenRGB", "🔆", "Open-source RGB control for every brand"),
                app("WhirlwindFX.SignalRgb", "SignalRGB", "💡", "Sync RGB lighting across devices and games"),
                app("Mumble.Mumble.Client", "Mumble", "🎧", "Low-latency open-source voice chat")),

            appCatalog.section("Utilities & System Tools",
                app("7zip.7zip", "7-Zip", "🗜️", "Free, high-compression archive manager", recommended: true),
                app("voidtools.Everything", "Everything Search", "🔍", "Instant file search across your entire drive"),
                app("CPUID.CPU-Z", "CPU-Z", "🖥️", "System hardware information tool"),
                app("REALiX.HWiNFO", "HWiNFO", "📊", "Comprehensive hardware diagnostics and monitoring"),
                app("CrystalDewWorld.CrystalDiskInfo", "CrystalDiskInfo", "💾", "HDD/SSD health monitoring utility"),
                app("WinDirStat.WinDirStat", "WinDirStat", "📂", "Graphical disk usage analyzer"),
                app("Microsoft.Sysinternals.Autoruns", "Autoruns", "⚙️", "Microsoft Sysinternals startup manager"),
                app("Microsoft.PowerToys", "PowerToys", "🔧", "Microsoft utilities for power users", recommended: true),
                app("TechPowerUp.GPU-Z", "GPU-Z", "🔬", "GPU hardware information and diagnostics"),
                app("RevoUninstaller.RevoUninstaller", "Revo Uninstaller", "🗑️", "Deep uninstaller that removes leftover files"),
                app("Microsoft.PCManager", "Microsoft PC Manager", "🫧", "Microsoft's official PC cleanup and boost tool", winget: "9PM860492SZD"),
                app("TGRMN.BulkRenameUtility", "Bulk Rename Utility", "✏️", "Powerful batch file renaming tool for power users", winget: "TGRMNSoftware.BulkRenameUtility"),
                // Process Hacker was abandoned upstream and renamed System Informer.
                app("ProcessHacker.ProcessHacker", "System Informer", "🪛", "Advanced process viewer and system monitor (successor to Process Hacker)", winget: "WinsiderSS.SystemInformer"),
                app("Ventoy.Ventoy", "Ventoy", "💽", "Create bootable USB drives for multiple ISOs at once"),
                app("Rufus.Rufus", "Rufus", "📀", "Create bootable USB drives from ISO files"),
                app("M2Team.NanaZip", "NanaZip", "🗃️", "Modern 7-Zip fork with Windows 11 context menu integration"),
                app("CPUID.HWMonitor", "HWMonitor", "🌡️", "Hardware temperature, voltage, and fan speed monitor"),
                app("BleachBit.BleachBit", "BleachBit", "🧹", "Open-source system cleaner and privacy tool"),
                // lghub_installer.exe only recognizes --silent, not the default flag set.
                app("Logitech.GHUB", "Logitech G HUB", "🖱️", "Configure and customize Logitech G gaming peripherals",
                    url: "https://download01.logi.com/web/ftp/pub/techsupport/gaming/lghub_installer.exe", file: "lghub_installer.exe", args: "--silent"),
                // NOTE: NVIDIA App is NOT on winget — Microsoft's validation pipeline
                // requires physical NVIDIA hardware to test against, which has blocked
                // the community package (see microsoft/winget-pkgs discussion #200910).
                // directUrl below is version-pinned (11.0.9.603) since NVIDIA does not
                // publish a stable "latest" redirect link like Firefox/Brave/VS Code do.
                // This WILL go stale — revisit periodically or replace with a small
                // scraper against nvidia.com/en-us/software/nvidia-app/ if that's worth it.
                // NVIDIA's installer uses its own switch set, not the default flags.
                app("nvidia-app", "NVIDIA App", "🟩", "GPU driver updates, game optimization, and overlay tools", winget: "",
                    url: "https://us.download.nvidia.com/nvapp/client/11.0.9.603/x64/NVIDIA_app_v11.0.9.603_x64.exe", file: "NVIDIA_app_setup.exe", args: "-s -noreboot -noeula -nofinish -passive"),
                app("Microsoft.Sysinternals.ProcessExplorer", "Process Explorer", "🧬", "Sysinternals' in-depth Task Manager replacement"),
                app("AntibodySoftware.WizTree", "WizTree", "🌳", "Extremely fast disk-space analyzer"),
                app("Klocman.BulkCrapUninstaller", "Bulk Crap Uninstaller", "♻️", "Remove many apps and their leftovers at once"),
                app("CrystalDewWorld.CrystalDiskMark", "CrystalDiskMark", "💿", "Drive read/write speed benchmark"),
                app("Wagnardsoft.DisplayDriverUninstaller", "Display Driver Uninstaller", "🧽", "Completely remove GPU drivers before a clean install"),
                app("Ditto.Ditto", "Ditto", "📎", "Clipboard history manager"),
                app("AutoHotkey.AutoHotkey", "AutoHotkey", "⌨️", "Hotkeys, macros and desktop automation scripting"),
                app("LocalSend.LocalSend", "LocalSend", "📲", "AirDrop-style file sharing over your local network"),
                // Pulled from winget-pkgs in Mar 2026 (re-add PR pending). The pinned MSI is the
                // fallback until it's back; bump it with each RustDesk release.
                app("RustDesk.RustDesk", "RustDesk", "🛰️", "Open-source remote desktop (TeamViewer alternative)",
                    url: "https://github.com/rustdesk/rustdesk/releases/download/1.5.5/rustdesk-1.5.5-x86_64.msi", file: "rustdesk-setup.msi"),
                app("qBittorrent.qBittorrent", "qBittorrent", "🧲", "Ad-free open-source BitTorrent client"),
                app("tailscale.tailscale", "Tailscale", "🔗", "Zero-config WireGuard mesh VPN between your devices", winget: "Tailscale.Tailscale"),
                app("Microsoft.Sysinternals.Suite", "Sysinternals Suite", "🧰", "Every Sysinternals tool in one folder"),
                app("Rem0o.FanControl", "Fan Control", "🌀", "Custom fan curves from any temperature sensor"),
                app("LibreHardwareMonitor.LibreHardwareMonitor", "Libre Hardware Monitor", "🌡️", "Open-source temps, fan speeds, voltages and loads"),
                app("OCBase.OCCT.Personal", "OCCT", "🔥", "CPU/GPU/RAM stress testing and stability checks"),
                app("Giorgiotani.Peazip", "PeaZip", "🫛", "Open-source archiver with 200+ formats"),
                app("FilesCommunity.Files", "Files", "🗂️", "Modern tabbed file manager for Windows"),
                app("CodeSector.TeraCopy", "TeraCopy", "📋", "Faster, verified file copying with a queue"),
                app("JAMSoftware.TreeSize.Free", "TreeSize Free", "🌳", "See which folders are eating your disk"),
                app("QL-Win.QuickLook", "QuickLook", "👁️", "Press Space to preview any file, macOS-style"),
                app("flux.flux", "f.lux", "🌙", "Warms your display at night"),
                app("Sandboxie.Plus", "Sandboxie Plus", "📦", "Run programs in an isolated sandbox"),
                app("Balena.Etcher", "balenaEtcher", "💿", "Flash OS images to USB drives and SD cards"),
                app("RaspberryPiFoundation.RaspberryPiImager", "Raspberry Pi Imager", "🍓", "Write Raspberry Pi OS and others to SD cards"),
                app("AnyDesk.AnyDesk", "AnyDesk", "🔴", "Fast remote desktop access"),
                app("TeamViewer.TeamViewer", "TeamViewer", "🔵", "Remote access and support"),
                app("angryziber.AngryIPScanner", "Angry IP Scanner", "😠", "Fast network IP and port scanner")),

            appCatalog.section("Security & Privacy",
                app("Malwarebytes.Malwarebytes", "Malwarebytes", "🛡️", "Anti-malware and threat protection"),
                app("WiresharkFoundation.Wireshark", "Wireshark", "🦈", "Network protocol analyser and packet capture"),
                app("OpenVPNTechnologies.OpenVPN", "OpenVPN", "🔒", "Open-source VPN client and server"),
                app("ProtonTechnologies.ProtonVPN", "ProtonVPN", "🔏", "Secure, privacy-first VPN by Proton", winget: "Proton.ProtonVPN"),
                app("WireGuard.WireGuard", "WireGuard", "🔐", "Fast, modern, secure VPN tunnel"),
                app("Bitwarden.Bitwarden", "Bitwarden", "🔑", "Free and open source password manager"),
                app("OO-Software.ShutUp10", "O&O ShutUp10++", "🔕", "Windows 10/11 privacy and telemetry control tool"),
                app("KeePassXCTeam.KeePassXC", "KeePassXC", "🗝️", "Offline, open-source password manager"),
                app("IDRIX.VeraCrypt", "VeraCrypt", "🏰", "Encrypted containers and full-disk encryption"),
                app("Cryptomator.Cryptomator", "Cryptomator", "☁️", "Client-side encryption for your cloud storage"),
                app("PortSwigger.BurpSuite", "Burp Suite Community", "🕷️", "Web application security testing toolkit"),
                app("MHNexus.HxD", "HxD", "🧮", "Fast hex, disk and RAM editor"),
                app("Henry++.simplewall", "simplewall", "🧱", "Lightweight firewall built on Windows Filtering Platform"),
                app("Safing.Portmaster", "Portmaster", "🚦", "Open-source application firewall and network monitor"),
                app("Oracle.VirtualBox", "VirtualBox", "📦", "Free virtual machines for labs and testing"),
                app("x64dbg.x64dbg", "x64dbg", "🐞", "Open-source debugger for reverse engineering"),
                app("WerWolv.ImHex", "ImHex", "🔣", "Hex editor for reverse engineers with pattern language"),
                app("dnSpyEx.dnSpy", "dnSpyEx", "🔬", ".NET debugger and decompiler"),
                app("SleuthKit.Autopsy", "Autopsy", "🕵️", "Digital forensics platform (The Sleuth Kit GUI)"),
                app("ZAP.ZAP", "ZAP", "⚡", "OWASP web app security scanner and proxy"),
                app("mitmproxy.mitmproxy", "mitmproxy", "🪝", "Interactive TLS-capable intercepting proxy"),
                app("Telerik.Fiddler.Classic", "Fiddler Classic", "🎻", "Free HTTP(S) debugging proxy"),
                app("Microsoft.Sysinternals.ProcessMonitor", "Process Monitor", "📡", "Live file, registry and process activity"),
                app("Microsoft.Sysinternals.Sysmon", "Sysmon", "🛰️", "Logs process, network and file events to the event log"),
                app("GnuPG.Gpg4win", "Gpg4win", "🔏", "GnuPG encryption and signing with Kleopatra"),
                app("DominikReichl.KeePass", "KeePass", "🗝️", "Classic open-source password manager"),
                app("Proton.ProtonPass", "Proton Pass", "🛂", "Open-source end-to-end encrypted password manager"),
                app("ente-io.auth-desktop", "Ente Auth", "🔢", "Open-source 2FA codes with encrypted sync"),
                app("Yubico.Authenticator", "Yubico Authenticator", "🔑", "TOTP codes stored on your YubiKey"),
                app("MullvadVPN.MullvadVPN", "Mullvad VPN", "🛡️", "Privacy-first VPN with no account email")),

            appCatalog.section("Customization",
                app("Rainmeter.Rainmeter", "Rainmeter", "🌦️", "Desktop customization with skins and widgets"),
                app("rocksdanister.LivelyWallpaper", "Lively Wallpaper", "🖼️", "Animated live wallpapers for Windows"),
                app("CharlesMilette.TranslucentTB", "TranslucentTB", "🔲", "Make your taskbar transparent or blurred"),
                app("StartIsBack.StartAllBack", "StartAllBack", "🪟", "Restore classic Windows taskbar and Start menu"),
                app("File-New-Project.EarTrumpet", "EarTrumpet", "🔊", "Per-app audio volume control for taskbar"),
                app("RamenSoftware.Windhawk", "Windhawk", "🦅", "Mod manager for Windows system tweaks"),
                app("AmN.yasb", "YASB (Yet Another Status Bar)", "📌", "Customizable Windows status bar replacement"),
                app("LGUG2Z.komorebi", "Komorebi", "🌿", "Tiling window manager for Windows"),
                app("glzr-io.glazewm", "GlazeWM", "✨", "Tiling window manager inspired by i3wm"),
                app("fancyzones-powertoys", "FancyZones (PowerToys)", "📐", "Advanced window snapping layouts — part of Microsoft PowerToys", winget: "", bundledWith: "Microsoft.PowerToys"),
                app("valinet.ExplorerPatcher", "ExplorerPatcher", "🛠️", "Restore classic Windows 10 taskbar and UI elements on Windows 11"),
                app("Armin2208.WindowsAutoNightMode", "Auto Dark Mode", "🌓", "Switch light/dark theme on a schedule or at sunset", winget: "ArminOsaj.AutoDarkMode"),
                app("Nilesoft.Shell", "Nilesoft Shell", "📑", "Rebuild and customize the Explorer right-click menu"),
                app("xanderfrangos.twinkletray", "Twinkle Tray", "🔆", "Brightness sliders for external monitors"),
                app("Seelen.SeelenUI", "Seelen UI", "🧩", "Fully customizable desktop environment layer"),
                app("Open-Shell.Open-Shell-Menu", "Open-Shell", "🐚", "Classic Start menu and Explorer tweaks"),
                app("MicaForEveryone.MicaForEveryone", "Mica For Everyone", "🪟", "Mica/acrylic backdrops on any app's title bar"),
                app("t1m0thyj.WinDynamicDesktop", "WinDynamicDesktop", "🌅", "macOS-style wallpapers that change with the sun"),
                app("glzr-io.zebar", "Zebar", "📊", "Custom status bars and widgets (pairs with GlazeWM)"))
        }.SelectMany(section => section).ToList();
    }
}

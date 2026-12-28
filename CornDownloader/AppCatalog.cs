using System;
using System.Collections.Generic;
using System.Linq;

namespace CornDownloader
{
    public class AppEntry
    {
        // Matches entries across app versions (export/import packs), so it must never change
        // once assigned. Convention: the winget id if there is one, else a slug of the name.
        public string Id            { get; init; }
        public string Name          { get; init; }
        public string Description   { get; init; }
        public string Category      { get; set; }
        public string IconChar      { get; init; }
        public string WingetId      { get; init; }   // null = not on winget
        public string DirectUrl     { get; init; }   // null = no direct download
        public string FileName      { get; init; }   // file name for the direct download
        public bool   IsRecommended { get; init; }

        // Set when the app only ships inside another one (FancyZones in PowerToys): the
        // parent's winget id. Such an entry can't be installed on its own.
        public string IsBundledWith { get; init; }

        // Replaces the default silent switches of a direct-URL .exe or .msi (see
        // DownloadManager.RunInstallerAsync). Ignored for winget installs.
        public string SilentArgs    { get; init; }

        // Optional SHA-256 (hex) of the direct download, checked before it runs. Only for
        // version-pinned URLs: a "latest" link changes content.
        public string Sha256        { get; init; }

        // Set by the user at runtime.
        public string PinnedVersion  { get; set; }   // null = latest
        public bool   ForceReinstall { get; set; }

        public bool IsBundled        => !string.IsNullOrEmpty(IsBundledWith);
        public bool HasWinget        => !string.IsNullOrEmpty(WingetId);
        public bool HasDirect        => !string.IsNullOrEmpty(DirectUrl) && !string.IsNullOrEmpty(FileName);
        public bool HasInstallMethod => IsBundled || HasWinget || HasDirect;
    }

    public static class AppCatalog
    {
        // Match by stable Id first, then by Name (for packs exported before Id existed).
        public static AppEntry Find(string id, string name = null) =>
            FindBy(a => a.Id, id) ?? FindBy(a => a.Name, name);

        private static AppEntry FindBy(Func<AppEntry, string> key, string value) =>
            string.IsNullOrEmpty(value) ? null
            : All.FirstOrDefault(a => string.Equals(key(a), value, StringComparison.OrdinalIgnoreCase));

        // To add an app, add a line to its section:
        //   App(id, name, icon, description)            the id is also the winget id
        //   winget: "Other.Id"                          the winget id differs from the id; "" = not on winget
        //   url: "...", file: "Setup.exe", args: "/S"   direct download, and its silent switches if the defaults don't work
        private static AppEntry App(string id, string name, string icon, string description,
            string winget = null, string url = null, string file = null, string args = null,
            string bundledWith = null, bool recommended = false) => new AppEntry
        {
            Id = id, Name = name, IconChar = icon, Description = description,
            WingetId = winget == "" ? null : winget ?? id,
            DirectUrl = url, FileName = file, SilentArgs = args,
            IsBundledWith = bundledWith, IsRecommended = recommended
        };

        private static AppEntry[] Section(string category, params AppEntry[] apps)
        {
            foreach (var app in apps) app.Category = category;
            return apps;
        }

        public static readonly List<AppEntry> All = new[]
        {
            Section("Browsers",
                App("Mozilla.Firefox", "Mozilla Firefox", "🦊", "Privacy-focused open-source browser", recommended: true,
                    url: "https://download.mozilla.org/?product=firefox-latest&os=win64&lang=en-US", file: "FirefoxSetup.exe"),
                App("Hibbiki.Chromium", "Chromium", "🔵", "Open-source base browser behind Chrome"),
                App("Brave.Brave", "Brave Browser", "🦁", "Privacy-first browser with ad-blocking",
                    url: "https://laptop-updates.brave.com/latest/winx64", file: "BraveSetup.exe"),
                App("Waterfox.Waterfox", "Waterfox", "🌊", "Privacy-focused Firefox-based browser"),
                App("Google.Chrome", "Google Chrome", "🌐", "Fast, secure web browser by Google",
                    url: "https://dl.google.com/chrome/install/ChromeStandaloneSetup64.exe", file: "ChromeSetup.exe"),
                App("Opera.OperaGX", "Opera GX", "🎲", "Gaming browser with CPU/RAM limiters"),
                App("TorProject.TorBrowser", "Tor Browser", "🧅", "Privacy browser that routes traffic through the Tor network"),
                App("LibreWolf.LibreWolf", "LibreWolf", "🐾", "Hardened Firefox fork with enhanced privacy and security"),
                App("minbrowser.min", "Min Browser", "◻️", "Minimal, distraction-free web browser", winget: "MinBrowser.Min"),
                App("Zen-Team.Zen-Browser", "Zen Browser", "☯️", "Firefox-based browser with a clean, modern UI"),
                App("Vivaldi.Vivaldi", "Vivaldi", "🎼", "Power-user browser with tab stacks, panels and built-in mail"),
                App("Ablaze.Floorp", "Floorp", "🌸", "Highly customizable Firefox-based browser"),
                App("MullvadVPN.MullvadBrowser", "Mullvad Browser", "🕶️", "Tor Project-built privacy browser, no Tor network required"),
                App("eloston.ungoogled-chromium", "Ungoogled Chromium", "⚪", "Chromium with Google web services stripped out")),

            Section("Dev Tools",
                App("Microsoft.VisualStudioCode", "Visual Studio Code", "💙", "Lightweight code editor by Microsoft", recommended: true,
                    url: "https://code.visualstudio.com/sha/download?build=stable&os=win32-x64-user", file: "VSCodeSetup.exe"),
                App("Git.Git", "Git", "🔀", "Distributed version control system", recommended: true),
                App("OpenJS.NodeJS.LTS", "Node.js (LTS)", "🟢", "JavaScript runtime for server-side development"),
                // Id stays "3.12" so existing packs/presets keep matching; WingetId tracks the current release.
                // 3.12 is security-fix-only now and its last winget installer was 3.12.10 (Apr 2025).
                App("Python.Python.3.12", "Python 3", "🐍", "Popular general-purpose scripting language (3.15)", winget: "Python.Python.3.15"),
                App("Microsoft.WindowsTerminal", "Windows Terminal", "⬛", "Modern terminal with tabs, GPU acceleration"),
                App("GitHub.GitHubDesktop", "GitHub Desktop", "🐙", "GUI client for GitHub repositories",
                    url: "https://central.github.com/deployments/desktop/desktop/latest/win32", file: "GitHubDesktopSetup.exe"),
                App("Postman.Postman", "Postman", "📮", "API testing and development platform"),
                App("Docker.DockerDesktop", "Docker Desktop", "🐳", "Container platform for developers"),
                App("Microsoft.PowerShell", "PowerShell 7", "🔷", "Cross-platform task automation shell"),
                App("PyPy.PyPy", "PyPy", "🐇", "Fast, JIT-compiled Python interpreter", winget: "PyPy.PyPy.3.11"),
                App("JetBrains.Toolbox", "JetBrains Toolbox", "🧰", "Manage all JetBrains IDEs in one place"),
                App("JannisX11.Blockbench", "BlockBench", "🟫", "3D model editor for Minecraft and low-poly art"),
                App("Neovim.Neovim", "Neovim", "🖊️", "Hyperextensible Vim-based text editor"),
                App("Microsoft.WSL", "WSL (Windows Subsystem for Linux)", "🐧", "Run Linux distributions natively on Windows"),
                App("Insomnia.Insomnia", "Insomnia", "😴", "Open source API client and design platform"),
                App("HeidiSQL.HeidiSQL", "HeidiSQL", "🗄️", "Lightweight GUI for MySQL, MariaDB, PostgreSQL and more"),
                App("Microsoft.VisualStudio.2022.Community", "Visual Studio 2022 Community", "🟣", "Microsoft's full-featured IDE for .NET, C++, and more"),
                App("Rustlang.Rustup", "Rust (rustup)", "🦀", "Rust language toolchain installer and version manager"),
                App("GoLang.Go", "Go (Golang)", "🐹", "Google's fast, statically typed compiled language"),
                App("Google.AndroidStudio", "Android Studio", "🤖", "Google's official IDE for Android development"),
                App("Microsoft.VisualStudio.Community", "Visual Studio 2026 Community", "♾️", "Microsoft's full IDE for .NET, C++ and more (current release)"),
                App("Microsoft.DotNet.SDK.10", ".NET 10 SDK", "🟪", "SDK for building C#, F# and WinForms/WPF apps"),
                App("GitHub.cli", "GitHub CLI", "🐈", "Work with GitHub issues, PRs and releases from the terminal"),
                App("ZedIndustries.Zed", "Zed", "🏎️", "Fast, GPU-accelerated code editor written in Rust"),
                App("SublimeHQ.SublimeText.4", "Sublime Text 4", "🟧", "Fast, lightweight text and code editor"),
                App("Bruno.Bruno", "Bruno", "🐶", "Offline, Git-friendly open-source API client"),
                App("DBeaver.DBeaver.Community", "DBeaver Community", "🦫", "Universal database client for SQL and NoSQL"),
                App("WinMerge.WinMerge", "WinMerge", "⚖️", "Visual diff and merge for files and folders"),
                App("JanDeDobbeleer.OhMyPosh", "Oh My Posh", "💲", "Prompt theme engine for PowerShell, cmd and bash"),
                App("PuTTY.PuTTY", "PuTTY", "🐚", "Classic SSH, telnet and serial console client"),
                App("WinSCP.WinSCP", "WinSCP", "📤", "SFTP, SCP and FTP file transfer client"),
                App("Kitware.CMake", "CMake", "🔺", "Cross-platform build system generator"),
                // Id kept for pack compatibility; JDK 25 is the current LTS.
                App("EclipseAdoptium.Temurin.21.JDK", "Java 25 (Temurin JDK)", "☕", "Free OpenJDK 25 LTS build from Eclipse Adoptium", winget: "EclipseAdoptium.Temurin.25.JDK"),
                App("Oven-sh.Bun", "Bun", "🥟", "All-in-one JavaScript runtime, bundler and package manager"),
                App("Anysphere.Cursor", "Cursor", "🖱️", "AI-first code editor built on VS Code"),
                App("VSCodium.VSCodium", "VSCodium", "💠", "Telemetry-free, MIT-licensed build of VS Code"),
                App("Microsoft.VisualStudio.BuildTools", "VS Build Tools 2026", "🏗️", "MSVC compilers and MSBuild without the full IDE"),
                App("astral-sh.uv", "uv", "⚡", "Extremely fast Python package and project manager"),
                App("pnpm.pnpm", "pnpm", "📦", "Fast, disk-efficient Node.js package manager"),
                App("DenoLand.Deno", "Deno", "🦕", "Secure JavaScript and TypeScript runtime"),
                App("JesseDuffield.lazygit", "lazygit", "🦥", "Terminal UI for Git commands"),
                App("GodotEngine.GodotEngine", "Godot Engine", "🤖", "Open-source 2D and 3D game engine"),
                App("Unity.UnityHub", "Unity Hub", "🧊", "Install and manage Unity editor versions"),
                App("Ollama.Ollama", "Ollama", "🦙", "Run large language models locally"),
                App("ElementLabs.LMStudio", "LM Studio", "🧠", "Download and chat with local LLMs in a GUI"),
                App("RedHat.Podman-Desktop", "Podman Desktop", "🦭", "Daemonless container engine with a desktop UI"),
                App("Mobatek.MobaXterm", "MobaXterm", "🖥️", "Tabbed SSH/RDP client with built-in X11 server")),

            Section("Media & Entertainment",
                // No DirectUrl: VideoLAN only publishes versioned file names, there is no stable "latest" exe link.
                App("VideoLAN.VLC", "VLC Media Player", "🎬", "Universal media player, plays everything", recommended: true),
                App("Spotify.Spotify", "Spotify", "🎵", "Music and podcast streaming service",
                    url: "https://download.scdn.co/SpotifySetup.exe", file: "SpotifySetup.exe"),
                App("OBSProject.OBSStudio", "OBS Studio", "📹", "Free streaming and screen recording software"),
                App("Audacity.Audacity", "Audacity", "🎙️", "Free multi-track audio editor and recorder"),
                App("HandBrake.HandBrake", "HandBrake", "📼", "Open-source video transcoder"),
                App("clsid2.mpc-hc", "MPC-HC", "▶️", "Lightweight, open-source media player"),
                // The old version-pinned codecguide.com link 404s; the Basic pack is on winget.
                App("k-lite-codec-pack", "K-Lite Codec Pack", "🎞️", "Complete codec pack for media playback", winget: "CodecGuide.K-LiteCodecPack.Basic"),
                App("Apple.iTunes", "iTunes", "🎶", "Apple's media player and device manager"),
                App("Plex.Plex", "Plex", "📺", "Media server and player for your personal collection"),
                App("Stremio.Stremio", "Stremio", "📡", "Streaming aggregator for movies, shows and web channels"),
                App("PeterPawlowski.foobar2000", "foobar2000", "🎛️", "Highly customizable audiophile music player"),
                App("DuongDieuPhap.ImageGlass", "ImageGlass", "🪞", "Lightweight, versatile image viewer for Windows"),
                App("FreeTubeApp.FreeTube", "FreeTube", "🔴", "Private, open-source YouTube desktop client", winget: "FreeTube.FreeTube"),
                App("GIMP.GIMP", "GIMP", "🖌️", "GNU Image Manipulation Program — free Photoshop alternative"),
                App("streamlink.streamlink-twitch-gui", "Streamlink Twitch GUI", "💜", "Watch Twitch streams natively without a browser", winget: "Streamlink.Streamlink.TwitchGui"),
                App("BlenderFoundation.Blender", "Blender", "🧊", "Open-source 3D modeling, animation, and rendering suite"),
                App("KDE.Kdenlive", "Kdenlive", "🎥", "Open-source multi-track video editor"),
                App("Meltytech.Shotcut", "Shotcut", "✂️", "Free cross-platform video editor"),
                App("KDE.Krita", "Krita", "🖍️", "Professional open-source digital painting"),
                App("Inkscape.Inkscape", "Inkscape", "🖋️", "Open-source vector graphics editor (SVG)"),
                App("dotPDN.PaintDotNet", "Paint.NET", "🌈", "Fast, simple image and photo editor with layers"),
                App("XBMCFoundation.Kodi", "Kodi", "🍿", "Open-source media center for your library"),
                App("yt-dlp.yt-dlp", "yt-dlp", "📥", "Command-line video and audio downloader"),
                App("shinchiro.mpv", "mpv", "🎞️", "Minimal, scriptable, high-quality media player"),
                App("Jellyfin.JellyfinMediaPlayer", "Jellyfin Media Player", "🪼", "Desktop client for your Jellyfin media server"),
                App("NickeManarin.ScreenToGif", "ScreenToGif", "🎥", "Record the screen to GIF/video with a built-in editor"),
                App("Upscayl.Upscayl", "Upscayl", "🔍", "Free AI image upscaler"),
                App("IrfanSkiljan.IrfanView", "IrfanView", "🖼️", "Fast, tiny image viewer and batch converter"),
                App("darktable.darktable", "darktable", "📷", "Open-source RAW photo editor (Lightroom alternative)"),
                App("Cockos.REAPER", "REAPER", "🎚️", "Full-featured digital audio workstation"),
                App("VB-Audio.Voicemeeter.Banana", "Voicemeeter Banana", "🍌", "Virtual audio mixer for streaming and calls"),
                App("Elgato.StreamDeck", "Elgato Stream Deck", "🎛️", "Configure Stream Deck keys, actions and plugins")),

            Section("Productivity",
                App("Notion.Notion", "Notion", "📓", "All-in-one notes, docs, and project management"),
                App("Obsidian.Obsidian", "Obsidian", "🔮", "Markdown-based knowledge management app"),
                App("SlackTechnologies.Slack", "Slack", "💬", "Team messaging and collaboration platform",
                    url: "https://slack.com/api/desktop.latestRelease?arch=x64&variant=exe&redirect=true", file: "SlackSetup.exe"),
                App("Zoom.Zoom", "Zoom", "📞", "Video conferencing and online meetings",
                    url: "https://zoom.us/client/latest/ZoomInstallerFull.exe", file: "ZoomSetup.exe"),
                App("TheDocumentFoundation.LibreOffice", "LibreOffice", "📄", "Free open-source Office suite alternative"),
                App("Notepad++.Notepad++", "Notepad++", "📝", "Advanced text editor for Windows", recommended: true),
                App("ShareX.ShareX", "ShareX", "📸", "Powerful screenshot and screen recording tool"),
                App("FxSound.FxSound", "FxSound", "🎚️", "Audio enhancer and equalizer for Windows"),
                App("Anthropic.Claude", "Claude Desktop", "🧠", "Anthropic's Claude AI assistant desktop app"),
                App("Ferdium.Ferdium", "Ferdium", "📬", "All-in-one messaging app (Slack, WhatsApp, etc.)"),
                App("Mozilla.Thunderbird", "Thunderbird", "⚡", "Free and open source email client by Mozilla"),
                App("Stretchly.Stretchly", "Stretchly", "🧘", "Break time reminder app to reduce eye strain"),
                App("Greenshot.Greenshot", "Greenshot", "📷", "Lightweight screenshot tool with annotation support"),
                App("WhatsApp.WhatsApp", "WhatsApp Desktop", "💚", "Official WhatsApp client for Windows", winget: "9NKSQGP7F2NH"),
                App("Joplin.Joplin", "Joplin", "🗒️", "Open-source Markdown notes with encrypted sync"),
                App("Logseq.Logseq", "Logseq", "🪢", "Privacy-first outliner and knowledge base"),
                App("DigitalScholar.Zotero", "Zotero", "🎓", "Collect, organize and cite research sources"),
                App("Anki.Anki", "Anki", "🃏", "Spaced-repetition flashcards for studying"),
                App("SumatraPDF.SumatraPDF", "SumatraPDF", "📕", "Tiny, fast PDF, ePub and comic reader"),
                App("ONLYOFFICE.DesktopEditors", "ONLYOFFICE", "🧾", "Office suite with strong Word/Excel compatibility"),
                App("OpenWhisperSystems.Signal", "Signal", "📨", "End-to-end encrypted messaging and calls"),
                App("Telegram.TelegramDesktop", "Telegram", "✈️", "Fast cloud-based messenger"),
                App("Flow-Launcher.Flow-Launcher", "Flow Launcher", "🔎", "Keyboard launcher for apps, files and web search"),
                App("Espanso.Espanso", "Espanso", "✍️", "Open-source text expander for snippets"),
                App("Microsoft.Teams", "Microsoft Teams", "👥", "Chat, meetings and classes for school and work"),
                App("Element.Element", "Element", "💬", "Encrypted Matrix chat client"),
                App("OpenAI.ChatGPT", "ChatGPT Desktop", "✨", "OpenAI's desktop app for ChatGPT and Codex"),
                App("Google.GoogleDrive", "Google Drive", "📁", "Sync Google Drive files to File Explorer"),
                App("Dropbox.Dropbox", "Dropbox", "🗃️", "Cloud file sync and sharing"),
                App("Proton.ProtonDrive", "Proton Drive", "☁️", "End-to-end encrypted cloud storage"),
                App("JGraph.Draw", "draw.io", "📐", "Diagrams, flowcharts and network maps offline"),
                App("geeksoftwareGmbH.PDF24Creator", "PDF24 Creator", "📄", "Free toolbox to merge, split, compress and convert PDFs"),
                App("calibre.calibre", "calibre", "📚", "E-book library manager, converter and reader"),
                App("Xournal++.Xournal++", "Xournal++", "✍️", "Handwritten notes and PDF annotation (great with a pen)")),

            Section("Gaming",
                App("Valve.Steam", "Steam", "🎮", "Valve's PC gaming platform and storefront", recommended: true,
                    url: "https://cdn.akamai.steamstatic.com/client/installer/SteamSetup.exe", file: "SteamSetup.exe"),
                App("EpicGames.EpicGamesLauncher", "Epic Games Launcher", "🚀", "Epic Games store and launcher",
                    url: "https://launcher-public-service-prod06.ol.epicgames.com/launcher/api/installer/download/EpicGamesLauncherInstaller.msi", file: "EpicGamesSetup.msi"),
                App("GOG.Galaxy", "GOG Galaxy", "⭐", "DRM-free game platform by CD Projekt"),
                App("ElectronicArts.EADesktop", "EA App", "🕹️", "EA's game launcher (replaces Origin)"),
                App("Ubisoft.Connect", "Ubisoft Connect", "🟦", "Ubisoft's game launcher and storefront"),
                App("Discord.Discord", "Discord", "🎧", "Voice, video, and text chat for gamers", recommended: true,
                    url: "https://discord.com/api/downloads/distributions/app/installers/latest?channel=stable&platform=win&arch=x64", file: "DiscordSetup.exe"),
                App("Guru3D.Afterburner", "MSI Afterburner", "🔥", "GPU overclocking and monitoring utility"),
                App("Playnite.Playnite", "Playnite", "📚", "Unified game library manager"),
                // winget manifest is stuck on 4.2309 (Jan 2024) and its installer URL now 404s;
                // the direct link always redirects to the current build.
                App("Medal.Medal", "Medal", "🥇", "Clip and share your best gaming moments", winget: "MedalB.V.Medal",
                    url: "https://install.medal.tv/MedalSetup.exe", file: "MedalSetup.exe"),
                App("PrismLauncher.PrismLauncher", "Prism Launcher", "🟩", "Open-source Minecraft launcher with mod support"),
                App("Mojang.MinecraftLauncher", "Minecraft Launcher", "⛏️", "Official Minecraft Java & Bedrock launcher"),
                App("Parsec.Parsec", "Parsec", "💻", "Low-latency remote desktop for gaming"),
                App("LizardByte.Sunshine", "Sunshine", "☀️", "Self-hosted game streaming host (pairs with Moonlight/Parsec)"),
                App("Microsoft.GamingApp", "Xbox App", "🏆", "Microsoft's official Xbox PC gaming app", winget: "9MV0B5HZVK9Z"),
                App("HeroicGamesLauncher.HeroicGamesLauncher", "Heroic Games Launcher", "🦸", "Open source Epic Games and GOG launcher alternative"),
                App("itch.itch", "Itch.io", "🎪", "Indie game store and launcher", winget: "ItchIo.Itch"),
                App("Blizzard.BattleNet", "Battle.net", "⚔️", "Blizzard's game launcher for WoW, Overwatch, and more",
                    url: "https://www.battle.net/download/getInstallerForGame?os=win&locale=enUS&version=LIVE&gameProgram=BATTLENET_APP", file: "BattleNetSetup.exe"),
                App("Rockstar.RockstarGamesLauncher", "Rockstar Games Launcher", "🌟", "Rockstar's launcher for GTA, RDR2, and more", winget: "RockstarGames.Launcher"),
                App("NexusMods.Vortex", "Vortex Mod Manager", "🌀", "Nexus Mods' official mod manager for hundreds of games"),
                App("ModOrganizer2.ModOrganizer2", "Mod Organizer 2", "🗂️", "Advanced mod manager for Bethesda games (Skyrim, Fallout, etc.)", winget: "ModOrganizer2.modorganizer"),
                App("CXWorld.CapFrameX", "CapFrameX", "📈", "Frame time analysis and GPU benchmarking tool"),
                App("Libretro.RetroArch", "RetroArch", "👾", "All-in-one front-end for emulators and game engines"),
                App("MoonlightGameStreamingProject.Moonlight", "Moonlight", "🌙", "Stream games from your PC (pairs with Sunshine)"),
                App("Guru3D.RTSS", "RivaTuner Statistics Server", "⏱️", "Frame-rate limiter and on-screen performance stats"),
                App("Modrinth.ModrinthApp", "Modrinth App", "🟢", "Open-source Minecraft launcher for Modrinth modpacks"),
                App("Overwolf.CurseForge", "CurseForge", "🔥", "Mod and modpack manager for Minecraft and more"),
                App("Amazon.Games", "Amazon Games", "📦", "Launcher for Prime Gaming and Amazon games"),
                App("Nvidia.GeForceNow", "GeForce NOW", "☁️", "Stream your PC game library from the cloud"),
                App("PCSX2Team.PCSX2", "PCSX2", "🕹️", "PlayStation 2 emulator"),
                App("PPSSPPTeam.PPSSPP", "PPSSPP", "🎮", "PSP emulator"),
                App("Stenzek.DuckStation", "DuckStation", "🦆", "Fast PlayStation 1 emulator"),
                App("Cemu.Cemu", "Cemu", "🍄", "Wii U emulator"),
                App("SteelSeries.GG", "SteelSeries GG", "⚙️", "Settings and Sonar audio for SteelSeries gear"),
                App("Corsair.iCUE.5", "Corsair iCUE", "🌈", "Lighting, fans and macros for Corsair hardware"),
                App("OpenRGB.OpenRGB", "OpenRGB", "🔆", "Open-source RGB control for every brand"),
                App("WhirlwindFX.SignalRgb", "SignalRGB", "💡", "Sync RGB lighting across devices and games"),
                App("Mumble.Mumble.Client", "Mumble", "🎧", "Low-latency open-source voice chat")),

            Section("Utilities & System Tools",
                App("7zip.7zip", "7-Zip", "🗜️", "Free, high-compression archive manager", recommended: true),
                App("voidtools.Everything", "Everything Search", "🔍", "Instant file search across your entire drive"),
                App("CPUID.CPU-Z", "CPU-Z", "🖥️", "System hardware information tool"),
                App("REALiX.HWiNFO", "HWiNFO", "📊", "Comprehensive hardware diagnostics and monitoring"),
                App("CrystalDewWorld.CrystalDiskInfo", "CrystalDiskInfo", "💾", "HDD/SSD health monitoring utility"),
                App("WinDirStat.WinDirStat", "WinDirStat", "📂", "Graphical disk usage analyzer"),
                App("Microsoft.Sysinternals.Autoruns", "Autoruns", "⚙️", "Microsoft Sysinternals startup manager"),
                App("Microsoft.PowerToys", "PowerToys", "🔧", "Microsoft utilities for power users", recommended: true),
                App("TechPowerUp.GPU-Z", "GPU-Z", "🔬", "GPU hardware information and diagnostics"),
                App("RevoUninstaller.RevoUninstaller", "Revo Uninstaller", "🗑️", "Deep uninstaller that removes leftover files"),
                App("Microsoft.PCManager", "Microsoft PC Manager", "🫧", "Microsoft's official PC cleanup and boost tool", winget: "9PM860492SZD"),
                App("TGRMN.BulkRenameUtility", "Bulk Rename Utility", "✏️", "Powerful batch file renaming tool for power users", winget: "TGRMNSoftware.BulkRenameUtility"),
                // Process Hacker was abandoned upstream and renamed System Informer.
                App("ProcessHacker.ProcessHacker", "System Informer", "🪛", "Advanced process viewer and system monitor (successor to Process Hacker)", winget: "WinsiderSS.SystemInformer"),
                App("Ventoy.Ventoy", "Ventoy", "💽", "Create bootable USB drives for multiple ISOs at once"),
                App("Rufus.Rufus", "Rufus", "📀", "Create bootable USB drives from ISO files"),
                App("M2Team.NanaZip", "NanaZip", "🗃️", "Modern 7-Zip fork with Windows 11 context menu integration"),
                App("CPUID.HWMonitor", "HWMonitor", "🌡️", "Hardware temperature, voltage, and fan speed monitor"),
                App("BleachBit.BleachBit", "BleachBit", "🧹", "Open-source system cleaner and privacy tool"),
                // lghub_installer.exe only recognizes --silent, not the default flag set.
                App("Logitech.GHUB", "Logitech G HUB", "🖱️", "Configure and customize Logitech G gaming peripherals",
                    url: "https://download01.logi.com/web/ftp/pub/techsupport/gaming/lghub_installer.exe", file: "lghub_installer.exe", args: "--silent"),
                // NOTE: NVIDIA App is NOT on winget — Microsoft's validation pipeline
                // requires physical NVIDIA hardware to test against, which has blocked
                // the community package (see microsoft/winget-pkgs discussion #200910).
                // DirectUrl below is version-pinned (11.0.9.603) since NVIDIA does not
                // publish a stable "latest" redirect link like Firefox/Brave/VS Code do.
                // This WILL go stale — revisit periodically or replace with a small
                // scraper against nvidia.com/en-us/software/nvidia-app/ if that's worth it.
                // NVIDIA's installer uses its own switch set, not the default flags.
                App("nvidia-app", "NVIDIA App", "🟩", "GPU driver updates, game optimization, and overlay tools", winget: "",
                    url: "https://us.download.nvidia.com/nvapp/client/11.0.9.603/x64/NVIDIA_app_v11.0.9.603_x64.exe", file: "NVIDIA_app_setup.exe", args: "-s -noreboot -noeula -nofinish -passive"),
                App("Microsoft.Sysinternals.ProcessExplorer", "Process Explorer", "🧬", "Sysinternals' in-depth Task Manager replacement"),
                App("AntibodySoftware.WizTree", "WizTree", "🌳", "Extremely fast disk-space analyzer"),
                App("Klocman.BulkCrapUninstaller", "Bulk Crap Uninstaller", "♻️", "Remove many apps and their leftovers at once"),
                App("CrystalDewWorld.CrystalDiskMark", "CrystalDiskMark", "💿", "Drive read/write speed benchmark"),
                App("Wagnardsoft.DisplayDriverUninstaller", "Display Driver Uninstaller", "🧽", "Completely remove GPU drivers before a clean install"),
                App("Ditto.Ditto", "Ditto", "📎", "Clipboard history manager"),
                App("AutoHotkey.AutoHotkey", "AutoHotkey", "⌨️", "Hotkeys, macros and desktop automation scripting"),
                App("LocalSend.LocalSend", "LocalSend", "📲", "AirDrop-style file sharing over your local network"),
                // Pulled from winget-pkgs in Mar 2026 (re-add PR pending). The pinned MSI is the
                // fallback until it's back; bump it with each RustDesk release.
                App("RustDesk.RustDesk", "RustDesk", "🛰️", "Open-source remote desktop (TeamViewer alternative)",
                    url: "https://github.com/rustdesk/rustdesk/releases/download/1.5.5/rustdesk-1.5.5-x86_64.msi", file: "rustdesk-setup.msi"),
                App("qBittorrent.qBittorrent", "qBittorrent", "🧲", "Ad-free open-source BitTorrent client"),
                App("tailscale.tailscale", "Tailscale", "🔗", "Zero-config WireGuard mesh VPN between your devices", winget: "Tailscale.Tailscale"),
                App("Microsoft.Sysinternals.Suite", "Sysinternals Suite", "🧰", "Every Sysinternals tool in one folder"),
                App("Rem0o.FanControl", "Fan Control", "🌀", "Custom fan curves from any temperature sensor"),
                App("LibreHardwareMonitor.LibreHardwareMonitor", "Libre Hardware Monitor", "🌡️", "Open-source temps, fan speeds, voltages and loads"),
                App("OCBase.OCCT.Personal", "OCCT", "🔥", "CPU/GPU/RAM stress testing and stability checks"),
                App("Giorgiotani.Peazip", "PeaZip", "🫛", "Open-source archiver with 200+ formats"),
                App("FilesCommunity.Files", "Files", "🗂️", "Modern tabbed file manager for Windows"),
                App("CodeSector.TeraCopy", "TeraCopy", "📋", "Faster, verified file copying with a queue"),
                App("JAMSoftware.TreeSize.Free", "TreeSize Free", "🌳", "See which folders are eating your disk"),
                App("QL-Win.QuickLook", "QuickLook", "👁️", "Press Space to preview any file, macOS-style"),
                App("flux.flux", "f.lux", "🌙", "Warms your display at night"),
                App("Sandboxie.Plus", "Sandboxie Plus", "📦", "Run programs in an isolated sandbox"),
                App("Balena.Etcher", "balenaEtcher", "💿", "Flash OS images to USB drives and SD cards"),
                App("RaspberryPiFoundation.RaspberryPiImager", "Raspberry Pi Imager", "🍓", "Write Raspberry Pi OS and others to SD cards"),
                App("AnyDesk.AnyDesk", "AnyDesk", "🔴", "Fast remote desktop access"),
                App("TeamViewer.TeamViewer", "TeamViewer", "🔵", "Remote access and support"),
                App("angryziber.AngryIPScanner", "Angry IP Scanner", "😠", "Fast network IP and port scanner")),

            Section("Security & Privacy",
                App("Malwarebytes.Malwarebytes", "Malwarebytes", "🛡️", "Anti-malware and threat protection"),
                App("WiresharkFoundation.Wireshark", "Wireshark", "🦈", "Network protocol analyser and packet capture"),
                App("OpenVPNTechnologies.OpenVPN", "OpenVPN", "🔒", "Open-source VPN client and server"),
                App("ProtonTechnologies.ProtonVPN", "ProtonVPN", "🔏", "Secure, privacy-first VPN by Proton", winget: "Proton.ProtonVPN"),
                App("WireGuard.WireGuard", "WireGuard", "🔐", "Fast, modern, secure VPN tunnel"),
                App("Bitwarden.Bitwarden", "Bitwarden", "🔑", "Free and open source password manager"),
                App("OO-Software.ShutUp10", "O&O ShutUp10++", "🔕", "Windows 10/11 privacy and telemetry control tool"),
                App("KeePassXCTeam.KeePassXC", "KeePassXC", "🗝️", "Offline, open-source password manager"),
                App("IDRIX.VeraCrypt", "VeraCrypt", "🏰", "Encrypted containers and full-disk encryption"),
                App("Cryptomator.Cryptomator", "Cryptomator", "☁️", "Client-side encryption for your cloud storage"),
                App("PortSwigger.BurpSuite", "Burp Suite Community", "🕷️", "Web application security testing toolkit"),
                App("MHNexus.HxD", "HxD", "🧮", "Fast hex, disk and RAM editor"),
                App("Henry++.simplewall", "simplewall", "🧱", "Lightweight firewall built on Windows Filtering Platform"),
                App("Safing.Portmaster", "Portmaster", "🚦", "Open-source application firewall and network monitor"),
                App("Oracle.VirtualBox", "VirtualBox", "📦", "Free virtual machines for labs and testing"),
                App("x64dbg.x64dbg", "x64dbg", "🐞", "Open-source debugger for reverse engineering"),
                App("WerWolv.ImHex", "ImHex", "🔣", "Hex editor for reverse engineers with pattern language"),
                App("dnSpyEx.dnSpy", "dnSpyEx", "🔬", ".NET debugger and decompiler"),
                App("SleuthKit.Autopsy", "Autopsy", "🕵️", "Digital forensics platform (The Sleuth Kit GUI)"),
                App("ZAP.ZAP", "ZAP", "⚡", "OWASP web app security scanner and proxy"),
                App("mitmproxy.mitmproxy", "mitmproxy", "🪝", "Interactive TLS-capable intercepting proxy"),
                App("Telerik.Fiddler.Classic", "Fiddler Classic", "🎻", "Free HTTP(S) debugging proxy"),
                App("Microsoft.Sysinternals.ProcessMonitor", "Process Monitor", "📡", "Live file, registry and process activity"),
                App("Microsoft.Sysinternals.Sysmon", "Sysmon", "🛰️", "Logs process, network and file events to the event log"),
                App("GnuPG.Gpg4win", "Gpg4win", "🔏", "GnuPG encryption and signing with Kleopatra"),
                App("DominikReichl.KeePass", "KeePass", "🗝️", "Classic open-source password manager"),
                App("Proton.ProtonPass", "Proton Pass", "🛂", "Open-source end-to-end encrypted password manager"),
                App("ente-io.auth-desktop", "Ente Auth", "🔢", "Open-source 2FA codes with encrypted sync"),
                App("Yubico.Authenticator", "Yubico Authenticator", "🔑", "TOTP codes stored on your YubiKey"),
                App("MullvadVPN.MullvadVPN", "Mullvad VPN", "🛡️", "Privacy-first VPN with no account email")),

            Section("Customization",
                App("Rainmeter.Rainmeter", "Rainmeter", "🌦️", "Desktop customization with skins and widgets"),
                App("rocksdanister.LivelyWallpaper", "Lively Wallpaper", "🖼️", "Animated live wallpapers for Windows"),
                App("CharlesMilette.TranslucentTB", "TranslucentTB", "🔲", "Make your taskbar transparent or blurred"),
                App("StartIsBack.StartAllBack", "StartAllBack", "🪟", "Restore classic Windows taskbar and Start menu"),
                App("File-New-Project.EarTrumpet", "EarTrumpet", "🔊", "Per-app audio volume control for taskbar"),
                App("RamenSoftware.Windhawk", "Windhawk", "🦅", "Mod manager for Windows system tweaks"),
                App("AmN.yasb", "YASB (Yet Another Status Bar)", "📌", "Customizable Windows status bar replacement"),
                App("LGUG2Z.komorebi", "Komorebi", "🌿", "Tiling window manager for Windows"),
                App("glzr-io.glazewm", "GlazeWM", "✨", "Tiling window manager inspired by i3wm"),
                App("fancyzones-powertoys", "FancyZones (PowerToys)", "📐", "Advanced window snapping layouts — part of Microsoft PowerToys", winget: "", bundledWith: "Microsoft.PowerToys"),
                App("valinet.ExplorerPatcher", "ExplorerPatcher", "🛠️", "Restore classic Windows 10 taskbar and UI elements on Windows 11"),
                App("Armin2208.WindowsAutoNightMode", "Auto Dark Mode", "🌓", "Switch light/dark theme on a schedule or at sunset", winget: "ArminOsaj.AutoDarkMode"),
                App("Nilesoft.Shell", "Nilesoft Shell", "📑", "Rebuild and customize the Explorer right-click menu"),
                App("xanderfrangos.twinkletray", "Twinkle Tray", "🔆", "Brightness sliders for external monitors"),
                App("Seelen.SeelenUI", "Seelen UI", "🧩", "Fully customizable desktop environment layer"),
                App("Open-Shell.Open-Shell-Menu", "Open-Shell", "🐚", "Classic Start menu and Explorer tweaks"),
                App("MicaForEveryone.MicaForEveryone", "Mica For Everyone", "🪟", "Mica/acrylic backdrops on any app's title bar"),
                App("t1m0thyj.WinDynamicDesktop", "WinDynamicDesktop", "🌅", "macOS-style wallpapers that change with the sun"),
                App("glzr-io.zebar", "Zebar", "📊", "Custom status bars and widgets (pairs with GlazeWM)"))
        }.SelectMany(section => section).ToList();
    }
}

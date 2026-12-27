using System;
using System.Collections.Generic;
using System.Linq;

namespace CornDownloader
{
    public class AppEntry
    {
        /// <summary>
        /// Stable identifier used to match entries across app versions — e.g. for
        /// export/import "packs". Unlike Name, this is never shown in the UI and should
        /// never change once assigned, so a future rename of Name doesn't orphan
        /// previously-exported packs. Convention: WingetId if present, else a slug of Name.
        /// </summary>
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Category { get; set; }
        public string WingetId { get; set; }          // null if not available
        public string DirectUrl { get; set; }          // null if not available
        public string FileName { get; set; }           // for direct downloads
        public string IconChar { get; set; }           // emoji icon
        public bool IsRecommended { get; set; }        // included in Recommended preset
        public string PinnedVersion { get; set; }      // null = latest; set by user at runtime
        /// <summary>
        /// When non-null, this entry is bundled inside another app (e.g. FancyZones inside PowerToys).
        /// The value is the WingetId of the parent app. This entry cannot be installed standalone.
        /// </summary>
        public string IsBundledWith { get; set; }
        public bool   ForceReinstall { get; set; }   // runtime-only; set by user via right-click
        /// <summary>
        /// Overrides the default silent-install argument string ("/S /silent /quiet /passive
        /// /norestart") used for direct-URL EXE installs. Set this when an installer's
        /// technology (Inno Setup, Squirrel, a custom bootstrapper, etc.) doesn't honor the
        /// default flags. Null = use the default. For .msi files it replaces "/passive
        /// /norestart" on the msiexec command line. Ignored for winget installs.
        /// </summary>
        public string SilentArgs { get; set; }
        /// <summary>
        /// Optional SHA-256 (hex) of the direct-URL file. When set, the download is verified
        /// before the installer runs. Only useful for version-pinned URLs (NVIDIA App etc.);
        /// "latest" redirect links change content and must leave this null.
        /// </summary>
        public string Sha256 { get; set; }

        /// <summary>True if this entry has at least one working install path.</summary>
        public bool HasInstallMethod =>
            !string.IsNullOrEmpty(IsBundledWith) ||
            !string.IsNullOrEmpty(WingetId) ||
            (!string.IsNullOrEmpty(DirectUrl) && !string.IsNullOrEmpty(FileName));
    }

    public static class AppCatalog
    {
        /// <summary>Match by stable Id first, then by Name (for packs exported before Id existed).</summary>
        public static AppEntry Find(string id, string name = null)
        {
            AppEntry entry = null;
            if (!string.IsNullOrEmpty(id))
                entry = All.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
            if (entry == null && !string.IsNullOrEmpty(name))
                entry = All.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
            return entry;
        }

        public static readonly List<AppEntry> All = new List<AppEntry>
        {
            // ── BROWSERS ──────────────────────────────────────────────────────

            new AppEntry {
                Id = "Mozilla.Firefox",
                Name = "Mozilla Firefox", Category = "Browsers", IconChar = "🦊",
                Description = "Privacy-focused open-source browser",
                WingetId = "Mozilla.Firefox",
                DirectUrl = "https://download.mozilla.org/?product=firefox-latest&os=win64&lang=en-US",
                FileName = "FirefoxSetup.exe",
                IsRecommended = true
            },
            new AppEntry {
                Id = "Hibbiki.Chromium",
                Name = "Chromium", Category = "Browsers", IconChar = "🔵",
                Description = "Open-source base browser behind Chrome",
                WingetId = "Hibbiki.Chromium",
            },

            new AppEntry {
                Id = "Brave.Brave",
                Name = "Brave Browser", Category = "Browsers", IconChar = "🦁",
                Description = "Privacy-first browser with ad-blocking",
                WingetId = "Brave.Brave",
                DirectUrl = "https://laptop-updates.brave.com/latest/winx64",
                FileName = "BraveSetup.exe",
            },



            // ── DEV TOOLS ─────────────────────────────────────────────────────
            new AppEntry {
                Id = "Microsoft.VisualStudioCode",
                Name = "Visual Studio Code", Category = "Dev Tools", IconChar = "💙",
                Description = "Lightweight code editor by Microsoft",
                WingetId = "Microsoft.VisualStudioCode",
                DirectUrl = "https://code.visualstudio.com/sha/download?build=stable&os=win32-x64-user",
                FileName = "VSCodeSetup.exe",
                IsRecommended = true
            },
            new AppEntry {
                Id = "Git.Git",
                Name = "Git", Category = "Dev Tools", IconChar = "🔀",
                Description = "Distributed version control system",
                WingetId = "Git.Git",
                IsRecommended = true
            },
            new AppEntry {
                Id = "OpenJS.NodeJS.LTS",
                Name = "Node.js (LTS)", Category = "Dev Tools", IconChar = "🟢",
                Description = "JavaScript runtime for server-side development",
                WingetId = "OpenJS.NodeJS.LTS",
            },
            new AppEntry {
                Id = "Python.Python.3.12",
                // Id stays "3.12" so existing packs/presets keep matching; WingetId tracks the current release.
                // 3.12 is security-fix-only now and its last winget installer was 3.12.10 (Apr 2025).
                Name = "Python 3", Category = "Dev Tools", IconChar = "🐍",
                Description = "Popular general-purpose scripting language (3.15)",
                WingetId = "Python.Python.3.15",
            },
            new AppEntry {
                Id = "Microsoft.WindowsTerminal",
                Name = "Windows Terminal", Category = "Dev Tools", IconChar = "⬛",
                Description = "Modern terminal with tabs, GPU acceleration",
                WingetId = "Microsoft.WindowsTerminal",
            },
            new AppEntry {
                Id = "GitHub.GitHubDesktop",
                Name = "GitHub Desktop", Category = "Dev Tools", IconChar = "🐙",
                Description = "GUI client for GitHub repositories",
                WingetId = "GitHub.GitHubDesktop",
                DirectUrl = "https://central.github.com/deployments/desktop/desktop/latest/win32",
                FileName = "GitHubDesktopSetup.exe",
            },
            new AppEntry {
                Id = "Postman.Postman",
                Name = "Postman", Category = "Dev Tools", IconChar = "📮",
                Description = "API testing and development platform",
                WingetId = "Postman.Postman",
            },
            new AppEntry {
                Id = "Docker.DockerDesktop",
                Name = "Docker Desktop", Category = "Dev Tools", IconChar = "🐳",
                Description = "Container platform for developers",
                WingetId = "Docker.DockerDesktop",
            },

            new AppEntry {
                Id = "Microsoft.PowerShell",
                Name = "PowerShell 7", Category = "Dev Tools", IconChar = "🔷",
                Description = "Cross-platform task automation shell",
                WingetId = "Microsoft.PowerShell",
            },

            // ── MEDIA & ENTERTAINMENT ─────────────────────────────────────────
            new AppEntry {
                Id = "VideoLAN.VLC",
                Name = "VLC Media Player", Category = "Media & Entertainment", IconChar = "🎬",
                Description = "Universal media player, plays everything",
                // No DirectUrl: VideoLAN only publishes versioned file names, there is no stable "latest" exe link.
                WingetId = "VideoLAN.VLC",
                IsRecommended = true
            },
            new AppEntry {
                Id = "Spotify.Spotify",
                Name = "Spotify", Category = "Media & Entertainment", IconChar = "🎵",
                Description = "Music and podcast streaming service",
                WingetId = "Spotify.Spotify",
                DirectUrl = "https://download.scdn.co/SpotifySetup.exe",
                FileName = "SpotifySetup.exe",
            },
            new AppEntry {
                Id = "OBSProject.OBSStudio",
                Name = "OBS Studio", Category = "Media & Entertainment", IconChar = "📹",
                Description = "Free streaming and screen recording software",
                WingetId = "OBSProject.OBSStudio",
            },
            new AppEntry {
                Id = "Audacity.Audacity",
                Name = "Audacity", Category = "Media & Entertainment", IconChar = "🎙️",
                Description = "Free multi-track audio editor and recorder",
                WingetId = "Audacity.Audacity",
            },
            new AppEntry {
                Id = "HandBrake.HandBrake",
                Name = "HandBrake", Category = "Media & Entertainment", IconChar = "📼",
                Description = "Open-source video transcoder",
                WingetId = "HandBrake.HandBrake",
            },
            new AppEntry {
                Id = "clsid2.mpc-hc",
                Name = "MPC-HC", Category = "Media & Entertainment", IconChar = "▶️",
                Description = "Lightweight, open-source media player",
                WingetId = "clsid2.mpc-hc",
            },
            new AppEntry {
                Id = "k-lite-codec-pack",
                Name = "K-Lite Codec Pack", Category = "Media & Entertainment", IconChar = "🎞️",
                Description = "Complete codec pack for media playback",
                // The old version-pinned codecguide.com link 404s; the Basic pack is on winget.
                WingetId = "CodecGuide.K-LiteCodecPack.Basic",
            },
            new AppEntry {
                Id = "Apple.iTunes",
                Name = "iTunes", Category = "Media & Entertainment", IconChar = "🎶",
                Description = "Apple's media player and device manager",
                WingetId = "Apple.iTunes",
            },

            // ── PRODUCTIVITY ──────────────────────────────────────────────────
            new AppEntry {
                Id = "Notion.Notion",
                Name = "Notion", Category = "Productivity", IconChar = "📓",
                Description = "All-in-one notes, docs, and project management",
                WingetId = "Notion.Notion",
            },
            new AppEntry {
                Id = "Obsidian.Obsidian",
                Name = "Obsidian", Category = "Productivity", IconChar = "🔮",
                Description = "Markdown-based knowledge management app",
                WingetId = "Obsidian.Obsidian",
            },
            new AppEntry {
                Id = "SlackTechnologies.Slack",
                Name = "Slack", Category = "Productivity", IconChar = "💬",
                Description = "Team messaging and collaboration platform",
                WingetId = "SlackTechnologies.Slack",
                DirectUrl = "https://slack.com/api/desktop.latestRelease?arch=x64&variant=exe&redirect=true",
                FileName = "SlackSetup.exe",
            },

            new AppEntry {
                Id = "Zoom.Zoom",
                Name = "Zoom", Category = "Productivity", IconChar = "📞",
                Description = "Video conferencing and online meetings",
                WingetId = "Zoom.Zoom",
                DirectUrl = "https://zoom.us/client/latest/ZoomInstallerFull.exe",
                FileName = "ZoomSetup.exe",
            },
            new AppEntry {
                Id = "TheDocumentFoundation.LibreOffice",
                Name = "LibreOffice", Category = "Productivity", IconChar = "📄",
                Description = "Free open-source Office suite alternative",
                WingetId = "TheDocumentFoundation.LibreOffice",
            },
            new AppEntry {
                Id = "Notepad++.Notepad++",
                Name = "Notepad++", Category = "Productivity", IconChar = "📝",
                Description = "Advanced text editor for Windows",
                WingetId = "Notepad++.Notepad++",
                IsRecommended = true
            },
            new AppEntry {
                Id = "ShareX.ShareX",
                Name = "ShareX", Category = "Productivity", IconChar = "📸",
                Description = "Powerful screenshot and screen recording tool",
                WingetId = "ShareX.ShareX",
            },

            // ── GAMING ────────────────────────────────────────────────────────
            new AppEntry {
                Id = "Valve.Steam",
                Name = "Steam", Category = "Gaming", IconChar = "🎮",
                Description = "Valve's PC gaming platform and storefront",
                WingetId = "Valve.Steam",
                DirectUrl = "https://cdn.akamai.steamstatic.com/client/installer/SteamSetup.exe",
                FileName = "SteamSetup.exe",
                IsRecommended = true
            },
            new AppEntry {
                Id = "EpicGames.EpicGamesLauncher",
                Name = "Epic Games Launcher", Category = "Gaming", IconChar = "🚀",
                Description = "Epic Games store and launcher",
                WingetId = "EpicGames.EpicGamesLauncher",
                DirectUrl = "https://launcher-public-service-prod06.ol.epicgames.com/launcher/api/installer/download/EpicGamesLauncherInstaller.msi",
                FileName = "EpicGamesSetup.msi",
            },
            new AppEntry {
                Id = "GOG.Galaxy",
                Name = "GOG Galaxy", Category = "Gaming", IconChar = "⭐",
                Description = "DRM-free game platform by CD Projekt",
                WingetId = "GOG.Galaxy",
            },
            new AppEntry {
                Id = "ElectronicArts.EADesktop",
                Name = "EA App", Category = "Gaming", IconChar = "🕹️",
                Description = "EA's game launcher (replaces Origin)",
                WingetId = "ElectronicArts.EADesktop",
            },
            new AppEntry {
                Id = "Ubisoft.Connect",
                Name = "Ubisoft Connect", Category = "Gaming", IconChar = "🟦",
                Description = "Ubisoft's game launcher and storefront",
                WingetId = "Ubisoft.Connect",
            },
            new AppEntry {
                Id = "Discord.Discord",
                Name = "Discord", Category = "Gaming", IconChar = "🎧",
                Description = "Voice, video, and text chat for gamers",
                WingetId = "Discord.Discord",
                DirectUrl = "https://discord.com/api/downloads/distributions/app/installers/latest?channel=stable&platform=win&arch=x64",
                FileName = "DiscordSetup.exe",
                IsRecommended = true
            },
            new AppEntry {
                Id = "Guru3D.Afterburner",
                Name = "MSI Afterburner", Category = "Gaming", IconChar = "🔥",
                Description = "GPU overclocking and monitoring utility",
                WingetId = "Guru3D.Afterburner",
            },
            new AppEntry {
                Id = "Playnite.Playnite",
                Name = "Playnite", Category = "Gaming", IconChar = "📚",
                Description = "Unified game library manager",
                WingetId = "Playnite.Playnite",
            },

            // ── UTILITIES & SYSTEM TOOLS ──────────────────────────────────────
            new AppEntry {
                Id = "7zip.7zip",
                Name = "7-Zip", Category = "Utilities & System Tools", IconChar = "🗜️",
                Description = "Free, high-compression archive manager",
                WingetId = "7zip.7zip",
                IsRecommended = true
            },
            new AppEntry {
                Id = "voidtools.Everything",
                Name = "Everything Search", Category = "Utilities & System Tools", IconChar = "🔍",
                Description = "Instant file search across your entire drive",
                WingetId = "voidtools.Everything",
            },
            new AppEntry {
                Id = "CPUID.CPU-Z",
                Name = "CPU-Z", Category = "Utilities & System Tools", IconChar = "🖥️",
                Description = "System hardware information tool",
                WingetId = "CPUID.CPU-Z",
            },
            new AppEntry {
                Id = "REALiX.HWiNFO",
                Name = "HWiNFO", Category = "Utilities & System Tools", IconChar = "📊",
                Description = "Comprehensive hardware diagnostics and monitoring",
                WingetId = "REALiX.HWiNFO",
            },
            new AppEntry {
                Id = "CrystalDewWorld.CrystalDiskInfo",
                Name = "CrystalDiskInfo", Category = "Utilities & System Tools", IconChar = "💾",
                Description = "HDD/SSD health monitoring utility",
                WingetId = "CrystalDewWorld.CrystalDiskInfo",
            },


            new AppEntry {
                Id = "WinDirStat.WinDirStat",
                Name = "WinDirStat", Category = "Utilities & System Tools", IconChar = "📂",
                Description = "Graphical disk usage analyzer",
                WingetId = "WinDirStat.WinDirStat",
            },
            new AppEntry {
                Id = "Microsoft.Sysinternals.Autoruns",
                Name = "Autoruns", Category = "Utilities & System Tools", IconChar = "⚙️",
                Description = "Microsoft Sysinternals startup manager",
                WingetId = "Microsoft.Sysinternals.Autoruns",
            },
            new AppEntry {
                Id = "Malwarebytes.Malwarebytes",
                Name = "Malwarebytes", Category = "Security & Privacy", IconChar = "🛡️",
                Description = "Anti-malware and threat protection",
                WingetId = "Malwarebytes.Malwarebytes",
            },
            new AppEntry {
                Id = "Microsoft.PowerToys",
                Name = "PowerToys", Category = "Utilities & System Tools", IconChar = "🔧",
                Description = "Microsoft utilities for power users",
                WingetId = "Microsoft.PowerToys",
                IsRecommended = true
            },

            // ── CUSTOMIZATION / PERSONALIZATION ───────────────────────────────
            new AppEntry {
                Id = "Rainmeter.Rainmeter",
                Name = "Rainmeter", Category = "Customization", IconChar = "🌦️",
                Description = "Desktop customization with skins and widgets",
                WingetId = "Rainmeter.Rainmeter",
            },
            new AppEntry {
                Id = "rocksdanister.LivelyWallpaper",
                Name = "Lively Wallpaper", Category = "Customization", IconChar = "🖼️",
                Description = "Animated live wallpapers for Windows",
                WingetId = "rocksdanister.LivelyWallpaper",
            },
            new AppEntry {
                Id = "CharlesMilette.TranslucentTB",
                Name = "TranslucentTB", Category = "Customization", IconChar = "🔲",
                Description = "Make your taskbar transparent or blurred",
                WingetId = "CharlesMilette.TranslucentTB",
            },
            new AppEntry {
                Id = "StartIsBack.StartAllBack",
                Name = "StartAllBack", Category = "Customization", IconChar = "🪟",
                Description = "Restore classic Windows taskbar and Start menu",
                WingetId = "StartIsBack.StartAllBack",
            },
            new AppEntry {
                Id = "File-New-Project.EarTrumpet",
                Name = "EarTrumpet", Category = "Customization", IconChar = "🔊",
                Description = "Per-app audio volume control for taskbar",
                WingetId = "File-New-Project.EarTrumpet",
            },
            new AppEntry {
                Id = "RamenSoftware.Windhawk",
                Name = "Windhawk", Category = "Customization", IconChar = "🦅",
                Description = "Mod manager for Windows system tweaks",
                WingetId = "RamenSoftware.Windhawk",
            },
            new AppEntry {
                Id = "AmN.yasb",
                Name = "YASB (Yet Another Status Bar)", Category = "Customization", IconChar = "📌",
                Description = "Customizable Windows status bar replacement",
                WingetId = "AmN.yasb",
            },

            // ── BROWSERS (additions) ──────────────────────────────────────────
            new AppEntry {
                Id = "Waterfox.Waterfox",
                Name = "Waterfox", Category = "Browsers", IconChar = "🌊",
                Description = "Privacy-focused Firefox-based browser",
                WingetId = "Waterfox.Waterfox",
            },

            // ── DEV TOOLS (additions) ─────────────────────────────────────────
            new AppEntry {
                Id = "PyPy.PyPy",
                Name = "PyPy", Category = "Dev Tools", IconChar = "🐇",
                Description = "Fast, JIT-compiled Python interpreter",
                WingetId = "PyPy.PyPy.3.11",
            },
            new AppEntry {
                Id = "JetBrains.Toolbox",
                Name = "JetBrains Toolbox", Category = "Dev Tools", IconChar = "🧰",
                Description = "Manage all JetBrains IDEs in one place",
                WingetId = "JetBrains.Toolbox",
            },
            new AppEntry {
                Id = "WiresharkFoundation.Wireshark",
                Name = "Wireshark", Category = "Security & Privacy", IconChar = "🦈",
                Description = "Network protocol analyser and packet capture",
                WingetId = "WiresharkFoundation.Wireshark",
            },
            new AppEntry {
                Id = "JannisX11.Blockbench",
                Name = "BlockBench", Category = "Dev Tools", IconChar = "🟫",
                Description = "3D model editor for Minecraft and low-poly art",
                WingetId = "JannisX11.Blockbench",
            },

            // ── GAMING (additions) ────────────────────────────────────────────
            new AppEntry {
                Id = "Medal.Medal",
                Name = "Medal", Category = "Gaming", IconChar = "🥇",
                Description = "Clip and share your best gaming moments",
                // winget manifest is stuck on 4.2309 (Jan 2024) and its installer URL now 404s;
                // the direct link always redirects to the current build.
                WingetId = "MedalB.V.Medal",
                DirectUrl = "https://install.medal.tv/MedalSetup.exe",
                FileName = "MedalSetup.exe",
            },
            new AppEntry {
                Id = "PrismLauncher.PrismLauncher",
                Name = "Prism Launcher", Category = "Gaming", IconChar = "🟩",
                Description = "Open-source Minecraft launcher with mod support",
                WingetId = "PrismLauncher.PrismLauncher",
            },
            new AppEntry {
                Id = "Mojang.MinecraftLauncher",
                Name = "Minecraft Launcher", Category = "Gaming", IconChar = "⛏️",
                Description = "Official Minecraft Java & Bedrock launcher",
                WingetId = "Mojang.MinecraftLauncher",
            },

            // ── UTILITIES & SYSTEM TOOLS (additions) ──────────────────────────
            new AppEntry {
                Id = "TechPowerUp.GPU-Z",
                Name = "GPU-Z", Category = "Utilities & System Tools", IconChar = "🔬",
                Description = "GPU hardware information and diagnostics",
                WingetId = "TechPowerUp.GPU-Z",
            },
            new AppEntry {
                Id = "RevoUninstaller.RevoUninstaller",
                Name = "Revo Uninstaller", Category = "Utilities & System Tools", IconChar = "🗑️",
                Description = "Deep uninstaller that removes leftover files",
                WingetId = "RevoUninstaller.RevoUninstaller",
            },
            new AppEntry {
                Id = "OpenVPNTechnologies.OpenVPN",
                Name = "OpenVPN", Category = "Security & Privacy", IconChar = "🔒",
                Description = "Open-source VPN client and server",
                WingetId = "OpenVPNTechnologies.OpenVPN",
            },
            new AppEntry {
                Id = "ProtonTechnologies.ProtonVPN",
                Name = "ProtonVPN", Category = "Security & Privacy", IconChar = "🔏",
                Description = "Secure, privacy-first VPN by Proton",
                WingetId = "Proton.ProtonVPN",
            },
            new AppEntry {
                Id = "WireGuard.WireGuard",
                Name = "WireGuard", Category = "Security & Privacy", IconChar = "🔐",
                Description = "Fast, modern, secure VPN tunnel",
                WingetId = "WireGuard.WireGuard",
            },
            new AppEntry {
                Id = "Microsoft.PCManager",
                Name = "Microsoft PC Manager", Category = "Utilities & System Tools", IconChar = "🫧",
                Description = "Microsoft's official PC cleanup and boost tool",
                WingetId = "9PM860492SZD",   // Microsoft Store product id — not in the winget community source
            },

            // ── PRODUCTIVITY (additions) ──────────────────────────────────────
            new AppEntry {
                Id = "FxSound.FxSound",
                Name = "FxSound", Category = "Productivity", IconChar = "🎚️",
                Description = "Audio enhancer and equalizer for Windows",
                WingetId = "FxSound.FxSound",
            },
            new AppEntry {
                Id = "Anthropic.Claude",
                Name = "Claude Desktop", Category = "Productivity", IconChar = "🧠",
                Description = "Anthropic's Claude AI assistant desktop app",
                WingetId = "Anthropic.Claude",
            },
            new AppEntry {
                Id = "Google.Chrome",
                Name = "Google Chrome", Category = "Browsers", IconChar = "🌐",
                Description = "Fast, secure web browser by Google",
                WingetId = "Google.Chrome",
                DirectUrl = "https://dl.google.com/chrome/install/ChromeStandaloneSetup64.exe",
                FileName = "ChromeSetup.exe",
            },
            new AppEntry {
                Id = "Opera.OperaGX",
                Name = "Opera GX", Category = "Browsers", IconChar = "🎲",
                Description = "Gaming browser with CPU/RAM limiters",
                WingetId = "Opera.OperaGX",
            },
            new AppEntry {
                Id = "Ferdium.Ferdium",
                Name = "Ferdium", Category = "Productivity", IconChar = "📬",
                Description = "All-in-one messaging app (Slack, WhatsApp, etc.)",
                WingetId = "Ferdium.Ferdium",
            },
            new AppEntry {
                Id = "Parsec.Parsec",
                Name = "Parsec", Category = "Gaming", IconChar = "💻",
                Description = "Low-latency remote desktop for gaming",
                WingetId = "Parsec.Parsec",
            },

            // ── BROWSERS (new) ────────────────────────────────────────────────
            new AppEntry {
                Id = "TorProject.TorBrowser",
                Name = "Tor Browser", Category = "Browsers", IconChar = "🧅",
                Description = "Privacy browser that routes traffic through the Tor network",
                WingetId = "TorProject.TorBrowser",
            },

            // ── DEV TOOLS (new) ───────────────────────────────────────────────
            new AppEntry {
                Id = "Neovim.Neovim",
                Name = "Neovim", Category = "Dev Tools", IconChar = "🖊️",
                Description = "Hyperextensible Vim-based text editor",
                WingetId = "Neovim.Neovim",
            },
            new AppEntry {
                Id = "Microsoft.WSL",
                Name = "WSL (Windows Subsystem for Linux)", Category = "Dev Tools", IconChar = "🐧",
                Description = "Run Linux distributions natively on Windows",
                WingetId = "Microsoft.WSL",
            },
            new AppEntry {
                Id = "Insomnia.Insomnia",
                Name = "Insomnia", Category = "Dev Tools", IconChar = "😴",
                Description = "Open source API client and design platform",
                WingetId = "Insomnia.Insomnia",
            },
            new AppEntry {
                Id = "HeidiSQL.HeidiSQL",
                Name = "HeidiSQL", Category = "Dev Tools", IconChar = "🗄️",
                Description = "Lightweight GUI for MySQL, MariaDB, PostgreSQL and more",
                WingetId = "HeidiSQL.HeidiSQL",
            },

            // ── MEDIA & ENTERTAINMENT (new) ───────────────────────────────────
            new AppEntry {
                Id = "Plex.Plex",
                Name = "Plex", Category = "Media & Entertainment", IconChar = "📺",
                Description = "Media server and player for your personal collection",
                WingetId = "Plex.Plex",
            },
            new AppEntry {
                Id = "Stremio.Stremio",
                Name = "Stremio", Category = "Media & Entertainment", IconChar = "📡",
                Description = "Streaming aggregator for movies, shows and web channels",
                WingetId = "Stremio.Stremio",
            },
            new AppEntry {
                Id = "PeterPawlowski.foobar2000",
                Name = "foobar2000", Category = "Media & Entertainment", IconChar = "🎛️",
                Description = "Highly customizable audiophile music player",
                WingetId = "PeterPawlowski.foobar2000",
            },
            new AppEntry {
                Id = "DuongDieuPhap.ImageGlass",
                Name = "ImageGlass", Category = "Media & Entertainment", IconChar = "🪞",
                Description = "Lightweight, versatile image viewer for Windows",
                WingetId = "DuongDieuPhap.ImageGlass",
            },

            // ── PRODUCTIVITY (new) ────────────────────────────────────────────
            new AppEntry {
                Id = "Bitwarden.Bitwarden",
                Name = "Bitwarden", Category = "Security & Privacy", IconChar = "🔑",
                Description = "Free and open source password manager",
                WingetId = "Bitwarden.Bitwarden",
            },
            new AppEntry {
                Id = "Mozilla.Thunderbird",
                Name = "Thunderbird", Category = "Productivity", IconChar = "⚡",
                Description = "Free and open source email client by Mozilla",
                WingetId = "Mozilla.Thunderbird",
            },
            new AppEntry {
                Id = "Stretchly.Stretchly",
                Name = "Stretchly", Category = "Productivity", IconChar = "🧘",
                Description = "Break time reminder app to reduce eye strain",
                WingetId = "Stretchly.Stretchly",
            },
            new AppEntry {
                Id = "Greenshot.Greenshot",
                Name = "Greenshot", Category = "Productivity", IconChar = "📷",
                Description = "Lightweight screenshot tool with annotation support",
                WingetId = "Greenshot.Greenshot",
            },

            // ── GAMING (new) ──────────────────────────────────────────────────
            new AppEntry {
                Id = "LizardByte.Sunshine",
                Name = "Sunshine", Category = "Gaming", IconChar = "☀️",
                Description = "Self-hosted game streaming host (pairs with Moonlight/Parsec)",
                WingetId = "LizardByte.Sunshine",
            },
            new AppEntry {
                Id = "Microsoft.GamingApp",
                Name = "Xbox App", Category = "Gaming", IconChar = "🏆",
                Description = "Microsoft's official Xbox PC gaming app",
                WingetId = "9MV0B5HZVK9Z",   // Microsoft Store product id — not in the winget community source
            },
            new AppEntry {
                Id = "HeroicGamesLauncher.HeroicGamesLauncher",
                Name = "Heroic Games Launcher", Category = "Gaming", IconChar = "🦸",
                Description = "Open source Epic Games and GOG launcher alternative",
                WingetId = "HeroicGamesLauncher.HeroicGamesLauncher",
            },

            // ── UTILITIES & SYSTEM TOOLS (new) ────────────────────────────────
            new AppEntry {
                Id = "TGRMN.BulkRenameUtility",
                Name = "Bulk Rename Utility", Category = "Utilities & System Tools", IconChar = "✏️",
                Description = "Powerful batch file renaming tool for power users",
                WingetId = "TGRMNSoftware.BulkRenameUtility",
            },
            new AppEntry {
                // Process Hacker was abandoned upstream and renamed System Informer.
                Id = "ProcessHacker.ProcessHacker",   // keep the old Id so exported packs still match
                Name = "System Informer", Category = "Utilities & System Tools", IconChar = "🪛",
                Description = "Advanced process viewer and system monitor (successor to Process Hacker)",
                WingetId = "WinsiderSS.SystemInformer",
            },
            new AppEntry {
                Id = "Ventoy.Ventoy",
                Name = "Ventoy", Category = "Utilities & System Tools", IconChar = "💽",
                Description = "Create bootable USB drives for multiple ISOs at once",
                WingetId = "Ventoy.Ventoy",
            },
            new AppEntry {
                Id = "Rufus.Rufus",
                Name = "Rufus", Category = "Utilities & System Tools", IconChar = "📀",
                Description = "Create bootable USB drives from ISO files",
                WingetId = "Rufus.Rufus",
            },
            new AppEntry {
                Id = "M2Team.NanaZip",
                Name = "NanaZip", Category = "Utilities & System Tools", IconChar = "🗃️",
                Description = "Modern 7-Zip fork with Windows 11 context menu integration",
                WingetId = "M2Team.NanaZip",
            },

            // ── CUSTOMIZATION (new) ───────────────────────────────────────────
            new AppEntry {
                Id = "LGUG2Z.komorebi",
                Name = "Komorebi", Category = "Customization", IconChar = "🌿",
                Description = "Tiling window manager for Windows",
                WingetId = "LGUG2Z.komorebi",
            },
            new AppEntry {
                Id = "glzr-io.glazewm",
                Name = "GlazeWM", Category = "Customization", IconChar = "✨",
                Description = "Tiling window manager inspired by i3wm",
                WingetId = "glzr-io.glazewm",
            },

            // ── BROWSERS (batch 2) ────────────────────────────────────────────
            new AppEntry {
                Id = "LibreWolf.LibreWolf",
                Name = "LibreWolf", Category = "Browsers", IconChar = "🐾",
                Description = "Hardened Firefox fork with enhanced privacy and security",
                WingetId = "LibreWolf.LibreWolf",
            },
            new AppEntry {
                Id = "minbrowser.min",
                Name = "Min Browser", Category = "Browsers", IconChar = "◻️",
                Description = "Minimal, distraction-free web browser",
                WingetId = "MinBrowser.Min",
            },
            new AppEntry {
                Id = "Zen-Team.Zen-Browser",
                Name = "Zen Browser", Category = "Browsers", IconChar = "☯️",
                Description = "Firefox-based browser with a clean, modern UI",
                WingetId = "Zen-Team.Zen-Browser",
            },

            // ── DEV TOOLS (batch 2) ───────────────────────────────────────────
            new AppEntry {
                Id = "Microsoft.VisualStudio.2022.Community",
                Name = "Visual Studio 2022 Community", Category = "Dev Tools", IconChar = "🟣",
                Description = "Microsoft's full-featured IDE for .NET, C++, and more",
                WingetId = "Microsoft.VisualStudio.2022.Community",
            },
            new AppEntry {
                Id = "Rustlang.Rustup",
                Name = "Rust (rustup)", Category = "Dev Tools", IconChar = "🦀",
                Description = "Rust language toolchain installer and version manager",
                WingetId = "Rustlang.Rustup",
            },
            new AppEntry {
                Id = "GoLang.Go",
                Name = "Go (Golang)", Category = "Dev Tools", IconChar = "🐹",
                Description = "Google's fast, statically typed compiled language",
                WingetId = "GoLang.Go",
            },
            new AppEntry {
                Id = "Google.AndroidStudio",
                Name = "Android Studio", Category = "Dev Tools", IconChar = "🤖",
                Description = "Google's official IDE for Android development",
                WingetId = "Google.AndroidStudio",
            },

            // ── MEDIA & ENTERTAINMENT (batch 2) ───────────────────────────────
            new AppEntry {
                Id = "FreeTubeApp.FreeTube",
                Name = "FreeTube", Category = "Media & Entertainment", IconChar = "🔴",
                Description = "Private, open-source YouTube desktop client",
                WingetId = "FreeTube.FreeTube",
            },
            new AppEntry {
                Id = "GIMP.GIMP",
                Name = "GIMP", Category = "Media & Entertainment", IconChar = "🖌️",
                Description = "GNU Image Manipulation Program — free Photoshop alternative",
                WingetId = "GIMP.GIMP",
            },
            new AppEntry {
                Id = "streamlink.streamlink-twitch-gui",
                Name = "Streamlink Twitch GUI", Category = "Media & Entertainment", IconChar = "💜",
                Description = "Watch Twitch streams natively without a browser",
                WingetId = "Streamlink.Streamlink.TwitchGui",
            },
            new AppEntry {
                Id = "BlenderFoundation.Blender",
                Name = "Blender", Category = "Media & Entertainment", IconChar = "🧊",
                Description = "Open-source 3D modeling, animation, and rendering suite",
                WingetId = "BlenderFoundation.Blender",
            },

            // ── PRODUCTIVITY (batch 2) ────────────────────────────────────────
            new AppEntry {
                Id = "WhatsApp.WhatsApp",
                Name = "WhatsApp Desktop", Category = "Productivity", IconChar = "💚",
                Description = "Official WhatsApp client for Windows",
                WingetId = "9NKSQGP7F2NH",   // Microsoft Store product id — not in the winget community source
            },

            // ── GAMING (batch 2) ──────────────────────────────────────────────
            new AppEntry {
                Id = "itch.itch",
                Name = "Itch.io", Category = "Gaming", IconChar = "🎪",
                Description = "Indie game store and launcher",
                WingetId = "ItchIo.Itch",
            },
            new AppEntry {
                Id = "Blizzard.BattleNet",
                Name = "Battle.net", Category = "Gaming", IconChar = "⚔️",
                Description = "Blizzard's game launcher for WoW, Overwatch, and more",
                WingetId = "Blizzard.BattleNet",
                DirectUrl = "https://www.battle.net/download/getInstallerForGame?os=win&locale=enUS&version=LIVE&gameProgram=BATTLENET_APP",
                FileName = "BattleNetSetup.exe",
            },
            new AppEntry {
                Id = "Rockstar.RockstarGamesLauncher",
                Name = "Rockstar Games Launcher", Category = "Gaming", IconChar = "🌟",
                Description = "Rockstar's launcher for GTA, RDR2, and more",
                WingetId = "RockstarGames.Launcher",
            },
            new AppEntry {
                Id = "NexusMods.Vortex",
                Name = "Vortex Mod Manager", Category = "Gaming", IconChar = "🌀",
                Description = "Nexus Mods' official mod manager for hundreds of games",
                WingetId = "NexusMods.Vortex",
            },
            new AppEntry {
                Id = "ModOrganizer2.ModOrganizer2",
                Name = "Mod Organizer 2", Category = "Gaming", IconChar = "🗂️",
                Description = "Advanced mod manager for Bethesda games (Skyrim, Fallout, etc.)",
                WingetId = "ModOrganizer2.modorganizer",
            },
            new AppEntry {
                Id = "CXWorld.CapFrameX",
                Name = "CapFrameX", Category = "Gaming", IconChar = "📈",
                Description = "Frame time analysis and GPU benchmarking tool",
                WingetId = "CXWorld.CapFrameX",
            },

            // ── UTILITIES & SYSTEM TOOLS (batch 2) ────────────────────────────
            new AppEntry {
                Id = "CPUID.HWMonitor",
                Name = "HWMonitor", Category = "Utilities & System Tools", IconChar = "🌡️",
                Description = "Hardware temperature, voltage, and fan speed monitor",
                WingetId = "CPUID.HWMonitor",
            },
            new AppEntry {
                Id = "OO-Software.ShutUp10",
                Name = "O&O ShutUp10++", Category = "Security & Privacy", IconChar = "🔕",
                Description = "Windows 10/11 privacy and telemetry control tool",
                WingetId = "OO-Software.ShutUp10",
            },
            new AppEntry {
                Id = "BleachBit.BleachBit",
                Name = "BleachBit", Category = "Utilities & System Tools", IconChar = "🧹",
                Description = "Open-source system cleaner and privacy tool",
                WingetId = "BleachBit.BleachBit",
            },

            // ── CUSTOMIZATION (batch 2) ───────────────────────────────────────
            new AppEntry {
                Id = "fancyzones-powertoys",
                Name = "FancyZones (PowerToys)", Category = "Customization", IconChar = "📐",
                Description = "Advanced window snapping layouts — part of Microsoft PowerToys",
                WingetId = null,
                IsBundledWith = "Microsoft.PowerToys"
            },
            new AppEntry {
                Id = "valinet.ExplorerPatcher",
                Name = "ExplorerPatcher", Category = "Customization", IconChar = "🛠️",
                Description = "Restore classic Windows 10 taskbar and UI elements on Windows 11",
                WingetId = "valinet.ExplorerPatcher",
            },

            // ── UTILITIES & SYSTEM TOOLS (batch 3) ─────────────────────────────
            new AppEntry {
                Id = "Logitech.GHUB",
                Name = "Logitech G HUB", Category = "Utilities & System Tools", IconChar = "🖱️",
                Description = "Configure and customize Logitech G gaming peripherals",
                WingetId = "Logitech.GHUB",
                DirectUrl = "https://download01.logi.com/web/ftp/pub/techsupport/gaming/lghub_installer.exe",
                FileName = "lghub_installer.exe",
                // lghub_installer.exe only recognizes --silent, not the default flag set.
                SilentArgs = "--silent",
            },
            new AppEntry {
                Id = "nvidia-app",
                // NOTE: NVIDIA App is NOT on winget — Microsoft's validation pipeline
                // requires physical NVIDIA hardware to test against, which has blocked
                // the community package (see microsoft/winget-pkgs discussion #200910).
                // DirectUrl below is version-pinned (11.0.9.603) since NVIDIA does not
                // publish a stable "latest" redirect link like Firefox/Brave/VS Code do.
                // This WILL go stale — revisit periodically or replace with a small
                // scraper against nvidia.com/en-us/software/nvidia-app/ if that's worth it.
                Name = "NVIDIA App", Category = "Utilities & System Tools", IconChar = "🟩",
                Description = "GPU driver updates, game optimization, and overlay tools",
                WingetId = null,
                DirectUrl = "https://us.download.nvidia.com/nvapp/client/11.0.9.603/x64/NVIDIA_app_v11.0.9.603_x64.exe",
                FileName = "NVIDIA_app_setup.exe",
                // NVIDIA's installer uses its own switch set, not the default flags.
                SilentArgs = "-s -noreboot -noeula -nofinish -passive",
            },

            // ── BROWSERS (batch 4 — Nov 2026) ────────────────────────────────
            new AppEntry {
                Id = "Vivaldi.Vivaldi",
                Name = "Vivaldi", Category = "Browsers", IconChar = "🎼",
                Description = "Power-user browser with tab stacks, panels and built-in mail",
                WingetId = "Vivaldi.Vivaldi",
            },
            new AppEntry {
                Id = "Ablaze.Floorp",
                Name = "Floorp", Category = "Browsers", IconChar = "🌸",
                Description = "Highly customizable Firefox-based browser",
                WingetId = "Ablaze.Floorp",
            },

            // ── DEV TOOLS (batch 4 — Nov 2026) ───────────────────────────────
            new AppEntry {
                Id = "Microsoft.VisualStudio.Community",
                Name = "Visual Studio 2026 Community", Category = "Dev Tools", IconChar = "♾️",
                Description = "Microsoft's full IDE for .NET, C++ and more (current release)",
                WingetId = "Microsoft.VisualStudio.Community",
            },
            new AppEntry {
                Id = "Microsoft.DotNet.SDK.10",
                Name = ".NET 10 SDK", Category = "Dev Tools", IconChar = "🟪",
                Description = "SDK for building C#, F# and WinForms/WPF apps",
                WingetId = "Microsoft.DotNet.SDK.10",
            },
            new AppEntry {
                Id = "GitHub.cli",
                Name = "GitHub CLI", Category = "Dev Tools", IconChar = "🐈",
                Description = "Work with GitHub issues, PRs and releases from the terminal",
                WingetId = "GitHub.cli",
            },
            new AppEntry {
                Id = "ZedIndustries.Zed",
                Name = "Zed", Category = "Dev Tools", IconChar = "🏎️",
                Description = "Fast, GPU-accelerated code editor written in Rust",
                WingetId = "ZedIndustries.Zed",
            },
            new AppEntry {
                Id = "SublimeHQ.SublimeText.4",
                Name = "Sublime Text 4", Category = "Dev Tools", IconChar = "🟧",
                Description = "Fast, lightweight text and code editor",
                WingetId = "SublimeHQ.SublimeText.4",
            },
            new AppEntry {
                Id = "Bruno.Bruno",
                Name = "Bruno", Category = "Dev Tools", IconChar = "🐶",
                Description = "Offline, Git-friendly open-source API client",
                WingetId = "Bruno.Bruno",
            },
            new AppEntry {
                Id = "DBeaver.DBeaver.Community",
                Name = "DBeaver Community", Category = "Dev Tools", IconChar = "🦫",
                Description = "Universal database client for SQL and NoSQL",
                WingetId = "DBeaver.DBeaver.Community",
            },
            new AppEntry {
                Id = "WinMerge.WinMerge",
                Name = "WinMerge", Category = "Dev Tools", IconChar = "⚖️",
                Description = "Visual diff and merge for files and folders",
                WingetId = "WinMerge.WinMerge",
            },
            new AppEntry {
                Id = "JanDeDobbeleer.OhMyPosh",
                Name = "Oh My Posh", Category = "Dev Tools", IconChar = "💲",
                Description = "Prompt theme engine for PowerShell, cmd and bash",
                WingetId = "JanDeDobbeleer.OhMyPosh",
            },
            new AppEntry {
                Id = "PuTTY.PuTTY",
                Name = "PuTTY", Category = "Dev Tools", IconChar = "🐚",
                Description = "Classic SSH, telnet and serial console client",
                WingetId = "PuTTY.PuTTY",
            },
            new AppEntry {
                Id = "WinSCP.WinSCP",
                Name = "WinSCP", Category = "Dev Tools", IconChar = "📤",
                Description = "SFTP, SCP and FTP file transfer client",
                WingetId = "WinSCP.WinSCP",
            },
            new AppEntry {
                Id = "Kitware.CMake",
                Name = "CMake", Category = "Dev Tools", IconChar = "🔺",
                Description = "Cross-platform build system generator",
                WingetId = "Kitware.CMake",
            },
            new AppEntry {
                Id = "EclipseAdoptium.Temurin.21.JDK",
                // Id kept for pack compatibility; JDK 25 is the current LTS.
                Name = "Java 25 (Temurin JDK)", Category = "Dev Tools", IconChar = "☕",
                Description = "Free OpenJDK 25 LTS build from Eclipse Adoptium",
                WingetId = "EclipseAdoptium.Temurin.25.JDK",
            },
            new AppEntry {
                Id = "Oven-sh.Bun",
                Name = "Bun", Category = "Dev Tools", IconChar = "🥟",
                Description = "All-in-one JavaScript runtime, bundler and package manager",
                WingetId = "Oven-sh.Bun",
            },

            // ── MEDIA & ENTERTAINMENT (batch 4 — Nov 2026) ───────────────────
            new AppEntry {
                Id = "KDE.Kdenlive",
                Name = "Kdenlive", Category = "Media & Entertainment", IconChar = "🎥",
                Description = "Open-source multi-track video editor",
                WingetId = "KDE.Kdenlive",
            },
            new AppEntry {
                Id = "Meltytech.Shotcut",
                Name = "Shotcut", Category = "Media & Entertainment", IconChar = "✂️",
                Description = "Free cross-platform video editor",
                WingetId = "Meltytech.Shotcut",
            },
            new AppEntry {
                Id = "KDE.Krita",
                Name = "Krita", Category = "Media & Entertainment", IconChar = "🖍️",
                Description = "Professional open-source digital painting",
                WingetId = "KDE.Krita",
            },
            new AppEntry {
                Id = "Inkscape.Inkscape",
                Name = "Inkscape", Category = "Media & Entertainment", IconChar = "🖋️",
                Description = "Open-source vector graphics editor (SVG)",
                WingetId = "Inkscape.Inkscape",
            },
            new AppEntry {
                Id = "dotPDN.PaintDotNet",
                Name = "Paint.NET", Category = "Media & Entertainment", IconChar = "🌈",
                Description = "Fast, simple image and photo editor with layers",
                WingetId = "dotPDN.PaintDotNet",
            },
            new AppEntry {
                Id = "XBMCFoundation.Kodi",
                Name = "Kodi", Category = "Media & Entertainment", IconChar = "🍿",
                Description = "Open-source media center for your library",
                WingetId = "XBMCFoundation.Kodi",
            },
            new AppEntry {
                Id = "yt-dlp.yt-dlp",
                Name = "yt-dlp", Category = "Media & Entertainment", IconChar = "📥",
                Description = "Command-line video and audio downloader",
                WingetId = "yt-dlp.yt-dlp",
            },

            // ── PRODUCTIVITY (batch 4 — Nov 2026) ────────────────────────────
            new AppEntry {
                Id = "Joplin.Joplin",
                Name = "Joplin", Category = "Productivity", IconChar = "🗒️",
                Description = "Open-source Markdown notes with encrypted sync",
                WingetId = "Joplin.Joplin",
            },
            new AppEntry {
                Id = "Logseq.Logseq",
                Name = "Logseq", Category = "Productivity", IconChar = "🪢",
                Description = "Privacy-first outliner and knowledge base",
                WingetId = "Logseq.Logseq",
            },
            new AppEntry {
                Id = "DigitalScholar.Zotero",
                Name = "Zotero", Category = "Productivity", IconChar = "🎓",
                Description = "Collect, organize and cite research sources",
                WingetId = "DigitalScholar.Zotero",
            },
            new AppEntry {
                Id = "Anki.Anki",
                Name = "Anki", Category = "Productivity", IconChar = "🃏",
                Description = "Spaced-repetition flashcards for studying",
                WingetId = "Anki.Anki",
            },
            new AppEntry {
                Id = "SumatraPDF.SumatraPDF",
                Name = "SumatraPDF", Category = "Productivity", IconChar = "📕",
                Description = "Tiny, fast PDF, ePub and comic reader",
                WingetId = "SumatraPDF.SumatraPDF",
            },
            new AppEntry {
                Id = "ONLYOFFICE.DesktopEditors",
                Name = "ONLYOFFICE", Category = "Productivity", IconChar = "🧾",
                Description = "Office suite with strong Word/Excel compatibility",
                WingetId = "ONLYOFFICE.DesktopEditors",
            },
            new AppEntry {
                Id = "OpenWhisperSystems.Signal",
                Name = "Signal", Category = "Productivity", IconChar = "📨",
                Description = "End-to-end encrypted messaging and calls",
                WingetId = "OpenWhisperSystems.Signal",
            },
            new AppEntry {
                Id = "Telegram.TelegramDesktop",
                Name = "Telegram", Category = "Productivity", IconChar = "✈️",
                Description = "Fast cloud-based messenger",
                WingetId = "Telegram.TelegramDesktop",
            },
            new AppEntry {
                Id = "Flow-Launcher.Flow-Launcher",
                Name = "Flow Launcher", Category = "Productivity", IconChar = "🔎",
                Description = "Keyboard launcher for apps, files and web search",
                WingetId = "Flow-Launcher.Flow-Launcher",
            },
            new AppEntry {
                Id = "Espanso.Espanso",
                Name = "Espanso", Category = "Productivity", IconChar = "✍️",
                Description = "Open-source text expander for snippets",
                WingetId = "Espanso.Espanso",
            },

            // ── GAMING (batch 4 — Nov 2026) ──────────────────────────────────
            new AppEntry {
                Id = "Libretro.RetroArch",
                Name = "RetroArch", Category = "Gaming", IconChar = "👾",
                Description = "All-in-one front-end for emulators and game engines",
                WingetId = "Libretro.RetroArch",
            },
            new AppEntry {
                Id = "MoonlightGameStreamingProject.Moonlight",
                Name = "Moonlight", Category = "Gaming", IconChar = "🌙",
                Description = "Stream games from your PC (pairs with Sunshine)",
                WingetId = "MoonlightGameStreamingProject.Moonlight",
            },
            new AppEntry {
                Id = "Guru3D.RTSS",
                Name = "RivaTuner Statistics Server", Category = "Gaming", IconChar = "⏱️",
                Description = "Frame-rate limiter and on-screen performance stats",
                WingetId = "Guru3D.RTSS",
            },

            // ── UTILITIES & SYSTEM TOOLS (batch 4 — Nov 2026) ────────────────
            new AppEntry {
                Id = "Microsoft.Sysinternals.ProcessExplorer",
                Name = "Process Explorer", Category = "Utilities & System Tools", IconChar = "🧬",
                Description = "Sysinternals' in-depth Task Manager replacement",
                WingetId = "Microsoft.Sysinternals.ProcessExplorer",
            },
            new AppEntry {
                Id = "AntibodySoftware.WizTree",
                Name = "WizTree", Category = "Utilities & System Tools", IconChar = "🌳",
                Description = "Extremely fast disk-space analyzer",
                WingetId = "AntibodySoftware.WizTree",
            },
            new AppEntry {
                Id = "Klocman.BulkCrapUninstaller",
                Name = "Bulk Crap Uninstaller", Category = "Utilities & System Tools", IconChar = "♻️",
                Description = "Remove many apps and their leftovers at once",
                WingetId = "Klocman.BulkCrapUninstaller",
            },
            new AppEntry {
                Id = "CrystalDewWorld.CrystalDiskMark",
                Name = "CrystalDiskMark", Category = "Utilities & System Tools", IconChar = "💿",
                Description = "Drive read/write speed benchmark",
                WingetId = "CrystalDewWorld.CrystalDiskMark",
            },
            new AppEntry {
                Id = "Wagnardsoft.DisplayDriverUninstaller",
                Name = "Display Driver Uninstaller", Category = "Utilities & System Tools", IconChar = "🧽",
                Description = "Completely remove GPU drivers before a clean install",
                WingetId = "Wagnardsoft.DisplayDriverUninstaller",
            },
            new AppEntry {
                Id = "Ditto.Ditto",
                Name = "Ditto", Category = "Utilities & System Tools", IconChar = "📎",
                Description = "Clipboard history manager",
                WingetId = "Ditto.Ditto",
            },
            new AppEntry {
                Id = "AutoHotkey.AutoHotkey",
                Name = "AutoHotkey", Category = "Utilities & System Tools", IconChar = "⌨️",
                Description = "Hotkeys, macros and desktop automation scripting",
                WingetId = "AutoHotkey.AutoHotkey",
            },
            new AppEntry {
                Id = "LocalSend.LocalSend",
                Name = "LocalSend", Category = "Utilities & System Tools", IconChar = "📲",
                Description = "AirDrop-style file sharing over your local network",
                WingetId = "LocalSend.LocalSend",
            },
            new AppEntry {
                Id = "RustDesk.RustDesk",
                Name = "RustDesk", Category = "Utilities & System Tools", IconChar = "🛰️",
                Description = "Open-source remote desktop (TeamViewer alternative)",
                // Pulled from winget-pkgs in Mar 2026 (re-add PR pending). The pinned MSI is the
                // fallback until it's back; bump it with each RustDesk release.
                WingetId = "RustDesk.RustDesk",
                DirectUrl = "https://github.com/rustdesk/rustdesk/releases/download/1.5.5/rustdesk-1.5.5-x86_64.msi",
                FileName = "rustdesk-setup.msi",
            },
            new AppEntry {
                Id = "qBittorrent.qBittorrent",
                Name = "qBittorrent", Category = "Utilities & System Tools", IconChar = "🧲",
                Description = "Ad-free open-source BitTorrent client",
                WingetId = "qBittorrent.qBittorrent",
            },
            new AppEntry {
                Id = "tailscale.tailscale",
                Name = "Tailscale", Category = "Utilities & System Tools", IconChar = "🔗",
                Description = "Zero-config WireGuard mesh VPN between your devices",
                WingetId = "Tailscale.Tailscale",
            },

            // ── CUSTOMIZATION (batch 4 — Nov 2026) ───────────────────────────
            new AppEntry {
                Id = "Armin2208.WindowsAutoNightMode",
                Name = "Auto Dark Mode", Category = "Customization", IconChar = "🌓",
                Description = "Switch light/dark theme on a schedule or at sunset",
                WingetId = "ArminOsaj.AutoDarkMode",   // publisher renamed; the old id is gone from winget
            },
            new AppEntry {
                Id = "Nilesoft.Shell",
                Name = "Nilesoft Shell", Category = "Customization", IconChar = "📑",
                Description = "Rebuild and customize the Explorer right-click menu",
                WingetId = "Nilesoft.Shell",
            },
            new AppEntry {
                Id = "xanderfrangos.twinkletray",
                Name = "Twinkle Tray", Category = "Customization", IconChar = "🔆",
                Description = "Brightness sliders for external monitors",
                WingetId = "xanderfrangos.twinkletray",
            },

            // ── SECURITY & PRIVACY (batch 4 — Nov 2026) ──────────────────────
            new AppEntry {
                Id = "KeePassXCTeam.KeePassXC",
                Name = "KeePassXC", Category = "Security & Privacy", IconChar = "🗝️",
                Description = "Offline, open-source password manager",
                WingetId = "KeePassXCTeam.KeePassXC",
            },
            new AppEntry {
                Id = "IDRIX.VeraCrypt",
                Name = "VeraCrypt", Category = "Security & Privacy", IconChar = "🏰",
                Description = "Encrypted containers and full-disk encryption",
                WingetId = "IDRIX.VeraCrypt",
            },
            new AppEntry {
                Id = "Cryptomator.Cryptomator",
                Name = "Cryptomator", Category = "Security & Privacy", IconChar = "☁️",
                Description = "Client-side encryption for your cloud storage",
                WingetId = "Cryptomator.Cryptomator",
            },
            new AppEntry {
                Id = "PortSwigger.BurpSuite",
                Name = "Burp Suite Community", Category = "Security & Privacy", IconChar = "🕷️",
                Description = "Web application security testing toolkit",
                WingetId = "PortSwigger.BurpSuite",
            },
            new AppEntry {
                Id = "MHNexus.HxD",
                Name = "HxD", Category = "Security & Privacy", IconChar = "🧮",
                Description = "Fast hex, disk and RAM editor",
                WingetId = "MHNexus.HxD",
            },
            new AppEntry {
                Id = "Henry++.simplewall",
                Name = "simplewall", Category = "Security & Privacy", IconChar = "🧱",
                Description = "Lightweight firewall built on Windows Filtering Platform",
                WingetId = "Henry++.simplewall",
            },
            new AppEntry {
                Id = "Safing.Portmaster",
                Name = "Portmaster", Category = "Security & Privacy", IconChar = "🚦",
                Description = "Open-source application firewall and network monitor",
                WingetId = "Safing.Portmaster",
            },

            // ── BROWSERS (batch 5 — Dec 2026) ────────────────────────────────────
            new AppEntry {
                Id = "MullvadVPN.MullvadBrowser",
                Name = "Mullvad Browser", Category = "Browsers", IconChar = "🕶️",
                Description = "Tor Project-built privacy browser, no Tor network required",
                WingetId = "MullvadVPN.MullvadBrowser",
            },
            new AppEntry {
                Id = "eloston.ungoogled-chromium",
                Name = "Ungoogled Chromium", Category = "Browsers", IconChar = "⚪",
                Description = "Chromium with Google web services stripped out",
                WingetId = "eloston.ungoogled-chromium",
            },

            // ── DEV TOOLS (batch 5 — Dec 2026) ───────────────────────────────────
            new AppEntry {
                Id = "Anysphere.Cursor",
                Name = "Cursor", Category = "Dev Tools", IconChar = "🖱️",
                Description = "AI-first code editor built on VS Code",
                WingetId = "Anysphere.Cursor",
            },
            new AppEntry {
                Id = "VSCodium.VSCodium",
                Name = "VSCodium", Category = "Dev Tools", IconChar = "💠",
                Description = "Telemetry-free, MIT-licensed build of VS Code",
                WingetId = "VSCodium.VSCodium",
            },
            new AppEntry {
                Id = "Microsoft.VisualStudio.BuildTools",
                Name = "VS Build Tools 2026", Category = "Dev Tools", IconChar = "🏗️",
                Description = "MSVC compilers and MSBuild without the full IDE",
                WingetId = "Microsoft.VisualStudio.BuildTools",
            },
            new AppEntry {
                Id = "astral-sh.uv",
                Name = "uv", Category = "Dev Tools", IconChar = "⚡",
                Description = "Extremely fast Python package and project manager",
                WingetId = "astral-sh.uv",
            },
            new AppEntry {
                Id = "pnpm.pnpm",
                Name = "pnpm", Category = "Dev Tools", IconChar = "📦",
                Description = "Fast, disk-efficient Node.js package manager",
                WingetId = "pnpm.pnpm",
            },
            new AppEntry {
                Id = "DenoLand.Deno",
                Name = "Deno", Category = "Dev Tools", IconChar = "🦕",
                Description = "Secure JavaScript and TypeScript runtime",
                WingetId = "DenoLand.Deno",
            },
            new AppEntry {
                Id = "JesseDuffield.lazygit",
                Name = "lazygit", Category = "Dev Tools", IconChar = "🦥",
                Description = "Terminal UI for Git commands",
                WingetId = "JesseDuffield.lazygit",
            },
            new AppEntry {
                Id = "GodotEngine.GodotEngine",
                Name = "Godot Engine", Category = "Dev Tools", IconChar = "🤖",
                Description = "Open-source 2D and 3D game engine",
                WingetId = "GodotEngine.GodotEngine",
            },
            new AppEntry {
                Id = "Unity.UnityHub",
                Name = "Unity Hub", Category = "Dev Tools", IconChar = "🧊",
                Description = "Install and manage Unity editor versions",
                WingetId = "Unity.UnityHub",
            },
            new AppEntry {
                Id = "Ollama.Ollama",
                Name = "Ollama", Category = "Dev Tools", IconChar = "🦙",
                Description = "Run large language models locally",
                WingetId = "Ollama.Ollama",
            },
            new AppEntry {
                Id = "ElementLabs.LMStudio",
                Name = "LM Studio", Category = "Dev Tools", IconChar = "🧠",
                Description = "Download and chat with local LLMs in a GUI",
                WingetId = "ElementLabs.LMStudio",
            },
            new AppEntry {
                Id = "RedHat.Podman-Desktop",
                Name = "Podman Desktop", Category = "Dev Tools", IconChar = "🦭",
                Description = "Daemonless container engine with a desktop UI",
                WingetId = "RedHat.Podman-Desktop",
            },
            new AppEntry {
                Id = "Mobatek.MobaXterm",
                Name = "MobaXterm", Category = "Dev Tools", IconChar = "🖥️",
                Description = "Tabbed SSH/RDP client with built-in X11 server",
                WingetId = "Mobatek.MobaXterm",
            },

            // ── MEDIA & ENTERTAINMENT (batch 5 — Dec 2026) ───────────────────────
            new AppEntry {
                Id = "shinchiro.mpv",
                Name = "mpv", Category = "Media & Entertainment", IconChar = "🎞️",
                Description = "Minimal, scriptable, high-quality media player",
                WingetId = "shinchiro.mpv",
            },
            new AppEntry {
                Id = "Jellyfin.JellyfinMediaPlayer",
                Name = "Jellyfin Media Player", Category = "Media & Entertainment", IconChar = "🪼",
                Description = "Desktop client for your Jellyfin media server",
                WingetId = "Jellyfin.JellyfinMediaPlayer",
            },
            new AppEntry {
                Id = "NickeManarin.ScreenToGif",
                Name = "ScreenToGif", Category = "Media & Entertainment", IconChar = "🎥",
                Description = "Record the screen to GIF/video with a built-in editor",
                WingetId = "NickeManarin.ScreenToGif",
            },
            new AppEntry {
                Id = "Upscayl.Upscayl",
                Name = "Upscayl", Category = "Media & Entertainment", IconChar = "🔍",
                Description = "Free AI image upscaler",
                WingetId = "Upscayl.Upscayl",
            },
            new AppEntry {
                Id = "IrfanSkiljan.IrfanView",
                Name = "IrfanView", Category = "Media & Entertainment", IconChar = "🖼️",
                Description = "Fast, tiny image viewer and batch converter",
                WingetId = "IrfanSkiljan.IrfanView",
            },
            new AppEntry {
                Id = "darktable.darktable",
                Name = "darktable", Category = "Media & Entertainment", IconChar = "📷",
                Description = "Open-source RAW photo editor (Lightroom alternative)",
                WingetId = "darktable.darktable",
            },
            new AppEntry {
                Id = "Cockos.REAPER",
                Name = "REAPER", Category = "Media & Entertainment", IconChar = "🎚️",
                Description = "Full-featured digital audio workstation",
                WingetId = "Cockos.REAPER",
            },
            new AppEntry {
                Id = "VB-Audio.Voicemeeter.Banana",
                Name = "Voicemeeter Banana", Category = "Media & Entertainment", IconChar = "🍌",
                Description = "Virtual audio mixer for streaming and calls",
                WingetId = "VB-Audio.Voicemeeter.Banana",
            },
            new AppEntry {
                Id = "Elgato.StreamDeck",
                Name = "Elgato Stream Deck", Category = "Media & Entertainment", IconChar = "🎛️",
                Description = "Configure Stream Deck keys, actions and plugins",
                WingetId = "Elgato.StreamDeck",
            },

            // ── PRODUCTIVITY (batch 5 — Dec 2026) ────────────────────────────────
            new AppEntry {
                Id = "Microsoft.Teams",
                Name = "Microsoft Teams", Category = "Productivity", IconChar = "👥",
                Description = "Chat, meetings and classes for school and work",
                WingetId = "Microsoft.Teams",
            },
            new AppEntry {
                Id = "Element.Element",
                Name = "Element", Category = "Productivity", IconChar = "💬",
                Description = "Encrypted Matrix chat client",
                WingetId = "Element.Element",
            },
            new AppEntry {
                Id = "OpenAI.ChatGPT",
                Name = "ChatGPT Desktop", Category = "Productivity", IconChar = "✨",
                Description = "OpenAI's desktop app for ChatGPT and Codex",
                WingetId = "OpenAI.ChatGPT",
            },
            new AppEntry {
                Id = "Google.GoogleDrive",
                Name = "Google Drive", Category = "Productivity", IconChar = "📁",
                Description = "Sync Google Drive files to File Explorer",
                WingetId = "Google.GoogleDrive",
            },
            new AppEntry {
                Id = "Dropbox.Dropbox",
                Name = "Dropbox", Category = "Productivity", IconChar = "🗃️",
                Description = "Cloud file sync and sharing",
                WingetId = "Dropbox.Dropbox",
            },
            new AppEntry {
                Id = "Proton.ProtonDrive",
                Name = "Proton Drive", Category = "Productivity", IconChar = "☁️",
                Description = "End-to-end encrypted cloud storage",
                WingetId = "Proton.ProtonDrive",
            },
            new AppEntry {
                Id = "JGraph.Draw",
                Name = "draw.io", Category = "Productivity", IconChar = "📐",
                Description = "Diagrams, flowcharts and network maps offline",
                WingetId = "JGraph.Draw",
            },
            new AppEntry {
                Id = "geeksoftwareGmbH.PDF24Creator",
                Name = "PDF24 Creator", Category = "Productivity", IconChar = "📄",
                Description = "Free toolbox to merge, split, compress and convert PDFs",
                WingetId = "geeksoftwareGmbH.PDF24Creator",
            },
            new AppEntry {
                Id = "calibre.calibre",
                Name = "calibre", Category = "Productivity", IconChar = "📚",
                Description = "E-book library manager, converter and reader",
                WingetId = "calibre.calibre",
            },
            new AppEntry {
                Id = "Xournal++.Xournal++",
                Name = "Xournal++", Category = "Productivity", IconChar = "✍️",
                Description = "Handwritten notes and PDF annotation (great with a pen)",
                WingetId = "Xournal++.Xournal++",
            },

            // ── GAMING (batch 5 — Dec 2026) ──────────────────────────────────────
            new AppEntry {
                Id = "Modrinth.ModrinthApp",
                Name = "Modrinth App", Category = "Gaming", IconChar = "🟢",
                Description = "Open-source Minecraft launcher for Modrinth modpacks",
                WingetId = "Modrinth.ModrinthApp",
            },
            new AppEntry {
                Id = "Overwolf.CurseForge",
                Name = "CurseForge", Category = "Gaming", IconChar = "🔥",
                Description = "Mod and modpack manager for Minecraft and more",
                WingetId = "Overwolf.CurseForge",
            },
            new AppEntry {
                Id = "Amazon.Games",
                Name = "Amazon Games", Category = "Gaming", IconChar = "📦",
                Description = "Launcher for Prime Gaming and Amazon games",
                WingetId = "Amazon.Games",
            },
            new AppEntry {
                Id = "Nvidia.GeForceNow",
                Name = "GeForce NOW", Category = "Gaming", IconChar = "☁️",
                Description = "Stream your PC game library from the cloud",
                WingetId = "Nvidia.GeForceNow",
            },
            new AppEntry {
                Id = "PCSX2Team.PCSX2",
                Name = "PCSX2", Category = "Gaming", IconChar = "🕹️",
                Description = "PlayStation 2 emulator",
                WingetId = "PCSX2Team.PCSX2",
            },
            new AppEntry {
                Id = "PPSSPPTeam.PPSSPP",
                Name = "PPSSPP", Category = "Gaming", IconChar = "🎮",
                Description = "PSP emulator",
                WingetId = "PPSSPPTeam.PPSSPP",
            },
            new AppEntry {
                Id = "Stenzek.DuckStation",
                Name = "DuckStation", Category = "Gaming", IconChar = "🦆",
                Description = "Fast PlayStation 1 emulator",
                WingetId = "Stenzek.DuckStation",
            },
            new AppEntry {
                Id = "Cemu.Cemu",
                Name = "Cemu", Category = "Gaming", IconChar = "🍄",
                Description = "Wii U emulator",
                WingetId = "Cemu.Cemu",
            },
            new AppEntry {
                Id = "SteelSeries.GG",
                Name = "SteelSeries GG", Category = "Gaming", IconChar = "⚙️",
                Description = "Settings and Sonar audio for SteelSeries gear",
                WingetId = "SteelSeries.GG",
            },
            new AppEntry {
                Id = "Corsair.iCUE.5",
                Name = "Corsair iCUE", Category = "Gaming", IconChar = "🌈",
                Description = "Lighting, fans and macros for Corsair hardware",
                WingetId = "Corsair.iCUE.5",
            },
            new AppEntry {
                Id = "OpenRGB.OpenRGB",
                Name = "OpenRGB", Category = "Gaming", IconChar = "🔆",
                Description = "Open-source RGB control for every brand",
                WingetId = "OpenRGB.OpenRGB",
            },
            new AppEntry {
                Id = "WhirlwindFX.SignalRgb",
                Name = "SignalRGB", Category = "Gaming", IconChar = "💡",
                Description = "Sync RGB lighting across devices and games",
                WingetId = "WhirlwindFX.SignalRgb",
            },
            new AppEntry {
                Id = "Mumble.Mumble.Client",
                Name = "Mumble", Category = "Gaming", IconChar = "🎧",
                Description = "Low-latency open-source voice chat",
                WingetId = "Mumble.Mumble.Client",
            },

            // ── UTILITIES & SYSTEM TOOLS (batch 5 — Dec 2026) ────────────────────
            new AppEntry {
                Id = "Microsoft.Sysinternals.Suite",
                Name = "Sysinternals Suite", Category = "Utilities & System Tools", IconChar = "🧰",
                Description = "Every Sysinternals tool in one folder",
                WingetId = "Microsoft.Sysinternals.Suite",
            },
            new AppEntry {
                Id = "Rem0o.FanControl",
                Name = "Fan Control", Category = "Utilities & System Tools", IconChar = "🌀",
                Description = "Custom fan curves from any temperature sensor",
                WingetId = "Rem0o.FanControl",
            },
            new AppEntry {
                Id = "LibreHardwareMonitor.LibreHardwareMonitor",
                Name = "Libre Hardware Monitor", Category = "Utilities & System Tools", IconChar = "🌡️",
                Description = "Open-source temps, fan speeds, voltages and loads",
                WingetId = "LibreHardwareMonitor.LibreHardwareMonitor",
            },
            new AppEntry {
                Id = "OCBase.OCCT.Personal",
                Name = "OCCT", Category = "Utilities & System Tools", IconChar = "🔥",
                Description = "CPU/GPU/RAM stress testing and stability checks",
                WingetId = "OCBase.OCCT.Personal",
            },
            new AppEntry {
                Id = "Giorgiotani.Peazip",
                Name = "PeaZip", Category = "Utilities & System Tools", IconChar = "🫛",
                Description = "Open-source archiver with 200+ formats",
                WingetId = "Giorgiotani.Peazip",
            },
            new AppEntry {
                Id = "FilesCommunity.Files",
                Name = "Files", Category = "Utilities & System Tools", IconChar = "🗂️",
                Description = "Modern tabbed file manager for Windows",
                WingetId = "FilesCommunity.Files",
            },
            new AppEntry {
                Id = "CodeSector.TeraCopy",
                Name = "TeraCopy", Category = "Utilities & System Tools", IconChar = "📋",
                Description = "Faster, verified file copying with a queue",
                WingetId = "CodeSector.TeraCopy",
            },
            new AppEntry {
                Id = "JAMSoftware.TreeSize.Free",
                Name = "TreeSize Free", Category = "Utilities & System Tools", IconChar = "🌳",
                Description = "See which folders are eating your disk",
                WingetId = "JAMSoftware.TreeSize.Free",
            },
            new AppEntry {
                Id = "QL-Win.QuickLook",
                Name = "QuickLook", Category = "Utilities & System Tools", IconChar = "👁️",
                Description = "Press Space to preview any file, macOS-style",
                WingetId = "QL-Win.QuickLook",
            },
            new AppEntry {
                Id = "flux.flux",
                Name = "f.lux", Category = "Utilities & System Tools", IconChar = "🌙",
                Description = "Warms your display at night",
                WingetId = "flux.flux",
            },
            new AppEntry {
                Id = "Sandboxie.Plus",
                Name = "Sandboxie Plus", Category = "Utilities & System Tools", IconChar = "📦",
                Description = "Run programs in an isolated sandbox",
                WingetId = "Sandboxie.Plus",
            },
            new AppEntry {
                Id = "Balena.Etcher",
                Name = "balenaEtcher", Category = "Utilities & System Tools", IconChar = "💿",
                Description = "Flash OS images to USB drives and SD cards",
                WingetId = "Balena.Etcher",
            },
            new AppEntry {
                Id = "RaspberryPiFoundation.RaspberryPiImager",
                Name = "Raspberry Pi Imager", Category = "Utilities & System Tools", IconChar = "🍓",
                Description = "Write Raspberry Pi OS and others to SD cards",
                WingetId = "RaspberryPiFoundation.RaspberryPiImager",
            },
            new AppEntry {
                Id = "AnyDesk.AnyDesk",
                Name = "AnyDesk", Category = "Utilities & System Tools", IconChar = "🔴",
                Description = "Fast remote desktop access",
                WingetId = "AnyDesk.AnyDesk",
            },
            new AppEntry {
                Id = "TeamViewer.TeamViewer",
                Name = "TeamViewer", Category = "Utilities & System Tools", IconChar = "🔵",
                Description = "Remote access and support",
                WingetId = "TeamViewer.TeamViewer",
            },
            new AppEntry {
                Id = "angryziber.AngryIPScanner",
                Name = "Angry IP Scanner", Category = "Utilities & System Tools", IconChar = "😠",
                Description = "Fast network IP and port scanner",
                WingetId = "angryziber.AngryIPScanner",
            },

            // ── CUSTOMIZATION (batch 5 — Dec 2026) ───────────────────────────────
            new AppEntry {
                Id = "Seelen.SeelenUI",
                Name = "Seelen UI", Category = "Customization", IconChar = "🧩",
                Description = "Fully customizable desktop environment layer",
                WingetId = "Seelen.SeelenUI",
            },
            new AppEntry {
                Id = "Open-Shell.Open-Shell-Menu",
                Name = "Open-Shell", Category = "Customization", IconChar = "🐚",
                Description = "Classic Start menu and Explorer tweaks",
                WingetId = "Open-Shell.Open-Shell-Menu",
            },
            new AppEntry {
                Id = "MicaForEveryone.MicaForEveryone",
                Name = "Mica For Everyone", Category = "Customization", IconChar = "🪟",
                Description = "Mica/acrylic backdrops on any app's title bar",
                WingetId = "MicaForEveryone.MicaForEveryone",
            },
            new AppEntry {
                Id = "t1m0thyj.WinDynamicDesktop",
                Name = "WinDynamicDesktop", Category = "Customization", IconChar = "🌅",
                Description = "macOS-style wallpapers that change with the sun",
                WingetId = "t1m0thyj.WinDynamicDesktop",
            },
            new AppEntry {
                Id = "glzr-io.zebar",
                Name = "Zebar", Category = "Customization", IconChar = "📊",
                Description = "Custom status bars and widgets (pairs with GlazeWM)",
                WingetId = "glzr-io.zebar",
            },

            // ── SECURITY & PRIVACY (batch 5 — Dec 2026) ──────────────────────────
            new AppEntry {
                Id = "Oracle.VirtualBox",
                Name = "VirtualBox", Category = "Security & Privacy", IconChar = "📦",
                Description = "Free virtual machines for labs and testing",
                WingetId = "Oracle.VirtualBox",
            },
            new AppEntry {
                Id = "x64dbg.x64dbg",
                Name = "x64dbg", Category = "Security & Privacy", IconChar = "🐞",
                Description = "Open-source debugger for reverse engineering",
                WingetId = "x64dbg.x64dbg",
            },
            new AppEntry {
                Id = "WerWolv.ImHex",
                Name = "ImHex", Category = "Security & Privacy", IconChar = "🔣",
                Description = "Hex editor for reverse engineers with pattern language",
                WingetId = "WerWolv.ImHex",
            },
            new AppEntry {
                Id = "dnSpyEx.dnSpy",
                Name = "dnSpyEx", Category = "Security & Privacy", IconChar = "🔬",
                Description = ".NET debugger and decompiler",
                WingetId = "dnSpyEx.dnSpy",
            },
            new AppEntry {
                Id = "SleuthKit.Autopsy",
                Name = "Autopsy", Category = "Security & Privacy", IconChar = "🕵️",
                Description = "Digital forensics platform (The Sleuth Kit GUI)",
                WingetId = "SleuthKit.Autopsy",
            },
            new AppEntry {
                Id = "ZAP.ZAP",
                Name = "ZAP", Category = "Security & Privacy", IconChar = "⚡",
                Description = "OWASP web app security scanner and proxy",
                WingetId = "ZAP.ZAP",
            },
            new AppEntry {
                Id = "mitmproxy.mitmproxy",
                Name = "mitmproxy", Category = "Security & Privacy", IconChar = "🪝",
                Description = "Interactive TLS-capable intercepting proxy",
                WingetId = "mitmproxy.mitmproxy",
            },
            new AppEntry {
                Id = "Telerik.Fiddler.Classic",
                Name = "Fiddler Classic", Category = "Security & Privacy", IconChar = "🎻",
                Description = "Free HTTP(S) debugging proxy",
                WingetId = "Telerik.Fiddler.Classic",
            },
            new AppEntry {
                Id = "Microsoft.Sysinternals.ProcessMonitor",
                Name = "Process Monitor", Category = "Security & Privacy", IconChar = "📡",
                Description = "Live file, registry and process activity",
                WingetId = "Microsoft.Sysinternals.ProcessMonitor",
            },
            new AppEntry {
                Id = "Microsoft.Sysinternals.Sysmon",
                Name = "Sysmon", Category = "Security & Privacy", IconChar = "🛰️",
                Description = "Logs process, network and file events to the event log",
                WingetId = "Microsoft.Sysinternals.Sysmon",
            },
            new AppEntry {
                Id = "GnuPG.Gpg4win",
                Name = "Gpg4win", Category = "Security & Privacy", IconChar = "🔏",
                Description = "GnuPG encryption and signing with Kleopatra",
                WingetId = "GnuPG.Gpg4win",
            },
            new AppEntry {
                Id = "DominikReichl.KeePass",
                Name = "KeePass", Category = "Security & Privacy", IconChar = "🗝️",
                Description = "Classic open-source password manager",
                WingetId = "DominikReichl.KeePass",
            },
            new AppEntry {
                Id = "Proton.ProtonPass",
                Name = "Proton Pass", Category = "Security & Privacy", IconChar = "🛂",
                Description = "Open-source end-to-end encrypted password manager",
                WingetId = "Proton.ProtonPass",
            },
            new AppEntry {
                Id = "ente-io.auth-desktop",
                Name = "Ente Auth", Category = "Security & Privacy", IconChar = "🔢",
                Description = "Open-source 2FA codes with encrypted sync",
                WingetId = "ente-io.auth-desktop",
            },
            new AppEntry {
                Id = "Yubico.Authenticator",
                Name = "Yubico Authenticator", Category = "Security & Privacy", IconChar = "🔑",
                Description = "TOTP codes stored on your YubiKey",
                WingetId = "Yubico.Authenticator",
            },
            new AppEntry {
                Id = "MullvadVPN.MullvadVPN",
                Name = "Mullvad VPN", Category = "Security & Privacy", IconChar = "🛡️",
                Description = "Privacy-first VPN with no account email",
                WingetId = "MullvadVPN.MullvadVPN",
            },

        };
    }
}
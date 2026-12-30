using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CornDownloader
{
    // A one-click selection. Built-in presets and the user's own are both plain
    // SelectionPacks — the same .corn format Export/Import and --pack use — so a preset can
    // be shared, edited by hand or fed to headless mode unchanged.
    internal sealed class preset
    {
        public string        name        { get; init; }
        public string        emoji       { get; init; }
        public string        description { get; init; }
        public selectionPack pack        { get; init; }
        public string        filePath    { get; init; }   // null for built-ins
        public bool          isUser      => filePath != null;
    }

    internal static class presets
    {
        // Ids must match appCatalog entry Ids; mainForm logs any that don't resolve.
        public static IReadOnlyList<preset> builtIn { get; } = new[]
        {
            make("Recommended", "⭐", "The essentials for a new PC.",
                appCatalog.all.Where(a => a.isRecommended).Select(a => a.id).ToArray()),

            make("Gaming PC", "🎮", "Launchers, voice chat, capture and performance overlays.",
                "Valve.Steam", "EpicGames.EpicGamesLauncher", "GOG.Galaxy", "Discord.Discord",
                "Playnite.Playnite", "Guru3D.Afterburner", "Guru3D.RTSS", "OBSProject.OBSStudio",
                "REALiX.HWiNFO", "Brave.Brave", "7zip.7zip", "VideoLAN.VLC"),

            make("Dev Machine", "💻", "Editor, Git, runtimes, terminal and API tooling.",
                "Microsoft.VisualStudioCode", "Git.Git", "GitHub.cli", "GitHub.GitHubDesktop",
                "Microsoft.WindowsTerminal", "Microsoft.PowerShell", "JanDeDobbeleer.OhMyPosh",
                "OpenJS.NodeJS.LTS", "Python.Python.3.12", "Microsoft.DotNet.SDK.10",
                "Bruno.Bruno", "WinMerge.WinMerge", "Notepad++.Notepad++", "voidtools.Everything",
                "Microsoft.PowerToys", "7zip.7zip"),

            make("Student", "🎓", "Notes, citations, flashcards, office docs and calls.",
                "Mozilla.Firefox", "ONLYOFFICE.DesktopEditors", "Obsidian.Obsidian", "DigitalScholar.Zotero",
                "Anki.Anki", "SumatraPDF.SumatraPDF", "Zoom.Zoom", "Discord.Discord",
                "Bitwarden.Bitwarden", "Spotify.Spotify", "VideoLAN.VLC", "7zip.7zip"),

            make("Security Lab", "🔐", "Traffic analysis, web testing, hex editing and Sysinternals.",
                "WiresharkFoundation.Wireshark", "PortSwigger.BurpSuite", "MHNexus.HxD",
                "KeePassXCTeam.KeePassXC", "IDRIX.VeraCrypt", "PuTTY.PuTTY", "WinSCP.WinSCP",
                "Microsoft.Sysinternals.ProcessExplorer", "Microsoft.Sysinternals.Autoruns",
                "Python.Python.3.12", "Microsoft.VisualStudioCode", "TorProject.TorBrowser",
                "Microsoft.WSL", "7zip.7zip"),
        };

        private static preset make(string name, string emoji, string description, params string[] ids) => new preset
        {
            name        = name,
            emoji       = emoji,
            description = description,
            pack        = new selectionPack
            {
                name        = name,
                description = description,
                apps        = ids.Select(id => new packedApp { id = id }).ToList()
            }
        };

        // User presets: every *.corn file in %AppData%\CornSystems\CornDownloader\presets.
        public static List<preset> loadUser()
        {
            var list = new List<preset>();
            try
            {
                if (!Directory.Exists(appPaths.presetsDir)) return list;
                foreach (var file in Directory.GetFiles(appPaths.presetsDir, "*.corn").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        var pack = settingsManager.readPack(file);
                        if (pack?.apps == null || pack.apps.Count == 0) continue;
                        list.Add(new preset
                        {
                            name        = string.IsNullOrWhiteSpace(pack.name) ? Path.GetFileNameWithoutExtension(file) : pack.name.Trim(),
                            emoji       = "📦",
                            description = string.IsNullOrWhiteSpace(pack.description) ? "Your saved preset." : pack.description,
                            pack        = pack,
                            filePath    = file
                        });
                    }
                    catch (Exception ex) { sessionLog.write($"PRESET {Path.GetFileName(file)}", ex); }
                }
            }
            catch (Exception ex) { sessionLog.write("PRESETS", ex); }
            return list;
        }

        public static string save(string name, selectionPack pack)
        {
            Directory.CreateDirectory(appPaths.presetsDir);
            string safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
            if (safe.Length == 0) safe = "preset";
            string path = Path.Combine(appPaths.presetsDir, safe + ".corn");
            pack.name = name;
            settingsManager.writePack(path, pack);
            return path;
        }
    }
}

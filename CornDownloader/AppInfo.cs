using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace CornDownloader
{
    // Identity strings live here so they aren't scattered as literals across the UI,
    // the User-Agent, the update checker and the log files.
    internal static class appInfo
    {
        public const string name        = "Corn Downloader";
        public const string publisher   = "Corn Systems";
        public const string repoOwner   = "Corn-Systems";
        public const string repoName    = "CornDownloader";
        public const string repoUrl     = "https://github.com/" + repoOwner + "/" + repoName;
        public const string releasesUrl = repoUrl + "/releases";

        private static string _version;

        // Read from <Version> in the .csproj (via AssemblyInformationalVersion),
        // stripped of any "+commit" suffix SourceLink might append.
        public static string version
        {
            get
            {
                if (_version != null) return _version;
                try
                {
                    var asm  = Assembly.GetExecutingAssembly();
                    var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                    if (string.IsNullOrWhiteSpace(info))
                        info = asm.GetName().Version?.ToString(3);
                    int plus = info?.IndexOf('+') ?? -1;
                    _version = plus > 0 ? info.Substring(0, plus) : (info ?? "0.0.0");
                }
                catch { _version = "0.0.0"; }
                return _version;
            }
        }

        private static bool? _elevated;

        public static bool isElevated
        {
            get
            {
                if (_elevated.HasValue) return _elevated.Value;
                try
                {
                    using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
                    var p = new System.Security.Principal.WindowsPrincipal(id);
                    _elevated = p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
                catch { _elevated = false; }
                return _elevated.Value;
            }
        }

        public static string userAgent => $"CornDownloader/{version} (+{repoUrl})";
    }

    // Every on-disk location the app uses, in one place. Program.cs, settingsManager
    // and sessionLog all go through here instead of rebuilding the same Path.Combine.
    internal static class appPaths
    {
        public const string vendor       = "CornSystems";
        public const string legacyVendor = "CornStudios";   // pre-Sep-2026 folder name
        public const string appFolder    = "CornDownloader";

        public static string dataDir      => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), vendor, appFolder);
        public static string legacyDataDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), legacyVendor, appFolder);

        public static string settingsFile => Path.Combine(dataDir, "settings.json");
        public static string crashLog     => Path.Combine(dataDir, "crash.log");
        public static string logsDir      => Path.Combine(dataDir, "logs");
        public static string presetsDir   => Path.Combine(dataDir, "presets");

        // The real Downloads known-folder (honours relocation / OneDrive redirection).
        // Falls back to %USERPROFILE%\Downloads if the shell call fails.
        public static string defaultDownloadFolder
        {
            get
            {
                try
                {
                    var guid = new Guid("374DE290-123F-4565-9164-39C4925E467B"); // FOLDERID_Downloads
                    if (shGetKnownFolderPath(guid, 0, IntPtr.Zero, out string path) == 0 && !string.IsNullOrEmpty(path))
                        return path;
                }
                catch (Exception ex) { sessionLog.write("PATHS", ex); }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            }
        }

        // One-time move of %AppData%\CornStudios\CornDownloader → %AppData%\CornSystems\CornDownloader
        // so the rebrand doesn't silently reset everyone's settings.
        public static void migrateLegacyData()
        {
            try
            {
                string oldDir = legacyDataDir, newDir = dataDir;
                if (!Directory.Exists(oldDir) || Directory.Exists(newDir)) return;

                Directory.CreateDirectory(Path.GetDirectoryName(newDir)!);
                try { Directory.Move(oldDir, newDir); return; }
                catch (Exception ex) { sessionLog.write("MIGRATE", ex); }   // cross-volume or locked — copy instead

                Directory.CreateDirectory(newDir);
                foreach (var f in Directory.GetFiles(oldDir))
                    File.Copy(f, Path.Combine(newDir, Path.GetFileName(f)), overwrite: false);
            }
            catch (Exception ex)
            {
                sessionLog.write($"[WARN] Legacy settings migration failed: {ex.Message}");
            }
        }

        public static void ensureDataDir()
        {
            try { Directory.CreateDirectory(dataDir); } catch (Exception ex) { sessionLog.write("PATHS", ex); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = true, EntryPoint = "SHGetKnownFolderPath")]
        private static extern int shGetKnownFolderPath(
            [MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken,
            [MarshalAs(UnmanagedType.LPWStr)] out string pszPath);
    }
}

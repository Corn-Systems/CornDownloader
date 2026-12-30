using System;
using System.IO;
using System.Linq;
using System.Text;

namespace CornDownloader
{
    // Persistent per-day log at %AppData%\CornSystems\CornDownloader\logs\yyyy-MM-dd.log.
    // The in-app log panel tees into this, and every swallowed exception in the
    // codebase reports here instead of vanishing into an empty catch.
    internal static class sessionLog
    {
        private static readonly object _lock = new object();
        private const int retentionDays = 14;
        private static bool _pruned;

        public static string currentFile => Path.Combine(appPaths.logsDir, $"{DateTime.Now:yyyy-MM-dd}.log");

        public static void write(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            try
            {
                lock (_lock)
                {
                    Directory.CreateDirectory(appPaths.logsDir);
                    if (!_pruned) { prune(); _pruned = true; }
                    File.AppendAllText(currentFile,
                        $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}", Encoding.UTF8);
                }
            }
            catch { /* logging must never take the app down */ }
        }

        public static void write(string tag, Exception ex)
        {
            if (ex == null) return;
            write($"[{tag}] {ex.GetType().Name}: {ex.Message}");
        }

        public static void sessionHeader(string mode)
        {
            write($"===== {appInfo.name} {appInfo.version} started ({mode}) — user={Environment.UserName}, elevated={appInfo.isElevated}, os={Environment.OSVersion.Version} =====");
        }

        private static void prune()
        {
            try
            {
                var cutoff = DateTime.Now.AddDays(-retentionDays);
                foreach (var f in Directory.GetFiles(appPaths.logsDir, "*.log")
                             .Where(f => File.GetLastWriteTime(f) < cutoff))
                    File.Delete(f);
                // The privacy policy says logs go after 14 days, and that includes this one outside the logs folder
                if (File.Exists(appPaths.crashLog) && File.GetLastWriteTime(appPaths.crashLog) < cutoff) File.Delete(appPaths.crashLog);
            }
            catch { /* prune is opportunistic */ }
        }
    }
}

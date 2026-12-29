using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CornDownloader
{
    // Command line:
    //   CornDownloader.exe                         normal GUI
    //   CornDownloader.exe --pack my.corn          GUI with the pack pre-selected
    //   CornDownloader.exe --pack my.corn --silent headless install, no windows
    //   CornDownloader.exe --apps Git.Git,VideoLAN.VLC --silent
    //   options: --folder <dir>  --no-winget  --scope user|machine  --check-update  --version  --help
    internal sealed class cliOptions
    {
        public string packPath     { get; private set; }
        public List<string> appIds { get; } = new();
        public bool   silent       { get; private set; }
        public string folder       { get; private set; }
        public bool   noWinget     { get; private set; }
        public string scope        { get; private set; }
        public bool   checkUpdate  { get; private set; }
        public bool   showVersion  { get; private set; }
        public bool   showHelp     { get; private set; }
        public string error        { get; private set; }

        public bool hasSelection => packPath != null || appIds.Count > 0;

        public static cliOptions parse(string[] args)
        {
            var o = new cliOptions();
            // Decide headless up front: parsing stops at the first bad argument, and a script
            // that passed --silent must never get a dialog, wherever the flag sits.
            o.silent = args.Any(x => x.Equals("--silent", StringComparison.OrdinalIgnoreCase) ||
                                     x.Equals("--headless", StringComparison.OrdinalIgnoreCase));
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string next(string flag)
                {
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal)) { o.error = $"{flag} requires a value."; return null; }
                    return args[++i];
                }

                switch (a.ToLowerInvariant())
                {
                    case "--pack":         o.packPath = next(a); break;
                    case "--apps":
                        var list = next(a);
                        if (list != null) o.appIds.AddRange(list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                        break;
                    case "--silent":
                    case "--headless":     break;   // handled above
                    case "--folder":       o.folder = next(a); break;
                    case "--no-winget":    o.noWinget = true; break;
                    case "--scope":
                        o.scope = next(a)?.ToLowerInvariant();
                        if (o.scope != null && o.scope != "user" && o.scope != "machine") o.error = "--scope must be 'user' or 'machine'.";
                        break;
                    case "--check-update": o.checkUpdate = true; break;
                    case "--version":
                    case "-v":             o.showVersion = true; break;
                    case "--help":
                    case "-h":
                    case "/?":             o.showHelp = true; break;
                    default:               o.error = $"Unknown argument: {a}"; break;
                }
                if (o.error != null) break;
            }

            if (o.error == null && o.silent && !o.hasSelection && !o.checkUpdate)
                o.error = "--silent needs --pack <file> or --apps <id,id,...>.";
            return o;
        }

        public static string helpText => string.Join(Environment.NewLine, new[]
        {
            $"{appInfo.name} {appInfo.version} — {appInfo.publisher}",
            "",
            "  CornDownloader.exe [options]",
            "",
            "  --pack <file>        Load a .corn/.json selection pack (exported from the app)",
            "  --apps <id,id,...>   Select catalog entries by Id (e.g. Git.Git,VideoLAN.VLC)",
            "  --silent             Headless: install the selection and exit, no windows",
            "  --folder <dir>       Download folder for direct-URL installers",
            "  --no-winget          Force direct-URL installs even if winget is present",
            "  --scope user|machine Pass --scope to winget (default: let winget decide)",
            "  --check-update       Print whether a newer release exists and exit",
            "  --version            Print the version and exit",
            "  --help               This text",
            "",
            "  Exit codes: 0 all succeeded · 1 one or more failed or cancelled · 2 bad arguments · 3 already running · 4 nothing to install",
        });
    }

    // `--silent` mode: same downloadManager as the GUI, console + session-log output only.
    internal static class cliRunner
    {
        public const int exitOk = 0, exitSomeFailed = 1, exitBadArgs = 2, exitAlreadyRunning = 3, exitNothing = 4;

        public static int run(cliOptions opts)
        {
            sessionLog.sessionHeader("headless");

            try { return runAsync(opts).GetAwaiter().GetResult(); }
            catch (Exception ex)
            {
                sessionLog.write("HEADLESS", ex);
                output($"fatal: {ex.Message}");
                return exitSomeFailed;
            }
        }

        private static async Task<int> runAsync(cliOptions opts)
        {
            if (opts.checkUpdate)
            {
                var u = await updateChecker.checkAsync();
                output(u == null ? "update check failed (offline?)"
                  : u.isNewer ? $"update available: {u.latestTag} (current {appInfo.version}) → {u.releaseUrl}"
                  : $"up to date ({appInfo.version})");
                if (!opts.silent || !opts.hasSelection) return exitOk;
            }

            List<appEntry> selection;
            List<string>   missing;
            try { selection = resolveSelection(opts, out missing); }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                output($"cannot read pack '{opts.packPath}': {ex.Message}");
                return exitBadArgs;
            }
            foreach (var m in missing) output($"warn: '{m}' not in catalog — skipped");
            if (selection.Count == 0) { output("nothing to install."); return exitNothing; }

            var dm = new downloadManager { wingetScope = opts.scope ?? "auto" };
            await dm.detectWingetAsync();
            bool preferWinget = !opts.noWinget;

            string folder = string.IsNullOrWhiteSpace(opts.folder) ? appPaths.defaultDownloadFolder : opts.folder;
            try { Directory.CreateDirectory(folder); }
            catch (Exception ex) { output($"cannot create folder '{folder}': {ex.Message}"); return exitBadArgs; }

            output($"{appInfo.name} {appInfo.version} — {selection.Count} app(s), winget={(dm.wingetAvailable ? "yes" : "no")}, elevated={appInfo.isElevated}");

            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (s, e) => { e.Cancel = true; cts.Cancel(); output("cancelling..."); };

            if (dm.wingetAvailable && preferWinget) await dm.refreshSourcesAsync(cts.Token);

            var results = await dm.installAllAsync(selection, folder, preferWinget,
                (app, status, msg) =>
                {
                    if (status is installStatus.success or installStatus.failed or installStatus.skipped)
                        output($"[{statusTag(status)}] {app.name}: {msg}");
                    else if (!msg.Contains('%'))
                        output($"[ .. ] {app.name}: {msg}");
                    sessionLog.write($"[{app.name}] {msg}");
                },
                null,
                cts.Token);

            int ok = results.Count(r => r.status == installStatus.success);
            int fail = results.Count(r => r.status == installStatus.failed);
            int skip = results.Count(r => r.status == installStatus.skipped);
            bool reboot = results.Any(r => r.rebootRequired);

            output($"done — {ok} succeeded, {fail} failed, {skip} skipped{(reboot ? " — RESTART REQUIRED" : "")}");
            output($"log: {sessionLog.currentFile}");
            bool cancelled = cts.IsCancellationRequested && skip > 0;   // Ctrl+C before everything ran
            return fail == 0 && !cancelled ? exitOk : exitSomeFailed;
        }

        public static List<appEntry> resolveSelection(cliOptions opts, out List<string> missing)
        {
            var wanted  = new List<(string id, string name, string pin)>();
            missing     = new List<string>();

            if (opts.packPath != null)
            {
                var pack = settingsManager.readPack(opts.packPath);
                foreach (var p in pack?.apps ?? new List<packedApp>())
                    wanted.Add((p.id, p.name, p.pinnedVersion));
            }
            foreach (var id in opts.appIds) wanted.Add((id, null, null));

            var result = new List<appEntry>();
            foreach (var (id, name, pin) in wanted)
            {
                var entry = appCatalog.find(id, name);
                if (entry == null) { missing.Add(id ?? name ?? "?"); continue; }
                if (result.Contains(entry)) continue;
                entry.pinnedVersion = pin;
                result.Add(entry);
            }
            return result;
        }

        private static string statusTag(installStatus s) => s switch
        {
            installStatus.success => " OK ",
            installStatus.failed  => "FAIL",
            installStatus.skipped => "SKIP",
            _                     => " .. "
        };

        public static bool consoleAttached { get; private set; }

        // WinExe has no console. Attach to the parent (cmd/PowerShell) when launched from
        // one so output shows up; when launched from a script with no console, output
        // still goes to the session log.
        public static void attachParentConsole()
        {
            try { consoleAttached = attachConsole(attachParentProcess); }
            catch (Exception ex) { sessionLog.write("CONSOLE", ex); }
        }

        public static void output(string line)
        {
            sessionLog.write("[CLI] " + line);
            if (!consoleAttached) return;
            try { Console.WriteLine(line); } catch (Exception) { /* console went away (closed pipe); the line is already in the session log */ }
        }

        private const int attachParentProcess = -1;
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "AttachConsole")] private static extern bool attachConsole(int dwProcessId);
    }
}

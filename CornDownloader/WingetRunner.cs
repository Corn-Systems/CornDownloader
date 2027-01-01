using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CornDownloader
{
    // winget / msiexec exit codes we make decisions on. Anything not listed is "failed".
    internal static class exitCodes
    {
        public const int success = 0;

        // winget (APPINSTALLER_CLI_ERROR_*) — HRESULTs, so they come back negative as int.
        public const int wingetUpdateNotApplicable     = unchecked((int)0x8A15002B);  // "No applicable update found"
        public const int wingetPackageAlreadyInstalled = unchecked((int)0x8A150061);  // "Package already installed"
        public const int wingetInstallInProgress       = unchecked((int)0x8A150102);  // installer reported another install running
        public const int wingetInstallAlreadyInstalled = unchecked((int)0x8A15010D);  // installer reported already installed
        public const int wingetInstallRebootToFinish   = unchecked((int)0x8A150109);
        public const int wingetInstallRebootToInstall  = unchecked((int)0x8A15010A);
        public const int wingetInstallRebootInitiated  = unchecked((int)0x8A15010B);
        public const int wingetInstallCancelledByUser  = unchecked((int)0x8A15010C);
        public const int wingetDownloadFailed          = unchecked((int)0x8A150008);  // installer URL dead / blocked
        public const int wingetNoApplicableInstaller   = unchecked((int)0x8A150010);  // nothing for this arch/scope
        public const int wingetInstallerHashMismatch   = unchecked((int)0x8A150011);  // vendor "latest" link moved on, manifest is stale
        public const int wingetNoPackageFound          = unchecked((int)0x8A150014);  // id not in any source
        public const int wingetPackageInUse            = unchecked((int)0x8A150101);  // app is running
        public const int wingetFileInUse               = unchecked((int)0x8A150103);
        public const int wingetDiskFull                = unchecked((int)0x8A150105);
        public const int wingetNoNetwork               = unchecked((int)0x8A150107);
        public const int wingetDowngrade               = unchecked((int)0x8A15010E);
        public const int wingetBlockedByPolicy         = unchecked((int)0x8A15010F);
        public const int wingetPackageInUseByApp       = unchecked((int)0x8A150111);

        // Windows Installer / most EXE installers
        public const int msiRebootInitiated = 1641;   // ERROR_SUCCESS_REBOOT_INITIATED
        public const int msiRebootRequired  = 3010;   // ERROR_SUCCESS_REBOOT_REQUIRED
        public const int msiAnotherInstallInProgress = 1618;
        public const int uacDeclined        = 1223;   // ERROR_CANCELLED from ShellExecute("runas")

        public static bool isWingetSuccess(int code) =>
            code == success || code == wingetUpdateNotApplicable || code == wingetPackageAlreadyInstalled ||
            code == wingetInstallAlreadyInstalled || code == wingetInstallRebootToFinish || code == wingetInstallRebootInitiated;

        public static bool isInstallerSuccess(int code) =>
            code == success || code == msiRebootRequired || code == msiRebootInitiated;

        // Transient "someone else is installing" — worth one delayed retry.
        public static bool isBusy(int code) =>
            code == wingetInstallInProgress || code == msiAnotherInstallInProgress;

        // winget couldn't get a working installer at all (package pulled from the repo, dead
        // download link, stale hash). The app's own direct link may still work.
        public static bool isWingetSourceProblem(int code) =>
            code == wingetNoPackageFound || code == wingetDownloadFailed ||
            code == wingetInstallerHashMismatch || code == wingetNoApplicableInstaller;

        public static bool needsReboot(int code) =>
            code == msiRebootRequired || code == msiRebootInitiated ||
            code == wingetInstallRebootToFinish || code == wingetInstallRebootToInstall || code == wingetInstallRebootInitiated;

        public static string describe(int code) => code switch
        {
            success                        => "success",
            wingetUpdateNotApplicable      => "no applicable update (already current)",
            wingetPackageAlreadyInstalled  => "package already installed",
            wingetInstallInProgress        => "another install is already in progress",
            wingetInstallAlreadyInstalled  => "installer reports already installed",
            wingetInstallRebootToFinish    => "success — reboot required to finish",
            wingetInstallRebootToInstall   => "reboot required before this can install",
            wingetInstallRebootInitiated   => "success — reboot initiated",
            wingetInstallCancelledByUser   => "cancelled by user (UAC declined?)",
            wingetNoPackageFound           => "package not found in winget sources (id renamed or removed?)",
            wingetDownloadFailed           => "winget couldn't download the installer",
            wingetNoApplicableInstaller    => "no installer for this architecture or scope",
            wingetInstallerHashMismatch    => "installer hash mismatch (winget manifest is out of date)",
            wingetPackageInUse             => "the app is running — close it and retry",
            wingetPackageInUseByApp        => "files are in use by another app — close it and retry",
            wingetFileInUse                => "a file the installer needs is in use",
            wingetDiskFull                 => "not enough disk space",
            wingetNoNetwork                => "the installer needs a network connection",
            wingetDowngrade                => "a newer version is already installed",
            wingetBlockedByPolicy          => "blocked by group policy",
            msiRebootRequired              => "success — reboot required",
            msiRebootInitiated             => "success — reboot initiated",
            msiAnotherInstallInProgress    => "another Windows Installer operation is in progress",
            uacDeclined                    => "UAC prompt was declined",
            _                              => $"exit code {code} (0x{code:X8})"
        };
    }

    internal sealed class wingetResult
    {
        public int    exitCode { get; init; }
        public bool   timedOut { get; init; }
        public bool   cancelled { get; init; }
        public string output   { get; init; } = "";
        public bool   succeeded => !timedOut && !cancelled && exitCodes.isWingetSuccess(exitCode);
    }

    // Single place that knows how to find and run winget.exe.
    //
    //  • resolve(): prefers the per-user App Execution Alias, then the packaged exe under
    //    Program Files\WindowsApps, then bare "winget" on PATH. The alias is missing when the
    //    app is launched elevated or from a different account (installer post-run, RunAs,
    //    scheduled tasks), which used to make the app think winget wasn't installed.
    //  • runAsync(): one implementation of "start, wire stdout/stderr, wait with timeout or
    //    cancellation, kill on either, dispose". Replaces four copy-pasted blocks.
    //  • A process-wide gate serialises every winget invocation. winget holds an install
    //    lock and MSI-based packages share the Windows Installer mutex, so parallel winget
    //    calls fail with "another install in progress" (MSI 1618 / winget 0x8A150102).
    internal static class wingetRunner
    {
        public static readonly TimeSpan scanTimeout    = TimeSpan.FromSeconds(90);   // export / upgrade listing on a fresh machine can be slow
        public static readonly TimeSpan quickTimeout   = TimeSpan.FromSeconds(20);   // --version, source update
        public static readonly TimeSpan versionsTimeout = TimeSpan.FromSeconds(30);

        private static readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private static string _exe;

        public static bool resolve()
        {
            foreach (var candidate in candidates())
            {
                try
                {
                    var psi = new ProcessStartInfo(candidate, "--version")
                    {
                        RedirectStandardOutput = true, RedirectStandardError = true,
                        UseShellExecute = false, CreateNoWindow = true
                    };
                    using var p = Process.Start(psi);
                    if (p == null) continue;
                    if (!p.WaitForExit((int)quickTimeout.TotalMilliseconds))
                    {
                        tryKill(p, "WINGET-KILL");
                        continue;
                    }
                    if (p.ExitCode == 0)
                    {
                        _exe = candidate;
                        sessionLog.write($"[WINGET] resolved: {candidate}");
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    sessionLog.write($"[WINGET] candidate '{candidate}' failed: {ex.Message}");
                }
            }
            sessionLog.write("[WINGET] not found — direct-URL installs only");
            return false;
        }

        private static IEnumerable<string> candidates()
        {
            string alias = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "WindowsApps", "winget.exe");
            if (File.Exists(alias)) yield return alias;

            string packaged = null;
            try
            {
                string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
                // <name>_<version>_<x64 or arm64>__<publisher>. Newest first, compared as numbers: as text, 1.9 came before 1.22
                if (Directory.Exists(root))
                    packaged = Directory.GetDirectories(root, "Microsoft.DesktopAppInstaller_*__8wekyb3d8bbwe")
                        .OrderByDescending(d => Version.TryParse(Path.GetFileName(d).Split('_')[1], out var v) ? v : new Version())
                        .Select(d => Path.Combine(d, "winget.exe"))
                        .FirstOrDefault(File.Exists);
            }
            catch (Exception ex) { sessionLog.write("WINGET-SCAN", ex); }   // WindowsApps is ACL'd
            if (packaged != null) yield return packaged;

            yield return "winget";
        }

        public static async Task<wingetResult> runAsync(
            string args, TimeSpan timeout, Action<string> onLine = null, CancellationToken ct = default)
        {
            if (_exe == null) return new wingetResult { exitCode = -1, output = "winget not available" };

            // Cancelling while queued behind another winget call must not throw out of the batch.
            try { await _gate.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return new wingetResult { exitCode = -1, cancelled = true }; }
            try
            {
                return await runUngatedAsync(args, timeout, onLine, ct).ConfigureAwait(false);
            }
            finally { _gate.Release(); }
        }

        private static async Task<wingetResult> runUngatedAsync(
            string args, TimeSpan timeout, Action<string> onLine, CancellationToken ct)
        {
            var output = new StringBuilder();
            Process proc = null;

            try
            {
                proc = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName               = _exe,
                        Arguments              = args + " --disable-interactivity",
                        RedirectStandardOutput = true,
                        RedirectStandardError  = true,
                        UseShellExecute        = false,
                        CreateNoWindow         = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        StandardErrorEncoding  = Encoding.UTF8
                    }
                };
                proc.OutputDataReceived += (s, e) => handleLine(e.Data, "");
                proc.ErrorDataReceived  += (s, e) => handleLine(e.Data, "[ERR] ");

                sessionLog.write($"[WINGET] > winget {args}");
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
                stop.CancelAfter(timeout);
                try { await proc.WaitForExitAsync(stop.Token).ConfigureAwait(false); }   // also drains the output readers
                catch (OperationCanceledException)
                {
                    tryKill(proc, "WINGET-KILL");
                    bool cancelled = ct.IsCancellationRequested;
                    sessionLog.write(cancelled ? "[WINGET] cancelled" : $"[WINGET] timed out after {timeout.TotalSeconds:0}s");
                    return new wingetResult { exitCode = -1, timedOut = !cancelled, cancelled = cancelled, output = snapshot() };
                }

                sessionLog.write($"[WINGET] < {exitCodes.describe(proc.ExitCode)}");
                return new wingetResult { exitCode = proc.ExitCode, output = snapshot() };
            }
            catch (Exception ex)
            {
                sessionLog.write("WINGET", ex);
                return new wingetResult { exitCode = -1, output = ex.Message };
            }
            finally { proc?.Dispose(); }

            void handleLine(string line, string prefix)
            {
                if (line == null) return;
                lock (output) output.AppendLine(prefix + line);
                onLine?.Invoke(prefix + line);
            }

            string snapshot() { lock (output) return output.ToString(); }
        }

        // Kills the process and everything it started. False when Windows refused, e.g. for an
        // elevated installer.
        public static bool tryKill(Process proc, string tag)
        {
            try
            {
                if (!proc.HasExited) proc.Kill(entireProcessTree: true);
                return true;
            }
            catch (Exception ex) { sessionLog.write(tag, ex); return false; }
        }
    }
}

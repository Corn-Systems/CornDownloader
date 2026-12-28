using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CornDownloader
{
    public enum InstallStatus
    {
        Pending,
        Downloading,
        Installing,
        Success,
        Failed,
        Skipped
    }

    public class InstallResult
    {
        public AppEntry App { get; set; }
        public InstallStatus Status { get; set; }
        public string Message { get; set; }
        public bool RebootRequired { get; set; }
        public int ExitCode { get; set; }   // winget exit code behind Status (0 when not applicable)

        public static InstallResult Of(AppEntry app, InstallStatus status, string message) =>
            new InstallResult { App = app, Status = status, Message = message };
    }

    public class DownloadManager
    {
        public bool WingetAvailable { get; private set; }
        public bool WingetDetected  { get; private set; }   // true once DetectWingetAsync has run

        // "auto" | "user" | "machine" — appended as --scope when not auto.
        public string WingetScope { get; set; } = "auto";

        private const int MaxParallelDownloads = 3;
        private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);   // no bytes for this long = dead connection
        private static readonly TimeSpan BusyRetryDelay = TimeSpan.FromSeconds(30); // "another install in progress" back-off

        private static readonly HttpClient _http;

        // Elevation prompts are ugly three-at-a-time; run the actual installer launches
        // one after another while downloads stay parallel.
        private static readonly SemaphoreSlim _installerGate = new SemaphoreSlim(1, 1);

        static DownloadManager()
        {
            _http = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = true,
                AutomaticDecompression = DecompressionMethods.None
            })
            {
                Timeout = Timeout.InfiniteTimeSpan   // we manage stall detection ourselves
            };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.UserAgent);
        }

        // Runs `winget --version` for up to three candidates (20 s timeout each), so never on
        // the UI thread.
        public async Task DetectWingetAsync()
        {
            WingetAvailable = await Task.Run(WingetRunner.Resolve);
            WingetDetected  = true;
        }

        private string ScopeArg => WingetScope is "user" or "machine" ? $" --scope {WingetScope}" : "";

        // ── winget: metadata ────────────────────────────────────────────────

        public async Task RefreshSourcesAsync(CancellationToken ct = default)
        {
            if (!WingetAvailable) return;
            var r = await WingetRunner.RunAsync("source update", WingetRunner.QuickTimeout, null, ct);
            if (!r.Succeeded && !r.Cancelled)
                SessionLog.Write($"[WINGET] source update did not complete cleanly ({ExitCodes.Describe(r.ExitCode)})");
        }

        // 'winget export' → JSON of installed packages that exist in a source. Far more
        // reliable than parsing the 'winget list' table.
        public async Task<HashSet<string>> GetAllInstalledIdsAsync(CancellationToken ct = default)
        {
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!WingetAvailable) return installed;

            string tempFile = Path.Combine(Path.GetTempPath(), $"corndownloader_{Guid.NewGuid():N}.json");
            try
            {
                var r = await WingetRunner.RunAsync(
                    $"export -o \"{tempFile}\" --accept-source-agreements --include-versions",
                    WingetRunner.ScanTimeout, null, ct);

                if (r.TimedOut) SessionLog.Write("[SCAN] installed scan timed out — tiles may not show installed state");
                if (!File.Exists(tempFile)) return installed;

                using var doc = JsonDocument.Parse(File.ReadAllText(tempFile, Encoding.UTF8));
                if (doc.RootElement.TryGetProperty("Sources", out var sources))
                    foreach (var source in sources.EnumerateArray())
                    {
                        if (!source.TryGetProperty("Packages", out var packages)) continue;
                        foreach (var pkg in packages.EnumerateArray())
                            if (pkg.TryGetProperty("PackageIdentifier", out var idProp) && idProp.GetString() is { Length: > 0 } id)
                                installed.Add(id);
                    }
            }
            catch (JsonException ex) { SessionLog.Write("[SCAN] export JSON unreadable: " + ex.Message); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { SessionLog.Write("SCAN", ex); }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch (Exception ex) { SessionLog.Write("SCAN-CLEANUP", ex); }
            }
            return installed;
        }

        // Parses 'winget upgrade'. winget truncates long IDs with '…' to fit the (virtual)
        // console width, so besides exact token matches we also accept a truncated token
        // as a unique prefix of a catalog ID.
        public async Task<HashSet<string>> GetAvailableUpdatesAsync(CancellationToken ct = default)
        {
            var updatable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!WingetAvailable) return updatable;

            try
            {
                var r = await WingetRunner.RunAsync(
                    "upgrade --accept-source-agreements --include-unknown",
                    WingetRunner.ScanTimeout, null, ct);
                if (r.TimedOut) { SessionLog.Write("[SCAN] upgrade scan timed out"); return updatable; }

                var catalogIds = AppCatalog.All.Where(a => a.HasWinget).Select(a => a.WingetId).ToList();

                var tokens = r.Output.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var exact  = new HashSet<string>(tokens, StringComparer.OrdinalIgnoreCase);

                updatable.UnionWith(catalogIds.Where(exact.Contains));

                foreach (var raw in tokens)
                {
                    string t = raw.TrimEnd('…', '.');
                    if (t.Length == raw.Length || t.Length < 4) continue;   // not truncated / too short to be safe
                    var matches = catalogIds.Where(id => id.StartsWith(t, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (matches.Count == 1) updatable.Add(matches[0]);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { SessionLog.Write("SCAN-UPGRADE", ex); }

            return updatable;
        }

        public async Task<List<string>> GetAvailableVersionsAsync(AppEntry app, CancellationToken ct = default)
        {
            var versions = new List<string>();
            if (!WingetAvailable || !app.HasWinget) return versions;

            try
            {
                var r = await WingetRunner.RunAsync(
                    $"show --id {app.WingetId} --exact --versions --accept-source-agreements",
                    WingetRunner.VersionsTimeout, null, ct);

                bool pastHeader = false;
                foreach (var line in r.Output.Split('\n'))
                {
                    string t = line.Trim();
                    if (!pastHeader) { if (t.StartsWith("---", StringComparison.Ordinal)) pastHeader = true; continue; }
                    if (t.Length > 0 && (char.IsDigit(t[0]) || t[0] == 'v')) versions.Add(t);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { SessionLog.Write("VERSIONS", ex); }

            return versions;
        }

        // ── winget: install / upgrade ───────────────────────────────────────

        public async Task<InstallResult> UpgradeAsync(AppEntry app, Action<string> onProgress, CancellationToken ct = default)
        {
            onProgress?.Invoke($"Upgrading {app.Name}...");

            // --include-unknown must match the scan: without it winget refuses to upgrade an app
            // whose installed version it can't read, and exits with "update not applicable".
            var r = await WingetRunner.RunAsync(
                $"upgrade --id {app.WingetId} --exact --include-unknown --silent --accept-source-agreements --accept-package-agreements{ScopeArg}",
                Timeout.InfiniteTimeSpan, onProgress, ct);

            // Counts as success for an install (already current), but here nothing was upgraded.
            return r.ExitCode == ExitCodes.WingetUpdateNotApplicable
                ? InstallResult.Of(app, InstallStatus.Skipped, "winget found no applicable update.")
                : ToResult(app, r, $"{app.Name} upgraded successfully.");
        }

        public async Task<InstallResult> UninstallAsync(AppEntry app, Action<string> onProgress, CancellationToken ct = default)
        {
            if (!WingetAvailable || !app.HasWinget)
                return InstallResult.Of(app, InstallStatus.Failed, "Uninstall needs winget and a winget id.");

            onProgress?.Invoke($"Uninstalling {app.Name}...");

            // --accept-package-agreements is install-only; winget rejects it on uninstall.
            var r = await WingetRunner.RunAsync(
                $"uninstall --id {app.WingetId} --exact --silent --accept-source-agreements{ScopeArg}",
                Timeout.InfiniteTimeSpan, onProgress, ct);

            // "Not found" = removed outside the app since the last scan, which is what was asked for.
            return r.ExitCode == ExitCodes.WingetNoPackageFound
                ? InstallResult.Of(app, InstallStatus.Success, $"{app.Name} was already uninstalled.")
                : ToResult(app, r, $"{app.Name} uninstalled.");
        }

        private async Task<InstallResult> InstallViaWinget(AppEntry app, Action<string> onProgress, CancellationToken ct)
        {
            onProgress?.Invoke($"Installing {app.Name} via winget...");

            string version = string.IsNullOrEmpty(app.PinnedVersion) ? "" : $" --version \"{app.PinnedVersion}\"";
            string force   = app.ForceReinstall ? " --force" : "";
            string args    = $"install --id {app.WingetId} --exact{version} --silent --accept-source-agreements --accept-package-agreements{force}{ScopeArg}";

            var r = await WingetRunner.RunAsync(args, Timeout.InfiniteTimeSpan, onProgress, ct);

            // Something outside this app (Windows Update, another installer) holds the Windows
            // Installer lock. That usually clears within a minute — wait once and retry.
            if (ExitCodes.IsBusy(r.ExitCode))
            {
                onProgress?.Invoke($"Another installer is running — retrying {app.Name} in {BusyRetryDelay.TotalSeconds:0}s...");
                try { await Task.Delay(BusyRetryDelay, ct); }
                catch (OperationCanceledException) { return InstallResult.Of(app, InstallStatus.Skipped, "Cancelled."); }
                r = await WingetRunner.RunAsync(args, Timeout.InfiniteTimeSpan, onProgress, ct);
            }
            return ToResult(app, r, "Installed successfully via winget.");
        }

        private static InstallResult ToResult(AppEntry app, WingetResult r, string successMsg)
        {
            var result = r.Cancelled ? InstallResult.Of(app, InstallStatus.Skipped, "Cancelled.")
                       : r.Succeeded ? InstallResult.Of(app, InstallStatus.Success, successMsg)
                       :               InstallResult.Of(app, InstallStatus.Failed, $"winget: {ExitCodes.Describe(r.ExitCode)}");
            result.RebootRequired = ExitCodes.NeedsReboot(r.ExitCode);
            result.ExitCode       = r.ExitCode;
            return result;
        }

        // ── Dispatch ────────────────────────────────────────────────────────

        public async Task<InstallResult> InstallAsync(
            AppEntry app, string downloadFolder, bool preferWinget, Action<string> onProgress, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested)
                return InstallResult.Of(app, InstallStatus.Skipped, "Cancelled.");
            if (app.IsBundled)
                return InstallResult.Of(app, InstallStatus.Skipped, $"{app.Name} is included with {app.IsBundledWith} — install that instead.");

            if (!preferWinget || !WingetAvailable || !app.HasWinget)
                return app.HasDirect
                    ? await InstallViaDirectUrl(app, downloadFolder, onProgress, ct)
                    : InstallResult.Of(app, InstallStatus.Failed, "No installation method available.");

            var result = await InstallViaWinget(app, onProgress, ct);

            // Package pulled from winget-pkgs, dead installer link or stale hash: the vendor's
            // own "latest" link usually still works, so use it instead of failing the app.
            // Not for a pinned version: the direct link would silently install latest instead.
            if (result.Status == InstallStatus.Failed && app.HasDirect && string.IsNullOrEmpty(app.PinnedVersion)
                && ExitCodes.IsWingetSourceProblem(result.ExitCode))
            {
                SessionLog.Write($"[FALLBACK] {app.Name}: {result.Message} — trying direct download");
                onProgress?.Invoke($"winget couldn't install {app.Name} ({ExitCodes.Describe(result.ExitCode)}) — trying direct download...");
                result = await InstallViaDirectUrl(app, downloadFolder, onProgress, ct);
            }
            return result;
        }

        // ── Direct URL: download (resumable, verified) + run installer ──────

        private async Task<InstallResult> InstallViaDirectUrl(
            AppEntry app, string downloadFolder, Action<string> onProgress, CancellationToken ct)
        {
            string destPath = Path.Combine(downloadFolder, app.FileName);

            try
            {
                await DownloadWithResumeAsync(app, destPath, onProgress, ct);

                if (!string.IsNullOrEmpty(app.Sha256))
                {
                    onProgress?.Invoke($"Verifying {app.Name}...");
                    string actual = await ComputeSha256Async(destPath, ct);
                    if (!string.Equals(actual, app.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        TryDelete(destPath, "DIRECT-CLEANUP");
                        throw new InvalidDataException($"SHA-256 mismatch — expected {app.Sha256[..Math.Min(12, app.Sha256.Length)]}…, got {actual[..12]}…. File deleted.");
                    }
                }

                onProgress?.Invoke($"Download complete. Launching installer for {app.Name}...");
                int exitCode = await RunInstallerAsync(app, destPath, onProgress, ct);

                // Exit code first: an elevated installer can outlive Cancel and still finish.
                if (ExitCodes.IsInstallerSuccess(exitCode))
                {
                    TryDelete(destPath, "DIRECT-CLEANUP");   // a failed installer is kept, to inspect or run by hand
                    bool reboot = ExitCodes.NeedsReboot(exitCode);
                    var result = InstallResult.Of(app, InstallStatus.Success, reboot ? "Installed — restart required." : "Installer ran successfully.");
                    result.RebootRequired = reboot;
                    return result;
                }
                return ct.IsCancellationRequested
                    ? InstallResult.Of(app, InstallStatus.Skipped, "Cancelled.")
                    : InstallResult.Of(app, InstallStatus.Failed, $"Installer: {ExitCodes.Describe(exitCode)}. File kept at {destPath}");
            }
            catch (OperationCanceledException)
            {
                return InstallResult.Of(app, InstallStatus.Skipped, "Cancelled (partial download kept for resume).");
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ExitCodes.UacDeclined)
            {
                return InstallResult.Of(app, InstallStatus.Failed, "UAC prompt was declined — installer not run.");
            }
            catch (Exception ex)
            {
                SessionLog.Write($"DIRECT:{app.Name}", ex);
                return InstallResult.Of(app, InstallStatus.Failed, ex.Message);
            }
        }

        private static void TryDelete(string path, string tag)
        {
            try { File.Delete(path); }   // no-op when the file isn't there
            catch (Exception ex) { SessionLog.Write(tag, ex); }
        }

        private static async Task DownloadWithResumeAsync(AppEntry app, string destPath,
            Action<string> onProgress, CancellationToken ct)
        {
            // <file>.part.meta holds the validator (ETag / Last-Modified) of the response the
            // .part came from. It is sent back as If-Range, so if a "latest" link now points
            // at a newer build the server answers 200 and we start over instead of splicing
            // two different files together. No validator → no resume.
            string partPath  = destPath + ".part";
            string metaPath  = partPath + ".meta";
            long   existing  = 0;
            string validator = null;
            try
            {
                if (File.Exists(partPath) && File.Exists(metaPath))
                {
                    existing  = new FileInfo(partPath).Length;
                    validator = File.ReadAllText(metaPath).Trim();
                }
            }
            catch (Exception ex) { SessionLog.Write("DL-PART", ex); }
            if (string.IsNullOrEmpty(validator)) existing = 0;

            using var req = new HttpRequestMessage(HttpMethod.Get, app.DirectUrl);
            if (existing > 0)
            {
                req.Headers.Range = new RangeHeaderValue(existing, null);
                req.Headers.TryAddWithoutValidation("If-Range", validator);
            }

            using var response = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

            bool resuming = existing > 0 && response.StatusCode == HttpStatusCode.PartialContent;
            if (existing > 0 && !resuming)
            {
                // Server ignored Range, the file changed (If-Range → 200), or the .part is stale/oversized (416) — start over.
                SessionLog.Write($"[DL] {app.Name}: cannot resume ({(int)response.StatusCode}), restarting download");
                existing = 0;
                TryDelete(partPath, "DL-PART");
                TryDelete(metaPath, "DL-PART");
                if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                {
                    await DownloadWithResumeAsync(app, destPath, onProgress, ct);   // .part is gone, so no Range header → no loop
                    return;
                }
            }
            response.EnsureSuccessStatusCode();

            // A dead "latest" link usually redirects to a landing page; don't save HTML as Setup.exe and run it.
            string mediaType = response.Content.Headers.ContentType?.MediaType ?? "";
            if (mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The download link returned a web page ({mediaType}), not an installer — the link is probably dead.");

            if (!resuming) SaveValidator(response, metaPath);

            long? total = response.Content.Headers.ContentLength;
            if (total.HasValue) total += existing;   // ContentLength of a 206 is the remainder

            onProgress?.Invoke(resuming ? $"Resuming {app.Name} from {existing / 1024 / 1024} MB..." : $"Downloading {app.Name}...");

            using (var stallCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            using (var stream   = await response.Content.ReadAsStreamAsync(ct))
            using (var file     = new FileStream(partPath, resuming ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var  buffer  = new byte[1 << 16];
                long read    = existing;
                int  lastPct = -1;
                int  bytes;

                stallCts.CancelAfter(StallTimeout);
                while (true)
                {
                    try { bytes = await stream.ReadAsync(buffer, stallCts.Token); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        throw new IOException($"Download stalled — no data for {StallTimeout.TotalSeconds:0}s. Retry to resume.");
                    }
                    if (bytes <= 0) break;
                    stallCts.CancelAfter(StallTimeout);   // reset the watchdog on every chunk

                    await file.WriteAsync(buffer.AsMemory(0, bytes), ct);
                    read += bytes;
                    if (total > 0)
                    {
                        int pct = (int)(read * 100 / total.Value);
                        if (pct != lastPct) { lastPct = pct; onProgress?.Invoke($"Downloading {app.Name}: {pct}%"); }
                    }
                }
            }

            File.Move(partPath, destPath, overwrite: true);
            TryDelete(metaPath, "DL-PART");
        }

        private static void SaveValidator(HttpResponseMessage response, string metaPath)
        {
            try
            {
                var etag = response.Headers.ETag;
                string validator = etag != null && !etag.IsWeak
                    ? etag.ToString()
                    : response.Content.Headers.LastModified?.ToString("R");

                if (string.IsNullOrEmpty(validator)) File.Delete(metaPath);
                else File.WriteAllText(metaPath, validator);
            }
            catch (Exception ex) { SessionLog.Write("DL-PART", ex); }
        }

        private static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
            return Convert.ToHexString(await SHA256.HashDataAsync(file, ct));
        }

        private static async Task<int> RunInstallerAsync(AppEntry app, string destPath, Action<string> onProgress, CancellationToken ct)
        {
            bool   msi    = Path.GetExtension(destPath).Equals(".msi", StringComparison.OrdinalIgnoreCase);
            string silent = !string.IsNullOrEmpty(app.SilentArgs) ? app.SilentArgs
                          : msi ? "/passive /norestart" : "/S /silent /quiet /passive /norestart";
            var psi = msi ? new ProcessStartInfo("msiexec", $"/i \"{destPath}\" {silent}")
                          : new ProcessStartInfo(destPath, silent);
            psi.UseShellExecute = true;
            psi.Verb            = "runas";

            await _installerGate.WaitAsync(ct);
            try
            {
                SessionLog.Write($"[INSTALLER] > \"{psi.FileName}\" {psi.Arguments}");
                using var proc = Process.Start(psi)
                    ?? throw new InvalidOperationException("Process.Start returned null — the installer could not be launched.");
                using var reg = ct.Register(() =>
                {
                    // The installer is elevated and this app isn't, so Windows can refuse the kill.
                    if (!WingetRunner.TryKill(proc, "INSTALLER-KILL"))
                        onProgress?.Invoke($"Can't stop the {app.Name} installer (it runs as admin) — close it yourself or let it finish.");
                });
                await proc.WaitForExitAsync(CancellationToken.None);
                SessionLog.Write($"[INSTALLER] < {ExitCodes.Describe(proc.ExitCode)}");
                return proc.ExitCode;
            }
            finally { _installerGate.Release(); }
        }

        // ── Batch ───────────────────────────────────────────────────────────

        public async Task<List<InstallResult>> InstallAllAsync(
            List<AppEntry> apps, string downloadFolder, bool preferWinget,
            Action<AppEntry, InstallStatus, string> onAppProgress,
            Action<int, int> onOverallProgress,
            CancellationToken ct = default)
        {
            var results = new List<InstallResult>();

            // Downloads run in parallel; winget calls and installer launches are
            // serialised inside WingetRunner / RunInstallerAsync respectively.
            using var slots = new SemaphoreSlim(MaxParallelDownloads);

            await Task.WhenAll(apps.Select(async app =>
            {
                await slots.WaitAsync();
                try
                {
                    InstallResult result;
                    try
                    {
                        if (!ct.IsCancellationRequested) onAppProgress?.Invoke(app, InstallStatus.Installing, $"Starting {app.Name}...");
                        result = await InstallAsync(app, downloadFolder, preferWinget,
                            msg => onAppProgress?.Invoke(app,
                                msg.StartsWith("Downloading", StringComparison.Ordinal) || msg.StartsWith("Resuming", StringComparison.Ordinal)
                                    ? InstallStatus.Downloading : InstallStatus.Installing, msg), ct);
                    }
                    catch (Exception ex)
                    {
                        // One app blowing up must not lose every other result or leave the UI stuck "installing".
                        SessionLog.Write($"INSTALL:{app.Name}", ex);
                        result = InstallResult.Of(app, InstallStatus.Failed, ex.Message);
                    }

                    int done;
                    lock (results) { results.Add(result); done = results.Count; }
                    onOverallProgress?.Invoke(done, apps.Count);
                    onAppProgress?.Invoke(app, result.Status, result.Message);
                }
                finally { slots.Release(); }
            }));
            return results;
        }
    }
}

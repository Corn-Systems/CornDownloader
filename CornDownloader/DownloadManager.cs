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
    public enum installStatus
    {
        pending,
        downloading,
        installing,
        success,
        failed,
        skipped
    }

    public class installResult
    {
        public appEntry app { get; set; }
        public installStatus status { get; set; }
        public string message { get; set; }
        public bool rebootRequired { get; set; }
        public int exitCode { get; set; }   // winget exit code behind Status (0 when not applicable)

        // Shown in the log and the copied report, where the enum's own camelCase name would leak through.
        public string statusText => status switch
        {
            installStatus.pending     => "Pending",
            installStatus.downloading => "Downloading",
            installStatus.installing  => "Installing",
            installStatus.success     => "Success",
            installStatus.failed      => "Failed",
            _                         => "Skipped"
        };

        public static installResult of(appEntry app, installStatus status, string message) =>
            new installResult { app = app, status = status, message = message };
    }

    public class downloadManager
    {
        public bool wingetAvailable { get; private set; }
        public bool wingetDetected  { get; private set; }   // true once detectWingetAsync has run

        // "auto" | "user" | "machine" — appended as --scope when not auto.
        public string wingetScope { get; set; } = "auto";

        private const int maxParallelDownloads = 3;
        private static readonly TimeSpan stallTimeout = TimeSpan.FromSeconds(60);   // no bytes for this long = dead connection
        private static readonly TimeSpan busyRetryDelay = TimeSpan.FromSeconds(30); // "another install in progress" back-off

        private static readonly HttpClient _http;

        // Elevation prompts are ugly three-at-a-time; run the actual installer launches
        // one after another while downloads stay parallel.
        private static readonly SemaphoreSlim _installerGate = new SemaphoreSlim(1, 1);

        static downloadManager()
        {
            _http = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = true,
                AutomaticDecompression = DecompressionMethods.None
            })
            {
                Timeout = Timeout.InfiniteTimeSpan   // we manage stall detection ourselves
            };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(appInfo.userAgent);
        }

        // Runs `winget --version` for up to three candidates (20 s timeout each), so never on
        // the UI thread.
        public async Task detectWingetAsync()
        {
            wingetAvailable = await Task.Run(wingetRunner.resolve);
            wingetDetected  = true;
        }

        private string scopeArg => wingetScope is "user" or "machine" ? $" --scope {wingetScope}" : "";

        // ── winget: metadata ────────────────────────────────────────────────

        public async Task refreshSourcesAsync(CancellationToken ct = default)
        {
            if (!wingetAvailable) return;
            var r = await wingetRunner.runAsync("source update", wingetRunner.quickTimeout, null, ct);
            if (!r.succeeded && !r.cancelled)
                sessionLog.write($"[WINGET] source update did not complete cleanly ({exitCodes.describe(r.exitCode)})");
        }

        // 'winget export' → JSON of installed packages that exist in a source. Far more
        // reliable than parsing the 'winget list' table.
        public async Task<HashSet<string>> getAllInstalledIdsAsync(CancellationToken ct = default)
        {
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!wingetAvailable) return installed;

            string tempFile = Path.Combine(Path.GetTempPath(), $"corndownloader_{Guid.NewGuid():N}.json");
            try
            {
                var r = await wingetRunner.runAsync(
                    $"export -o \"{tempFile}\" --accept-source-agreements --include-versions",
                    wingetRunner.scanTimeout, null, ct);

                if (r.timedOut) sessionLog.write("[SCAN] installed scan timed out — tiles may not show installed state");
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
            catch (JsonException ex) { sessionLog.write("[SCAN] export JSON unreadable: " + ex.Message); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { sessionLog.write("SCAN", ex); }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch (Exception ex) { sessionLog.write("SCAN-CLEANUP", ex); }
            }
            return installed;
        }

        // Parses 'winget upgrade'. winget truncates long IDs with '…' to fit the (virtual)
        // console width, so besides exact token matches we also accept a truncated token
        // as a unique prefix of a catalog ID.
        public async Task<HashSet<string>> getAvailableUpdatesAsync(CancellationToken ct = default)
        {
            var updatable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!wingetAvailable) return updatable;

            try
            {
                var r = await wingetRunner.runAsync(
                    "upgrade --accept-source-agreements --include-unknown",
                    wingetRunner.scanTimeout, null, ct);
                if (r.timedOut) { sessionLog.write("[SCAN] upgrade scan timed out"); return updatable; }

                var catalogIds = appCatalog.all.Where(a => a.hasWinget).Select(a => a.wingetId).ToList();

                var tokens = r.output.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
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
            catch (Exception ex) { sessionLog.write("SCAN-UPGRADE", ex); }

            return updatable;
        }

        public async Task<List<string>> getAvailableVersionsAsync(appEntry app, CancellationToken ct = default)
        {
            var versions = new List<string>();
            if (!wingetAvailable || !app.hasWinget) return versions;

            try
            {
                var r = await wingetRunner.runAsync(
                    $"show --id {app.wingetId} --exact --versions --accept-source-agreements",
                    wingetRunner.versionsTimeout, null, ct);

                bool pastHeader = false;
                foreach (var line in r.output.Split('\n'))
                {
                    string t = line.Trim();
                    if (!pastHeader) { if (t.StartsWith("---", StringComparison.Ordinal)) pastHeader = true; continue; }
                    if (t.Length > 0 && (char.IsDigit(t[0]) || t[0] == 'v')) versions.Add(t);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { sessionLog.write("VERSIONS", ex); }

            return versions;
        }

        // ── winget: install / upgrade ───────────────────────────────────────

        public async Task<installResult> upgradeAsync(appEntry app, Action<string> onProgress, CancellationToken ct = default)
        {
            onProgress?.Invoke($"Upgrading {app.name}...");

            // --include-unknown must match the scan: without it winget refuses to upgrade an app
            // whose installed version it can't read, and exits with "update not applicable".
            var r = await wingetRunner.runAsync(
                $"upgrade --id {app.wingetId} --exact --include-unknown --silent --accept-source-agreements --accept-package-agreements{scopeArg}",
                Timeout.InfiniteTimeSpan, onProgress, ct);

            // Counts as success for an install (already current), but here nothing was upgraded.
            return r.exitCode == exitCodes.wingetUpdateNotApplicable
                ? installResult.of(app, installStatus.skipped, "winget found no applicable update.")
                : toResult(app, r, $"{app.name} upgraded successfully.");
        }

        public async Task<installResult> uninstallAsync(appEntry app, Action<string> onProgress, CancellationToken ct = default)
        {
            if (!wingetAvailable || !app.hasWinget)
                return installResult.of(app, installStatus.failed, "Uninstall needs winget and a winget id.");

            onProgress?.Invoke($"Uninstalling {app.name}...");

            // --accept-package-agreements is install-only; winget rejects it on uninstall.
            var r = await wingetRunner.runAsync(
                $"uninstall --id {app.wingetId} --exact --silent --accept-source-agreements{scopeArg}",
                Timeout.InfiniteTimeSpan, onProgress, ct);

            // "Not found" = removed outside the app since the last scan, which is what was asked for.
            return r.exitCode == exitCodes.wingetNoPackageFound
                ? installResult.of(app, installStatus.success, $"{app.name} was already uninstalled.")
                : toResult(app, r, $"{app.name} uninstalled.");
        }

        private async Task<installResult> installViaWinget(appEntry app, Action<string> onProgress, CancellationToken ct)
        {
            onProgress?.Invoke($"Installing {app.name} via winget...");

            string version = string.IsNullOrEmpty(app.pinnedVersion) ? "" : $" --version \"{app.pinnedVersion}\"";
            string force   = app.forceReinstall ? " --force" : "";
            string args    = $"install --id {app.wingetId} --exact{version} --silent --accept-source-agreements --accept-package-agreements{force}{scopeArg}";

            var r = await wingetRunner.runAsync(args, Timeout.InfiniteTimeSpan, onProgress, ct);

            // Something outside this app (Windows Update, another installer) holds the Windows
            // Installer lock. That usually clears within a minute — wait once and retry.
            if (exitCodes.isBusy(r.exitCode))
            {
                onProgress?.Invoke($"Another installer is running — retrying {app.name} in {busyRetryDelay.TotalSeconds:0}s...");
                try { await Task.Delay(busyRetryDelay, ct); }
                catch (OperationCanceledException) { return installResult.of(app, installStatus.skipped, "Cancelled."); }
                r = await wingetRunner.runAsync(args, Timeout.InfiniteTimeSpan, onProgress, ct);
            }
            return toResult(app, r, "Installed successfully via winget.");
        }

        private static installResult toResult(appEntry app, wingetResult r, string successMsg)
        {
            var result = r.cancelled ? installResult.of(app, installStatus.skipped, "Cancelled.")
                       : r.succeeded ? installResult.of(app, installStatus.success, successMsg)
                       :               installResult.of(app, installStatus.failed, $"winget: {exitCodes.describe(r.exitCode)}");
            result.rebootRequired = exitCodes.needsReboot(r.exitCode);
            result.exitCode       = r.exitCode;
            return result;
        }

        // ── Dispatch ────────────────────────────────────────────────────────

        public async Task<installResult> installAsync(
            appEntry app, string downloadFolder, bool preferWinget, Action<string> onProgress, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested)
                return installResult.of(app, installStatus.skipped, "Cancelled.");
            if (app.isBundled)
                return installResult.of(app, installStatus.skipped, $"{app.name} is included with {app.isBundledWith} — install that instead.");

            if (!preferWinget || !wingetAvailable || !app.hasWinget)
                return app.hasDirect
                    ? await installViaDirectUrl(app, downloadFolder, onProgress, ct)
                    : installResult.of(app, installStatus.failed, "No installation method available.");

            var result = await installViaWinget(app, onProgress, ct);

            // Package pulled from winget-pkgs, dead installer link or stale hash: the vendor's
            // own "latest" link usually still works, so use it instead of failing the app.
            // Not for a pinned version: the direct link would silently install latest instead.
            if (result.status == installStatus.failed && app.hasDirect && string.IsNullOrEmpty(app.pinnedVersion)
                && exitCodes.isWingetSourceProblem(result.exitCode))
            {
                sessionLog.write($"[FALLBACK] {app.name}: {result.message} — trying direct download");
                onProgress?.Invoke($"winget couldn't install {app.name} ({exitCodes.describe(result.exitCode)}) — trying direct download...");
                result = await installViaDirectUrl(app, downloadFolder, onProgress, ct);
            }
            return result;
        }

        // ── Direct URL: download (resumable, verified) + run installer ──────

        private async Task<installResult> installViaDirectUrl(
            appEntry app, string downloadFolder, Action<string> onProgress, CancellationToken ct)
        {
            string destPath = Path.Combine(downloadFolder, app.fileName);

            try
            {
                await downloadWithResumeAsync(app, destPath, onProgress, ct);

                if (!string.IsNullOrEmpty(app.sha256))
                {
                    onProgress?.Invoke($"Verifying {app.name}...");
                    string actual = await computeSha256Async(destPath, ct);
                    if (!string.Equals(actual, app.sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        tryDelete(destPath, "DIRECT-CLEANUP");
                        throw new InvalidDataException($"SHA-256 mismatch — expected {app.sha256[..Math.Min(12, app.sha256.Length)]}…, got {actual[..12]}…. File deleted.");
                    }
                }

                onProgress?.Invoke($"Download complete. Launching installer for {app.name}...");
                int exitCode = await runInstallerAsync(app, destPath, onProgress, ct);

                // Exit code first: an elevated installer can outlive Cancel and still finish.
                if (exitCodes.isInstallerSuccess(exitCode))
                {
                    tryDelete(destPath, "DIRECT-CLEANUP");   // a failed installer is kept, to inspect or run by hand
                    bool reboot = exitCodes.needsReboot(exitCode);
                    var result = installResult.of(app, installStatus.success, reboot ? "Installed — restart required." : "Installer ran successfully.");
                    result.rebootRequired = reboot;
                    return result;
                }
                return ct.IsCancellationRequested
                    ? installResult.of(app, installStatus.skipped, "Cancelled.")
                    : installResult.of(app, installStatus.failed, $"Installer: {exitCodes.describe(exitCode)}. File kept at {destPath}");
            }
            catch (OperationCanceledException)
            {
                return installResult.of(app, installStatus.skipped, "Cancelled (partial download kept for resume).");
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == exitCodes.uacDeclined)
            {
                return installResult.of(app, installStatus.failed, "UAC prompt was declined — installer not run.");
            }
            catch (Exception ex)
            {
                sessionLog.write($"DIRECT:{app.name}", ex);
                return installResult.of(app, installStatus.failed, ex.Message);
            }
        }

        private static void tryDelete(string path, string tag)
        {
            try { File.Delete(path); }   // no-op when the file isn't there
            catch (Exception ex) { sessionLog.write(tag, ex); }
        }

        private static async Task downloadWithResumeAsync(appEntry app, string destPath,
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
            catch (Exception ex) { sessionLog.write("DL-PART", ex); }
            if (string.IsNullOrEmpty(validator)) existing = 0;

            using var req = new HttpRequestMessage(HttpMethod.Get, app.directUrl);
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
                sessionLog.write($"[DL] {app.name}: cannot resume ({(int)response.StatusCode}), restarting download");
                existing = 0;
                tryDelete(partPath, "DL-PART");
                tryDelete(metaPath, "DL-PART");
                if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                {
                    await downloadWithResumeAsync(app, destPath, onProgress, ct);   // .part is gone, so no Range header → no loop
                    return;
                }
            }
            response.EnsureSuccessStatusCode();

            // A dead "latest" link usually redirects to a landing page; don't save HTML as Setup.exe and run it.
            string mediaType = response.Content.Headers.ContentType?.MediaType ?? "";
            if (mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The download link returned a web page ({mediaType}), not an installer — the link is probably dead.");

            if (!resuming) saveValidator(response, metaPath);

            long? total = response.Content.Headers.ContentLength;
            if (total.HasValue) total += existing;   // ContentLength of a 206 is the remainder

            onProgress?.Invoke(resuming ? $"Resuming {app.name} from {existing / 1024 / 1024} MB..." : $"Downloading {app.name}...");

            using (var stallCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            using (var stream   = await response.Content.ReadAsStreamAsync(ct))
            using (var file     = new FileStream(partPath, resuming ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var  buffer  = new byte[1 << 16];
                long read    = existing;
                int  lastPct = -1;
                int  bytes;

                stallCts.CancelAfter(stallTimeout);
                while (true)
                {
                    try { bytes = await stream.ReadAsync(buffer, stallCts.Token); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        throw new IOException($"Download stalled — no data for {stallTimeout.TotalSeconds:0}s. Retry to resume.");
                    }
                    if (bytes <= 0) break;
                    stallCts.CancelAfter(stallTimeout);   // reset the watchdog on every chunk

                    await file.WriteAsync(buffer.AsMemory(0, bytes), ct);
                    read += bytes;
                    if (total > 0)
                    {
                        int pct = (int)(read * 100 / total.Value);
                        if (pct != lastPct) { lastPct = pct; onProgress?.Invoke($"Downloading {app.name}: {pct}%"); }
                    }
                }
            }

            File.Move(partPath, destPath, overwrite: true);
            tryDelete(metaPath, "DL-PART");
        }

        private static void saveValidator(HttpResponseMessage response, string metaPath)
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
            catch (Exception ex) { sessionLog.write("DL-PART", ex); }
        }

        private static async Task<string> computeSha256Async(string path, CancellationToken ct)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
            return Convert.ToHexString(await SHA256.HashDataAsync(file, ct));
        }

        private static async Task<int> runInstallerAsync(appEntry app, string destPath, Action<string> onProgress, CancellationToken ct)
        {
            bool   msi    = Path.GetExtension(destPath).Equals(".msi", StringComparison.OrdinalIgnoreCase);
            string silent = !string.IsNullOrEmpty(app.silentArgs) ? app.silentArgs
                          : msi ? "/passive /norestart" : "/S /silent /quiet /passive /norestart";
            var psi = msi ? new ProcessStartInfo("msiexec", $"/i \"{destPath}\" {silent}")
                          : new ProcessStartInfo(destPath, silent);
            psi.UseShellExecute = true;
            psi.Verb            = "runas";

            await _installerGate.WaitAsync(ct);
            try
            {
                sessionLog.write($"[INSTALLER] > \"{psi.FileName}\" {psi.Arguments}");
                using var proc = Process.Start(psi)
                    ?? throw new InvalidOperationException("Process.Start returned null — the installer could not be launched.");
                using var reg = ct.Register(() =>
                {
                    // The installer is elevated and this app isn't, so Windows can refuse the kill.
                    if (!wingetRunner.tryKill(proc, "INSTALLER-KILL"))
                        onProgress?.Invoke($"Can't stop the {app.name} installer (it runs as admin) — close it yourself or let it finish.");
                });
                await proc.WaitForExitAsync(CancellationToken.None);
                sessionLog.write($"[INSTALLER] < {exitCodes.describe(proc.ExitCode)}");
                return proc.ExitCode;
            }
            finally { _installerGate.Release(); }
        }

        // ── Batch ───────────────────────────────────────────────────────────

        public async Task<List<installResult>> installAllAsync(
            List<appEntry> apps, string downloadFolder, bool preferWinget,
            Action<appEntry, installStatus, string> onAppProgress,
            Action<int, int> onOverallProgress,
            CancellationToken ct = default)
        {
            var results = new List<installResult>();

            // Downloads run in parallel; winget calls and installer launches are
            // serialised inside wingetRunner / runInstallerAsync respectively.
            using var slots = new SemaphoreSlim(maxParallelDownloads);

            await Task.WhenAll(apps.Select(async app =>
            {
                await slots.WaitAsync();
                try
                {
                    installResult result;
                    try
                    {
                        if (!ct.IsCancellationRequested) onAppProgress?.Invoke(app, installStatus.installing, $"Starting {app.name}...");
                        result = await installAsync(app, downloadFolder, preferWinget,
                            msg => onAppProgress?.Invoke(app,
                                msg.StartsWith("Downloading", StringComparison.Ordinal) || msg.StartsWith("Resuming", StringComparison.Ordinal)
                                    ? installStatus.downloading : installStatus.installing, msg), ct);
                    }
                    catch (Exception ex)
                    {
                        // One app blowing up must not lose every other result or leave the UI stuck "installing".
                        sessionLog.write($"INSTALL:{app.name}", ex);
                        result = installResult.of(app, installStatus.failed, ex.Message);
                    }

                    int done;
                    lock (results) { results.Add(result); done = results.Count; }
                    onOverallProgress?.Invoke(done, apps.Count);
                    onAppProgress?.Invoke(app, result.status, result.message);
                }
                finally { slots.Release(); }
            }));
            return results;
        }
    }
}

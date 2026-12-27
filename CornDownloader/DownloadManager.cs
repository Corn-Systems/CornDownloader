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
        public int ExitCode { get; set; }   // winget / installer exit code behind Status (0 when not applicable)
    }

    public class DownloadManager
    {
        public bool WingetAvailable { get; private set; }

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

        // True once winget discovery has run (sync in the constructor, or DetectWingetAsync).
        public bool WingetDetected { get; private set; }

        public DownloadManager() : this(detectWinget: true) { }

        // The GUI passes false and calls DetectWingetAsync() so the window appears straight
        // away — Resolve() runs `winget --version` for up to three candidates (20 s timeout
        // each), which used to block the UI thread before the form was even shown.
        public DownloadManager(bool detectWinget)
        {
            if (!detectWinget) return;
            WingetAvailable = WingetRunner.Resolve();
            WingetDetected  = true;
        }

        public async Task<bool> DetectWingetAsync()
        {
            if (WingetDetected) return WingetAvailable;
            bool ok = await Task.Run(() => WingetRunner.Resolve());
            WingetAvailable = ok;
            WingetDetected  = true;
            return ok;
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

                var catalogIds = AppCatalog.All.Where(a => !string.IsNullOrEmpty(a.WingetId))
                                               .Select(a => a.WingetId).ToList();

                var tokens = r.Output.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var exact  = new HashSet<string>(tokens, StringComparer.OrdinalIgnoreCase);

                foreach (var id in catalogIds)
                    if (exact.Contains(id)) updatable.Add(id);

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
            if (!WingetAvailable || string.IsNullOrEmpty(app.WingetId)) return versions;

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
            var result = new InstallResult { App = app, Status = InstallStatus.Installing };
            onProgress?.Invoke($"Upgrading {app.Name}...");

            // --include-unknown must match the scan: without it winget refuses to upgrade an app
            // whose installed version it can't read, and exits with "update not applicable".
            var r = await WingetRunner.RunAsync(
                $"upgrade --id {app.WingetId} --exact --include-unknown --silent --accept-source-agreements --accept-package-agreements{ScopeArg}",
                Timeout.InfiniteTimeSpan, onProgress, ct);

            Finish(result, r, $"{app.Name} upgraded successfully.");
            if (r.ExitCode == ExitCodes.WingetUpdateNotApplicable)
            {
                // Fine for an install (already current), but here nothing was upgraded.
                result.Status  = InstallStatus.Skipped;
                result.Message = "winget found no applicable update.";
            }
            return result;
        }

        public async Task<InstallResult> UninstallAsync(AppEntry app, Action<string> onProgress, CancellationToken ct = default)
        {
            var result = new InstallResult { App = app, Status = InstallStatus.Installing };
            if (!WingetAvailable || string.IsNullOrEmpty(app.WingetId))
            {
                result.Status  = InstallStatus.Failed;
                result.Message = "Uninstall needs winget and a winget id.";
                return result;
            }
            onProgress?.Invoke($"Uninstalling {app.Name}...");

            // --accept-package-agreements is install-only; winget rejects it on uninstall.
            var r = await WingetRunner.RunAsync(
                $"uninstall --id {app.WingetId} --exact --silent --accept-source-agreements{ScopeArg}",
                Timeout.InfiniteTimeSpan, onProgress, ct);

            if (!r.Cancelled && r.ExitCode == ExitCodes.WingetNoPackageFound)
            {
                // Removed outside the app since the last scan — the end state is what was asked for.
                result.Status  = InstallStatus.Success;
                result.Message = $"{app.Name} was already uninstalled.";
                return result;
            }
            return Finish(result, r, $"{app.Name} uninstalled.");
        }

        private async Task<InstallResult> InstallViaWinget(AppEntry app, InstallResult result, Action<string> onProgress, CancellationToken ct)
        {
            result.Status = InstallStatus.Installing;
            onProgress?.Invoke($"Installing {app.Name} via winget...");

            var args = new StringBuilder($"install --id {app.WingetId} --exact");
            if (!string.IsNullOrEmpty(app.PinnedVersion)) args.Append($" --version \"{app.PinnedVersion}\"");
            args.Append(" --silent --accept-source-agreements --accept-package-agreements");
            if (app.ForceReinstall) args.Append(" --force");
            args.Append(ScopeArg);

            var r = await WingetRunner.RunAsync(args.ToString(), Timeout.InfiniteTimeSpan, onProgress, ct);

            // Something outside this app (Windows Update, another installer) holds the Windows
            // Installer lock. That usually clears within a minute — wait once and retry.
            if (!r.Cancelled && ExitCodes.IsBusy(r.ExitCode))
            {
                onProgress?.Invoke($"Another installer is running — retrying {app.Name} in {BusyRetryDelay.TotalSeconds:0}s...");
                try { await Task.Delay(BusyRetryDelay, ct); }
                catch (OperationCanceledException) { return Finish(result, new WingetResult { ExitCode = -1, Cancelled = true }, null); }
                r = await WingetRunner.RunAsync(args.ToString(), Timeout.InfiniteTimeSpan, onProgress, ct);
            }
            return Finish(result, r, "Installed successfully via winget.");
        }

        private static InstallResult Finish(InstallResult result, WingetResult r, string successMsg)
        {
            if (r.Cancelled)          { result.Status = InstallStatus.Skipped; result.Message = "Cancelled."; }
            else if (r.Succeeded)     { result.Status = InstallStatus.Success; result.Message = successMsg; }
            else                      { result.Status = InstallStatus.Failed;  result.Message = $"winget: {ExitCodes.Describe(r.ExitCode)}"; }
            result.RebootRequired = ExitCodes.NeedsReboot(r.ExitCode);
            result.ExitCode       = r.ExitCode;
            return result;
        }

        // ── Dispatch ────────────────────────────────────────────────────────

        public async Task<InstallResult> InstallAsync(
            AppEntry app, string downloadFolder, bool preferWinget, Action<string> onProgress, CancellationToken ct = default)
        {
            var result = new InstallResult { App = app, Status = InstallStatus.Pending };

            if (ct.IsCancellationRequested) { result.Status = InstallStatus.Skipped; result.Message = "Cancelled."; return result; }

            if (!string.IsNullOrEmpty(app.IsBundledWith))
            {
                result.Status  = InstallStatus.Skipped;
                result.Message = $"{app.Name} is included with {app.IsBundledWith} — install that instead.";
                return result;
            }

            bool useWinget = preferWinget && WingetAvailable && !string.IsNullOrEmpty(app.WingetId);
            bool hasDirect = !string.IsNullOrEmpty(app.DirectUrl) && !string.IsNullOrEmpty(app.FileName);

            if (!useWinget && !hasDirect)
            {
                result.Status  = InstallStatus.Failed;
                result.Message = "No installation method available.";
                return result;
            }

            if (!useWinget)
                return await InstallViaDirectUrl(app, downloadFolder, result, onProgress, ct);

            result = await InstallViaWinget(app, result, onProgress, ct);

            // Package pulled from winget-pkgs, dead installer link or stale hash: the vendor's
            // own "latest" link usually still works, so use it instead of failing the app.
            // Not for a pinned version: the direct link would silently install latest instead.
            if (result.Status == InstallStatus.Failed && hasDirect && string.IsNullOrEmpty(app.PinnedVersion)
                && ExitCodes.IsWingetSourceProblem(result.ExitCode))
            {
                SessionLog.Write($"[FALLBACK] {app.Name}: {result.Message} — trying direct download");
                onProgress?.Invoke($"winget couldn't install {app.Name} ({ExitCodes.Describe(result.ExitCode)}) — trying direct download...");
                result = await InstallViaDirectUrl(app, downloadFolder, new InstallResult { App = app }, onProgress, ct);
            }
            return result;
        }

        // ── Direct URL: download (resumable, verified) + run installer ──────

        private async Task<InstallResult> InstallViaDirectUrl(
            AppEntry app, string downloadFolder, InstallResult result, Action<string> onProgress, CancellationToken ct)
        {
            string destPath = Path.Combine(downloadFolder, app.FileName);
            string partPath = destPath + ".part";
            bool   installed = false;

            try
            {
                result.Status = InstallStatus.Downloading;
                await DownloadWithResumeAsync(app, destPath, partPath, onProgress, ct);

                if (!string.IsNullOrEmpty(app.Sha256))
                {
                    onProgress?.Invoke($"Verifying {app.Name}...");
                    string actual = await ComputeSha256Async(destPath, ct);
                    if (!string.Equals(actual, app.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(destPath); } catch (Exception ex) { SessionLog.Write("DIRECT-CLEANUP", ex); }
                        throw new InvalidDataException($"SHA-256 mismatch — expected {app.Sha256[..Math.Min(12, app.Sha256.Length)]}…, got {actual[..12]}…. File deleted.");
                    }
                }

                onProgress?.Invoke($"Download complete. Launching installer for {app.Name}...");
                result.Status = InstallStatus.Installing;

                int exitCode = await RunInstallerAsync(app, destPath, onProgress, ct);

                // Exit code first: an elevated installer can outlive Cancel and still finish.
                if (ExitCodes.IsInstallerSuccess(exitCode))
                {
                    installed = true;
                    result.Status  = InstallStatus.Success;
                    result.RebootRequired = ExitCodes.NeedsReboot(exitCode);
                    result.Message = result.RebootRequired ? "Installed — restart required." : "Installer ran successfully.";
                }
                else if (ct.IsCancellationRequested)
                {
                    result.Status  = InstallStatus.Skipped;
                    result.Message = "Cancelled.";
                }
                else
                {
                    result.Status  = InstallStatus.Failed;
                    result.Message = $"Installer: {ExitCodes.Describe(exitCode)}. File kept at {destPath}";
                }
            }
            catch (OperationCanceledException)
            {
                result.Status  = InstallStatus.Skipped;
                result.Message = "Cancelled (partial download kept for resume).";
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ExitCodes.UacDeclined)
            {
                result.Status  = InstallStatus.Failed;
                result.Message = "UAC prompt was declined — installer not run.";
            }
            catch (Exception ex)
            {
                SessionLog.Write($"DIRECT:{app.Name}", ex);
                result.Status  = InstallStatus.Failed;
                result.Message = ex.Message;
            }
            finally
            {
                // Only remove the installer after a successful run. Failed installs keep the
                // file so it can be inspected or run by hand; cancelled downloads keep .part.
                if (installed)
                    try { if (File.Exists(destPath)) File.Delete(destPath); }
                    catch (Exception ex) { SessionLog.Write("DIRECT-CLEANUP", ex); }
            }

            return result;
        }

        private static async Task DownloadWithResumeAsync(AppEntry app, string destPath, string partPath,
            Action<string> onProgress, CancellationToken ct)
        {
            // <file>.part.meta holds the validator (ETag / Last-Modified) of the response the
            // .part came from. It is sent back as If-Range, so if a "latest" link now points
            // at a newer build the server answers 200 and we start over instead of splicing
            // two different files together. No validator → no resume.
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
                try { File.Delete(partPath); File.Delete(metaPath); } catch (Exception ex) { SessionLog.Write("DL-PART", ex); }
                if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                {
                    await DownloadWithResumeAsync(app, destPath, partPath, onProgress, ct);   // .part is gone, so no Range header → no loop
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
            try { File.Delete(metaPath); } catch (Exception ex) { SessionLog.Write("DL-PART", ex); }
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
            using var sha  = SHA256.Create();
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
            var hash = await sha.ComputeHashAsync(file, ct);
            return Convert.ToHexString(hash);
        }

        private static async Task<int> RunInstallerAsync(AppEntry app, string destPath, Action<string> onProgress, CancellationToken ct)
        {
            const string defaultExeSilentArgs = "/S /silent /quiet /passive /norestart";
            string ext  = Path.GetExtension(destPath).ToLowerInvariant();
            string args = !string.IsNullOrEmpty(app.SilentArgs) ? app.SilentArgs : defaultExeSilentArgs;

            // MSI: SilentArgs (when set) replace the default UI flags — the doc comment on
            // AppEntry.SilentArgs promised this but the value was silently ignored before.
            string msiArgs = !string.IsNullOrEmpty(app.SilentArgs) ? app.SilentArgs : "/passive /norestart";
            var psi = ext == ".msi"
                ? new ProcessStartInfo("msiexec", $"/i \"{destPath}\" {msiArgs}") { UseShellExecute = true, Verb = "runas" }
                : new ProcessStartInfo(destPath, args) { UseShellExecute = true, Verb = "runas" };

            await _installerGate.WaitAsync(ct);
            try
            {
                SessionLog.Write($"[INSTALLER] > \"{psi.FileName}\" {psi.Arguments}");
                using var proc = Process.Start(psi)
                    ?? throw new InvalidOperationException("Process.Start returned null — the installer could not be launched.");
                using var reg = ct.Register(() =>
                {
                    try { if (!proc.HasExited) proc.Kill(true); }
                    catch (Exception ex)
                    {
                        // The installer is elevated and this app isn't, so Windows can refuse the kill.
                        SessionLog.Write("INSTALLER-KILL", ex);
                        onProgress?.Invoke($"Can't stop the {app.Name} installer (it runs as admin) — close it yourself or let it finish.");
                    }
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
            var results     = new List<InstallResult>();
            var resultsLock = new object();
            int total       = apps.Count;
            int done        = 0;

            // Downloads run in parallel; winget calls and installer launches are
            // serialised inside WingetRunner / RunInstallerAsync respectively.
            var semaphore = new SemaphoreSlim(MaxParallelDownloads, MaxParallelDownloads);

            var tasks = apps.Select(async app =>
            {
                await semaphore.WaitAsync();
                try
                {
                    InstallResult result;
                    try
                    {
                        if (ct.IsCancellationRequested)
                            result = new InstallResult { App = app, Status = InstallStatus.Skipped, Message = "Cancelled." };
                        else
                        {
                            onAppProgress?.Invoke(app, InstallStatus.Installing, $"Starting {app.Name}...");
                            result = await InstallAsync(app, downloadFolder, preferWinget,
                                msg => onAppProgress?.Invoke(app,
                                    msg.StartsWith("Downloading", StringComparison.Ordinal) || msg.StartsWith("Resuming", StringComparison.Ordinal)
                                        ? InstallStatus.Downloading : InstallStatus.Installing, msg), ct);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        result = new InstallResult { App = app, Status = InstallStatus.Skipped, Message = "Cancelled." };
                    }
                    catch (Exception ex)
                    {
                        // One app blowing up must not lose every other result or leave the UI stuck "installing".
                        SessionLog.Write($"INSTALL:{app.Name}", ex);
                        result = new InstallResult { App = app, Status = InstallStatus.Failed, Message = ex.Message };
                    }

                    lock (resultsLock) { results.Add(result); done++; }
                    onOverallProgress?.Invoke(done, total);
                    onAppProgress?.Invoke(app, result.Status, result.Message);
                }
                finally { semaphore.Release(); }
            });

            await Task.WhenAll(tasks);
            return results;
        }
    }
}

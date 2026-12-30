using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using CornSystems;

namespace CornDownloader
{
    // The main window. The other MainForm.*.cs files each hold one part of it.
    internal partial class mainForm : Form
    {
        // ── State ─────────────────────────────────────────────────────────────
        private readonly downloadManager _dm;
        private readonly cliOptions _cli;
        private readonly Dictionary<appEntry, appTile> _tiles          = new();
        private readonly HashSet<appEntry>             _installed      = new();
        private readonly HashSet<appEntry>             _updatable      = new();
        private readonly Dictionary<string, int>       _categoryTotals;
        private readonly string[] _categories;
        private appSettings _settings;

        private string _activeCategory = "All";
        private bool   _isInstalling   = false;
        private bool   _initialized    = false;
        private bool   _closing        = false;
        private bool   _bulkSelecting  = false;   // see bulkSelect
        private CancellationTokenSource _cts;
        private readonly CancellationTokenSource _lifetimeCts = new();   // cancels background scans on close
        // Startup upgrade scan; installs/upgrades wait on it so the status label makes sense
        // (wingetRunner already serialises the actual winget calls).
        private Task _upgradeScanTask;

        private string _statusFilter = "All";     // All | Installed | Updates | NotInstalled | Selected
        private bool   _installedScanDone;
        private bool   _upgradeScanDone;
        private Task   _wingetDetectTask;
        // Every DPI-dependent size/position/font in the chrome registers here so a monitor
        // change can re-run it (see DpiLayout).
        private readonly DpiLayout _dpi = new();
        // For the preset buttons; the tiles have their own (MainForm.Tooltip.cs)
        private readonly ToolTip _presetTip = new ToolTip
        {
            AutoPopDelay = 8000, InitialDelay = 600, ReshowDelay = 300, ShowAlways = true
        };

        public mainForm(cliOptions cli = null)
        {
            _cli      = cli;
            _settings = settingsManager.load();
            // winget discovery runs in runStartupAsync so the window shows immediately.
            _dm       = new downloadManager { wingetScope = cli?.scope ?? _settings.wingetScope ?? "auto" };
            _categoryTotals = appCatalog.all.GroupBy(a => a.category).ToDictionary(g => g.Key, g => g.Count());
            _categories     = _categoryTotals.Keys.OrderBy(c => c).Prepend("All").ToArray();
            _categoryTotals["All"] = appCatalog.all.Count;

            initializeComponent();
            validateCatalog();
            applySettings();
            populateApps("All");
            preselectFromCli();
            updateSelectionCount();

            FormClosing += (s, e) =>
            {
                _closing = true;
                try { _cts?.Cancel(); _lifetimeCts.Cancel(); }
                catch (Exception ex) { sessionLog.write("CLOSE", ex); }   // a cancellation callback threw
                saveSettings();
                _presetTip.Dispose();
                discordPresence.apply(false);
            };

            // Ctrl+F jumps to search, Ctrl+A selects everything in view, Ctrl+Enter installs.
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.F) { closeSettings(); _searchBox.Focus(); _searchBox.SelectAll(); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.Enter && !_isInstalling) { _installBtn.PerformClick(); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.A && !(ActiveControl is TextBoxBase)) { setAllInView(true); e.SuppressKeyPress = true; }
            };

            // Also save on meaningful state changes so a crash doesn't lose settings.
            ResizeEnd += (s, e) => saveSettings();
            _folderBox.Leave += (s, e) => saveSettings();
            _preferWingetChk.CheckedChanged += (s, e) => saveSettings();
        }

        // Nothing is scanned or contacted until the window is up and the privacy policy is accepted.
        // Closing the start-up window instead of accepting closes the app.
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_settings.needsWelcome && !welcomeDialog.show(this, _settings))
            {
                Close();
                return;
            }
            discordPresence.apply(_settings.discordRichPresence);
            _ = runStartupAsync();
        }

        // Called from the single-instance watcher thread (via BeginInvoke) when a second
        // copy of the app is launched.
        public void bringToFrontFromOtherInstance()
        {
            if (_closing || IsDisposed) return;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            TopMost = true; TopMost = false;   // pull above other windows without staying pinned
        }

        // Marshal to the UI thread, and silently drop the call if the form is going away.
        // Background scans that finish after Close() used to hit disposed controls and
        // pop the crash dialog during shutdown.
        private void ui(Action action)
        {
            if (_closing || IsDisposed) return;
            try
            {
                // Before the handle exists there is no other thread to marshal from — run inline.
                if (IsHandleCreated && InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
            catch (Exception ex) { sessionLog.write("UI", ex); }
        }

        // ── Startup ───────────────────────────────────────────────────────────

        // Cheap integrity check on the hand-maintained catalog; logs instead of crashing.
        private void validateCatalog()
        {
            var issues  = new List<string>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var app in appCatalog.all)
            {
                string label = string.IsNullOrEmpty(app.name) ? $"(unnamed, Id='{app.id}')" : app.name;

                if (string.IsNullOrEmpty(app.name))        issues.Add($"{label}: missing Name.");
                if (string.IsNullOrEmpty(app.description)) issues.Add($"{label}: missing Description.");
                if (string.IsNullOrEmpty(app.category))    issues.Add($"{label}: missing Category.");

                if (string.IsNullOrEmpty(app.id))
                    issues.Add($"{label}: missing Id (export/import packs won't survive a rename).");
                else if (!seenIds.Add(app.id))
                    issues.Add($"{label}: duplicate Id '{app.id}'.");

                if (!string.IsNullOrEmpty(app.fileName) && !seenFiles.Add(app.fileName))
                    issues.Add($"{label}: duplicate FileName '{app.fileName}' — two parallel downloads would clobber each other.");

                if (!app.hasInstallMethod)
                    issues.Add($"{label}: no install method — needs WingetId, DirectUrl+FileName, or IsBundledWith.");
            }

            if (issues.Count > 0)
            {
                log($"[CATALOG] {issues.Count} issue(s) found at startup:");
                foreach (var issue in issues) log($"  - {issue}");
            }

            Debug.Assert(issues.Count == 0, $"AppCatalog has {issues.Count} integrity issue(s) — see the log panel for details.");
        }

        private void preselectFromCli()
        {
            if (_cli == null || !_cli.hasSelection) return;
            try
            {
                var entries = cliRunner.resolveSelection(_cli, out var missing);
                foreach (var e in entries)
                {
                    _tiles[e].isChecked = true;
                    _tiles[e].setPinnedVersion(e.pinnedVersion);
                }
                log($"[CLI] preselected {entries.Count} app(s){(missing.Count > 0 ? $", {missing.Count} not in catalog" : "")}");
            }
            catch (Exception ex)
            {
                log($"[CLI] could not load selection: {ex.Message}");
                sessionLog.write("CLI", ex);
            }
        }

        private async Task runStartupAsync()
        {
            var ct = _lifetimeCts.Token;
            try
            {
                if (_settings.checkForUpdates) _ = checkForUpdatesAsync(ct);
                _wingetDetectTask = detectWingetAsync();   // assigned before the first await: Install waits on it
                await _wingetDetectTask;
                await refreshWingetSourcesAsync(ct);
                await scanInstalledAsync(ct);
                _upgradeScanTask = scanUpgradesAsync(ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { sessionLog.write("STARTUP", ex); }
            _initialized = true;
            ui(updateSelectionCount);   // now safe to push the real badge
        }

        private async Task detectWingetAsync()
        {
            try { await _dm.detectWingetAsync(); }
            catch (Exception ex) { sessionLog.write("WINGET-DETECT", ex); }
            ui(onWingetDetected);
        }

        private void onWingetDetected()
        {
            updateWingetBadge();
            _preferWingetChk.Enabled = _preferWingetChk.Visible = _dm.wingetAvailable;
            _preferWingetChk.Checked = _settings.preferWinget && _dm.wingetAvailable && !(_cli?.noWinget ?? false);
            if (!_dm.wingetAvailable)
            {
                setScanStatus("", theme.textSec);
                _installedScanDone = _upgradeScanDone = true;   // nothing to wait for
                refreshFilterChips();
            }
            log(_dm.wingetAvailable ? "[WINGET] detected" : "[WINGET] not found — direct URLs only");
        }

        // ── Settings ──────────────────────────────────────────────────────────

        private void applySettings()
        {
            if (_settings.windowWidth > 0 && _settings.windowHeight > 0)
            {
                // Saved sizes are logical (96-DPI) pixels so they mean the same thing on a
                // 100% and a 150% monitor. Pre-1.4 settings stored raw pixels.
                var saved = _settings.sizeIsLogical
                    ? new Size(Dpi.S(_settings.windowWidth), Dpi.S(_settings.windowHeight))
                    : new Size(_settings.windowWidth, _settings.windowHeight);
                var work = Screen.FromPoint(Cursor.Position).WorkingArea;
                this.Size = new Size(Math.Clamp(saved.Width,  MinimumSize.Width,  Math.Max(MinimumSize.Width,  work.Width)),
                                     Math.Clamp(saved.Height, MinimumSize.Height, Math.Max(MinimumSize.Height, work.Height)));
            }
            if (_settings.windowState == "Maximized")
                this.WindowState = FormWindowState.Maximized;

            string folder = _cli?.folder ?? _settings.downloadFolder;
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                folder = appPaths.defaultDownloadFolder;
            _folderBox.Text = folder;

            // The prefer-winget checkbox is set in onWingetDetected once discovery finishes.
        }

        private void saveSettings()
        {
            // Command-line overrides (--folder, --no-winget) apply to this run only, and a
            // launch where winget wasn't found must not flip the saved preference off.
            if (_cli?.folder == null)
                _settings.downloadFolder = _folderBox.Text.Trim();
            if (_preferWingetChk.Enabled && !(_cli?.noWinget ?? false))
                _settings.preferWinget = _preferWingetChk.Checked;
            _settings.windowState    = this.WindowState == FormWindowState.Maximized ? "Maximized" : "Normal";
            if (this.WindowState == FormWindowState.Normal)
            {
                _settings.windowWidth   = (int)Math.Round(this.Width  / Dpi.Scale);
                _settings.windowHeight  = (int)Math.Round(this.Height / Dpi.Scale);
                _settings.sizeIsLogical = true;
            }
            settingsManager.save(_settings);
        }

        // ── Winget scans ──────────────────────────────────────────────────────

        private void updateInstalledSummary() =>
            setScanStatus($"✔ {_installed.Count}/{appCatalog.all.Count} apps installed", theme.success);

        private void setScanStatus(string text, Color color) =>
            ui(() => { _scanStatusLabel.Text = text; _scanStatusLabel.ForeColor = color; });

        private static void refill(HashSet<appEntry> set, HashSet<string> wingetIds)
        {
            set.Clear();
            set.UnionWith(appCatalog.all.Where(a => a.hasWinget && wingetIds.Contains(a.wingetId)));
        }

        private async Task refreshWingetSourcesAsync(CancellationToken ct)
        {
            if (!_dm.wingetAvailable) return;
            setScanStatus("🔄 Refreshing winget sources...", theme.textDim);
            await _dm.refreshSourcesAsync(ct);
            setScanStatus("🔍 Scanning installed apps (first run can take a minute)...", theme.textDim);
        }

        private async Task scanInstalledAsync(CancellationToken ct)
        {
            if (!_dm.wingetAvailable) return;
            var installedIds = await _dm.getAllInstalledIdsAsync(ct);
            ui(() =>
            {
                refill(_installed, installedIds);
                foreach (var (app, tile) in _tiles) tile.setInstalled(_installed.Contains(app));

                _installedScanDone = true;
                if (installedIds.Count == 0)
                    setScanStatus("⚠ installed scan returned nothing (winget slow?) — see log", theme.warning);
                else
                    updateInstalledSummary();
                updateSelectionCount();
                if (_statusFilter is "Installed" or "NotInstalled") populateApps(_activeCategory);
            });
        }

        private async Task scanUpgradesAsync(CancellationToken ct)
        {
            if (!_dm.wingetAvailable) return;
            var updatableIds = await _dm.getAvailableUpdatesAsync(ct);
            ui(() =>
            {
                refill(_updatable, updatableIds);
                foreach (var (app, tile) in _tiles) tile.setHasUpdate(_updatable.Contains(app));
                _upgradeScanDone = true;
                refreshUpgradeButton();
                if (_statusFilter == "Updates") populateApps(_activeCategory);
            });
        }

        // ── Batches (install, retry, update) ──────────────────────────────────

        // Claims the one batch slot before the first await, so a second click can't start
        // another, then waits for winget detection and the startup scan. False = window closed.
        private async Task<bool> beginBatchAsync()
        {
            _isInstalling = true;
            _installBtn.Enabled = _upgradeBtn.Enabled = false;
            if (_wingetDetectTask is { IsCompleted: false })
            {
                _statusLabel.Text = "⏳ Waiting for winget detection...";
                await _wingetDetectTask;   // logs its own failures
            }
            if (_upgradeScanTask is { IsCompleted: false })
            {
                setScanStatus("⏳ Waiting for background scan to finish...", theme.textDim);
                try { await _upgradeScanTask; }
                catch (Exception ex) { sessionLog.write("SCAN-WAIT", ex); }
                updateInstalledSummary();
            }
            return !_closing && !IsDisposed;
        }

        // Runs one batch with the buttons locked and reports it. Returns null when there is
        // nothing to show afterwards: cancelled, crashed, or the window was closed.
        private async Task<List<installResult>> runBatchAsync(string verb, string doneText, int count,
            Func<CancellationToken, Task<List<installResult>>> work)
        {
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            setInstallingUi(true, $"⏳ {verb}...", count);
            log($"[START] {verb} {count} app(s) — {DateTime.Now:HH:mm:ss}");
            try
            {
                var results = await work(token);
                if (_closing || IsDisposed) return null;
                reportBatch(results, count, doneText);
                return token.IsCancellationRequested ? null : results;
            }
            catch (Exception ex)
            {
                sessionLog.write("BATCH", ex);
                log($"[BATCH] aborted: {ex.Message}");
                return null;
            }
            finally { setInstallingUi(false, installText, 0); }   // never leave the UI locked
        }

        private async void onUpgradeClicked(object sender, EventArgs e)
        {
            if (_isInstalling || _updatable.Count == 0) return;
            var toUpgrade = _updatable.ToList();
            if (!await beginBatchAsync()) return;

            var results = await runBatchAsync("Updating", "Updates done", toUpgrade.Count, async token =>
            {
                var done = new List<installResult>();
                foreach (var app in toUpgrade)
                {
                    if (token.IsCancellationRequested) break;
                    var result = await _dm.upgradeAsync(app, msg => onAppProgress(app, installStatus.installing, msg), token);
                    done.Add(result);
                    onOverallProgress(done.Count, toUpgrade.Count);
                    onAppProgress(app, result.status, result.message);
                }
                return done;
            });
            if (results == null) return;

            using var summary = new summaryForm(results, allowRetry: false);
            summary.ShowDialog(this);
        }

        // ── Export / Import ───────────────────────────────────────────────────

        private List<appEntry> selectedApps() =>
            _tiles.Where(kv => kv.Value.isChecked).Select(kv => kv.Key).ToList();

        private static selectionPack buildPack(List<appEntry> apps) => new selectionPack
        {
            createdAt = DateTime.Now.ToString("o"),
            apps      = apps.Select(a => new packedApp { id = a.id, name = a.name, pinnedVersion = a.pinnedVersion }).ToList()
        };

        private void showError(string what, string tag, Exception ex)
        {
            sessionLog.write(tag, ex);
            MessageBox.Show(this, $"{what}:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void exportSelections()
        {
            var selected = selectedApps();
            if (selected.Count == 0)
            {
                MessageBox.Show("No apps selected to export.", "Nothing to export",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dlg = new SaveFileDialog
            {
                Title      = "Export app selection",
                Filter     = "Corn Downloader pack (*.corn)|*.corn|JSON (*.json)|*.json",
                DefaultExt = "corn",
                FileName   = $"corn-pack-{DateTime.Now:yyyy-MM-dd}"
            };
            if (dlg.ShowDialog() != DialogResult.OK) return;

            try
            {
                settingsManager.writePack(dlg.FileName, buildPack(selected));
                _statusLabel.Text = $"✔ Exported {selected.Count} apps.";
                log($"[EXPORT] {selected.Count} apps → {dlg.FileName}");
            }
            catch (Exception ex) { showError("Export failed", "EXPORT", ex); }
        }

        private void importSelections()
        {
            using var dlg = new OpenFileDialog
            {
                Title  = "Import app selection",
                Filter = "Corn Downloader pack (*.corn)|*.corn|JSON (*.json)|*.json|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog() != DialogResult.OK) return;

            try
            {
                var pack = settingsManager.readPack(dlg.FileName);

                if (pack?.apps == null || pack.apps.Count == 0)
                {
                    MessageBox.Show("The file contains no app selections.", "Empty pack", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                applyPack(pack, Path.GetFileName(dlg.FileName), showMissing: true);
            }
            catch (Exception ex) { showError("Import failed", "IMPORT", ex); }
        }

        // Shared by Import and the preset strip: replace the selection with the pack's apps.
        private void applyPack(selectionPack pack, string label, bool showMissing)
        {
            int matched = 0, alreadyInstalled = 0;
            var missingNames = new List<string>();
            bulkSelect(() =>
            {
                foreach (var tile in _tiles.Values) tile.isChecked = false;
                foreach (var packed in pack.apps)
                {
                    var entry = appCatalog.find(packed.id, packed.name);
                    if (entry == null) { missingNames.Add(packed.name ?? packed.id); continue; }
                    if (isInstalled(entry)) { alreadyInstalled++; continue; }

                    var tile = _tiles[entry];
                    tile.isChecked = true;
                    // pinnedVersion is session-scoped: it lives on the catalog entry until restart.
                    // A pack without a pin means "latest", so clear any pin left from earlier.
                    entry.pinnedVersion = string.IsNullOrEmpty(packed.pinnedVersion) ? null : packed.pinnedVersion;
                    tile.setPinnedVersion(entry.pinnedVersion);
                    if (tile.isChecked) matched++;
                }
            });

            _statusLabel.Text = $"✔ {label}: {matched} app{(matched == 1 ? "" : "s")} selected" +
                                (alreadyInstalled > 0 ? $" ({alreadyInstalled} already installed)." : ".");
            log($"[PACK] {label}: {matched}/{pack.apps.Count} selected, {alreadyInstalled} installed, {missingNames.Count} missing");
            if (missingNames.Count > 0) log($"[PACK] not in catalog: {string.Join(", ", missingNames)}");

            // Show exactly what was picked.
            if (matched > 0) { selectCategory("All"); setStatusFilter("Selected"); }

            if (showMissing && missingNames.Count > 0)
                MessageBox.Show(this,
                    $"{missingNames.Count} app{(missingNames.Count == 1 ? "" : "s")} in the pack weren't found in the catalog (may have been removed or renamed).",
                    "Partial import", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ── Uninstall ─────────────────────────────────────────────────────────

        private async void onUninstallRequested(appEntry app, appTile tile)
        {
            if (_isInstalling) { _statusLabel.Text = "⏳ Wait for the current batch to finish before uninstalling."; return; }
            if (!_dm.wingetAvailable || !app.hasWinget) return;

            var answer = MessageBox.Show(this,
                $"Uninstall {app.name}?\n\nwinget runs the app's own uninstaller silently. Settings or data the app keeps may be removed too.",
                "Uninstall", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;

            _isInstalling = true;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            setInstallingUi(true, "⏳ Uninstalling...", 1);
            tile.showNote("⏳ Uninstalling...", theme.warning);
            log($"[UNINSTALL] {app.name} ({app.wingetId}) — {DateTime.Now:HH:mm:ss}");

            installResult result;
            try
            {
                result = await _dm.uninstallAsync(app,
                    msg => ui(() =>
                    {
                        _statusLabel.Text = $"{app.name}: {msg}";
                        log($"[{app.name}] {msg}");
                        tile.appendLog(msg);
                    }),
                    token);
            }
            catch (Exception ex)
            {
                sessionLog.write("UNINSTALL", ex);
                result = installResult.of(app, installStatus.failed, ex.Message);
            }
            finally
            {
                setInstallingUi(false, installText, 0);
            }
            if (_closing || IsDisposed) return;

            setProgress(1, 1);
            switch (result.status)
            {
                case installStatus.success:
                    _installed.Remove(app);
                    _updatable.Remove(app);
                    tile.setInstalled(false);
                    tile.showNote(result.rebootRequired ? "⟳ Uninstalled (restart)" : "○ Uninstalled", theme.textSec);
                    if (_installedScanDone) updateInstalledSummary();
                    refreshUpgradeButton();
                    _statusLabel.Text = $"✔ {result.message}" + (result.rebootRequired ? " Restart Windows to finish." : "");
                    if (_statusFilter is "Installed" or "Updates") populateApps(_activeCategory);
                    break;
                case installStatus.skipped:
                    tile.setInstalled(true);
                    _statusLabel.Text = $"⊘ Uninstall of {app.name} cancelled.";
                    break;
                default:
                    tile.setInstalled(true);
                    tile.showNote("✘ Uninstall failed", theme.danger);
                    _statusLabel.Text = $"✘ Couldn't uninstall {app.name}: {result.message}";
                    break;
            }
            log($"[UNINSTALL] {app.name}: {result.statusText} — {result.message}");
            updateSelectionCount();
        }

        // ── UI construction ───────────────────────────────────────────────────

        private void initializeComponent()
        {
            Dpi.Update(this);
            AutoScaleMode = AutoScaleMode.None;

            try { this.Icon = appIconBuilder.get(); } catch (Exception ex) { sessionLog.write("ICON", ex); }

            int appCount = appCatalog.all.Count;
            int catCount = appCatalog.all.Select(a => a.category).Distinct().Count();
            this.Text = $"{appInfo.name} {appInfo.version} — {appCount} apps • {catCount} categories";
            this.Size            = new Size(Dpi.S(1200), Dpi.S(760));
            _dpi.Add(() =>
            {
                this.MinimumSize = new Size(Dpi.S(1040), Dpi.S(620));   // narrower, the bottom bar's buttons cover the folder box
                this.Font        = theme.ui(10f);
            });
            this.BackColor       = theme.bg;
            this.ForeColor       = theme.textPri;
            this.StartPosition   = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.Sizable;

            buildTopBar();
            buildSidebar();
            buildMainArea();
            buildBottomBar();
            buildLogPanel();
            buildTooltip();

            this.Controls.AddRange(new Control[] { _tooltip, _topBar, _sidebarHost, _mainArea, _logPanel, _bottomBar });
            DarkTitleBar.Apply(this, theme.dusk, theme.textPri, theme.duskLine);
            this.Resize += (s, e) => layoutPanels();
            layoutPanels();

            DpiLayout.Attach(this, rescaleForDpi);
        }

        // Runs after the window moves to a monitor with a different scale factor (or opens
        // on one). Re-applies every registered chrome metric, re-scales the cached tiles,
        // and rebuilds the section headers at the new size.
        private void rescaleForDpi()
        {
            // Absolute child positions in an AutoScroll panel are relative to the current
            // scroll offset — scroll home first so re-applied Locations land where intended.
            _sidebar.AutoScrollPosition = Point.Empty;
            hideTooltipNow();
            _dpi.Reapply();
            _appGrid.SuspendLayout();   // or every resized tile lays out the whole grid again
            foreach (var tile in _tiles.Values) tile.applyDpi();
            _appGrid.ResumeLayout(false);
            rebuildPresetRow();
            refreshFilterChips();
            buildSettingsTab();
            if (_settingsOpen) _settingsTab.activate();
            populateApps(_activeCategory);
            layoutPanels();
            positionTopRight();
            layoutBottomBar();
            _sidebarHost.LayoutContent();
            _gridHost.LayoutContent();
            taskbarBadge.setCount(IsHandleCreated ? Handle : IntPtr.Zero, _initialized ? _tiles.Values.Count(t => t.isChecked) : 0);
            try { this.Icon = appIconBuilder.get(); } catch (Exception ex) { sessionLog.write("ICON", ex); }
        }

        private void layoutPanels()
        {
            int w        = ClientSize.Width;
            int h        = ClientSize.Height;
            int topH     = Dpi.S(60);
            int botH     = Dpi.S(136);
            int sideW    = Dpi.S(226);
            int logH     = _logOpen ? _logPanel.Height : 0;
            int contentH = h - topH - botH;

            _topBar.SetBounds(0, 0, w, topH);
            _sidebarHost.SetBounds(0, topH, sideW, contentH);
            _mainArea.SetBounds(sideW, topH, w - sideW, contentH - logH);
            _logPanel.SetBounds(sideW, topH + contentH - logH, w - sideW, _logPanel.Height);
            _bottomBar.SetBounds(0, h - botH, w, botH);
        }

        // ── Install ───────────────────────────────────────────────────────────

        private async void onInstallClicked(object sender, EventArgs e)
        {
            if (_isInstalling) return;

            var selected = selectedApps();
            if (selected.Count == 0)
            {
                MessageBox.Show("Please select at least one app to install.", "Nothing selected",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string folder = _folderBox.Text.Trim();
            if (!Directory.Exists(folder))
            {
                try { Directory.CreateDirectory(folder); }
                catch (Exception ex)
                {
                    sessionLog.write("FOLDER", ex);
                    MessageBox.Show($"Cannot create folder:\n{folder}\n\n{ex.Message}", "Invalid path",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }

            if (!await beginBatchAsync()) return;
            bool preferWinget = _preferWingetChk.Checked;   // only valid once winget detection is done

            for (string verb = "Installing"; ; verb = "Retrying")
            {
                var results = await runBatchAsync(verb, "Done", selected.Count, token =>
                    _dm.installAllAsync(selected, folder, preferWinget, onAppProgress, onOverallProgress, token));
                if (results == null) return;

                using var summary = new summaryForm(results);
                if (summary.ShowDialog(this) != DialogResult.Retry) return;
                selected = summary.failedResults.Select(r => r.app).ToList();
            }
        }

        private void setInstallingUi(bool installing, string installBtnText, int max)
        {
            _isInstalling       = installing;
            _installBtn.Enabled = !installing;
            _installBtn.Text    = installBtnText;
            _cancelBtn.Visible  = installing;
            _clearBtn.Visible   = !installing;
            _cancelBtn.Enabled  = true;
            _upgradeBtn.Enabled = !installing && _updatable.Count > 0;
            if (installing) setProgress(0, max);
            else            { _cts?.Dispose(); _cts = null; }
            taskbarBadge.setProgress(IsHandleCreated ? Handle : IntPtr.Zero, installing ? 0 : -1, Math.Max(1, max));
        }

        private void reportBatch(List<installResult> results, int attempted, string doneText)
        {
            int ok      = results.Count(r => r.status == installStatus.success);
            int fail    = results.Count(r => r.status == installStatus.failed);
            int skipped = results.Count(r => r.status == installStatus.skipped);
            bool reboot = results.Any(r => r.rebootRequired);

            string doneMsg = $"{doneText} — {ok} succeeded, {fail} failed";
            if (skipped > 0) doneMsg += $", {skipped} skipped";
            if (reboot)      doneMsg += " — restart required";
            _statusLabel.Text = doneMsg + ".";
            log($"[DONE] {ok}/{attempted} succeeded{(reboot ? " (restart required)" : "")} — {DateTime.Now:HH:mm:ss}");
        }

        private void onAppProgress(appEntry app, installStatus status, string msg) => ui(() =>
        {
            var tile = _tiles[app];
            tile.setStatus(status);
            tile.appendLog(msg);
            if (status == installStatus.success)
            {
                // Reflect the result straight away instead of waiting for the next launch's scan.
                _installed.Add(app);
                tile.setInstalled(true);
                if (_installedScanDone) updateInstalledSummary();
                if (_updatable.Remove(app)) refreshUpgradeButton();   // now on the latest version
                else refreshFilterChips();
            }
            else if (status is installStatus.installing or installStatus.downloading && parsePercent(msg) is >= 0 and var pct)
                tile.setProgress(pct);
            _statusLabel.Text = $"{app.name}: {msg}";
            log($"[{app.name}] {msg}");
        });

        private void onOverallProgress(int done, int total) => ui(() =>
        {
            setProgress(done, total);
            taskbarBadge.setProgress(IsHandleCreated ? Handle : IntPtr.Zero, done, Math.Max(1, total));
        });

        private void updateSelectionCount()
        {
            if (_bulkSelecting) return;
            int count = _tiles.Values.Count(t => t.isChecked);
            _selectionCountLabel.Text = count == 0 ? "No apps selected" : $"{count} app{(count == 1 ? "" : "s")} selected";
            updateSidebarCounts();
            refreshFilterChips();

            // Badge only after startup so pre-checked defaults don't flash.
            if (_initialized && IsHandleCreated)
                taskbarBadge.setCount(this.Handle, count);
        }

        // "Downloading X: 42%" → 42; -1 when there's no percentage.
        private static int parsePercent(string msg) =>
            !string.IsNullOrEmpty(msg) && Regex.Match(msg, @"(\d+)\s*%") is { Success: true } m && int.TryParse(m.Groups[1].Value, out int pct)
                ? Math.Clamp(pct, 0, 100) : -1;
    }
}

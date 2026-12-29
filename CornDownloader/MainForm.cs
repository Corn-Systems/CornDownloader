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
    internal class mainForm : Form
    {
        // ── State ─────────────────────────────────────────────────────────────
        private readonly downloadManager _dm;
        private readonly cliOptions _cli;
        private readonly Dictionary<appEntry, appTile> _tiles          = new();
        private readonly Dictionary<string, Button>    _sidebarBtns    = new();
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

        // ── Controls ──────────────────────────────────────────────────────────
        private Panel           _sidebar;
        private Panel           _mainArea;
        private Panel           _topBar;
        private FlowLayoutPanel _appGrid;
        private Panel           _bottomBar;
        private Label           _statusLabel;
        private Label           _selectionCountLabel;
        private ProgressBar     _overallProgress;
        private Button          _installBtn;
        private Button          _upgradeBtn;
        private Button          _clearBtn;
        private Button          _cancelBtn;
        private Button          _logToggle;
        private Button          _logClose;
        private TextBox         _searchBox;
        private Label           _wingetBadge;
        private LinkLabel       _updateLink;
        private TextBox         _folderBox;
        private CheckBox        _preferWingetChk;
        private RichTextBox     _logBox;
        private Panel           _logPanel;
        private Label           _scanStatusLabel;
        private Label           _emptyLabel;
        private CornScrollHost  _sidebarHost;     // themed scrollbars (CornScrollBar)
        private CornScrollHost  _gridHost;
        private Panel           _filterBar;       // presets row + show-filter chips row
        private FlowLayoutPanel _presetRow;
        private FlowLayoutPanel _chipRow;
        private readonly Dictionary<string, Button> _chipBtns = new();
        private string _statusFilter = "All";     // All | Installed | Updates | NotInstalled | Selected
        private bool   _installedScanDone;
        private bool   _upgradeScanDone;
        private Task   _wingetDetectTask;
        // Every DPI-dependent size/position/font in the chrome registers here so a monitor
        // change can re-run it (see DpiLayout).
        private readonly DpiLayout _dpi = new();
        // One ToolTip shared by every tile — 100+ per-tile instances leaked native windows.
        private readonly ToolTip _sharedTileTip = new ToolTip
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
            _ = runStartupAsync();

            FormClosing += (s, e) =>
            {
                _closing = true;
                try { _cts?.Cancel(); _lifetimeCts.Cancel(); }
                catch (Exception ex) { sessionLog.write("CLOSE", ex); }   // a cancellation callback threw
                saveSettings();
                _sharedTileTip.Dispose();
            };

            // Ctrl+F jumps to search, Ctrl+A selects everything in view, Ctrl+Enter installs.
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.F) { _searchBox.Focus(); _searchBox.SelectAll(); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.Enter && !_isInstalling) { _installBtn.PerformClick(); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.A && !(ActiveControl is TextBoxBase)) { setAllInView(true); e.SuppressKeyPress = true; }
            };

            // Also save on meaningful state changes so a crash doesn't lose settings.
            ResizeEnd += (s, e) => saveSettings();
            _folderBox.Leave += (s, e) => saveSettings();
            _preferWingetChk.CheckedChanged += (s, e) => saveSettings();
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
            _preferWingetChk.Enabled = _dm.wingetAvailable;
            _preferWingetChk.Checked = _settings.preferWinget && _dm.wingetAvailable && !(_cli?.noWinget ?? false);
            if (!_dm.wingetAvailable)
            {
                setScanStatus("", theme.textSec);
                _installedScanDone = _upgradeScanDone = true;   // nothing to wait for
                refreshFilterChips();
            }
            layoutPanels();
            log(_dm.wingetAvailable ? "[WINGET] detected" : "[WINGET] not found — direct URLs only");
        }

        private async Task checkForUpdatesAsync(CancellationToken ct)
        {
            var info = await updateChecker.checkAsync(ct);
            if (info == null || !info.isNewer) return;
            ui(() =>
            {
                _updateLink.Text    = $"⬆ {info.latestTag} available";
                _updateLink.Tag     = info.releaseUrl;
                _updateLink.Visible = true;
                layoutPanels();
                log($"[UPDATE] {info.latestTag} is available — {info.releaseUrl}");
            });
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

        private void refreshUpgradeButton()
        {
            int count = _updatable.Count;
            _upgradeBtn.Visible = count > 0;
            _upgradeBtn.Enabled = count > 0 && !_isInstalling;
            _upgradeBtn.Text    = $"⬆  Update {count} App{(count == 1 ? "" : "s")}";
            layoutPanels();
            refreshFilterChips();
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
            finally { setInstallingUi(false, "⬇  INSTALL", 0); }   // never leave the UI locked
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
                setInstallingUi(false, "⬇  INSTALL", 0);
            }
            if (_closing || IsDisposed) return;

            _overallProgress.Value = _overallProgress.Maximum;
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
            this.Size            = new Size(Dpi.S(1180), Dpi.S(760));
            _dpi.Add(() =>
            {
                this.MinimumSize = new Size(Dpi.S(900), Dpi.S(600));
                this.Font        = theme.f(theme.monoFont, 8.5f);
            });
            this.BackColor       = theme.bg;
            this.ForeColor       = theme.textPri;
            this.StartPosition   = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.Sizable;

            buildTopBar();
            buildSidebar();
            buildMainArea();
            buildBottomBar();

            this.Controls.AddRange(new Control[] { _topBar, _sidebarHost, _mainArea, _bottomBar });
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
            _dpi.Reapply();
            foreach (var tile in _tiles.Values) tile.applyDpi();
            foreach (var row in new Control[] { _presetRow, _chipRow })
                foreach (Control c in row.Controls) applyChipMetrics(c);
            layoutFilterBar();
            populateApps(_activeCategory);
            layoutPanels();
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
            int botH     = Dpi.S(120);
            int sideW    = Dpi.S(210);
            int logH     = _logPanel.Visible ? _logPanel.Height : 0;
            int contentH = h - topH - botH - logH;

            _topBar.SetBounds(0, 0, w, topH);
            _sidebarHost.SetBounds(0, topH, sideW, contentH);
            _mainArea.SetBounds(sideW, topH, w - sideW, contentH);

            _logPanel.SetBounds(0, topH + contentH, w, _logPanel.Height);
            _logClose.Location = new Point(w - Dpi.S(80), Dpi.S(4));
            _bottomBar.SetBounds(0, h - botH, w, botH);

            _installBtn.Location = new Point(w - Dpi.S(16) - _installBtn.Width, Dpi.S(42));
            _clearBtn.Location   = new Point(_installBtn.Left - Dpi.S(8) - _clearBtn.Width, Dpi.S(42));
            _cancelBtn.Location  = new Point(_clearBtn.Left - Dpi.S(8) - _cancelBtn.Width, Dpi.S(42));
            _logToggle.Location  = new Point(w - Dpi.S(16) - _logToggle.Width, Dpi.S(11));
            // Status text gets whatever is left of the row and ellipsises past that.
            _statusLabel.Width = Math.Max(Dpi.S(120), _cancelBtn.Left - Dpi.S(12) - _statusLabel.Left);

            // Keep the upgrade button clear of the update link on narrow windows.
            _updateLink.Location = new Point(w - Dpi.S(16) - _updateLink.Width, Dpi.S(22));
            int rightEdge = _updateLink.Visible ? _updateLink.Left - Dpi.S(12) : w - Dpi.S(16);
            _upgradeBtn.Left = Math.Max(_wingetBadge.Right + Dpi.S(12),
                                        Math.Min(Dpi.S(700), rightEdge - _upgradeBtn.Width));
        }

        // ── Top bar ───────────────────────────────────────────────────────────
        private void buildTopBar()
        {
            _topBar = new Panel { BackColor = theme.dusk, Dock = DockStyle.None };

            var accentBar = new Panel { BackColor = theme.accent };
            _dpi.Add(() => accentBar.SetBounds(Dpi.S(14), Dpi.S(13), Dpi.S(3), Dpi.S(34)));

            var titleLbl = new Label
            {
                Text      = "🌽  CORN_DOWNLOADER",
                ForeColor = theme.accent,
                AutoSize  = true,
                UseMnemonic = false
            };
            _dpi.Add(() =>
            {
                titleLbl.Font     = theme.f(theme.monoFont, 9.5f, FontStyle.Bold);
                titleLbl.Location = new Point(Dpi.S(24), Dpi.S(19));
            });

            _searchBox = new TextBox
            {
                PlaceholderText = "  search apps...  (Ctrl+F)",
                BackColor       = theme.card,
                ForeColor       = theme.textPri,
                BorderStyle     = BorderStyle.FixedSingle
            };
            _dpi.Add(() =>
            {
                _searchBox.Font     = theme.f(theme.monoFont, 9f);
                // Keep the box clear of the title at any scale (the title is AutoSize).
                _searchBox.Location = new Point(Math.Max(Dpi.S(255), titleLbl.Right + Dpi.S(16)), Dpi.S(16));
                _searchBox.Width    = Dpi.S(240);
            });
            // Debounced: re-filtering ~170 tiles on every keystroke made typing stutter.
            var searchDebounce = new System.Windows.Forms.Timer { Interval = 180 };
            searchDebounce.Tick += (s, e) => { searchDebounce.Stop(); populateApps(_activeCategory); };
            _searchBox.TextChanged += (s, e) => { searchDebounce.Stop(); searchDebounce.Start(); };
            _searchBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { _searchBox.Clear(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Enter) { searchDebounce.Stop(); populateApps(_activeCategory); e.SuppressKeyPress = true; }
            };
            FormClosed += (s, e) => searchDebounce.Dispose();

            _wingetBadge = new Label { AutoSize = true };
            _dpi.Add(() =>
            {
                _wingetBadge.Font     = theme.f(theme.monoFont, 7.5f);
                _wingetBadge.Location = new Point(_searchBox.Right + Dpi.S(15), Dpi.S(21));
            });
            updateWingetBadge();

            _upgradeBtn = uiHelpers.flatButton("", theme.meteor, theme.accentText);   // text: refreshUpgradeButton
            _upgradeBtn.AutoSize = true;
            _upgradeBtn.Visible  = false;
            _dpi.Add(() =>
            {
                _upgradeBtn.Font     = theme.f(theme.monoFont, 7.5f, FontStyle.Bold);
                _upgradeBtn.Location = new Point(Dpi.S(700), Dpi.S(14));
                _upgradeBtn.Height   = Dpi.S(30);
            });
            _upgradeBtn.Click += onUpgradeClicked;

            _updateLink = new LinkLabel
            {
                AutoSize         = true,
                LinkColor        = theme.accent,
                ActiveLinkColor  = theme.accentDim,
                VisitedLinkColor = theme.accent,
                LinkBehavior     = LinkBehavior.HoverUnderline,
                BackColor        = Color.Transparent,
                Visible          = false
            };
            // Positioned by layoutPanels; an Anchor here fought it on every resize.
            _dpi.Add(() => _updateLink.Font = theme.f(theme.monoFont, 7.5f, FontStyle.Bold));
            _updateLink.LinkClicked += (s, e) => openInShell((string)_updateLink.Tag, "UPDATE-OPEN");

            _topBar.Controls.AddRange(new Control[] { accentBar, titleLbl, _searchBox, _wingetBadge, _upgradeBtn, _updateLink });
        }

        private void updateWingetBadge()
        {
            (_wingetBadge.Text, _wingetBadge.ForeColor) =
                !_dm.wingetDetected ? ("⏳  detecting winget...", theme.textDim) :
                _dm.wingetAvailable ? ("✦  winget detected", theme.success) :
                                      ("⚠  winget not found — direct URLs only", theme.meteor);
        }

        // ── Sidebar ───────────────────────────────────────────────────────────
        private void buildSidebar()
        {
            // AutoScroll: with 9 categories the buttons + scan status no longer fit the
            // sidebar at the minimum window height (or at 150%+ scaling) and were clipped.
            _sidebar = new Panel { BackColor = theme.surface, AutoScroll = true };
            // Vertical scrolling only: the vertical bar eats ~17px, which would otherwise
            // push the 194px-wide buttons past the edge and add a pointless horizontal bar.
            _sidebar.HorizontalScroll.Enabled = false;
            _sidebar.HorizontalScroll.Visible = false;
            _sidebar.HorizontalScroll.Maximum = 0;

            var sideHeader = new Label
            {
                Text      = "// CATEGORIES",
                ForeColor = theme.textSec,
                AutoSize  = true,
                BackColor = Color.Transparent
            };
            _dpi.Add(() =>
            {
                sideHeader.Font     = theme.f(theme.monoFont, 7f, FontStyle.Bold);
                sideHeader.Location = new Point(Dpi.S(12), Dpi.S(12));
            });
            _sidebar.Controls.Add(sideHeader);

            foreach (var cat in _categories) _sidebar.Controls.Add(createSidebarBtn(cat));
            refreshSidebarButtons();

            var divider  = new Panel { BackColor = theme.border };
            _sidebar.Controls.Add(divider);

            var selAll = uiHelpers.flatButton("✦ ALL", theme.accent, theme.accentText);
            selAll.Click += (s, e) => setAllInView(true);

            var deselAll = uiHelpers.flatButton("✗ NONE", theme.surface2, theme.textDim);
            deselAll.Click += (s, e) => setAllInView(false);

            var recBtn = uiHelpers.flatButton("★  RECOMMENDED", theme.accent, theme.accentText);
            recBtn.Click += (s, e) => bulkSelect(() =>
            {
                foreach (var (app, tile) in _tiles) tile.isChecked = app.isRecommended;
            });

            var exportBtn = createGhostBtn("⬆ EXPORT", theme.accent, 92);
            exportBtn.Click += (s, e) => exportSelections();

            var importBtn = createGhostBtn("⬇ IMPORT", theme.textDim, 96);
            importBtn.Click += (s, e) => importSelections();

            _scanStatusLabel = new Label
            {
                Text      = "⏳ detecting winget...",
                ForeColor = theme.textSec,
                AutoSize  = false,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };

            // One step lays out the whole column so every row moves together at a new scale.
            _dpi.Add(() =>
            {
                int y = Dpi.S(34);
                foreach (var btn in _sidebarBtns.Values)
                {
                    btn.SetBounds(Dpi.S(8), y, Dpi.S(194), Dpi.S(32));
                    y += Dpi.S(38);
                }
                divider.SetBounds(Dpi.S(12), y + Dpi.S(6), Dpi.S(178), Math.Max(1, Dpi.S(1)));
                y += Dpi.S(14);

                selAll.SetBounds(Dpi.S(8), y + Dpi.S(6), Dpi.S(92), Dpi.S(28));
                deselAll.SetBounds(Dpi.S(106), y + Dpi.S(6), Dpi.S(96), Dpi.S(28));
                recBtn.SetBounds(Dpi.S(8), y + Dpi.S(42), Dpi.S(194), Dpi.S(32));
                selAll.Font = deselAll.Font = recBtn.Font = theme.f(theme.monoFont, 7f, FontStyle.Bold);
                exportBtn.Location = new Point(Dpi.S(8), y + Dpi.S(82));
                importBtn.Location = new Point(Dpi.S(106), y + Dpi.S(82));
                _scanStatusLabel.Font = theme.f(theme.monoFont, 7f);
                _scanStatusLabel.SetBounds(Dpi.S(8), y + Dpi.S(116), Dpi.S(194), Dpi.S(48));
            });

            _sidebar.Controls.AddRange(new Control[] { selAll, deselAll, recBtn, exportBtn, importBtn, _scanStatusLabel });
            _sidebarHost = new CornScrollHost(_sidebar);
        }

        // width/height are logical (96-DPI) pixels; scaled now and on every DPI change.
        private Button createGhostBtn(string text, Color fg, int width, int height = 26)
        {
            var btn = uiHelpers.flatButton(text, theme.surface2, fg, theme.border2);
            _dpi.Add(() =>
            {
                btn.Size = new Size(Dpi.S(width), Dpi.S(height));
                btn.Font = theme.f(theme.monoFont, 7f, FontStyle.Bold);
            });
            return btn;
        }

        private Button createSidebarBtn(string category)
        {
            string emoji = category == "All" ? "✦" : categoryEmoji(category);
            var btn = uiHelpers.flatButton($"  {emoji}  {categoryLabel(category)}", Color.Transparent, theme.textDim);
            btn.TextAlign    = ContentAlignment.MiddleLeft;
            btn.AutoEllipsis = true;
            btn.UseMnemonic  = false;   // "MEDIA & ENT." would render as "MEDIA  ENT." with an underlined E
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(20, theme.accent);

            var badge = new Label
            {
                Text      = _categoryTotals[category].ToString(),
                AutoSize  = false,
                ForeColor = theme.textSec,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };
            btn.Controls.Add(badge);
            // Wide enough for "260/260" once a category has a selection.
            void positionBadge() => badge.Location = new Point(btn.Width - badge.Width - Dpi.S(4), (btn.Height - badge.Height) / 2);
            _dpi.Add(() =>
            {
                btn.Font     = theme.f(theme.monoFont, 7f, _activeCategory == category ? FontStyle.Bold : FontStyle.Regular);
                btn.Padding  = new Padding(0, 0, Dpi.S(44), 0);
                badge.Font   = theme.f(theme.monoFont, 7f, FontStyle.Bold);
                badge.Size   = new Size(Dpi.S(50), Dpi.S(16));
                positionBadge();
            });
            btn.SizeChanged   += (s, e) => positionBadge();
            btn.HandleCreated += (s, e) => positionBadge();

            btn.Paint += (s, e) =>
            {
                if (_activeCategory == category)
                {
                    using var b = new SolidBrush(theme.accent);
                    e.Graphics.FillRectangle(b, 0, Dpi.S(4), Dpi.S(2), btn.Height - Dpi.S(8));
                }
            };

            btn.Click += (s, e) =>
            {
                selectCategory(category);
                populateApps(category);
            };

            _sidebarBtns[category] = btn;
            return btn;
        }

        // Highlight only — callers repopulate (avoids a double rebuild when a filter changes too).
        private void selectCategory(string category)
        {
            _activeCategory = category;
            refreshSidebarButtons();
        }

        private void updateSidebarCounts()
        {
            var selected = _tiles.Where(kv => kv.Value.isChecked).GroupBy(kv => kv.Key.category).ToDictionary(g => g.Key, g => g.Count());
            selected["All"] = selected.Values.Sum();
            foreach (var (cat, btn) in _sidebarBtns)
            {
                int sel   = selected.GetValueOrDefault(cat), total = _categoryTotals[cat];
                var badge = btn.Controls[0];
                badge.Text      = sel > 0 ? $"{sel}/{total}" : total.ToString();
                badge.ForeColor = sel > 0 ? theme.accent : theme.textSec;
            }
        }

        private void refreshSidebarButtons()
        {
            foreach (var (cat, btn) in _sidebarBtns)
            {
                bool active = cat == _activeCategory;
                btn.BackColor = active ? Color.FromArgb(40, theme.accent) : Color.Transparent;
                btn.ForeColor = active ? theme.accent : theme.textDim;
                btn.Font      = theme.f(theme.monoFont, 7f, active ? FontStyle.Bold : FontStyle.Regular);
                btn.Invalidate();
            }
        }

        // ── Presets + show-filter strip (top of the main area) ───────────────

        private void buildFilterBar()
        {
            _filterBar = new Panel { BackColor = theme.surface, Dock = DockStyle.Top };
            _filterBar.Paint += (s, e) =>
            {
                using var pen = new Pen(theme.border);
                e.Graphics.DrawLine(pen, 0, _filterBar.Height - 1, _filterBar.Width, _filterBar.Height - 1);
            };

            FlowLayoutPanel makeRow() => new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents  = false,
                BackColor     = Color.Transparent,
                Dock          = DockStyle.Top
            };
            _chipRow   = makeRow();
            _presetRow = makeRow();
            _presetRow.WrapContents = true;   // user presets wrap onto extra lines instead of being clipped
            // Docked Top in reverse z-order: the preset row (added last) ends up on top.
            _filterBar.Controls.Add(_chipRow);
            _filterBar.Controls.Add(_presetRow);
            _dpi.Add(() =>
            {
                _presetRow.Padding = new Padding(Dpi.S(12), Dpi.S(6), 0, Dpi.S(2));
                _chipRow.Padding   = new Padding(Dpi.S(12), Dpi.S(2), 0, 0);
                layoutFilterBar();
            });
            _filterBar.Resize += (s, e) => layoutFilterBar();

            rebuildPresetRow();

            _chipRow.Controls.Add(makeRowLabel("// SHOW"));
            foreach (var key in new[] { "All", "Installed", "Updates", "NotInstalled", "Selected" })
            {
                var chip = makeChip("", theme.textDim);
                chip.Tag    = key;
                chip.Click += (s, e) => setStatusFilter(key);
                _chipBtns[key] = chip;
                _chipRow.Controls.Add(chip);
            }
            refreshFilterChips();
        }

        private void rebuildPresetRow()
        {
            _presetRow.SuspendLayout();
            foreach (Control c in _presetRow.Controls.Cast<Control>().ToList()) c.Dispose();
            _presetRow.Controls.Clear();

            _presetRow.Controls.Add(makeRowLabel("// PRESETS"));
            foreach (var preset in presets.builtIn.Concat(presets.loadUser()))
            {
                var btn = makeChip($"{preset.emoji} {preset.name.ToUpperInvariant()}", preset.isUser ? theme.textPri : theme.accent);
                var names = preset.pack.apps
                    .Select(p => appCatalog.find(p.id, p.name)?.name ?? p.name ?? p.id)
                    .Where(n => !string.IsNullOrEmpty(n)).ToList();
                _sharedTileTip.SetToolTip(btn, $"{preset.description}\n\n{string.Join(", ", names)}");
                btn.Click += (s, e) => applyPack(preset.pack, $"{preset.name} preset", showMissing: false);
                if (preset.isUser)
                {
                    var cms = new ContextMenuStrip();
                    cms.Items.Add("Open presets folder", null, (s, e) => openAppFolder(appPaths.presetsDir));
                    btn.ContextMenuStrip = cms;
                    btn.Disposed += (s, e) => cms.Dispose();
                }
                _presetRow.Controls.Add(btn);
            }

            var saveBtn = makeChip("＋ SAVE", theme.textDim);
            _sharedTileTip.SetToolTip(saveBtn, "Save the current selection as a preset button.\nPresets are .corn packs in your presets folder — share them like any export.");
            saveBtn.Click += (s, e) => saveSelectionAsPreset();
            _presetRow.Controls.Add(saveBtn);
            _presetRow.ResumeLayout(true);
            layoutFilterBar();

            // Catch typos in the built-in presets early (logged, never shown to users).
            foreach (var preset in presets.builtIn)
                foreach (var p in preset.pack.apps)
                    if (appCatalog.find(p.id, p.name) == null)
                        log($"[PRESET] '{preset.name}' references unknown app id '{p.id}'");
        }

        private bool _layingFilterBar;

        // Preset row height follows how many lines its chips wrap onto at the current width.
        private void layoutFilterBar()
        {
            if (_filterBar == null || _presetRow == null || _chipRow == null || _layingFilterBar) return;
            _layingFilterBar = true;
            try
            {
                int width   = Math.Max(Dpi.S(200), _filterBar.ClientSize.Width);
                int presetH = Math.Max(Dpi.S(36), _presetRow.GetPreferredSize(new Size(width, 0)).Height);
                _presetRow.Height = presetH;
                _chipRow.Height   = Dpi.S(34);
                _filterBar.Height = presetH + _chipRow.Height + Dpi.S(2);
            }
            finally { _layingFilterBar = false; }
        }

        private Label makeRowLabel(string text)
        {
            var lbl = new Label { Text = text, ForeColor = theme.textSec, AutoSize = true, BackColor = Color.Transparent };
            applyChipMetrics(lbl);
            return lbl;
        }

        private Button makeChip(string text, Color fg)
        {
            var btn = uiHelpers.flatButton(text, theme.surface2, fg, theme.border2);
            btn.AutoSize     = true;
            btn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btn.UseMnemonic  = false;
            btn.TabStop      = false;
            btn.FlatAppearance.MouseOverBackColor = theme.cardHover;
            applyChipMetrics(btn);
            return btn;
        }

        // Chip buttons are rebuilt when presets change, so they're re-scaled from
        // rescaleForDpi instead of registering one DpiLayout step per (possibly disposed) button.
        private static void applyChipMetrics(Control c)
        {
            if (c is Label)
            {
                c.Font   = theme.f(theme.monoFont, 7f, FontStyle.Bold);
                c.Margin = new Padding(0, Dpi.S(7), Dpi.S(8), 0);
                return;
            }
            c.Font        = theme.f(theme.monoFont, 7f, FontStyle.Bold);
            c.Padding     = new Padding(Dpi.S(6), 0, Dpi.S(6), 0);
            c.MinimumSize = new Size(0, Dpi.S(26));
            c.Margin      = new Padding(0, 0, Dpi.S(6), 0);
        }

        private void setStatusFilter(string key)
        {
            _statusFilter = key;
            refreshFilterChips();
            populateApps(_activeCategory);
        }

        private void refreshFilterChips()
        {
            if (_chipBtns.Count == 0) return;
            int total    = appCatalog.all.Count, installed = _installed.Count, updates = _updatable.Count;
            int selected = _tiles.Values.Count(t => t.isChecked);
            string pending(bool done, int n) => done ? n.ToString() : "…";

            var labels = new Dictionary<string, string>
            {
                ["All"]          = $"ALL {total}",
                ["Installed"]    = $"✔ INSTALLED {pending(_installedScanDone, installed)}",
                ["Updates"]      = $"⬆ UPDATES {pending(_upgradeScanDone, updates)}",
                ["NotInstalled"] = $"○ NOT INSTALLED {pending(_installedScanDone, total - installed)}",
                ["Selected"]     = $"☑ SELECTED {selected}",
            };
            foreach (var (key, btn) in _chipBtns)
            {
                bool active = key == _statusFilter;
                btn.Text      = labels[key];
                btn.BackColor = active ? theme.accentGlow : theme.surface2;
                btn.ForeColor = active ? theme.accent : key == "Updates" && updates > 0 ? theme.meteor : theme.textDim;
                btn.FlatAppearance.BorderColor = active ? theme.accent : theme.border2;
            }
        }

        private void saveSelectionAsPreset()
        {
            var selected = selectedApps();
            if (selected.Count == 0)
            {
                _statusLabel.Text = "✘ Select some apps first, then save them as a preset.";
                return;
            }
            try { Directory.CreateDirectory(appPaths.presetsDir); }
            catch (Exception ex) { sessionLog.write("PRESETS", ex); }

            using var dlg = new SaveFileDialog
            {
                Title            = "Save selection as preset — the file name becomes the button label",
                Filter           = "Corn Downloader pack (*.corn)|*.corn",
                InitialDirectory = appPaths.presetsDir,
                FileName         = "My Setup.corn",
                OverwritePrompt  = true
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                string name = Path.GetFileNameWithoutExtension(dlg.FileName);
                // Always lands in the presets folder (that's what the strip reads), whatever
                // folder the dialog was browsed to.
                string path = presets.save(name, buildPack(selected));
                rebuildPresetRow();
                _statusLabel.Text = $"✔ Saved preset \"{name}\" ({selected.Count} apps).";
                log($"[PRESET] saved {selected.Count} app(s) → {path}");
            }
            catch (Exception ex) { showError("Couldn't save the preset", "PRESET-SAVE", ex); }
        }

        private static void openInShell(string target, string tag)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) { sessionLog.write(tag, ex); }
        }

        // One of the app's own folders, created if it isn't there yet.
        private static void openAppFolder(string dir)
        {
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex) { sessionLog.write("OPEN-FOLDER", ex); }
            openInShell(dir, "OPEN-FOLDER");
        }

        private void buildMainArea()
        {
            _mainArea = new Panel { BackColor = theme.bg };
            _appGrid  = new FlowLayoutPanel
            {
                AutoScroll   = true,
                WrapContents = true,
                BackColor    = theme.bg
            };
            _dpi.Add(() => _appGrid.Padding = new Padding(Dpi.S(12)));
            _gridHost = new CornScrollHost(_appGrid) { Dock = DockStyle.Fill };
            buildFilterBar();
            _mainArea.Controls.Add(_gridHost);
            _mainArea.Controls.Add(_filterBar);
            _gridHost.BringToFront();   // Fill must be laid out after the Top-docked filter bar

            // Shown instead of an empty grid when a search matches nothing.
            _emptyLabel = new Label
            {
                ForeColor = theme.textSec,
                BackColor = Color.Transparent,
                AutoSize  = true,
                Visible   = false,
                UseMnemonic = false
            };
            _dpi.Add(() =>
            {
                _emptyLabel.Font   = theme.f(theme.monoFont, 9f);
                _emptyLabel.Margin = new Padding(Dpi.S(8), Dpi.S(24), 0, 0);
            });
        }

        private void populateApps(string category)
        {
            _appGrid.SuspendLayout();
            // Headers are rebuilt on every keystroke; Clear() alone would leak their handles/fonts. Tiles are cached and reused.
            foreach (var h in _appGrid.Controls.OfType<sectionHeader>().ToList()) h.Dispose();
            _appGrid.Controls.Clear();
            _appGrid.AutoScrollPosition = Point.Empty;   // a new filter starts at the top, not mid-list

            IEnumerable<appEntry> apps = category == "All"
                ? appCatalog.all
                : appCatalog.all.Where(a => a.category == category);

            string search = _searchBox.Text.Trim();
            if (search.Length > 0)
                apps = apps.Where(a => new[] { a.name, a.description, a.wingetId, a.category }
                    .Any(text => text?.Contains(search, StringComparison.OrdinalIgnoreCase) == true));

            apps = _statusFilter switch
            {
                "Installed"    => apps.Where(isInstalled),
                "Updates"      => apps.Where(hasUpdate),
                "NotInstalled" => apps.Where(a => !isInstalled(a)),
                "Selected"     => apps.Where(a => _tiles[a].isChecked),
                _              => apps
            };

            var visible = apps.ToList();
            if (visible.Count == 0)
            {
                _emptyLabel.Text = search.Length > 0 ? $"// no apps match \"{search}\""
                    : _statusFilter switch
                    {
                        "Installed"    => _installedScanDone ? "// none of the catalog apps are installed" : "// still scanning installed apps...",
                        "Updates"      => _upgradeScanDone   ? "// everything is up to date ✔"          : "// still checking for updates...",
                        "NotInstalled" => "// every app here is already installed",
                        "Selected"     => "// nothing selected — tick some apps or pick a preset",
                        _              => "// nothing in this category"
                    };
                _emptyLabel.Visible = true;
                _appGrid.Controls.Add(_emptyLabel);
            }

            foreach (var group in visible.GroupBy(a => a.category).OrderBy(g => g.Key))
            {
                var header = new sectionHeader(group.Key, categoryEmoji(group.Key));
                _appGrid.Controls.Add(header);
                _appGrid.SetFlowBreak(header, true);

                foreach (var app in group)
                {
                    if (!_tiles.TryGetValue(app, out var tile))
                    {
                        tile = new appTile(app, _dm, _sharedTileTip);
                        tile.checkedChanged += (s, e) => updateSelectionCount();
                        tile.uninstallRequested += (s, e) => onUninstallRequested(app, (appTile)s);
                        _tiles[app] = tile;
                    }
                    _appGrid.Controls.Add(tile);
                }
            }

            _appGrid.ResumeLayout(true);
        }

        private bool isInstalled(appEntry a) => _installed.Contains(a);
        private bool hasUpdate(appEntry a)   => _updatable.Contains(a);

        // Short upper-case name for the sidebar and tile badges, where the full one doesn't fit.
        internal static string categoryLabel(string cat) => cat switch
        {
            "Media & Entertainment"    => "MEDIA & ENT.",
            "Utilities & System Tools" => "UTILITIES & SYS.",
            "Security & Privacy"       => "SECURITY & PRIV.",
            _                          => cat.ToUpperInvariant()
        };

        internal static string categoryEmoji(string cat) => cat switch
        {
            "Browsers"                 => "🌐",
            "Dev Tools"                => "💻",
            "Media & Entertainment"    => "🎬",
            "Productivity"             => "📋",
            "Gaming"                   => "🎮",
            "Utilities & System Tools" => "🔧",
            "Customization"            => "🎨",
            "Security & Privacy"       => "🛡️",
            _                          => "📦"
        };

        // Acts on the tiles in the current category/search view only (CLEAR clears everything).
        private void setAllInView(bool check) =>
            bulkSelect(() => { foreach (var tile in _appGrid.Controls.OfType<appTile>()) tile.isChecked = check; });

        // Each tile change recounts everything and redraws the taskbar badge, so for many
        // tiles at once hold that back and do it a single time at the end.
        private void bulkSelect(Action change)
        {
            _bulkSelecting = true;
            try { change(); }
            finally { _bulkSelecting = false; }
            updateSelectionCount();
        }

        // ── Bottom bar ────────────────────────────────────────────────────────
        private void buildBottomBar()
        {
            _bottomBar = new Panel { BackColor = theme.surface };
            _bottomBar.Paint += (s, e) =>
            {
                using var pen = new Pen(theme.border, 1);
                e.Graphics.DrawLine(pen, 0, 0, _bottomBar.Width, 0);
            };

            var folderLbl = new Label
            {
                Text      = "// SAVE TO",
                ForeColor = theme.textSec,
                AutoSize  = true
            };

            _folderBox = new TextBox
            {
                Text        = appPaths.defaultDownloadFolder,
                BackColor   = theme.card,
                ForeColor   = theme.textPri,
                BorderStyle = BorderStyle.FixedSingle
            };

            var browseBtn = createGhostBtn("BROWSE", theme.textDim, 70, 24);
            browseBtn.Click += (s, e) =>
            {
                using var dlg = new FolderBrowserDialog { InitialDirectory = _folderBox.Text, UseDescriptionForTitle = true, Description = "Save direct-URL installers to" };
                if (dlg.ShowDialog(this) == DialogResult.OK) { _folderBox.Text = dlg.SelectedPath; saveSettings(); }
            };

            var openFolderBtn = createGhostBtn("OPEN", theme.textDim, 50, 24);
            openFolderBtn.Click += (s, e) =>
            {
                string dir = _folderBox.Text.Trim();
                if (Directory.Exists(dir)) openInShell(dir, "OPEN-FOLDER");
                else _statusLabel.Text = "✘ That folder doesn't exist yet.";
            };

            _preferWingetChk = new CheckBox
            {
                Text      = "prefer winget",
                ForeColor = theme.textSec,
                Enabled   = false,   // until winget is detected
                AutoSize  = true
            };

            _overallProgress = new ProgressBar
            {
                Style    = ProgressBarStyle.Continuous,
                Minimum  = 0, Maximum = 100, Value = 0
            };

            _statusLabel = new Label
            {
                Text         = "ready.",
                ForeColor    = theme.textSec,
                AutoSize     = false,          // fixed box + ellipsis: long winget lines used to run under the buttons
                AutoEllipsis = true,
                UseMnemonic  = false
            };

            _selectionCountLabel = new Label
            {
                ForeColor = theme.accent,
                AutoSize  = true
            };

            _dpi.Add(() =>
            {
                folderLbl.Font     = theme.f(theme.monoFont, 7f, FontStyle.Bold);
                folderLbl.Location = new Point(Dpi.S(16), Dpi.S(14));
                _folderBox.Font    = theme.f(theme.monoFont, 8.5f);
                _folderBox.SetBounds(Math.Max(Dpi.S(110), folderLbl.Right + Dpi.S(8)), Dpi.S(11), Dpi.S(320), Dpi.S(24));
                browseBtn.Location     = new Point(_folderBox.Right + Dpi.S(8), Dpi.S(11));
                openFolderBtn.Location = new Point(browseBtn.Right + Dpi.S(6), Dpi.S(11));
                _preferWingetChk.Font     = theme.f(theme.monoFont, 7.5f);
                _preferWingetChk.Location = new Point(openFolderBtn.Right + Dpi.S(16), Dpi.S(14));
                _overallProgress.SetBounds(Dpi.S(16), Dpi.S(50), Dpi.S(460), Dpi.S(6));
                _statusLabel.Font  = theme.f(theme.monoFont, 7.5f);
                _statusLabel.Location = new Point(Dpi.S(16), Dpi.S(62));
                _statusLabel.Height   = Dpi.S(40);
                _selectionCountLabel.Font     = theme.f(theme.monoFont, 8f, FontStyle.Bold);
                _selectionCountLabel.Location = new Point(_overallProgress.Right + Dpi.S(14), Dpi.S(46));
            });

            _clearBtn = uiHelpers.flatButton("✗ CLEAR", theme.surface2, theme.textDim, theme.border2);
            _clearBtn.Click += (s, e) => bulkSelect(() => { foreach (var tile in _tiles.Values) tile.isChecked = false; });

            _installBtn = uiHelpers.flatButton("⬇  INSTALL", theme.accent, theme.accentText);
            _installBtn.Click += onInstallClicked;

            _cancelBtn = uiHelpers.flatButton("✗ CANCEL", theme.danger, theme.accentText);
            _cancelBtn.Visible = false;
            _cancelBtn.Click += (s, e) =>
            {
                _cancelBtn.Enabled = false;   // one click is enough; re-enabled by setInstallingUi
                _statusLabel.Text  = "⏳ Cancelling — waiting for the running installer to stop...";
                _cts?.Cancel();               // last: it may report that the installer can't be stopped
            };

            _logToggle = uiHelpers.flatButton("// LOG", Color.Transparent, theme.textSec, theme.border);
            _logToggle.Click += (s, e) => toggleLog();
            _dpi.Add(() =>
            {
                _clearBtn.Size   = new Size(Dpi.S(100), Dpi.S(36));
                _clearBtn.Font   = theme.f(theme.monoFont, 7.5f, FontStyle.Bold);
                _installBtn.Size = new Size(Dpi.S(160), Dpi.S(36));
                _installBtn.Font = theme.f(theme.monoFont, 9f, FontStyle.Bold);
                _cancelBtn.Size  = new Size(Dpi.S(110), Dpi.S(36));
                _cancelBtn.Font  = theme.f(theme.monoFont, 7.5f, FontStyle.Bold);
                _logToggle.Size  = new Size(Dpi.S(65), Dpi.S(24));
                _logToggle.Font  = theme.f(theme.monoFont, 7f, FontStyle.Bold);
            });

            _bottomBar.Controls.AddRange(new Control[] {
                folderLbl, _folderBox, browseBtn, openFolderBtn, _preferWingetChk,
                _overallProgress, _statusLabel, _selectionCountLabel,
                _clearBtn, _cancelBtn, _installBtn, _logToggle
            });

            _logBox = new darkRichTextBox
            {
                BackColor   = theme.bg,
                ForeColor   = theme.accent,
                BorderStyle = BorderStyle.None,
                ReadOnly    = true,
                Dock        = DockStyle.Fill,
                ScrollBars  = RichTextBoxScrollBars.Vertical,
                DetectUrls  = false
            };

            _logPanel = new Panel { BackColor = theme.bg, Visible = false };

            _logClose = uiHelpers.flatButton("✗ CLOSE", Color.Transparent, theme.textSec);
            _logClose.Click += (s, e) => toggleLog();

            var logOpenFolder = uiHelpers.flatButton("📁 OPEN LOGS", Color.Transparent, theme.textSec);
            logOpenFolder.Click += (s, e) => openAppFolder(appPaths.logsDir);
            _dpi.Add(() =>
            {
                _logBox.Font     = theme.f(theme.monoFont, 8.5f);
                // Leave a strip at the top for the OPEN LOGS / CLOSE buttons instead of
                // letting them sit on top of the first log lines.
                _logPanel.Padding = new Padding(0, Dpi.S(28), 0, 0);
                _logPanel.Height  = Dpi.S(160);
                _logClose.Size    = new Size(Dpi.S(75), Dpi.S(22));
                _logClose.Font    = theme.f(theme.monoFont, 7f, FontStyle.Bold);
                logOpenFolder.SetBounds(Dpi.S(8), Dpi.S(4), Dpi.S(100), Dpi.S(22));
                logOpenFolder.Font = theme.f(theme.monoFont, 7f, FontStyle.Bold);
            });
            _logPanel.Controls.Add(_logBox);
            _logPanel.Controls.Add(_logClose);
            _logPanel.Controls.Add(logOpenFolder);
            _logClose.BringToFront(); logOpenFolder.BringToFront();
            Controls.Add(_logPanel);
        }

        private void toggleLog()
        {
            _logPanel.Visible = !_logPanel.Visible;
            layoutPanels();
            if (_logPanel.Visible) _logPanel.BringToFront();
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
            _cancelBtn.Enabled  = true;
            _upgradeBtn.Enabled = !installing && _updatable.Count > 0;
            if (installing) { _overallProgress.Value = 0; _overallProgress.Maximum = Math.Max(1, max); }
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
            _overallProgress.Value = Math.Min(done, _overallProgress.Maximum);
            taskbarBadge.setProgress(IsHandleCreated ? Handle : IntPtr.Zero, done, Math.Max(1, total));
        });

        private void updateSelectionCount()
        {
            if (_bulkSelecting) return;
            int count = _tiles.Values.Count(t => t.isChecked);
            _selectionCountLabel.Text = count == 0 ? "no apps selected" : $"{count} app{(count == 1 ? "" : "s")} selected";
            updateSidebarCounts();
            refreshFilterChips();

            // Badge only after startup so pre-checked defaults don't flash.
            if (_initialized && IsHandleCreated)
                taskbarBadge.setCount(this.Handle, count);
        }

        // In-app log panel, teed to the persistent session log.
        private void log(string msg)
        {
            sessionLog.write(msg);
            if (_logBox == null) return;
            ui(() =>
            {
                _logBox.AppendText(msg + "\n");
                _logBox.ScrollToCaret();
            });
        }

        // "Downloading X: 42%" → 42; -1 when there's no percentage.
        private static int parsePercent(string msg) =>
            !string.IsNullOrEmpty(msg) && Regex.Match(msg, @"(\d+)\s*%") is { Success: true } m && int.TryParse(m.Groups[1].Value, out int pct)
                ? Math.Clamp(pct, 0, 100) : -1;
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornDownloader
{
    // Main area: search, status filters, presets and the app tiles
    internal partial class mainForm
    {
        private Panel           _mainArea, _filterBar, _rowDivider;
        private TextBox         _searchBox;
        private flatButton      _clearSearchBtn;
        private FlowLayoutPanel _appGrid, _presetRow;
        private CornScrollHost  _gridHost;
        private Label           _emptyLabel;
        private readonly Dictionary<string, flatButton> _chipBtns = new();

        private void buildMainArea()
        {
            _mainArea = new Panel { BackColor = theme.bg };
            _appGrid  = new FlowLayoutPanel { AutoScroll = true, WrapContents = true, BackColor = theme.bg };
            _appGrid.HorizontalScroll.Enabled = false;
            _appGrid.HorizontalScroll.Visible = false;
            // Stock FlowLayoutPanel isn't double-buffered, so repainting many tiles at once
            // (Select All / None) can flash the grid. DoubleBuffered is protected.
            typeof(Panel).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(_appGrid, true);
            _dpi.Add(() => _appGrid.Padding = new Padding(Dpi.S(12)));
            _appGrid.Scroll     += (s, e) => hideTooltipNow();
            _appGrid.MouseWheel += (s, e) => hideTooltipNow();

            _gridHost = new CornScrollHost(_appGrid) { Dock = DockStyle.Fill };
            _gridHost.SizeChanged += (s, e) =>
            {
                fitTiles();
                settleScroll(_gridHost);
            };
            buildFilterBar();
            _mainArea.Controls.Add(_gridHost);
            _mainArea.Controls.Add(_filterBar);
            _gridHost.BringToFront();   // Fill must be laid out after the Top-docked filter bar
            buildSettingsTab();

            // Shown instead of an empty grid when a search matches nothing.
            _emptyLabel = new Label
            {
                ForeColor = theme.textSec, BackColor = Color.Transparent, AutoSize = true, Visible = false, UseMnemonic = false
            };
            _dpi.Add(() =>
            {
                _emptyLabel.Font   = theme.mono(10f);
                _emptyLabel.Margin = new Padding(Dpi.S(8), Dpi.S(24), 0, 0);
            });
        }

        // ── Search and filters (row 1), presets (row 2) ──────────────────────

        private void buildFilterBar()
        {
            _filterBar = new Panel { BackColor = theme.surface, Dock = DockStyle.Top };
            uiHelpers.bottomBorder(_filterBar);

            var searchIcon = new Label { Text = "🔍", BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter };
            _searchBox = new TextBox
            {
                PlaceholderText = "Search apps...  (Ctrl+F)", AccessibleName = "Search apps",
                BackColor = theme.card, ForeColor = theme.textPri, BorderStyle = BorderStyle.None, AutoSize = false
            };
            // Debounced: re-filtering 260 tiles on every keystroke made typing stutter.
            var searchDebounce = new System.Windows.Forms.Timer { Interval = 180 };
            searchDebounce.Tick += (s, e) => { searchDebounce.Stop(); populateApps(_activeCategory); };
            _searchBox.TextChanged += (s, e) =>
            {
                _clearSearchBtn.Visible = _searchBox.TextLength > 0;
                searchDebounce.Stop();
                searchDebounce.Start();
            };
            _searchBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { _searchBox.Clear(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Enter) { searchDebounce.Stop(); populateApps(_activeCategory); e.SuppressKeyPress = true; }
            };
            FormClosed += (s, e) => searchDebounce.Dispose();

            _clearSearchBtn = new flatButton("✕", theme.surface2) { ForeColor = theme.textSec, Visible = false };
            _clearSearchBtn.Click += (s, e) => _searchBox.Clear();

            foreach (var key in new[] { "All", "Installed", "Updates", "NotInstalled", "Selected" })
            {
                var chip = new flatButton("", theme.surface2) { TabStop = false };
                chip.Click += (s, e) => setStatusFilter(key);
                _chipBtns[key] = chip;
            }

            _rowDivider = new Panel { BackColor = theme.border };
            _presetRow  = new FlowLayoutPanel { BackColor = Color.Transparent, WrapContents = true };

            _filterBar.Controls.AddRange(new Control[] { searchIcon, _searchBox, _clearSearchBtn, _rowDivider, _presetRow });
            _filterBar.Controls.AddRange(_chipBtns.Values.ToArray<Control>());
            _dpi.Add(() =>
            {
                searchIcon.Font = theme.f(theme.emojiFont, 11f);
                searchIcon.SetBounds(Dpi.S(10), Dpi.S(5), Dpi.S(28), Dpi.S(32));
                _searchBox.Font = theme.ui(10f);
                _searchBox.Location = new Point(Dpi.S(42), Dpi.S(11));
                _searchBox.Height   = Dpi.S(23);   // its own height clips the descenders
                _clearSearchBtn.Font = theme.ui(9f);
                _clearSearchBtn.Size = new Size(Dpi.S(22), Dpi.S(22));
            });
            rebuildPresetRow();
            refreshFilterChips();
            _filterBar.SizeChanged += (s, e) => layoutFilterBar();
        }

        private bool _layingFilterBar;

        // Filters sit at the right end of the search row and the search box takes what's left. The
        // preset row's height follows how many lines its buttons wrap onto at the current width.
        private void layoutFilterBar()
        {
            if (_layingFilterBar) return;
            _layingFilterBar = true;
            try
            {
                int r = _filterBar.Width - Dpi.S(12);
                foreach (var chip in _chipBtns.Values.Reverse())
                {
                    chip.Location = new Point(r - chip.Width, Dpi.S(7));
                    r = chip.Left - Dpi.S(4);
                }
                _searchBox.Width = Math.Clamp(r - _searchBox.Left - Dpi.S(34), Dpi.S(80), Dpi.S(280));
                _clearSearchBtn.Location = new Point(_searchBox.Right + Dpi.S(4), Dpi.S(10));

                _rowDivider.SetBounds(0, Dpi.S(42), _filterBar.Width, 1);
                int presetH = Math.Max(Dpi.S(44), _presetRow.GetPreferredSize(new Size(_filterBar.Width, 0)).Height + Dpi.S(8));
                _presetRow.SetBounds(0, Dpi.S(43), _filterBar.Width, presetH);
                _filterBar.Height = _presetRow.Bottom + 1;
            }
            finally { _layingFilterBar = false; }
        }

        private flatButton makePresetBtn(string text, Color fg, Color border)
        {
            var b = new flatButton(text, theme.surface2) { ForeColor = fg, UseMnemonic = false };
            b.Font   = theme.ui(9.5f);
            b.Size   = new Size(TextRenderer.MeasureText(text, b.Font).Width + Dpi.S(20), Dpi.S(30));
            b.Margin = new Padding(0, Dpi.S(7), Dpi.S(4), 0);
            b.FlatAppearance.BorderColor        = border;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(30, theme.accent);
            return b;
        }

        // Also re-run after a DPI change: these buttons come and go, so they don't register DPI steps
        private void rebuildPresetRow()
        {
            _presetRow.SuspendLayout();
            _presetTip.RemoveAll();
            uiHelpers.clearAndDispose(_presetRow);
            _presetRow.Controls.Add(new Label
            {
                Text = "PRESETS", Font = theme.mono(9f, true), ForeColor = theme.accent, BackColor = Color.Transparent,
                AutoSize = true, Margin = new Padding(Dpi.S(8), Dpi.S(14), Dpi.S(4), 0)
            });

            foreach (var preset in presets.builtIn.Concat(presets.loadUser()))
            {
                var btn = makePresetBtn($"{preset.emoji} {preset.name}", preset.isUser ? theme.textPri : theme.accent,
                                        preset.isUser ? theme.border2 : theme.accent);
                var names = preset.pack.apps
                    .Select(p => appCatalog.find(p.id, p.name)?.name ?? p.name ?? p.id)
                    .Where(n => !string.IsNullOrEmpty(n)).ToList();
                _presetTip.SetToolTip(btn, $"{preset.description}\n\n{string.Join(", ", names)}");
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

            var saveBtn = makePresetBtn("＋ Save Preset", theme.textDim, theme.border);
            _presetTip.SetToolTip(saveBtn, "Save the current selection as a preset button.\nPresets are .corn packs in your presets folder — share them like any export.");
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

        private void setStatusFilter(string key)
        {
            _statusFilter = key;
            refreshFilterChips();
            populateApps(_activeCategory);
        }

        private void refreshFilterChips()
        {
            int total    = appCatalog.all.Count, installed = _installed.Count, updates = _updatable.Count;
            int selected = _tiles.Values.Count(t => t.isChecked);
            string pending(bool done, int n) => done ? n.ToString() : "…";

            var labels = new Dictionary<string, string>
            {
                ["All"]          = $"All {total}",
                ["Installed"]    = $"✔ Installed {pending(_installedScanDone, installed)}",
                ["Updates"]      = $"⬆ Updates {pending(_upgradeScanDone, updates)}",
                ["NotInstalled"] = $"○ Not Installed {pending(_installedScanDone, total - installed)}",
                ["Selected"]     = $"☑ Selected {selected}",
            };
            foreach (var (key, btn) in _chipBtns)
            {
                bool active   = key == _statusFilter;
                btn.Text      = labels[key];
                btn.Font      = theme.ui(9.5f);
                btn.Size      = new Size(TextRenderer.MeasureText(btn.Text, btn.Font).Width + Dpi.S(16), Dpi.S(28));
                btn.BackColor = btn.FlatAppearance.MouseDownBackColor = active ? theme.accentGlow : theme.surface2;
                btn.ForeColor = active ? theme.accent : key == "Updates" && updates > 0 ? theme.meteor : theme.textDim;
                btn.FlatAppearance.BorderColor = active ? theme.accent : theme.border;
            }
            layoutFilterBar();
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

        // One of the app's own folders, created if it isn't there yet.
        private static void openAppFolder(string dir)
        {
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex) { sessionLog.write("OPEN-FOLDER", ex); }
            proc.open(dir);
        }

        // ── App tiles ─────────────────────────────────────────────────────────

        private void populateApps(string category)
        {
            hideTooltipNow();
            _appGrid.SuspendLayout();
            // Headers are rebuilt on every keystroke; Clear() alone would leak their handles/fonts. Tiles are cached and reused.
            foreach (var h in _appGrid.Controls.OfType<sectionHeader>().ToList()) h.Dispose();
            _appGrid.Controls.Clear();
            _appGrid.AutoScrollPosition = Point.Empty;   // a new filter starts at the top, not mid-list
            sectionHeader.resetIndex();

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
                        tile = new appTile(app, _dm);
                        tile.checkedChanged     += (s, e) => updateSelectionCount();
                        tile.uninstallRequested += (s, e) => onUninstallRequested(app, (appTile)s);
                        tile.hoverStarted       += (s, e) => showTooltip((appTile)s);
                        tile.hoverEnded         += (s, e) => hideTooltip();
                        _tiles[app] = tile;
                    }
                    _appGrid.Controls.Add(tile);
                }
            }

            fitTiles();
            _appGrid.ResumeLayout(true);
        }

        // As many columns as fit, with the tiles widened to share what's left, so a row always ends level
        // with the line under its section header. Uses the host's width, which the scrollbar can't change.
        private void fitTiles()
        {
            int gap     = Dpi.S(5) * 2;   // each tile's left + right margin
            int room    = _gridHost.Width - _appGrid.Padding.Horizontal - Dpi.S(11);   // 11: overlay scrollbar, as in sectionHeader
            int columns = Math.Max(1, room / (Dpi.S(appTile.minWidth) + gap));
            int width   = Math.Max(Dpi.S(appTile.minWidth), room / columns - gap);
            if (_tiles.Values.All(t => t.Width == width)) return;

            _appGrid.SuspendLayout();
            foreach (var t in _tiles.Values) t.Width = width;
            _appGrid.ResumeLayout(true);
        }

        // After shrinking a window, the content is first laid out for its old, wider area, which left tiles in the
        // wrong place and native scrollbars showing. A second layout at the new size clears both.
        private static void settleScroll(CornScrollHost host)
        {
            host.Content.PerformLayout();
            host.LayoutContent();
            host.Content.PerformLayout();
        }

        private bool isInstalled(appEntry a) => _installed.Contains(a);
        private bool hasUpdate(appEntry a)   => _updatable.Contains(a);

        // Short name for the sidebar and tile badges, where the full one doesn't fit.
        internal static string categoryLabel(string cat) => cat switch
        {
            "Media & Entertainment"    => "Media & Ent.",
            "Utilities & System Tools" => "Utilities",
            "Security & Privacy"       => "Security",
            _                          => cat
        };

        internal static string categoryEmoji(string cat) => cat switch
        {
            "All"                      => "🏠",
            "Browsers"                 => "🌐",
            "Dev Tools"                => "💻",
            "Media & Entertainment"    => "🎬",
            "Productivity"             => "📋",
            "Gaming"                   => "🎮",
            "Utilities & System Tools" => "🔧",
            "Customization"            => "🎨",
            "Security & Privacy"       => "🛡",
            _                          => "📦"
        };

        // Acts on the tiles in the current category/search view only (Clear Selection clears everything).
        private void setAllInView(bool check)
        {
            if (_settingsOpen) return;   // the grid isn't on screen
            bulkSelect(() => { foreach (var tile in _appGrid.Controls.OfType<appTile>()) tile.isChecked = check; });
        }

        // Each tile change recounts everything and redraws the taskbar badge, so for many
        // tiles at once hold that back and do it a single time at the end.
        private void bulkSelect(Action change)
        {
            _bulkSelecting = true;
            try { change(); }
            finally { _bulkSelecting = false; }
            updateSelectionCount();
        }
    }
}

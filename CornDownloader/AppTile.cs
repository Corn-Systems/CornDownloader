using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CornSystems;

namespace CornDownloader
{
    // One catalog entry in the grid: checkbox-style tile with version picker,
    // per-app log drawer, installed / update badges and a right-click menu.
    public class appTile : Panel
    {
        private bool   _checked;
        private bool   _isInstalled;
        private bool   _logExpanded;
        private bool   _forceReinstall;

        private readonly appEntry   _app;
        private readonly downloadManager _dm;

        // Sub-controls
        private readonly Label       _statusDot;
        private readonly ProgressBar _progressBar;
        private readonly Label       _updateBadge;
        private readonly ComboBox    _versionPicker;
        private readonly Button      _versionToggle;
        private          bool        _hasLog;           // log button shown; status text moves right of it
        private          bool        _versionsLoaded;   // winget list fetched (a pinned pack adds one item first)
        private readonly RichTextBox _tileLog;
        private readonly Panel       _logDrawer;
        private readonly Button      _logToggleBtn;
        private readonly DpiLayout   _dpi = new();

        private const int baseHeight     = 125;   // collapsed tile height (logical px)
        private const int logHeight      = 90;    // log drawer height (logical px)
        private const int versionOffset  = 22;    // extra height when version picker visible

        public event EventHandler checkedChanged;
        public event EventHandler uninstallRequested;   // mainForm confirms and runs it

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool isChecked
        {
            get => _checked;
            set
            {
                if (value && (_app.isBundled || !_app.hasInstallMethod || (_isInstalled && !_forceReinstall))) return;
                bool changed = _checked != value;
                _checked = value;
                if (!value) _forceReinstall = _app.forceReinstall = false;
                BackColor = !value ? theme.card : _forceReinstall ? Color.FromArgb(20, theme.meteor) : theme.surface2;
                Invalidate();
                if (changed) checkedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public appTile(appEntry app, downloadManager dm, ToolTip sharedTip)
        {
            _app = app;
            _dm  = dm;

            // Width first: the anchored version toggle / picker compute their anchor
            // distances from the tile size at the moment their bounds are set.
            _dpi.Add(() =>
            {
                Size   = new Size(Dpi.S(230), Dpi.S(baseHeight));
                Margin = new Padding(Dpi.S(6));
            });
            BackColor = theme.card;
            Cursor    = _app.hasInstallMethod ? Cursors.Hand : Cursors.No;
            DoubleBuffered = true;   // hover / check repaint used to flicker the border

            // ── Border + checkmark paint ──────────────────────────────────────
            this.Paint += (s, e) =>
            {
                var g = e.Graphics;
                bool installed = _isInstalled && !_forceReinstall;
                Color mark = _forceReinstall ? theme.meteor : theme.accent;
                using (var pen = new Pen(_checked && !installed ? mark : theme.border, installed ? 1f : 1.5f))
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

                if (installed)
                {
                    using var b = new SolidBrush(Color.FromArgb(60, theme.success));
                    g.FillRectangle(b, 1, 1, Width - 2, Dpi.S(3));
                }
                else if (_checked)
                {
                    using var brush = new SolidBrush(mark);
                    g.FillRectangle(brush, Width - Dpi.S(22), Dpi.S(6), Dpi.S(16), Dpi.S(16));
                    using var tickPen = new Pen(theme.accentText, 2f);
                    g.DrawLines(tickPen, new[]
                    {
                        new Point(Width - Dpi.S(19), Dpi.S(14)),
                        new Point(Width - Dpi.S(15), Dpi.S(18)),
                        new Point(Width - Dpi.S(9),  Dpi.S(9))
                    });
                }
            };

            // ── Labels ────────────────────────────────────────────────────────
            static Label makeLabel(string text, Color fore, bool autoSize = false) => new Label
            {
                Text = text, ForeColor = fore, BackColor = Color.Transparent,
                AutoSize = autoSize, AutoEllipsis = !autoSize, UseMnemonic = false
            };
            var iconLbl = makeLabel(app.iconChar, theme.textPri);
            iconLbl.TextAlign    = ContentAlignment.MiddleCenter;
            iconLbl.AutoEllipsis = false;
            var nameLbl = makeLabel(app.name, theme.textPri);
            var descLbl = makeLabel(app.description, theme.textDim);
            _dpi.Add(() =>
            {
                iconLbl.Font = theme.f(theme.emojiFont, 15f);
                iconLbl.SetBounds(Dpi.S(8), Dpi.S(8), Dpi.S(34), Dpi.S(34));
                nameLbl.Font = theme.f(theme.monoFont, 9f, FontStyle.Bold);
                nameLbl.SetBounds(Dpi.S(48), Dpi.S(6), Dpi.S(152), Dpi.S(34));
                descLbl.Font = theme.f(theme.uiFont, 7f);
                descLbl.SetBounds(Dpi.S(10), Dpi.S(72), Dpi.S(210), Dpi.S(28));
            });

            // ── Badges and status ─────────────────────────────────────────────
            var (method, methodColor, methodTip) =
                app.isBundled ? ("bundled", theme.textSec,    $"bundled with: {app.isBundledWith}") :
                app.hasWinget ? ("winget",  theme.accent,   $"winget: {app.wingetId}") :
                app.hasDirect ? ("direct",  theme.textDim, "direct download") :
                                ("⚠ no install", theme.meteor, "⚠ no install method configured yet");
            var methodBadge = makeLabel(method, methodColor, autoSize: true);
            methodBadge.Paint += (s, e) =>
            {
                using var pen = new Pen(theme.border2, 1);
                e.Graphics.DrawRectangle(pen, 0, 0, methodBadge.Width - 1, methodBadge.Height - 1);
            };

            var catBadge  = makeLabel(mainForm.categoryLabel(app.category), theme.textSec, autoSize: true);
            _statusDot    = makeLabel("", theme.textPri, autoSize: true);
            _updateBadge  = makeLabel("⬆ update available", theme.meteor, autoSize: true);
            _updateBadge.Visible = false;
            _progressBar  = new ProgressBar { Style = ProgressBarStyle.Continuous, Visible = false };
            _dpi.Add(() =>
            {
                methodBadge.Font     = theme.f(theme.monoFont, 7f);
                methodBadge.Padding  = new Padding(Dpi.S(2), Dpi.S(1), Dpi.S(2), Dpi.S(1));
                methodBadge.Location = new Point(Dpi.S(10), Dpi.S(50));
                catBadge.Font        = theme.f(theme.monoFont, 7f);
                catBadge.Location    = new Point(Dpi.S(10) + methodBadge.PreferredWidth + Dpi.S(6), Dpi.S(52));
                _statusDot.Font      = theme.f(theme.monoFont, 7f);
                placeStatusText();
                _progressBar.SetBounds(Dpi.S(10), Dpi.S(118), Width - Dpi.S(20), Dpi.S(4));
                _updateBadge.Font     = theme.f(theme.monoFont, 7f);
                _updateBadge.Location = new Point(Dpi.S(10), Dpi.S(104));
            });

            // ── Version picker (winget only) ──────────────────────────────────
            if (app.hasWinget)
            {
                _versionToggle = uiHelpers.flatButton("ver ▾", Color.Transparent, theme.textSec, theme.border2);
                _versionToggle.Click += onVersionToggleClicked;

                _versionPicker = new ComboBox
                {
                    DropDownStyle  = ComboBoxStyle.DropDownList,
                    BackColor      = theme.bg,
                    ForeColor      = theme.accent,
                    FlatStyle      = FlatStyle.Flat,
                    Visible        = false
                };
                // Positioned explicitly (tile width is fixed) rather than anchored, so a
                // DPI re-layout can't leave stale anchor distances behind.
                _dpi.Add(() =>
                {
                    _versionToggle.Font = theme.f(theme.monoFont, 7f);
                    _versionToggle.SetBounds(Width - Dpi.S(52), Dpi.S(48), Dpi.S(46), Dpi.S(20));
                    _versionPicker.Font = theme.f(theme.monoFont, 7f);
                    _versionPicker.SetBounds(Dpi.S(10), Dpi.S(baseHeight - 2), Width - Dpi.S(20), Dpi.S(20));
                });
                _versionPicker.Items.Add("latest (default)");
                if (!string.IsNullOrEmpty(app.pinnedVersion))
                    _versionPicker.Items.Add(app.pinnedVersion);
                _versionPicker.SelectedIndex = 0;

                _versionPicker.SelectedIndexChanged += (s, e) =>
                {
                    int idx = _versionPicker.SelectedIndex;
                    if (idx < 0) return;   // Items.Clear() while reloading the list
                    _app.pinnedVersion = idx == 0 ? null : _versionPicker.Items[idx].ToString();
                    refreshVersionToggle();
                };
            }

            // ── Per-app log drawer ────────────────────────────────────────────
            _logToggleBtn = uiHelpers.flatButton("log ▸", Color.Transparent, theme.textSec);
            _logToggleBtn.Visible = false;   // shown once there's log output
            _logToggleBtn.Click += onLogToggleClicked;

            // Note: no Visible=false here — a docked child that starts hidden stays hidden
            // after its drawer is shown, which is why the per-app log used to open empty.
            _tileLog = new darkRichTextBox
            {
                BackColor   = theme.bg,
                ForeColor   = Color.FromArgb(100, theme.accent),   // dim gold
                BorderStyle = BorderStyle.None,
                ReadOnly    = true,
                ScrollBars  = RichTextBoxScrollBars.Vertical,
                DetectUrls  = false,
                Dock        = DockStyle.Fill
            };

            _logDrawer = new Panel
            {
                BackColor = theme.drawer,
                Visible   = false
            };
            _dpi.Add(() =>
            {
                _logToggleBtn.Font = theme.f(theme.monoFont, 7f);
                _logToggleBtn.SetBounds(Dpi.S(8), Dpi.S(101), Dpi.S(48), Dpi.S(17));
                _tileLog.Font      = theme.f(theme.monoFont, 7f);
                _logDrawer.Padding = new Padding(Dpi.S(4), Dpi.S(3), Dpi.S(2), Dpi.S(2));
                _logDrawer.SetBounds(0, Dpi.S(baseHeight), Width, Dpi.S(logHeight));
            });
            // Top border on drawer
            _logDrawer.Paint += (s, e) =>
            {
                using var pen = new Pen(theme.border, 1);
                e.Graphics.DrawLine(pen, 0, 0, _logDrawer.Width, 0);
            };
            _logDrawer.Controls.Add(_tileLog);

            // ── Assemble ──────────────────────────────────────────────────────
            var surface = new Control[] { iconLbl, nameLbl, descLbl, methodBadge, catBadge, _statusDot, _updateBadge };
            Controls.AddRange(surface);
            Controls.AddRange(new Control[] { _progressBar, _logToggleBtn, _logDrawer });
            if (app.hasWinget) Controls.AddRange(new Control[] { _versionToggle, _versionPicker });

            // ── Click-to-toggle, hover and tooltip, on the tile and its labels ──
            // (the setter refuses bundled and already-installed apps)
            // Click fires for every mouse button; the right one only opens the menu.
            void toggle(object s, EventArgs e) { if (e is MouseEventArgs { Button: MouseButtons.Left }) isChecked = !_checked; }

            // Moving onto a child label raises MouseLeave on the tile, which used to flash the
            // hover colour off and on. Only drop it when the cursor really left.
            void hoverOn(object s, EventArgs e) { if (!_checked) BackColor = theme.cardHover; }
            void hoverOff(object s, EventArgs e)
            {
                if (_checked || IsDisposed || ClientRectangle.Contains(PointToClient(Cursor.Position))) return;
                BackColor = theme.card;
            }
            string tipText = $"{app.description}\n\n{methodTip}";
            foreach (var c in surface.Append(this))
            {
                c.Click      += toggle;
                c.MouseEnter += hoverOn;
                c.MouseLeave += hoverOff;
                sharedTip.SetToolTip(c, tipText);
            }

            // ── Right-click context menu ──────────────────────────────────────
            var cms = new ContextMenuStrip();
            cms.Opening += (s, e) =>
            {
                cms.Items.Clear();
                buildMenu(cms.Items);
                e.Cancel = false;   // WinForms cancels by default because the menu was empty before this ran
            };
            Disposed    += (s, e) => cms.Dispose();
            ContextMenuStrip = cms;
        }

        private void buildMenu(ToolStripItemCollection items)
        {
            if (_app.isBundled) { items.Add($"Bundled with {_app.isBundledWith}").Enabled = false; return; }

            if (!_isInstalled)
                items.Add(_checked ? "Deselect" : "Select", null, (s, e) => isChecked = !_checked);
            else
            {
                if (_forceReinstall && _checked)
                    items.Add("Cancel Reinstall", null, (s, e) => isChecked = false);
                else
                    items.Add("Force Reinstall / Repair", null, (s, e) =>
                    {
                        _forceReinstall = _app.forceReinstall = true;
                        isChecked = true;
                    });
                if (_app.hasWinget)
                    items.Add("Uninstall...", null, (s, e) => uninstallRequested?.Invoke(this, EventArgs.Empty)).ForeColor = theme.danger;
            }

            if (!_app.hasWinget) return;
            string pin = string.IsNullOrEmpty(_app.pinnedVersion) ? "" : $" --version \"{_app.pinnedVersion}\"";
            items.Add(new ToolStripSeparator());
            items.Add($"Copy winget id  ({_app.wingetId})", null, (s, e) => copyText(_app.wingetId));
            items.Add("Copy install command", null, (s, e) => copyText($"winget install --id {_app.wingetId} --exact{pin}"));
        }

        private static void copyText(string text)
        {
            try { Clipboard.SetText(text); }
            catch (Exception ex) { sessionLog.write("CLIPBOARD", ex); }
        }

        // ── Version picker toggle ─────────────────────────────────────────────
        private async void onVersionToggleClicked(object sender, EventArgs e)
        {
            if (_versionPicker == null) return;

            bool show = !_versionPicker.Visible;

            if (show && !_versionsLoaded)
            {
                // Lazy-load versions from winget on first open
                _versionToggle.Text    = "...";
                _versionToggle.Enabled = false;
                var versions = await _dm.getAvailableVersionsAsync(_app);   // never throws
                if (IsDisposed) return;
                _versionsLoaded = versions.Count > 0;   // empty = winget slow/offline, try again next open
                string pinned = _app.pinnedVersion;
                _versionPicker.Items.Clear();
                _versionPicker.Items.Add("latest (default)");
                _versionPicker.Items.AddRange(versions.ToArray());
                // Keep a pin from a pack even when winget doesn't list it, so opening the
                // picker never silently unpins the app.
                if (!string.IsNullOrEmpty(pinned) && !_versionPicker.Items.Contains(pinned))
                    _versionPicker.Items.Add(pinned);
                _versionPicker.SelectedIndex = string.IsNullOrEmpty(pinned) ? 0 : _versionPicker.Items.IndexOf(pinned);
                _versionToggle.Enabled = true;
                refreshVersionToggle();
            }

            _versionPicker.Visible = show;
            relayout();
        }

        private void refreshVersionToggle()
        {
            bool pinned = _app.pinnedVersion != null;
            _versionToggle.ForeColor = pinned ? theme.accent : theme.textSec;
            _versionToggle.Text      = pinned ? $"v{_app.pinnedVersion.Split('.')[0]}▾" : "ver ▾";
        }

        // Tile height = base + version picker row (if open) + log drawer (if open).
        private void relayout()
        {
            int verH = _versionPicker is { Visible: true } ? Dpi.S(versionOffset) : 0;
            Height = Dpi.S(baseHeight) + verH + (_logExpanded ? Dpi.S(logHeight) : 0);
            _logDrawer.Location = new Point(0, Dpi.S(baseHeight) + verH);
        }

        // The status text shares its row with the log button once there is log output.
        private void placeStatusText() =>
            _statusDot.Location = new Point(Dpi.S(_hasLog ? 60 : 10), Dpi.S(104));

        private void showStatus(string text, Color color)
        {
            _statusDot.Text      = text;
            _statusDot.ForeColor = color;
            _statusDot.Visible   = true;
            _updateBadge.Visible = false;
        }

        // Called by mainForm after the window moves to a monitor with a different DPI.
        public void applyDpi()
        {
            SuspendLayout();
            try   { _dpi.Reapply(); relayout(); }
            finally { ResumeLayout(true); }
            Invalidate(true);
        }

        // ── Per-app log toggle ────────────────────────────────────────────────
        private void onLogToggleClicked(object sender, EventArgs e)
        {
            _logExpanded = !_logExpanded;
            _logDrawer.Visible = _logExpanded;
            _logToggleBtn.Text = _logExpanded ? "log ▾" : "log ▸";
            relayout();
        }

        // ── Public API ────────────────────────────────────────────────────────

        // Appends a line to this tile's own log and shows its toggle. UI thread only.
        public void appendLog(string msg)
        {
            if (string.IsNullOrWhiteSpace(msg)) return;
            _tileLog.AppendText(msg + "\n");
            _tileLog.ScrollToCaret();
            if (!_hasLog)
            {
                _hasLog = true;
                _logToggleBtn.Visible = true;
                _updateBadge.Visible  = false;
                _statusDot.Visible    = true;
                placeStatusText();
            }
        }

        public void setStatus(installStatus status)
        {
            switch (status)
            {
                case installStatus.success: finished("✔ Done",    theme.success); isChecked = false; break;
                case installStatus.failed:  finished("✘ Failed",  theme.danger); break;
                case installStatus.skipped: finished("⊘ Skipped", theme.textSec);  break;
                default:                    showStatus("⏳ Installing...", theme.warning); break;
            }

            void finished(string text, Color color)
            {
                _logToggleBtn.ForeColor = color;
                showNote(text, color);
            }
        }

        public void setProgress(int percent)
        {
            _progressBar.Visible = percent < 100;
            if (percent >= 100) return;
            _progressBar.Value = percent;
            showStatus($"⏳ {percent}%", theme.warning);
        }

        // Free-form line in the status row (uninstall progress / result).
        public void showNote(string text, Color color)
        {
            showStatus(text, color);
            _progressBar.Visible = false;
        }

        public void setInstalled(bool installed)
        {
            bool changed = _isInstalled != installed;
            _isInstalled = installed;
            if (!changed && !installed) return;   // never was installed: leave the tile as it is

            _forceReinstall = _app.forceReinstall = false;
            if (installed) _checked = false;
            showStatus(installed ? "✔ Installed" : "", theme.success);
            BackColor = theme.card;
            Invalidate();
        }

        public void setHasUpdate(bool hasUpdate)
        {
            // Status text and update badge share one spot. Once an install / update has run on
            // this tile, its result stays up rather than being replaced by the badge.
            bool showBadge = hasUpdate && !_hasLog;
            _updateBadge.Visible = showBadge;
            _statusDot.Visible   = !showBadge;
        }

        // Reflects a version pinned by a pack in the picker.
        public void setPinnedVersion(string version)
        {
            if (_versionPicker == null) return;
            int idx = 0;   // latest
            if (!string.IsNullOrEmpty(version))
            {
                idx = _versionPicker.Items.IndexOf(version);
                if (idx < 0) idx = _versionPicker.Items.Add(version);
            }
            _versionPicker.SelectedIndex = idx;
            refreshVersionToggle();
        }
    }

    // Category divider inside the app grid: 2px accent bar, label, then a hairline rule.
    public class sectionHeader : Panel
    {
        public sectionHeader(string title, string emoji)
        {
            Height    = Dpi.S(48);
            Margin    = new Padding(Dpi.S(6), Dpi.S(18), Dpi.S(6), Dpi.S(4));
            BackColor = Color.Transparent;

            Control lastParent = null;
            // Parent padding too — otherwise the header is wider than the grid's display area
            // and the FlowLayoutPanel grows a horizontal scrollbar.
            int fitWidth() => Math.Max(Dpi.S(100), lastParent.ClientSize.Width - lastParent.Padding.Horizontal - Margin.Horizontal);
            EventHandler syncHandler = (ps, pe) =>
            {
                if (lastParent != null && !IsDisposed) Width = fitWidth();
            };
            this.ParentChanged += (s, e) =>
            {
                if (lastParent != null) lastParent.ClientSizeChanged -= syncHandler;
                lastParent = Parent;
                if (lastParent != null)
                {
                    Width = fitWidth();
                    lastParent.ClientSizeChanged += syncHandler;
                }
            };
            // Headers are disposed on every re-filter; unhook so the grid doesn't keep them alive.
            this.Disposed += (s, e) => { if (lastParent != null) lastParent.ClientSizeChanged -= syncHandler; };

            var bar = new Panel
            {
                BackColor = theme.accent,
                Size      = new Size(Dpi.S(2), Dpi.S(22)),
                Location  = new Point(Dpi.S(4), Dpi.S(13))
            };

            var lbl = new Label
            {
                Text      = $"{emoji}  {title.ToUpperInvariant()}",
                Font      = theme.f(theme.monoFont, 8.5f, FontStyle.Bold),
                UseMnemonic = false,
                ForeColor = theme.accent,
                AutoSize  = true,
                Location  = new Point(Dpi.S(12), Dpi.S(14)),
                BackColor = Color.Transparent
            };

            this.Paint += (s, e) =>
            {
                int lineY = Height / 2 + 2;
                using var pen = new Pen(theme.border, 1);
                e.Graphics.DrawLine(pen, lbl.Right + Dpi.S(14), lineY, Width - Dpi.S(20), lineY);
            };

            Controls.AddRange(new Control[] { bar, lbl });
        }
    }
}

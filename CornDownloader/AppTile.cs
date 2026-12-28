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
    public class AppTile : Panel
    {
        private bool   _checked;
        private bool   _isInstalled;
        private bool   _logExpanded;
        private bool   _forceReinstall;

        private readonly AppEntry   _app;
        private readonly DownloadManager _dm;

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

        private const int BASE_HEIGHT     = 125;   // collapsed tile height (logical px)
        private const int LOG_HEIGHT      = 90;    // log drawer height (logical px)
        private const int VERSION_OFFSET  = 22;    // extra height when version picker visible

        public event EventHandler CheckedChanged;
        public event EventHandler UninstallRequested;   // MainForm confirms and runs it

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsChecked
        {
            get => _checked;
            set
            {
                if (value && (_app.IsBundled || !_app.HasInstallMethod || (_isInstalled && !_forceReinstall))) return;
                bool changed = _checked != value;
                _checked = value;
                if (!value) _forceReinstall = _app.ForceReinstall = false;
                BackColor = !value ? Theme.CARD : _forceReinstall ? Color.FromArgb(20, Theme.METEOR) : Theme.SURFACE2;
                Invalidate();
                if (changed) CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public AppTile(AppEntry app, DownloadManager dm, ToolTip sharedTip)
        {
            _app = app;
            _dm  = dm;

            // Width first: the anchored version toggle / picker compute their anchor
            // distances from the tile size at the moment their bounds are set.
            _dpi.Add(() =>
            {
                Size   = new Size(Dpi.S(230), Dpi.S(BASE_HEIGHT));
                Margin = new Padding(Dpi.S(6));
            });
            BackColor = Theme.CARD;
            Cursor    = _app.HasInstallMethod ? Cursors.Hand : Cursors.No;
            DoubleBuffered = true;   // hover / check repaint used to flicker the border

            // ── Border + checkmark paint ──────────────────────────────────────
            this.Paint += (s, e) =>
            {
                var g = e.Graphics;
                bool installed = _isInstalled && !_forceReinstall;
                Color mark = _forceReinstall ? Theme.METEOR : Theme.ACCENT;
                using (var pen = new Pen(_checked && !installed ? mark : Theme.BORDER, installed ? 1f : 1.5f))
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

                if (installed)
                {
                    using var b = new SolidBrush(Color.FromArgb(60, Theme.SUCCESS));
                    g.FillRectangle(b, 1, 1, Width - 2, Dpi.S(3));
                }
                else if (_checked)
                {
                    using var brush = new SolidBrush(mark);
                    g.FillRectangle(brush, Width - Dpi.S(22), Dpi.S(6), Dpi.S(16), Dpi.S(16));
                    using var tickPen = new Pen(Theme.ACCENT_TEXT, 2f);
                    g.DrawLines(tickPen, new[]
                    {
                        new Point(Width - Dpi.S(19), Dpi.S(14)),
                        new Point(Width - Dpi.S(15), Dpi.S(18)),
                        new Point(Width - Dpi.S(9),  Dpi.S(9))
                    });
                }
            };

            // ── Labels ────────────────────────────────────────────────────────
            static Label MakeLabel(string text, Color fore, bool autoSize = false) => new Label
            {
                Text = text, ForeColor = fore, BackColor = Color.Transparent,
                AutoSize = autoSize, AutoEllipsis = !autoSize, UseMnemonic = false
            };
            var iconLbl = MakeLabel(app.IconChar, Theme.TEXT_PRI);
            iconLbl.TextAlign    = ContentAlignment.MiddleCenter;
            iconLbl.AutoEllipsis = false;
            var nameLbl = MakeLabel(app.Name, Theme.TEXT_PRI);
            var descLbl = MakeLabel(app.Description, Theme.TEXT_SEC);
            _dpi.Add(() =>
            {
                iconLbl.Font = Theme.Font(Theme.EmojiFont, 15f);
                iconLbl.SetBounds(Dpi.S(8), Dpi.S(8), Dpi.S(34), Dpi.S(34));
                nameLbl.Font = Theme.Font(Theme.MonoFont, 9f, FontStyle.Bold);
                nameLbl.SetBounds(Dpi.S(48), Dpi.S(6), Dpi.S(152), Dpi.S(34));
                descLbl.Font = Theme.Font(Theme.UiFont, 7f);
                descLbl.SetBounds(Dpi.S(10), Dpi.S(72), Dpi.S(210), Dpi.S(28));
            });

            // ── Badges and status ─────────────────────────────────────────────
            var (method, methodColor, methodTip) =
                app.IsBundled ? ("bundled", Theme.MUTED,    $"bundled with: {app.IsBundledWith}") :
                app.HasWinget ? ("winget",  Theme.ACCENT,   $"winget: {app.WingetId}") :
                app.HasDirect ? ("direct",  Theme.TEXT_SEC, "direct download") :
                                ("⚠ no install", Theme.METEOR, "⚠ no install method configured yet");
            var methodBadge = MakeLabel(method, methodColor, autoSize: true);
            methodBadge.Paint += (s, e) =>
            {
                using var pen = new Pen(Theme.BORDER2, 1);
                e.Graphics.DrawRectangle(pen, 0, 0, methodBadge.Width - 1, methodBadge.Height - 1);
            };

            var catBadge  = MakeLabel(MainForm.CategoryLabel(app.Category), Theme.MUTED, autoSize: true);
            _statusDot    = MakeLabel("", Theme.TEXT_PRI, autoSize: true);
            _updateBadge  = MakeLabel("⬆ update available", Theme.METEOR, autoSize: true);
            _updateBadge.Visible = false;
            _progressBar  = new ProgressBar { Style = ProgressBarStyle.Continuous, Visible = false };
            _dpi.Add(() =>
            {
                methodBadge.Font     = Theme.Font(Theme.MonoFont, 7f);
                methodBadge.Padding  = new Padding(Dpi.S(2), Dpi.S(1), Dpi.S(2), Dpi.S(1));
                methodBadge.Location = new Point(Dpi.S(10), Dpi.S(50));
                catBadge.Font        = Theme.Font(Theme.MonoFont, 7f);
                catBadge.Location    = new Point(Dpi.S(10) + methodBadge.PreferredWidth + Dpi.S(6), Dpi.S(52));
                _statusDot.Font      = Theme.Font(Theme.MonoFont, 7f);
                PlaceStatusText();
                _progressBar.SetBounds(Dpi.S(10), Dpi.S(118), Width - Dpi.S(20), Dpi.S(4));
                _updateBadge.Font     = Theme.Font(Theme.MonoFont, 7f);
                _updateBadge.Location = new Point(Dpi.S(10), Dpi.S(104));
            });

            // ── Version picker (winget only) ──────────────────────────────────
            if (app.HasWinget)
            {
                _versionToggle = Theme.FlatButton("ver ▾", Color.Transparent, Theme.MUTED, Theme.BORDER2);
                _versionToggle.Click += OnVersionToggleClicked;

                _versionPicker = new ComboBox
                {
                    DropDownStyle  = ComboBoxStyle.DropDownList,
                    BackColor      = Theme.BG,
                    ForeColor      = Theme.ACCENT,
                    FlatStyle      = FlatStyle.Flat,
                    Visible        = false
                };
                // Positioned explicitly (tile width is fixed) rather than anchored, so a
                // DPI re-layout can't leave stale anchor distances behind.
                _dpi.Add(() =>
                {
                    _versionToggle.Font = Theme.Font(Theme.MonoFont, 7f);
                    _versionToggle.SetBounds(Width - Dpi.S(52), Dpi.S(48), Dpi.S(46), Dpi.S(20));
                    _versionPicker.Font = Theme.Font(Theme.MonoFont, 7f);
                    _versionPicker.SetBounds(Dpi.S(10), Dpi.S(BASE_HEIGHT - 2), Width - Dpi.S(20), Dpi.S(20));
                });
                _versionPicker.Items.Add("latest (default)");
                if (!string.IsNullOrEmpty(app.PinnedVersion))
                    _versionPicker.Items.Add(app.PinnedVersion);
                _versionPicker.SelectedIndex = 0;

                _versionPicker.SelectedIndexChanged += (s, e) =>
                {
                    int idx = _versionPicker.SelectedIndex;
                    if (idx < 0) return;   // Items.Clear() while reloading the list
                    _app.PinnedVersion = idx == 0 ? null : _versionPicker.Items[idx].ToString();
                    RefreshVersionToggle();
                };
            }

            // ── Per-app log drawer ────────────────────────────────────────────
            _logToggleBtn = Theme.FlatButton("log ▸", Color.Transparent, Theme.MUTED);
            _logToggleBtn.Visible = false;   // shown once there's log output
            _logToggleBtn.Click += OnLogToggleClicked;

            // Note: no Visible=false here — a docked child that starts hidden stays hidden
            // after its drawer is shown, which is why the per-app log used to open empty.
            _tileLog = new RichTextBox
            {
                BackColor   = Theme.BG,
                ForeColor   = Color.FromArgb(100, Theme.ACCENT),   // dim gold
                BorderStyle = BorderStyle.None,
                ReadOnly    = true,
                ScrollBars  = RichTextBoxScrollBars.Vertical,
                DetectUrls  = false,
                Dock        = DockStyle.Fill
            };

            _logDrawer = new Panel
            {
                BackColor = Theme.DRAWER,
                Visible   = false
            };
            _dpi.Add(() =>
            {
                _logToggleBtn.Font = Theme.Font(Theme.MonoFont, 7f);
                _logToggleBtn.SetBounds(Dpi.S(8), Dpi.S(101), Dpi.S(48), Dpi.S(17));
                _tileLog.Font      = Theme.Font(Theme.MonoFont, 7f);
                _logDrawer.Padding = new Padding(Dpi.S(4), Dpi.S(3), Dpi.S(2), Dpi.S(2));
                _logDrawer.SetBounds(0, Dpi.S(BASE_HEIGHT), Width, Dpi.S(LOG_HEIGHT));
            });
            // Top border on drawer
            _logDrawer.Paint += (s, e) =>
            {
                using var pen = new Pen(Theme.BORDER, 1);
                e.Graphics.DrawLine(pen, 0, 0, _logDrawer.Width, 0);
            };
            _logDrawer.Controls.Add(_tileLog);

            // ── Assemble ──────────────────────────────────────────────────────
            var surface = new Control[] { iconLbl, nameLbl, descLbl, methodBadge, catBadge, _statusDot, _updateBadge };
            Controls.AddRange(surface);
            Controls.AddRange(new Control[] { _progressBar, _logToggleBtn, _logDrawer });
            if (app.HasWinget) Controls.AddRange(new Control[] { _versionToggle, _versionPicker });

            // ── Click-to-toggle, hover and tooltip, on the tile and its labels ──
            // (the setter refuses bundled and already-installed apps)
            // Click fires for every mouse button; the right one only opens the menu.
            void Toggle(object s, EventArgs e) { if (e is MouseEventArgs { Button: MouseButtons.Left }) IsChecked = !_checked; }

            // Moving onto a child label raises MouseLeave on the tile, which used to flash the
            // hover colour off and on. Only drop it when the cursor really left.
            void HoverOn(object s, EventArgs e) { if (!_checked) BackColor = Theme.CARD_HOVER; }
            void HoverOff(object s, EventArgs e)
            {
                if (_checked || IsDisposed || ClientRectangle.Contains(PointToClient(Cursor.Position))) return;
                BackColor = Theme.CARD;
            }
            string tipText = $"{app.Description}\n\n{methodTip}";
            foreach (var c in surface.Append(this))
            {
                c.Click      += Toggle;
                c.MouseEnter += HoverOn;
                c.MouseLeave += HoverOff;
                sharedTip.SetToolTip(c, tipText);
            }

            // ── Right-click context menu ──────────────────────────────────────
            var cms = new ContextMenuStrip();
            cms.Opening += (s, e) =>
            {
                cms.Items.Clear();
                BuildMenu(cms.Items);
                e.Cancel = false;   // WinForms cancels by default because the menu was empty before this ran
            };
            Disposed    += (s, e) => cms.Dispose();
            ContextMenuStrip = cms;
        }

        private void BuildMenu(ToolStripItemCollection items)
        {
            if (_app.IsBundled) { items.Add($"Bundled with {_app.IsBundledWith}").Enabled = false; return; }

            if (!_isInstalled)
                items.Add(_checked ? "Deselect" : "Select", null, (s, e) => IsChecked = !_checked);
            else
            {
                if (_forceReinstall && _checked)
                    items.Add("Cancel Reinstall", null, (s, e) => IsChecked = false);
                else
                    items.Add("Force Reinstall / Repair", null, (s, e) =>
                    {
                        _forceReinstall = _app.ForceReinstall = true;
                        IsChecked = true;
                    });
                if (_app.HasWinget)
                    items.Add("Uninstall...", null, (s, e) => UninstallRequested?.Invoke(this, EventArgs.Empty)).ForeColor = Theme.DANGER;
            }

            if (!_app.HasWinget) return;
            string pin = string.IsNullOrEmpty(_app.PinnedVersion) ? "" : $" --version \"{_app.PinnedVersion}\"";
            items.Add(new ToolStripSeparator());
            items.Add($"Copy winget id  ({_app.WingetId})", null, (s, e) => CopyText(_app.WingetId));
            items.Add("Copy install command", null, (s, e) => CopyText($"winget install --id {_app.WingetId} --exact{pin}"));
        }

        private static void CopyText(string text)
        {
            try { Clipboard.SetText(text); }
            catch (Exception ex) { SessionLog.Write("CLIPBOARD", ex); }
        }

        // ── Version picker toggle ─────────────────────────────────────────────
        private async void OnVersionToggleClicked(object sender, EventArgs e)
        {
            if (_versionPicker == null) return;

            bool show = !_versionPicker.Visible;

            if (show && !_versionsLoaded)
            {
                // Lazy-load versions from winget on first open
                _versionToggle.Text    = "...";
                _versionToggle.Enabled = false;
                var versions = await _dm.GetAvailableVersionsAsync(_app);   // never throws
                if (IsDisposed) return;
                _versionsLoaded = versions.Count > 0;   // empty = winget slow/offline, try again next open
                string pinned = _app.PinnedVersion;
                _versionPicker.Items.Clear();
                _versionPicker.Items.Add("latest (default)");
                _versionPicker.Items.AddRange(versions.ToArray());
                // Keep a pin from a pack even when winget doesn't list it, so opening the
                // picker never silently unpins the app.
                if (!string.IsNullOrEmpty(pinned) && !_versionPicker.Items.Contains(pinned))
                    _versionPicker.Items.Add(pinned);
                _versionPicker.SelectedIndex = string.IsNullOrEmpty(pinned) ? 0 : _versionPicker.Items.IndexOf(pinned);
                _versionToggle.Enabled = true;
                RefreshVersionToggle();
            }

            _versionPicker.Visible = show;
            Relayout();
        }

        private void RefreshVersionToggle()
        {
            bool pinned = _app.PinnedVersion != null;
            _versionToggle.ForeColor = pinned ? Theme.ACCENT : Theme.MUTED;
            _versionToggle.Text      = pinned ? $"v{_app.PinnedVersion.Split('.')[0]}▾" : "ver ▾";
        }

        // Tile height = base + version picker row (if open) + log drawer (if open).
        private void Relayout()
        {
            int verH = _versionPicker is { Visible: true } ? Dpi.S(VERSION_OFFSET) : 0;
            Height = Dpi.S(BASE_HEIGHT) + verH + (_logExpanded ? Dpi.S(LOG_HEIGHT) : 0);
            _logDrawer.Location = new Point(0, Dpi.S(BASE_HEIGHT) + verH);
        }

        // The status text shares its row with the log button once there is log output.
        private void PlaceStatusText() =>
            _statusDot.Location = new Point(Dpi.S(_hasLog ? 60 : 10), Dpi.S(104));

        private void ShowStatus(string text, Color color)
        {
            _statusDot.Text      = text;
            _statusDot.ForeColor = color;
            _statusDot.Visible   = true;
            _updateBadge.Visible = false;
        }

        // Called by MainForm after the window moves to a monitor with a different DPI.
        public void ApplyDpi()
        {
            SuspendLayout();
            try   { _dpi.Reapply(); Relayout(); }
            finally { ResumeLayout(true); }
            Invalidate(true);
        }

        // ── Per-app log toggle ────────────────────────────────────────────────
        private void OnLogToggleClicked(object sender, EventArgs e)
        {
            _logExpanded = !_logExpanded;
            _logDrawer.Visible = _logExpanded;
            _logToggleBtn.Text = _logExpanded ? "log ▾" : "log ▸";
            Relayout();
        }

        // ── Public API ────────────────────────────────────────────────────────

        // Appends a line to this tile's own log and shows its toggle. UI thread only.
        public void AppendLog(string msg)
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
                PlaceStatusText();
            }
        }

        public void SetStatus(InstallStatus status)
        {
            switch (status)
            {
                case InstallStatus.Success: Finished("✔ Done",    Theme.SUCCESS); IsChecked = false; break;
                case InstallStatus.Failed:  Finished("✘ Failed",  Theme.DANGER); break;
                case InstallStatus.Skipped: Finished("⊘ Skipped", Theme.MUTED);  break;
                default:                    ShowStatus("⏳ Installing...", Theme.WARNING); break;
            }

            void Finished(string text, Color color)
            {
                _logToggleBtn.ForeColor = color;
                ShowNote(text, color);
            }
        }

        public void SetProgress(int percent)
        {
            _progressBar.Visible = percent < 100;
            if (percent >= 100) return;
            _progressBar.Value = percent;
            ShowStatus($"⏳ {percent}%", Theme.WARNING);
        }

        // Free-form line in the status row (uninstall progress / result).
        public void ShowNote(string text, Color color)
        {
            ShowStatus(text, color);
            _progressBar.Visible = false;
        }

        public void SetInstalled(bool installed)
        {
            bool changed = _isInstalled != installed;
            _isInstalled = installed;
            if (!changed && !installed) return;   // never was installed: leave the tile as it is

            _forceReinstall = _app.ForceReinstall = false;
            if (installed) _checked = false;
            ShowStatus(installed ? "✔ Installed" : "", Theme.SUCCESS);
            BackColor = Theme.CARD;
            Invalidate();
        }

        public void SetHasUpdate(bool hasUpdate)
        {
            // Status text and update badge share one spot. Once an install / update has run on
            // this tile, its result stays up rather than being replaced by the badge.
            bool showBadge = hasUpdate && !_hasLog;
            _updateBadge.Visible = showBadge;
            _statusDot.Visible   = !showBadge;
        }

        // Reflects a version pinned by a pack in the picker.
        public void SetPinnedVersion(string version)
        {
            if (_versionPicker == null) return;
            int idx = 0;   // latest
            if (!string.IsNullOrEmpty(version))
            {
                idx = _versionPicker.Items.IndexOf(version);
                if (idx < 0) idx = _versionPicker.Items.Add(version);
            }
            _versionPicker.SelectedIndex = idx;
            RefreshVersionToggle();
        }
    }

    // Category divider inside the app grid: 2px accent bar, label, then a hairline rule.
    public class SectionHeader : Panel
    {
        public SectionHeader(string title, string emoji)
        {
            Height    = Dpi.S(48);
            Margin    = new Padding(Dpi.S(6), Dpi.S(18), Dpi.S(6), Dpi.S(4));
            BackColor = Color.Transparent;

            Control lastParent = null;
            // Parent padding too — otherwise the header is wider than the grid's display area
            // and the FlowLayoutPanel grows a horizontal scrollbar.
            int FitWidth() => Math.Max(Dpi.S(100), lastParent.ClientSize.Width - lastParent.Padding.Horizontal - Margin.Horizontal);
            EventHandler syncHandler = (ps, pe) =>
            {
                if (lastParent != null && !IsDisposed) Width = FitWidth();
            };
            this.ParentChanged += (s, e) =>
            {
                if (lastParent != null) lastParent.ClientSizeChanged -= syncHandler;
                lastParent = Parent;
                if (lastParent != null)
                {
                    Width = FitWidth();
                    lastParent.ClientSizeChanged += syncHandler;
                }
            };
            // Headers are disposed on every re-filter; unhook so the grid doesn't keep them alive.
            this.Disposed += (s, e) => { if (lastParent != null) lastParent.ClientSizeChanged -= syncHandler; };

            var bar = new Panel
            {
                BackColor = Theme.ACCENT,
                Size      = new Size(Dpi.S(2), Dpi.S(22)),
                Location  = new Point(Dpi.S(4), Dpi.S(13))
            };

            var lbl = new Label
            {
                Text      = $"{emoji}  {title.ToUpperInvariant()}",
                Font      = Theme.Font(Theme.MonoFont, 8.5f, FontStyle.Bold),
                UseMnemonic = false,
                ForeColor = Theme.ACCENT,
                AutoSize  = true,
                Location  = new Point(Dpi.S(12), Dpi.S(14)),
                BackColor = Color.Transparent
            };

            this.Paint += (s, e) =>
            {
                int lineY = Height / 2 + 2;
                using var pen = new Pen(Theme.BORDER, 1);
                e.Graphics.DrawLine(pen, lbl.Right + Dpi.S(14), lineY, Width - Dpi.S(20), lineY);
            };

            Controls.AddRange(new Control[] { bar, lbl });
        }
    }
}

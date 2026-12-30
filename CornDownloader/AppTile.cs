using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using CornSystems;

namespace CornDownloader
{
    // One catalog entry in the grid, drawn like win11op's tweakTile: icon, name, category badge,
    // description and a status at the right end of the badge's row. Also holds the version picker,
    // the per-app log drawer and a right-click menu.
    internal class appTile : Panel
    {
        private bool   _checked;
        private bool   _isInstalled;
        private bool   _hasUpdate;
        private bool   _logExpanded;
        private bool   _versionsOpen;     // version picker shown
        private bool   _forceReinstall;
        private bool   _hasLog;           // something ran on this tile; its result stays up
        private bool   _versionsLoaded;   // winget list fetched (a pinned pack adds one item first)
        private string _statusText = "";
        private Color  _statusColor;
        private int    _progress = -1;    // download percentage, -1 = no bar

        private readonly downloadManager _dm;
        private readonly Color       _accent;
        private readonly Label       _nameLabel, _descLabel;
        private readonly ComboBox    _versionPicker;
        private readonly flatButton  _versionToggle, _logToggleBtn;
        private readonly RichTextBox _tileLog;
        private readonly Panel       _logDrawer;
        private readonly DpiLayout   _dpi = new();

        public const int minWidth        = 270;   // logical pixels; the grid widens tiles from here to fill the row
        private const int baseHeight     = 136;   // collapsed tile height
        private const int logHeight      = 110;   // log drawer height
        private const int versionOffset  = 32;    // extra height when the version picker is open

        public appEntry app { get; }
        public event EventHandler checkedChanged;
        public event EventHandler uninstallRequested;   // mainForm confirms and runs it
        public event EventHandler hoverStarted, hoverEnded;

        // Can't be picked at all: comes with another app, or has nothing to install it with yet
        private bool unavailable => app.isBundled || !app.hasInstallMethod;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool isChecked
        {
            get => _checked;
            set
            {
                if (value && (unavailable || (_isInstalled && !_forceReinstall))) return;
                bool changed = _checked != value;
                _checked = value;
                if (!value) _forceReinstall = app.forceReinstall = false;
                // Subtle gold-tinted warm surface when selected — matches website featured card
                BackColor = value ? theme.accentGlow : theme.card;
                refreshVersionToggle();
                Invalidate();
                if (changed) checkedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public appTile(appEntry app, downloadManager dm)
        {
            this.app  = app;
            _dm       = dm;
            // Gold for everything, lavender for protection, as in win11op
            _accent   = app.category == "Security & Privacy" ? theme.skyPurple : theme.accent;
            BackColor = theme.card;
            Cursor    = unavailable ? Cursors.Default : Cursors.Hand;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                     | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Paint += (s, e) => paintTile(e.Graphics);

            // ── Labels ────────────────────────────────────────────────────────
            static Label makeLabel(string text, Color fore) => new Label
            {
                Text = text, ForeColor = fore, BackColor = Color.Transparent, AutoEllipsis = true, UseMnemonic = false
            };
            var iconLbl = makeLabel(app.iconChar, theme.textPri);
            iconLbl.TextAlign    = ContentAlignment.MiddleCenter;
            iconLbl.AutoEllipsis = false;
            _nameLabel = makeLabel(app.name, unavailable ? theme.textSec : theme.textPri);
            _nameLabel.TextAlign = ContentAlignment.MiddleLeft;
            _descLabel = makeLabel(app.description, unavailable ? theme.textSec : theme.textDim);
            var catBadge = new Label
            {
                Text = mainForm.categoryLabel(app.category).ToUpperInvariant(), AutoSize = true, UseMnemonic = false,
                ForeColor = Color.FromArgb(180, _accent), BackColor = Color.FromArgb(30, _accent)
            };

            // ── Version picker (winget only) ──────────────────────────────────
            if (app.hasWinget)
            {
                _versionToggle = bottomLink("ver ▾");
                _versionToggle.Click += onVersionToggleClicked;
                _versionPicker = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList, BackColor = theme.bg, ForeColor = theme.accent,
                    FlatStyle = FlatStyle.Flat, Visible = false
                };
                _versionPicker.Items.Add("latest (default)");
                if (!string.IsNullOrEmpty(app.pinnedVersion))
                    _versionPicker.Items.Add(app.pinnedVersion);
                _versionPicker.SelectedIndex = 0;

                _versionPicker.SelectedIndexChanged += (s, e) =>
                {
                    int idx = _versionPicker.SelectedIndex;
                    if (idx < 0) return;   // Items.Clear() while reloading the list
                    app.pinnedVersion = idx == 0 ? null : _versionPicker.Items[idx].ToString();
                    refreshVersionToggle();
                };
            }

            // ── Per-app log drawer ────────────────────────────────────────────
            _logToggleBtn = bottomLink("log ▸");   // shown once there's log output
            _logToggleBtn.Click += onLogToggleClicked;

            // Note: no Visible=false here — a docked child that starts hidden stays hidden
            // after its drawer is shown, which is why the per-app log used to open empty.
            _tileLog = new darkRichTextBox
            {
                BackColor = theme.drawer, ForeColor = theme.textDim, BorderStyle = BorderStyle.None, ReadOnly = true,
                ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false, Dock = DockStyle.Fill
            };
            _logDrawer = new Panel { BackColor = theme.drawer, Visible = false };
            // Top border on drawer
            _logDrawer.Paint += (s, e) =>
            {
                using var pen = new Pen(theme.border, 1);
                e.Graphics.DrawLine(pen, 0, 0, _logDrawer.Width, 0);
            };
            _logDrawer.Controls.Add(_tileLog);

            // ── Assemble ──────────────────────────────────────────────────────
            var surface = new Control[] { iconLbl, _nameLabel, _descLabel, catBadge };
            Controls.AddRange(surface);
            Controls.AddRange(new Control[] { _logToggleBtn, _logDrawer });
            if (app.hasWinget) Controls.AddRange(new Control[] { _versionToggle, _versionPicker });

            _dpi.Add(() =>
            {
                Margin = new Padding(Dpi.S(5));
                iconLbl.Font = theme.f(theme.emojiFont, 20f);
                iconLbl.SetBounds(Dpi.S(6), Dpi.S(8), Dpi.S(44), Dpi.S(44));
                _nameLabel.Font = theme.mono(10f, true);
                _nameLabel.SetBounds(Dpi.S(52), Dpi.S(6), Dpi.S(194), Dpi.S(48));
                catBadge.Font     = theme.mono(8f, true);
                catBadge.Padding  = new Padding(Dpi.S(3), Dpi.S(1), Dpi.S(3), Dpi.S(1));
                catBadge.Location = new Point(Dpi.S(10), Dpi.S(57));
                _descLabel.Font = theme.ui(10f);
                _descLabel.SetBounds(Dpi.S(7), Dpi.S(77), Dpi.S(256), Dpi.S(38));   // two lines, leaving the bottom one for the links
                foreach (var link in new[] { _logToggleBtn, _versionToggle })
                {
                    if (link == null) continue;
                    link.Font = theme.mono(8f);
                    link.Size = new Size(TextRenderer.MeasureText("ver ▾", link.Font).Width + Dpi.S(8), Dpi.S(21));
                }
                _tileLog.Font      = theme.f("Consolas", 8.5f);
                _logDrawer.Padding = new Padding(Dpi.S(6), Dpi.S(4), Dpi.S(2), Dpi.S(2));
                if (_versionPicker != null) _versionPicker.Font = theme.mono(8.5f);
                Size = new Size(Dpi.S(minWidth), Dpi.S(baseHeight));
                relayout();
            });
            SizeChanged += (s, e) => layoutWidth();   // the grid sets the width
            layoutWidth();

            // ── Click-to-toggle and hover, on the tile and its labels ─────────
            // (the setter refuses bundled and already-installed apps)
            // Click fires for every mouse button; the right one only opens the menu.
            void toggle(object s, EventArgs e) { if (e is MouseEventArgs { Button: MouseButtons.Left }) isChecked = !_checked; }

            // Moving onto a child label raises MouseLeave on the tile, which used to flash the
            // hover colour off and on. Only drop it when the cursor really left.
            void hoverOn(object s, EventArgs e)
            {
                if (!_checked && !unavailable) BackColor = theme.surface2;
                hoverStarted?.Invoke(this, EventArgs.Empty);
            }
            void hoverOff(object s, EventArgs e)
            {
                if (IsDisposed || ClientRectangle.Contains(PointToClient(Cursor.Position))) return;
                if (!_checked) BackColor = theme.card;
                hoverEnded?.Invoke(this, EventArgs.Empty);
            }
            foreach (var c in surface.Append(this))
            {
                c.Click      += toggle;
                c.MouseEnter += hoverOn;
                c.MouseLeave += hoverOff;
            }
            // Leaving straight from a button never raises the tile's own MouseLeave
            foreach (var c in new Control[] { _logToggleBtn, _versionToggle, _versionPicker, _tileLog })
                if (c != null) c.MouseLeave += hoverOff;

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

        private static flatButton bottomLink(string text)
        {
            var b = new flatButton(text, theme.card) { BackColor = Color.Transparent, ForeColor = theme.textSec, Visible = false, TabStop = false };
            b.FlatAppearance.BorderSize         = 0;
            b.FlatAppearance.MouseDownBackColor = b.FlatAppearance.MouseOverBackColor = Color.FromArgb(40, theme.accent);
            return b;
        }

        private void paintTile(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color ac = _forceReinstall ? theme.meteor : _accent;
            using var border = new Pen(_checked ? Color.FromArgb(120, ac) : theme.border, 1f);
            g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            using var accent = new SolidBrush(_checked ? ac : Color.FromArgb(60, ac));
            g.FillRectangle(accent, 0, 0, Dpi.S(2), Height);

            if (_checked)
            {
                // Checkmark indicator — filled accent circle with a dark check
                g.FillEllipse(accent, Width - Dpi.S(20), Dpi.S(8), Dpi.S(12), Dpi.S(12));
                using var tick = new Pen(theme.accentText, Dpi.S(1.5f));
                g.DrawLines(tick, new[]
                {
                    new Point(Width - Dpi.S(18), Dpi.S(14)), new Point(Width - Dpi.S(15), Dpi.S(17)), new Point(Width - Dpi.S(11), Dpi.S(11))
                });
            }

            // Right end of the category row: what's running or ran, else "update available", else "installed"
            var (text, color, dot) =
                _statusText.Length > 0 ? (_statusText, _statusColor, false) :
                _hasUpdate             ? ("update available", theme.meteor, true) :
                _isInstalled           ? ("installed", theme.success, true) : ("", theme.textSec, false);
            if (text.Length > 0)
            {
                var font = theme.mono(8f);
                float x  = Width - Dpi.S(8) - g.MeasureString(text, font).Width;
                using var textBr = new SolidBrush(dot ? Color.FromArgb(200, color) : color);
                using var dotBr  = new SolidBrush(color);
                if (dot) g.FillEllipse(dotBr, x - Dpi.S(8), Dpi.S(62), Dpi.S(6), Dpi.S(6));
                g.DrawString(text, font, textBr, x, Dpi.S(57));
            }

            if (unavailable)
            {
                using var sb  = new SolidBrush(app.isBundled ? theme.textSec : theme.warning);
                using var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                g.DrawString(app.isBundled ? "Comes with " + app.isBundledWith : "⛔ No install method yet", theme.mono(8f), sb,
                             new RectangleF(Dpi.S(10), Dpi.S(baseHeight - 20), Width - Dpi.S(16), Dpi.S(17)), fmt);
            }

            if (_progress >= 0)
            {
                using var fill = new SolidBrush(theme.accent);
                g.FillRectangle(fill, 0, Dpi.S(baseHeight - 4), Width * _progress / 100, Dpi.S(4));
            }
        }

        // For mainForm's hover tooltip: where the app comes from, or the command that installs it
        public string tooltipText
        {
            get
            {
                string host = app.hasDirect && Uri.TryCreate(app.directUrl, UriKind.Absolute, out var url) ? url.Host : null;
                string text = app.isBundled ? "Installs together with " + app.isBundledWith
                            : app.hasWinget ? installCommand + (host == null ? "" : "\n\nWithout winget: downloads from " + host)
                            : host != null  ? "Downloads from " + host
                            :                 "No install method configured yet";
                if (_hasUpdate) text += "\n\nAn update is available.";
                return _isInstalled ? text + "\n\nInstalled. Right-click to reinstall" + (app.hasWinget ? " or uninstall." : ".") : text;
            }
        }

        private string installCommand =>
            $"winget install --id {app.wingetId} --exact" + (string.IsNullOrEmpty(app.pinnedVersion) ? "" : $" --version \"{app.pinnedVersion}\"");

        private void buildMenu(ToolStripItemCollection items)
        {
            if (app.isBundled) { items.Add($"Bundled with {app.isBundledWith}").Enabled = false; return; }

            if (!_isInstalled)
                items.Add(_checked ? "Deselect" : "Select", null, (s, e) => isChecked = !_checked);
            else
            {
                if (_forceReinstall && _checked)
                    items.Add("Cancel Reinstall", null, (s, e) => isChecked = false);
                else
                    items.Add("Force Reinstall / Repair", null, (s, e) =>
                    {
                        _forceReinstall = app.forceReinstall = true;
                        isChecked = true;
                    });
                if (app.hasWinget)
                    items.Add("Uninstall...", null, (s, e) => uninstallRequested?.Invoke(this, EventArgs.Empty)).ForeColor = theme.danger;
            }

            if (!app.hasWinget) return;
            items.Add(_versionsOpen ? "Hide Versions" : "Choose Version...", null, onVersionToggleClicked);
            items.Add(new ToolStripSeparator());
            items.Add($"Copy winget id  ({app.wingetId})", null, (s, e) => copyText(app.wingetId));
            items.Add("Copy install command", null, (s, e) => copyText(installCommand));
        }

        private static void copyText(string text)
        {
            try { Clipboard.SetText(text); }
            catch (Exception ex) { sessionLog.write("CLIPBOARD", ex); }
        }

        // ── Version picker toggle ─────────────────────────────────────────────
        private async void onVersionToggleClicked(object sender, EventArgs e)
        {
            if (_versionPicker == null || !_versionToggle.Enabled) return;   // disabled while its list loads

            bool show = !_versionsOpen;

            if (show && !_versionsLoaded)
            {
                // Lazy-load versions from winget on first open
                _versionToggle.Text    = "...";
                _versionToggle.Visible = true;
                _versionToggle.Enabled = false;
                var versions = await _dm.getAvailableVersionsAsync(app);   // never throws
                if (IsDisposed) return;
                _versionsLoaded = versions.Count > 0;   // empty = winget slow/offline, try again next open
                string pinned = app.pinnedVersion;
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

            _versionPicker.Visible = _versionsOpen = show;
            refreshVersionToggle();
            relayout();
        }

        // Only shown where it matters, so an unticked tile looks just like win11op's
        private void refreshVersionToggle()
        {
            if (_versionToggle == null) return;
            bool pinned = app.pinnedVersion != null;
            _versionToggle.Visible   = _checked || pinned || _versionsOpen;
            _versionToggle.ForeColor = pinned ? theme.accent : theme.textSec;
            _versionToggle.Text      = pinned ? $"v{app.pinnedVersion.Split('.')[0]} ▾" : _versionsOpen ? "ver ▴" : "ver ▾";
        }

        // Tile height = base + version picker row (if open) + log drawer (if open).
        private void relayout()
        {
            int verH = _versionsOpen ? Dpi.S(versionOffset) : 0;
            Height = Dpi.S(baseHeight) + verH + (_logExpanded ? Dpi.S(logHeight) : 0);
            _logDrawer.Top = Dpi.S(baseHeight) + verH;
        }

        private void layoutWidth()
        {
            _nameLabel.Width = Width - _nameLabel.Left - Dpi.S(24);   // clear of the check mark
            _descLabel.Width = Width - _descLabel.Left * 2;
            int linkY = Dpi.S(baseHeight - 23);
            _logToggleBtn.Location = new Point(Dpi.S(6), linkY);
            if (_versionToggle != null)
            {
                _versionToggle.Location = new Point(Width - _versionToggle.Width - Dpi.S(6), linkY);
                _versionPicker.SetBounds(Dpi.S(10), Dpi.S(baseHeight), Width - Dpi.S(20), _versionPicker.Height);
            }
            _logDrawer.SetBounds(1, _logDrawer.Top, Width - 2, Dpi.S(logHeight) - 1);
        }

        private void showStatus(string text, Color color)
        {
            _statusText  = text;
            _statusColor = color;
            Invalidate();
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
            _hasLog = true;
            _logToggleBtn.Visible = true;
        }

        public void setStatus(installStatus status)
        {
            switch (status)
            {
                case installStatus.success: _hasUpdate = false; finished("✔ Done", theme.success); isChecked = false; break;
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
            _progress = percent < 100 ? percent : -1;
            if (percent < 100) showStatus($"⏳ {percent}%", theme.warning);
            else Invalidate();
        }

        // Free-form status (uninstall progress / result).
        public void showNote(string text, Color color)
        {
            _progress = -1;
            showStatus(text, color);
        }

        public void setInstalled(bool installed)
        {
            bool changed = _isInstalled != installed;
            _isInstalled = installed;
            if (!changed && !installed) return;   // never was installed: leave the tile as it is

            _forceReinstall = app.forceReinstall = false;
            if (installed) _checked = false;
            else _hasUpdate = false;
            showStatus("", theme.textSec);        // back to "installed", or nothing
            BackColor = theme.card;
            refreshVersionToggle();
        }

        public void setHasUpdate(bool hasUpdate)
        {
            // Once an install / update has run on this tile, its result stays up
            _hasUpdate = hasUpdate && !_hasLog;
            Invalidate();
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
}

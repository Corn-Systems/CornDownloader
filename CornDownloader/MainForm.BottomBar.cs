using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornDownloader
{
    // Bottom bar, output log, status and progress
    internal partial class mainForm
    {
        private const string installText = "⬇  INSTALL SELECTED";

        private Panel       _bottomBar, _logPanel, _progOuter, _progInner, _folderHost;
        private Label       _statusLabel, _selectionCountLabel, _folderLabel;
        private TextBox     _folderBox;
        private CheckBox    _preferWingetChk;
        private RichTextBox _logBox;
        private flatButton  _installBtn, _clearBtn, _cancelBtn, _exportBtn, _importBtn, _logToggle, _browseBtn, _openFolderBtn;
        private int         _progDone, _progTotal = 1;

        private void buildBottomBar()
        {
            _bottomBar = new Panel { BackColor = theme.surface };
            _bottomBar.Paint += (s, e) =>
            {
                using var p = new Pen(theme.border);
                e.Graphics.DrawLine(p, 0, 0, _bottomBar.Width, 0);
            };

            _progInner = new Panel { BackColor = theme.accent, Width = 0 };
            _progOuter = new Panel { BackColor = theme.border };
            _progOuter.Controls.Add(_progInner);

            // Fixed box + ellipsis: long winget lines used to run under the buttons
            _statusLabel         = new Label { Text = "Ready", ForeColor = theme.textDim, BackColor = Color.Transparent, AutoEllipsis = true, UseMnemonic = false };
            _selectionCountLabel = uiHelpers.lbl("No apps selected", null, theme.textDim, 0, 0);

            _preferWingetChk = new CheckBox
            {
                Text = "📦 Prefer winget over direct downloads", ForeColor = theme.textDim, BackColor = Color.Transparent,
                Enabled = false, Visible = false,   // until winget is detected; disabled text is unreadable on this palette
                AutoSize = true, FlatStyle = FlatStyle.Flat
            };
            _preferWingetChk.FlatAppearance.BorderColor        = theme.border2;
            _preferWingetChk.FlatAppearance.CheckedBackColor   = theme.accent;
            _preferWingetChk.FlatAppearance.MouseOverBackColor = theme.surface;

            // ── Save-to folder
            _folderLabel = uiHelpers.lbl("Save to", null, theme.textDim, 0, 0);
            _folderBox   = new TextBox
            {
                Text = appPaths.defaultDownloadFolder, AccessibleName = "Download folder",
                BackColor = theme.bg, ForeColor = theme.textPri, BorderStyle = BorderStyle.None, AutoSize = false
            };
            _folderHost = new Panel { BackColor = theme.bg, Cursor = Cursors.IBeam };   // the border and padding a borderless box lacks
            _folderHost.Paint += (s, e) =>
            {
                using var p = new Pen(theme.border);
                e.Graphics.DrawRectangle(p, 0, 0, _folderHost.Width - 1, _folderHost.Height - 1);
            };
            _folderHost.Click += (s, e) => _folderBox.Focus();
            _folderHost.Controls.Add(_folderBox);

            _browseBtn = new flatButton("Browse", theme.surface2) { ForeColor = theme.textDim };
            _browseBtn.Click += (s, e) =>
            {
                using var dlg = new FolderBrowserDialog { InitialDirectory = _folderBox.Text, UseDescriptionForTitle = true, Description = "Save direct-URL installers to" };
                if (dlg.ShowDialog(this) == DialogResult.OK) { _folderBox.Text = dlg.SelectedPath; saveSettings(); }
            };
            _openFolderBtn = new flatButton("Open", theme.surface2) { ForeColor = theme.textDim };
            _openFolderBtn.Click += (s, e) =>
            {
                string dir = _folderBox.Text.Trim();
                if (Directory.Exists(dir)) proc.open(dir);
                else _statusLabel.Text = "✘ That folder doesn't exist yet.";
            };

            // ── Actions
            _installBtn = new flatButton(installText, theme.accent);
            _installBtn.Click += onInstallClicked;

            _clearBtn = new flatButton("Clear Selection", theme.surface2);
            _clearBtn.Click += (s, e) => bulkSelect(() => { foreach (var tile in _tiles.Values) tile.isChecked = false; });

            // Takes Clear Selection's place while a batch runs
            _cancelBtn = new flatButton("✘ Cancel", theme.danger) { Visible = false };
            _cancelBtn.Click += (s, e) =>
            {
                _cancelBtn.Enabled = false;   // one click is enough; re-enabled by setInstallingUi
                _statusLabel.Text  = "⏳ Cancelling — waiting for the running installer to stop...";
                _cts?.Cancel();               // last: it may report that the installer can't be stopped
            };

            _exportBtn = new flatButton("↑ Export Pack", theme.surface2);
            _exportBtn.Click += (s, e) => exportSelections();
            _importBtn = new flatButton("↓ Import Pack", theme.surface2);
            _importBtn.Click += (s, e) => importSelections();

            _logToggle = new flatButton("📋 Log", theme.surface2);
            _logToggle.Click += (s, e) => toggleLog();

            _dpi.Add(() =>
            {
                _statusLabel.Font  = _selectionCountLabel.Font = _folderLabel.Font = _preferWingetChk.Font = theme.ui(10f);
                _folderBox.Font    = _browseBtn.Font = _openFolderBtn.Font = theme.ui(9.5f);
                _folderBox.Height  = Dpi.S(20);
                _installBtn.Font   = theme.mono(10f, true);
                foreach (var b in new[] { _clearBtn, _cancelBtn, _exportBtn, _importBtn, _logToggle }) b.Font = theme.ui(9.5f);
                foreach (var b in new[] { _installBtn, _clearBtn, _exportBtn, _importBtn }) b.fit(36);
                foreach (var b in new[] { _logToggle, _browseBtn, _openFolderBtn }) b.fit(28);
                _cancelBtn.Size = _clearBtn.Size;
            });
            _bottomBar.SizeChanged += (s, e) => layoutBottomBar();

            _bottomBar.Controls.AddRange(new Control[]
            {
                _progOuter, _statusLabel, _selectionCountLabel, _preferWingetChk, _folderLabel, _folderHost, _browseBtn, _openFolderBtn,
                _importBtn, _exportBtn, _clearBtn, _cancelBtn, _installBtn, _logToggle
            });
        }

        private void layoutBottomBar()
        {
            // Right to left, each button as wide as its text
            int r = _bottomBar.Width - Dpi.S(16);
            foreach (var b in new[] { _installBtn, _clearBtn, _exportBtn, _importBtn })
            {
                b.Location = new Point(r - b.Width, Dpi.S(84));
                r = b.Left - Dpi.S(8);
            }
            _cancelBtn.Location = _clearBtn.Location;
            _logToggle.Location = new Point(_bottomBar.Width - Dpi.S(16) - _logToggle.Width, Dpi.S(12));

            int left = Dpi.S(16);
            _progOuter.SetBounds(left, Dpi.S(12), Math.Max(Dpi.S(160), _logToggle.Left - Dpi.S(12) - left), Dpi.S(6));
            _statusLabel.SetBounds(left, Dpi.S(22), _progOuter.Width, Dpi.S(20));
            _selectionCountLabel.Location = new Point(left, Dpi.S(43));
            _preferWingetChk.Location     = new Point(left, Dpi.S(66));

            // The folder box takes whatever the buttons leave
            _folderLabel.Location   = new Point(left, Dpi.S(98));
            _openFolderBtn.Location = new Point(r - Dpi.S(8) - _openFolderBtn.Width, Dpi.S(94));
            _browseBtn.Location     = new Point(_openFolderBtn.Left - Dpi.S(6) - _browseBtn.Width, Dpi.S(94));
            int boxLeft = _folderLabel.Right + Dpi.S(6), boxRight = _browseBtn.Left - Dpi.S(6);
            int boxW    = Math.Clamp(boxRight - boxLeft, Dpi.S(80), Dpi.S(360));
            _folderHost.SetBounds(boxLeft, Dpi.S(94), boxW, Dpi.S(28));
            _folderBox.SetBounds(Dpi.S(8), (_folderHost.Height - _folderBox.Height) / 2, boxW - Dpi.S(16), _folderBox.Height);
            // Wide window: keep Browse / Open next to the box instead of out by the buttons
            _browseBtn.Left     = _folderHost.Right + Dpi.S(6);
            _openFolderBtn.Left = _browseBtn.Right + Dpi.S(6);
            setProgress(_progDone, _progTotal);
        }

        private void setProgress(int done, int total)
        {
            (_progDone, _progTotal) = (done, Math.Max(1, total));
            _progInner.SetBounds(0, 0, (int)((double)_progOuter.Width * Math.Clamp(done, 0, _progTotal) / _progTotal), _progOuter.Height);
        }

        // ── Output log ────────────────────────────────────────────────────────

        private void buildLogPanel()
        {
            _logBox = new darkRichTextBox
            {
                BackColor = theme.bg, ForeColor = theme.textDim, BorderStyle = BorderStyle.None, ReadOnly = true,
                Dock = DockStyle.Fill, ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false
            };
            _logPanel = new Panel { BackColor = theme.bg, Visible = false };

            var hdr      = new Panel { Dock = DockStyle.Top, BackColor = theme.surface };
            var title    = uiHelpers.lbl("// OUTPUT LOG", null, theme.textSec, 0, 0);
            var openBtn  = new flatButton("📁 Open Logs", theme.surface) { ForeColor = theme.textSec };
            var closeBtn = new flatButton("✕", theme.surface) { ForeColor = theme.textSec };
            openBtn.Click  += (s, e) => openAppFolder(appPaths.logsDir);
            closeBtn.Click += (s, e) => toggleLog();
            void place()
            {
                closeBtn.Location = new Point(hdr.Width - Dpi.S(28), Dpi.S(2));
                openBtn.Location  = new Point(closeBtn.Left - Dpi.S(4) - openBtn.Width, Dpi.S(2));
            }
            hdr.SizeChanged += (s, e) => place();
            hdr.Controls.AddRange(new Control[] { title, openBtn, closeBtn });
            _dpi.Add(() =>
            {
                _logPanel.Height = Dpi.S(200);
                hdr.Height       = Dpi.S(30);
                title.Font       = theme.mono(9f, true);
                title.Location   = new Point(Dpi.S(10), Dpi.S(7));
                openBtn.Font     = closeBtn.Font = theme.ui(9f);
                openBtn.fit(26);
                closeBtn.Size    = new Size(Dpi.S(26), Dpi.S(26));
                _logBox.Font     = theme.f("Consolas", 10f);
                place();
            });
            _logPanel.Controls.Add(_logBox);
            _logPanel.Controls.Add(hdr);
        }

        private bool _logOpen;

        private void toggleLog()
        {
            _logPanel.Visible = _logOpen = !_logOpen;
            layoutPanels();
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
    }
}

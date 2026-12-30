using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornDownloader
{
    // Top bar: title, links, Settings, and the winget, app-update and new-version badges
    internal partial class mainForm
    {
        private Panel      _topBar;
        private Label      _wingetBadge, _updateBadge;
        private flatButton _ghLink, _settingsBtn, _upgradeBtn;

        private void buildTopBar()
        {
            _topBar = new Panel { BackColor = theme.dusk };
            _topBar.Paint += (s, e) =>
            {
                using var p = new Pen(theme.duskLine);
                e.Graphics.DrawLine(p, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1);
                // Gold bar on the left edge, as in every Corn Systems app
                using var bar = new SolidBrush(theme.accent);
                e.Graphics.FillRectangle(bar, 0, 0, Dpi.S(3), _topBar.Height);
            };

            var brandLbl = uiHelpers.lbl("CORN_SYSTEMS", null, theme.accent, 0, 0);   // website nav-logo style
            var titleLbl = uiHelpers.lbl("CORN DOWNLOADER  🌽", null, theme.textPri, 0, 0);

            _ghLink = new flatButton("⭐ GITHUB ↗", theme.accent);
            _ghLink.Click += (s, e) => proc.open(appInfo.repoUrl);

            // Settings has its own page like the sidebar categories, but lives up here
            _settingsBtn = new flatButton("⚙ SETTINGS", theme.surface2);
            _settingsBtn.Click += (s, e) => openSettings();

            // Shown only when the installed-app scan finds newer versions; text: refreshUpgradeButton
            _upgradeBtn = new flatButton("", theme.meteor) { Visible = false };
            _upgradeBtn.FlatAppearance.BorderSize = 0;
            _upgradeBtn.Click += onUpgradeClicked;

            Label makeBadge() => new Label { AutoSize = true, UseMnemonic = false };
            _wingetBadge = makeBadge();
            // Shown only when an update check finds a newer release
            _updateBadge = makeBadge();
            _updateBadge.ForeColor = theme.accent;
            _updateBadge.BackColor = Color.FromArgb(30, theme.accent);
            _updateBadge.Cursor    = Cursors.Hand;
            _updateBadge.Visible   = false;
            _updateBadge.Click += (s, e) => proc.open((string)_updateBadge.Tag);

            _dpi.Add(() =>
            {
                brandLbl.Font     = theme.mono(8.5f, true);
                brandLbl.Location = new Point(Dpi.S(18), Dpi.S(8));
                titleLbl.Font     = theme.mono(11f, true);
                titleLbl.Location = new Point(Dpi.S(18), Dpi.S(25));
                foreach (var btn in new[] { _ghLink, _settingsBtn, _upgradeBtn })
                {
                    btn.Font = theme.mono(9f, true);
                    btn.fit(34);
                }
                foreach (var badge in new[] { _wingetBadge, _updateBadge })
                {
                    badge.Font    = theme.mono(9f, true);
                    badge.Padding = new Padding(Dpi.S(6), Dpi.S(4), Dpi.S(6), Dpi.S(4));
                }
            });
            updateWingetBadge();

            _topBar.SizeChanged      += (s, e) => positionTopRight();
            _updateBadge.SizeChanged += (s, e) => positionTopRight();
            _wingetBadge.SizeChanged += (s, e) => positionTopRight();
            _topBar.Controls.AddRange(new Control[] { brandLbl, titleLbl, _wingetBadge, _updateBadge, _upgradeBtn, _ghLink, _settingsBtn });
        }

        // Right to left: Settings, GitHub, then whichever badges are showing
        private void positionTopRight()
        {
            int r = _topBar.Width - Dpi.S(16);
            void place(Control c, int gap)
            {
                c.Location = new Point(r - c.Width, (_topBar.Height - c.Height) / 2);
                r = c.Left - Dpi.S(gap);
            }
            place(_settingsBtn, 8);
            place(_ghLink, 10);
            if (_updatable.Count > 0) place(_upgradeBtn, 10);
            if (_updateBadge.Tag != null) place(_updateBadge, 10);
            place(_wingetBadge, 10);
        }

        private void updateWingetBadge()
        {
            (_wingetBadge.Text, _wingetBadge.ForeColor) =
                !_dm.wingetDetected ? ("⏳ detecting winget...", theme.textDim) :
                _dm.wingetAvailable ? ("✔ winget detected", theme.success) :
                                      ("⚠ no winget, direct URLs only", theme.warning);
            _wingetBadge.BackColor = Color.FromArgb(30, _wingetBadge.ForeColor);
        }

        private void refreshUpgradeButton()
        {
            int count = _updatable.Count;
            _upgradeBtn.Text = $"⬆ UPDATE {count} APP{(count == 1 ? "" : "S")}";
            _upgradeBtn.fit(34);
            _upgradeBtn.Visible = count > 0;
            _upgradeBtn.Enabled = count > 0 && !_isInstalling;
            positionTopRight();
            refreshFilterChips();
        }

        private async Task checkForUpdatesAsync(CancellationToken ct)
        {
            var info = await updateChecker.checkAsync(ct);
            if (info == null || !info.isNewer) return;
            ui(() => showUpdateBadge(info));
        }

        // Also called when Check Now in ⚙ Settings finds one
        private void showUpdateBadge(updateInfo info)
        {
            _updateBadge.Tag     = info.releaseUrl;
            _updateBadge.Text    = $"⬆ {info.latestTag} available";
            _updateBadge.Visible = true;
            _topBar.PerformLayout();
            positionTopRight();
            log($"[UPDATE] {info.latestTag} is available — {info.releaseUrl}");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornDownloader
{
    // Sidebar: categories, count badges, switching between the app grid and ⚙ Settings
    internal partial class mainForm
    {
        private Panel          _sidebar;
        private CornScrollHost _sidebarHost;     // themed scrollbars (CornScrollBar)
        private Label          _scanStatusLabel;
        private settingsTab    _settingsTab;
        private bool           _settingsOpen;
        private readonly Dictionary<string, Button> _sidebarBtns = new();
        private Dictionary<string, int> _selectedIn = new();   // ticked apps per category, for the badges

        private void buildSidebar()
        {
            // AutoScroll: the stack doesn't fit at the minimum window height at higher scaling
            _sidebar = new Panel { BackColor = theme.surface, AutoScroll = true };
            _sidebar.HorizontalScroll.Enabled = false;
            _sidebar.HorizontalScroll.Visible = false;
            _sidebar.HorizontalScroll.Maximum = 0;
            _sidebar.Paint += (s, e) =>
            {
                using var p = new Pen(theme.border);
                e.Graphics.DrawLine(p, _sidebar.ClientSize.Width - 1, 0, _sidebar.ClientSize.Width - 1, _sidebar.Height);
                // Subtle purple gradient at top — matches website section hero
                using var grad = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, _sidebar.ClientSize.Width), Dpi.S(80)),
                    Color.FromArgb(18, theme.skyPurple), Color.Transparent, LinearGradientMode.Vertical);
                e.Graphics.FillRectangle(grad, 0, 0, _sidebar.ClientSize.Width, Dpi.S(80));
            };

            var header   = uiHelpers.lbl("// CATEGORIES", null, theme.accent, 0, 0);
            var selAll   = new flatButton("✔ Select All", theme.accent);
            var selNone  = new flatButton("✘ None", theme.surface2);
            selAll.Click  += (s, e) => setAllInView(true);
            selNone.Click += (s, e) => setAllInView(false);

            _scanStatusLabel = new Label
            {
                Text = "⏳ detecting winget...", ForeColor = theme.textSec, BackColor = Color.Transparent, UseMnemonic = false
            };

            _sidebar.Controls.Add(header);
            foreach (var cat in _categories) _sidebar.Controls.Add(makeSidebarBtn(cat));
            _sidebar.Controls.AddRange(new Control[] { selAll, selNone, _scanStatusLabel });

            // One step lays out the whole column so every row moves together at a new scale.
            _dpi.Add(() =>
            {
                header.Font     = theme.mono(9f, true);
                header.Location = new Point(Dpi.S(14), Dpi.S(12));
                int y = Dpi.S(38);
                foreach (var btn in _sidebarBtns.Values)
                {
                    btn.SetBounds(Dpi.S(8), y, Dpi.S(210), Dpi.S(36));
                    y += Dpi.S(38);
                }
                y += Dpi.S(8);
                selAll.Font = selNone.Font = theme.ui(9.5f);
                selAll.SetBounds(Dpi.S(8), y, Dpi.S(108), Dpi.S(32));
                selNone.SetBounds(Dpi.S(122), y, Dpi.S(96), Dpi.S(32));
                _scanStatusLabel.Font = theme.ui(9f);
                _scanStatusLabel.SetBounds(Dpi.S(8), y + Dpi.S(42), Dpi.S(208), Dpi.S(54));
                refreshSidebar();
            });
            _sidebarHost = new CornScrollHost(_sidebar);
        }

        private Button makeSidebarBtn(string cat)
        {
            var btn = new Button
            {
                Text = $"  {categoryEmoji(cat)}  {categoryLabel(cat)}", TextAlign = ContentAlignment.MiddleLeft,
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Tag = cat, UseMnemonic = false
            };
            btn.FlatAppearance.BorderSize = 0;

            // Pill with the number of ticked apps; the category's total, unboxed, while none are
            btn.Paint += (s, e) =>
            {
                int  count  = _selectedIn.GetValueOrDefault(cat);
                bool active = isActive(cat);
                string badge = (count > 0 ? count : _categoryTotals[cat]).ToString();
                var    font  = theme.ui(8.5f, count > 0);
                var    g     = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                SizeF sz = g.MeasureString(badge, font);
                int pw = (int)sz.Width + Dpi.S(10), ph = Dpi.S(18), px = btn.Width - pw - Dpi.S(8), py = (btn.Height - ph) / 2;
                if (count > 0)
                {
                    using var pill = new SolidBrush(active ? theme.accent : Color.FromArgb(50, theme.accent));
                    g.fillRoundedRect(pill, px, py, pw, ph, ph / 2);
                }
                using var text = new SolidBrush(active ? theme.accentText : count > 0 ? theme.accent : theme.textSec);
                g.DrawString(badge, font, text, px + (pw - sz.Width) / 2f, py + (ph - sz.Height) / 2f);
            };

            btn.Click += (s, e) => { selectCategory(cat); populateApps(cat); };
            _sidebarBtns[cat] = btn;
            return btn;
        }

        private bool isActive(string cat) => !_settingsOpen && cat == _activeCategory;

        // Highlight and page only — callers repopulate (avoids a double rebuild when a filter changes too).
        private void selectCategory(string category)
        {
            _activeCategory = category;
            closeSettings();
            refreshSidebar();
        }

        private void refreshSidebar()
        {
            foreach (var (cat, btn) in _sidebarBtns)
            {
                bool active   = isActive(cat);
                btn.BackColor = active ? theme.accent : Color.Transparent;
                btn.ForeColor = active ? theme.accentText : theme.textDim;
                btn.Font      = theme.mono(9.5f, active);
                btn.FlatAppearance.MouseOverBackColor = active ? theme.accentHov : theme.surface2;
            }
            _settingsBtn.BackColor = _settingsBtn.FlatAppearance.MouseDownBackColor = _settingsOpen ? theme.accent : theme.surface2;
            _settingsBtn.ForeColor = _settingsOpen ? theme.accentText : theme.textPri;
            _settingsBtn.FlatAppearance.MouseOverBackColor = _settingsOpen ? theme.accentHov : theme.border;
        }

        private void updateSidebarCounts()
        {
            _selectedIn = _tiles.Where(kv => kv.Value.isChecked).GroupBy(kv => kv.Key.category).ToDictionary(g => g.Key, g => g.Count());
            _selectedIn["All"] = _selectedIn.Values.Sum();
            foreach (var btn in _sidebarBtns.Values) btn.Invalidate();
        }

        // ── ⚙ Settings page ───────────────────────────────────────────────────

        private void openSettings()
        {
            if (_settingsOpen) return;
            _settingsOpen = true;
            hideTooltipNow();
            refreshSidebar();
            showPage();
            _settingsTab.activate();
        }

        private void closeSettings()
        {
            if (!_settingsOpen) return;
            _settingsOpen = false;
            refreshSidebar();
            showPage();
        }

        private void showPage()
        {
            _filterBar.Visible   = _gridHost.Visible = !_settingsOpen;
            _settingsTab.Visible = _settingsOpen;
        }

        // Built once per scale: its cards use fixed Dpi.S() sizes, so a DPI change replaces it
        private void buildSettingsTab()
        {
            var old = _settingsTab;
            _settingsTab = new settingsTab(_settings);
            _settingsTab.updateFound += showUpdateBadge;
            _mainArea.Controls.Add(_settingsTab);
            _settingsTab.BringToFront();   // Fill must be laid out after the Top-docked filter bar
            old?.Dispose();
            _settingsTab.Visible = _settingsOpen;
        }
    }
}

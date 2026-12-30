using System;
using System.Drawing;
using System.Windows.Forms;
using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornDownloader
{
    // Hover tooltip beside a tile: where the app comes from and the command that installs it
    internal partial class mainForm
    {
        private Panel _tooltip;
        private Label _ttTitle, _ttWhat;
        private System.Windows.Forms.Timer _ttHideTimer;

        private void buildTooltip()
        {
            // Mnemonics off: the & in "O&O ShutUp10++" would be eaten
            _ttTitle = new Label { ForeColor = theme.textPri, BackColor = Color.Transparent, UseMnemonic = false, AutoEllipsis = true };
            _ttWhat  = new Label { ForeColor = theme.textDim, BackColor = Color.Transparent, UseMnemonic = false };
            _tooltip = new Panel { BackColor = theme.surface2, Visible = false };
            _tooltip.Paint += (s, e) =>
            {
                using var pen = new Pen(Color.FromArgb(80, theme.accent), 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, _tooltip.Width - 1, _tooltip.Height - 1);
                using var bar = new SolidBrush(theme.accent);
                e.Graphics.FillRectangle(bar, 0, 0, Dpi.S(3), _tooltip.Height);
            };
            _tooltip.Controls.AddRange(new Control[] { _ttTitle, _ttWhat });
            _dpi.Add(() =>
            {
                _tooltip.Width = Dpi.S(360);
                _ttTitle.Font  = theme.f("Segoe UI Semibold", 11f);
                _ttTitle.SetBounds(Dpi.S(16), Dpi.S(10), Dpi.S(332), Dpi.S(22));
                _ttWhat.Font   = theme.f("Consolas", 9.5f);
                _ttWhat.SetBounds(Dpi.S(16), Dpi.S(38), Dpi.S(332), Dpi.S(120));
            });

            // Hide timer — small delay so moving between tiles doesn't flicker
            _ttHideTimer = new System.Windows.Forms.Timer { Interval = 120 };
            _ttHideTimer.Tick += (s, e) => hideTooltipNow();
            FormClosed += (s, e) => _ttHideTimer.Dispose();
        }

        private void showTooltip(appTile tile)
        {
            _ttHideTimer.Stop();
            _ttTitle.Text = tile.app.name;
            _ttWhat.Text  = tile.tooltipText;
            using (var g = _ttWhat.CreateGraphics())
                _ttWhat.Height = Math.Max((int)g.MeasureString(_ttWhat.Text, _ttWhat.Font, _ttWhat.Width).Height + Dpi.S(8), Dpi.S(30));
            _tooltip.Height = _ttWhat.Bottom + Dpi.S(12);
            _tooltip.Invalidate();   // or the old bottom border stays behind as a line across the text

            // Right of the tile, flipped left if it would overflow; clamped above the bottom bar,
            // and below the top bar
            Point pt = PointToClient(tile.PointToScreen(Point.Empty));
            int x = pt.X + tile.Width + Dpi.S(6);
            if (x + _tooltip.Width > ClientSize.Width - Dpi.S(10)) x = pt.X - _tooltip.Width - Dpi.S(6);
            int y = Math.Min(pt.Y, ClientSize.Height - _bottomBar.Height - _tooltip.Height - Dpi.S(10));
            y = Math.Max(y, _topBar.Bottom + Dpi.S(4));

            _tooltip.Location = new Point(x, y);
            _tooltip.Visible  = true;
            _tooltip.BringToFront();
        }

        private void hideTooltip() => _ttHideTimer.Start();

        private void hideTooltipNow()
        {
            _ttHideTimer?.Stop();
            if (_tooltip != null) _tooltip.Visible = false;
        }
    }
}

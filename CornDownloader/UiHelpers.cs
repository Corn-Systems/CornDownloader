using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornDownloader
{
    // Small construction/layout helpers, the same ones as in win11op.
    // Every position / size / gap argument here is in LOGICAL (96-dpi) pixels and is scaled with
    // Dpi.S() inside, so call sites read like the design numbers and stay right at any scaling.
    internal static class uiHelpers
    {
        // Transparent label at (x, y). h = 0 → AutoSize; otherwise a fixed height (the caller's
        // layout sets the width) with an ellipsis on overflow. Mnemonics off so "&" renders.
        public static Label lbl(string text, Font font, Color fg, int x, int y, int h = 0)
        {
            var l = new Label
            {
                Text = text, Font = font, ForeColor = fg, BackColor = Color.Transparent,
                Location = new Point(Dpi.S(x), Dpi.S(y)), AutoSize = h == 0, UseMnemonic = false
            };
            if (h > 0) { l.Height = Dpi.S(h); l.AutoEllipsis = true; }
            return l;
        }

        // 1px border line along a control's bottom edge.
        public static void bottomBorder(Control c) => c.Paint += (s, e) =>
        {
            using var p = new Pen(theme.border);
            e.Graphics.DrawLine(p, 0, c.Height - 1, c.Width, c.Height - 1);
        };

        // Controls.Clear() only detaches — the children and their window handles live on until
        // the GC finds them. Views that rebuild dispose what they replace.
        public static void clearAndDispose(Control parent)
        {
            var old = parent.Controls.Cast<Control>().ToArray();
            parent.Controls.Clear();
            foreach (var c in old) c.Dispose();
        }

        // Stacks rows vertically inside innerPanel starting at startY, with `spacing`
        // between rows, and resizes innerPanel.Height to fit.
        public static void reflowRowsVertically(Panel innerPanel, IEnumerable<Control> rows, int startY, int spacing = 2)
        {
            int y = Dpi.S(startY), width = innerPanel.Width;
            foreach (var row in rows)
            {
                row.Margin   = Padding.Empty;
                row.Width    = width;
                row.Location = new Point(0, y);
                y += row.Height + Dpi.S(spacing);
            }
            innerPanel.Height = y;
        }
    }
}

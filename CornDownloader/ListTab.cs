using System;
using System.Drawing;
using System.Windows.Forms;
using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornDownloader
{
    // Shell for a full-page tab (Settings): a toolbar with a "// TITLE" label and a summary line over
    // an auto-scrolling row stack. The same class as in win11op, without the parts only its tabs need.
    internal abstract class listTab : Panel
    {
        protected readonly Panel toolbar  = new() { BackColor = theme.surface, Height = Dpi.S(62), Dock = DockStyle.Top };
        protected readonly Panel scroller = new()
        {
            BackColor = theme.bg, AutoScroll = true,
            Padding = new Padding(Dpi.S(16), Dpi.S(10), Dpi.S(16), Dpi.S(10))
        };
        protected readonly Panel inner    = new() { BackColor = theme.bg };   // sized by reflow; AutoSize kept it as wide as its rows when the window shrank
        protected readonly Label summary;
        private readonly CornScrollHost _host;   // clips the native scrollbar, so its width is the visible width

        protected listTab(string title)
        {
            SuspendLayout();   // no layout (and so no Reflow) until the subclass has built its controls
            BackColor = theme.bg;
            Dock      = DockStyle.Fill;
            Visible   = false;
            uiHelpers.bottomBorder(toolbar);
            summary = uiHelpers.lbl("", theme.ui(9.5f), theme.textDim, 16, 34, 20);   // under the title, so long ones have room
            toolbar.Controls.AddRange(new Control[] { uiHelpers.lbl("// " + title, theme.mono(11f, true), theme.textPri, 16, 10), summary });
            toolbar.SizeChanged += (s, e) => summary.Width = Math.Max(Dpi.S(80), toolbar.Width - summary.Left * 2);
            inner.Location = new Point(scroller.Padding.Left, scroller.Padding.Top);   // Padding only moves docked children, so rows sat flush against the sidebar
            scroller.Controls.Add(inner);
            _host = new CornScrollHost(scroller) { Dock = DockStyle.Fill };
            _host.SizeChanged += (s, e) =>
            {
                fitInner();
                reflow();
                // The native bars were worked out for the old width; settle them, then clip again
                scroller.PerformLayout();
                _host.LayoutContent();
            };
            Controls.Add(_host);
            Controls.Add(toolbar);   // docked top, added last
            ResumeLayout(false);
        }

        public abstract void activate();   // called every time the tab is shown
        protected abstract void reflow();

        protected static flatButton ghost(string text, EventHandler click, Color? fg = null, Font font = null)
        {
            var b = new flatButton(text, theme.surface2) { ForeColor = fg ?? theme.textDim };
            if (font != null) b.Font = font;
            b.fit(32);
            b.Click += click;
            return b;
        }

        protected void fitInner() => inner.Width = Math.Max(Dpi.S(100), _host.Width - scroller.Padding.Horizontal);

        // "// TITLE" row above a group of cards
        protected static Panel groupHeader(string title)
        {
            var hdr = new Panel { Height = Dpi.S(40), BackColor = Color.Transparent };
            hdr.Controls.Add(uiHelpers.lbl($"// {title.ToUpper()}", theme.mono(9f, true), theme.accent, 0, 13));
            uiHelpers.bottomBorder(hdr);
            return hdr;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CornSystems;

namespace CornDownloader
{
    // Post-run summary: succeeded / failed sections, retry button, reboot notice.
    public class summaryForm : Form
    {
        public List<installResult> failedResults { get; } = new();
        private readonly ToolTip _tip = new ToolTip();
        private readonly List<installResult> _results;
        private readonly bool _allowRetry;

        public summaryForm(List<installResult> results, bool allowRetry = true)
        {
            _results    = results ?? new List<installResult>();
            _allowRetry = allowRetry;

            Text            = "// INSTALL SUMMARY";
            BackColor       = theme.bg;
            ForeColor       = theme.textPri;
            StartPosition   = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;
            MinimizeBox     = false;
            ShowInTaskbar   = false;
            AutoScaleMode   = AutoScaleMode.None;   // we scale explicitly via Dpi.S / theme.f

            try { this.Icon = appIconBuilder.get(); } catch (Exception ex) { sessionLog.write("ICON", ex); }
            DarkTitleBar.Apply(this, theme.dusk, theme.textPri, theme.duskLine);

            Size = new Size(Dpi.S(560), Dpi.S(540));
            build();

            // Rebuilding is simpler than re-laying-out a read-only dialog; keep the size the
            // user had in logical terms.
            DpiLayout.Attach(this, () =>
            {
                Size = new Size(Dpi.S(560), Dpi.S(540));
                build();
            });
            FormClosed += (s, e) => _tip.Dispose();
        }

        private void build()
        {
            SuspendLayout();
            foreach (var c in Controls.Cast<Control>().ToList()) c.Dispose();
            Controls.Clear();
            failedResults.Clear();
            _tip.RemoveAll();

            var results = _results;
            int  ok     = results.Count(r => r.status == installStatus.success);
            int  fail   = results.Count(r => r.status == installStatus.failed);
            int  skip   = results.Count(r => r.status == installStatus.skipped);
            bool reboot = results.Any(r => r.rebootRequired);

            MinimumSize = new Size(Dpi.S(440), Dpi.S(400));
            Font        = theme.f(theme.monoFont, 8.5f);

            var header = new Panel { BackColor = theme.dusk, Dock = DockStyle.Top, Height = Dpi.S(70) };
            header.Controls.Add(new Label
            {
                Text      = fail > 0 ? $"⚠  {fail} installation{(fail == 1 ? "" : "s")} failed"
                          : ok > 0   ? "✔  All apps installed!"
                          :            "Nothing was installed",
                Font      = theme.f(theme.monoFont, 11f, FontStyle.Bold),
                ForeColor = fail > 0 ? theme.danger : ok > 0 ? theme.success : theme.textDim,
                AutoSize  = true,
                Location  = new Point(Dpi.S(18), Dpi.S(14))
            });
            header.Controls.Add(new Label
            {
                Text      = $"{ok} succeeded   •   {fail} failed" + (skip > 0 ? $"   •   {skip} skipped" : "") +
                            $"   •   {results.Count} total" + (reboot ? "   •   ⟳ restart required" : ""),
                Font      = theme.f(theme.monoFont, 8.5f),
                ForeColor = reboot ? theme.warning : theme.textDim,
                AutoSize  = true,
                Location  = new Point(Dpi.S(20), Dpi.S(42))
            });

            var scroll = new Panel { AutoScroll = true, BackColor = theme.bg };
            var scrollHost = new CornScrollHost(scroll) { Dock = DockStyle.Fill };
            // Rows are positioned absolutely, so Padding never applied to them; use an explicit inset.
            int inset = Dpi.S(14);
            // The native bar is clipped away by CornScrollHost; leave room for the thin overlay one.
            int rowW  = ClientSize.Width - inset * 2 - scrollHost.Bar.BarWidth;

            int y = Dpi.S(10);
            void section(string title, Color color, IEnumerable<installResult> items, Func<installResult, string> status, bool collectFailed)
            {
                var list = items.ToList();
                if (list.Count == 0) return;
                scroll.Controls.Add(makeSectionLabel(title, color, inset, y)); y += Dpi.S(28);
                foreach (var r in list)
                {
                    if (collectFailed) failedResults.Add(r);
                    var row = makeResultRow(r.app.iconChar, r.app.name, status(r), color, inset, y, rowW);
                    if (!string.IsNullOrEmpty(r.message)) _tip.SetToolTip(row, r.message);   // full message on hover
                    scroll.Controls.Add(row);
                    y += Dpi.S(38);
                }
                y += Dpi.S(8);
            }
            section("Installed successfully", theme.success, results.Where(r => r.status == installStatus.success),
                    r => r.rebootRequired ? "✔ (restart)" : "✔", false);
            section("Failed", theme.danger, results.Where(r => r.status == installStatus.failed),
                    r => $"✘  {trimError(r.message)}", true);
            section("Skipped", theme.textSec, results.Where(r => r.status == installStatus.skipped),
                    r => $"⊘  {trimError(r.message)}", false);
            scroll.Controls.Add(new Panel { Height = Dpi.S(10), Top = y, BackColor = Color.Transparent });

            var footer = new Panel { BackColor = theme.surface, Dock = DockStyle.Bottom, Height = Dpi.S(58) };
            Button makeButton(string text, int width, Color back, Color fore, float points, FontStyle style = FontStyle.Regular)
            {
                var btn = uiHelpers.flatButton(text, back, fore, back == theme.danger ? null : theme.border);
                btn.Size = new Size(Dpi.S(width), Dpi.S(34));
                btn.Font = theme.f(theme.monoFont, points, style);
                footer.Controls.Add(btn);
                return btn;
            }

            var closeBtn = makeButton("Close", 100, theme.surface2, theme.textPri, 8.5f);
            closeBtn.Click   += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = closeBtn;
            CancelButton = closeBtn;

            var copyBtn = makeButton("⧉ Copy report", 120, theme.surface2, theme.textDim, 7.5f);
            copyBtn.Click += (s, e) =>
            {
                try { Clipboard.SetText(buildReport()); copyBtn.Text = "✔ Copied"; }
                catch (Exception ex) { sessionLog.write("CLIPBOARD", ex); }
            };

            Button retryBtn = null;
            if (fail > 0 && _allowRetry)
            {
                retryBtn = makeButton($"↺  Retry {fail} Failed", 150, theme.danger, theme.accentText, 8.5f, FontStyle.Bold);
                retryBtn.Click   += (s, e) => { DialogResult = DialogResult.Retry; Close(); };
            }

            // Positioned from the footer's real width. The old Anchor=Right was computed while
            // the footer was still its default 200px wide, which could push Close off-screen.
            void placeButtons()
            {
                int top = (footer.Height - closeBtn.Height) / 2;
                closeBtn.Location = new Point(footer.ClientSize.Width - Dpi.S(18) - closeBtn.Width, top);
                int x = closeBtn.Left - Dpi.S(10);
                if (retryBtn != null) { retryBtn.Location = new Point(x - retryBtn.Width, top); x = retryBtn.Left - Dpi.S(10); }
                copyBtn.Location = new Point(Dpi.S(18), top);
            }
            footer.Resize += (s, e) => placeButtons();

            Controls.AddRange(new Control[] { scrollHost, header, footer });
            ResumeLayout(true);
            placeButtons();
        }

        private string buildReport()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"{appInfo.name} {appInfo.version} — install report {DateTime.Now:yyyy-MM-dd HH:mm}");
            foreach (var r in _results.OrderBy(r => r.status).ThenBy(r => r.app.name))
                sb.AppendLine($"[{r.statusText}] {r.app.name}{(string.IsNullOrEmpty(r.app.wingetId) ? "" : $" ({r.app.wingetId})")}: {r.message}");
            return sb.ToString();
        }

        private Label makeSectionLabel(string text, Color color, int x, int y) => new Label
        {
            Text = text.ToUpperInvariant(), Font = theme.f(theme.monoFont, 7f, FontStyle.Bold),
            ForeColor = color, AutoSize = true, Top = y, Left = x + Dpi.S(2), BackColor = Color.Transparent
        };

        private Panel makeResultRow(string icon, string name, string statusText, Color statusColor, int x, int y, int width)
        {
            var row = new Panel { BackColor = theme.surface, Size = new Size(width, Dpi.S(32)), Top = y, Left = x };
            row.Paint += (s, e) =>
            {
                using var pen = new Pen(theme.border, 1);
                e.Graphics.DrawRectangle(pen, 0, 0, row.Width - 1, row.Height - 1);
            };
            row.Controls.Add(new Label
            {
                Text = icon, Font = theme.f(theme.emojiFont, 11f), UseMnemonic = false,
                AutoSize = false, Size = new Size(Dpi.S(28), Dpi.S(28)),
                Location = new Point(Dpi.S(4), Dpi.S(2)), BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter
            });
            var nameLbl = new Label
            {
                Text = name, Font = theme.f(theme.monoFont, 8.5f),
                ForeColor = theme.textPri, AutoSize = true, UseMnemonic = false,
                Location = new Point(Dpi.S(36), Dpi.S(8)), BackColor = Color.Transparent
            };
            row.Controls.Add(nameLbl);
            var statusLbl = new Label
            {
                Text = statusText, Font = theme.f(theme.monoFont, 7.5f),
                ForeColor = statusColor, AutoSize = false, AutoEllipsis = true, UseMnemonic = false,
                BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight
            };
            // Whatever is right of the name; long errors ellipsise instead of overlapping it.
            int statusLeft = Math.Max(nameLbl.Left + nameLbl.PreferredWidth + Dpi.S(12), width / 3);
            statusLbl.SetBounds(statusLeft, Dpi.S(6), Math.Max(Dpi.S(40), width - statusLeft - Dpi.S(10)), Dpi.S(20));
            row.Controls.Add(statusLbl);
            _tip.SetToolTip(statusLbl, statusText);
            return row;
        }

        private static string trimError(string msg) =>
            string.IsNullOrEmpty(msg) ? "Unknown error"
            : msg.Length > 48 ? msg.Substring(0, 45) + "..." : msg;
    }
}

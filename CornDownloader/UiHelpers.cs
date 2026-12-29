using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CornDownloader
{
    // Small construction helpers shared by the forms (same role as win11op's uiHelpers).
    internal static class uiHelpers
    {
        // The one flat button style. No border colour = borderless.
        public static Button flatButton(string text, Color back, Color fore, Color? border = null)
        {
            var btn = new Button
            {
                Text = text, BackColor = back, ForeColor = fore,
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = border.HasValue ? 1 : 0;
            if (border.HasValue) btn.FlatAppearance.BorderColor = border.Value;
            return btn;
        }
    }

    // RichTextBox with dark-mode scrollbars, for the log panels (same control as in win11op).
    internal class darkRichTextBox : RichTextBox
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode, EntryPoint = "SetWindowTheme")]
        private static extern int setWindowTheme(IntPtr hwnd, string app, string id);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            setWindowTheme(Handle, "DarkMode_Explorer", null);
        }
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using CornSystems;

namespace CornDownloader
{
    // Window icon. Prefers the icon embedded in the exe (Assets\CornDownloader.ico via
    // <ApplicationIcon>) so the title bar matches shortcuts and the taskbar; falls back
    // to drawing a corn glyph if the build had no icon.
    internal static class appIconBuilder
    {
        private static Icon _cached;
        private static int  _cachedSize;

        // Sized for the current DPI. ExtractAssociatedIcon only ever returns the 32px frame,
        // which Windows then upscaled (blurry) for the 150%+ title bar and Alt+Tab.
        public static Icon get()
        {
            int size = Math.Max(32, Dpi.S(32));
            if (_cached != null && _cachedSize == size) return _cached;
            _cachedSize = size;
            try
            {
                _cached = Icon.ExtractIcon(Application.ExecutablePath, 0, size)
                       ?? Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (_cached != null) return _cached;
            }
            catch (Exception ex) { sessionLog.write("ICON", ex); }
            _cached = draw(size);
            return _cached;
        }

        public static Icon draw(int size = 32)
        {
            using var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using var bgBrush = new SolidBrush(theme.surface);
                g.FillEllipse(bgBrush, 0, 0, size - 1, size - 1);

                using var ring = new Pen(theme.accent, size > 24 ? 1.5f : 1f);
                g.DrawEllipse(ring, 1, 1, size - 3, size - 3);

                float fs = size * 0.45f;
                using var font = new Font(theme.emojiFont, fs, GraphicsUnit.Pixel);
                using var sf   = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("🌽", font, Brushes.White, new RectangleF(0, 0, size, size), sf);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }

    // Numeric overlay badge on the taskbar button via ITaskbarList3.
    internal static class taskbarBadge
    {
        [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface iTaskbarList3
        {
            void hrInit();
            void addTab(IntPtr hwnd);
            void deleteTab(IntPtr hwnd);
            void activateTab(IntPtr hwnd);
            void setActiveAlt(IntPtr hwnd);
            void markFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fFullscreen);
            void setProgressValue(IntPtr hwnd, ulong ullCompleted, ulong ullTotal);
            void setProgressState(IntPtr hwnd, int tbpFlags);
            void registerTab(IntPtr hwndTab, IntPtr hwndMDI);
            void unregisterTab(IntPtr hwndTab);
            void setTabOrder(IntPtr hwndTab, IntPtr hwndInsertBefore);
            void setTabActive(IntPtr hwndTab, IntPtr hwndMDI, uint dwReserved);
            void thumbBarAddButtons(IntPtr hwnd, uint cButtons, IntPtr pButton);
            void thumbBarUpdateButtons(IntPtr hwnd, uint cButtons, IntPtr pButton);
            void thumbBarSetImageList(IntPtr hwnd, IntPtr himl);
            void setOverlayIcon(IntPtr hwnd, IntPtr hIcon, [MarshalAs(UnmanagedType.LPWStr)] string pszDescription);
            void setThumbnailTooltip(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string pszTip);
            void setThumbnailClip(IntPtr hwnd, ref Rectangle prcClip);
        }

        [ComImport, Guid("56fdf344-fd6d-11d0-958a-006097c9a090"),
         ClassInterface(ClassInterfaceType.None)]
        private class taskbarList { }

        private static readonly iTaskbarList3 _taskbar;

        static taskbarBadge()
        {
            try { _taskbar = (iTaskbarList3)new taskbarList(); _taskbar.hrInit(); }
            catch (Exception ex) { sessionLog.write("TASKBAR", ex); }
        }

        private const int tbpfNoProgress = 0, tbpfNormal = 2;

        // Green progress fill on the taskbar button during a batch. completed < 0 clears it.
        public static void setProgress(IntPtr hwnd, int completed, int total)
        {
            if (_taskbar == null || hwnd == IntPtr.Zero) return;
            try
            {
                if (completed < 0) { _taskbar.setProgressState(hwnd, tbpfNoProgress); return; }
                _taskbar.setProgressState(hwnd, tbpfNormal);
                _taskbar.setProgressValue(hwnd, (ulong)Math.Max(0, completed), (ulong)Math.Max(1, total));
            }
            catch (Exception ex) { sessionLog.write("TASKBAR", ex); }
        }

        // Pass 0 to clear the badge.
        public static void setCount(IntPtr hwnd, int count)
        {
            if (_taskbar == null || hwnd == IntPtr.Zero) return;
            try
            {
                if (count <= 0) { _taskbar.setOverlayIcon(hwnd, IntPtr.Zero, null); return; }

                // Overlay icons are drawn at the small-icon size, which grows with DPI.
                int sz = Math.Max(16, Dpi.S(16));
                using var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode     = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    using var bgBrush = new SolidBrush(theme.accent);
                    g.FillEllipse(bgBrush, 0, 0, sz - 1, sz - 1);

                    string label = count > 99 ? "99+" : count.ToString();
                    // Pixel-sized so the digits fill the circle at any overlay size.
                    float  fs    = sz * (label.Length > 2 ? 0.45f : label.Length > 1 ? 0.6f : 0.75f);
                    using var font = new Font(theme.monoFont, fs, FontStyle.Bold, GraphicsUnit.Pixel);
                    using var tb   = new SolidBrush(theme.accentText);
                    using var sf   = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(label, font, tb, new RectangleF(0, 0, sz, sz), sf);
                }

                var hIcon = bmp.GetHicon();
                try     { _taskbar.setOverlayIcon(hwnd, hIcon, $"{count} apps selected"); }
                finally { destroyIcon(hIcon); }
            }
            catch (Exception ex) { sessionLog.write("TASKBAR", ex); }
        }

        [DllImport("user32.dll", EntryPoint = "DestroyIcon")] private static extern bool destroyIcon(IntPtr hIcon);
    }
}

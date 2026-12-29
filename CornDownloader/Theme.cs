using System;
using System.Collections.Generic;
using System.Drawing;
using CornSystems;

namespace CornDownloader
{
    // One palette for every form and control. Previously MainForm, AppTile and
    // SummaryForm each carried their own copy (with drifting values for SUCCESS).
    internal static class Theme
    {
        public static readonly Color BG          = Color.FromArgb( 20,  32,  24);  // #142018  --field
        public static readonly Color BG2         = Color.FromArgb( 26,  42,  31);  // #1a2a1f  --field-2
        public static readonly Color SURFACE     = Color.FromArgb( 26,  42,  31);  // #1a2a1f  --field-2
        public static readonly Color SURFACE2    = Color.FromArgb( 34,  54,  41);  // #223629  --field-3
        public static readonly Color CARD        = Color.FromArgb( 26,  42,  31);  // #1a2a1f  --field-2
        public static readonly Color CARD_HOVER  = Color.FromArgb( 31,  49,  37);  // #1f3125  between --field-2 and --field-3
        public static readonly Color ACCENT_GLOW = Color.FromArgb( 54,  57,  31);  // #36391f  gold tint behind active chips
        public static readonly Color DRAWER      = Color.FromArgb( 16,  26,  19);  // #101a13  sunken, darker than --field

        public static readonly Color ACCENT      = Color.FromArgb(246, 196,  69);  // #f6c445  --kernel
        public static readonly Color ACCENT_DIM  = Color.FromArgb(224, 169,  31);  // #e0a91f  --kernel-deep
        public static readonly Color ACCENT_TEXT = Color.FromArgb( 29,  23,   5);  // #1d1705  --kernel-ink
        public static readonly Color METEOR      = Color.FromArgb(240, 163,  94);  // #f0a35e  attention orange
        public static readonly Color SKY_PURPLE  = Color.FromArgb(185, 168, 255);  // #b9a8ff  --sky  lavender

        public static readonly Color DUSK        = Color.FromArgb( 27,  21,  69);  // #1b1545  --dusk-deep  title bar, top bar
        public static readonly Color DUSK_LINE   = Color.FromArgb( 58,  48, 128);  // #3a3080  --dusk-line

        public static readonly Color SUCCESS     = Color.FromArgb( 34, 197,  94);  // #22c55e  green
        public static readonly Color WARNING     = Color.FromArgb(240, 163,  94);  // #f0a35e  orange, kept apart from the gold accent
        public static readonly Color DANGER      = Color.FromArgb(248, 113, 113);  // #f87171  red

        public static readonly Color BORDER      = Color.FromArgb( 47,  70,  54);  // #2f4636  --line
        public static readonly Color BORDER2     = Color.FromArgb( 70,  98,  81);  // #466251  --line-2

        public static readonly Color TEXT_PRI    = Color.FromArgb(238, 240, 220);  // #eef0dc  --husk
        public static readonly Color TEXT_SEC    = Color.FromArgb(184, 195, 173);  // #b8c3ad  --husk-dim
        public static readonly Color MUTED       = Color.FromArgb(142, 156, 135);  // #8e9c87  --husk-mute

        public const string MonoFont  = "Courier New";
        public const string EmojiFont = "Segoe UI Emoji";
        public const string UiFont    = "Segoe UI";

        // Every UI font goes through here. Sizes are still given in points, but the Font is
        // built in pixels for the monitor the window is on right now (Dpi.Current).
        // A plain point-size Font is rasterised at the *system* DPI GDI captured at logon,
        // so on a second monitor with different scaling the text came out too small or
        // too large next to controls that Dpi.S() had already rescaled.
        //
        // Cached and shared: fonts are immutable, and with ~10 labels per tile the catalog used
        // to allocate ~1,800 Font objects (plus their GDI handles) — again on every DPI change.
        // Callers must not Dispose the returned Font.
        public static Font Font(string family, float points, FontStyle style = FontStyle.Regular)
        {
            float px = (float)Math.Round(Dpi.S(points) * 96f / 72f, 2);
            var key  = (family, px, style);
            lock (_fonts)
            {
                if (!_fonts.TryGetValue(key, out var f))
                    _fonts[key] = f = new Font(family, px, style, GraphicsUnit.Pixel);
                return f;
            }
        }

        private static readonly Dictionary<(string, float, FontStyle), Font> _fonts = new();
    }
}

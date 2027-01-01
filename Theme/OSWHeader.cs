// =============================================================================
// OSWTools — Theme/OSWHeader.cs                                   ★ NEW FILE
//
// The style picker's header, for WinForms windows: Streamworks logo,
// OSUPHOENIX STREAMWORKS wordmark, the window's name, and a brushed silver line.
// One difference: the bar fades from black to dark red in the bottom right corner.
//
// USAGE (one line instead of a panel, a title label and a picture box):
//
//   Controls.Add(new OSWHeader("Leaderboard"));              // 64 high
//   Controls.Add(new OSWHeader("Leaderboard", 80, "v1.2"));  // height, small note on the right
//
// Add it AFTER the Fill control, like any docked header.
//
// HOW IT WORKS
//   The picker is a web page and this is a Windows window, so nothing can be
//   shared directly. Everything here is DRAWN, with the colors, sizes and fonts
//   from the picker's CSS (".top" and ".brand"). If you change the look there,
//   change it here too. That's one place now, not eight.
//
// FONTS
//   Graduate and Barlow Semi Condensed are embedded in the DLL, because Windows
//   doesn't have them. If they can't be loaded, similar Windows fonts are used.
//   Both are free to ship (SIL Open Font License, texts in Theme/Fonts).
// =============================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OSWTools.Theme
{
    public sealed class OSWHeader : Panel
    {
        // ── From the picker's CSS ────────────────────────────────────────────
        private static readonly Color RedHi  = OSWTheme.FC("#FF2B36");
        private static readonly Color Text1  = OSWTheme.FC("#EEEFF1");
        private static readonly Color Note1  = OSWTheme.FC("#9B9EA5");
        private static readonly Color Metal1 = OSWTheme.FC("#F3F4F6");
        private static readonly Color Metal2 = OSWTheme.FC("#BCC0C6");
        private static readonly Color Metal3 = OSWTheme.FC("#7C8189");

        // [GRADIENT] Bar color: black on the left, red in the bottom right corner.
        // Brighter red: raise the first two digits. RedStart = where the red begins
        // (0 = left edge, 1 = no red at all).
        private static readonly Color CornerRed = OSWTheme.FC("#780A0A");
        private const float RedStart = 0.4f;

        // The picker's bar is 68 pixels high. Every size below is for that height
        // and shrinks along with a lower bar. A higher bar centers it instead, and a
        // zoomed screen (125%, 150%...) makes it bigger.
        private const float DesignHeight = 68f;

        private readonly string _title, _note;

        /// <param name="title">The window's name. Shown in capitals.</param>
        /// <param name="height">Height of the bar in pixels.</param>
        /// <param name="note">Small gray text on the right, like a version. "" = none.</param>
        public OSWHeader(string title, int height = 64, string note = "")
        {
            _title = (title ?? "").ToUpperInvariant();
            _note  = note ?? "";
            Dock = DockStyle.Top;
            Height = height;
            BackColor = Color.Black;
            AccessibleName = title;                 // drawn text is invisible to screen readers, this isn't
            DoubleBuffered = true;                  // no flicker
            ResizeRedraw = true;                    // redraw everything when the window gets wider
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            float k = Math.Min(Height / DesignHeight, g.DpiY / 96f);
            float up = (Height - DesignHeight * k) / 2;
            PaintBar(g);                                             // [GRADIENT]
            g.SmoothingMode     = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode   = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // Logo (the embedded one, so no download and it works offline)
            float x = 18 * k, logo = 48 * k;
            Image img = OSWTheme.GetEmbeddedLogo();
            if (img != null)
            {
                g.DrawImage(img, new RectangleF(x, up + 10 * k, logo, logo));
                x += logo + 12 * k;
            }

            // Two lines of text next to it
            float right;
            using (var mark  = MakeFont(0, 15 * k))
            using (var title = MakeFont(1, 18 * k))
            {
                float gap = 15 * k * 0.08f, y = up + 15 * k;
                right = Spaced(g, "OSUPHOENIX ", mark, RedHi, x, y, gap);
                right = Spaced(g, "STREAMWORKS", mark, Metal2, right, y, gap);
                right = Math.Max(right, Spaced(g, _title, title, Text1, x, y + 18 * k, 18 * k * 0.06f));
            }

            // Note on the right, in the space that's left
            if (_note.Length > 0)
            {
                var room = RectangleF.FromLTRB(right + 16 * k, 4 * k, Width - 18 * k, Height - 6 * k);
                using (var brush = new SolidBrush(Note1))
                using (var f = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                    if (room.Width > 40) g.DrawString(_note, OSWTheme.FnSm, brush, room, f);
            }

            // Brushed silver line: a gradient with a faint light stripe every 3 pixels
            g.SmoothingMode   = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            int top = Height - 2;
            using (var a = new Pen(Metal1)) g.DrawLine(a, 0, top, Width, top);
            using (var b = new Pen(Mix(Metal2, Metal3))) g.DrawLine(b, 0, top + 1, Width, top + 1);
            using (var stripe = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
                for (int i = 0; i < Width; i += 3) g.FillRectangle(stripe, i, top, 1, 2);
        }

        // [GRADIENT] ForwardDiagonal runs from the top left to the bottom right
        // corner. The blend keeps it black until RedStart, so the logo and the
        // wordmark stay easy to read.
        private void PaintBar(Graphics g)
        {
            var bar = ClientRectangle;
            if (bar.Width < 1 || bar.Height < 1) return;             // a gradient can't be 0 wide (minimized window)
            using (var brush = new LinearGradientBrush(bar, Color.Black, CornerRed, LinearGradientMode.ForwardDiagonal))
            {
                brush.Blend = new Blend { Positions = new[] { 0f, RedStart, 1f }, Factors = new[] { 0f, 0f, 1f } };
                g.FillRectangle(brush, bar);
            }
        }

        private static Color Mix(Color a, Color b) { return Color.FromArgb((a.R + b.R) / 2, (a.G + b.G) / 2, (a.B + b.B) / 2); }

        // LEARNING NOTE: WinForms has no letter-spacing, so we draw one letter at a
        // time and move over by its width plus the gap. Returns where it ended.
        private static float Spaced(Graphics g, string text, Font font, Color color, float x, float y, float gap)
        {
            using (var brush = new SolidBrush(color))
            using (var f = new StringFormat(StringFormat.GenericTypographic))
            {
                f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;      // or a space would be 0 wide
                foreach (char c in text)
                {
                    string s = c.ToString();
                    g.DrawString(s, font, brush, x, y, f);
                    x += g.MeasureString(s, font, PointF.Empty, f).Width + gap;
                }
            }
            return x;
        }

        // ── Embedded fonts ───────────────────────────────────────────────────
        // Loaded once, on first use, and kept for as long as Streamer.bot runs.
        private static readonly string[] Files    = { "Graduate-Regular.ttf", "BarlowSemiCondensed-SemiBold.ttf" };
        private static readonly string[] Fallback = { "Rockwell", "Segoe UI Semibold" };
        private static readonly PrivateFontCollection[] _fonts = new PrivateFontCollection[Files.Length];
        private static readonly bool[] _tried = new bool[Files.Length];
        private static readonly object _lock = new object();

        private static Font MakeFont(int which, float pixels)
        {
            lock (_lock)
            {
                if (!_tried[which])
                {
                    _tried[which] = true;
                    try { _fonts[which] = LoadFont(Files[which]); }
                    catch { _fonts[which] = null; }          // cosmetic: never stop a window from opening
                }
                var set = _fonts[which];
                if (set != null && set.Families.Length > 0) return new Font(set.Families[0], pixels, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            return new Font(Fallback[which], pixels, FontStyle.Regular, GraphicsUnit.Pixel);   // missing too? Windows picks one
        }

        private static PrivateFontCollection LoadFont(string file)
        {
            Assembly asm = typeof(OSWHeader).Assembly;
            string name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(file, StringComparison.OrdinalIgnoreCase));
            if (name == null) return null;
            using (var stream = asm.GetManifestResourceStream(name))
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                byte[] bytes = copy.ToArray();
                // Windows keeps reading this memory while the font is in use, so
                // it's never freed on purpose (170 KB, once).
                IntPtr memory = Marshal.AllocCoTaskMem(bytes.Length);
                Marshal.Copy(bytes, 0, memory, bytes.Length);
                var set = new PrivateFontCollection();
                set.AddMemoryFont(memory, bytes.Length);
                return set;
            }
        }
    }
}

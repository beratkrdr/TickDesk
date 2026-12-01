using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TickDesk
{
    internal enum ThemeMode { System, Light, Dark }

    // Windows 11 tarzı renkler, yazı tipleri ve ölçekleme (yüksek DPI ekranlar için).
    // Açık/koyu tema ve vurgu rengi Windows ayarlarından okunur.
    internal static class Theme
    {
        public static float Scale = 1f;
        public static bool IsDark;

        public static Color Surface;        // pencere zemini
        public static Color Card;           // giriş kutusu, seçili sekme
        public static Color Hover;          // üzerine gelinen satır / düğme
        public static Color Pressed;        // seçili satır
        public static Color WindowBorder;
        public static Color Divider;
        public static Color Track;          // sekme kutusu zemini
        public static Color Text;
        public static Color Secondary;
        public static Color Tertiary;
        public static Color Accent;
        public static Color AccentText;     // vurgu rengi üstündeki yazı/simge
        public static Color AccentSoft;
        public static Color Danger;
        public static Color DangerSoft;
        public static Color InputBorder;
        public static Color InputBottom;
        public static Color InputFocusBack;
        public static Color MenuBack;
        public static Color MenuBorder;
        public static Color MenuHover;
        public static Color Scrollbar;
        public static Color CardHover;      // üzerine gelinen not kartı
        public static Color CardBorder;     // not kartı kenarı (koyu temada zeminle aynı)
        public static Color SegmentActive;  // seçili sekme
        public static Color Star;           // önemli işareti

        // Eski adlar (bazı yerlerde kullanılıyor)
        public static Color Muted { get { return Secondary; } }
        public static Color Faint { get { return Tertiary; } }
        public static Color Border { get { return WindowBorder; } }
        public static Color InputBack { get { return Card; } }

        public static Font Body, Bold, Small, SmallBold, Badge, Menu, Icon, IconSmall, IconTiny, IconLarge;

        public static int S(int v) { return (int)Math.Round(v * Scale); }
        public static float Sf(float v) { return v * Scale; }

        public static void Init(ThemeMode mode)
        {
            string body = FirstFont("Segoe UI Variable Text", "Segoe UI");
            string semi = FirstFont("Segoe UI Variable Text Semibold", "Segoe UI Semibold", body);
            Body = new Font(body, 10f);
            Bold = new Font(semi, 10f);
            Small = new Font(body, 8.75f);
            SmallBold = new Font(semi, 8.75f);
            Badge = new Font(semi, 7.5f);
            Menu = new Font(body, 9.5f);
            string icons = FirstFont("Segoe Fluent Icons", "Segoe MDL2 Assets", "Segoe UI Symbol");
            Icon = new Font(icons, 10f);
            IconSmall = new Font(icons, 8f);
            IconTiny = new Font(icons, 6.5f);
            IconLarge = new Font(icons, 22f);
            Apply(mode);
        }

        static string FirstFont(params string[] names)
        {
            using (InstalledFontCollection fonts = new InstalledFontCollection())
            {
                foreach (string n in names)
                    foreach (FontFamily f in fonts.Families)
                        if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) return f.Name;
            }
            return names[names.Length - 1];
        }

        // Tema renklerini (yeniden) hesaplar. Değiştiyse true döner.
        public static bool Apply(ThemeMode mode)
        {
            bool dark = mode == ThemeMode.Dark || (mode == ThemeMode.System && SystemUsesDark());
            Color accent = ReadAccent(dark);
            bool changed = dark != IsDark || accent != Accent || Surface.IsEmpty;
            IsDark = dark;
            Accent = accent;

            if (dark)
            {
                Surface = Rgb(0x20, 0x20, 0x20);
                Card = Rgb(0x2D, 0x2D, 0x2D);
                Hover = Rgb(0x2D, 0x2D, 0x2D);
                Pressed = Rgb(0x35, 0x35, 0x35);
                WindowBorder = Rgb(0x3A, 0x3A, 0x3A);
                Divider = Rgb(0x3A, 0x3A, 0x3A);
                Track = Rgb(0x2A, 0x2A, 0x2A);
                Text = Rgb(0xF5, 0xF5, 0xF5);
                Secondary = Rgb(0xC5, 0xC5, 0xC5);
                Tertiary = Rgb(0x9A, 0x9A, 0x9A);
                AccentText = Rgb(0x00, 0x00, 0x00);
                Danger = Rgb(0xFF, 0x99, 0xA4);
                InputBorder = Rgb(0x3A, 0x3A, 0x3A);
                InputBottom = Rgb(0x9A, 0x9A, 0x9A);
                InputFocusBack = Rgb(0x1F, 0x1F, 0x1F);
                MenuBack = Rgb(0x2C, 0x2C, 0x2C);
                MenuBorder = Rgb(0x45, 0x45, 0x45);
                MenuHover = Rgb(0x3A, 0x3A, 0x3A);
                Scrollbar = Rgb(0x8A, 0x8A, 0x8A);
                Card = Rgb(0x2B, 0x2B, 0x2B);
                CardHover = Rgb(0x32, 0x32, 0x32);
                CardBorder = Rgb(0x2B, 0x2B, 0x2B);
                SegmentActive = Rgb(0x45, 0x45, 0x45);
                Star = Rgb(0xFF, 0xC8, 0x3D);
                Track = Rgb(0x2C, 0x2C, 0x2C);
            }
            else
            {
                Surface = Rgb(0xF3, 0xF3, 0xF3);
                Card = Rgb(0xFF, 0xFF, 0xFF);
                Hover = Rgb(0xE9, 0xE9, 0xE9);
                Pressed = Rgb(0xE3, 0xE3, 0xE3);
                WindowBorder = Rgb(0xD9, 0xD9, 0xD9);
                Divider = Rgb(0xE0, 0xE0, 0xE0);
                Track = Rgb(0xE8, 0xE8, 0xE8);
                Text = Rgb(0x1B, 0x1B, 0x1B);
                Secondary = Rgb(0x5D, 0x5D, 0x5D);
                Tertiary = Rgb(0x8B, 0x8B, 0x8B);
                AccentText = Rgb(0xFF, 0xFF, 0xFF);
                Danger = Rgb(0xC4, 0x2B, 0x1C);
                InputBorder = Rgb(0xE1, 0xE1, 0xE1);
                InputBottom = Rgb(0x86, 0x86, 0x86);
                InputFocusBack = Rgb(0xFF, 0xFF, 0xFF);
                MenuBack = Rgb(0xF9, 0xF9, 0xF9);
                MenuBorder = Rgb(0xE0, 0xE0, 0xE0);
                MenuHover = Rgb(0xEC, 0xEC, 0xEC);
                Scrollbar = Rgb(0x8B, 0x8B, 0x8B);
                CardHover = Rgb(0xFA, 0xFA, 0xFA);
                CardBorder = Rgb(0xE5, 0xE5, 0xE5);
                SegmentActive = Rgb(0xFF, 0xFF, 0xFF);
                Star = Rgb(0xC8, 0x8A, 0x00);
            }
            AccentSoft = Blend(Accent, Surface, dark ? 0.22f : 0.14f);
            DangerSoft = Blend(Danger, Surface, 0.14f);
            return changed;
        }

        static Color Rgb(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        public static Color Blend(Color fg, Color bg, float a)
        {
            return Color.FromArgb(
                (int)Math.Round(fg.R * a + bg.R * (1 - a)),
                (int)Math.Round(fg.G * a + bg.G * (1 - a)),
                (int)Math.Round(fg.B * a + bg.B * (1 - a)));
        }

        static bool SystemUsesDark()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        // Windows'un vurgu rengi: açık temada koyu tonu, koyu temada açık tonu kullanılır (Windows 11 gibi)
        static Color ReadAccent(bool dark)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    byte[] p = k == null ? null : k.GetValue("AccentPalette") as byte[];
                    if (p != null && p.Length >= 32)
                    {
                        int i = (dark ? 1 : 4) * 4;
                        return Color.FromArgb(p[i], p[i + 1], p[i + 2]);
                    }
                }
            }
            catch { }
            return dark ? Rgb(0x60, 0xCD, 0xFF) : Rgb(0x00, 0x5F, 0xB8);
        }

        // ---------- Çizim yardımcıları ----------

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Rectangle r, float radius, Color c)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = RoundRect(r, radius))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, p);
            g.SmoothingMode = old;
        }

        public static void DrawRound(Graphics g, RectangleF r, float radius, Color c, float width)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = RoundRect(r, radius))
            using (Pen pen = new Pen(c, width))
                g.DrawPath(pen, p);
            g.SmoothingMode = old;
        }

        const TextFormatFlags GlyphFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                                           | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter;

        public static void DrawGlyph(Graphics g, string glyph, Font f, Rectangle r, Color c)
        {
            TextRenderer.DrawText(g, glyph, f, r, c, GlyphFlags);
        }

        // ---------- Menüler ----------

        public static void StyleMenu(ToolStripDropDown m)
        {
            m.Renderer = new ModernMenuRenderer();
            m.Font = Menu;
            m.Padding = new Padding(S(4), S(4), S(4), S(4));
            m.DropShadowEnabled = true;
            foreach (ToolStripItem it in m.Items) StyleMenuItem(it);
            m.Opened -= RoundMenuCorners;
            m.Opened += RoundMenuCorners;
        }

        static void StyleMenuItem(ToolStripItem it)
        {
            ToolStripMenuItem mi = it as ToolStripMenuItem;
            if (mi == null) return;
            mi.Padding = new Padding(S(4), S(5), S(4), S(5));
            if (mi.HasDropDownItems)
            {
                foreach (ToolStripItem sub in mi.DropDownItems) StyleMenuItem(sub);
                if (mi.HasDropDownItems)
                {
                    mi.DropDown.Renderer = new ModernMenuRenderer();
                    mi.DropDown.Padding = new Padding(S(4), S(4), S(4), S(4));
                    mi.DropDown.Opened -= RoundMenuCorners;
                    mi.DropDown.Opened += RoundMenuCorners;
                }
            }
        }

        static void RoundMenuCorners(object sender, EventArgs e)
        {
            Control c = sender as Control;
            if (c == null || !c.IsHandleCreated) return;
            try
            {
                int pref = 3;   // DWMWCP_ROUNDSMALL
                Native.DwmSetWindowAttribute(c.Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            }
            catch { }
        }
    }

    // Windows 11 benzeri menü çizimi (açık/koyu)
    internal class ModernMenuRenderer : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Theme.MenuBack);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            Rectangle r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (Pen p = new Pen(Theme.MenuBorder)) e.Graphics.DrawRectangle(p, r);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            Rectangle r = new Rectangle(Theme.S(2), Theme.S(1), e.Item.Width - Theme.S(4), e.Item.Height - Theme.S(2));
            Theme.FillRound(e.Graphics, r, Theme.Sf(4), Theme.MenuHover);
        }

        // Metin satır yüksekliğine göre dikeyde ortalanarak çizilir
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            ToolStripMenuItem mi = e.Item as ToolStripMenuItem;
            bool shortcut = mi != null && !string.IsNullOrEmpty(mi.ShortcutKeyDisplayString) && e.Text == mi.ShortcutKeyDisplayString;
            Color c = !e.Item.Enabled ? Theme.Tertiary : shortcut ? Theme.Tertiary : Theme.Text;
            Rectangle r = new Rectangle(e.TextRectangle.X, 0, e.TextRectangle.Width + Theme.S(4), e.Item.Height);
            TextFormatFlags f = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.HidePrefix
                                | TextFormatFlags.NoPadding | (shortcut ? TextFormatFlags.Right : TextFormatFlags.Left);
            if (shortcut) r = new Rectangle(e.TextRectangle.X - Theme.S(4), 0, e.TextRectangle.Width + Theme.S(4), e.Item.Height);
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, r, c, f);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen p = new Pen(Theme.Divider))
                e.Graphics.DrawLine(p, Theme.S(6), y, e.Item.Width - Theme.S(6), y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = new Rectangle(e.ImageRectangle.X, 0, e.ImageRectangle.Width, e.Item.Height);
            Theme.DrawGlyph(e.Graphics, Glyph.Check, Theme.IconSmall, r, Theme.Accent);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            Rectangle r = new Rectangle(e.ArrowRectangle.X, 0, e.ArrowRectangle.Width, e.Item != null ? e.Item.Height : e.ArrowRectangle.Height);
            Theme.DrawGlyph(e.Graphics, Glyph.ChevronRight, Theme.IconTiny, r, Theme.Secondary);
        }
    }

    // Tema renklerinde çizilen ipucu kutusu
    internal class ModernTip : ToolTip
    {
        string current = "";

        public ModernTip()
        {
            OwnerDraw = true;
            ShowAlways = true;
            Popup += OnPopup;
            Draw += OnDraw;
        }

        string TextFor(Control c)
        {
            string t = c == null ? "" : GetToolTip(c);
            return string.IsNullOrEmpty(t) ? current : t;
        }

        public void ShowText(string text, IWin32Window window, int x, int y, int duration)
        {
            current = text;
            Show(text, window, x, y, duration);
        }

        void OnPopup(object sender, PopupEventArgs e)
        {
            string t = TextFor(e.AssociatedControl);
            Size sz = TextRenderer.MeasureText(t, Theme.Small, Size.Empty, TextFormatFlags.NoPrefix);
            e.ToolTipSize = new Size(sz.Width + Theme.S(18), sz.Height + Theme.S(12));
        }

        void OnDraw(object sender, DrawToolTipEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.MenuBack);
            using (Pen p = new Pen(Theme.MenuBorder))
                g.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            TextRenderer.DrawText(g, e.ToolTipText, Theme.Small, e.Bounds, Theme.Text,
                TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }

    // Segoe Fluent / MDL2 simgeleri
    internal static class Glyph
    {
        public const string Pin = "";
        public const string Pinned = "";
        public const string More = "";
        public const string Minimize = "";
        public const string Close = "";
        public const string Add = "";
        public const string Check = "";
        public const string ChevronDown = "";
        public const string ChevronUp = "";
        public const string ChevronRight = "";
        public const string Undo = "";
        public const string Lock = "";
        public const string Desktop = "";
        public const string Search = "";
        public const string Star = "";
        public const string StarFill = "";
        public const string Copy = "";
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TickDesk
{
    // Ortak temel: çift tamponlu, kendi çizen kontrol
    internal class PaintedControl : Control
    {
        public PaintedControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
    }

    // ===================================================================================
    // Üst çubuk: segment sekmeler (sayaçlı) + yeni sekme (+), sağda ara, en üste sabitle, menü.
    // Sekmeler sığmazsa tek bir açılır seçiciye dönüşür. Boş alandan ya da sekmeden sürüklenir.
    // ===================================================================================
    internal class HeaderBar : PaintedControl
    {
        const TextFormatFlags TF = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                                   | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis;
        const TextFormatFlags TFC = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                                    | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter;

        readonly MainForm host;
        readonly ModernTip tip;
        readonly List<Rectangle> tabRects = new List<Rectangle>();
        readonly List<int> nameWidths = new List<int>();
        Rectangle trackRect, plusRect, searchRect, pinRect, menuRect;
        bool overflow;
        int segPad;
        int hoverTab = -1;
        string hoverBtn, downBtn;
        string tipText = "";
        bool dragArmed;
        Point downPoint;

        public HeaderBar(MainForm host, ModernTip tip)
        {
            this.host = host;
            this.tip = tip;
        }

        // Arama kutusu ve sekme adı düzenleme kutusunun yerleşeceği alan (düğmelerin solu)
        public Rectangle OverlayArea
        {
            get
            {
                Compute();
                int h = Theme.S(32);
                return new Rectangle(0, (Height - h) / 2, Math.Max(Theme.S(60), searchRect.X - Theme.S(6)), h);
            }
        }

        int NameWidth(Category c, bool active)
        {
            return TextRenderer.MeasureText(c.Name, active ? Theme.Bold : Theme.Body, Size.Empty, TF).Width;
        }

        int BadgeWidth(Category c)
        {
            int n = c.OpenCount;
            if (n == 0) return 0;
            int tw = TextRenderer.MeasureText(n.ToString(), Theme.Badge, Size.Empty, TFC).Width;
            return Math.Max(Theme.S(18), tw + Theme.S(10));
        }

        int SegmentWidth(Category c, bool active, int pad, int nameW)
        {
            int bw = BadgeWidth(c);
            return pad + nameW + (bw > 0 ? Theme.S(6) + bw : 0) + pad;
        }

        void Compute()
        {
            int b = Theme.S(28), gap = Theme.S(2);
            int by = (Height - Theme.S(32)) / 2;
            menuRect = new Rectangle(Width - b, by, b, Theme.S(32));
            pinRect = new Rectangle(menuRect.X - gap - b, by, b, Theme.S(32));
            searchRect = new Rectangle(pinRect.X - gap - b, by, b, Theme.S(32));

            int segH = Theme.S(30);
            int tp = Theme.S(3);
            int top = (Height - segH) / 2;
            int plusW = Theme.S(24);
            int avail = searchRect.X - Theme.S(8);
            List<Category> cats = host.Store.Categories;

            nameWidths.Clear();
            for (int i = 0; i < cats.Count; i++) nameWidths.Add(NameWidth(cats[i], i == host.ActiveTab));

            overflow = true;
            foreach (int pad in new int[] { Theme.S(12), Theme.S(8) })
            {
                int total = 2 * tp;
                for (int i = 0; i < cats.Count; i++) total += SegmentWidth(cats[i], i == host.ActiveTab, pad, nameWidths[i]);
                if (total + Theme.S(4) + plusW <= avail) { segPad = pad; overflow = false; break; }
            }

            tabRects.Clear();
            if (!overflow)
            {
                int x = tp;
                for (int i = 0; i < cats.Count; i++)
                {
                    int w = SegmentWidth(cats[i], i == host.ActiveTab, segPad, nameWidths[i]);
                    tabRects.Add(new Rectangle(x, top + tp, w, segH - 2 * tp));
                    x += w;
                }
                trackRect = new Rectangle(0, top, x + tp, segH);
                plusRect = new Rectangle(trackRect.Right + Theme.S(4), top + (segH - plusW) / 2, plusW, plusW);
            }
            else
            {
                // Tek seçici: etkin sekme adı + sayaç + aşağı ok
                segPad = Theme.S(10);
                Category c = host.Current;
                int chevron = Theme.S(18);
                int natural = SegmentWidth(c, true, segPad, nameWidths[host.ActiveTab]) + chevron;
                int w = Math.Min(natural, avail - 2 * tp);
                tabRects.Add(new Rectangle(tp, top + tp, w, segH - 2 * tp));
                trackRect = new Rectangle(0, top, w + 2 * tp, segH);
                plusRect = Rectangle.Empty;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Compute();
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);

            Theme.FillRound(g, trackRect, Theme.Sf(7), Theme.Track);
            if (!overflow)
            {
                for (int i = 0; i < tabRects.Count; i++)
                    DrawSegment(g, host.Store.Categories[i], tabRects[i], i == host.ActiveTab, i == hoverTab, nameWidths[i], false);
                DrawButton(g, plusRect, Glyph.Add, "plus", false, Theme.IconSmall);
            }
            else
            {
                Rectangle r = tabRects[0];
                DrawSegment(g, host.Current, r, true, hoverTab == 0, nameWidths[host.ActiveTab], true);
            }

            bool top = host.Mode == WindowMode.Top;
            DrawButton(g, searchRect, Glyph.Search, "search", host.SearchActive, Theme.Icon);
            DrawButton(g, pinRect, top ? Glyph.Pinned : Glyph.Pin, "pin", top, Theme.Icon);
            DrawButton(g, menuRect, Glyph.More, "menu", false, Theme.Icon);
        }

        void DrawSegment(Graphics g, Category c, Rectangle r, bool active, bool hover, int nameW, bool chevron)
        {
            if (active)
            {
                Theme.FillRound(g, r, Theme.Sf(5), hover && chevron ? Theme.Blend(Theme.SegmentActive, Theme.Track, 0.8f) : Theme.SegmentActive);
                if (!Theme.IsDark) Theme.DrawRound(g, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Theme.Sf(5), Theme.Divider, 1f);
            }
            else if (hover)
            {
                Theme.FillRound(g, r, Theme.Sf(5), Theme.Blend(Theme.SegmentActive, Theme.Track, 0.4f));
            }

            int bw = BadgeWidth(c);
            int chevronW = chevron ? Theme.S(18) : 0;
            int x = r.X + segPad;
            int maxName = r.Width - 2 * segPad - (bw > 0 ? Theme.S(6) + bw : 0) - chevronW;
            int nw = Math.Max(0, Math.Min(nameW, maxName));
            TextRenderer.DrawText(g, c.Name, active ? Theme.Bold : Theme.Body,
                new Rectangle(x, r.Y, nw + Theme.S(2), r.Height), active || hover ? Theme.Text : Theme.Secondary, TF);

            if (bw > 0)
            {
                int bh = Theme.S(16);
                Rectangle br = new Rectangle(x + nw + Theme.S(6), r.Y + (r.Height - bh) / 2, bw, bh);
                Theme.FillRound(g, br, bh / 2f, active ? Theme.Accent : Theme.Divider);
                TextRenderer.DrawText(g, c.OpenCount.ToString(), Theme.Badge, br, active ? Theme.AccentText : Theme.Secondary, TFC);
            }
            if (chevron)
                Theme.DrawGlyph(g, Glyph.ChevronDown, Theme.IconTiny, new Rectangle(r.Right - chevronW - Theme.S(4), r.Y, chevronW, r.Height), Theme.Secondary);
        }

        void DrawButton(Graphics g, Rectangle r, string glyph, string key, bool active, Font font)
        {
            if (r.IsEmpty) return;
            bool hover = hoverBtn == key;
            if (active) Theme.FillRound(g, r, Theme.Sf(6), hover ? Theme.Blend(Theme.Accent, Theme.Surface, 0.3f) : Theme.AccentSoft);
            else if (hover) Theme.FillRound(g, r, Theme.Sf(6), Theme.Hover);
            Theme.DrawGlyph(g, glyph, font, r, active ? Theme.Accent : hover ? Theme.Text : Theme.Secondary);
        }

        string ButtonAt(Point p)
        {
            if (menuRect.Contains(p)) return "menu";
            if (pinRect.Contains(p)) return "pin";
            if (searchRect.Contains(p)) return "search";
            if (!plusRect.IsEmpty && plusRect.Contains(p)) return "plus";
            return null;
        }

        int TabAt(Point p)
        {
            for (int i = 0; i < tabRects.Count; i++) if (tabRects[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragArmed && (e.Button & MouseButtons.Left) != 0)
            {
                Size ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - downPoint.X) > ds.Width || Math.Abs(e.Y - downPoint.Y) > ds.Height)
                {
                    dragArmed = false;
                    host.BeginDrag();
                    return;
                }
            }
            Compute();
            string b = ButtonAt(e.Location);
            int t = b == null ? TabAt(e.Location) : -1;
            Cursor = b != null || t >= 0 ? Cursors.Hand : Cursors.Default;
            if (b != hoverBtn || t != hoverTab)
            {
                hoverBtn = b;
                hoverTab = t;
                Invalidate();
                UpdateTip();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverBtn = null;
            hoverTab = -1;
            Invalidate();
            UpdateTip();
        }

        void UpdateTip()
        {
            string t = "";
            if (hoverBtn == "pin")
                t = host.Mode == WindowMode.Top ? "En üste sabitli (kaldırmak için tıkla)" : "En üste sabitle";
            else if (hoverBtn == "search") t = "Ara (Ctrl+F)";
            else if (hoverBtn == "plus") t = "Yeni sekme (Ctrl+T)";
            else if (hoverBtn == "menu") t = "Menü";
            else if (hoverTab >= 0 && !overflow) t = "Sağ tık: adlandır, taşı, sil";
            if (t != tipText)
            {
                tipText = t;
                tip.SetToolTip(this, t);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Compute();
            downBtn = null;
            dragArmed = false;
            int t = TabAt(e.Location);

            if (e.Button == MouseButtons.Right)
            {
                if (t >= 0) host.ShowTabMenu(overflow ? host.ActiveTab : t, PointToScreen(e.Location));
                else host.ShowMainMenu(this, e.Location);
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            string b = ButtonAt(e.Location);
            if (b != null) { downBtn = b; return; }

            if (t >= 0)
            {
                if (overflow)
                {
                    host.ShowTabList(PointToScreen(new Point(trackRect.X, trackRect.Bottom + Theme.S(2))));
                    return;
                }
                if (e.Clicks == 1) host.SelectTab(t);
                dragArmed = true;
                downPoint = e.Location;
                return;
            }
            host.BeginDrag();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int t = TabAt(e.Location);
            if (e.Button == MouseButtons.Left && t >= 0 && !overflow) host.BeginTabEdit(t);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragArmed = false;
            if (e.Button != MouseButtons.Left || downBtn == null) return;
            string b = ButtonAt(e.Location);
            string d = downBtn;
            downBtn = null;
            if (b != d) return;

            // En üste sabitle kapatılınca masaüstüne sabitli moda döner
            if (b == "pin") host.SetMode(host.Mode == WindowMode.Top ? WindowMode.Desktop : WindowMode.Top);
            else if (b == "search") host.ToggleSearch();
            else if (b == "plus") host.BeginTabEdit(-1);
            else if (b == "menu") host.ShowMainMenu(this, new Point(menuRect.Left, menuRect.Bottom + Theme.S(2)));
            UpdateTip();
        }
    }

    // ===================================================================================
    // Not listesi: tamamen kendi çizdiği, ince kaydırma çubuklu liste.
    // Satırlar TodoItem ya da DayHeader (gün ya da sekme başlığı) olabilir.
    // Açık notlar sürüklenerek sıralanabilir; yıldızla önemli işaretlenir.
    // ===================================================================================
    internal class TaskView : PaintedControl
    {
        const TextFormatFlags TF = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl
                                   | TextFormatFlags.Left | TextFormatFlags.Top;
        const TextFormatFlags TFL = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                                    | TextFormatFlags.VerticalCenter | TextFormatFlags.Left;
        const TextFormatFlags TFR = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                                    | TextFormatFlags.VerticalCenter | TextFormatFlags.Right;

        // Fare altındaki bölge
        const int PartNone = 0, PartCheck = 1, PartText = 2, PartDelete = 3, PartStar = 4, PartCopy = 5;

        readonly MainForm host;
        readonly List<object> rows = new List<object>();
        readonly List<int> tops = new List<int>();
        readonly List<int> heights = new List<int>();
        int contentHeight;
        int layoutWidth = -1;

        int scrollY, targetY;
        int selected = -1;
        int hoverIndex = -1;
        int hoverPart;
        bool mouseInside, barHot, barDragging;
        int dragStartY, dragStartScroll;
        DateTime lastScroll = DateTime.MinValue;

        // sürükle-bırak
        int pendingDrag = -1;
        Point pendingPoint;
        TodoItem dragItem;
        int dragIndex = -1, dragY, dropSlot = -1;

        readonly Timer scrollTimer, tipTimer, barTimer, autoScrollTimer;
        readonly ModernTip itemTip;
        int tipIndex = -1;

        public string EmptyTitle = "", EmptyText = "";

        public TaskView(MainForm host)
        {
            this.host = host;
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;

            scrollTimer = new Timer();
            scrollTimer.Interval = 15;
            scrollTimer.Tick += ScrollStep;

            tipTimer = new Timer();
            tipTimer.Interval = 700;
            tipTimer.Tick += TipTick;

            barTimer = new Timer();
            barTimer.Interval = 250;
            barTimer.Tick += delegate
            {
                if (!BarVisible) { barTimer.Stop(); Invalidate(BarArea); }
            };

            autoScrollTimer = new Timer();
            autoScrollTimer.Interval = 30;
            autoScrollTimer.Tick += AutoScrollTick;

            itemTip = new ModernTip();
        }

        // ---------- Veri ----------

        public int Count { get { return rows.Count; } }
        public int IndexOf(object o) { return rows.IndexOf(o); }

        public TodoItem ItemAt(int i)
        {
            return i >= 0 && i < rows.Count ? rows[i] as TodoItem : null;
        }

        public TodoItem SelectedItem { get { return ItemAt(selected); } }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                int v = value >= 0 && value < rows.Count && rows[value] is TodoItem ? value : -1;
                if (v == selected) { if (v >= 0) EnsureVisible(v); return; }
                selected = v;
                if (v >= 0) EnsureVisible(v);
                Invalidate();
            }
        }

        public void SetRows(List<object> newRows, object select, int selectIndex, bool resetScroll)
        {
            CancelDrag();
            rows.Clear();
            rows.AddRange(newRows);
            layoutWidth = -1;
            Relayout();
            if (resetScroll) { scrollY = targetY = 0; scrollTimer.Stop(); }
            ClampScroll();

            selected = -1;
            if (select != null) selected = rows.IndexOf(select);
            else if (selectIndex >= 0 && rows.Count > 0) selected = NearestItem(Math.Min(selectIndex, rows.Count - 1));
            if (selected >= 0) EnsureVisible(selected);
            UpdateHoverFromCursor();
            Invalidate();
        }

        int NearestItem(int i)
        {
            for (int k = i; k < rows.Count; k++) if (rows[k] is TodoItem) return k;
            for (int k = i - 1; k >= 0; k--) if (rows[k] is TodoItem) return k;
            return -1;
        }

        // ---------- Ölçüler ----------
        // Her not bir kart: kartlar arasında küçük boşluk, sağda kaydırma çubuğuna yer

        int LineHeight { get { return Theme.Body.Height; } }
        int PadY { get { return Theme.S(10); } }
        int Gap { get { return Theme.S(4); } }
        int CardLeft { get { return Theme.S(6); } }
        int CardWidth { get { return Math.Max(Theme.S(80), ClientSize.Width - CardLeft - Theme.S(10)); } }
        int TextInset { get { return Theme.S(40); } }
        int SlotSize { get { return Theme.S(26); } }

        // Açık notlarda metin kartın sağına kadar uzanır; yıldız ve sil düğmeleri üzerine gelince,
        // metnin üstünde yumuşak bir geçişle görünür. Önemli notlarda dolu yıldız hep görünür.
        // Biten notlarda sağda saat yazar.
        int RightReserve(TodoItem it)
        {
            if (it.Done) return Theme.S(54);
            return it.Starred ? Theme.S(38) : Theme.S(14);
        }

        int TextWidth(TodoItem it)
        {
            return Math.Max(Theme.S(40), CardWidth - TextInset - RightReserve(it));
        }

        void Relayout()
        {
            int w = ClientSize.Width;
            if (w == layoutWidth && heights.Count == rows.Count) return;
            layoutWidth = w;
            tops.Clear();
            heights.Clear();
            int y = Theme.S(2);
            // Ölçüm, çizimle aynı cihaz bağlamında yapılır ki satır kırılımları birebir tutsun
            Graphics g = IsHandleCreated ? CreateGraphics() : null;
            try
            {
                foreach (object o in rows)
                {
                    int h;
                    TodoItem it = o as TodoItem;
                    if (it == null) h = Theme.Small.Height + Theme.S(20);
                    else
                    {
                        string text = it.Text.Length == 0 ? " " : it.Text;
                        Size box = new Size(TextWidth(it), 100000);
                        Size sz = g != null ? TextRenderer.MeasureText(g, text, Theme.Body, box, TF)
                                            : TextRenderer.MeasureText(text, Theme.Body, box, TF);
                        h = Math.Max(sz.Height, LineHeight) + 2 * PadY + Gap;
                    }
                    tops.Add(y);
                    heights.Add(h);
                    y += h;
                }
            }
            finally { if (g != null) g.Dispose(); }
            contentHeight = y + Theme.S(6);
        }

        int MaxScroll { get { return Math.Max(0, contentHeight - ClientSize.Height); } }

        void ClampScroll()
        {
            scrollY = Math.Max(0, Math.Min(scrollY, MaxScroll));
            targetY = Math.Max(0, Math.Min(targetY, MaxScroll));
        }

        public Rectangle RowRect(int i)
        {
            if (i < 0 || i >= rows.Count) return Rectangle.Empty;
            return new Rectangle(0, tops[i] - scrollY, ClientSize.Width, heights[i]);
        }

        Rectangle CardRect(Rectangle b)
        {
            return new Rectangle(b.X + CardLeft, b.Y + Gap / 2, CardWidth, b.Height - Gap);
        }

        Rectangle CheckRect(Rectangle b)
        {
            Rectangle c = CardRect(b);
            int d = Theme.S(18);
            return new Rectangle(c.X + Theme.S(12), c.Y + PadY + (LineHeight - d) / 2, d, d);
        }

        Rectangle TextRect(Rectangle b, TodoItem it)
        {
            Rectangle c = CardRect(b);
            return new Rectangle(c.X + TextInset, c.Y + PadY, TextWidth(it), Math.Max(LineHeight, c.Height - 2 * PadY));
        }

        // Sağdan k. düğme yeri (0 = en sağ)
        Rectangle SlotRect(Rectangle b, int k)
        {
            Rectangle c = CardRect(b);
            int s = SlotSize;
            return new Rectangle(c.Right - Theme.S(6) - s - k * (s + Theme.S(2)), c.Y + PadY + (LineHeight - s) / 2, s, s);
        }

        Rectangle StarRect(Rectangle b) { return SlotRect(b, 0); }
        Rectangle DeleteRect(Rectangle b, TodoItem it) { return SlotRect(b, it.Done ? 0 : 1); }

        Rectangle TimeRect(Rectangle b)
        {
            Rectangle c = CardRect(b);
            int w = Theme.S(46);
            return new Rectangle(c.Right - w - Theme.S(12), c.Y + PadY, w, LineHeight);
        }

        Rectangle HeaderLabelRect(Rectangle b)
        {
            return new Rectangle(b.X + CardLeft + Theme.S(4), b.Bottom - Theme.Small.Height - Theme.S(6), CardWidth - Theme.S(8), Theme.Small.Height);
        }

        Rectangle CopyRect(Rectangle b)
        {
            Rectangle l = HeaderLabelRect(b);
            int w = TextRenderer.MeasureText("Kopyala", Theme.Small, Size.Empty, TFL).Width + Theme.S(26);
            return new Rectangle(l.Right - w + Theme.S(4), l.Y - Theme.S(4), w, l.Height + Theme.S(8));
        }

        public Rectangle TextBounds(int index)
        {
            TodoItem it = ItemAt(index);
            if (it == null) return Rectangle.Empty;
            EnsureVisible(index, false);
            return TextRect(RowRect(index), it);
        }

        // ---------- Kaydırma ----------

        public void EnsureVisible(int i) { EnsureVisible(i, true); }

        void EnsureVisible(int i, bool smooth)
        {
            if (i < 0 || i >= rows.Count) return;
            int top = tops[i], bottom = tops[i] + heights[i];
            int view = ClientSize.Height;
            int y = targetY;
            if (top < y) y = top - Theme.S(2);
            else if (bottom > y + view) y = bottom - view + Theme.S(4);
            ScrollTo(y, smooth);
        }

        public void ScrollToIndex(int i)
        {
            if (i < 0 || i >= rows.Count) return;
            if (tops[i] + heights[i] > scrollY + ClientSize.Height) ScrollTo(tops[i] - Theme.S(2), true);
        }

        void ScrollTo(int y, bool smooth)
        {
            targetY = Math.Max(0, Math.Min(y, MaxScroll));
            if (!smooth)
            {
                scrollY = targetY;
                scrollTimer.Stop();
                Invalidate();
                return;
            }
            if (targetY != scrollY) scrollTimer.Start();
        }

        void ScrollStep(object sender, EventArgs e)
        {
            int diff = targetY - scrollY;
            if (Math.Abs(diff) <= 1) { scrollY = targetY; scrollTimer.Stop(); UpdateHoverFromCursor(); }
            else scrollY += (int)Math.Round(diff * 0.35);
            lastScroll = DateTime.Now;
            Invalidate();
        }

        bool Scrollable { get { return contentHeight > ClientSize.Height; } }

        bool BarVisible
        {
            get { return Scrollable && (mouseInside || barDragging || (DateTime.Now - lastScroll).TotalMilliseconds < 1200); }
        }

        Rectangle BarArea { get { return new Rectangle(ClientSize.Width - Theme.S(14), 0, Theme.S(14), ClientSize.Height); } }

        Rectangle ThumbRect()
        {
            int trackTop = Theme.S(4), trackH = ClientSize.Height - Theme.S(8);
            int view = ClientSize.Height;
            int th = Math.Max(Theme.S(28), (int)((long)trackH * view / Math.Max(1, contentHeight)));
            th = Math.Min(th, trackH);
            int ty = trackTop + (MaxScroll == 0 ? 0 : (int)((long)(trackH - th) * scrollY / MaxScroll));
            int w = barHot || barDragging ? Theme.S(6) : Theme.S(3);
            return new Rectangle(ClientSize.Width - Theme.S(4) - w, ty, w, th);
        }

        // ---------- Çizim ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            Relayout();

            if (rows.Count == 0)
            {
                DrawEmpty(g);
                return;
            }

            List<int> order = dragItem != null ? DragOrder() : null;
            int openCount = order != null ? order.Count : 0;
            int y = openCount > 0 ? tops[0] - scrollY : 0;
            for (int i = 0; i < rows.Count; i++)
            {
                // Sürüklerken açık notlar canlı olarak yeni sıralarıyla çizilir
                int idx = i;
                Rectangle b;
                if (i < openCount)
                {
                    idx = order[i];
                    b = new Rectangle(0, y, ClientSize.Width, heights[idx]);
                    y += heights[idx];
                }
                else b = RowRect(i);
                if (b.Bottom < e.ClipRectangle.Top) continue;
                if (b.Top > e.ClipRectangle.Bottom) break;
                DayHeader hdr = rows[idx] as DayHeader;
                if (hdr != null) DrawHeader(g, idx, hdr, b);
                else if (dragItem != null && idx == dragIndex) DrawLifted(g, b);
                else DrawItem(g, idx, (TodoItem)rows[idx], b, false);
            }

            // Liste devam ediyorsa üst/alt kenarda yumuşak geçiş
            int fade = Theme.S(16);
            if (scrollY > 0) DrawFade(g, new Rectangle(0, 0, ClientSize.Width, fade), true);
            if (scrollY < MaxScroll) DrawFade(g, new Rectangle(0, ClientSize.Height - fade, ClientSize.Width, fade), false);

            if (BarVisible && dragItem == null)
            {
                Rectangle t = ThumbRect();
                Theme.FillRound(g, t, t.Width / 2f, Color.FromArgb(barHot || barDragging ? 200 : 140, Theme.Scrollbar));
            }
        }

        static void DrawFade(Graphics g, Rectangle r, bool top)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            Color solid = Theme.Surface, clear = Color.FromArgb(0, Theme.Surface);
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2),
                top ? solid : clear, top ? clear : solid, LinearGradientMode.Vertical))
                g.FillRectangle(b, r);
        }

        void DrawEmpty(Graphics g)
        {
            int cy = ClientSize.Height / 2;
            Rectangle ir = new Rectangle(0, cy - Theme.S(52), ClientSize.Width, Theme.S(40));
            Theme.DrawGlyph(g, Glyph.Check, Theme.IconLarge, ir, Theme.Blend(Theme.Tertiary, Theme.Surface, 0.6f));
            TextRenderer.DrawText(g, EmptyTitle, Theme.Bold, new Rectangle(0, cy - Theme.S(6), ClientSize.Width, Theme.S(22)),
                Theme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, EmptyText, Theme.Small, new Rectangle(Theme.S(8), cy + Theme.S(16), ClientSize.Width - Theme.S(16), Theme.S(20)),
                Theme.Tertiary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        void DrawHeader(Graphics g, int i, DayHeader hdr, Rectangle b)
        {
            Rectangle r = HeaderLabelRect(b);
            TextRenderer.DrawText(g, hdr.Label, Theme.SmallBold, r, Theme.Secondary, TFL);
            if (hdr.Copyable && i == hoverIndex)
            {
                // gün başlığının üzerine gelince: o günün bitenlerini kopyala
                Rectangle cr = CopyRect(b);
                bool hot = hoverPart == PartCopy;
                if (hot) Theme.FillRound(g, cr, Theme.Sf(5), Theme.Hover);
                Theme.DrawGlyph(g, Glyph.Copy, Theme.IconSmall, new Rectangle(cr.X + Theme.S(6), cr.Y, Theme.S(14), cr.Height), Theme.Accent);
                TextRenderer.DrawText(g, "Kopyala", Theme.Small, new Rectangle(cr.X + Theme.S(22), cr.Y, cr.Width - Theme.S(24), cr.Height), Theme.Accent, TFL);
            }
            else
            {
                TextRenderer.DrawText(g, hdr.Count.ToString(), Theme.Small, r, Theme.Tertiary, TFR);
            }
        }

        void DrawItem(Graphics g, int i, TodoItem it, Rectangle b, bool floating)
        {
            bool hover = !floating && i == hoverIndex && dragItem == null;
            bool sel = !floating && i == selected && Focused;
            Rectangle card = CardRect(b);

            // kart: biten notların kartı daha sönük
            Color cardBack = it.Done ? Theme.Blend(Theme.Card, Theme.Surface, 0.45f) : Theme.Card;
            Color under = hover || sel || floating ? Theme.CardHover : cardBack;
            Theme.FillRound(g, card, Theme.Sf(6), under);
            if (floating)
                Theme.DrawRound(g, new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1, card.Height - 1), Theme.Sf(6), Theme.Accent, 1.5f);
            else if (Theme.CardBorder != Theme.Card)
                Theme.DrawRound(g, new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1, card.Height - 1), Theme.Sf(6),
                    hover ? Theme.Blend(Theme.Tertiary, Theme.CardBorder, 0.35f) : Theme.CardBorder, 1f);
            if (sel)
            {
                int ph = Math.Min(Theme.S(16), card.Height - Theme.S(12));
                Theme.FillRound(g, new Rectangle(card.X + Theme.S(1), card.Y + (card.Height - ph) / 2, Theme.S(3), ph), Theme.Sf(1.5f), Theme.Accent);
            }

            // yuvarlak kutucuk
            Rectangle cb = CheckRect(b);
            bool checkHot = hover && hoverPart == PartCheck;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (it.Done)
            {
                using (SolidBrush fb = new SolidBrush(checkHot ? Theme.Blend(Theme.Accent, Theme.Surface, 0.75f) : Theme.Accent))
                    g.FillEllipse(fb, cb);
                DrawCheck(g, cb, Theme.AccentText);
            }
            else
            {
                if (checkHot)
                    using (SolidBrush hb = new SolidBrush(Theme.AccentSoft)) g.FillEllipse(hb, cb);
                using (Pen bp = new Pen(checkHot ? Theme.Accent : it.Starred ? Theme.Star : Theme.Tertiary, Theme.Sf(1.5f)))
                    g.DrawEllipse(bp, cb.X + 0.75f, cb.Y + 0.75f, cb.Width - 1.5f, cb.Height - 1.5f);
                if (checkHot) DrawCheck(g, cb, Theme.Accent);
            }
            g.SmoothingMode = old;

            // metin
            TextRenderer.DrawText(g, it.Text.Length == 0 ? " " : it.Text, Theme.Body, TextRect(b, it),
                it.Done ? Theme.Secondary : Theme.Text, TF);

            // sağ taraf
            if (it.Done)
            {
                if (hover)
                {
                    Rectangle dr = DeleteRect(b, it);
                    bool delHot = hoverPart == PartDelete;
                    if (delHot) Theme.FillRound(g, dr, Theme.Sf(5), Theme.DangerSoft);
                    Theme.DrawGlyph(g, Glyph.Close, Theme.IconSmall, dr, delHot ? Theme.Danger : Theme.Tertiary);
                }
                else if (it.DoneAt.HasValue)
                {
                    TextRenderer.DrawText(g, Fmt.Clock(it.DoneAt.Value), Theme.Small, TimeRect(b), Theme.Tertiary, TFR);
                }
                return;
            }

            Rectangle sr = StarRect(b);
            if (hover)
            {
                // düğmelerin altındaki metni yumuşakça sakla
                Rectangle dr = DeleteRect(b, it);
                int fadeW = Theme.S(24);
                int fx = dr.X - fadeW;
                using (LinearGradientBrush fb = new LinearGradientBrush(new Rectangle(fx - 1, card.Y, fadeW + 2, card.Height),
                    Color.FromArgb(0, under), under, LinearGradientMode.Horizontal))
                    g.FillRectangle(fb, new Rectangle(fx, card.Y + 1, fadeW, card.Height - 2));
                using (SolidBrush ub = new SolidBrush(under))
                    g.FillRectangle(ub, new Rectangle(dr.X, card.Y + 1, card.Right - Theme.S(4) - dr.X, card.Height - 2));

                bool delHot = hoverPart == PartDelete;
                if (delHot) Theme.FillRound(g, dr, Theme.Sf(5), Theme.DangerSoft);
                Theme.DrawGlyph(g, Glyph.Close, Theme.IconSmall, dr, delHot ? Theme.Danger : Theme.Tertiary);

                bool starHot = hoverPart == PartStar;
                if (starHot) Theme.FillRound(g, sr, Theme.Sf(5), Theme.Hover);
                Theme.DrawGlyph(g, it.Starred ? Glyph.StarFill : Glyph.Star, Theme.IconSmall, sr,
                    it.Starred ? Theme.Star : starHot ? Theme.Text : Theme.Tertiary);
            }
            else if (it.Starred)
            {
                Theme.DrawGlyph(g, Glyph.StarFill, Theme.IconSmall, sr, Theme.Star);
            }
        }

        static void DrawCheck(Graphics g, Rectangle cb, Color c)
        {
            using (Pen cp = new Pen(c, Theme.Sf(1.6f)))
            {
                cp.StartCap = LineCap.Round;
                cp.EndCap = LineCap.Round;
                cp.LineJoin = LineJoin.Round;
                g.DrawLines(cp, new PointF[] {
                    new PointF(cb.X + cb.Width * 0.29f, cb.Y + cb.Height * 0.52f),
                    new PointF(cb.X + cb.Width * 0.44f, cb.Y + cb.Height * 0.67f),
                    new PointF(cb.X + cb.Width * 0.72f, cb.Y + cb.Height * 0.36f) });
            }
        }

        // Sürüklenen not: hafif gölgeli, vurgu renkli kenarlı kart
        void DrawLifted(Graphics g, Rectangle b)
        {
            Rectangle card = CardRect(b);
            for (int k = 3; k >= 1; k--)
                Theme.FillRound(g, new Rectangle(card.X - k + Theme.S(1), card.Y - k + Theme.S(3), card.Width + 2 * k - Theme.S(2), card.Height + 2 * k),
                    Theme.Sf(6) + k, Color.FromArgb(Theme.IsDark ? 40 : 18, 0, 0, 0));
            DrawItem(g, dragIndex, dragItem, b, true);
        }

        // ---------- Sürükle-bırak ----------

        // Açık notlar listenin başında art arda durur (arama yokken)
        int OpenCount()
        {
            int n = 0;
            while (n < rows.Count)
            {
                TodoItem it = rows[n] as TodoItem;
                if (it == null || it.Done) break;
                n++;
            }
            return n;
        }

        // Sürüklenen not çıkarılmış listede bırakılacak yer (0..n-1)
        int ComputeTarget(int mouseY)
        {
            int n = OpenCount();
            int y = n > 0 ? tops[0] - scrollY : 0;
            int t = 0;
            for (int k = 0; k < n; k++)
            {
                if (k == dragIndex) continue;
                if (mouseY < y + heights[k] / 2) return t;
                y += heights[k];
                t++;
            }
            return t;
        }

        // Çizim sırası: sürüklenen not hedef yerine taşınmış hâli
        List<int> DragOrder()
        {
            int n = OpenCount();
            List<int> order = new List<int>();
            for (int k = 0; k < n; k++) if (k != dragIndex) order.Add(k);
            order.Insert(Math.Max(0, Math.Min(dropSlot, order.Count)), dragIndex);
            return order;
        }

        void BeginDrag(int index, Point p)
        {
            dragItem = ItemAt(index);
            if (dragItem == null) return;
            dragIndex = index;
            dragY = p.Y;
            dropSlot = ComputeTarget(p.Y);
            Capture = true;
            itemTip.Hide(this);
            tipTimer.Stop();
            host.CommitEdit();
            Cursor = Cursors.SizeAll;
            Invalidate();
        }

        void CancelDrag()
        {
            pendingDrag = -1;
            if (dragItem == null) return;
            dragItem = null;
            dragIndex = -1;
            dropSlot = -1;
            autoScrollTimer.Stop();
            Capture = false;
            Cursor = Cursors.Default;
            Invalidate();
        }

        void AutoScrollTick(object sender, EventArgs e)
        {
            if (dragItem == null) { autoScrollTimer.Stop(); return; }
            int edge = Theme.S(28);
            int step = 0;
            if (dragY < edge) step = -Theme.S(8);
            else if (dragY > ClientSize.Height - edge) step = Theme.S(8);
            if (step == 0) { autoScrollTimer.Stop(); return; }
            int before = scrollY;
            ScrollTo(scrollY + step, false);
            if (scrollY != before)
            {
                dropSlot = ComputeTarget(dragY);
                Invalidate();
            }
        }

        // ---------- Fare ----------

        void HitTest(Point p, out int index, out int part)
        {
            index = -1;
            part = PartNone;
            for (int i = 0; i < rows.Count; i++)
            {
                Rectangle b = RowRect(i);
                if (p.Y < b.Top) break;
                if (p.Y >= b.Bottom) continue;
                DayHeader hdr = rows[i] as DayHeader;
                if (hdr != null)
                {
                    if (!hdr.Copyable) return;
                    index = i;
                    part = CopyRect(b).Contains(p) ? PartCopy : PartNone;
                    return;
                }
                TodoItem it = (TodoItem)rows[i];
                index = i;
                if (p.X < CardLeft + TextInset - Theme.S(4)) part = PartCheck;
                else if (DeleteRect(b, it).Contains(p)) part = PartDelete;
                else if (!it.Done && StarRect(b).Contains(p)) part = PartStar;
                else part = PartText;
                return;
            }
        }

        void SetHover(int i, int part)
        {
            if (i == hoverIndex && part == hoverPart) return;
            int old = hoverIndex;
            hoverIndex = i;
            hoverPart = part;
            InvalidateRow(old);
            if (i != old)
            {
                InvalidateRow(i);
                RestartTip();
            }
        }

        void InvalidateRow(int i)
        {
            if (i >= 0 && i < rows.Count) Invalidate(RowRect(i));
        }

        public void ResetHover()
        {
            hoverIndex = -1;
            hoverPart = PartNone;
            RestartTip();
        }

        void UpdateHoverFromCursor()
        {
            if (!IsHandleCreated) return;
            Point p = PointToClient(Cursor.Position);
            if (!ClientRectangle.Contains(p) || barHot) { SetHover(-1, PartNone); return; }
            int i, part;
            HitTest(p, out i, out part);
            SetHover(i, part);
        }

        // Eklenme / bitme zamanı ipucu: notun üzerinde kısa süre durunca görünür
        void RestartTip()
        {
            tipTimer.Stop();
            if (tipIndex >= 0) { itemTip.Hide(this); tipIndex = -1; }
            if (hoverIndex >= 0 && ItemAt(hoverIndex) != null) tipTimer.Start();
        }

        void TipTick(object sender, EventArgs e)
        {
            tipTimer.Stop();
            TodoItem it = ItemAt(hoverIndex);
            if (it == null || dragItem != null) return;
            Point p = PointToClient(Cursor.Position);
            tipIndex = hoverIndex;
            itemTip.ShowText(Fmt.Tooltip(it), this, p.X + Theme.S(12), p.Y + Theme.S(20), 6000);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            mouseInside = true;
            Invalidate(BarArea);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            mouseInside = false;
            barHot = false;
            SetHover(-1, PartNone);
            if (dragItem == null) Cursor = Cursors.Default;
            Invalidate(BarArea);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (barDragging)
            {
                Rectangle t = ThumbRect();
                int trackH = ClientSize.Height - Theme.S(8);
                int range = Math.Max(1, trackH - t.Height);
                scrollY = targetY = Math.Max(0, Math.Min(MaxScroll, dragStartScroll + (int)((long)(e.Y - dragStartY) * MaxScroll / range)));
                Invalidate();
                return;
            }

            if (dragItem != null)
            {
                dragY = e.Y;
                int slot = ComputeTarget(e.Y);
                if (slot != dropSlot) dropSlot = slot;
                if (e.Y < Theme.S(28) || e.Y > ClientSize.Height - Theme.S(28)) autoScrollTimer.Start();
                Invalidate();
                return;
            }
            if (pendingDrag >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                Size ds = SystemInformation.DragSize;
                if (Math.Abs(e.Y - pendingPoint.Y) > ds.Height || Math.Abs(e.X - pendingPoint.X) > ds.Width)
                {
                    int idx = pendingDrag;
                    pendingDrag = -1;
                    BeginDrag(idx, pendingPoint);
                    dragY = e.Y;
                    dropSlot = ComputeTarget(e.Y);
                    Invalidate();
                    return;
                }
            }

            bool hot = Scrollable && e.X >= ClientSize.Width - Theme.S(14);
            if (hot != barHot) { barHot = hot; Invalidate(BarArea); }
            if (hot) { SetHover(-1, PartNone); Cursor = Cursors.Default; return; }

            int i, part;
            HitTest(e.Location, out i, out part);
            SetHover(i, part);
            Cursor = part == PartCheck || part == PartDelete || part == PartStar || part == PartCopy ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Focused) Focus();
            pendingDrag = -1;
            if (barHot && e.Button == MouseButtons.Left)
            {
                Rectangle t = ThumbRect();
                if (e.Y >= t.Top && e.Y <= t.Bottom)
                {
                    barDragging = true;
                    dragStartY = e.Y;
                    dragStartScroll = scrollY;
                    Capture = true;
                }
                else ScrollTo(scrollY + (e.Y < t.Top ? -1 : 1) * (ClientSize.Height - Theme.S(40)), true);
                return;
            }

            int i, part;
            HitTest(e.Location, out i, out part);
            if (i < 0) return;

            DayHeader hdr = rows[i] as DayHeader;
            if (hdr != null)
            {
                if (e.Button == MouseButtons.Left && part == PartCopy && e.Clicks == 1) host.CopyDay(hdr);
                return;
            }

            TodoItem it = ItemAt(i);
            if (e.Button == MouseButtons.Left && (part == PartCheck || part == PartDelete || part == PartStar))
            {
                // Çift tıklamada ikinci tık başka bir notu işaretlemesin diye yalnızca ilk tık sayılır
                if (e.Clicks == 1)
                {
                    int p = part;
                    host.BeginInvoke((MethodInvoker)delegate
                    {
                        if (p == PartCheck) host.ToggleDone(it, false);
                        else if (p == PartDelete) host.DeleteItem(it, false);
                        else host.ToggleStar(it);
                    });
                }
                return;
            }
            if (selected != i) { selected = i; Invalidate(); }
            if (e.Button == MouseButtons.Left && e.Clicks == 1 && !it.Done && host.CanReorder)
            {
                pendingDrag = i;
                pendingPoint = e.Location;
            }
            if (e.Button == MouseButtons.Right) host.ShowItemMenu(i, PointToScreen(e.Location));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pendingDrag = -1;
            if (barDragging)
            {
                barDragging = false;
                Capture = false;
                lastScroll = DateTime.Now;
                barTimer.Start();
                Invalidate();
                return;
            }
            if (dragItem != null)
            {
                TodoItem it = dragItem;
                int t = dropSlot, orig = dragIndex;
                CancelDrag();
                // hedef (sürüklenen çıkarılmış listede) → tüm açık listedeki "slot"
                if (e.Button == MouseButtons.Left && t >= 0 && t != orig) host.DropItem(it, t >= orig ? t + 1 : t);
                UpdateHoverFromCursor();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (dragItem != null && !Capture) CancelDrag();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int i, part;
            HitTest(e.Location, out i, out part);
            if (e.Button == MouseButtons.Left && ItemAt(i) != null && part == PartText) host.BeginEdit(i);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            host.CommitEdit();
            if (!Scrollable) return;
            ScrollTo(targetY - e.Delta * Theme.S(60) / 120, true);
            lastScroll = DateTime.Now;
            barTimer.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            layoutWidth = -1;
            Relayout();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
            ClampScroll();
            Invalidate();
        }

        // ---------- Klavye ----------

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.Home:
                case Keys.End:
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Enter:
                case Keys.Space:
                case Keys.Escape:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        int NextItem(int from, int dir)
        {
            for (int k = from + dir; k >= 0 && k < rows.Count; k += dir) if (rows[k] is TodoItem) return k;
            return -1;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (dragItem != null)
            {
                if (e.KeyCode == Keys.Escape) CancelDrag();
                Eat(e);
                return;
            }
            TodoItem it = SelectedItem;
            if (it != null)
            {
                if (e.KeyCode == Keys.Space && e.Modifiers == Keys.None) { host.ToggleDone(it, true); Eat(e); return; }
                if (e.KeyCode == Keys.Delete && e.Modifiers == Keys.None) { host.DeleteItem(it, true); Eat(e); return; }
                if ((e.KeyCode == Keys.F2 || e.KeyCode == Keys.Enter) && e.Modifiers == Keys.None) { host.BeginEdit(selected); Eat(e); return; }
                if (e.KeyCode == Keys.Up && e.Modifiers == Keys.Alt) { host.MoveItem(it, -1); Eat(e); return; }
                if (e.KeyCode == Keys.Down && e.Modifiers == Keys.Alt) { host.MoveItem(it, 1); Eat(e); return; }
            }
            if (e.Modifiers == Keys.None)
            {
                switch (e.KeyCode)
                {
                    case Keys.Up:
                        { int n = NextItem(selected < 0 ? rows.Count : selected, -1); if (n >= 0) SelectedIndex = n; Eat(e); return; }
                    case Keys.Down:
                        {
                            int n = NextItem(selected, 1);
                            if (n >= 0) SelectedIndex = n; else host.FocusInput();
                            Eat(e); return;
                        }
                    case Keys.Home:
                        { int n = NextItem(-1, 1); if (n >= 0) SelectedIndex = n; Eat(e); return; }
                    case Keys.End:
                        { int n = NextItem(rows.Count, -1); if (n >= 0) SelectedIndex = n; Eat(e); return; }
                    case Keys.PageUp:
                    case Keys.PageDown:
                        {
                            int dir = e.KeyCode == Keys.PageDown ? 1 : -1;
                            int goal = (selected >= 0 ? tops[selected] : scrollY) + dir * ClientSize.Height;
                            int best = selected;
                            for (int k = 0; k < rows.Count; k++)
                                if (rows[k] is TodoItem && (dir > 0 ? tops[k] <= goal : tops[k] >= goal)) { best = k; if (dir < 0) break; }
                            if (best >= 0) SelectedIndex = best;
                            Eat(e); return;
                        }
                    case Keys.Escape:
                        host.FocusInput(); Eat(e); return;
                }
            }
            base.OnKeyDown(e);
        }

        static void Eat(KeyEventArgs e)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        // Listedeyken bir harfe basılırsa doğrudan yeni not kutusuna yazılır
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && e.KeyChar != ' ')
            {
                host.TypeIntoInput(e.KeyChar);
                e.Handled = true;
                return;
            }
            base.OnKeyPress(e);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                scrollTimer.Dispose();
                tipTimer.Dispose();
                barTimer.Dispose();
                autoScrollTimer.Dispose();
                itemTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // ===================================================================================
    // Liste altındaki satır: solda bilgi, sağda sade bir düğme
    // ("3 tamamlandı · Bitenleri göster ⌄" ya da "Tamamlandı · Geri al")
    // ===================================================================================
    internal class FooterBar : PaintedControl
    {
        const TextFormatFlags TF = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                                   | TextFormatFlags.VerticalCenter | TextFormatFlags.Left;
        public string LeftText = "";
        public string LinkText = "";
        public string LinkGlyph = "";
        public event EventHandler LinkClicked;
        Rectangle linkRect;
        bool hoverLink, pressed;

        void Compute()
        {
            if (LinkText.Length == 0) { linkRect = Rectangle.Empty; hoverLink = false; return; }
            int tw = TextRenderer.MeasureText(LinkText, Theme.Small, Size.Empty, TF).Width;
            int gw = LinkGlyph.Length > 0 ? Theme.S(16) : 0;
            int w = Theme.S(10) + tw + gw + Theme.S(10);
            int h = Math.Min(Height, Theme.S(26));
            linkRect = new Rectangle(Width - w, (Height - h) / 2, w, h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Compute();
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            TextRenderer.DrawText(g, LeftText, Theme.Small,
                new Rectangle(Theme.S(10), 0, Math.Max(0, (linkRect.IsEmpty ? Width : linkRect.X) - Theme.S(14)), Height), Theme.Tertiary, TF);
            if (linkRect.IsEmpty) return;

            if (hoverLink) Theme.FillRound(g, linkRect, Theme.Sf(6), pressed ? Theme.Pressed : Theme.Hover);
            int tx = linkRect.X + Theme.S(10);
            int tw = TextRenderer.MeasureText(LinkText, Theme.Small, Size.Empty, TF).Width;
            TextRenderer.DrawText(g, LinkText, Theme.Small, new Rectangle(tx, linkRect.Y, tw + Theme.S(2), linkRect.Height), Theme.Accent, TF);
            if (LinkGlyph.Length > 0)
                Theme.DrawGlyph(g, LinkGlyph, Theme.IconSmall, new Rectangle(tx + tw + Theme.S(2), linkRect.Y, Theme.S(14), linkRect.Height), Theme.Accent);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Compute();
            bool h = linkRect.Contains(e.Location);
            Cursor = h ? Cursors.Hand : Cursors.Default;
            if (h != hoverLink) { hoverLink = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverLink || pressed) { hoverLink = false; pressed = false; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && hoverLink) { pressed = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool was = pressed;
            pressed = false;
            Invalidate();
            Compute();
            if (was && e.Button == MouseButtons.Left && linkRect.Contains(e.Location) && LinkClicked != null)
                LinkClicked(this, EventArgs.Empty);
        }
    }

    // ===================================================================================
    // Windows 11 tarzı metin kutusu çerçevesi (yeni not ve düzenleme kutusu için)
    // ===================================================================================
    internal class InputPanel : Panel
    {
        public TextBox Box;
        public bool ShowAddGlyph = true;
        public string LeadingGlyph = Glyph.Add;
        public bool AlwaysFocused;

        public InputPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public bool IsFocused { get { return AlwaysFocused || (Box != null && Box.Focused); } }

        public void Attach(TextBox box)
        {
            Box = box;
            Controls.Add(box);
            box.GotFocus += delegate { ApplyColors(); Invalidate(); };
            box.LostFocus += delegate { ApplyColors(); Invalidate(); };
            ApplyColors();
        }

        public void ApplyColors()
        {
            BackColor = Theme.Surface;
            if (Box == null) return;
            Box.BackColor = IsFocused ? Theme.InputFocusBack : Theme.Card;
            Box.ForeColor = Theme.Text;
        }

        public int LeftInset { get { return ShowAddGlyph ? Theme.S(34) : Theme.S(10); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Box == null) return;
            Box.SetBounds(LeftInset, (Height - Box.Height) / 2 - Theme.S(1),
                Math.Max(10, Width - LeftInset - Theme.S(10)), Box.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            bool focused = IsFocused;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            float rad = Theme.Sf(6);
            Theme.FillRound(g, r, rad, focused ? Theme.InputFocusBack : Theme.Card);
            Theme.DrawRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), rad, Theme.InputBorder, 1f);

            // Alt çizgi: odaktayken vurgu renginde ve kalın
            GraphicsState st = g.Save();
            int lh = focused ? Theme.S(2) : 1;
            g.SetClip(new Rectangle(0, Height - lh - 1, Width, lh + 1));
            Theme.DrawRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), rad,
                focused ? Theme.Accent : Theme.InputBottom, focused ? lh * 2f : 1f);
            g.Restore(st);

            if (ShowAddGlyph)
                Theme.DrawGlyph(g, LeadingGlyph, Theme.IconSmall, new Rectangle(Theme.S(10), 0, Theme.S(18), Height),
                    focused ? Theme.Accent : Theme.Tertiary);
        }
    }

    // Çok satırlı metin yapıştırılınca her satırı ayrı not yapar
    internal class InputBox : TextBox
    {
        public event Action<string[]> MultiLinePaste;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_PASTE && MultiLinePaste != null)
            {
                string t = null;
                try { if (Clipboard.ContainsText()) t = Clipboard.GetText(); }
                catch { }
                if (t != null && (t.IndexOf('\n') >= 0 || t.IndexOf('\r') >= 0))
                {
                    string[] lines = t.Split(new string[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries);
                    MultiLinePaste(lines);
                    return;
                }
            }
            base.WndProc(ref m);
        }
    }
}

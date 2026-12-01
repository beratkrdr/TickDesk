using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace TickDesk
{
    internal class MainForm : Form
    {
        readonly TrayApp app;
        public readonly Store Store;
        public readonly Settings Cfg;
        public int ActiveTab;
        public bool UserHidden;

        readonly HeaderBar header;
        readonly TaskView list;
        readonly FooterBar footer;
        readonly InputPanel inputPanel;
        readonly InputBox input;
        readonly InputPanel editFrame;
        readonly TextBox editBox;
        readonly InputPanel searchPanel;
        readonly TextBox searchBox;
        readonly ModernTip tip;
        readonly ContextMenuStrip itemMenu;

        readonly Timer undoTimer;
        readonly Timer desktopTimer;

        TodoItem editing;
        bool showDone;          // "Bitenleri göster" açık mı
        Action undoAction;      // son işlemi geri alma (Ctrl+Z)
        string noteText = "";   // alt satırda birkaç saniye görünen bildirim
        bool noteActive, noteHasUndo;
        string searchText;      // arama metni (boşsa arama yok)
        int editingTab = -2;    // düzenlenen sekme: -2 yok, -1 yeni sekme
        bool resetScrollNext;   // sekme değişince liste en üstten başlasın
        bool footerShown;       // Control.Visible pencere görünmeden false döndüğü için ayrı tutulur

        public MainForm(TrayApp app, Store store, Settings cfg)
        {
            this.app = app;
            Store = store;
            Cfg = cfg;

            Text = "TickDesk";
            Icon = app.AppIcon;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;   // üst kenara çift tıklayınca ekranı kaplamasın
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
            MinimumSize = new Size(Theme.S(220), Theme.S(180));

            tip = new ModernTip();
            itemMenu = new ContextMenuStrip();
            itemMenu.ShowImageMargin = false;

            header = new HeaderBar(this, tip);
            list = new TaskView(this);
            footer = new FooterBar();
            footer.Visible = false;
            footer.LinkClicked += delegate { FooterLinkClicked(); };

            undoTimer = new Timer();
            undoTimer.Interval = 6000;
            undoTimer.Tick += delegate
            {
                undoTimer.Stop();
                noteActive = false;
                UpdateChrome();
            };

            // Masaüstü modu için yedek kontrol (bkz. CheckDesktop)
            desktopTimer = new Timer();
            desktopTimer.Interval = 300;
            desktopTimer.Tick += delegate { CheckDesktop(); };

            inputPanel = new InputPanel();
            input = new InputBox();
            input.BorderStyle = BorderStyle.None;
            input.Font = Theme.Body;
            input.HandleCreated += delegate
            {
                Native.SendMessageStr(input.Handle, Native.EM_SETCUEBANNER, new IntPtr(1), "Not ekle, Enter'a bas");
            };
            input.KeyDown += Input_KeyDown;
            input.MultiLinePaste += AddLines;
            inputPanel.Click += delegate { FocusInput(); };
            inputPanel.Attach(input);

            // Not düzenlerken satırın üstünde açılan kutu
            editFrame = new InputPanel();
            editFrame.ShowAddGlyph = false;
            editFrame.AlwaysFocused = true;
            editFrame.Visible = false;
            editBox = new TextBox();
            editBox.BorderStyle = BorderStyle.None;
            editBox.Font = Theme.Body;
            editBox.KeyDown += EditBox_KeyDown;
            editBox.Leave += delegate { CommitEdit(); };
            editFrame.Attach(editBox);

            // Arama kutusu (Ctrl+F): üst çubuğun üzerinde açılır
            searchPanel = new InputPanel();
            searchPanel.LeadingGlyph = Glyph.Search;
            searchPanel.Visible = false;
            searchBox = new TextBox();
            searchBox.BorderStyle = BorderStyle.None;
            searchBox.Font = Theme.Body;
            searchBox.HandleCreated += delegate { SetCue(searchBox, "Tüm sekmelerde ara"); };
            searchBox.TextChanged += SearchBox_TextChanged;
            searchBox.KeyDown += SearchBox_KeyDown;
            searchPanel.Attach(searchBox);

            Controls.Add(header);
            Controls.Add(list);
            Controls.Add(footer);
            Controls.Add(inputPanel);
            Controls.Add(editFrame);
            Controls.Add(searchPanel);
            searchPanel.BringToFront();
            editFrame.BringToFront();

            ActiveTab = cfg.Tab;
            TopMost = cfg.Mode == WindowMode.Top;
            PlaceWindow();
            RefreshAll();
            LayoutUi();
        }

        public Category Current
        {
            get { ClampTab(); return Store.Categories[ActiveTab]; }
        }

        void ClampTab()
        {
            if (ActiveTab < 0 || ActiveTab >= Store.Categories.Count) ActiveTab = 0;
        }

        // ---------- Pencere davranışı ----------

        // Pencere masaüstüne bağlıdır; görev çubuğunda ve Alt+Tab'da görünmez.
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                IntPtr desktop = Native.FindWindow("Progman", null);
                if (desktop != IntPtr.Zero) cp.Parent = desktop;
                return cp;
            }
        }

        public WindowMode Mode { get { return Cfg.Mode; } }

        // ---------- Masaüstüne sabitle ----------
        // Masaüstü modunda pencere kendiliğinden öne çıkmaz (tıklasan da); diğer pencereler öne geldikçe
        // altında kalır. Masaüstü öne gelince ("Masaüstünü göster", Win+D, pencereleri küçültmek,
        // masaüstüne tıklamak) masaüstünün üstüne alınır, bir uygulamaya geçince yine onun arkasına iner.
        // İki yoldan izlenir: Windows'un "ön plandaki pencere değişti" olayı (anında) ve 300 ms'de bir
        // yapılan kontrol (olay kaçarsa ya da masaüstü katmanı pencereyi örterse).

        bool allowZ;          // z-sırasını kendimiz değiştirirken engeli kaldırır
        bool onDesktopTop;    // masaüstü göründüğü için şu an en üstte mi
        IntPtr lastForeground;

        static string Describe(IntPtr h)
        {
            if (h == IntPtr.Zero) return "(yok)";
            return Native.ClassOf(h) + (Native.IsTopMostWindow(h) ? " [üstte]" : "");
        }

        void SetZ(IntPtr insertAfter, string why)
        {
            if (!IsHandleCreated) return;
            allowZ = true;
            bool ok;
            try
            {
                ok = Native.SetWindowPos(Handle, insertAfter, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            finally { allowZ = false; }
            if (Diag.Enabled)
                Diag.Log(why + ": SetWindowPos(" + (insertAfter == Native.HWND_TOPMOST ? "TOPMOST" :
                    insertAfter == Native.HWND_NOTOPMOST ? "NOTOPMOST" : Describe(insertAfter)) + ") = " + ok +
                    (ok ? "" : " hata " + Marshal.GetLastWin32Error()) +
                    " | şimdi üstte=" + Native.IsTopMostWindow(Handle) + " görünür=" + Native.IsWindowVisible(Handle) +
                    " küçük=" + Native.IsIconic(Handle));
        }

        public void SetMode(WindowMode mode)
        {
            Diag.Log("Mod: " + mode);
            if (onDesktopTop)
            {
                onDesktopTop = false;
                SetZ(Native.HWND_NOTOPMOST, "mod değişti");
            }
            Cfg.Mode = WindowMode.Normal;   // önce z-sırası engelini kaldır
            TopMost = mode == WindowMode.Top;
            Cfg.Mode = mode;
            Cfg.Save();
            header.Invalidate();
            if (mode == WindowMode.Desktop) CheckDesktop();
        }

        bool DesktopModeActive
        {
            get { return Cfg.Mode == WindowMode.Desktop && Visible && IsHandleCreated && !UserHidden; }
        }

        // TrayApp çağırır (ve CheckDesktop): başka bir pencere öne geldiğinde
        public void OnForegroundChanged(IntPtr fg)
        {
            lastForeground = fg;
            if (!DesktopModeActive || fg == IntPtr.Zero || fg == Handle || Native.IsOwnProcess(fg)) return;

            if (Native.IsDesktopWindow(fg))
            {
                Diag.Log("Ön plan: " + Describe(fg) + " → masaüstü göründü");
                onDesktopTop = true;
                SetZ(Native.HWND_TOPMOST, "masaüstü öne geldi");
            }
            else if (onDesktopTop && !Native.IsTopMostWindow(fg))
            {
                // Görev çubuğu, Başlat, Alt+Tab gibi her zaman üstte duran pencereler yok sayılır
                Diag.Log("Ön plan: " + Describe(fg) + " → uygulamaya geçildi");
                onDesktopTop = false;
                SetZ(Native.HWND_NOTOPMOST, "uygulamaya geçildi");
                SetZ(fg, "uygulamanın arkasına");
            }
        }

        // Yedek kontrol: ön plan değişikliği kaçtıysa yakala; masaüstü katmanı pencereyi örtüyorsa üste çık
        void CheckDesktop()
        {
            if (!DesktopModeActive) return;
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != lastForeground) OnForegroundChanged(fg);

            IntPtr host = Native.FindDesktopIconHost();
            if (host != IntPtr.Zero && Native.IsWindowVisible(host) && !Native.IsAbove(Handle, host))
            {
                Diag.Log("Masaüstü katmanı (" + Describe(host) + ") pencereyi örtüyor, ön plan " + Describe(fg));
                onDesktopTop = true;
                SetZ(Native.HWND_TOPMOST, "örtülme düzeltmesi");
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            desktopTimer.Start();
            if (Cfg.Mode != WindowMode.Desktop) return;
            // Açılışta diğer pencerelerin önünde kalmasın
            IntPtr fg = Native.GetForegroundWindow();
            Diag.Log("Açıldı, mod=" + Cfg.Mode + ", ön plan " + Describe(fg));
            lastForeground = fg;
            if (fg == IntPtr.Zero || fg == Handle || Native.IsOwnProcess(fg)) { CheckDesktop(); return; }
            if (Native.IsDesktopWindow(fg)) OnForegroundChanged(fg);
            else if (!Native.IsTopMostWindow(fg)) SetZ(fg, "açılış");
            CheckDesktop();
        }

        // Açılışta odağı çalmasın
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int pref = Native.DWMWCP_ROUND;
                Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
                ApplyDwmColors();
                // Görev çubuğunun sağ köşesine gelip masaüstüne "göz atınca" da görünür kalsın
                int excluded = 1;
                Native.DwmSetWindowAttribute(Handle, Native.DWMWA_EXCLUDED_FROM_PEEK, ref excluded, sizeof(int));
            }
            catch { }
        }

        void ApplyDwmColors()
        {
            try
            {
                int dark = Theme.IsDark ? 1 : 0;
                Native.DwmSetWindowAttribute(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int color = ColorTranslator.ToWin32(Theme.WindowBorder);
                Native.DwmSetWindowAttribute(Handle, Native.DWMWA_BORDER_COLOR, ref color, sizeof(int));
            }
            catch { }
        }

        // Windows teması / vurgu rengi değişince (ya da menüden tema seçilince)
        public void ApplyTheme()
        {
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            inputPanel.ApplyColors();
            editFrame.ApplyColors();
            searchPanel.ApplyColors();
            if (IsHandleCreated) ApplyDwmColors();
            Theme.StyleMenu(itemMenu);
            Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                desktopTimer.Stop();
                undoTimer.Stop();
            }
            base.Dispose(disposing);
        }

        void PlaceWindow()
        {
            int w = Cfg.W > 0 ? Cfg.W : Theme.S(300);
            int h = Cfg.H > 0 ? Cfg.H : Theme.S(400);
            int x = Cfg.X, y = Cfg.Y;
            if (x == int.MinValue || y == int.MinValue)
            {
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                x = wa.Right - w - Theme.S(24);
                y = wa.Top + Theme.S(24);
            }
            // Kayıtlı konum artık bağlı olmayan bir ekrandaysa en yakın ekrana alınır
            Bounds = FitToScreen(new Rectangle(x, y, w, h));
        }

        // Pencereyi bulunduğu ekranın çalışma alanına (görev çubuğu hariç) sığdırır
        static Rectangle FitToScreen(Rectangle r)
        {
            Rectangle wa = Screen.FromRectangle(r).WorkingArea;
            int w = Math.Min(r.Width, wa.Width);
            int h = Math.Min(r.Height, wa.Height);
            int x = Math.Max(wa.Left, Math.Min(r.X, wa.Right - w));
            int y = Math.Max(wa.Top, Math.Min(r.Y, wa.Bottom - h));
            return new Rectangle(x, y, w, h);
        }

        // Ekran çözünürlüğü, ekran sayısı ya da görev çubuğu değişince çağrılır
        public void ClampToScreen()
        {
            if (WindowState != FormWindowState.Normal) return;
            Rectangle fit = FitToScreen(Bounds);
            if (fit != Bounds)
            {
                Bounds = fit;
                SaveBounds();
            }
        }

        // Taşıma başında pencerenin ve farenin konumu. Yeni konum her seferinde buradan hesaplanır;
        // Windows'un önerdiği dikdörtgen kullanılırsa kenara yapıştırma birikip pencereyi kilitliyordu.
        bool moving;
        Point moveStartCursor;
        Rectangle moveStartBounds;

        // Sürüklerken: fare hangi ekrandaysa o ekranın içinde tut, kenara yaklaşınca yapıştır
        void ClampMoving(ref Message m)
        {
            Native.RECT r = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
            Point cur = Cursor.Position;
            Rectangle wa = Screen.FromPoint(cur).WorkingArea;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            int x = r.Left, y = r.Top;
            if (moving)
            {
                x = moveStartBounds.X + (cur.X - moveStartCursor.X);
                y = moveStartBounds.Y + (cur.Y - moveStartCursor.Y);
                w = moveStartBounds.Width;
                h = moveStartBounds.Height;
            }
            int snap = Theme.S(8);
            if (Math.Abs(x - wa.Left) < snap) x = wa.Left;
            if (Math.Abs(x + w - wa.Right) < snap) x = wa.Right - w;
            if (Math.Abs(y - wa.Top) < snap) y = wa.Top;
            if (Math.Abs(y + h - wa.Bottom) < snap) y = wa.Bottom - h;
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - w));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - h));
            r.Left = x; r.Top = y; r.Right = x + w; r.Bottom = y + h;
            Marshal.StructureToPtr(r, m.LParam, false);
            m.Result = new IntPtr(1);
        }

        // Boyutlandırırken: kenarlar ekranın dışına çıkmasın
        void ClampSizing(ref Message m)
        {
            Native.RECT r = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
            Rectangle wa = Screen.FromRectangle(Bounds).WorkingArea;
            if (r.Left < wa.Left) r.Left = wa.Left;
            if (r.Top < wa.Top) r.Top = wa.Top;
            if (r.Right > wa.Right) r.Right = wa.Right;
            if (r.Bottom > wa.Bottom) r.Bottom = wa.Bottom;
            Marshal.StructureToPtr(r, m.LParam, false);
            m.Result = new IntPtr(1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(Theme.Surface);
            using (Pen p = new Pen(Theme.WindowBorder))
                e.Graphics.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            // Yedek önlem: bir şey pencereyi küçültürse sessizce geri aç
            if (WindowState == FormWindowState.Minimized && !UserHidden && IsHandleCreated)
            {
                Diag.Log("Pencere küçültüldü, geri açılıyor");
                BeginInvoke((MethodInvoker)delegate { Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE); });
                return;
            }
            LayoutUi();
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            SaveBounds();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if (!Cfg.Locked && m.Result.ToInt64() == Native.HTCLIENT)
                {
                    long lp = m.LParam.ToInt64();
                    Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                    int g = Theme.S(6);
                    bool l = p.X < g, r = p.X >= ClientSize.Width - g;
                    bool t = p.Y < g, b = p.Y >= ClientSize.Height - g;
                    // Üst kenar boyutlandırmaz, pencereyi taşır (ekranın tepesine yapışıkken tutması kolay olsun)
                    int hit = 0;
                    if (b && l) hit = Native.HTBOTTOMLEFT;
                    else if (b && r) hit = Native.HTBOTTOMRIGHT;
                    else if (t) hit = Native.HTCAPTION;
                    else if (l) hit = Native.HTLEFT;
                    else if (r) hit = Native.HTRIGHT;
                    else if (b) hit = Native.HTBOTTOM;
                    if (hit != 0) m.Result = new IntPtr(hit);
                }
                return;
            }
            if (m.Msg == Native.WM_ENTERSIZEMOVE)
            {
                moving = true;
                moveStartCursor = Cursor.Position;
                moveStartBounds = Bounds;
            }
            else if (m.Msg == Native.WM_EXITSIZEMOVE) moving = false;
            if (m.Msg == Native.WM_MOVING) { ClampMoving(ref m); return; }
            if (m.Msg == Native.WM_SIZING) { base.WndProc(ref m); ClampSizing(ref m); return; }
            if (m.Msg == Native.WM_WINDOWPOSCHANGING && Cfg != null && Cfg.Mode == WindowMode.Desktop && !allowZ)
            {
                // Masaüstü modu: tıklanınca bile diğer pencerelerin önüne çıkmasın
                Native.WINDOWPOS wp = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
                if ((wp.flags & Native.SWP_NOZORDER) == 0)
                {
                    wp.flags |= Native.SWP_NOZORDER;
                    Marshal.StructureToPtr(wp, m.LParam, false);
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            // notlar.md dışarıdan düzenlendiyse yeniden yükle
            if (editing == null && Store.ChangedOnDisk())
            {
                try
                {
                    Store.Load();
                    ClearUndo();
                    RefreshAll();
                }
                catch (Exception ex) { Program.Report(ex); }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !app.Exiting)
            {
                e.Cancel = true;   // Alt+F4 kapatmaz, tepsiye gizler
                HideToTray();
                return;
            }
            CommitEdit();
            SaveBounds();
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            int n = Store.Categories.Count;
            if (keyData == (Keys.Control | Keys.Tab)) { SelectTab((ActiveTab + 1) % n); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.Tab)) { SelectTab((ActiveTab - 1 + n) % n); return true; }
            if ((keyData & Keys.Modifiers) == Keys.Control)
            {
                Keys k = keyData & Keys.KeyCode;
                if (k >= Keys.D1 && k <= Keys.D9)
                {
                    int i = (int)k - (int)Keys.D1;
                    if (i < n) SelectTab(i);
                    return true;
                }
                if (k == Keys.N || k == Keys.L) { FocusInput(); return true; }
                if (k == Keys.F) { OpenSearch(); return true; }
                if (k == Keys.T) { BeginTabEdit(-1); return true; }
                if (k == Keys.I && list.Focused && list.SelectedItem != null) { ToggleStar(list.SelectedItem); return true; }
                if (k == Keys.Z && editing == null && !(input.Focused && input.TextLength > 0))
                {
                    if (Undo()) return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public void SaveBounds()
        {
            if (WindowState != FormWindowState.Normal) return;
            Cfg.X = Left;
            Cfg.Y = Top;
            Cfg.W = Width;
            Cfg.H = Height;
            Cfg.Save();
        }

        public void BeginDrag()
        {
            if (Cfg.Locked) return;
            Native.ReleaseCapture();
            Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, new IntPtr(Native.HTCAPTION), IntPtr.Zero);
        }

        public void SetLocked(bool on)
        {
            Cfg.Locked = on;
            Cfg.Save();
            header.Invalidate();
        }

        public void HideToTray()
        {
            CommitEdit();
            UserHidden = true;
            Hide();
            app.OnFormHidden();
        }

        // Ctrl+Alt+N / tepsi: her modda öne gelir. Masaüstü modunda başka pencereye geçince yine arkada kalır.
        public void ShowAndFocus()
        {
            UserHidden = false;
            allowZ = true;
            try
            {
                if (!Visible) Show();
                if (WindowState == FormWindowState.Minimized) Native.ShowWindow(Handle, Native.SW_RESTORE);
                Native.SetWindowPos(Handle, Native.HWND_TOP, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE);
                Activate();
            }
            finally { allowZ = false; }
            FocusInput();
        }

        public void ShowMainMenu(Control c, Point p)
        {
            app.Menu.Show(c, p);
        }

        // ---------- Düzen ----------

        void LayoutUi()
        {
            if (header == null || list == null || inputPanel == null) return;
            int m = Theme.S(6);
            int w = ClientSize.Width, h = ClientSize.Height;

            header.SetBounds(m + Theme.S(4), m + Theme.S(2), w - 2 * m - Theme.S(8), Theme.S(40));

            int ih = Theme.Body.Height + Theme.S(18);
            int iy = h - m - Theme.S(6) - ih;
            inputPanel.SetBounds(m + Theme.S(6), iy, w - 2 * m - Theme.S(12), ih);

            int bottom = iy - Theme.S(6);
            if (footerShown)
            {
                int fh = Theme.S(28);
                footer.SetBounds(m + Theme.S(2), bottom - fh, w - 2 * m - Theme.S(4), fh);
                bottom -= fh + Theme.S(2);
            }

            int top = header.Bottom + Theme.S(6);
            list.SetBounds(m, top, w - 2 * m, Math.Max(0, bottom - top));
            if (searchPanel != null && searchPanel.Visible) PositionOverlay(searchPanel);
            if (editingTab != -2) PositionOverlay(editFrame);
            else if (editing != null) CommitEdit();
        }

        // ---------- Liste ----------

        public void RefreshAll()
        {
            ClampTab();
            RefreshList(null, -1);
            UpdateChrome();
        }

        bool Filtering { get { return !string.IsNullOrEmpty(searchText); } }

        // Açık notlar üstte; "Bitenleri göster" açıksa altında bitenler gün gün.
        // Arama yapılırken tüm sekmelerdeki eşleşen notlar sekme başlıklarıyla listelenir.
        void RefreshList(TodoItem select, int selectIndex)
        {
            List<object> rows = new List<object>();
            if (Filtering)
            {
                string q = Fmt.Fold(searchText);
                foreach (Category c in Store.Categories)
                {
                    List<TodoItem> hits = new List<TodoItem>();
                    foreach (TodoItem it in c.Items) if (!it.Done && Fmt.Fold(it.Text).Contains(q)) hits.Add(it);
                    foreach (TodoItem it in Store.DoneByDate(c)) if (Fmt.Fold(it.Text).Contains(q)) hits.Add(it);
                    if (hits.Count == 0) continue;
                    DayHeader hdr = new DayHeader(c.Name);
                    hdr.Count = hits.Count;
                    rows.Add(hdr);
                    foreach (TodoItem it in hits) rows.Add(it);
                }
            }
            else
            {
                foreach (TodoItem it in Current.Items) if (!it.Done) rows.Add(it);
                if (showDone)
                {
                    DayHeader hdr = null;
                    DateTime hdrKey = DateTime.MaxValue;
                    foreach (TodoItem it in Store.DoneByDate(Current))
                    {
                        DateTime key = it.DoneAt.HasValue ? it.DoneAt.Value.Date : DateTime.MinValue;
                        if (hdr == null || key != hdrKey)
                        {
                            hdr = new DayHeader(key == DateTime.MinValue ? "Tarihsiz" : Fmt.DayLong(key));
                            if (key != DateTime.MinValue) hdr.Day = key;
                            hdrKey = key;
                            rows.Add(hdr);
                        }
                        hdr.Count++;
                        rows.Add(it);
                    }
                }
            }
            list.SetRows(rows, select, selectIndex, resetScrollNext);
            resetScrollNext = false;
        }

        void UpdateChrome()
        {
            int done = Current.DoneCount;
            bool showFooter;
            if (noteActive)
            {
                footer.LeftText = noteText;
                footer.LinkText = noteHasUndo ? "Geri al" : "";
                footer.LinkGlyph = noteHasUndo ? Glyph.Undo : "";
                showFooter = true;
            }
            else if (Filtering)
            {
                int n = 0;
                for (int i = 0; i < list.Count; i++) if (list.ItemAt(i) != null) n++;
                footer.LeftText = n == 0 ? "" : n + " sonuç";
                footer.LinkText = "Aramayı kapat";
                footer.LinkGlyph = Glyph.Close;
                showFooter = true;
            }
            else
            {
                footer.LeftText = done + " tamamlandı";
                footer.LinkText = showDone ? "Bitenleri gizle" : "Bitenleri göster";
                footer.LinkGlyph = showDone ? Glyph.ChevronUp : Glyph.ChevronDown;
                showFooter = done > 0;
            }
            if (footerShown != showFooter)
            {
                footerShown = showFooter;
                footer.Visible = showFooter;
                LayoutUi();
            }
            footer.Invalidate();
            header.Invalidate();

            if (Filtering)
            {
                list.EmptyTitle = "Sonuç yok";
                list.EmptyText = "“" + searchText + "” hiçbir notta geçmiyor";
            }
            else if (Current.Items.Count == 0)
            {
                list.EmptyTitle = "Henüz not yok";
                list.EmptyText = "Aşağıya yazıp Enter'a bas";
            }
            else
            {
                list.EmptyTitle = "Hepsi tamam";
                list.EmptyText = "Açık not kalmadı";
            }
            list.Invalidate();
        }

        void FooterLinkClicked()
        {
            if (noteActive && noteHasUndo) Undo();
            else if (noteActive) { noteActive = false; UpdateChrome(); }
            else if (Filtering) CloseSearch();
            else SetShowDone(!showDone);
        }

        void SetShowDone(bool on)
        {
            CommitEdit();
            showDone = on;
            RefreshList(null, -1);
            UpdateChrome();
            if (on)
            {
                // Bitenlerin başladığı yer görünmüyorsa oraya kaydır
                for (int i = 0; i < list.Count; i++)
                {
                    if (list.ItemAt(i) == null) { list.ScrollToIndex(i); break; }
                }
            }
        }

        void Persist()
        {
            try { Store.Save(); }
            catch (Exception ex)
            {
                Program.Report(ex);
                app.Notify("Notlar kaydedilemedi: " + ex.Message);
            }
        }

        void Changed(TodoItem select, int selectIndex)
        {
            Persist();
            RefreshList(select, selectIndex);
            UpdateChrome();
        }

        public void SelectTab(int i)
        {
            if (i < 0 || i >= Store.Categories.Count || i == ActiveTab) return;
            CommitEdit();
            ClearUndo();
            ActiveTab = i;
            Cfg.Tab = i;
            Cfg.Save();
            resetScrollNext = true;
            RefreshAll();
        }

        public void FocusInput()
        {
            input.Focus();
            input.SelectionStart = input.TextLength;
        }

        public void TypeIntoInput(char c)
        {
            FocusInput();
            input.SelectedText = c.ToString();
        }

        void Input_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                AddFromInput();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                input.Clear();
            }
            else if (e.KeyCode == Keys.Up && e.Modifiers == Keys.None && list.Count > 0)
            {
                e.SuppressKeyPress = true;
                list.Focus();
                list.SelectedIndex = list.Count - 1;
            }
            else if (e.KeyCode == Keys.Back && e.Modifiers == Keys.Control)
            {
                e.SuppressKeyPress = true;
                DeletePreviousWord(input);
            }
        }

        // Ctrl+Backspace: önceki kelimeyi sil
        static void DeletePreviousWord(TextBox box)
        {
            int end = box.SelectionStart;
            if (box.SelectionLength > 0) { box.SelectedText = ""; return; }
            int start = end;
            while (start > 0 && char.IsWhiteSpace(box.Text[start - 1])) start--;
            while (start > 0 && !char.IsWhiteSpace(box.Text[start - 1])) start--;
            box.Select(start, end - start);
            box.SelectedText = "";
        }

        void AddFromInput()
        {
            string t = Store.CleanText(input.Text);
            if (t.Length == 0) return;
            TodoItem it = Store.Add(Current, t);
            input.Clear();
            if (Filtering) CloseSearch();
            Changed(it, -1);
        }

        void AddLines(string[] lines)
        {
            TodoItem last = null;
            foreach (string l in lines)
            {
                string t = Store.CleanPastedLine(l);
                if (t.Length > 0) last = Store.Add(Current, t);
            }
            if (last == null) return;
            if (Filtering) CloseSearch();
            Changed(last, -1);
        }

        // İşlemler notun kendi sekmesinde yapılır (arama sonuçlarında başka sekmeden olabilir)
        Category OwnerOf(TodoItem it)
        {
            Category c = Store.Owner(it);
            return c ?? Current;
        }

        // Tamamlanan not hemen gizlenir; birkaç saniye "Tamamlandı · Geri al" görünür
        public void ToggleDone(TodoItem it, bool keyboard)
        {
            if (it == null) return;
            int idx = list.IndexOf(it);
            Category cat = OwnerOf(it);
            if (!it.Done)
            {
                int pos = cat.Items.IndexOf(it);
                Store.SetDone(cat, it, true);
                SetUndo("Tamamlandı", delegate
                {
                    if (cat.Items.Contains(it) && it.Done) Store.Reopen(cat, it, pos);
                    ShowCategory(cat);
                });
            }
            else
            {
                Store.SetDone(cat, it, false);
            }
            Changed(null, keyboard ? idx : -1);
        }

        public void DeleteItem(TodoItem it, bool keyboard)
        {
            if (it == null) return;
            int idx = list.IndexOf(it);
            Category cat = OwnerOf(it);
            int pos = cat.Items.IndexOf(it);
            cat.Items.Remove(it);
            SetUndo("Silindi", delegate
            {
                if (!cat.Items.Contains(it)) cat.Items.Insert(Math.Min(pos, cat.Items.Count), it);
                Store.Normalize(cat);
                ShowCategory(cat);
            });
            Changed(null, keyboard ? idx : -1);
        }

        public void ToggleStar(TodoItem it)
        {
            if (it == null || it.Done) return;
            Store.ToggleStar(OwnerOf(it), it);
            Changed(it, -1);
        }

        public void MoveItem(TodoItem it, int dir)
        {
            if (it == null || it.Done || Filtering) return;
            if (Store.Move(OwnerOf(it), it, dir)) Changed(it, -1);
        }

        // Sürükle-bırak yalnızca arama yokken ve açık notlarda
        public bool CanReorder { get { return !Filtering; } }

        public void DropItem(TodoItem it, int slot)
        {
            if (it == null || it.Done || Filtering) return;
            Store.Drop(OwnerOf(it), it, slot);
            Changed(it, -1);
        }

        void MoveToCategory(TodoItem it, Category target)
        {
            Category from = OwnerOf(it);
            Store.MoveTo(from, it, target);
            Flash("“" + target.Name + "” sekmesine taşındı");
            Changed(null, -1);
        }

        public void ClearDone()
        {
            int n = Current.DoneCount;
            if (n == 0) return;
            DialogResult r = MessageBox.Show(this, n + " tamamlanmış not silinsin mi?", "TickDesk",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (r != DialogResult.Yes) return;
            Category cat = Current;
            List<TodoItem> removed = cat.Items.FindAll(delegate(TodoItem x) { return x.Done; });
            Store.ClearDone(cat);
            SetUndo("Bitenler silindi", delegate
            {
                foreach (TodoItem x in removed) if (!cat.Items.Contains(x)) cat.Items.Add(x);
                Store.Normalize(cat);
                ShowCategory(cat);
            });
            Changed(null, -1);
        }

        void ShowCategory(Category cat)
        {
            int i = Store.Categories.IndexOf(cat);
            if (i >= 0 && i != ActiveTab)
            {
                ActiveTab = i;
                Cfg.Tab = i;
                resetScrollNext = true;
            }
        }

        // ---------- Bitenleri kopyala ----------

        // [from, to) aralığında biten notları panoya düz liste olarak kopyalar
        public void CopyDone(DateTime from, DateTime to, string title)
        {
            Category cat = Current;
            List<TodoItem> items = new List<TodoItem>();
            foreach (TodoItem it in Store.DoneByDate(cat))
                if (it.DoneAt.HasValue && it.DoneAt.Value >= from && it.DoneAt.Value < to) items.Add(it);
            if (items.Count == 0)
            {
                Flash(title + " biten not yok");
                return;
            }
            items.Reverse();   // eskiden yeniye

            StringBuilder sb = new StringBuilder();
            bool multiDay = (to - from).TotalDays > 1.01;
            if (multiDay)
            {
                sb.Append(title).Append(" tamamlananlar (").Append(cat.Name).Append(")\r\n");
                DateTime day = DateTime.MinValue;
                foreach (TodoItem it in items)
                {
                    if (it.DoneAt.Value.Date != day)
                    {
                        day = it.DoneAt.Value.Date;
                        sb.Append("\r\n").Append(Fmt.FullDate(day)).Append("\r\n");
                    }
                    sb.Append("- ").Append(it.Text).Append("\r\n");
                }
            }
            else
            {
                sb.Append(Fmt.FullDate(from)).Append(" — tamamlananlar (").Append(cat.Name).Append(")\r\n");
                foreach (TodoItem it in items) sb.Append("- ").Append(it.Text).Append("\r\n");
            }

            try
            {
                Clipboard.SetText(sb.ToString().TrimEnd());
                Flash(items.Count + " not panoya kopyalandı");
            }
            catch (Exception ex)
            {
                Program.Report(ex);
                Flash("Panoya kopyalanamadı");
            }
        }

        public void CopyToday() { CopyDone(DateTime.Today, DateTime.Today.AddDays(1), "Bugün"); }
        public void CopyYesterday() { CopyDone(DateTime.Today.AddDays(-1), DateTime.Today, "Dün"); }

        public void CopyThisWeek()
        {
            int sinceMonday = ((int)DateTime.Today.DayOfWeek + 6) % 7;
            CopyDone(DateTime.Today.AddDays(-sinceMonday), DateTime.Today.AddDays(1), "Bu hafta");
        }

        public void CopyDay(DayHeader hdr)
        {
            if (hdr == null || !hdr.Day.HasValue) return;
            DateTime d = hdr.Day.Value;
            CopyDone(d, d.AddDays(1), hdr.Label);
        }

        // ---------- Alt satır bildirimi ve geri al ----------

        void SetUndo(string text, Action action)
        {
            undoAction = action;
            ShowNote(text, true);
        }

        void Flash(string text)
        {
            ShowNote(text, false);
        }

        void ShowNote(string text, bool withUndo)
        {
            noteText = text;
            noteHasUndo = withUndo;
            noteActive = true;
            undoTimer.Stop();
            undoTimer.Start();
            UpdateChrome();
        }

        void ClearUndo()
        {
            undoAction = null;
            noteActive = false;
            undoTimer.Stop();
        }

        bool Undo()
        {
            Action a = undoAction;
            ClearUndo();
            if (a == null)
            {
                UpdateChrome();
                return false;
            }
            a();
            Persist();
            RefreshAll();
            return true;
        }

        // ---------- Arama ----------

        public bool SearchActive { get { return searchPanel.Visible; } }

        public void ToggleSearch()
        {
            if (SearchActive) CloseSearch();
            else OpenSearch();
        }

        public void OpenSearch()
        {
            CommitEdit();
            if (!SearchActive)
            {
                PositionOverlay(searchPanel);
                searchPanel.ApplyColors();
                searchPanel.Visible = true;
                searchPanel.BringToFront();
                header.Invalidate();
            }
            searchBox.Focus();
            searchBox.SelectAll();
        }

        public void CloseSearch()
        {
            bool wasFiltering = Filtering;
            searchText = null;
            searchBox.Text = "";
            searchPanel.Visible = false;
            header.Invalidate();
            if (wasFiltering)
            {
                resetScrollNext = true;
                RefreshAll();
            }
            else UpdateChrome();
            FocusInput();
        }

        void SearchBox_TextChanged(object sender, EventArgs e)
        {
            string q = searchBox.Text.Trim();
            searchText = q.Length == 0 ? null : q;
            resetScrollNext = true;
            RefreshList(null, -1);
            UpdateChrome();
        }

        void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                if (searchBox.TextLength > 0) searchBox.Clear();
                else CloseSearch();
            }
            else if ((e.KeyCode == Keys.Down || e.KeyCode == Keys.Enter) && list.Count > 0)
            {
                e.SuppressKeyPress = true;
                list.Focus();
                for (int i = 0; i < list.Count; i++) if (list.ItemAt(i) != null) { list.SelectedIndex = i; break; }
            }
            else if (e.KeyCode == Keys.Back && e.Modifiers == Keys.Control)
            {
                e.SuppressKeyPress = true;
                DeletePreviousWord(searchBox);
            }
        }

        // Arama ve sekme adı kutusu üst çubuğun sol tarafına (düğmelerin soluna) yerleşir
        void PositionOverlay(Control c)
        {
            Rectangle a = header.OverlayArea;
            c.SetBounds(header.Left + a.X, header.Top + a.Y, a.Width, a.Height);
        }

        // ---------- Sekmeler ----------

        // index: yeniden adlandırılacak sekme, -1: yeni sekme
        public void BeginTabEdit(int index)
        {
            CommitEdit();
            if (SearchActive) CloseSearch();
            if (index >= Store.Categories.Count) return;
            editingTab = index;
            editFrame.ShowAddGlyph = index < 0;
            editFrame.LeadingGlyph = Glyph.Add;
            PositionOverlay(editFrame);
            editBox.Text = index >= 0 ? Store.Categories[index].Name : "";
            editFrame.ApplyColors();
            editFrame.Visible = true;
            editFrame.BringToFront();
            SetCue(editBox, index >= 0 ? "Sekme adı" : "Yeni sekme adı");
            editFrame.PerformLayout();
            editBox.Focus();
            editBox.SelectAll();
        }

        void CommitTabEdit()
        {
            int index = editingTab;
            editingTab = -2;
            string name = Store.CleanTabName(editBox.Text);
            editFrame.Visible = false;
            if (name.Length == 0) return;
            Category existing = index >= 0 ? Store.Categories[index] : null;
            if (Store.HasCategory(name, existing))
            {
                Flash("“" + name + "” adında bir sekme zaten var");
                return;
            }
            if (existing != null)
            {
                if (existing.Name == name) return;
                existing.Name = name;
                Persist();
                UpdateChrome();
                return;
            }
            Category c = new Category(name);
            Store.Categories.Add(c);
            Persist();
            SelectTab(Store.Categories.Count - 1);
            FocusInput();
        }

        public void DeleteTab(int index)
        {
            if (index < 0 || index >= Store.Categories.Count) return;
            if (Store.Categories.Count == 1)
            {
                Flash("Son sekme silinemez");
                return;
            }
            Category c = Store.Categories[index];
            if (c.Items.Count > 0)
            {
                DialogResult r = MessageBox.Show(this, "“" + c.Name + "” sekmesi ve içindeki " + c.Items.Count + " not silinsin mi?",
                    "TickDesk", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) return;
            }
            CommitEdit();
            Store.Categories.RemoveAt(index);
            if (ActiveTab >= Store.Categories.Count || ActiveTab > index) ActiveTab = Math.Max(0, ActiveTab - 1);
            Cfg.Tab = ActiveTab;
            Cfg.Save();
            SetUndo("“" + c.Name + "” silindi", delegate
            {
                if (!Store.Categories.Contains(c)) Store.Categories.Insert(Math.Min(index, Store.Categories.Count), c);
                ShowCategory(c);
            });
            resetScrollNext = true;
            Persist();
            RefreshAll();
        }

        public void MoveTab(int index, int dir)
        {
            int j = index + dir;
            if (index < 0 || j < 0 || j >= Store.Categories.Count || index >= Store.Categories.Count) return;
            Category c = Store.Categories[index];
            Store.Categories[index] = Store.Categories[j];
            Store.Categories[j] = c;
            if (ActiveTab == index) ActiveTab = j;
            else if (ActiveTab == j) ActiveTab = index;
            Cfg.Tab = ActiveTab;
            Cfg.Save();
            Persist();
            UpdateChrome();
        }

        // Sekmeye sağ tık
        public void ShowTabMenu(int index, Point screen)
        {
            if (index < 0 || index >= Store.Categories.Count) return;
            itemMenu.Items.Clear();
            itemMenu.ShowCheckMargin = false;
            AddMenuItem("Yeniden adlandır", "", delegate { BeginTabEdit(index); });
            AddMenuItem("Yeni sekme", "Ctrl+T", delegate { BeginTabEdit(-1); });
            itemMenu.Items.Add(new ToolStripSeparator());
            AddMenuItem("Sola taşı", "", delegate { MoveTab(index, -1); }).Enabled = index > 0;
            AddMenuItem("Sağa taşı", "", delegate { MoveTab(index, 1); }).Enabled = index < Store.Categories.Count - 1;
            itemMenu.Items.Add(new ToolStripSeparator());
            AddMenuItem("Sekmeyi sil", "", delegate { DeleteTab(index); }).Enabled = Store.Categories.Count > 1;
            Theme.StyleMenu(itemMenu);
            itemMenu.Show(screen);
        }

        // Sekmeler üst çubuğa sığmadığında açılan seçici
        public void ShowTabList(Point screen)
        {
            itemMenu.Items.Clear();
            itemMenu.ShowCheckMargin = true;
            for (int i = 0; i < Store.Categories.Count; i++)
            {
                int k = i;
                Category c = Store.Categories[i];
                int open = c.OpenCount;
                ToolStripMenuItem mi = AddMenuItem(c.Name, open > 0 ? open.ToString() : "", delegate { SelectTab(k); });
                mi.Checked = i == ActiveTab;
            }
            itemMenu.Items.Add(new ToolStripSeparator());
            AddMenuItem("Yeni sekme", "Ctrl+T", delegate { BeginTabEdit(-1); });
            AddMenuItem("Bu sekmeyi yeniden adlandır", "", delegate { BeginTabEdit(ActiveTab); });
            AddMenuItem("Bu sekmeyi sil", "", delegate { DeleteTab(ActiveTab); }).Enabled = Store.Categories.Count > 1;
            Theme.StyleMenu(itemMenu);
            itemMenu.Show(screen);
        }

        // ---------- Sağ tık menüsü ----------

        public void ShowItemMenu(int index, Point screen)
        {
            TodoItem it = list.ItemAt(index);
            if (it == null) return;
            Category owner = OwnerOf(it);
            itemMenu.Items.Clear();
            itemMenu.ShowCheckMargin = false;

            AddMenuItem(it.Done ? "Yapılmadı olarak işaretle" : "Yapıldı olarak işaretle", "Boşluk",
                delegate { ToggleDone(it, false); });
            if (!it.Done)
                AddMenuItem(it.Starred ? "Önemli işaretini kaldır" : "Önemli olarak işaretle", "Ctrl+I",
                    delegate { ToggleStar(it); });
            AddMenuItem("Düzenle", "F2", delegate { BeginEdit(list.IndexOf(it)); });
            if (!it.Done && !Filtering)
            {
                itemMenu.Items.Add(new ToolStripSeparator());
                AddMenuItem("Yukarı taşı", "Alt+↑", delegate { MoveItem(it, -1); }).Enabled = Store.CanMove(owner, it, -1);
                AddMenuItem("Aşağı taşı", "Alt+↓", delegate { MoveItem(it, 1); }).Enabled = Store.CanMove(owner, it, 1);
            }
            if (Store.Categories.Count > 1)
            {
                ToolStripMenuItem move = new ToolStripMenuItem("Diğer sekmeye taşı");
                foreach (Category c in Store.Categories)
                {
                    if (c == owner) continue;
                    Category target = c;
                    move.DropDownItems.Add(c.Name, null, delegate { MoveToCategory(it, target); });
                }
                itemMenu.Items.Add(move);
            }
            itemMenu.Items.Add(new ToolStripSeparator());
            AddMenuItem("Sil", "Del", delegate { DeleteItem(it, false); });

            // Zaman bilgisi (yalnızca bilgi amaçlı)
            itemMenu.Items.Add(new ToolStripSeparator());
            foreach (string line in Fmt.Tooltip(it).Split(new string[] { "\r\n" }, StringSplitOptions.None))
            {
                ToolStripMenuItem info = new ToolStripMenuItem(line);
                info.Enabled = false;
                itemMenu.Items.Add(info);
            }
            Theme.StyleMenu(itemMenu);
            itemMenu.Show(screen);
        }

        ToolStripMenuItem AddMenuItem(string text, string keys, EventHandler click)
        {
            ToolStripMenuItem mi = new ToolStripMenuItem(text, null, click);
            mi.ShortcutKeyDisplayString = keys;
            itemMenu.Items.Add(mi);
            return mi;
        }

        // ---------- Düzenleme ----------

        public void BeginEdit(int index)
        {
            TodoItem it = list.ItemAt(index);
            if (it == null) return;
            CommitEdit();
            list.SelectedIndex = index;
            editing = it;

            Rectangle r = list.TextBounds(index);   // görünür alana kaydırır
            Rectangle lb = list.Bounds;
            int h = Theme.Body.Height + Theme.S(14);
            int x = lb.X + r.X - Theme.S(10);
            int y = lb.Y + r.Y + (Theme.Body.Height - h) / 2;
            y = Math.Max(lb.Y, Math.Min(y, lb.Bottom - h));
            int w = Math.Max(Theme.S(80), lb.Right - x - Theme.S(8));
            editFrame.ShowAddGlyph = false;
            editFrame.SetBounds(x, y, w, h);
            SetCue(editBox, "");
            editBox.Text = editing.Text;
            editFrame.ApplyColors();
            editFrame.Visible = true;
            editFrame.BringToFront();
            editFrame.PerformLayout();
            editBox.Focus();
            editBox.SelectAll();
        }

        static void SetCue(TextBox box, string cue)
        {
            if (box.IsHandleCreated) Native.SendMessageStr(box.Handle, Native.EM_SETCUEBANNER, new IntPtr(1), cue);
        }

        public void CommitEdit()
        {
            if (editingTab != -2) { CommitTabEdit(); return; }
            if (editing == null) return;
            TodoItem it = editing;
            editing = null;
            string t = Store.CleanText(editBox.Text);
            editFrame.Visible = false;
            if (t.Length > 0 && t != it.Text)
            {
                it.Text = t;
                Changed(it, -1);
            }
        }

        void CancelEdit()
        {
            bool wasTab = editingTab != -2;
            editing = null;
            editingTab = -2;
            editFrame.Visible = false;
            if (wasTab) FocusInput();
            else list.Focus();
        }

        void EditBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                bool wasTab = editingTab != -2;
                CommitEdit();
                if (!wasTab) list.Focus();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CancelEdit();
            }
            else if (e.KeyCode == Keys.Back && e.Modifiers == Keys.Control)
            {
                e.SuppressKeyPress = true;
                DeletePreviousWord(editBox);
            }
        }
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TickDesk
{
    // Uygulamanın gövdesi: tepsi simgesi, menü, kısayol tuşu ve not penceresi
    internal class TrayApp : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "TickDesk";
        const string OldRunName = "HizliNot";   // uygulamanın eski adı

        readonly Store store;
        readonly Settings cfg;
        readonly NotifyIcon tray;
        readonly Control invoker;
        readonly HotkeyWindow hotkey;
        readonly RegisteredWaitHandle showWait;
        public readonly ContextMenuStrip Menu;
        public readonly Icon AppIcon;
        public bool Exiting;

        MainForm form;
        bool hideHintShown;
        System.Windows.Forms.Timer recreateTimer;
        int recreateTries;
        bool recreateVisible;

        ToolStripMenuItem miShow, miDesk, miTop, miLock, miStartup, miClear, miCopy, miThemeSystem, miThemeLight, miThemeDark;
        ToolStripSeparator miShowSep;

        // Hangi pencerenin öne geldiğini Windows'tan dinler (masaüstüne sabitle modu için)
        readonly Native.WinEventProc foregroundProc;
        IntPtr foregroundHook;

        public TrayApp(EventWaitHandle showEvent)
        {
            invoker = new Control();
            IntPtr forceHandle = invoker.Handle;

            AppIcon = LoadAppIcon();

            store = new Store(AppPaths.Notes);
            try { store.Load(); }
            catch (Exception ex)
            {
                Program.Report(ex);
                BackupBrokenFile();
                store.Categories.Clear();
                store.Categories.Add(new Category("İş"));
                store.Categories.Add(new Category("Özel"));
                MessageBox.Show("notlar.md okunamadı, yedeği alındı ve boş bir liste açıldı.\r\n\r\n" + ex.Message,
                    "TickDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            if (!File.Exists(store.FilePath))
            {
                try { store.Save(); } catch (Exception ex) { Program.Report(ex); }
            }

            cfg = new Settings(AppPaths.SettingsFile);
            cfg.Load();
            Diag.Enabled = cfg.Diagnostics;
            MigrateStartupEntry();
            Theme.Init(cfg.Appearance);
            Diag.Log("---- TickDesk başladı, mod=" + cfg.Mode + ", Windows " + Environment.OSVersion.Version);

            Menu = BuildMenu();

            tray = new NotifyIcon();
            tray.Icon = new Icon(AppIcon, SystemInformation.SmallIconSize);
            tray.Text = "TickDesk";
            tray.ContextMenuStrip = Menu;
            tray.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ShowForm();
            };
            tray.Visible = true;

            hotkey = new HotkeyWindow();
            hotkey.Pressed += delegate { ShowForm(); };
            if (hotkey.Registered) miShow.ShortcutKeyDisplayString = "Ctrl+Alt+N";

            // Uygulama ikinci kez açılmaya çalışılırsa mevcut pencereyi öne getir
            showWait = ThreadPool.RegisterWaitForSingleObject(showEvent, delegate
            {
                try { invoker.BeginInvoke((MethodInvoker)ShowForm); } catch { }
            }, null, -1, false);

            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.UserPreferenceChanged += OnDisplayChanged;

            foregroundProc = OnForegroundEvent;
            foregroundHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, foregroundProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
            Diag.Log("Ön plan dinleyicisi: " + (foregroundHook != IntPtr.Zero ? "kuruldu" : "KURULAMADI"));
            if (foregroundHook == IntPtr.Zero)
                Program.Report(new Exception("SetWinEventHook başarısız; masaüstü modu Win+D sonrasında çalışmayabilir."));

            CreateForm(true);
        }

        void OnForegroundEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (form == null || form.IsDisposed) return;
            try { form.OnForegroundChanged(hwnd); }
            catch (Exception ex) { Program.Report(ex); }
        }

        void CreateForm(bool visible)
        {
            form = new MainForm(this, store, cfg);
            form.HandleDestroyed += Form_HandleDestroyed;
            if (visible) form.Show();
            else form.UserHidden = true;
        }

        // Pencere masaüstüne (Explorer) bağlı. Explorer yeniden başlarsa pencere de kapanır;
        // bu durumda birkaç saniye bekleyip pencereyi yeniden kuruyoruz.
        void Form_HandleDestroyed(object sender, EventArgs e)
        {
            MainForm f = (MainForm)sender;
            if (Exiting || f.RecreatingHandle || f.Disposing || f.IsDisposed) return;
            f.HandleDestroyed -= Form_HandleDestroyed;
            recreateVisible = !f.UserHidden;
            invoker.BeginInvoke((MethodInvoker)delegate { StartRecreate(f); });
        }

        void StartRecreate(MainForm old)
        {
            try { old.Dispose(); } catch { }
            if (form == old) form = null;
            recreateTries = 0;
            if (recreateTimer == null)
            {
                recreateTimer = new System.Windows.Forms.Timer();
                recreateTimer.Interval = 1000;
                recreateTimer.Tick += RecreateTick;
            }
            recreateTimer.Start();
        }

        void RecreateTick(object sender, EventArgs e)
        {
            recreateTries++;
            if (Native.FindWindow("Progman", null) == IntPtr.Zero && recreateTries < 20) return;
            recreateTimer.Stop();
            if (!Exiting && form == null) CreateForm(recreateVisible);
        }

        public void ShowForm()
        {
            if (form == null || form.IsDisposed) return;
            form.ShowAndFocus();
        }

        public void OnFormHidden()
        {
            if (hideHintShown) return;
            hideHintShown = true;
            string how = hotkey.Registered
                ? "Geri getirmek için Ctrl+Alt+N'ye bas ya da tepsideki simgeye tıkla."
                : "Geri getirmek için tepsideki simgeye tıkla.";
            tray.ShowBalloonTip(4000, "TickDesk arka planda", how, ToolTipIcon.None);
        }

        public void Notify(string message)
        {
            tray.ShowBalloonTip(5000, "TickDesk", message, ToolTipIcon.Warning);
        }

        ContextMenuStrip BuildMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.ShowImageMargin = false;
            m.ShowCheckMargin = false;   // işaretli seçenekler alt menülerde

            // Yalnızca pencere gizliyken (Alt+F4 ile) görünür
            miShow = new ToolStripMenuItem("Göster", null, delegate { ShowForm(); });
            miShowSep = new ToolStripSeparator();

            // Biten notları rapor için panoya kopyala (etkin sekme)
            miCopy = new ToolStripMenuItem("Bitenleri kopyala");
            miCopy.DropDownItems.Add(new ToolStripMenuItem("Bugün bitenler", null, delegate { if (form != null) form.CopyToday(); }));
            miCopy.DropDownItems.Add(new ToolStripMenuItem("Dün bitenler", null, delegate { if (form != null) form.CopyYesterday(); }));
            miCopy.DropDownItems.Add(new ToolStripMenuItem("Bu hafta bitenler", null, delegate { if (form != null) form.CopyThisWeek(); }));
            ((ToolStripDropDownMenu)miCopy.DropDown).ShowImageMargin = false;
            miClear = new ToolStripMenuItem("Bitenleri temizle", null, delegate { if (form != null) form.ClearDone(); });

            // Pencerenin nasıl duracağı ve açılış ayarı
            ToolStripMenuItem miWindow = new ToolStripMenuItem("Pencere");
            miDesk = new ToolStripMenuItem("Masaüstüne sabitle", null, delegate { SelectMode(WindowMode.Desktop); });
            miTop = new ToolStripMenuItem("En üste sabitle", null, delegate { SelectMode(WindowMode.Top); });
            miLock = new ToolStripMenuItem("Konumu kilitle", null, delegate { if (form != null) form.SetLocked(!cfg.Locked); });
            miStartup = new ToolStripMenuItem("Windows açılınca başlat", null, delegate { ToggleStartup(); });
            miWindow.DropDownItems.AddRange(new ToolStripItem[] { miDesk, miTop, new ToolStripSeparator(), miLock, miStartup });
            ((ToolStripDropDownMenu)miWindow.DropDown).ShowImageMargin = false;
            ((ToolStripDropDownMenu)miWindow.DropDown).ShowCheckMargin = true;

            ToolStripMenuItem miTheme = new ToolStripMenuItem("Tema");
            miThemeSystem = new ToolStripMenuItem("Windows ile aynı", null, delegate { SetAppearance(ThemeMode.System); });
            miThemeLight = new ToolStripMenuItem("Açık", null, delegate { SetAppearance(ThemeMode.Light); });
            miThemeDark = new ToolStripMenuItem("Koyu", null, delegate { SetAppearance(ThemeMode.Dark); });
            miTheme.DropDownItems.AddRange(new ToolStripItem[] { miThemeSystem, miThemeLight, miThemeDark });
            ((ToolStripDropDownMenu)miTheme.DropDown).ShowImageMargin = false;
            ((ToolStripDropDownMenu)miTheme.DropDown).ShowCheckMargin = true;

            ToolStripMenuItem miOpen = new ToolStripMenuItem("Not dosyasını aç", null, delegate { OpenNotesFile(); });
            ToolStripMenuItem miExit = new ToolStripMenuItem("Çıkış", null, delegate { ExitApp(); });

            m.Items.AddRange(new ToolStripItem[] {
                miShow, miShowSep,
                miCopy, miClear, new ToolStripSeparator(),
                miWindow, miTheme, miOpen, new ToolStripSeparator(),
                miExit });

            m.Opening += delegate
            {
                bool hasForm = form != null && !form.IsDisposed;
                bool hidden = !hasForm || form.UserHidden;
                miShow.Visible = hidden;
                miShowSep.Visible = hidden;
                miDesk.Checked = cfg.Mode == WindowMode.Desktop;
                miTop.Checked = cfg.Mode == WindowMode.Top;
                miLock.Checked = cfg.Locked;
                miStartup.Checked = IsStartupEnabled();
                miClear.Enabled = hasForm && form.Current.DoneCount > 0;
                miCopy.Enabled = hasForm && form.Current.DoneCount > 0;
                if (hasForm) miCopy.Text = "Bitenleri kopyala (" + form.Current.Name + ")";
                miThemeSystem.Checked = cfg.Appearance == ThemeMode.System;
                miThemeLight.Checked = cfg.Appearance == ThemeMode.Light;
                miThemeDark.Checked = cfg.Appearance == ThemeMode.Dark;
            };
            Theme.StyleMenu(m);
            return m;
        }

        void SelectMode(WindowMode mode)
        {
            if (form == null || form.IsDisposed) return;
            form.SetMode(mode);
        }

        // Çözünürlük, ekran sayısı ya da görev çubuğu değişince pencereyi ekrana sığdır;
        // Windows teması ya da vurgu rengi değiştiyse yeni renklere geç
        void OnDisplayChanged(object sender, EventArgs e)
        {
            invoker.BeginInvoke((MethodInvoker)delegate
            {
                if (Theme.Apply(cfg.Appearance)) RefreshTheme();
                if (form != null && !form.IsDisposed && form.IsHandleCreated) form.ClampToScreen();
            });
        }

        void SetAppearance(ThemeMode mode)
        {
            cfg.Appearance = mode;
            cfg.Save();
            Theme.Apply(mode);
            RefreshTheme();
        }

        void RefreshTheme()
        {
            Theme.StyleMenu(Menu);
            if (form != null && !form.IsDisposed) form.ApplyTheme();
        }

        static string StartupCommand
        {
            get { return "\"" + Application.ExecutablePath + "\""; }
        }

        // Eski adla ("HizliNot") kaydedilmiş "Windows açılınca başlat" kaydını yeni ada ve yeni yola taşır
        static void MigrateStartupEntry()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null || k.GetValue(OldRunName) == null) return;
                    k.DeleteValue(OldRunName, false);
                    k.SetValue(RunName, StartupCommand);
                }
            }
            catch (Exception ex) { Program.Report(ex); }
        }

        static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    object v = k == null ? null : k.GetValue(RunName);
                    return v != null && string.Equals(v.ToString(), StartupCommand, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        void ToggleStartup()
        {
            try
            {
                bool enabled = IsStartupEnabled();
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enabled) k.DeleteValue(RunName, false);
                    else k.SetValue(RunName, StartupCommand);
                }
            }
            catch (Exception ex)
            {
                Program.Report(ex);
                Notify("Başlangıç ayarı değiştirilemedi: " + ex.Message);
            }
        }

        void OpenNotesFile()
        {
            try { Process.Start("notepad.exe", "\"" + store.FilePath + "\""); }
            catch (Exception ex) { Program.Report(ex); }
        }

        void BackupBrokenFile()
        {
            try
            {
                if (File.Exists(store.FilePath))
                    File.Copy(store.FilePath, store.FilePath + ".yedek-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true);
            }
            catch { }
        }

        void ExitApp()
        {
            Exiting = true;
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.UserPreferenceChanged -= OnDisplayChanged;
            if (foregroundHook != IntPtr.Zero) Native.UnhookWinEvent(foregroundHook);
            if (recreateTimer != null) recreateTimer.Stop();
            if (form != null && !form.IsDisposed) form.Close();
            tray.Visible = false;
            tray.Dispose();
            hotkey.Dispose();
            showWait.Unregister(null);
            ExitThread();
        }

        static Icon LoadAppIcon()
        {
            try
            {
                Stream s = typeof(TrayApp).Assembly.GetManifestResourceStream("TickDesk.app.ico");
                if (s != null) using (s) return new Icon(s);
            }
            catch { }
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }
            return SystemIcons.Application;
        }
    }

    // Genel kısayol tuşu: Ctrl+Alt+N (her yerden pencereyi açar ve yazmaya hazırlar)
    internal class HotkeyWindow : NativeWindow, IDisposable
    {
        public event EventHandler Pressed;
        public readonly bool Registered;

        public HotkeyWindow()
        {
            CreateParams cp = new CreateParams();
            cp.Caption = "TickDesk.Hotkey";
#if !PREVIEW
            cp.Parent = new IntPtr(-3);   // HWND_MESSAGE: görünmez, yalnızca mesaj alan pencere
#endif
            CreateHandle(cp);
            Registered = Native.RegisterHotKey(Handle, 1, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.N);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && Pressed != null) Pressed(this, EventArgs.Empty);
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle == IntPtr.Zero) return;
            if (Registered) Native.UnregisterHotKey(Handle, 1);
            DestroyHandle();
        }
    }
}

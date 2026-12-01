using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TickDesk
{
    internal static class Program
    {
        static bool errorShown;

        [STAThread]
        static void Main()
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            string id = Environment.UserName;
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "TickDesk.Single." + id, out createdNew))
            {
                if (!createdNew)
                {
                    // Zaten çalışıyor: açık olan pencereyi öne getir
                    try
                    {
                        using (EventWaitHandle ev = EventWaitHandle.OpenExisting("TickDesk.Show." + id)) ev.Set();
                    }
                    catch { }
                    return;
                }

                using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "TickDesk.Show." + id))
                {
                    AppPaths.Init();
                    Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Report(e.Exception, true); };
                    AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                    {
                        Report(e.ExceptionObject as Exception, false);
                    };

                    using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f;

                    Application.Run(new TrayApp(showEvent));
                    GC.KeepAlive(mutex);
                }
            }
        }

        public static void Report(Exception ex)
        {
            Report(ex, false);
        }

        static void Report(Exception ex, bool tellUser)
        {
            if (ex == null) return;
            try
            {
                File.AppendAllText(AppPaths.ErrorLog,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + ex + "\r\n\r\n");
            }
            catch { }
            if (tellUser && !errorShown)
            {
                errorShown = true;
                MessageBox.Show("Beklenmeyen bir hata oldu, ayrıntılar hata.log dosyasına yazıldı.\r\n\r\n" + ex.Message,
                    "TickDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}

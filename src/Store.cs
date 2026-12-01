using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace TickDesk
{
    internal class TodoItem
    {
        public string Text;
        public bool Done;
        public DateTime? Created;   // eklenme zamanı (eski notlarda boş olabilir)
        public DateTime? DoneAt;    // tamamlanma zamanı
        public bool Starred;        // önemli: açık notların en üstünde durur
        public TodoItem(string text, bool done) { Text = text; Done = done; }
        public override string ToString() { return Text; }
    }

    // Listede bölüm başlığı: biten notlarda gün ("Bugün", "Dün", ...), aramada sekme adı
    internal class DayHeader
    {
        public readonly string Label;
        public int Count;
        public DateTime? Day;       // gün başlığıysa o gün (Kopyala için)
        public DayHeader(string label) { Label = label; }
        public bool Copyable { get { return Day.HasValue; } }
        public override string ToString() { return Label; }
    }

    // Türkçe tarih metinleri (Windows'un bölge ayarından bağımsız)
    internal static class Fmt
    {
        static readonly string[] Months = { "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz",
                                            "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık" };
        static readonly string[] Days = { "Pazar", "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi" };

        static string DateText(DateTime d)
        {
            string s = d.Day + " " + Months[d.Month - 1];
            if (d.Year != DateTime.Today.Year) s += " " + d.Year;
            return s;
        }

        // Gün başlığı
        public static string DayLong(DateTime d)
        {
            int diff = (DateTime.Today - d.Date).Days;
            if (diff == 0) return "Bugün";
            if (diff == 1) return "Dün";
            if (diff > 1 && diff < 7) return Days[(int)d.DayOfWeek] + ", " + DateText(d);
            return DateText(d);
        }

        // "bugün 14:10", "dün 09:05", "Cuma 18:20", "27 Kasım 11:00"
        public static string When(DateTime d)
        {
            int diff = (DateTime.Today - d.Date).Days;
            string day;
            if (diff == 0) day = "bugün";
            else if (diff == 1) day = "dün";
            else if (diff > 1 && diff < 7) day = Days[(int)d.DayOfWeek];
            else day = DateText(d);
            return day + " " + d.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        public static string Clock(DateTime d) { return d.ToString("HH:mm", CultureInfo.InvariantCulture); }

        // Kopyalanan listelerdeki gün satırı: "1 Aralık Salı"
        public static string FullDate(DateTime d)
        {
            return DateText(d) + " " + Days[(int)d.DayOfWeek];
        }

        // Arama için: büyük/küçük harf ve Türkçe karakter farkını yok say (ı→i, ş→s, ğ→g, ü→u, ö→o, ç→c)
        public static string Fold(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                char c = ch;
                switch (c)
                {
                    case 'I': case 'İ': case 'ı': c = 'i'; break;
                    case 'Ş': case 'ş': c = 's'; break;
                    case 'Ğ': case 'ğ': c = 'g'; break;
                    case 'Ü': case 'ü': c = 'u'; break;
                    case 'Ö': case 'ö': c = 'o'; break;
                    case 'Ç': case 'ç': c = 'c'; break;
                    default: c = char.ToLowerInvariant(c); break;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        // Not üzerine gelince gösterilen ipucu
        public static string Tooltip(TodoItem it)
        {
            string s = it.Created.HasValue ? "Eklendi: " + When(it.Created.Value) : "Eklenme zamanı kayıtlı değil";
            if (it.Done && it.DoneAt.HasValue) s += "\r\nBitti: " + When(it.DoneAt.Value);
            return s;
        }
    }

    internal class Category
    {
        public string Name;
        public readonly List<TodoItem> Items = new List<TodoItem>();
        public Category(string name) { Name = name; }

        public int OpenCount
        {
            get { int n = 0; foreach (TodoItem i in Items) if (!i.Done) n++; return n; }
        }

        public int DoneCount { get { return Items.Count - OpenCount; } }
    }

    // Notlar düz bir Markdown dosyasında tutulur (notlar.md):
    //   ## İş
    //   - [ ] yapılacak
    //   - [x] yapıldı
    internal class Store
    {
        static readonly Regex TaskLine = new Regex(@"^\s*[-*+]\s*\[([ xX])\]\s?(.*)$");
        static readonly Regex BulletLine = new Regex(@"^\s*[-*+]\s+(.*)$");
        static readonly Regex PastePrefix = new Regex(@"^\s*(?:[-*+•]\s*(?:\[[ xX]\]\s*)?|\d+[.)]\s+)");
        // Satır sonundaki zaman bilgisi: <!-- eklendi: 2026-12-01 13:05 | bitti: 2026-12-01 14:10 -->
        static readonly Regex MetaTail = new Regex(@"\s*<!--(.*?)-->\s*$");
        const string DateFmt = "yyyy-MM-dd HH:mm";

        public readonly string FilePath;
        public readonly List<Category> Categories = new List<Category>();
        DateTime lastWriteUtc = DateTime.MinValue;

        public Store(string path) { FilePath = path; }

        public void Load()
        {
            List<Category> loaded = new List<Category>();
            DateTime stamp = DateTime.MinValue;
            if (File.Exists(FilePath))
            {
                Category current = null;
                foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string line = raw.TrimEnd();
                    if (line.Trim().Length == 0) continue;

                    if (line.StartsWith("#"))
                    {
                        string name = line.TrimStart('#').Trim();
                        if (name.Length == 0) continue;
                        current = Find(loaded, name);
                        if (current == null) { current = new Category(name); loaded.Add(current); }
                        continue;
                    }

                    if (current == null) { current = new Category("Genel"); loaded.Add(current); }

                    string text; bool done = false;
                    Match m = TaskLine.Match(line);
                    if (m.Success) { text = m.Groups[2].Value; done = m.Groups[1].Value != " "; }
                    else
                    {
                        m = BulletLine.Match(line);
                        text = m.Success ? m.Groups[1].Value : line;
                    }
                    DateTime? created = null, doneAt = null;
                    bool starred = false;
                    Match meta = MetaTail.Match(text);
                    if (meta.Success)
                    {
                        ParseMeta(meta.Groups[1].Value, ref created, ref doneAt, ref starred);
                        text = text.Substring(0, meta.Index);
                    }
                    text = CleanText(text);
                    if (text.Length > 0)
                    {
                        TodoItem it = new TodoItem(text, done);
                        it.Created = created;
                        it.DoneAt = done ? doneAt : null;
                        it.Starred = starred;
                        current.Items.Add(it);
                    }
                }
                stamp = File.GetLastWriteTimeUtc(FilePath);
            }

            if (loaded.Count == 0)
            {
                loaded.Add(new Category("İş"));
                loaded.Add(new Category("Özel"));
            }
            foreach (Category c in loaded) Normalize(c);

            Categories.Clear();
            Categories.AddRange(loaded);
            lastWriteUtc = stamp;
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            foreach (Category c in Categories)
            {
                sb.Append("## ").Append(c.Name).Append("\r\n");
                foreach (TodoItem i in c.Items)
                {
                    sb.Append(i.Done ? "- [x] " : "- [ ] ").Append(i.Text);
                    string meta = MetaText(i);
                    if (meta.Length > 0) sb.Append(" <!-- ").Append(meta).Append(" -->");
                    sb.Append("\r\n");
                }
                sb.Append("\r\n");
            }

            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(FilePath))
            {
                try { File.Replace(tmp, FilePath, null); }
                catch (IOException)
                {
                    File.Copy(tmp, FilePath, true);
                    File.Delete(tmp);
                }
            }
            else
            {
                File.Move(tmp, FilePath);
            }
            lastWriteUtc = File.GetLastWriteTimeUtc(FilePath);
        }

        static void ParseMeta(string meta, ref DateTime? created, ref DateTime? doneAt, ref bool starred)
        {
            foreach (string part in meta.Split('|'))
            {
                int c = part.IndexOf(':');
                if (c <= 0) continue;
                string k = part.Substring(0, c).Trim().ToLowerInvariant();
                string v = part.Substring(c + 1).Trim();
                if (k == "onemli") { starred = v == "evet" || v == "1"; continue; }
                DateTime dt;
                if (!DateTime.TryParseExact(v, DateFmt, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) continue;
                if (k == "eklendi") created = dt;
                else if (k == "bitti") doneAt = dt;
            }
        }

        static string MetaText(TodoItem i)
        {
            List<string> parts = new List<string>();
            if (i.Starred) parts.Add("onemli: evet");
            if (i.Created.HasValue) parts.Add("eklendi: " + i.Created.Value.ToString(DateFmt, CultureInfo.InvariantCulture));
            if (i.Done && i.DoneAt.HasValue) parts.Add("bitti: " + i.DoneAt.Value.ToString(DateFmt, CultureInfo.InvariantCulture));
            return string.Join(" | ", parts.ToArray());
        }

        // Dosya uygulama dışında (ör. Not Defteri ile) değiştirildi mi?
        public bool ChangedOnDisk()
        {
            try { return File.Exists(FilePath) && File.GetLastWriteTimeUtc(FilePath) != lastWriteUtc; }
            catch { return false; }
        }

        static Category Find(List<Category> list, string name)
        {
            foreach (Category c in list)
                if (string.Equals(c.Name, name, StringComparison.CurrentCultureIgnoreCase)) return c;
            return null;
        }

        // Sıra: önemli açık notlar, diğer açık notlar, bitenler (her grup kendi içinde sırasını korur)
        public static void Normalize(Category c)
        {
            List<TodoItem> starred = new List<TodoItem>();
            List<TodoItem> open = new List<TodoItem>();
            List<TodoItem> done = new List<TodoItem>();
            foreach (TodoItem i in c.Items)
            {
                if (i.Done) done.Add(i);
                else if (i.Starred) starred.Add(i);
                else open.Add(i);
            }
            c.Items.Clear();
            c.Items.AddRange(starred);
            c.Items.AddRange(open);
            c.Items.AddRange(done);
        }

        static int StarredCount(Category c)
        {
            int n = 0;
            foreach (TodoItem i in c.Items) if (!i.Done && i.Starred) n++;
            return n;
        }

        // Önemli işaretini aç/kapat: önemliler grubunun sonuna / diğerlerinin başına gider
        public static void ToggleStar(Category c, TodoItem it)
        {
            if (it.Done) { it.Starred = !it.Starred; return; }
            c.Items.Remove(it);
            it.Starred = !it.Starred;
            c.Items.Insert(StarredCount(c), it);
            Normalize(c);
        }

        // Sürükle-bırak: açık notu açık listedeki yeni yerine koyar.
        // index: not çıkarıldıktan sonraki açık liste içindeki yer. Önemliler arasına bırakılırsa önemli olur.
        public static void PlaceOpen(Category c, TodoItem it, int index, bool starred)
        {
            c.Items.Remove(it);
            it.Starred = starred;
            c.Items.Insert(Math.Max(0, Math.Min(index, FirstDoneIndex(c))), it);
            Normalize(c);
        }

        // Sürükle-bırak hedefi: gösterilen açık listedeki "slot" (0..n) → yeni yer ve önemli durumu
        public static void Drop(Category c, TodoItem it, int slot)
        {
            List<TodoItem> open = new List<TodoItem>();
            foreach (TodoItem i in c.Items) if (!i.Done) open.Add(i);
            int orig = open.IndexOf(it);
            if (orig < 0) return;
            int t = slot > orig ? slot - 1 : slot;
            open.RemoveAt(orig);
            int s = 0;
            foreach (TodoItem i in open) if (i.Starred) s++;
            t = Math.Max(0, Math.Min(t, open.Count));
            bool star = t < s ? true : t > s ? false : it.Starred;
            PlaceOpen(c, it, t, star);
        }

        // ---------- Sekmeler ----------

        public static string CleanTabName(string s)
        {
            s = CleanText(s).TrimStart('#').Trim();
            return s.Length > 40 ? s.Substring(0, 40).Trim() : s;
        }

        public bool HasCategory(string name, Category except)
        {
            foreach (Category c in Categories)
                if (c != except && string.Equals(Fmt.Fold(c.Name), Fmt.Fold(name), StringComparison.Ordinal)) return true;
            return false;
        }

        public Category Owner(TodoItem it)
        {
            foreach (Category c in Categories) if (c.Items.Contains(it)) return c;
            return null;
        }

        static int FirstDoneIndex(Category c)
        {
            for (int i = 0; i < c.Items.Count; i++) if (c.Items[i].Done) return i;
            return c.Items.Count;
        }

        public static TodoItem Add(Category c, string text)
        {
            TodoItem it = new TodoItem(text, false);
            it.Created = DateTime.Now;
            c.Items.Insert(FirstDoneIndex(c), it);
            return it;
        }

        // Biten not "bitenler"in en üstüne, geri alınan not açık listenin sonuna gider
        public static void SetDone(Category c, TodoItem it, bool done)
        {
            if (it.Done == done) return;
            c.Items.Remove(it);
            it.Done = done;
            it.DoneAt = done ? (DateTime?)DateTime.Now : null;
            c.Items.Insert(FirstDoneIndex(c), it);
            Normalize(c);
        }

        // "Geri al": tamamlanan notu eski yerine döndürür
        public static void Reopen(Category c, TodoItem it, int index)
        {
            c.Items.Remove(it);
            it.Done = false;
            it.DoneAt = null;
            c.Items.Insert(Math.Max(0, Math.Min(index, FirstDoneIndex(c))), it);
            Normalize(c);
        }

        // Bitenler, bitiş zamanına göre yeniden eskiye
        public static List<TodoItem> DoneByDate(Category c)
        {
            List<TodoItem> done = new List<TodoItem>();
            foreach (TodoItem it in c.Items) if (it.Done) done.Add(it);
            Dictionary<TodoItem, int> order = new Dictionary<TodoItem, int>();
            for (int i = 0; i < done.Count; i++) order[done[i]] = i;
            done.Sort(delegate(TodoItem a, TodoItem b)
            {
                DateTime da = a.DoneAt ?? DateTime.MinValue;
                DateTime db = b.DoneAt ?? DateTime.MinValue;
                int r = db.CompareTo(da);
                return r != 0 ? r : order[a].CompareTo(order[b]);
            });
            return done;
        }

        public static bool CanMove(Category c, TodoItem it, int dir)
        {
            int i = c.Items.IndexOf(it);
            int j = i + dir;
            return i >= 0 && j >= 0 && j < c.Items.Count && c.Items[j].Done == it.Done && (it.Done || c.Items[j].Starred == it.Starred);
        }

        public static bool Move(Category c, TodoItem it, int dir)
        {
            if (!CanMove(c, it, dir)) return false;
            int i = c.Items.IndexOf(it);
            c.Items[i] = c.Items[i + dir];
            c.Items[i + dir] = it;
            return true;
        }

        public static void MoveTo(Category from, TodoItem it, Category to)
        {
            from.Items.Remove(it);
            if (it.Done) to.Items.Add(it);
            else to.Items.Insert(FirstDoneIndex(to), it);
            Normalize(to);
        }

        public static int ClearDone(Category c)
        {
            return c.Items.RemoveAll(delegate(TodoItem x) { return x.Done; });
        }

        public static string CleanText(string s)
        {
            if (s == null) return "";
            return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        // Yapıştırılan listelerdeki "- ", "* ", "1. ", "- [ ] " gibi önekleri atar
        public static string CleanPastedLine(string s)
        {
            s = CleanText(s);
            return PastePrefix.Replace(s, "", 1).Trim();
        }
    }

    internal enum WindowMode
    {
        Normal,    // sıradan pencere: tıklayınca öne gelir
        Desktop,   // masaüstüne sabit: hep diğer pencerelerin arkasında kalır
        Top        // en üste sabit: hep diğer pencerelerin önünde kalır
    }

    // Pencere konumu/boyutu ve tercihler (ayarlar.ini)
    internal class Settings
    {
        public int X = int.MinValue, Y = int.MinValue, W, H, Tab;
        public WindowMode Mode = WindowMode.Desktop;
        public bool Locked;
        public bool Diagnostics;   // tanilama=1: masaüstü modu kararlarını tanilama.log'a yazar
        public ThemeMode Appearance = ThemeMode.System;   // tema=sistem|acik|koyu
        readonly string path;

        public Settings(string path) { this.path = path; }

        public void Load()
        {
            try
            {
                if (!File.Exists(path)) return;
                bool modeSet = false, legacyTop = false;
                foreach (string raw in File.ReadAllLines(path))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = raw.Substring(eq + 1).Trim();
                    int n;
                    bool isNum = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                    switch (k)
                    {
                        case "x": if (isNum) X = n; break;
                        case "y": if (isNum) Y = n; break;
                        case "genislik": if (isNum) W = n; break;
                        case "yukseklik": if (isNum) H = n; break;
                        case "sekme": if (isNum) Tab = n; break;
                        case "ustte": legacyTop = v == "1"; break;   // eski sürüm ayarı
                        case "kilitli": Locked = v == "1"; break;
                        case "tanilama": Diagnostics = v == "1"; break;
                        case "tema":
                            Appearance = v == "acik" ? ThemeMode.Light : v == "koyu" ? ThemeMode.Dark : ThemeMode.System;
                            break;
                        case "mod":
                            modeSet = true;
                            if (v == "ustte") Mode = WindowMode.Top;
                            else if (v == "normal") Mode = WindowMode.Normal;
                            else Mode = WindowMode.Desktop;
                            break;
                    }
                }
                if (!modeSet && legacyTop) Mode = WindowMode.Top;
            }
            catch { }
        }

        static string ModeText(WindowMode m)
        {
            return m == WindowMode.Top ? "ustte" : m == WindowMode.Normal ? "normal" : "masaustu";
        }

        public void Save()
        {
            try
            {
                File.WriteAllText(path, string.Format(CultureInfo.InvariantCulture,
                    "x={0}\r\ny={1}\r\ngenislik={2}\r\nyukseklik={3}\r\nsekme={4}\r\nmod={5}\r\nkilitli={6}\r\n",
                    X, Y, W, H, Tab, ModeText(Mode), Locked ? 1 : 0)
                    + "tema=" + (Appearance == ThemeMode.Light ? "acik" : Appearance == ThemeMode.Dark ? "koyu" : "sistem") + "\r\n"
                    + (Diagnostics ? "tanilama=1\r\n" : ""));
            }
            catch { }
        }
    }

    // İsteğe bağlı tanılama günlüğü (ayarlar.ini içinde tanilama=1)
    internal static class Diag
    {
        public static bool Enabled;

        public static void Log(string msg)
        {
            if (!Enabled) return;
            try
            {
                string p = Path.Combine(AppPaths.Dir, "tanilama.log");
                FileInfo fi = new FileInfo(p);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + "  " + msg + "\r\n");
            }
            catch { }
        }
    }

    internal static class AppPaths
    {
        public static string Dir;

        public static void Init()
        {
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            Dir = CanWrite(exeDir)
                ? exeDir
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TickDesk");
            Directory.CreateDirectory(Dir);
        }

        static bool CanWrite(string dir)
        {
            try
            {
                string t = Path.Combine(dir, ".yazma-testi");
                File.WriteAllText(t, "");
                File.Delete(t);
                return true;
            }
            catch { return false; }
        }

        public static string Notes { get { return Path.Combine(Dir, "notlar.md"); } }
        public static string SettingsFile { get { return Path.Combine(Dir, "ayarlar.ini"); } }
        public static string ErrorLog { get { return Path.Combine(Dir ?? Path.GetTempPath(), "hata.log"); } }
    }
}

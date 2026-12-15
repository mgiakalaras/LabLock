using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace LabLock
{
    /// <summary>
    /// The words, the notice and the options of the browser guard. They live in LabLock-guard.txt next to the
    /// program (UTF-8). A line "@name = value" is an option, "#" starts a comment, every other line is a keyword.
    /// The LabGuard generator page writes this file from the Pi-hole Teleporter backup.
    /// </summary>
    internal sealed class GuardConfig
    {
        public const string FileName = "LabLock-guard.txt";
        public const string ImageName = "LabLock-guard.png";

        public string Title = "";
        public string Message = "";
        public string CountText = "";
        public string Footer = "";
        public int Seconds = 10;
        public string Action = "Window";
        public string Background = "#0b2545";
        public string TitleColor = "#d7261e";
        public string CountColor = "#0070c0";
        public int PauseMinutes = 120;
        public string Student = "";
        public List<string> Keywords = new List<string>();
        public List<string> Allow = new List<string>();
        public List<string> Exclude = new List<string>();

        public static string FilePath
        {
            get { return Path.Combine(AppConfig.BaseDir, FileName); }
        }

        public static string ImagePath
        {
            get { return Path.Combine(AppConfig.BaseDir, ImageName); }
        }

        public static GuardConfig Load(string path)
        {
            GuardConfig g = Defaults();
            if (!File.Exists(path)) return g;
            g.Keywords.Clear();
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim().TrimStart('﻿');
                if (line.Length == 0 || line[0] == '#') continue;
                if (line[0] == '@')
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    g.SetOption(line.Substring(1, eq - 1).Trim().ToLowerInvariant(), line.Substring(eq + 1).Trim());
                    continue;
                }
                if (!g.Keywords.Contains(line)) g.Keywords.Add(line);
            }
            return g;
        }

        private static List<string> SplitList(string value)
        {
            List<string> list = new List<string>();
            foreach (string part in value.Split(new char[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Trim().Length > 0) list.Add(part.Trim());
            }
            return list;
        }

        private void SetOption(string name, string value)
        {
            string text = value.Replace("\\n", "\n");
            int number;
            switch (name)
            {
                case "title": Title = text; break;
                case "message": Message = text; break;
                case "countdown": CountText = text; break;
                case "footer": Footer = text; break;
                case "seconds": if (int.TryParse(value, out number)) Seconds = Math.Max(1, Math.Min(120, number)); break;
                case "action": Action = value; break;
                case "background": Background = value; break;
                case "titlecolor": TitleColor = value; break;
                case "countcolor": CountColor = value; break;
                case "pauseminutes": if (int.TryParse(value, out number)) PauseMinutes = Math.Max(5, Math.Min(600, number)); break;
                case "student": Student = value; break;
                case "allow": Allow = SplitList(value); break;
                case "exclude": Exclude = SplitList(value); break;
            }
        }

        public static GuardConfig Defaults()
        {
            GuardConfig g = new GuardConfig();
            if (L.Greek)
            {
                g.Title = "Ο ιστότοπος έχει αποκλειστεί";
                g.Message = "Αυτό το περιεχόμενο δεν επιτρέπεται στο εργαστήριο.\nΗ αναζήτηση «{keyword}» καταγράφηκε.";
                g.CountText = "Ο browser θα κλείσει σε {n} δευτερόλεπτα";
                g.Footer = "Εργαστήριο Πληροφορικής";
            }
            else
            {
                g.Title = "This site is blocked";
                g.Message = "This content is not allowed in the lab.\nThe search \"{keyword}\" was logged.";
                g.CountText = "The browser closes in {n} seconds";
                g.Footer = "Computer lab";
            }
            g.Keywords.AddRange(new string[] { "crazygames", "poki", "friv", "y8", "coolmathgames", "1v1", "unblocked", "tiktok", "instagram", "steampowered", "epicgames", "roblox" });
            return g;
        }

        /// <summary>Writes the starter file the first time, like the blocklist. False when the folder is write-protected.</summary>
        public static bool EnsureFile()
        {
            if (File.Exists(FilePath)) return true;
            try
            {
                File.WriteAllText(FilePath, Defaults().ToText(null), new UTF8Encoding(true));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public string ToText(string student)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# LabLock browser guard - words that close the browser, and the notice the student sees.");
            sb.AppendLine("# Lines \"@name = value\" are options; every other line is one keyword. \\n in a text is a new line.");
            sb.AppendLine("# Keywords of up to 4 letters match only a whole word; longer ones also match without spaces");
            sb.AppendLine("# (\"crazy games\" = \"crazygames.com\"). \"re:\" in front makes a regular expression.");
            sb.AppendLine("# The LabGuard generator page makes this file from the Pi-hole Teleporter backup.");
            sb.AppendLine("@title = " + Title.Replace("\n", "\\n"));
            sb.AppendLine("@message = " + Message.Replace("\n", "\\n"));
            sb.AppendLine("@countdown = " + CountText.Replace("\n", "\\n"));
            sb.AppendLine("@footer = " + Footer.Replace("\n", "\\n"));
            sb.AppendLine("@seconds = " + Seconds);
            sb.AppendLine("# action: Tab (close the tab), Window (close the window), Browser (close the whole browser) or None");
            sb.AppendLine("@action = " + Action);
            sb.AppendLine("@background = " + Background);
            sb.AppendLine("@titlecolor = " + TitleColor);
            sb.AppendLine("@countcolor = " + CountColor);
            sb.AppendLine("@pauseminutes = " + PauseMinutes);
            sb.AppendLine("@allow = " + string.Join("; ", Allow.ToArray()));
            sb.AppendLine("@exclude = " + string.Join("; ", Exclude.ToArray()));
            if (!string.IsNullOrEmpty(student)) sb.AppendLine("@student = " + student);
            sb.AppendLine("# ---- keywords");
            foreach (string k in Keywords) sb.AppendLine(k);
            return sb.ToString();
        }
    }

    /// <summary>Finds a keyword in a window title, the same way as the generator page and LabGuard.ps1.</summary>
    internal sealed class GuardMatcher
    {
        private sealed class Rule
        {
            public Regex Pattern;
            public string Compact;
            public string Name;
        }

        private readonly List<Rule> rules = new List<Rule>();
        private readonly List<string> allow = new List<string>();

        public int Count
        {
            get { return rules.Count; }
        }

        /// <summary>Lower case, no accents, final sigma as sigma, anything that is not a letter or digit becomes one space.</summary>
        public static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(d.Length);
            foreach (char ch in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                char c = ch == 'ς' ? 'σ' : ch;
                if (char.IsLetter(c) || char.IsNumber(c)) sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
            }
            return sb.ToString().Trim();
        }

        public GuardMatcher(GuardConfig config)
        {
            foreach (string raw in config.Keywords)
            {
                string k = raw.Trim();
                if (k.Length == 0) continue;
                Rule rule = new Rule();
                if (k.StartsWith("re:", StringComparison.Ordinal))
                {
                    try
                    {
                        rule.Pattern = new Regex(k.Substring(3), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    }
                    catch (ArgumentException)
                    {
                        continue;
                    }
                    rule.Name = k.Substring(3);
                }
                else
                {
                    string n = Norm(k);
                    if (n.Length == 0) continue;
                    string c = n.Replace(" ", "");
                    rule.Name = k;
                    if (c.Length <= 4)
                    {
                        string[] parts = n.Split(' ');
                        for (int i = 0; i < parts.Length; i++) parts[i] = Regex.Escape(parts[i]);
                        rule.Pattern = new Regex("(^| )" + string.Join(" ?", parts) + "( |$)", RegexOptions.CultureInvariant);
                    }
                    else
                    {
                        rule.Compact = c;
                    }
                }
                rules.Add(rule);
            }
            foreach (string a in config.Allow)
            {
                string n = Norm(a);
                if (n.Length > 0) allow.Add(n);
            }
        }

        /// <summary>The keyword found in the title, or null.</summary>
        public string Find(string title)
        {
            string n = Norm(title);
            if (n.Length == 0) return null;
            foreach (string a in allow)
            {
                if (n.Contains(a)) return null;
            }
            string compact = n.Replace(" ", "");
            foreach (Rule r in rules)
            {
                if (r.Compact != null)
                {
                    if (compact.Contains(r.Compact)) return r.Name;
                }
                else if (r.Pattern.IsMatch(n))
                {
                    return r.Name;
                }
            }
            return null;
        }
    }

    /// <summary>The top-level windows of the desktop, read with the Windows API.</summary>
    internal static class GuardWindows
    {
        public sealed class Info
        {
            public IntPtr Handle;
            public int Pid;
            public string Title;
        }

        private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int cmd);

        public const int Minimize = 6;
        public const int Restore = 9;
        public const uint WmClose = 0x0010;

        public static string TitleOf(IntPtr hWnd)
        {
            int length = GetWindowTextLength(hWnd);
            if (length <= 0) return "";
            StringBuilder sb = new StringBuilder(length + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        public static List<Info> All()
        {
            List<Info> list = new List<Info>();
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (IsWindowVisible(hWnd))
                {
                    string title = TitleOf(hWnd);
                    if (title.Length > 0)
                    {
                        uint pid;
                        GetWindowThreadProcessId(hWnd, out pid);
                        Info info = new Info();
                        info.Handle = hWnd;
                        info.Pid = (int)pid;
                        info.Title = title;
                        list.Add(info);
                    }
                }
                return true;
            }, IntPtr.Zero);
            return list;
        }
    }

    /// <summary>The full-screen notice with the picture, the message and the countdown. It cannot be closed before the end.</summary>
    internal sealed class GuardNotice : Form
    {
        private readonly GuardConfig config;
        private readonly string keyword;
        private readonly Label count;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private int left;
        private bool mayClose;

        private static Color ColorOf(string html, Color fallback)
        {
            try
            {
                return ColorTranslator.FromHtml(html);
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        private string Fill(string text, int seconds)
        {
            return (text ?? "").Replace("{keyword}", keyword).Replace("{n}", seconds.ToString(CultureInfo.InvariantCulture))
                .Replace("{seconds}", config.Seconds.ToString(CultureInfo.InvariantCulture))
                .Replace("{pc}", Environment.MachineName).Replace("{user}", Environment.UserName);
        }

        private Label AddText(Control parent, string text, float size, bool bold, Color color, int x, int y, int width, int height)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            label.ForeColor = color;
            label.TextAlign = ContentAlignment.MiddleCenter;
            label.SetBounds(x, y, width, height);
            parent.Controls.Add(label);
            return label;
        }

        private readonly bool preview;

        /// <param name="isPreview">From the Browser guard page: Esc or a click closes it at once.</param>
        public GuardNotice(GuardConfig guardConfig, string foundKeyword, string imagePath, bool isPreview)
        {
            config = guardConfig;
            preview = isPreview;
            mayClose = isPreview;
            keyword = foundKeyword;
            left = config.Seconds;

            Rectangle screen = Screen.PrimaryScreen.Bounds;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = screen;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = ColorOf(config.Background, Color.FromArgb(11, 37, 69));

            const int width = 860;
            const int pad = 40;
            int inner = width - 2 * pad;
            Panel card = new Panel();
            card.BackColor = Color.White;
            int y = 30;

            if (File.Exists(imagePath))
            {
                try
                {
                    Image image;
                    using (FileStream stream = File.OpenRead(imagePath))
                    {
                        image = Image.FromStream(stream);
                    }
                    PictureBox picture = new PictureBox();
                    picture.SizeMode = PictureBoxSizeMode.Zoom;
                    picture.Image = image;
                    int height = Math.Min(230, inner * image.Height / Math.Max(1, image.Width));
                    picture.SetBounds(pad, y, inner, height);
                    card.Controls.Add(picture);
                    y += height + 16;
                }
                catch (Exception)
                {
                    // a broken picture only means a notice without it
                }
            }

            AddText(card, Fill(config.Title, left), 28F, true, ColorOf(config.TitleColor, Color.Firebrick), pad, y, inner, 64);
            y += 70;
            AddText(card, Fill(config.Message, left), 15F, false, Color.FromArgb(40, 40, 40), pad, y, inner, 120);
            y += 126;
            count = AddText(card, Fill(config.CountText, left), 22F, true, ColorOf(config.CountColor, Color.SteelBlue), pad, y, inner, 56);
            y += 62;
            if (config.Footer.Length > 0)
            {
                AddText(card, Fill(config.Footer, left), 10F, false, Color.Gray, pad, y, inner, 28);
                y += 30;
            }
            y += 20;
            card.SetBounds((screen.Width - width) / 2, Math.Max(0, (screen.Height - y) / 2), width, y);
            Controls.Add(card);

            timer.Interval = 1000;
            timer.Tick += OnTick;
            if (preview)
            {
                Click += delegate(object sender, EventArgs e) { Close(); };
                card.Click += delegate(object sender, EventArgs e) { Close(); };
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (preview && e.KeyCode == Keys.Escape) Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            timer.Start();
        }

        private void OnTick(object sender, EventArgs e)
        {
            left--;
            if (left <= 0)
            {
                timer.Stop();
                mayClose = true;
                Close();
                return;
            }
            count.Text = Fill(config.CountText, left);
            TopMost = true;
            Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!mayClose && e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.TaskManagerClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// The guard itself: "LabLock.exe /guard", started hidden in the student's session by a scheduled task.
    /// Every 0.7 s it reads the titles of the browser windows. A search or an opened page puts its words in the
    /// title; when one holds a keyword, the window is minimised, the notice counts down, and the browser is closed.
    /// </summary>
    internal sealed class GuardRunner : ApplicationContext
    {
        private static readonly string[] Browsers =
        {
            "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "iexplore", "browser", "chromium",
            "waterfox", "librewolf", "floorp", "thorium", "arc"
        };

        private readonly string configPath;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private readonly Dictionary<string, DateTime> recent = new Dictionary<string, DateTime>();
        private GuardConfig config;
        private GuardMatcher matcher;
        private DateTime configStamp;
        private DateTime nextConfigCheck;
        private bool busy;

        public static string DataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "LabLock"); }
        }

        public static string PauseFile
        {
            get { return Path.Combine(DataDir, "guard-pause"); }
        }

        public static string LogPath
        {
            get { return Path.Combine(DataDir, "guard-log.txt"); }
        }

        private GuardRunner(string path)
        {
            configPath = path;
            LoadConfig();
            timer.Interval = 700;
            timer.Tick += OnTick;
            timer.Start();
        }

        private void LoadConfig()
        {
            config = GuardConfig.Load(configPath);
            matcher = new GuardMatcher(config);
            configStamp = File.Exists(configPath) ? File.GetLastWriteTimeUtc(configPath) : DateTime.MinValue;
        }

        private bool Paused()
        {
            try
            {
                if (!File.Exists(PauseFile)) return false;
                return (DateTime.Now - File.GetLastWriteTime(PauseFile)).TotalMinutes < config.PauseMinutes;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (busy) return;
            busy = true;
            try
            {
                if (DateTime.UtcNow >= nextConfigCheck)
                {
                    nextConfigCheck = DateTime.UtcNow.AddSeconds(30);
                    DateTime stamp = File.Exists(configPath) ? File.GetLastWriteTimeUtc(configPath) : DateTime.MinValue;
                    if (stamp != configStamp) LoadConfig();
                }
                if (matcher.Count == 0 || Paused()) return;

                Dictionary<int, string> browsers = new Dictionary<int, string>();
                foreach (Process p in Process.GetProcesses())
                {
                    string name = p.ProcessName.ToLowerInvariant();
                    if (Array.IndexOf(Browsers, name) >= 0) browsers[p.Id] = name;
                    p.Dispose();
                }
                if (browsers.Count == 0) return;

                foreach (GuardWindows.Info window in GuardWindows.All())
                {
                    string browser;
                    if (!browsers.TryGetValue(window.Pid, out browser)) continue;
                    string keyword = matcher.Find(window.Title);
                    if (keyword == null) continue;

                    string key = window.Handle + "|" + window.Title;
                    DateTime seen;
                    if (recent.TryGetValue(key, out seen) && (DateTime.Now - seen).TotalSeconds < 20) continue;
                    recent[key] = DateTime.Now;
                    if (recent.Count > 200) recent.Clear();

                    Log(browser, keyword, window.Title);
                    GuardWindows.ShowWindow(window.Handle, GuardWindows.Minimize);
                    timer.Stop();
                    try
                    {
                        string image = Path.Combine(Path.GetDirectoryName(configPath), GuardConfig.ImageName);
                        using (GuardNotice notice = new GuardNotice(config, keyword, image, false))
                        {
                            notice.ShowDialog();
                        }
                        Act(window, browser);
                    }
                    finally
                    {
                        timer.Start();
                    }
                    break;
                }
            }
            catch (Exception)
            {
                // the guard must never stop because of one bad moment
            }
            finally
            {
                busy = false;
            }
        }

        private void Act(GuardWindows.Info window, string browser)
        {
            switch ((config.Action ?? "").Trim().ToLowerInvariant())
            {
                case "tab":
                    GuardWindows.ShowWindow(window.Handle, GuardWindows.Restore);
                    GuardWindows.SetForegroundWindow(window.Handle);
                    Thread.Sleep(300);
                    if (GuardWindows.GetForegroundWindow() == window.Handle) SendKeys.SendWait("^w");
                    else GuardWindows.PostMessage(window.Handle, GuardWindows.WmClose, IntPtr.Zero, IntPtr.Zero);
                    break;
                case "browser":
                    foreach (Process p in Process.GetProcessesByName(browser))
                    {
                        try { p.Kill(); } catch (Exception) { }
                        p.Dispose();
                    }
                    break;
                case "none":
                    GuardWindows.ShowWindow(window.Handle, GuardWindows.Restore);
                    break;
                default:
                    GuardWindows.PostMessage(window.Handle, GuardWindows.WmClose, IntPtr.Zero, IntPtr.Zero);
                    Thread.Sleep(3000);
                    if (GuardWindows.IsWindow(window.Handle) && matcher.Find(GuardWindows.TitleOf(window.Handle)) != null)
                    {
                        try
                        {
                            using (Process p = Process.GetProcessById(window.Pid)) p.Kill();
                        }
                        catch (Exception) { }
                    }
                    break;
            }
        }

        private static void Log(string browser, string keyword, string title)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.AppendAllText(LogPath, string.Join("\t", new string[]
                {
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Environment.MachineName, Environment.UserName, browser, keyword, title
                }) + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception)
            {
            }
        }

        // ------------------------------------------------------------------ command line

        /// <summary>True for /guard, /guard-pause, /guard-resume and /guard-test:"title".</summary>
        public static bool Wanted(string[] args)
        {
            foreach (string arg in args)
            {
                if (arg.StartsWith("/guard", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>
        ///   LabLock.exe /guard                 runs the guard (started by the scheduled task at sign-in)
        ///   LabLock.exe /guard-pause           the guard does nothing for @pauseminutes (default 2 hours), e.g. from Veyon
        ///   LabLock.exe /guard-resume          the guard works again
        ///   LabLock.exe /guard-test:"title"    writes to guard-log.txt which keyword the title matches
        /// The words come from LabLock-guard.txt next to the exe that runs.
        /// </summary>
        public static int Run(string[] args)
        {
            string path = GuardConfig.FilePath;
            foreach (string arg in args)
            {
                if (string.Equals(arg, "/guard-pause", StringComparison.OrdinalIgnoreCase))
                {
                    try { Directory.CreateDirectory(DataDir); File.WriteAllText(PauseFile, DateTime.Now.ToString("s")); return 0; }
                    catch (Exception) { return 1; }
                }
                if (string.Equals(arg, "/guard-resume", StringComparison.OrdinalIgnoreCase))
                {
                    try { if (File.Exists(PauseFile)) File.Delete(PauseFile); return 0; }
                    catch (Exception) { return 1; }
                }
                if (arg.StartsWith("/guard-test:", StringComparison.OrdinalIgnoreCase))
                {
                    string title = arg.Substring("/guard-test:".Length).Trim('"');
                    string found = new GuardMatcher(GuardConfig.Load(path)).Find(title);
                    Log("test", found ?? "(no match)", title);
                    return found == null ? 1 : 0;
                }
            }

            GuardConfig first = GuardConfig.Load(path);
            string user = Environment.UserName;
            if (first.Student.Length > 0 && !string.Equals(first.Student, user, StringComparison.OrdinalIgnoreCase)) return 0;
            foreach (string excluded in first.Exclude)
            {
                if (string.Equals(excluded, user, StringComparison.OrdinalIgnoreCase)) return 0;
            }

            bool created;
            using (Mutex single = new Mutex(true, @"Local\LabLockBrowserGuard", out created))
            {
                if (!created) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new GuardRunner(path));
            }
            return 0;
        }
    }

    /// <summary>
    /// The checklist line. It copies LabLock.exe, LabLock-guard.txt and LabLock-guard.png to Program Files\LabLock
    /// (students can read but not change them) and adds a scheduled task that starts "LabLock.exe /guard" hidden
    /// when the student signs in, and again every 5 minutes if it was closed.
    /// </summary>
    internal sealed class BrowserGuardSetting : Setting
    {
        private const string TaskName = "LabLock browser guard";

        public BrowserGuardSetting()
        {
            Id = Catalog.IdBrowserGuard;
            Group = Catalog.GroupBrowsers;
            Title = "Browser guard: close the browser when a blocked word is searched";
            Hint = "When the student searches for or opens something whose title holds one of the guard's words, a full-screen notice counts down and the browser closes. Words, picture and message: the Browser guard page. Pause it for a lesson from Veyon: LabLock.exe /guard-pause.";
            DefaultOn = false;
            NeedsStudent = true;
        }

        public static string InstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LabLock"); }
        }

        private static string InstalledExe
        {
            get { return Path.Combine(InstallDir, "LabLock.exe"); }
        }

        private static string InstalledConfig
        {
            get { return Path.Combine(InstallDir, GuardConfig.FileName); }
        }

        private static string Schtasks
        {
            get { return Proc.SystemTool("schtasks.exe"); }
        }

        public override string State(RunContext c)
        {
            string output;
            bool task = Proc.Run(Schtasks, "/query /tn \"" + TaskName + "\"", out output) == 0;
            if (!task) return "Not applied";
            if (!File.Exists(InstalledExe) || !File.Exists(InstalledConfig)) return "Partly applied (files missing in Program Files)";
            GuardConfig installed = GuardConfig.Load(InstalledConfig);
            return "Applied (" + installed.Keywords.Count + " words" + (installed.Student.Length > 0 ? ", watches " + installed.Student : "") + ")";
        }

        public override void Apply(RunContext c)
        {
            GuardConfig source = GuardConfig.Load(GuardConfig.FilePath);
            if (!File.Exists(GuardConfig.FilePath) || source.Keywords.Count == 0)
            {
                throw new InvalidOperationException("The browser guard has no words. Open the Browser guard page, choose the words and press Save.");
            }
            LocalUser student = c.Student;
            if (student == null) throw new InvalidOperationException("Choose the student account first.");

            StopRunning();
            Directory.CreateDirectory(InstallDir);

            string self = Application.ExecutablePath;
            if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(self, InstalledExe, true);
            }
            File.WriteAllText(InstalledConfig, source.ToText(student.Name), new UTF8Encoding(true));
            string image = Path.Combine(InstallDir, GuardConfig.ImageName);
            if (File.Exists(GuardConfig.ImagePath)) File.Copy(GuardConfig.ImagePath, image, true);
            else if (File.Exists(image)) File.Delete(image);

            string xmlPath = Path.Combine(Path.GetTempPath(), "LabLock-guard-task.xml");
            File.WriteAllText(xmlPath, TaskXml(student.Sid), Encoding.Unicode);
            try
            {
                Proc.RunOrThrow(Schtasks, "/create /f /tn \"" + TaskName + "\" /xml \"" + xmlPath + "\"", "Could not create the browser guard task");
            }
            finally
            {
                try { File.Delete(xmlPath); } catch (Exception) { }
            }

            string output;
            Proc.Run(Schtasks, "/run /tn \"" + TaskName + "\"", out output);   // starts at once if the student is signed in
            c.Log("Browser guard: " + source.Keywords.Count + " words, for '" + student.Name + "'. It starts when the student signs in.");
        }

        public override void Undo(RunContext c)
        {
            string output;
            Proc.Run(Schtasks, "/delete /f /tn \"" + TaskName + "\"", out output);
            StopRunning();
            DeleteQuietly(InstalledConfig);
            DeleteQuietly(Path.Combine(InstallDir, GuardConfig.ImageName));
            string self = Path.GetFullPath(Application.ExecutablePath);
            if (!string.Equals(self, Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase)) DeleteQuietly(InstalledExe);
            try
            {
                if (Directory.Exists(InstallDir) && Directory.GetFileSystemEntries(InstallDir).Length == 0) Directory.Delete(InstallDir);
            }
            catch (Exception)
            {
            }
        }

        private static void DeleteQuietly(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>Stops every guard started from Program Files\LabLock (in any session), never this LabLock.</summary>
        private static void StopRunning()
        {
            try
            {
                int me = Process.GetCurrentProcess().Id;
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT ProcessId, ExecutablePath FROM Win32_Process WHERE Name = 'LabLock.exe'"))
                {
                    foreach (ManagementObject process in searcher.Get())
                    {
                        int pid = Convert.ToInt32(process["ProcessId"]);
                        string path = Convert.ToString(process["ExecutablePath"]);
                        if (pid == me || !string.Equals(path, InstalledExe, StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            using (Process p = Process.GetProcessById(pid)) p.Kill();
                        }
                        catch (Exception)
                        {
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            Thread.Sleep(500);
        }

        private static string TaskXml(string studentSid)
        {
            string user = SecurityElement.Escape(studentSid);
            string exe = SecurityElement.Escape(InstalledExe);
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Description>LabLock: closes the browser when the student searches for a blocked word.</Description></RegistrationInfo>\r\n" +
                "  <Triggers>\r\n" +
                "    <LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId></LogonTrigger>\r\n" +
                "    <TimeTrigger><Repetition><Interval>PT5M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>" +
                "<StartBoundary>2026-01-01T00:00:00</StartBoundary><Enabled>true</Enabled></TimeTrigger>\r\n" +
                "  </Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\r\n" +
                "  <Settings>\r\n" +
                "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                "    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
                "    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>\r\n" +
                "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                "    <Enabled>true</Enabled>\r\n" +
                "    <Hidden>true</Hidden>\r\n" +
                "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                "    <Priority>7</Priority>\r\n" +
                "    <RestartOnFailure><Interval>PT1M</Interval><Count>999</Count></RestartOnFailure>\r\n" +
                "  </Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + exe + "</Command><Arguments>/guard</Arguments></Exec></Actions>\r\n" +
                "</Task>\r\n";
        }
    }
}

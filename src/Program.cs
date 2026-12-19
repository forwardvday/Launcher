using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace GTA6Launcher
{
    /// <summary>
    /// 单文件启动引导：把 ui 和 WebView2 依赖解到本机缓存，再按名加载。
    /// </summary>
    internal static class Boot
    {
        public static string AppDir = "";
        private static bool done;

        private static readonly string[,] RES = new string[,]
        {
            { "res.ui.index.html", "ui\\index.html" },
            { "res.gta6.ico", "gta6.ico" },
            { "res.Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.Core.dll" },
            { "res.Microsoft.Web.WebView2.WinForms.dll", "Microsoft.Web.WebView2.WinForms.dll" },
            { "res.WebView2Loader.dll", "WebView2Loader.dll" }
        };

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        public static string DataDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "GTA6Launcher");
            }
        }

        public static void Trace(string s)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.AppendAllText(Path.Combine(DataDir, "log.txt"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + s + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch { }
        }

        public static void Init()
        {
            if (done) return;
            done = true;
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
            try
            {
                AppDir = Extract();
                SetDllDirectory(AppDir);
            }
            catch
            {
                AppDir = AppDomain.CurrentDomain.BaseDirectory;
            }
            AppDomain.CurrentDomain.AssemblyResolve += OnResolve;
        }

        private static Assembly OnResolve(object sender, ResolveEventArgs e)
        {
            try
            {
                string name = new AssemblyName(e.Name).Name;
                string p = Path.Combine(AppDir, name + ".dll");
                if (File.Exists(p)) return Assembly.LoadFrom(p);
            }
            catch { }
            return null;
        }

        private static string Extract()
        {
            string dir = Path.Combine(DataDir, "app");
            Directory.CreateDirectory(dir);

            string exe = Assembly.GetExecutingAssembly().Location;
            string stamp = File.GetLastWriteTimeUtc(exe).Ticks + "-" + new FileInfo(exe).Length;
            string stampFile = Path.Combine(dir, ".stamp");

            bool fresh = false;
            try { fresh = File.Exists(stampFile) && File.ReadAllText(stampFile).Trim() == stamp; } catch { }

            if (fresh)
            {
                bool ok = true;
                for (int i = 0; i < RES.GetLength(0); i++)
                {
                    if (!File.Exists(Path.Combine(dir, RES[i, 1]))) { ok = false; break; }
                }
                if (ok) return dir;
            }

            try { foreach (var f in Directory.GetFiles(dir)) File.Delete(f); } catch { }
            try { foreach (var d in Directory.GetDirectories(dir)) Directory.Delete(d, true); } catch { }

            var asm = Assembly.GetExecutingAssembly();
            for (int i = 0; i < RES.GetLength(0); i++)
            {
                using (var st = asm.GetManifestResourceStream(RES[i, 0]))
                {
                    if (st == null) continue;
                    string target = Path.Combine(dir, RES[i, 1]);
                    string parent = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    using (var fs = new FileStream(target, FileMode.Create, FileAccess.Write))
                        st.CopyTo(fs);
                }
            }

            try { File.WriteAllText(stampFile, stamp); } catch { }
            return dir;
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private static System.Threading.Mutex singleInstanceMutex;

        [STAThread]
        private static void Main()
        {
            bool created;
            singleInstanceMutex = new System.Threading.Mutex(
                true, "Local\\GTA6Launcher.SingleInstance", out created);
            if (!created)
            {
                ActivateExistingLauncher();
                return;
            }

            Boot.Init();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
            GC.KeepAlive(singleInstanceMutex);
        }

        private static void ActivateExistingLauncher()
        {
            try
            {
                IntPtr hwnd = FindWindow(null, "GTA6 启动器");
                if (hwnd != IntPtr.Zero)
                {
                    ShowWindow(hwnd, 9); // SW_RESTORE
                    SetForegroundWindow(hwnd);
                }
            }
            catch { }
        }
    }

    internal sealed class LauncherForm : Form
    {
        private string gameRoot;
        private string victoryRoot;
        private string toolsRoot;
        private readonly string windowFile;
        private readonly string windowBackupFile;
        private readonly string sizeFile;
        private readonly string sizeBackupFile;
        private readonly string dirsFile;
        private readonly string intervalFile;
        private readonly string repoFile;
        private readonly string repoIntervalFile;
        private readonly string langFile;
        private readonly string settingsFile;
        private readonly string trackingFile;
        private readonly string usageFile;
        private readonly string backgroundFile;
        private readonly string backgroundRoot;
        private string repoRoot;
        private const int BuiltinWindowPctW = 61;
        private const int BuiltinWindowPctH = 65;
        private int pctW = BuiltinWindowPctW;
        private int pctH = BuiltinWindowPctH;
        private int userPctW = BuiltinWindowPctW;
        private int userPctH = BuiltinWindowPctH;
        private int intervalSeconds = 30;
        private int repoIntervalSeconds = 30;
        private string uiLang = "en";
        private const double DefaultBackgroundLuma = 0.10;
        private bool closeToTray = true;
        private bool restoreSize = false;
        private bool hideConsole = false;
        private bool desktopNotice = true;
        private bool showVersion = true;
        private bool minimizeAfterLaunch = false;
        private bool redDot = true;
        private string barTheme = "default";
        private string layerSort = "group";
        private bool forceExit;
        private bool backgroundHostReady;
        private FileSystemWatcher layersWatcher;
        private FileSystemWatcher toolsWatcher;
        private FileSystemWatcher repoWatcher;
        private System.Windows.Forms.Timer watchDebounce;
        private System.Windows.Forms.Timer repoDebounce;
        private const string LauncherVersion = "1.8.6";
        private const string LauncherManifestUrl = "https://github.com/forwardvday/Launcher/releases/latest/download/latest.json";
        // 部署 CloudBase 后把 usageReport 的 HTTPS 地址填在这里；留空时只本地计数，不上传。
        private const string UsageReportUrl = "https://github-launcher-d0fe69ep088bc347-1319284605.ap-shanghai.app.tcloudbase.com/usageReport";
        private string installId = "";
        private long launchCount;
        private long reportedLaunchCount;
        private string lastReportAt = "";
        private bool usageReportStarted;
        private readonly object usageLock = new object();
        private string launcherLatestVersion = "";
        private string launcherLatestUrl = "";
        private string launcherLatestSha = "";
        private string launcherLatestNotes = "";
        private bool launcherUpdateAvailable;
        private bool launcherBusy;
        private NotifyIcon trayIcon;
        private bool trayHintShown;
        private FormWindowState trayRestoreState = FormWindowState.Normal;
        private WebView2 web;
        private bool webReady;
        private bool lastMaximized;
        private string lastUpdateSignature = "";
        // 后台扫描：同一时间只跑一次，扫描期间来的新请求合并成一次补扫；toast 等 UI 操作统一回 UI 线程处理。
        private int layersScanBusy;
        private int layersScanAgain;
        private string layersPendingToast = "";
        private bool layersCheckReport;
        private int watchKickPending;
        private int repoKickPending;
        private System.Windows.Forms.Timer updateTimer;
        private System.Windows.Forms.Timer repoUpdateTimer;
        private System.Windows.Forms.Timer launchWatchTimer;
        private readonly List<LaunchWatch> launchWatches = new List<LaunchWatch>();
        private sealed class LaunchWatch
        {
            public int CmdPid;
            public DateTime Started;
            public int GamePid;
            public DateTime GameEndedAt;
            public IntPtr ConsoleHwnd;
        }
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();

        private static readonly Regex VersionRx = new Regex(
            @"(v?\d{4}\.\d{1,2}\.\d{1,2}(?:\.\d+)?(?:-[A-Za-z0-9]+)?|v?\d+(?:\.\d+){1,3}(?:-[A-Za-z0-9]+)?)$",
            RegexOptions.IgnoreCase);

        private static readonly Regex VersionTokenRx = new Regex(
            @"^(?<v>v?)(?<num>\d+(?:\.\d+){1,3})(?<suffix>-[A-Za-z0-9]+)?$",
            RegexOptions.IgnoreCase);


        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        public LauncherForm()
        {
            gameRoot = "";
            victoryRoot = "";
            toolsRoot = "";
            windowFile = Path.Combine(Boot.DataDir, "window.txt");
            windowBackupFile = Path.Combine(Boot.DataDir, "window-backup.txt");
            sizeFile = Path.Combine(Boot.DataDir, "size.txt");
            sizeBackupFile = Path.Combine(Boot.DataDir, "size-backup.txt");
            dirsFile = Path.Combine(Boot.DataDir, "dirs.txt");
            intervalFile = Path.Combine(Boot.DataDir, "interval.txt");
            repoFile = Path.Combine(Boot.DataDir, "repo.txt");
            repoIntervalFile = Path.Combine(Boot.DataDir, "repointerval.txt");
            langFile = Path.Combine(Boot.DataDir, "lang.txt");
            settingsFile = Path.Combine(Boot.DataDir, "settings.txt");
            trackingFile = Path.Combine(Boot.DataDir, "tracking.json");
            usageFile = Path.Combine(Boot.DataDir, "usage.json");
            backgroundRoot = Path.Combine(Boot.DataDir, "assets");
            backgroundFile = Path.Combine(backgroundRoot, "background.jpg");
            repoRoot = @"D:\下载\源码仓库";
            json.MaxJsonLength = int.MaxValue;
            LoadDirs();
            LoadInterval();
            LoadRepo();
            LoadRepoInterval();
            LoadLang();
            LoadSettings();
            LoadUsage();

            Text = uiLang == "en" ? "GTA6 Launcher" : "GTA6 启动器";
            BackColor = Color.FromArgb(7, 7, 12);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            MinimumSize = new Size(980, 620);
            MaximizeBox = false;
            KeyPreview = true;

            LoadWindowSize();
            lastMaximized = WindowState == FormWindowState.Maximized;
            try
            {
                string ico = Path.Combine(Boot.AppDir, "gta6.ico");
                if (File.Exists(ico)) Icon = new Icon(ico);
            }
            catch { }
            InitTrayIcon();

            web = new WebView2();
            web.Dock = DockStyle.Fill;
            try { web.DefaultBackgroundColor = Color.FromArgb(7, 7, 12); } catch { }
            Controls.Add(web);

            Shown += async delegate { await InitWeb(); };
            ResizeEnd += delegate
            {
                if (WindowState == FormWindowState.Normal)
                {
                    SyncPercentFromWindow();
                    SaveWindowSize();
                    SendWindowSize();
                }
            };
            Resize += delegate
            {
                bool maximized = WindowState == FormWindowState.Maximized;
                if (maximized != lastMaximized)
                {
                    lastMaximized = maximized;
                    SendWindowState();
                }
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (closeToTray && !forceExit
                    && e.CloseReason != CloseReason.WindowsShutDown
                    && e.CloseReason != CloseReason.TaskManagerClosing)
                {
                    e.Cancel = true;
                    HideToTray();
                    return;
                }
                if (e.CloseReason != CloseReason.WindowsShutDown)
                {
                    // 启动器真的退出时，把仍然隐藏的 cmd 窗口恢复出来，
                    // 让用户能自己看到并关闭它，而不是留下一个隐形进程锁目录。
                    RevealHiddenConsoles();
                }
                if (WindowState == FormWindowState.Normal)
                {
                    SyncPercentFromWindow();
                    SaveWindowSize();
                }
                try { if (updateTimer != null) updateTimer.Stop(); } catch { }
                try { if (repoUpdateTimer != null) repoUpdateTimer.Stop(); } catch { }
                try { if (launchWatchTimer != null) launchWatchTimer.Stop(); } catch { }
                StopWatchers();
                try { if (watchDebounce != null) { watchDebounce.Stop(); watchDebounce.Dispose(); } } catch { }
                try { if (repoDebounce != null) { repoDebounce.Stop(); repoDebounce.Dispose(); } } catch { }
                try { if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); trayIcon = null; } } catch { }
            };

            updateTimer = new System.Windows.Forms.Timer();
            updateTimer.Interval = 30000;
            updateTimer.Tick += delegate { SendLayers(null); };

            repoUpdateTimer = new System.Windows.Forms.Timer();
            repoUpdateTimer.Interval = 30000;
            repoUpdateTimer.Tick += delegate { SendLayers(null); };

            // 隐藏启动的 cmd 可能因为脚本卡住而一直不退；这里盯着它启动出来的
            // 游戏进程，游戏一结束就把整棵 cmd 树收掉，不留下隐藏窗口占目录。
            launchWatchTimer = new System.Windows.Forms.Timer();
            launchWatchTimer.Interval = 2000;
            launchWatchTimer.Tick += delegate { CheckLaunchWatches(); };
            launchWatchTimer.Start();

            watchDebounce = new System.Windows.Forms.Timer();
            watchDebounce.Interval = 900;
            watchDebounce.Tick += delegate
            {
                watchDebounce.Stop();
                SendLayers(null);
            };

            repoDebounce = new System.Windows.Forms.Timer();
            repoDebounce.Interval = 900;
            repoDebounce.Tick += delegate
            {
                repoDebounce.Stop();
                SendLayers(null);
            };

            ApplyIntervalMode();
            ApplyRepoIntervalMode();
            ReportUsage();
        }

        private static string GameRootFromLayers(string layersRoot)
        {
            try
            {
                string root = (layersRoot ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (root.Length == 0) return "";
                if (string.Equals(Path.GetFileName(root), "victory", StringComparison.OrdinalIgnoreCase))
                {
                    string parent = Path.GetDirectoryName(root);
                    if (!string.IsNullOrEmpty(parent)) return parent;
                }
                return root;
            }
            catch { return ""; }
        }

        private void LoadWindowSize()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int userW = BuiltinWindowPctW;
            int userH = BuiltinWindowPctH;

            // 第二层：用户点“应用”保存的窗口尺寸；缺失时回退到内置的 61×65。
            int savedW, savedH;
            if (TryReadWindowPercent(sizeFile, out savedW, out savedH)
                || TryReadWindowPercent(sizeBackupFile, out savedW, out savedH))
            {
                userW = savedW;
                userH = savedH;
            }
            userPctW = userW;
            userPctH = userH;

            // 第一层：退出后窗口尺寸。开关开启且记录有效时优先使用；
            // 没有记录或记录无效，再使用用户窗口尺寸，最后才是内置默认。
            pctW = userPctW;
            pctH = userPctH;
            if (restoreSize)
            {
                int exitW, exitH;
                if (TryReadExitWindowPercent(windowFile, wa, out exitW, out exitH)
                    || TryReadExitWindowPercent(windowBackupFile, wa, out exitW, out exitH))
                {
                    pctW = exitW;
                    pctH = exitH;
                }
            }

            Width = Math.Max(980, (int)(wa.Width * pctW / 100.0));
            Height = Math.Max(620, (int)(wa.Height * pctH / 100.0));

            Left = wa.Left + (wa.Width - Width) / 2;
            Top = wa.Top + (wa.Height - Height) / 2;
        }

        private static bool TryReadWindowPercent(string file, out int w, out int h)
        {
            w = 0;
            h = 0;
            try
            {
                if (!File.Exists(file)) return false;
                string[] p = File.ReadAllText(file).Split('x');
                int a, b;
                if (p.Length == 2 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b))
                {
                    w = Math.Max(40, Math.Min(100, a));
                    h = Math.Max(40, Math.Min(100, b));
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TryReadExitWindowPercent(string file, Rectangle wa, out int w, out int h)
        {
            w = 0;
            h = 0;
            try
            {
                if (!File.Exists(file)) return false;
                string[] p = File.ReadAllText(file).Split('x');
                int a, b;
                if (p.Length != 2 || !int.TryParse(p[0], out a) || !int.TryParse(p[1], out b)) return false;
                if (a < 980 || b < 620 || a > wa.Width + 40 || b > wa.Height + 40) return false;
                w = Math.Max(40, Math.Min(100, (int)Math.Round(a * 100.0 / wa.Width)));
                h = Math.Max(40, Math.Min(100, (int)Math.Round(b * 100.0 / wa.Height)));
                return true;
            }
            catch { }
            return false;
        }

        private void SaveUserWindowSize()
        {
            try
            {
                Directory.CreateDirectory(Boot.DataDir);
                string value = userPctW + "x" + userPctH;
                File.WriteAllText(sizeFile, value, Encoding.UTF8);
                File.WriteAllText(sizeBackupFile, value, Encoding.UTF8);
            }
            catch { }
        }

        private void SaveWindowSize()
        {
            try
            {
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                if (wa.Width <= 0 || wa.Height <= 0) return;
                pctW = Math.Max(40, Math.Min(100, (int)Math.Round(Width * 100.0 / wa.Width)));
                pctH = Math.Max(40, Math.Min(100, (int)Math.Round(Height * 100.0 / wa.Height)));
                Directory.CreateDirectory(Boot.DataDir);
                string value = Width + "x" + Height;
                File.WriteAllText(windowFile, value, Encoding.UTF8);
                File.WriteAllText(windowBackupFile, value, Encoding.UTF8);
            }
            catch { }
        }

        private void LoadDirs()
        {
            try
            {
                if (!File.Exists(dirsFile)) return;
                string layers = "";
                string tools = "";
                bool hasConfigured = false;
                bool configured = false;
                foreach (string line in File.ReadAllLines(dirsFile, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string key = line.Substring(0, i).Trim().ToLowerInvariant();
                    string value = line.Substring(i + 1).Trim();
                    if (key == "configured")
                    {
                        hasConfigured = true;
                        configured = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                    }
                    if (key == "layers") layers = value;
                    if (key == "tools") tools = value;
                }
                if (hasConfigured)
                {
                    if (!configured) return;
                }
                else
                {
                    // 兼容旧版留下的记录：自己选过的目录继续保留；
                    // 但旧版硬编码的默认 victory 路径按“未选择”处理，避免升级后自动带入默认目录。
                    if (layers.Length == 0 && tools.Length == 0) return;
                    if (layers.Length > 0 && SamePath(layers, @"D:\Games\GAT6\victory"))
                    {
                        layers = "";
                        tools = "";
                    }
                }
                if (layers.Length > 0)
                {
                    victoryRoot = layers;
                    gameRoot = GameRootFromLayers(layers);
                }
                if (tools.Length > 0) toolsRoot = NormalizeToolsRoot(tools);
                if (!hasConfigured && (victoryRoot.Length > 0 || toolsRoot.Length > 0)) SaveDirs();
            }
            catch { }
        }

        private void SaveDirs()
        {
            try
            {
                Directory.CreateDirectory(Boot.DataDir);
                File.WriteAllText(dirsFile,
                    "configured=1\r\nlayers=" + victoryRoot + "\r\ntools=" + toolsRoot + "\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }

        private void LoadInterval()
        {
            try
            {
                if (!File.Exists(intervalFile)) return;
                int seconds;
                if (!int.TryParse(File.ReadAllText(intervalFile).Trim(), out seconds)) return;
                if (seconds < 0) intervalSeconds = -1;
                else if (seconds == 0) intervalSeconds = 0;
                else intervalSeconds = Math.Max(5, Math.Min(3600, seconds));
            }
            catch { }
        }

        private void LoadRepo()
        {
            try
            {
                if (!File.Exists(repoFile)) return;
                string path = File.ReadAllText(repoFile).Trim();
                if (path.Length == 0) return;
                repoRoot = path;
            }
            catch { }
        }

        private void SaveRepo()
        {
            try
            {
                Directory.CreateDirectory(Boot.DataDir);
                File.WriteAllText(repoFile, repoRoot ?? "", new UTF8Encoding(false));
            }
            catch { }
        }

        private void LoadRepoInterval()
        {
            try
            {
                if (!File.Exists(repoIntervalFile)) return;
                int seconds;
                if (!int.TryParse(File.ReadAllText(repoIntervalFile).Trim(), out seconds)) return;
                if (seconds < 0) repoIntervalSeconds = -1;
                else if (seconds == 0) repoIntervalSeconds = 0;
                else repoIntervalSeconds = Math.Max(5, Math.Min(3600, seconds));
            }
            catch { }
        }

        private void SaveRepoInterval()
        {
            try
            {
                Directory.CreateDirectory(Boot.DataDir);
                File.WriteAllText(repoIntervalFile, repoIntervalSeconds.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private void SaveInterval()
        {
            try
            {
                Directory.CreateDirectory(Boot.DataDir);
                File.WriteAllText(intervalFile, intervalSeconds.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        private void LoadLang()
        {
            try
            {
                if (!File.Exists(langFile)) return;
                string value = File.ReadAllText(langFile).Trim().ToLowerInvariant();
                uiLang = value == "en" ? "en" : "zh";
            }
            catch { }
        }

        private void SaveLang()
        {
            try
            {
                Directory.CreateDirectory(Boot.DataDir);
                File.WriteAllText(langFile, uiLang, Encoding.UTF8);
            }
            catch { }
        }

        private void LoadSettings()
        {
            try
            {
                if (!File.Exists(settingsFile)) return;
                foreach (string line in File.ReadAllLines(settingsFile, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string key = line.Substring(0, i).Trim().ToLowerInvariant();
                    string raw = line.Substring(i + 1).Trim();
                    bool on = raw == "1";
                    if (key == "closetotray") closeToTray = on;
                    else if (key == "restoresize") restoreSize = on;
                    else if (key == "hideconsole") hideConsole = on;
                    else if (key == "desktopnotice") desktopNotice = on;
                    else if (key == "showversion") showVersion = on;
                    else if (key == "minimizeafterlaunch") minimizeAfterLaunch = on;
                    else if (key == "reddot") redDot = on;
                    else if (key == "bartheme" && (raw == "default" || raw == "blue" || raw == "wine")) barTheme = raw;
                    else if (key == "layersort" && (raw == "alpha" || raw == "group")) layerSort = raw;
                }
            }
            catch { }
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Boot.DataDir);
                File.WriteAllText(settingsFile,
                    "closeToTray=" + (closeToTray ? "1" : "0") + "\r\n" +
                    "restoreSize=" + (restoreSize ? "1" : "0") + "\r\n" +
                    "hideConsole=" + (hideConsole ? "1" : "0") + "\r\n" +
                    "desktopNotice=" + (desktopNotice ? "1" : "0") + "\r\n" +
                    "showVersion=" + (showVersion ? "1" : "0") + "\r\n" +
                    "minimizeAfterLaunch=" + (minimizeAfterLaunch ? "1" : "0") + "\r\n" +
                    "redDot=" + (redDot ? "1" : "0") + "\r\n" +
                    "barTheme=" + barTheme + "\r\n" +
                    "layerSort=" + layerSort + "\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }

        private bool UsageOptedOut()
        {
            try
            {
                return File.Exists(Path.Combine(Boot.DataDir, "usage-optout.flag"));
            }
            catch { return false; }
        }

        private void LoadUsage()
        {
            if (UsageOptedOut()) return;
            try
            {
                if (File.Exists(usageFile))
                {
                    Dictionary<string, object> data = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(usageFile, Encoding.UTF8));
                    if (data != null)
                    {
                        installId = Convert.ToString(data.ContainsKey("installId") ? data["installId"] : "");
                        long.TryParse(Convert.ToString(data.ContainsKey("launchCount") ? data["launchCount"] : "0"), out launchCount);
                        long.TryParse(Convert.ToString(data.ContainsKey("reportedLaunchCount") ? data["reportedLaunchCount"] : "0"), out reportedLaunchCount);
                        lastReportAt = Convert.ToString(data.ContainsKey("lastReportAt") ? data["lastReportAt"] : "");
                    }
                }
            }
            catch { }

            if (!Regex.IsMatch(installId ?? "", "^[a-f0-9]{32}$", RegexOptions.IgnoreCase))
                installId = Guid.NewGuid().ToString("N");
            if (launchCount < 0) launchCount = 0;
            if (reportedLaunchCount < 0) reportedLaunchCount = 0;

            launchCount++;
            SaveUsage();
        }

        private void SaveUsage()
        {
            try
            {
                lock (usageLock)
                {
                    Directory.CreateDirectory(Boot.DataDir);
                    Dictionary<string, object> data = new Dictionary<string, object>();
                    data["installId"] = installId;
                    data["launchCount"] = launchCount;
                    data["reportedLaunchCount"] = reportedLaunchCount;
                    data["lastReportAt"] = lastReportAt ?? "";
                    File.WriteAllText(usageFile, json.Serialize(data), Encoding.UTF8);
                }
            }
            catch { }
        }

        private void ReportUsage()
        {
            if (usageReportStarted) return;
            usageReportStarted = true;
            if (UsageOptedOut()) return;
            string endpoint = (UsageReportUrl ?? "").Trim();
            if (endpoint.Length == 0) return;

            long sendingLaunchCount = launchCount;
            string sendingVersion = LauncherVersion;
            string sendingLang = uiLang;
            string sendingOs = Environment.OSVersion.VersionString;
            Task.Run(delegate
            {
                try
                {
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["installId"] = installId;
                    payload["launchCount"] = sendingLaunchCount;
                    payload["version"] = sendingVersion;
                    payload["lang"] = sendingLang;
                    payload["os"] = sendingOs;

                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    byte[] body = Encoding.UTF8.GetBytes(serializer.Serialize(payload));
                    HttpWebRequest request = (HttpWebRequest)WebRequest.Create(endpoint);
                    request.Method = "POST";
                    request.ContentType = "application/json; charset=utf-8";
                    request.Accept = "application/json";
                    request.UserAgent = "GTA6Launcher/" + LauncherVersion;
                    request.Timeout = 5000;
                    request.ReadWriteTimeout = 5000;
                    request.KeepAlive = false;
                    request.ContentLength = body.Length;
                    using (Stream stream = request.GetRequestStream())
                    {
                        stream.Write(body, 0, body.Length);
                    }
                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    {
                        if ((int)response.StatusCode >= 200 && (int)response.StatusCode < 300)
                        {
                            reportedLaunchCount = Math.Max(reportedLaunchCount, sendingLaunchCount);
                            lastReportAt = DateTime.UtcNow.ToString("o");
                            SaveUsage();
                        }
                    }
                }
                catch { }
            });
        }

        private void SendSettings()
        {
            if (!webReady) return;
            try
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["cmd"] = "settings";
                msg["closeToTray"] = closeToTray;
                msg["restoreSize"] = restoreSize;
                msg["hideConsole"] = hideConsole;
                msg["desktopNotice"] = desktopNotice;
                msg["showVersion"] = showVersion;
                msg["minimizeAfterLaunch"] = minimizeAfterLaunch;
                msg["redDot"] = redDot;
                msg["barTheme"] = barTheme;
                msg["layerSort"] = layerSort;
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
            }
            catch { }
        }

        private void SetSetting(string key, bool on)
        {
            switch ((key ?? "").ToLowerInvariant())
            {
                case "closetotray": closeToTray = on; break;
                case "restoresize": restoreSize = on; break;
                case "hideconsole": hideConsole = on; break;
                case "desktopnotice": desktopNotice = on; break;
                case "showversion": showVersion = on; break;
                case "minimizeafterlaunch": minimizeAfterLaunch = on; break;
                case "reddot": redDot = on; break;
                default: return;
            }
            SaveSettings();
            SendSettings();
        }

        private void SetTheme(string name)
        {
            string next = (name ?? "").Trim().ToLowerInvariant();
            if (next != "default" && next != "blue" && next != "wine") return;
            barTheme = next;
            SaveSettings();
            SendSettings();
        }

        private void SetLayerSort(string value)
        {
            string next = (value ?? "").Trim().ToLowerInvariant();
            if (next != "alpha" && next != "group") return;
            layerSort = next;
            SaveSettings();
            SendSettings();
        }

        private static double ComputeBackgroundLuma(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (Image source = Image.FromStream(fs))
                using (Bitmap sample = new Bitmap(64, 64))
                {
                    using (Graphics g = Graphics.FromImage(sample))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(source, 0, 0, 64, 64);
                    }
                    double sum = 0;
                    for (int y = 0; y < 64; y++)
                    {
                        for (int x = 0; x < 64; x++)
                        {
                            Color c = sample.GetPixel(x, y);
                            sum += (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
                        }
                    }
                    return sum / (64.0 * 64.0);
                }
            }
            catch { return DefaultBackgroundLuma; }
        }

        private void SendBackground(string reason)
        {
            if (!webReady) return;
            try
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["cmd"] = "background";
                msg["reason"] = reason ?? "";
                string url = "";
                double luma = DefaultBackgroundLuma;
                if (File.Exists(backgroundFile))
                {
                    luma = ComputeBackgroundLuma(backgroundFile);
                    if (backgroundHostReady)
                    {
                        url = "https://gta6.local/background.jpg?v=" +
                            File.GetLastWriteTimeUtc(backgroundFile).Ticks;
                    }
                    else
                    {
                        byte[] bytes = File.ReadAllBytes(backgroundFile);
                        url = "data:image/jpeg;base64," + Convert.ToBase64String(bytes);
                    }
                }
                msg["url"] = url;
                msg["luma"] = luma;
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
            }
            catch (Exception ex)
            {
                Boot.Trace("send background fail " + ex);
            }
        }

        private void PickBackground()
        {
            try
            {
                using (OpenFileDialog dialog = new OpenFileDialog())
                {
                    dialog.Title = uiLang == "en" ? "Choose a launch background" : "选择启动背景";
                    dialog.Filter = uiLang == "en"
                        ? "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|All files|*.*"
                        : "图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|所有文件|*.*";
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    SaveBackgroundImage(dialog.FileName);
                }
            }
            catch (Exception ex)
            {
                Boot.Trace("pick background fail " + ex);
                Toast(uiLang == "en"
                    ? "This image cannot be read. Try another one."
                    : "这张图读取不了，换一张试试。");
            }
        }

        private void SaveBackgroundImage(string source)
        {
            const int maxW = 1920;
            const int maxH = 1080;
            Directory.CreateDirectory(backgroundRoot);
            using (Image sourceImage = Image.FromFile(source))
            {
                double scale = Math.Min(1.0, Math.Min(
                    (double)maxW / sourceImage.Width,
                    (double)maxH / sourceImage.Height));
                int width = Math.Max(1, (int)Math.Round(sourceImage.Width * scale));
                int height = Math.Max(1, (int)Math.Round(sourceImage.Height * scale));
                using (Bitmap bitmap = new Bitmap(width, height))
                {
                    using (Graphics graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.CompositingMode = CompositingMode.SourceCopy;
                        graphics.CompositingQuality = CompositingQuality.HighQuality;
                        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        graphics.SmoothingMode = SmoothingMode.HighQuality;
                        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        graphics.Clear(Color.FromArgb(7, 7, 12));
                        graphics.DrawImage(sourceImage, 0, 0, width, height);
                    }
                    bitmap.Save(backgroundFile, ImageFormat.Jpeg);
                }
            }
            SendBackground("pick");
        }

        private void ResetBackground()
        {
            try
            {
                if (File.Exists(backgroundFile))
                {
                    FileSystem.DeleteFile(backgroundFile,
                        UIOption.OnlyErrorDialogs,
                        RecycleOption.SendToRecycleBin);
                }
                SendBackground("reset");
            }
            catch (Exception ex)
            {
                Boot.Trace("reset background fail " + ex);
                Toast(uiLang == "en"
                    ? "Could not reset the background. Close any app using it and retry."
                    : "恢复默认背景失败，请关闭占用这张图片的程序后重试。");
            }
        }

        private void SendPaths()
        {
            if (!webReady) return;
            try
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["cmd"] = "paths";
                msg["layers"] = Directory.Exists(victoryRoot) ? victoryRoot : "";
                msg["tools"] = Directory.Exists(toolsRoot) ? toolsRoot : "";
                msg["interval"] = intervalSeconds;
                msg["repoInterval"] = repoIntervalSeconds;
                msg["repo"] = Directory.Exists(repoRoot) ? repoRoot : "";
                msg["lang"] = uiLang;
                try
                {
                    if (File.Exists(trackingFile))
                    {
                        string raw = File.ReadAllText(trackingFile, Encoding.UTF8);
                        if (!string.IsNullOrWhiteSpace(raw)) msg["tracking"] = json.Deserialize<Dictionary<string, object>>(raw);
                    }
                }
                catch (Exception ex)
                {
                    Boot.Trace("load tracking fail " + ex);
                }
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
            }
            catch { }
        }

        private void ApplyWindowPercent(int w, int h)
        {
            userPctW = Math.Max(40, Math.Min(100, w));
            userPctH = Math.Max(40, Math.Min(100, h));
            pctW = userPctW;
            pctH = userPctH;
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            Width = Math.Max(980, (int)(wa.Width * pctW / 100.0));
            Height = Math.Max(620, (int)(wa.Height * pctH / 100.0));
            Left = wa.Left + (wa.Width - Width) / 2;
            Top = wa.Top + (wa.Height - Height) / 2;
            SaveUserWindowSize();
            SaveWindowSize();
            SendWindowSize();
        }

        private void SyncPercentFromWindow()
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            if (wa.Width <= 0 || wa.Height <= 0) return;
            pctW = Math.Max(40, Math.Min(100, (int)Math.Round(Width * 100.0 / wa.Width)));
            pctH = Math.Max(40, Math.Min(100, (int)Math.Round(Height * 100.0 / wa.Height)));
        }

        private void ResizeStart(string dir)
        {
            if (WindowState == FormWindowState.Maximized) return;
            int hit = 0;
            switch ((dir ?? "").ToLowerInvariant())
            {
                case "left": hit = 10; break;
                case "right": hit = 11; break;
                case "top": hit = 12; break;
                case "topleft": hit = 13; break;
                case "topright": hit = 14; break;
                case "bottom": hit = 15; break;
                case "bottomleft": hit = 16; break;
                case "bottomright": hit = 17; break;
            }
            if (hit == 0) return;
            try
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, hit, 0); // WM_NCLBUTTONDOWN
            }
            catch { }
        }

        private void SendWindowSize()
        {
            if (!webReady) return;
            try
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["cmd"] = "windowSize";
                msg["w"] = pctW;
                msg["h"] = pctH;
                msg["defaultW"] = userPctW;
                msg["defaultH"] = userPctH;
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
            }
            catch { }
        }

        private void SendWindowState()
        {
            if (!webReady) return;
            try
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["cmd"] = "windowState";
                msg["maximized"] = WindowState == FormWindowState.Maximized;
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
            }
            catch { }
        }

        private async Task InitWeb()
        {
            try
            {
                string dataDir = Path.Combine(Boot.DataDir, "webview");
                Directory.CreateDirectory(dataDir);
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, dataDir);
                await web.EnsureCoreWebView2Async(env);

                CoreWebView2 core = web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.IsSwipeNavigationEnabled = false;
                try
                {
                    Directory.CreateDirectory(backgroundRoot);
                    core.SetVirtualHostNameToFolderMapping(
                        "gta6.local",
                        backgroundRoot,
                        CoreWebView2HostResourceAccessKind.Allow);
                    backgroundHostReady = true;
                }
                catch (Exception bgEx)
                {
                    backgroundHostReady = false;
                    Boot.Trace("background host mapping fail " + bgEx);
                }
                core.WebMessageReceived += OnWebMessage;
                core.NavigationCompleted += OnNavigationCompleted;
                core.NavigateToString(ReadResource("res.ui.index.html"));
                Boot.Trace("web init ok");
            }
            catch (Exception ex)
            {
                Boot.Trace("web init fail " + ex);
                MessageBox.Show("启动器界面没有加载起来。\r\n\r\n" + ex.Message,
                    "GTA6 启动器", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (!e.IsSuccess) { Boot.Trace("nav fail " + e.WebErrorStatus); return; }
            webReady = true;
            Boot.Trace("nav done");
            Task.Delay(120).ContinueWith(delegate { try { BeginInvoke(new Action(delegate { SendLayers(null); SendWindowSize(); SendWindowState(); SendPaths(); SendSettings(); SendLauncherVersion(); SendBackground("init"); })); } catch { } });
            Task.Delay(1200).ContinueWith(delegate { try { BeginInvoke(new Action(delegate { CheckLauncherUpdate(false); })); } catch { } });
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                string raw = e.WebMessageAsJson;
                Dictionary<string, object> msg = json.Deserialize<Dictionary<string, object>>(raw);
                if (msg == null) return;
                string cmd = msg.ContainsKey("cmd") ? Convert.ToString(msg["cmd"]) : "";
                if (cmd == "ready")
                {
                    SendLayers(null);
                    SendSettings();
                    SendBackground("init");
                    return;
                }
                if (cmd == "rescan")
                {
                    SendLayers("已重新扫描 " + LayerRootName() + " 目录");
                    SendPaths();
                    return;
                }
                if (cmd == "launch")
                {
                    string layer = msg.ContainsKey("layer") ? Convert.ToString(msg["layer"]) : "";
                    string entry = msg.ContainsKey("entry") ? Convert.ToString(msg["entry"]) : "";
                    bool minimizeAfterLaunch = msg.ContainsKey("minimize") && Convert.ToBoolean(msg["minimize"]);
                    bool forceVisible = msg.ContainsKey("setup") && Convert.ToBoolean(msg["setup"]);
                    LaunchLayer(layer, entry, minimizeAfterLaunch, forceVisible);
                    return;
                }
                if (cmd == "open")
                {
                    string layer = msg.ContainsKey("layer") ? Convert.ToString(msg["layer"]) : "";
                    OpenLayer(layer);
                    return;
                }
                if (cmd == "openRoot") { OpenLayersRoot(); return; }
                if (cmd == "openTool") { OpenTools(); return; }
                if (cmd == "openPath")
                {
                    OpenToolPath(msg.ContainsKey("path") ? Convert.ToString(msg["path"]) : "");
                    return;
                }
                if (cmd == "openUrl")
                {
                    OpenExternalUrl(msg.ContainsKey("url") ? Convert.ToString(msg["url"]) : "");
                    return;
                }
                if (cmd == "pickFolder")
                {
                    PickFolder(msg.ContainsKey("kind") ? Convert.ToString(msg["kind"]) : "");
                    return;
                }
                if (cmd == "pickBackground") { PickBackground(); return; }
                if (cmd == "resetBackground") { ResetBackground(); return; }
                if (cmd == "saveTracking")
                {
                    try
                    {
                        Directory.CreateDirectory(Boot.DataDir);
                        object payload = msg.ContainsKey("tracking") ? msg["tracking"] : null;
                        if (payload != null)
                            File.WriteAllText(trackingFile, json.Serialize(payload), new UTF8Encoding(false));
                    }
                    catch (Exception ex)
                    {
                        Boot.Trace("save tracking fail " + ex);
                    }
                    return;
                }
                if (cmd == "setSetting")
                {
                    string key = msg.ContainsKey("key") ? Convert.ToString(msg["key"]) : "";
                    bool on = msg.ContainsKey("value") && Convert.ToBoolean(msg["value"]);
                    SetSetting(key, on);
                    return;
                }
                if (cmd == "setTheme")
                {
                    SetTheme(msg.ContainsKey("value") ? Convert.ToString(msg["value"]) : "");
                    return;
                }
                if (cmd == "setLayerSort")
                {
                    SetLayerSort(msg.ContainsKey("value") ? Convert.ToString(msg["value"]) : "");
                    return;
                }
                if (cmd == "setInterval")
                {
                    int seconds = msg.ContainsKey("seconds") ? Convert.ToInt32(msg["seconds"]) : intervalSeconds;
                    SetInterval(seconds);
                    return;
                }
                if (cmd == "setRepoInterval")
                {
                    int seconds = msg.ContainsKey("seconds") ? Convert.ToInt32(msg["seconds"]) : repoIntervalSeconds;
                    SetRepoInterval(seconds);
                    return;
                }
                if (cmd == "setUiLang")
                {
                    uiLang = string.Equals(Convert.ToString(msg.ContainsKey("lang") ? msg["lang"] : "zh"), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";
                    SaveLang();
                    Text = uiLang == "en" ? "GTA6 Launcher" : "GTA6 启动器";
                    return;
                }
                if (cmd == "check") { CheckUpdates(); return; }
                if (cmd == "checkLauncher") { CheckLauncherUpdate(true); return; }
                if (cmd == "installLauncher") { InstallLauncherUpdate(); return; }
                if (cmd == "resizeStart")
                {
                    ResizeStart(Convert.ToString(msg["dir"]));
                    return;
                }
                if (cmd == "resize")
                {
                    int w = msg.ContainsKey("w") ? Convert.ToInt32(msg["w"]) : pctW;
                    int h = msg.ContainsKey("h") ? Convert.ToInt32(msg["h"]) : pctH;
                    ApplyWindowPercent(w, h);
                    return;
                }
                if (cmd == "drag") { DragWindow(); return; }
                if (cmd == "minimize") { WindowState = FormWindowState.Minimized; return; }
                if (cmd == "maximize")
                {
                    WindowState = WindowState == FormWindowState.Maximized
                        ? FormWindowState.Normal : FormWindowState.Maximized;
                    lastMaximized = WindowState == FormWindowState.Maximized;
                    SendWindowState();
                    return;
                }
                if (cmd == "close") { Close(); return; }
                if (cmd == "update")
                {
                    string layer = msg.ContainsKey("layer") ? Convert.ToString(msg["layer"]) : "";
                    InstallUpdate(layer);
                    return;
                }
            }
            catch (Exception ex)
            {
                Boot.Trace("msg fail " + ex.Message);
            }
        }

        private void SendLayers(string toast)
        {
            if (!webReady) return;
            if (!string.IsNullOrEmpty(toast)) layersPendingToast = toast;
            StartLayersScan();
        }

        // 扫描放到后台线程：目录遍历、读热键文档、统计工具文件和比对仓库都要花时间，
        // 在 UI 线程同步跑会让窗口每次刷新都卡一下；扫描期间再来请求只记一次补扫。
        private void StartLayersScan()
        {
            if (!webReady) return;
            if (System.Threading.Interlocked.CompareExchange(ref layersScanBusy, 1, 0) != 0)
            {
                System.Threading.Interlocked.Exchange(ref layersScanAgain, 1);
                return;
            }
            Task.Factory.StartNew(delegate
            {
                List<Dictionary<string, object>> list = null;
                List<Dictionary<string, object>> tools = null;
                string error = "";
                try
                {
                    list = ScanLayers();
                    tools = ScanToolFolder();
                }
                catch (Exception ex) { error = ex.ToString(); }
                try
                {
                    if (IsDisposed)
                    {
                        System.Threading.Interlocked.Exchange(ref layersScanBusy, 0);
                        return;
                    }
                    // 文件 IO 已经结束，先把忙标记清掉再回 UI 线程；这样更新预检等待扫描结束时不会卡在等 UI 线程。
                    System.Threading.Interlocked.Exchange(ref layersScanBusy, 0);
                    BeginInvoke(new Action(delegate { FinishLayersScan(list, tools, error); }));
                }
                catch
                {
                    System.Threading.Interlocked.Exchange(ref layersScanBusy, 0);
                }
            });
        }

        // 后台扫描正在读兼容层目录时，等它把文件句柄放开（最多 timeoutMs），避免更新前的目录改名探测被误判成“目录被占用”。
        private void WaitForLayersScanIdle(int timeoutMs)
        {
            int waited = 0;
            while (System.Threading.Interlocked.CompareExchange(ref layersScanBusy, 0, 0) != 0 && waited < timeoutMs)
            {
                System.Threading.Thread.Sleep(50);
                waited += 50;
            }
        }

        private void FinishLayersScan(List<Dictionary<string, object>> list, List<Dictionary<string, object>> tools, string error)
        {
            string toast = layersPendingToast;
            layersPendingToast = "";
            bool checkReport = layersCheckReport;
            layersCheckReport = false;
            try
            {
                if (error.Length > 0)
                {
                    Boot.Trace("send layers fail " + error);
                }
                else if (list != null && tools != null && webReady)
                {
                    Dictionary<string, object> msg = new Dictionary<string, object>();
                    msg["cmd"] = "layers";
                    msg["list"] = list;
                    msg["tools"] = tools;
                    web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
                    if (!string.IsNullOrEmpty(toast)) Toast(toast + " · 工具 " + tools.Count + " 个");
                    int updates = 0;
                    string updateNames = "";
                    string signature = "";
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (Convert.ToBoolean(list[i]["updateAvailable"]))
                        {
                            updates++;
                            if (updateNames.Length > 0) updateNames += "、";
                            updateNames += Convert.ToString(list[i]["family"]) + " " + Convert.ToString(list[i]["latestVersion"]);
                            signature += Convert.ToString(list[i]["familyKey"]) + "=" + Convert.ToString(list[i]["latestVersion"]) + ";";
                        }
                    }
                    if (checkReport)
                    {
                        if (updates > 0)
                        {
                            lastUpdateSignature = signature;
                            Toast("仓库里有 " + updates + " 个新版：" + updateNames + "，请自行替换版本目录后重扫。");
                        }
                        else
                        {
                            lastUpdateSignature = "";
                            Toast("已是最新：仓库里没有比已装版本更高的包。");
                        }
                    }
                    else
                    {
                        if (updates > 0 && signature != lastUpdateSignature)
                        {
                            lastUpdateSignature = signature;
                            Toast("仓库里有 " + updates + " 个新版：" + updateNames + "，请自行替换版本目录。");
                        }
                        if (updates == 0) lastUpdateSignature = "";
                    }
                    Boot.Trace("layers " + list.Count);
                }
            }
            catch (Exception ex)
            {
                Boot.Trace("send layers fail " + ex);
            }
            if (System.Threading.Interlocked.Exchange(ref layersScanAgain, 0) != 0) StartLayersScan();
        }

        private void Toast(string text)
        {            try
            {
                if (!webReady) return;
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["cmd"] = "toast";
                msg["text"] = text;
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
            }
            catch { }
        }

        private string ReadLastUsed()
        {
            if (string.IsNullOrEmpty(victoryRoot)) return "";
            try
            {
                string p = Path.Combine(victoryRoot, "last-used.txt");
                if (!File.Exists(p)) return "";
                return File.ReadAllText(p).Trim();
            }
            catch { return ""; }
        }

        private void WriteLastUsed(string name)
        {
            if (string.IsNullOrEmpty(victoryRoot) || string.IsNullOrEmpty(name)) return;
            try
            {
                File.WriteAllText(Path.Combine(victoryRoot, "last-used.txt"), name, new UTF8Encoding(false));
                Boot.Trace("last used " + name);
            }
            catch (Exception ex) { Boot.Trace("write last used fail " + ex.Message); }
        }

        private static void SuppressDuplicateUpdates(List<Dictionary<string, object>> list)
        {
            Dictionary<string, Dictionary<string, object>> best = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < list.Count; i++)
            {
                Dictionary<string, object> layer = list[i];
                string key = Convert.ToString(layer["familyKey"]);
                if (string.IsNullOrEmpty(key)) continue;
                if (!best.ContainsKey(key))
                {
                    best[key] = layer;
                    continue;
                }
                Dictionary<string, object> old = best[key];
                string nv = Convert.ToString(layer["exactVersion"]);
                if (nv.Length == 0) nv = Convert.ToString(layer["version"]);
                string ov = Convert.ToString(old["exactVersion"]);
                if (ov.Length == 0) ov = Convert.ToString(old["version"]);
                int cmp = CompareVersions(nv, ov);
                bool newerLastUsed = Convert.ToBoolean(layer["lastUsed"]) && !Convert.ToBoolean(old["lastUsed"]);
                if (cmp > 0 || (cmp == 0 && newerLastUsed)) best[key] = layer;
            }

            // 列表全部保留；同一更新线里只有最高版本那一套参与更新判断，
            // 旧版和重复构建仍然显示，但不再显示“有新版”，也不计入更新数量。
            for (int i = 0; i < list.Count; i++)
            {
                Dictionary<string, object> layer = list[i];
                string key = Convert.ToString(layer["familyKey"]);
                if (string.IsNullOrEmpty(key) || !best.ContainsKey(key)) continue;
                if (object.ReferenceEquals(layer, best[key])) continue;
                layer["updateAvailable"] = false;
                layer["latestVersion"] = layer["version"];
                layer["latestPackage"] = "";
                layer["updateNote"] = "";
            }
        }

        private List<Dictionary<string, object>> ScanLayers()
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            if (!Directory.Exists(victoryRoot)) return list;

            string[] dirs = Directory.GetDirectories(victoryRoot);
            string lastUsed = ReadLastUsed();
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i];
                string name = Path.GetFileName(dir);
                if (string.Equals(name, "工具", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(name, "备份", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    // 每个层只扫一遍通用信息，直接交给 BuildLayer 复用，不再在里面重扫第二次。
                    LayerScanInfo layerScan = ScanLayerGeneric(dir);
                    if (layerScan == null) continue;

                    Dictionary<string, object> layer = BuildLayer(dir, name, layerScan);
                    if (layer != null)
                    {
                        layer["lastUsed"] = string.Equals(name, lastUsed, StringComparison.OrdinalIgnoreCase);
                        list.Add(layer);
                    }
                }
                catch (Exception ex)
                {
                    Boot.Trace("scan layer fail " + name + ": " + ex.Message);
                }
            }

            // 根目录里直接放一个 exe，也当成单文件启动项显示；它不需要有子目录。
            string[] rootFiles = Directory.GetFiles(victoryRoot);
            for (int i = 0; i < rootFiles.Length; i++)
            {
                string file = rootFiles[i];
                if (!IsStandaloneExeFile(file)) continue;
                Dictionary<string, object> layer = BuildFileLayer(file);
                if (layer != null)
                {
                    string name = Path.GetFileName(file);
                    layer["lastUsed"] = string.Equals(name, lastUsed, StringComparison.OrdinalIgnoreCase);
                    list.Add(layer);
                }
            }

            // 同一更新线只让版本最高的一套参与更新判断；旧同线构建仍然显示，文件不删。
            SuppressDuplicateUpdates(list);
            list.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
            {
                int oa = GroupOrder(LayerGroup(a));
                int ob = GroupOrder(LayerGroup(b));
                if (oa != ob) return oa.CompareTo(ob);
                int sa = SublineOrder(a);
                int sb = SublineOrder(b);
                if (sa != sb) return sa.CompareTo(sb);
                // 没进固定字母组的零散项目排在最后，再按项目名 A-Z / 中文拼音排。
                if (oa == 110)
                {
                    int n = LayerNameComparer.Compare(LayerSortName(a), LayerSortName(b));
                    if (n != 0) return n;
                }
                int c = string.Compare(Convert.ToString(b["version"]), Convert.ToString(a["version"]),
                    StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return string.Compare(Convert.ToString(a["folder"]), Convert.ToString(b["folder"]),
                    StringComparison.OrdinalIgnoreCase);
            });

            return list;
        }

        private string LayerRootName()
        {
            try
            {
                string root = (victoryRoot ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string name = Path.GetFileName(root);
                return string.IsNullOrEmpty(name) ? "所选" : name;
            }
            catch { return "所选"; }
        }

        private Dictionary<string, object> BuildLayer(string dir, string name, LayerScanInfo scan = null)
        {
            if (scan == null) scan = ScanLayerGeneric(dir);
            if (scan == null) return null;
            dir = scan.Root;
            string family = FamilyFromForLayer(dir, name);
            string folderVersion = VersionFrom(name);
            // 显示和更新比较都以包内版本文件为准；目录名只在包内没有版本时兜底。
            // 这样目录还叫旧名、内容已经换版时，不会显示旧版本，也不会拿旧版本去比更新。
            string version = InstalledVersionFrom(dir, folderVersion);

            string key = KeyFor(family, name);
            if (!IsKnownFamilyKey(key))
            {
                string project = ProjectNameFrom(dir, family);
                if (project.Length > 0)
                {
                    family = project;
                    key = KeyFor(family, name);
                }
            }
            if (string.Equals(family, "LarpCity", StringComparison.OrdinalIgnoreCase))
                key = LarpCityVariantKey(dir, name, key);
            bool folderAmd = key.EndsWith("-amd", StringComparison.OrdinalIgnoreCase);
            bool docsAmd = DocsLookAmd(dir, scan.Root);

            List<Dictionary<string, object>> allEntries = scan.Entries;
            List<Dictionary<string, object>> entries = new List<Dictionary<string, object>>();
            bool hasConfigure = false;
            string setupEntry = "";
            for (int i = 0; i < allEntries.Count; i++)
            {
                string entryFile = Convert.ToString(allEntries[i]["file"]);
                string entryName = Path.GetFileName(entryFile);
                if (string.Equals(entryName, "configure.cmd", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(entryName, "configure.bat", StringComparison.OrdinalIgnoreCase))
                {
                    hasConfigure = true;
                    setupEntry = Convert.ToString(allEntries[i]["id"]);
                    continue;
                }
                entries.Add(allEntries[i]);
            }

            bool allEntryAmd = true;
            for (int i = 0; i < entries.Count; i++)
            {
                if (!Convert.ToBoolean(entries[i]["amd"])) { allEntryAmd = false; break; }
            }
            bool versionAmd = IsAmd(version) || Regex.IsMatch(version ?? "", @"^\s*AMD\b", RegexOptions.IgnoreCase);
            bool neutralGpu = IsNeutralGpuKey(key);
            bool isAmd = !neutralGpu && (folderAmd || docsAmd || versionAmd || (entries.Count > 0 && allEntryAmd));
            bool isArc = string.Equals(key, "larpcity-arc", StringComparison.OrdinalIgnoreCase);
            if (neutralGpu)
            {
                // VODKA 是 NVIDIA/AMD 双支持，不是 AMD 专用。
                // README 里的 “LarpCity's AMD build” 只是给 AMD 用户的替代建议，不能把整层标成 AMD。
                for (int i = 0; i < entries.Count; i++) entries[i]["amd"] = false;
            }
            else if (folderAmd || docsAmd || versionAmd)
            {
                for (int i = 0; i < entries.Count; i++) entries[i]["amd"] = true;
            }
            // 内置表作为底稿，层目录里的 README、版本说明、配置和启动脚本里
            // 找到的热键再合并进来；包内说明更新后能直接补上新键。
            List<Dictionary<string, object>> knownHotkeys = Hotkeys(key);
            // VODKA 的 README 把 F5/F6/F7/F8/F9/F10 写在同一行，通用扫描器会把 F6 也标成
            // “第一人称”，还会漏掉 F5/F8。这里用内置表作为唯一来源，避免显示错位。
            List<Dictionary<string, object>> hotkeys = string.Equals(key, "vodka", StringComparison.OrdinalIgnoreCase)
                ? knownHotkeys
                : MergeHotkeys(knownHotkeys, scan.Hotkeys);
            bool configured = IsLayerConfigured(dir);
            bool hasDlss = HasLayerLibrary(dir, "dlss", "nvngx_dlss.dll");
            bool hasStreamline = HasLayerLibrary(dir, "streamline", "sl.dlss_g.dll");
            bool hasFsr = HasLayerLibrary(dir, "fsr", "amd_fidelityfx_framegeneration_dx12.dll");
            bool componentsMissing = !hasDlss && !hasStreamline && !hasFsr;

            string projectFallback = CleanProjectName(name);
            if (projectFallback.Length == 0) projectFallback = family;
            string projectName = ProjectNameFrom(dir, projectFallback);
            if (projectName.Length == 0) projectName = projectFallback;
            string keys = HotkeyKeys(hotkeys);
            bool launchXs = HasSeriesXs(entries);
            string launchText = launchXs ? "seriaes X / seriaes S" : "直接启动";
            string desc = projectName + (keys.Length > 0 ? " · " + keys : "") + " · " + launchText;

            bool known = IsKnownFamilyKey(key);
            string tag = Tag(key);
            if (tag == "兼容层") tag = family;
            string accent = Accent(key);
            if (accent == "#9a9aab" || string.IsNullOrEmpty(accent)) accent = ProjectAccent(family);
            string shownVersion = CleanDisplayVersion(version);

            Dictionary<string, object> layer = new Dictionary<string, object>();
            layer["id"] = name;
            layer["folder"] = name;
            layer["title"] = FolderLabelFor(name, version);
            layer["displayName"] = known ? name : family;
            layer["family"] = family;
            layer["familyKey"] = key;
            layer["badge"] = Badge(family, key, known ? name : family);
            layer["smallBadge"] = family.StartsWith("CNF") || family == "DelusionFix";
            layer["version"] = DisplayVersionLabel(version, isAmd, isArc);
            layer["exactVersion"] = BuildExact(dir, shownVersion);
            layer["desc"] = desc;
            layer["projectName"] = projectName;
            layer["hotkeysText"] = keys;
            layer["launchXs"] = launchXs;
            layer["tag"] = tag;
            layer["status"] = "就绪";
            layer["statusKey"] = "ready";
            layer["accent"] = accent;
            layer["build"] = BuildExact(dir, shownVersion);
            layer["buildDetail"] = BuildText(dir, name);
            layer["size"] = "—";
            layer["hotkeys"] = hotkeys;
            layer["tools"] = Tools(key);
            layer["note"] = "扫描自 " + LayerRootName() + "\\" + name + "；启动器只负责启动和记录日志。";
            layer["entry"] = entries.Count > 0 ? Convert.ToString(entries[0]["id"]) : "";
            layer["entries"] = entries;
            layer["hasConfigure"] = hasConfigure;
            layer["configured"] = configured;
            layer["needsSetup"] = hasConfigure && !configured;
            layer["needsComponents"] = hasConfigure && configured && componentsMissing;
            layer["setupEntry"] = setupEntry;
            layer["libraryStatus"] = new Dictionary<string, object>
            {
                { "dlss", hasDlss },
                { "streamline", hasStreamline },
                { "fsr", hasFsr }
            };
            layer["lastUsed"] = false;

            UpdateInfo update = FindUpdate(family, key, version, name);
            layer["updateAvailable"] = update != null;
            layer["latestVersion"] = update != null
                ? DisplayUpdateLabel(update, isAmd)
                : DisplayVersionLabel(version, isAmd, isArc);
            layer["latestPackage"] = update != null ? update.PackagePath : "";
            layer["updateNote"] = update != null ? "本地源码仓库已有 " + DisplayUpdateLabel(update, isAmd) : "";
            return layer;
        }

        private static bool IsLayerConfigured(string dir)
        {
            try
            {
                string gameDirFile = Path.Combine(dir, "game-dir.txt");
                if (File.Exists(gameDirFile))
                {
                    string value = File.ReadAllText(gameDirFile).Trim().Trim('"');
                    if (value.Length > 0 && File.Exists(Path.Combine(value, "game_scarlett_master.exe")))
                        return true;
                }

                string[] iniFiles = new string[]
                {
                    Path.Combine(dir, "options.ini"),
                    Path.Combine(dir, "bin", "options.ini")
                };
                for (int i = 0; i < iniFiles.Length; i++)
                {
                    if (!File.Exists(iniFiles[i])) continue;
                    foreach (string line in File.ReadAllLines(iniFiles[i]))
                    {
                        Match m = Regex.Match(line, @"^\s*game_dir\s*=\s*(.*)$", RegexOptions.IgnoreCase);
                        if (!m.Success) continue;
                        string value = m.Groups[1].Value.Trim().Trim('"');
                        if (value.Length > 0 && File.Exists(Path.Combine(value, "game_scarlett_master.exe")))
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool HasLayerLibrary(string dir, string folder, string file)
        {
            try
            {
                return File.Exists(Path.Combine(dir, "bin", folder, file));
            }
            catch { return false; }
        }

        private static bool IsStandaloneExeFile(string file)
        {
            if (!File.Exists(file)) return false;
            if (!string.Equals(Path.GetExtension(file), ".exe", StringComparison.OrdinalIgnoreCase)) return false;
            string name = Path.GetFileName(file).ToLowerInvariant();
            if (name.StartsWith(".")) return false;
            if (name == "gta6.exe") return false;
            if (name.Contains("unins") || name.Contains("uninstall")) return false;
            return true;
        }

        private Dictionary<string, object> BuildFileLayer(string file)
        {
            string name = Path.GetFileName(file);
            string family = FamilyFrom(name);
            string version = "";
            string key = KeyFor(family, name);
            bool installer = name.IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("installer", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("install", StringComparison.OrdinalIgnoreCase) >= 0;

            string product = "";
            FileVersionInfo vi = null;
            try
            {
                vi = FileVersionInfo.GetVersionInfo(file);
                product = CleanProjectName(vi.ProductName);
                if (product.Length == 0) product = CleanProjectName(vi.FileDescription);

                // 单文件启动器先读 exe 自己的版本资源；文件名可能写错，不能压过文件内容。
                version = VersionFromText(vi.ProductVersion, true);
                if (version.Length == 0) version = VersionFromText(vi.FileVersion, true);
            }
            catch { }
            if (version.Length == 0)
            {
                version = VersionFrom(name);
                if (version == "—" || IsZeroVersion(version)) version = "";
            }
            bool neutralGpu = IsNeutralGpuKey(key);
            bool isAmd = !neutralGpu && (key.EndsWith("-amd", StringComparison.OrdinalIgnoreCase)
                || IsAmd(version)
                || Regex.IsMatch(version ?? "", @"^\s*AMD\b", RegexOptions.IgnoreCase)
                || IsAmdEntryFile(file));
            if (product.Length > 0) family = product;
            if (family.Length == 0) family = Path.GetFileNameWithoutExtension(name);

            bool known = IsKnownFamilyKey(key);
            string shownVersion = CleanDisplayVersion(version);
            string tag = Tag(key);
            if (tag == "兼容层") tag = family;
            string accent = Accent(key);
            if (accent == "#9a9aab" || string.IsNullOrEmpty(accent)) accent = ProjectAccent(family);

            Dictionary<string, object> entry = new Dictionary<string, object>();
            entry["id"] = name;
            entry["label"] = name;
            entry["file"] = name;
            entry["amd"] = isAmd;

            Dictionary<string, object> layer = new Dictionary<string, object>();
            layer["id"] = name;
            layer["folder"] = name;
            layer["displayName"] = known ? name : family;
            layer["family"] = family;
            layer["familyKey"] = key;
            layer["badge"] = Badge(family, key, known ? name : family);
            layer["smallBadge"] = family.StartsWith("CNF") || family == "DelusionFix";
            layer["version"] = DisplayVersionLabel(version, isAmd);
            layer["exactVersion"] = shownVersion;
            string projectName = CleanProjectName(family);
            if (projectName.Length == 0) projectName = CleanProjectName(Path.GetFileNameWithoutExtension(name));
            string projectLabel = projectName.Length > 0 ? projectName : name;
            layer["desc"] = projectLabel + " · 直接启动";
            layer["projectName"] = projectLabel;
            layer["hotkeysText"] = "";
            layer["launchXs"] = false;
            layer["tag"] = installer ? "安装器" : tag;
            layer["status"] = "就绪";
            layer["statusKey"] = "ready";
            layer["accent"] = accent;
            layer["build"] = shownVersion;
            layer["buildDetail"] = name;
            layer["size"] = FileSizeText(file);
            layer["hotkeys"] = new List<Dictionary<string, object>>();
            layer["tools"] = new List<Dictionary<string, object>>();
            layer["note"] = "扫描自 " + LayerRootName() + "\\" + name + (installer ? "；单文件安装器，直接运行这个 exe。" : "；单文件启动器，直接运行这个 exe。");
            layer["entry"] = name;
            layer["entries"] = new List<Dictionary<string, object>> { entry };
            layer["lastUsed"] = false;
            layer["isFile"] = true;
            UpdateInfo update = installer ? null : FindUpdate(family, key, version, name, true);
            layer["updateAvailable"] = update != null;
            layer["latestVersion"] = update != null
                ? DisplayUpdateLabel(update, isAmd)
                : layer["version"];
            layer["latestPackage"] = update != null ? update.PackagePath : "";
            layer["updateNote"] = update != null ? "本地源码仓库已有 " + DisplayUpdateLabel(update, isAmd) : "";
            return layer;
        }

        private static string FileSizeText(string file)
        {
            try
            {
                long size = new FileInfo(file).Length;
                if (size >= 1024L * 1024 * 1024) return (size / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB";
                if (size >= 1024L * 1024) return (size / (1024.0 * 1024)).ToString("0.0") + " MB";
                if (size >= 1024L) return (size / 1024.0).ToString("0.0") + " KB";
                return size + " B";
            }
            catch { return "—"; }
        }

        private static string HotkeyKeys(List<Dictionary<string, object>> hotkeys)
        {
            List<string> keys = new List<string>();
            for (int i = 0; i < hotkeys.Count; i++)
            {
                string k = Convert.ToString(hotkeys[i]["key"]).Trim();
                if (!Regex.IsMatch(k, @"^F\d+$", RegexOptions.IgnoreCase)) continue;
                bool found = false;
                for (int j = 0; j < keys.Count; j++)
                {
                    if (string.Equals(keys[j], k, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                }
                if (!found) keys.Add(k.ToUpperInvariant());
            }
            return string.Join("/", keys.ToArray());
        }

        private static bool HasSeriesXs(List<Dictionary<string, object>> entries)
        {
            bool hasX = false;
            bool hasS = false;
            for (int i = 0; i < entries.Count; i++)
            {
                string file = Convert.ToString(entries[i]["file"]);
                string name = Path.GetFileName(file).ToLowerInvariant();
                if (Regex.IsMatch(name, @"series[-_ ]?x")) hasX = true;
                if (Regex.IsMatch(name, @"series[-_ ]?s")) hasS = true;
            }
            return hasX && hasS;
        }

        private static List<Dictionary<string, object>> MergeHotkeys(
            List<Dictionary<string, object>> known,
            List<Dictionary<string, object>> scanned)
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            for (int i = 0; i < known.Count; i++)
            {
                Dictionary<string, object> item = new Dictionary<string, object>();
                item["key"] = Convert.ToString(known[i]["key"]);
                item["label"] = Convert.ToString(known[i]["label"]);
                list.Add(item);
            }
            for (int i = 0; i < scanned.Count; i++)
            {
                string key = Convert.ToString(scanned[i]["key"]);
                string label = Convert.ToString(scanned[i]["label"]);
                bool found = false;
                for (int j = 0; j < list.Count; j++)
                {
                    if (!string.Equals(Convert.ToString(list[j]["key"]), key, StringComparison.OrdinalIgnoreCase)) continue;
                    if (HotkeyRank(label) > HotkeyRank(Convert.ToString(list[j]["label"])))
                        list[j]["label"] = label;
                    found = true;
                    break;
                }
                if (!found)
                {
                    Dictionary<string, object> item = new Dictionary<string, object>();
                    item["key"] = key;
                    item["label"] = label;
                    list.Add(item);
                }
            }
            list.Sort((a, b) =>
            {
                int oa = HotkeyOrder(Convert.ToString(a["key"]));
                int ob = HotkeyOrder(Convert.ToString(b["key"]));
                if (oa != ob) return oa.CompareTo(ob);
                return string.Compare(Convert.ToString(a["key"]), Convert.ToString(b["key"]), StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static int HotkeyOrder(string key)
        {
            Match m = Regex.Match((key ?? "").Trim(), @"^F(\d+)$", RegexOptions.IgnoreCase);
            if (m.Success) return int.Parse(m.Groups[1].Value);
            if ((key ?? "").IndexOf("Ctrl", StringComparison.OrdinalIgnoreCase) >= 0) return 1000;
            return 500;
        }

        private sealed class UpdateInfo
        {
            public string Version;
            public string PackagePath;
            public string FamilyKey;
            public bool Amd;
            public bool Test;
            public int Rank;
        }

        private sealed class PackageMeta
        {
            public string Project;
            public string Version;
            public string Kind;
        }

        private UpdateInfo FindUpdate(string family, string key, string installedVersion, string installedName, bool preferExe = false)
        {
            if (string.IsNullOrEmpty(installedVersion) || installedVersion == "—") return null;
            List<string> dirs = RepoDirs(key, family, installedName);
            if (dirs.Count == 0) return null;

            string compareInstalled = BaseVersion(installedVersion);
            // CNF-Larp 的目录名 v2.0 是整合包编号，实际 build 是 2026.12.05.11.18。
            if (key == "cnf" && string.Equals(installedVersion, "v2.0", StringComparison.OrdinalIgnoreCase))
                compareInstalled = "v2026.12.05.11.18";

            bool knownKey = IsKnownPackageKey(key);
            bool isDarner = key == "darner";
            UpdateInfo best = null;
            UpdateInfo bestTest = null;
            for (int d = 0; d < dirs.Count; d++)
            {
                string dir = dirs[d];
                if (!Directory.Exists(dir)) continue;
                string[] files;
                try { files = Directory.GetFiles(dir); }
                catch { continue; }
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    string ext = Path.GetExtension(name).ToLowerInvariant();
                    PackageMeta meta = null;
                    bool matches = IsPackageFor(key, name);
                    if (!matches)
                    {
                        // 已知项目也允许走“项目名 + 变体”的通用匹配。
                        // 发布方改名、换包名格式时，只要项目标识还在，就不该漏掉新版。
                        meta = ReadPackageMeta(files[i]);
                        matches = IsPackageForProject(family, installedName, files[i], name, meta);
                        if (matches && knownKey && !PackageVariantMatchesKey(key, name)) matches = false;
                    }
                    if (!matches) continue;

                    if (knownKey)
                    {
                        // 已知项目的包名已经足够判断版本；不要再打开上百 MB 的 zip
                        // 扫全部条目，否则启动扫描会被 OceanDrive 这类大包拖到好几秒。
                        string lowerName = name.ToLowerInvariant();
                        if (lowerName.Contains("setup") || lowerName.Contains("installer") || lowerName.Contains("install")) continue;
                        if (isDarner ? ext != ".exe" : (ext != ".zip" && ext != ".exe")) continue;
                    }
                    else if (!IsUsablePackage(files[i], isDarner)) continue;
                    string v = BaseVersion(FileVersion(name));
                    string testBuild = TestBuildLabel(name);
                    if (v.Length > 0 && testBuild.Length > 0) v += "-" + testBuild;
                    if (!knownKey)
                    {
                        if (meta == null) meta = ReadPackageMeta(files[i]);
                        // 包名里没有版本号时，用包内 BUILD/README 开头的版本。
                        if (v.Length == 0) v = meta.Version;
                    }
                    if (v.Length == 0) continue;
                    int cmp = CompareVersions(v, compareInstalled);
                    if (cmp <= 0) continue;
                    int rank = PackageRank(files[i], meta == null ? "" : meta.Kind, preferExe);
                    bool testOnly = IsPreReleasePackage(name)
                        && installedVersion.IndexOf("-rc", StringComparison.OrdinalIgnoreCase) < 0;
                    UpdateInfo target = testOnly ? bestTest : best;
                    if (target == null
                        || CompareVersions(v, target.Version) > 0
                        || (CompareVersions(v, target.Version) == 0 && rank < target.Rank))
                    {
                        UpdateInfo candidate = new UpdateInfo();
                        candidate.Version = v;
                        candidate.PackagePath = files[i];
                        candidate.FamilyKey = key;
                        candidate.Amd = !IsNeutralGpuKey(key) && (knownKey ? IsAmd(name) : PackageLooksAmd(files[i]));
                        candidate.Test = testBuild.Length > 0;
                        candidate.Rank = rank;
                        if (testOnly) bestTest = candidate;
                        else best = candidate;
                    }
                }
            }
            // 有正式版就只提示正式版；没有正式版才把测试包作为可选项提示。
            return best != null ? best : bestTest;
        }

        private List<string> RepoDirs(string key, string family, string installedName)
        {
            List<string> list = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string root = (repoRoot ?? "").Trim();
            if (root.Length == 0 || !Directory.Exists(root)) return list;

            string mapped = MappedRepoDir(key, root);
            if (mapped.Length > 0 && Directory.Exists(mapped) && seen.Add(Path.GetFullPath(mapped)))
                list.Add(mapped);

            // dilih 是独立支线，只认自己的仓库；没有自己的仓库时不能回落到 LarpCity 主线。
            if (key == "dilih") return list;

            string[] tokens = ProjectTokens(family, installedName);
            if (tokens.Length == 0) return list;

            // 仓库可能把项目放在根目录，也可能像“其他项目”这样只多一层。
            // 同名的项目目录可能不止一个，全部收进来，后面的版本比较会选最高的包。
            List<string> candidates = RepoCandidateDirs(root);
            for (int i = 0; i < candidates.Count; i++)
            {
                if (ProjectDirScore(Path.GetFileName(candidates[i]), tokens) <= 0) continue;
                if (seen.Add(Path.GetFullPath(candidates[i]))) list.Add(candidates[i]);
            }
            if (list.Count > 0) return list;

            // 目录名和项目名对不上时，直接扫目录里的包名。
            for (int i = 0; i < candidates.Count; i++)
            {
                string[] files;
                try { files = Directory.GetFiles(candidates[i]); }
                catch { continue; }
                for (int j = 0; j < files.Length; j++)
                {
                    if (IsPackageForProject(family, installedName, files[j], Path.GetFileName(files[j]))
                        && IsUsablePackage(files[j], false))
                    {
                        if (seen.Add(Path.GetFullPath(candidates[i]))) list.Add(candidates[i]);
                        break;
                    }
                }
            }
            return list;
        }

        private static string MappedRepoDir(string key, string root)
        {
            string mapped = "";
            if (key == "larp") mapped = Path.Combine(root, "LARP");
            else if (key == "larp-amd") mapped = Path.Combine(root, "LARP");
            else if (key == "larp-linux") mapped = Path.Combine(root, "LARP");
            else if (key == "larpcity" || key == "larpcity-amd" || key == "larpcity-arc") mapped = Path.Combine(root, "LarpCity");
            else if (key == "dilih")
            {
                string[] candidates = new string[]
                {
                    Path.Combine(root, "dilih-stable"),
                    Path.Combine(root, "Dilih-Stable"),
                    Path.Combine(root, "LarpCity-dilih"),
                    Path.Combine(root, "DropItLikeItsHot")
                };
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (Directory.Exists(candidates[i])) { mapped = candidates[i]; break; }
                }
            }
            else if (key == "cnf") mapped = Path.Combine(root, "CNF-Larp");
            else if (key == "nerr") mapped = Path.Combine(root, "CNF-Larp-Nerr");
            else if (key == "darner") mapped = Path.Combine(root, "Darner");
            else if (key == "delusion") mapped = Path.Combine(root, "DelusionFix");
            else if (key == "gimzzy") mapped = Path.Combine(root, "Gimzzy");
            else if (key == "oceandrive") mapped = Path.Combine(root, "OceanDrive");
            else if (key == "vertex") mapped = Path.Combine(root, "Vertex");
            return mapped;
        }

        private static int ProjectDirScore(string dirName, string[] tokens)
        {
            string n = NormalizeName(dirName);
            if (n.Length == 0) return 0;
            int score = 0;
            for (int j = 0; j < tokens.Length; j++)
            {
                string token = tokens[j];
                int s = 0;
                if (n == token) s = 2000 + token.Length;
                else if (NameStartsWith(n, token)) s = 1100 + token.Length;
                else if (NameStartsWith(token, n)) s = 900 + n.Length;
                if (s > score) score = s;
            }
            return score;
        }

        private static List<string> RepoCandidateDirs(string root)
        {
            List<string> list = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] direct;
            try { direct = Directory.GetDirectories(root); }
            catch { return list; }
            for (int i = 0; i < direct.Length; i++)
            {
                if (seen.Add(Path.GetFullPath(direct[i]))) list.Add(direct[i]);
                // 只展开一层，覆盖“其他项目/项目名”这种仓库布局。
                string[] nested;
                try { nested = Directory.GetDirectories(direct[i]); }
                catch { continue; }
                for (int j = 0; j < nested.Length; j++)
                {
                    if (seen.Add(Path.GetFullPath(nested[j]))) list.Add(nested[j]);
                }
            }
            return list;
        }

        private static string[] ProjectTokens(string family, string installedName)
        {
            List<string> tokens = new List<string>();
            AddProjectToken(tokens, family);
            AddProjectToken(tokens, ProjectStem(installedName));

            // 项目显示名和仓库目录名不一致时，额外加可读别名。
            string f = NormalizeName(family);
            if (f == "by-bogdy-6")
            {
                AddProjectToken(tokens, "victory-bogdy");
                AddProjectToken(tokens, "bogdy");
            }
            return tokens.ToArray();
        }

        private static void AddProjectToken(List<string> tokens, string value)
        {
            string token = NormalizeName(value);
            if (token.Length < 3) return;
            for (int i = 0; i < tokens.Count; i++)
                if (string.Equals(tokens[i], token, StringComparison.OrdinalIgnoreCase)) return;
            tokens.Add(token);
        }

        private static string ProjectStem(string name)
        {
            string s = Path.GetFileNameWithoutExtension(name ?? "");
            Match m = VersionRx.Match(s);
            if (m.Success) s = s.Substring(0, m.Index);
            return s.Trim('-', '_', ' ');
        }

        private static bool IsPackageForProject(string family, string installedName, string path, string packageName)
        {
            return IsPackageForProject(family, installedName, path, packageName, ReadPackageMeta(path));
        }

        private static bool IsPackageForProject(string family, string installedName, string path, string packageName, PackageMeta meta)
        {
            string n = NormalizeName(Path.GetFileNameWithoutExtension(packageName ?? ""));
            if (n.Length == 0) return false;
            if (n.Contains("-src") || n.Contains("-source")) return false;
            string[] tokens = ProjectTokens(family, installedName);
            for (int i = 0; i < tokens.Length; i++)
            {
                if (NameStartsWith(n, tokens[i])) return true;
            }

            // 包名不含项目名时，再看 zip 内最外层目录名；单层包常见。
            if (string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                string[] roots = ZipRootNames(path);
                for (int i = 0; i < roots.Length; i++)
                {
                    string rn = NormalizeName(roots[i]);
                    for (int j = 0; j < tokens.Length; j++)
                    {
                        if (NameStartsWith(rn, tokens[j]) || NameStartsWith(tokens[j], rn)) return true;
                    }
                }
            }

            // 包内的 BUILD/README 开头写了项目名，用它做最后一项项目匹配。
            if (meta != null && meta.Project.Length > 0)
            {
                string mp = NormalizeName(meta.Project);
                for (int i = 0; i < tokens.Length; i++)
                {
                    if (NameStartsWith(mp, tokens[i]) || NameStartsWith(tokens[i], mp)) return true;
                }
            }
            return false;
        }

        private static PackageMeta ReadPackageMeta(string path)
        {
            PackageMeta meta = new PackageMeta();
            meta.Project = "";
            meta.Version = "";
            meta.Kind = "";
            if (!string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase)) return meta;

            string[] names = new string[]
            {
                "BUILD.txt", "README.md", "README.txt", "README-INSTALL.txt",
                "readme.md", "readme.txt", "recomplauncher.json", "版本.txt"
            };
            try
            {
                using (ZipArchive archive = ZipFile.OpenRead(path))
                {
                    for (int i = 0; i < names.Length; i++)
                    {
                        ZipArchiveEntry entry = FindZipEntry(archive, names[i]);
                        if (entry == null) continue;
                        string text = ReadZipEntryLimited(entry, 4096);
                        ParsePackageText(text, meta);
                        if (meta.Project.Length > 0 && meta.Version.Length > 0) break;
                    }
                }
            }
            catch { }
            return meta;
        }

        private static ZipArchiveEntry FindZipEntry(ZipArchive archive, string fileName)
        {
            ZipArchiveEntry best = null;
            int bestDepth = int.MaxValue;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string p = entry.FullName.Replace('\\', '/');
                string n = Path.GetFileName(p);
                if (!string.Equals(n, fileName, StringComparison.OrdinalIgnoreCase)) continue;
                int depth = p.Split('/').Length;
                if (depth < bestDepth) { best = entry; bestDepth = depth; }
            }
            return best;
        }

        private static string ReadZipEntryLimited(ZipArchiveEntry entry, int limit)
        {
            try
            {
                using (Stream stream = entry.Open())
                using (StreamReader sr = new StreamReader(stream, Encoding.UTF8, true))
                {
                    char[] buffer = new char[Math.Max(1, limit)];
                    int n = sr.Read(buffer, 0, buffer.Length);
                    return new string(buffer, 0, n);
                }
            }
            catch { return ""; }
        }

        private static void ParsePackageText(string text, PackageMeta meta)
        {
            if (text == null || text.Length == 0) return;
            string[] lines = text.Replace("\r", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) && line.Trim('#', ' ').Length == 0) continue;
                line = line.TrimStart('#', ' ').Trim();
                if (line.Length == 0) continue;
                if (meta.Project.Length == 0)
                {
                    string project = CleanProjectName(line);
                    if (project.Length > 0) meta.Project = project;
                }
                if (meta.Version.Length == 0)
                {
                    string version = FileVersion(line);
                    if (version.Length > 0) meta.Version = version;
                }
                string lower = line.ToLowerInvariant();
                if (meta.Kind.Length == 0 && (lower.Contains("(update") || lower.Contains(" update -") || lower.Contains("update package")))
                    meta.Kind = "UPDATE";
                else if (meta.Kind.Length == 0 && (lower.Contains("(full") || lower.Contains(" full -")))
                    meta.Kind = "FULL";
                if (meta.Project.Length > 0 && meta.Version.Length > 0 && meta.Kind.Length > 0) break;
                // 只读开头几行，避免把整个 README 都解析进去。
                if (i >= 8) break;
            }
        }

        private static int PackageRank(string path, string kind, bool preferExe = false)
        {
            string n = Path.GetFileName(path).ToLowerInvariant();
            if (n.Contains("setup") || n.Contains("installer") || n.Contains("install")) return 9;
            bool update = n.Contains("-update") || n.Contains(" update") || string.Equals(kind, "UPDATE", StringComparison.OrdinalIgnoreCase);
            bool full = n.Contains("-full") || n.Contains(" full") || string.Equals(kind, "FULL", StringComparison.OrdinalIgnoreCase);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (preferExe)
            {
                // 单文件启动器优先拿单独的可执行文件；zip 只作为没有 exe 包时的后备。
                if (ext == ".exe") return 0;
                if (ext == ".zip")
                {
                    if (update) return 1;
                    if (full) return 2;
                    return 3;
                }
                return 5;
            }
            if (string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase))
            {
                if (update) return 0;
                if (full) return 2;
                return 1;
            }
            if (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase)) return 3;
            return 5;
        }

        private static string[] ZipRootNames(string path)
        {
            List<string> names = new List<string>();
            try
            {
                using (ZipArchive archive = ZipFile.OpenRead(path))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string p = entry.FullName.Replace('\\', '/');
                        string[] parts = p.Split('/');
                        if (parts.Length < 2) continue;
                        if (IsInternalPackageDir(parts[0])) continue;
                        bool exists = false;
                        for (int i = 0; i < names.Count; i++)
                            if (string.Equals(names[i], parts[0], StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                        if (!exists) names.Add(parts[0]);
                    }
                }
            }
            catch { }
            return names.ToArray();
        }

        private static string NormalizeName(string name)
        {
            string s = (name ?? "").Trim().ToLowerInvariant();
            s = s.Replace('_', '-').Replace(' ', '-');
            while (s.Contains("--")) s = s.Replace("--", "-");
            return s.Trim('-');
        }

        private static bool NameStartsWith(string text, string prefix)
        {
            if (text == null || prefix == null || prefix.Length == 0 || text.Length < prefix.Length) return false;
            if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            if (text.Length == prefix.Length) return true;
            char c = text[prefix.Length];
            return c == '-' || c == '.' || c == ' ';
        }

        private static bool IsKnownPackageKey(string key)
        {
            return key == "larp" || key == "larp-amd" || key == "larp-linux"
                || key == "larpcity" || key == "larpcity-amd" || key == "larpcity-arc" || key == "dilih"
                || key == "cnf" || key == "nerr" || key == "darner"
                || key == "delusion" || key == "gimzzy"
                || key == "oceandrive" || key == "vertex" || key == "revictory"
                || key == "revictory-rdna3";
        }

        private static bool IsPackageForFamily(string family, string name)
        {
            string n = NormalizeName(Path.GetFileNameWithoutExtension(name ?? ""));
            string f = NormalizeName(family);
            if (n.Length == 0 || f.Length == 0) return false;
            if (n.Contains("-src") || n.Contains("-source")) return false;
            return NameStartsWith(n, f);
        }

        private static bool IsUsablePackage(string path, bool isDarner)
        {
            string name = Path.GetFileName(path).ToLowerInvariant();
            if (name.Contains("setup") || name.Contains("installer") || name.Contains("install")) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (isDarner) return ext == ".exe";
            if (ext == ".exe") return true;
            if (ext != ".zip") return false;
            return ZipHasUsableRoot(path);
        }

        private static string TestBuildLabel(string name)
        {
            Match m = Regex.Match(name ?? "", @"(?i)(?:^|[-_.])(rc(?:[.\-]?\d+)?(?:[-_.]test\d*)?)(?=$|[-_.])");
            if (!m.Success) return "";
            return m.Groups[1].Value.Trim('-', '_', '.').ToLowerInvariant();
        }

        private static bool IsPreReleasePackage(string name)
        {
            return Regex.IsMatch(name ?? "", @"(?:^|[-_.])rc(?:[.\-]?\d+)?(?:[-_.]|$)", RegexOptions.IgnoreCase);
        }

        private static bool ZipHasUsableRoot(string path)
        {
            try
            {
                using (ZipArchive archive = ZipFile.OpenRead(path))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string p = entry.FullName.Replace('\\', '/');
                        if (p.Length == 0) continue;
                        string[] parts = p.Split('/');
                        if (parts.Length == 1 && IsPackageEntryName(parts[0])) return true;
                        if (parts.Length == 2)
                        {
                            if (parts[0].Equals("bin", StringComparison.OrdinalIgnoreCase))
                            {
                                if (IsPackageEntryName(parts[1])) return true;
                            }
                            else if (!IsInternalPackageDir(parts[0]) && IsPackageEntryName(parts[1]))
                                return true;
                        }
                        if (parts.Length == 3 && parts[1].Equals("bin", StringComparison.OrdinalIgnoreCase)
                            && !IsInternalPackageDir(parts[0]) && IsPackageEntryName(parts[2]))
                            return true;
                    }
                }
            }
            catch { return false; }
            return false;
        }

        private static bool IsPackageEntryName(string name)
        {
            string lower = (name ?? "").ToLowerInvariant();
            if (lower == "launch.ps1" || lower.EndsWith(".exe")) return true;
            if (lower.EndsWith(".ps1") && (lower.Contains("launch") || lower.Contains("start")
                || lower.Contains("play") || lower.Contains("run"))) return true;
            if (lower.EndsWith(".cmd") && (lower.StartsWith("series-") || lower == "play.cmd")) return true;
            return false;
        }

        private static bool IsPackageFor(string key, string name)
        {
            if (key == "larp")
                return name.StartsWith("LARP-v", StringComparison.OrdinalIgnoreCase)
                    && (name.EndsWith("-FULL.zip", StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith("-UPDATE.zip", StringComparison.OrdinalIgnoreCase))
                    && name.IndexOf("-amd-", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("-linux-", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "larp-amd")
                return name.StartsWith("LARP-v", StringComparison.OrdinalIgnoreCase)
                    && (name.EndsWith("-FULL.zip", StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith("-UPDATE.zip", StringComparison.OrdinalIgnoreCase))
                    && name.IndexOf("-amd-", StringComparison.OrdinalIgnoreCase) >= 0
                    && name.IndexOf("-linux-", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "larp-linux")
                return name.StartsWith("LARP-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("-linux", StringComparison.OrdinalIgnoreCase) >= 0
                    && name.IndexOf("-amd-", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "larpcity")
                return name.StartsWith("LarpCity-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("-amd-", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("-arc-", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("intel", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("src", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "larpcity-amd")
                return name.StartsWith("LarpCity-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("-amd-", StringComparison.OrdinalIgnoreCase) >= 0
                    && name.IndexOf("-arc-", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("intel", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("src", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "larpcity-arc")
                return name.StartsWith("LarpCity-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("-amd-", StringComparison.OrdinalIgnoreCase) < 0
                    && (name.IndexOf("-arc-", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("intel", StringComparison.OrdinalIgnoreCase) >= 0)
                    && name.IndexOf("src", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "dilih")
                return name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("src", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("source", StringComparison.OrdinalIgnoreCase) < 0
                    && Regex.IsMatch(name, @"(?i)(?:^|[-_ .])(?:larp[-_ ]?dilih|dilih(?:[-_ ]?stable)?|dropitlikeitshot)(?:$|[-_ .])");
            if (key == "cnf")
                return (name.StartsWith("CNF-Larp-v", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("CNF-Larp v", StringComparison.OrdinalIgnoreCase))
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("src", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "nerr")
                return name.StartsWith("CNF-Larp-Nerr-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            if (key == "darner")
                return name.StartsWith("Darner-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            if (key == "delusion")
                return name.StartsWith("DelusionFix-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("8GB", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "gimzzy")
                return name.StartsWith("Gimzzy-Larp", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("src", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "oceandrive")
                return name.StartsWith("OceanDrive-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("src", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "vertex")
                return name.StartsWith("Vertex-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("src", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "revictory")
                return name.StartsWith("ReVIctory-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("rdna", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "revictory-rdna3")
                return name.StartsWith("ReVictory-RDNA3-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            return false;
        }

        // 通用包名回退只负责识别“是不是这个项目”，这里再守住显卡变体，
        // 避免 NVIDIA 线被 AMD/ARC 包顶掉，也避免反过来。
        private static bool PackageVariantMatchesKey(string key, string name)
        {
            string n = name ?? "";
            bool amd = Regex.IsMatch(n, @"(?i)(?:^|[-_ .])amd(?:$|[-_ .])");
            bool arc = Regex.IsMatch(n, @"(?i)(?:^|[-_ .])(?:arc|intel)(?:$|[-_ .])");
            bool linux = Regex.IsMatch(n, @"(?i)(?:^|[-_ .])linux(?:$|[-_ .])");
            if (key == "larp") return !amd && !linux;
            if (key == "larp-amd") return amd && !linux;
            if (key == "larp-linux") return linux && !amd;
            if (key == "larpcity") return !amd && !arc;
            if (key == "larpcity-amd") return amd && !arc;
            if (key == "larpcity-arc") return arc && !amd;
            return true;
        }

        private static readonly Regex FileVersionRx = new Regex(
            @"(v?\d{4}\.\d{1,2}\.\d{1,2}(?:\.\d+)?(?:-test)?|v?\d+\.\d+(?:\.\d+){0,2}(?:-test)?)",
            RegexOptions.IgnoreCase);

        // 有些发布包只写单数字版本，例如 "Gimzzy-Larp V4.zip"；它不是点分版本，但仍然是有效版本。
        private static readonly Regex SingleVersionRx = new Regex(
            @"(?i)(?:^|[^a-z0-9])?v(?<num>\d{1,3})(?=$|[^a-z0-9])",
            RegexOptions.IgnoreCase);

        private static string FileVersion(string name)
        {
            // 包名里可能同时有 stage 号和真正的版本号（如 stage17.2-v2.0.2）。
            // 优先取带 v 的版本；没有 v 才取最后一个版本号，避免把 stage 号当版本。
            MatchCollection matches = FileVersionRx.Matches(name ?? "");
            Match last = null;
            Match lastV = null;
            for (int i = 0; i < matches.Count; i++)
            {
                Match m = matches[i];
                last = m;
                if (m.Index > 0)
                {
                    char prev = name[m.Index - 1];
                    if (prev == 'v' || prev == 'V') lastV = m;
                }
            }
            if (lastV != null) return lastV.Value;
            if (last != null) return last.Value;

            // 包名没有点分版本时，再识别一次单数字版本（V4），否则更新包会被直接跳过。
            Match single = SingleVersionRx.Match(name ?? "");
            if (single.Success)
                return "v" + single.Groups["num"].Value;
            return "";
        }

        private static string StripV(string v)
        {
            if (v == null) return "";
            v = v.Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) return v.Substring(1);
            return v;
        }

        private static string GetText(Dictionary<string, object> source, string key)
        {
            if (source == null || !source.ContainsKey(key) || source[key] == null) return "";
            return Convert.ToString(source[key]);
        }

        private static int CompareVersions(string a, string b)
        {
            a = StripV(a);
            b = StripV(b);
            string coreA, preA, coreB, preB;
            SplitVersionPart(a, out coreA, out preA);
            SplitVersionPart(b, out coreB, out preB);

            int core = CompareVersionCore(coreA, coreB);
            if (core != 0) return core;

            bool hasA = preA.Length > 0;
            bool hasB = preB.Length > 0;
            if (!hasA && !hasB) return 0;
            // 同版本号时，无后缀的正式版必须高于 rc/test 等测试版。
            if (!hasA) return 1;
            if (!hasB) return -1;
            return ComparePrerelease(preA, preB);
        }

        private static void SplitVersionPart(string value, out string core, out string pre)
        {
            int dash = value.IndexOf('-');
            if (dash < 0)
            {
                core = value;
                pre = "";
            }
            else
            {
                core = value.Substring(0, dash);
                pre = value.Substring(dash + 1);
            }
        }

        private static int CompareVersionCore(string a, string b)
        {
            string[] pa = a.Split('.');
            string[] pb = b.Split('.');
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                string x = i < pa.Length ? pa[i] : "0";
                string y = i < pb.Length ? pb[i] : "0";
                long xi, yi;
                bool xn = long.TryParse(x, out xi);
                bool yn = long.TryParse(y, out yi);
                if (xn && yn)
                {
                    if (xi != yi) return xi > yi ? 1 : -1;
                    continue;
                }
                int c = string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c > 0 ? 1 : -1;
            }
            return 0;
        }

        private static int ComparePrerelease(string a, string b)
        {
            string[] pa = a.Split(new char[] { '.', '-' }, StringSplitOptions.RemoveEmptyEntries);
            string[] pb = b.Split(new char[] { '.', '-' }, StringSplitOptions.RemoveEmptyEntries);
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                string x = i < pa.Length ? pa[i] : "";
                string y = i < pb.Length ? pb[i] : "";
                int rx = PrereleaseRank(x);
                int ry = PrereleaseRank(y);
                if (rx != ry) return rx > ry ? 1 : -1;

                long xi, yi;
                bool xn = long.TryParse(x, out xi);
                bool yn = long.TryParse(y, out yi);
                if (xn && yn)
                {
                    if (xi != yi) return xi > yi ? 1 : -1;
                    continue;
                }
                int c = string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c > 0 ? 1 : -1;
            }
            return 0;
        }

        private static int PrereleaseRank(string token)
        {
            string s = (token ?? "").ToLowerInvariant();
            if (s.StartsWith("rc")) return 50;
            if (s.StartsWith("beta")) return 40;
            if (s.StartsWith("alpha")) return 30;
            if (s.StartsWith("preview")) return 20;
            if (s.StartsWith("test")) return 10;
            if (s.StartsWith("nightly")) return 5;
            return 0;
        }

        private void CheckUpdates()
        {
            // 走同一套后台扫描，扫描结束后在 FinishLayersScan 里给出“已是最新/有 N 个新版”的汇总提示。
            layersCheckReport = true;
            SendLayers(null);
        }

        private void SendLauncherVersion()
        {
            if (!webReady) return;
            try
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["cmd"] = "launcherVersion";
                msg["version"] = LauncherVersion;
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
            }
            catch { }
        }

        private void PostLauncherState(string state, string message, bool notify)
        {
            if (!webReady) return;
            try
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["cmd"] = "launcherUpdate";
                msg["state"] = state;
                msg["current"] = LauncherVersion;
                msg["latest"] = launcherLatestVersion;
                msg["available"] = launcherUpdateAvailable;
                msg["notes"] = launcherLatestNotes;
                msg["message"] = message;
                msg["toast"] = notify && desktopNotice;
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
            }
            catch { }
        }

        private void CheckLauncherUpdate(bool notify)
        {
            if (launcherBusy) return;
            launcherBusy = true;
            PostLauncherState("checking", "正在检查启动器更新…", false);
            Task.Factory.StartNew(delegate
            {
                try
                {
                    Dictionary<string, object> manifest = FetchLauncherManifest();
                    string latest = StripV(GetText(manifest, "version"));
                    string url = GetText(manifest, "url");
                    string sha = GetText(manifest, "sha256");
                    string notes = GetText(manifest, "notes");
                    if (string.IsNullOrEmpty(latest)) throw new Exception("更新清单里没有版本号。");
                    int cmp = CompareVersions(latest, LauncherVersion);
                    if (cmp > 0 && string.IsNullOrEmpty(url)) throw new Exception("更新清单里没有下载地址。");
                    if (!string.IsNullOrEmpty(url) && !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                        url = new Uri(new Uri(LauncherManifestUrl), url).ToString();

                    BeginInvoke(new Action(delegate
                    {
                        launcherBusy = false;
                        launcherLatestVersion = latest;
                        launcherLatestUrl = url;
                        launcherLatestSha = sha;
                        launcherLatestNotes = notes;
                        launcherUpdateAvailable = cmp > 0;
                        if (cmp > 0)
                            PostLauncherState("available", "发现启动器新版 v" + latest + "。", notify);
                        else
                            PostLauncherState("idle", "启动器已是最新 v" + LauncherVersion + "。", notify);
                    }));
                }
                catch (Exception ex)
                {
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            launcherBusy = false;
                            launcherUpdateAvailable = false;
                            PostLauncherState("error", "启动器更新检查失败：" + ex.Message, notify);
                        }));
                    }
                    catch { }
                }
            });
        }

        private Dictionary<string, object> FetchLauncherManifest()
        {
            List<string> errors = new List<string>();
            string[] urls = new string[]
            {
                LauncherManifestUrl,
                "https://raw.githubusercontent.com/forwardvday/Launcher/master/latest.json",
                "https://github.com/forwardvday/Launcher/releases/latest/download/latest.json"
            };
            for (int i = 0; i < urls.Length; i++)
            {
                try
                {
                    string text = DownloadText(urls[i]);
                    Dictionary<string, object> m = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text);
                    if (m != null && m.ContainsKey("version")) return m;
                    errors.Add(urls[i] + "：清单缺少 version");
                }
                catch (Exception ex)
                {
                    errors.Add(urls[i] + "：" + ex.Message);
                }
            }

            // 清单还没放时，从 FV 的 Release 里找带版本号的启动器 exe。
            bool releaseApiOk = false;
            try
            {
                string raw = DownloadText("https://api.github.com/repos/forwardvday/Launcher/releases");
                releaseApiOk = true;
                object[] releases = new JavaScriptSerializer().DeserializeObject(raw) as object[];
                if (releases != null)
                {
                    Dictionary<string, object> best = null;
                    string bestVersion = "";
                    for (int i = 0; i < releases.Length; i++)
                    {
                        Dictionary<string, object> rel = releases[i] as Dictionary<string, object>;
                        if (rel == null) continue;
                        string tag = StripV(Convert.ToString(rel.ContainsKey("tag_name") ? rel["tag_name"] : ""));
                        if (!Regex.IsMatch(tag, @"^\d+(\.\d+)+")) continue;
                        object[] assets = rel.ContainsKey("assets") ? rel["assets"] as object[] : null;
                        if (assets == null) continue;
                        for (int j = 0; j < assets.Length; j++)
                        {
                            Dictionary<string, object> asset = assets[j] as Dictionary<string, object>;
                            if (asset == null) continue;
                            string name = Convert.ToString(asset.ContainsKey("name") ? asset["name"] : "");
                            bool isLauncherExe = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                && (name.Equals("GTA6.exe", StringComparison.OrdinalIgnoreCase)
                                    || name.Equals("GTA6Launcher.exe", StringComparison.OrdinalIgnoreCase)
                                    || name.IndexOf("launcher", StringComparison.OrdinalIgnoreCase) >= 0);
                            bool isLauncherZip = name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                                && name.IndexOf("launcher", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (!isLauncherExe && !isLauncherZip) continue;
                            if (!string.IsNullOrEmpty(bestVersion) && CompareVersions(tag, bestVersion) <= 0) continue;
                            bestVersion = tag;
                            best = new Dictionary<string, object>();
                            best["version"] = tag;
                            best["url"] = Convert.ToString(asset.ContainsKey("browser_download_url") ? asset["browser_download_url"] : "");
                            best["notes"] = Convert.ToString(rel.ContainsKey("body") ? rel["body"] : "");
                            best["sha256"] = "";
                        }
                    }
                    if (best != null) return best;
                }
            }
            catch (Exception ex)
            {
                errors.Add("Release API：" + ex.Message);
            }

            if (releaseApiOk)
            {
                Dictionary<string, object> current = new Dictionary<string, object>();
                current["version"] = LauncherVersion;
                current["url"] = "";
                current["notes"] = "Launcher 仓库还没有启动器发行包。";
                current["sha256"] = "";
                return current;
            }

            throw new Exception("仓库里还没有可用的 latest.json 或启动器发行包。");
        }

        private static string DownloadText(string url)
        {
            using (WebClient client = new WebClient())
            {
                client.Headers[HttpRequestHeader.UserAgent] = "GTA6Launcher/" + LauncherVersion;
                client.Encoding = Encoding.UTF8;
                return client.DownloadString(url);
            }
        }

        private void InstallLauncherUpdate()
        {
            if (launcherBusy) return;
            if (!launcherUpdateAvailable || string.IsNullOrEmpty(launcherLatestUrl))
            {
                CheckLauncherUpdate(true);
                return;
            }
            launcherBusy = true;
            string version = launcherLatestVersion;
            string url = launcherLatestUrl;
            string sha = launcherLatestSha;
            PostLauncherState("downloading", "正在下载启动器 v" + version + "…", false);
            Task.Factory.StartNew(delegate
            {
                try
                {
                    string dir = Path.Combine(Path.GetTempPath(), "GTA6Launcher-update");
                    Directory.CreateDirectory(dir);
                    string download = Path.Combine(dir, "download" + Path.GetExtension(url));
                    if (File.Exists(download)) File.Delete(download);
                    using (WebClient client = new WebClient())
                    {
                        client.Headers[HttpRequestHeader.UserAgent] = "GTA6Launcher/" + LauncherVersion;
                        client.DownloadFile(url, download);
                    }
                    bool isZip = download.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                    if (!isZip && !string.IsNullOrEmpty(sha) && !Sha256Matches(download, sha))
                        throw new Exception("下载文件校验失败。");

                    string newExe = download;
                    if (isZip)
                    {
                        string extract = Path.Combine(dir, "extract");
                        if (Directory.Exists(extract)) Directory.Delete(extract, true);
                        ZipFile.ExtractToDirectory(download, extract);
                        string[] found = Directory.GetFiles(extract, "*.exe", System.IO.SearchOption.AllDirectories);
                        for (int i = 0; i < found.Length; i++)
                        {
                            string name = Path.GetFileName(found[i]);
                            if (name.Equals("GTA6.exe", StringComparison.OrdinalIgnoreCase)
                                || name.Equals("GTA6Launcher.exe", StringComparison.OrdinalIgnoreCase)
                                || name.IndexOf("launcher", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                newExe = found[i];
                                break;
                            }
                        }
                        if (newExe == download) throw new Exception("压缩包里没有找到启动器 exe。");
                    }
                    if (!string.IsNullOrEmpty(sha) && !Sha256Matches(newExe, sha))
                        throw new Exception("启动器文件校验失败。");

                    BeginInvoke(new Action(delegate
                    {
                        launcherBusy = false;
                        ApplyLauncherUpdate(newExe);
                    }));
                }
                catch (Exception ex)
                {
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            launcherBusy = false;
                            PostLauncherState("error", "启动器更新失败：" + ex.Message, true);
                        }));
                    }
                    catch { }
                }
            });
        }

        private static bool Sha256Matches(string path, string expected)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder text = new StringBuilder();
                for (int i = 0; i < hash.Length; i++) text.Append(hash[i].ToString("X2"));
                return text.ToString().Equals(expected.Trim(), StringComparison.OrdinalIgnoreCase);
            }
        }

        private void ApplyLauncherUpdate(string newExe)
        {
            try
            {
                // 换版前先把本机默认尺寸落盘；配置在 LocalAppData，更新脚本只替换 exe，
                // 不会碰 size.txt / size-backup.txt。即使主文件以后损坏，也能从备份恢复。
                if (WindowState == FormWindowState.Normal)
                {
                    SyncPercentFromWindow();
                    SaveWindowSize();
                }
                string target = Application.ExecutablePath;
                string script = Path.Combine(Path.GetDirectoryName(newExe), "apply-update.ps1");
                string targetArg = target.Replace("'", "''");
                string newArg = newExe.Replace("'", "''");
                string workArg = Path.GetDirectoryName(target).Replace("'", "''");
                string ps =
                    "$ErrorActionPreference='Stop'\r\n" +
                    "Wait-Process -Id " + Process.GetCurrentProcess().Id + " -ErrorAction SilentlyContinue\r\n" +
                    "Start-Sleep -Milliseconds 900\r\n" +
                    "Copy-Item -LiteralPath '" + newArg + "' -Destination '" + targetArg + "' -Force\r\n" +
                    "Start-Process -FilePath '" + targetArg + "' -WorkingDirectory '" + workArg + "'\r\n" +
                    "Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue\r\n";
                File.WriteAllText(script, ps, Encoding.UTF8);

                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
                Toast("启动器更新已下载，正在重启安装…");
                forceExit = true;
                Close();
            }
            catch (Exception ex)
            {
                PostLauncherState("error", "启动器替换失败：" + ex.Message, true);
            }
        }

        private static Dictionary<string, object> Entry(string id, string label, string file)
        {
            Dictionary<string, object> e = new Dictionary<string, object>();
            e["id"] = id;
            e["label"] = label;
            e["file"] = file;
            return e;
        }

        private static List<Dictionary<string, object>> Hotkeys(string key)
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            if (key == "revictory")
            {
                list.Add(Key("F1", "战术菜单"));
                list.Add(Key("F3", "遥测面板"));
                list.Add(Key("F5", "硬件光追"));
                list.Add(Key("F6", "灯光调暗"));
                list.Add(Key("F7", "灯光调亮"));
                list.Add(Key("F8", "折痕阴影"));
                list.Add(Key("F9", "灯光重置"));
                list.Add(Key("F12", "无边框"));
                return list;
            }
            if (key == "vodka")
            {
                list.Add(Key("F5", "强制步行"));
                list.Add(Key("F6", "光标锁定"));
                list.Add(Key("F7", "第一人称"));
                list.Add(Key("F8", "车内相机"));
                list.Add(Key("F9", "HUD"));
                list.Add(Key("F10", "设置菜单"));
                return list;
            }
            if (key == "vilauncher")
            {
                list.Add(Key("Ctrl+Shift+H", "游戏内栏"));
                return list;
            }
            if (key == "dilih")
            {
                list.Add(Key("F9", "性能面板"));
                list.Add(Key("F10", "设置菜单"));
                list.Add(Key("F1", "面板切换"));
                list.Add(Key("F7", "第一人称"));
                return list;
            }
            if (key == "mandy")
            {
                list.Add(Key("F1", "设置菜单"));
                list.Add(Key("F3", "性能面板"));
                list.Add(Key("F4", "修改器菜单"));
                return list;
            }
            if (key == "sixmoon")
            {
                list.Add(Key("F1", "设置菜单"));
                list.Add(Key("F3", "性能面板"));
                list.Add(Key("F4", "修改器菜单"));
                list.Add(Key("F8", "日志标记"));
                return list;
            }
            if (key == "darner")
            {
                list.Add(Key("F1", "设置菜单"));
                list.Add(Key("F2", "顾问提示"));
                list.Add(Key("F3", "统计面板"));
                return list;
            }
            if (key == "foxhound") { list.Add(Key("F1", "设置菜单")); return list; }
            if (key == "larpcity" || key == "larpcity-amd" || key == "larpcity-arc")
            {
                list.Add(Key("F9", "性能面板"));
                list.Add(Key("F10", "设置菜单"));
                list.Add(Key("F7", "第一人称"));
                return list;
            }
            if (key == "oceandrive") { list.Add(Key("F1", "设置菜单")); return list; }
            if (key == "vertex")
            {
                list.Add(Key("F1", "设置菜单"));
                list.Add(Key("F2", "HUD"));
                list.Add(Key("F9", "HUD"));
                return list;
            }
            if (key == "larp" || key == "larp-amd" || key == "larp-linux")
            {
                list.Add(Key("F9", "监控窗"));
                list.Add(Key("F10", "设置菜单"));
                list.Add(Key("F7", "第一人称"));
                return list;
            }
            if (key == "cnf" || key == "nerr" || key == "delusion" || key == "gimzzy")
            {
                list.Add(Key("F9", "监控窗"));
                list.Add(Key("F10", "设置菜单"));
                if (key == "gimzzy") list.Add(Key("F6", "第一人称"));
                return list;
            }
            return list;
        }

        private static Dictionary<string, object> Key(string key, string label)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["key"] = key;
            d["label"] = label;
            return d;
        }

        private static List<string> Tools(string key)
        {
            List<string> t = new List<string>();
            if (key == "larp" || key == "larp-amd" || key == "larp-linux") { t.Add("worldsmith"); t.Add("vcpd"); t.Add("dlc"); t.Add("hdr"); return t; }
            if (key == "larpcity" || key == "larpcity-amd" || key == "larpcity-arc") { t.Add("worldsmith"); t.Add("swap"); t.Add("vcpd"); t.Add("dlc"); t.Add("menyoo"); return t; }
            if (key == "cnf") { t.Add("worldsmith"); t.Add("swap"); t.Add("vcpd"); t.Add("dlc"); return t; }
            if (key == "nerr") { t.Add("worldsmith"); t.Add("swap"); t.Add("vcpd"); t.Add("dlc"); t.Add("hdr"); return t; }
            if (key == "delusion") { t.Add("worldsmith"); t.Add("dlc"); t.Add("hdr"); return t; }
            if (key == "darner") { t.Add("worldsmith"); t.Add("swap"); t.Add("vcpd"); t.Add("dlc"); t.Add("menyoo"); return t; }
            if (key == "gimzzy") { t.Add("dlc"); t.Add("hdr"); t.Add("menyoo"); return t; }
            return t;
        }

        private List<Dictionary<string, object>> ScanToolFolder()
        {
            List<Dictionary<string, object>> result = new List<Dictionary<string, object>>();
            try
            {
                if (!Directory.Exists(toolsRoot)) return result;

                string rootName = Path.GetFileName((toolsRoot ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                // 用户直接选中某个工具文件夹时，把这个文件夹当成一个工具，而不是继续拆它的子目录。
                if (!IsToolGroup(rootName) && FindToolEntry(toolsRoot).Length > 0)
                {
                    AddToolDirectory(toolsRoot, "直接扫描", result, true);
                    return result;
                }

                foreach (string groupDir in Directory.GetDirectories(toolsRoot))
                {
                    string group = Path.GetFileName(groupDir);
                    if (IsToolGroup(group))
                    {
                        foreach (string toolDir in Directory.GetDirectories(groupDir))
                            AddToolDirectory(toolDir, group, result, false);
                        foreach (string file in Directory.GetFiles(groupDir))
                            AddToolFile(file, group, result, false);
                    }
                    else
                    {
                        // 兼容用户自己新建的平铺工具目录：没有 01/02/03 分组时直接扫描一层。
                        AddToolDirectory(groupDir, "直接扫描", result, true);
                    }
                }

                foreach (string file in Directory.GetFiles(toolsRoot))
                    AddToolFile(file, "直接扫描", result, true);
            }
            catch (Exception ex)
            {
                Boot.Trace("scan tools fail " + ex.Message);
            }
            return result;
        }

        private static bool IsToolGroup(string name)
        {
            return Regex.IsMatch(name ?? "", @"^\s*\d{1,2}\s*[-_ ]");
        }

        private void AddToolDirectory(string dir, string group, List<Dictionary<string, object>> result, bool direct)
        {
            string entry = FindToolEntry(dir);
            int count = 0;
            try { count = Directory.GetFiles(dir, "*", System.IO.SearchOption.AllDirectories).Length; }
            catch { }
            if (entry.Length == 0 && count == 0) return;

            string keys, summary;
            ReadToolInfo(dir, out keys, out summary);
            Dictionary<string, object> item = ToolItem(Path.GetFileName(dir), group, dir, entry, count, keys, summary, direct);
            ApplyToolUpdate(item);
            result.Add(item);
        }

        private static void ApplyToolUpdate(Dictionary<string, object> item)
        {
            string name = Convert.ToString(item["name"]);
            if (name.IndexOf("worldsmith", StringComparison.OrdinalIgnoreCase) < 0) return;

            string installed = VersionFrom(name);
            string installedFile = Path.Combine(Convert.ToString(item["path"]), "版本.txt");
            string versionLine = ReadFirstLine(installedFile);
            Match installedMatch = Regex.Match(versionLine, @"v?\d+(?:\.\d+){1,3}(?:-[A-Za-z0-9]+)?", RegexOptions.IgnoreCase);
            if (installedMatch.Success) installed = installedMatch.Value;

            string buildLine = ReadFirstLine(Path.Combine(@"D:\下载\源码仓库\WorldSmith-MOD", "BUILD.txt"));
            Match latestMatch = Regex.Match(buildLine, @"v?\d+(?:\.\d+){1,3}(?:-[A-Za-z0-9]+)?", RegexOptions.IgnoreCase);
            if (!latestMatch.Success || string.Equals(installed, "—", StringComparison.OrdinalIgnoreCase)) return;

            item["latestVersion"] = latestMatch.Value;
            item["updateAvailable"] = CompareVersions(latestMatch.Value, installed) > 0;
        }

        private void AddToolFile(string file, string group, List<Dictionary<string, object>> result, bool direct)
        {
            // 散文件不再按扩展名筛，整个工具目录里扫到什么就列什么。
            // path 保留文件本身给“工具与补丁”页使用；folder 给启动器底部的“管理”按钮打开所在文件夹。
            string parent = Path.GetDirectoryName(file);
            Dictionary<string, object> item = ToolItem(Path.GetFileName(file), group, file, Path.GetFileName(file), 1, "", "", direct);
            item["folder"] = parent ?? "";
            result.Add(item);
        }

        private static bool IsInjectableToolName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("vcpd") || n.Contains("警务") || n.Contains("mdt")) return true;
            if (n.Contains("worldsmith")) return true;
            if (n.Contains("dlc") || n.Contains("解锁")) return true;
            if (n.Contains("l&d") || n.Contains("l＆d") || n.Contains("人物替换") ||
                n.Contains("protagonist") || n.Contains("swap")) return true;
            if (n.Contains("menyoo")) return true;
            if (n.Contains("hdr")) return true;
            return false;
        }

        private static bool IsExternalToolName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("cheat") || n.Contains("ce表") || n.Contains("ce 表")) return true;
            if (n.Contains("table") || n.Contains("外部") || n.Contains("external")) return true;
            if (n.Contains("说明") || n.Contains("readme") || n.Contains("校验")) return true;
            return false;
        }

        private static bool IsManualInjectableToolName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("trainer") || n.Contains("注入") || n.Contains("inject") || n.Contains("injector")) return true;
            if (n.Contains("vicex") || n.Contains("cptn") || n.Contains("travers") || n.Contains("gta6master")) return true;
            if (n.Contains("修改器") || n.Contains("mod")) return true;
            return false;
        }

        private static bool IsInjectableTool(string name, string path, string entry)
        {
            if (IsExternalToolName(name)) return false;
            if (IsInjectableToolName(name) || IsManualInjectableToolName(name)) return true;
            try
            {
                if (Directory.Exists(path))
                {
                    foreach (string file in Directory.GetFiles(path, "*", System.IO.SearchOption.AllDirectories))
                    {
                        string ext = Path.GetExtension(file).ToLowerInvariant();
                        if (ext == ".asi" || ext == ".lua" || ext == ".pak" || ext == ".ct") return ext != ".ct";
                    }
                    return !string.IsNullOrEmpty(entry);
                }
                string fileExt = Path.GetExtension(path).ToLowerInvariant();
                if (fileExt == ".ct") return false;
                return fileExt == ".asi" || fileExt == ".lua" || fileExt == ".pak" || fileExt == ".exe" || fileExt == ".dll";
            }
            catch { return false; }
        }

        private static Dictionary<string, object> ToolItem(string name, string group, string path, string entry, int fileCount, string keys, string summary, bool direct)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["name"] = name;
            d["group"] = group;
            d["path"] = path;
            d["folder"] = Directory.Exists(path) ? path : (Path.GetDirectoryName(path) ?? "");
            d["entry"] = entry ?? "";
            d["fileCount"] = fileCount;
            d["keys"] = keys ?? "";
            d["summary"] = summary ?? "";
            d["direct"] = direct;
            // 按工具本身分，不按 01/02/03 文件夹分：能直接注入的才算可安装，外部挂载/手动打开的不算。
            // 但放进 01-启动器可安装 的条目仍以此目录为准；Menyoo 这类自带安装脚本的也按可安装处理。
            bool inInstallGroup = Regex.IsMatch(group ?? "", @"^\s*01[-_ ]");
            d["installable"] = inInstallGroup || IsInjectableToolName(name);
            // 是否属于“注入游戏”的工具；外部表/说明等单独打开的不算注入类。
            d["injectable"] = IsInjectableTool(name, path, entry);
            return d;
        }

        private static void ReadToolInfo(string dir, out string keys, out string summary)
        {
            keys = "";
            summary = "";
            try
            {
                string text = "";
                string[] names = { "说明.md", "说明.txt", "README.md", "README.txt", "readme.md", "Readme.md", "description.md", "description.txt", "版本.txt" };
                foreach (string name in names)
                {
                    string p = Path.Combine(dir, name);
                    if (File.Exists(p)) { text = File.ReadAllText(p, Encoding.UTF8); break; }
                }
                if (text.Length == 0) return;

                List<string> found = new List<string>();
                string[] lines = text.Replace("\r", "").Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0) continue;
                    if (line.IndexOf("热键", StringComparison.OrdinalIgnoreCase) < 0
                        && line.IndexOf("快捷键", StringComparison.OrdinalIgnoreCase) < 0
                        && line.IndexOf("按键", StringComparison.OrdinalIgnoreCase) < 0
                        && line.IndexOf("键位", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    MatchCollection km = Regex.Matches(line, @"\bF(?:[1-9]|1[0-2])\b", RegexOptions.IgnoreCase);
                    for (int j = 0; j < km.Count; j++)
                    {
                        string k = km[j].Value.ToUpperInvariant();
                        if (!found.Contains(k)) found.Add(k);
                    }
                }
                keys = string.Join(" / ", found.ToArray());

                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    if (line.StartsWith("热键") || line.Contains("热键：")) continue;
                    line = line.TrimStart('-', '*', ' ');
                    string lower = line.ToLowerInvariant();
                    if (lower.StartsWith("类型：") || lower.StartsWith("作用：") || lower.StartsWith("性质：")
                        || lower.StartsWith("说明：") || lower.StartsWith("功能：") || lower.StartsWith("内容："))
                    {
                        int i = line.IndexOf('：');
                        if (i >= 0 && i + 1 < line.Length)
                        {
                            summary = line.Substring(i + 1).Trim();
                            break;
                        }
                    }
                }
                if (summary.Length == 0)
                {
                    foreach (string raw in lines)
                    {
                        string line = raw.Trim().TrimStart('-', '*', ' ');
                        if (line.Length < 4 || line.StartsWith("#")) continue;
                        if (line.StartsWith("类型：") || line.StartsWith("作用：") || line.StartsWith("性质：")
                            || line.StartsWith("说明：") || line.StartsWith("功能：") || line.StartsWith("内容：")
                            || line.StartsWith("来源：") || line.StartsWith("热键")) continue;
                        summary = line;
                        break;
                    }
                }
                if (summary.Length > 90) summary = summary.Substring(0, 90) + "…";
            }
            catch { }
        }

        private static string FindToolEntry(string dir)
        {
            string[] exts = { "*.exe", "*.cmd", "*.bat", "*.ps1" };
            foreach (string ext in exts)
            {
                try
                {
                    string[] files = Directory.GetFiles(dir, ext, System.IO.SearchOption.TopDirectoryOnly);
                    if (files.Length > 0) return files[0];
                }
                catch { }
            }
            try
            {
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    foreach (string ext in exts)
                    {
                        string[] files = Directory.GetFiles(sub, ext, System.IO.SearchOption.TopDirectoryOnly);
                        if (files.Length > 0) return files[0];
                    }
                }
            }
            catch { }
            return "";
        }

        private static string FindLayerExe(string dir)
        {
            string[] roots = new string[] { dir, Path.Combine(dir, "bin") };
            string fallback = "";
            for (int r = 0; r < roots.Length; r++)
            {
                string[] files;
                try
                {
                    files = Directory.GetFiles(roots[r], "*.exe", System.IO.SearchOption.TopDirectoryOnly);
                }
                catch { continue; }

                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    string name = Path.GetFileName(file);
                    if (string.Equals(name, "larp-nerr.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.Equals(name, "darner.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.Equals(name, "victory.exe", StringComparison.OrdinalIgnoreCase)
                        && File.Exists(Path.Combine(dir, "Foxhound.exe"))) continue;
                    if (name.StartsWith("Foxhound", StringComparison.OrdinalIgnoreCase)) return file;
                    if (name.StartsWith("ReVIctory", StringComparison.OrdinalIgnoreCase)) return file;
                    if (fallback.Length == 0) fallback = file;
                }
            }
            return fallback;
        }

        private static string Tag(string key)
        {
            if (key == "larp" || key == "larp-amd" || key == "larp-linux") return "上游原版";
            if (key == "larpcity" || key == "larpcity-amd" || key == "larpcity-arc") return "LarpCity 整合";
            if (key == "cnf") return "CNF 整合";
            if (key == "nerr") return "GUI 启动器";
            if (key == "delusion") return "画质修正";
            if (key == "gimzzy") return "自带菜单";
            if (key == "foxhound") return "Foxhound";
            if (key == "oceandrive") return "OceanDrive";
            if (key == "vertex") return "Vertex";
            if (key == "revictory") return "单文件";
            if (key == "dilih") return "Dilih-Stable";
            return "兼容层";
        }

        private static string Accent(string key)
        {
            if (key == "larp" || key == "larp-amd" || key == "larp-linux") return "#41e6ff";
            if (key == "larpcity" || key == "larpcity-amd" || key == "larpcity-arc") return "#41e6ff";
            if (key == "dilih") return "#ff84b0";
            if (key == "cnf") return "#ff4d9d";
            if (key == "nerr") return "#5ce1a2";
            if (key == "delusion") return "#b388ff";
            if (key == "darner") return "#ffc857";
            if (key == "gimzzy") return "#ff9f43";
            if (key == "foxhound") return "#ff8a4c";
            if (key == "oceandrive") return "#5ce1a2";
            if (key == "vertex") return "#ff8a4c";
            if (key == "revictory") return "#7dd3fc";
            return "#9a9aab";
        }

        private static string ProjectAccent(string family)
        {
            if (family.StartsWith("Mandy", StringComparison.OrdinalIgnoreCase)) return "#5ce1a2";
            if (family.StartsWith("sixmoon", StringComparison.OrdinalIgnoreCase)) return "#b388ff";
            if (family.StartsWith("VILauncher", StringComparison.OrdinalIgnoreCase)) return "#ffc857";
            if (family.StartsWith("BY BOGDY", StringComparison.OrdinalIgnoreCase)) return "#ff4d9d";
            if (family.StartsWith("VIctory-Hydra", StringComparison.OrdinalIgnoreCase)) return "#41e6ff";
            string[] palette = new string[]
            {
                "#5ce1a2", "#ff4d9d", "#b388ff", "#ffc857",
                "#41e6ff", "#ff8a4c", "#7dd3fc", "#ff84b0"
            };
            uint h = 0;
            string s = family ?? "";
            for (int i = 0; i < s.Length; i++) h = h * 31u + (uint)s[i];
            return palette[(int)(h % (uint)palette.Length)];
        }

        private static string Badge(string family, string key, string displayName)
        {
            if (family.StartsWith("Dilih-Stable", StringComparison.OrdinalIgnoreCase)) return "DS";
            if (key == "dilih" && family.StartsWith("DropItLikeItsHot", StringComparison.OrdinalIgnoreCase)) return "DLH";
            if (!string.IsNullOrEmpty(displayName) && displayName.StartsWith("LarpCity", StringComparison.OrdinalIgnoreCase)) return "LC";
            if (key == "nerr" || family.StartsWith("CNF-Larp-Nerr")) return "CNF";
            if (family.StartsWith("CNF-Larp")) return "CNF";
            if (family.StartsWith("LarpCity", StringComparison.OrdinalIgnoreCase)) return "LC";
            if (family.StartsWith("DropItLikeItsHot", StringComparison.OrdinalIgnoreCase)) return "DLH";
            if (family.StartsWith("LARP")) return "L";
            if (family.StartsWith("DelusionFix")) return "DF";
            if (family.StartsWith("Delusion", StringComparison.OrdinalIgnoreCase)) return "DL";
            if (family.StartsWith("Darner")) return "D";
            if (family.StartsWith("Gimzzy")) return "G";
            if (family.StartsWith("Foxhound", StringComparison.OrdinalIgnoreCase)) return "FX";
            if (family.StartsWith("OceanDrive", StringComparison.OrdinalIgnoreCase)) return "OD";
            if (family.StartsWith("Vertex", StringComparison.OrdinalIgnoreCase)) return "VX";
            if (family.StartsWith("ReVIctory", StringComparison.OrdinalIgnoreCase)) return "RV";
            if (family.StartsWith("Mandy", StringComparison.OrdinalIgnoreCase)) return "M";
            if (family.StartsWith("sixmoon", StringComparison.OrdinalIgnoreCase)) return "SM";
            if (family.StartsWith("VILauncher", StringComparison.OrdinalIgnoreCase)) return "VL";
            if (family.StartsWith("BY BOGDY", StringComparison.OrdinalIgnoreCase)) return "BG";
            if (family.StartsWith("VIctory-Hydra", StringComparison.OrdinalIgnoreCase)) return "VH";
            return DefaultBadge(family);
        }

        private static string DefaultBadge(string family)
        {
            string name = (family ?? "").Trim();
            // 名字前面可能带标点或 HTML 残渣，先跳到第一个字母/数字再取徽标。
            int start = 0;
            while (start < name.Length && !char.IsLetterOrDigit(name[start])) start++;
            if (start > 0) name = name.Substring(start).Trim();
            if (name.Length == 0) return "";
            char first = name[0];
            bool firstLetter = (first >= 'A' && first <= 'Z') || (first >= 'a' && first <= 'z');
            if (!firstLetter)
                return name.Length > 2 ? name.Substring(0, 2) : name;

            // 英文默认取首字母，再跳过第二个字母，优先找后面的大写字母；
            // 没有大写字母时退回第三个字符，保持和 Foxhound → FX 一致的规则。
            for (int i = 2; i < name.Length; i++)
            {
                char c = name[i];
                if (c >= 'A' && c <= 'Z')
                    return char.ToUpperInvariant(first).ToString() + c;
            }
            for (int i = 2; i < name.Length; i++)
            {
                char c = name[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                    return char.ToUpperInvariant(first).ToString() + char.ToUpperInvariant(c);
            }
            return char.ToUpperInvariant(first).ToString();
        }

        private static readonly StringComparer LayerNameComparer =
            StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), true);

        private static string LayerSortName(Dictionary<string, object> layer)
        {
            string name = Convert.ToString(layer["family"]);
            if (string.IsNullOrEmpty(name)) name = Convert.ToString(layer["folder"]);
            if (string.IsNullOrEmpty(name)) name = Convert.ToString(layer["displayName"]);
            return name ?? "";
        }

        private static string LayerGroup(Dictionary<string, object> layer)
        {
            string key = Convert.ToString(layer["familyKey"]);
            if (key == "by bogdy 6" || key == "by-bogdy-6") return "V";
            if (key == "dilih") return "D";
            if (key == "nerr" || key == "cnf") return "C";
            string name = Convert.ToString(layer["displayName"]);
            if (string.IsNullOrEmpty(name)) name = Convert.ToString(layer["family"]);
            if (string.IsNullOrEmpty(name)) name = Convert.ToString(layer["folder"]);
            name = (name ?? "").TrimStart();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c >= 'a' && c <= 'z') return ((char)(c - 'a' + 'A')).ToString();
                if (c >= 'A' && c <= 'Z') return c.ToString();
                if (c > 127) break;
            }
            return "#";
        }

        private static int SublineOrder(Dictionary<string, object> layer)
        {
            string key = Convert.ToString(layer["familyKey"]);
            string family = Convert.ToString(layer["family"]);
            string displayName = Convert.ToString(layer["displayName"]);
            if (LayerGroup(layer) == "D")
            {
                if (family.StartsWith("Darner", StringComparison.OrdinalIgnoreCase)
                    || displayName.StartsWith("Darner", StringComparison.OrdinalIgnoreCase)) return 0;
                if (family.StartsWith("DelusionFix", StringComparison.OrdinalIgnoreCase)
                    || displayName.StartsWith("DelusionFix", StringComparison.OrdinalIgnoreCase)) return 1;
                return 2;
            }
            if (LayerGroup(layer) == "V")
            {
                if (key == "by bogdy 6" || key == "by-bogdy-6"
                    || key.StartsWith("victory", StringComparison.OrdinalIgnoreCase)) return 0;
                return 1;
            }
            if (key == "dilih" || key == "nerr") return 1;
            string name = Convert.ToString(layer["displayName"]);
            if (string.IsNullOrEmpty(name)) name = Convert.ToString(layer["folder"]);
            name = (name ?? "").ToLowerInvariant();
            if (name.IndexOf("larpcity-dilih", StringComparison.Ordinal) >= 0
                || name.IndexOf("cnf-larp-nerr", StringComparison.Ordinal) >= 0) return 1;
            return 0;
        }

        private static int GroupOrder(string group)
        {
            // 组只是固定排序位置；字母组成员按项目名首字母自动归入。
            switch (group)
            {
                case "L": return 10;
                case "C": return 20;
                case "D": return 30;
                case "G": return 40;
                case "V": return 50;
                case "R": return 60;
                case "F": return 70;
                case "M": return 80;
                case "O": return 90;
                case "S": return 100;
                default: return 110;
            }
        }

        private static string FamilyKey(string family)
        {
            if (family.StartsWith("Dilih-Stable", StringComparison.OrdinalIgnoreCase)
                || family.StartsWith("Dilih Stable", StringComparison.OrdinalIgnoreCase)) return "dilih";
            if (family.StartsWith("DropItLikeItsHot", StringComparison.OrdinalIgnoreCase)
                || family.StartsWith("Larp-dilih", StringComparison.OrdinalIgnoreCase)) return "dilih";
            if (family.StartsWith("CNF-Larp-Nerr")) return "nerr";
            if (family.StartsWith("CNF-Larp")) return "cnf";
            if (family.StartsWith("LarpCity", StringComparison.OrdinalIgnoreCase)) return "larpcity";
            if (family.StartsWith("LARP-AMD")) return "larp-amd";
            if (family.StartsWith("LARP")) return "larp";
            if (family.StartsWith("DelusionFix")) return "delusion";
            if (family.StartsWith("Darner")) return "darner";
            if (family.StartsWith("Gimzzy")) return "gimzzy";
            if (family.StartsWith("Foxhound", StringComparison.OrdinalIgnoreCase)) return "foxhound";
            if (family.StartsWith("OceanDrive", StringComparison.OrdinalIgnoreCase)) return "oceandrive";
            if (family.StartsWith("Vertex", StringComparison.OrdinalIgnoreCase)) return "vertex";
            if (family.StartsWith("ReVictory-RDNA3", StringComparison.OrdinalIgnoreCase)) return "revictory-rdna3";
            if (family.StartsWith("ReVIctory", StringComparison.OrdinalIgnoreCase)) return "revictory";
            return family.ToLowerInvariant();
        }

        private static bool IsAmd(string name)
        {
            return name.IndexOf("-amd", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("_amd", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsArc(string name)
        {
            return Regex.IsMatch(name ?? "", @"(?i)(^|[-_ ])(arc|intel)(?=$|[-_ .])");
        }

        // LarpCity 同一版本会同时发 NVIDIA、AMD、Intel Arc 三个包。
        // 先读包内 BUILD.txt 判定实际分支，再用目录名兜底；不能让普通目录
        // 永远按 NVIDIA 处理，也不能让 AMD/ARC 包互相覆盖。
        private static string LarpCityVariantKey(string dir, string name, string fallback)
        {
            string build = Path.Combine(dir ?? "", "BUILD.txt");
            if (File.Exists(build))
            {
                string head = ReadDocPrefix(build, 4096);
                if (Regex.IsMatch(head, @"(?i)\bamd\b")) return "larpcity-amd";
                if (Regex.IsMatch(head, @"(?i)\b(?:intel\s+arc|arc)\b")) return "larpcity-arc";
                if (Regex.IsMatch(head, @"(?i)\bnvidia\b")) return "larpcity";
            }
            if (IsAmd(name)) return "larpcity-amd";
            if (IsArc(name)) return "larpcity-arc";
            if (DocsLookAmd(dir, dir)) return "larpcity-amd";
            return fallback;
        }

        // 双支持项目：NVIDIA 和 AMD 都能跑，不能因为说明文档里提到 AMD 就整层标 AMD。
        private static bool IsNeutralGpuKey(string key)
        {
            return string.Equals((key ?? "").Trim(), "vodka", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAmdEntryFile(string file)
        {
            string name = Path.GetFileName(file);
            if (IsAmd(name)) return true;
            string ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext == ".exe")
            {
                try
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(file);
                    string text = (vi.ProductName ?? "") + " " + (vi.FileDescription ?? "") + " "
                        + (vi.OriginalFilename ?? "") + " " + (vi.Comments ?? "") + " " + (vi.CompanyName ?? "");
                    if (HasAmdMarker(text)) return true;
                }
                catch { }
                return false;
            }
            if (ext == ".ps1" || ext == ".cmd" || ext == ".bat")
            {
                try
                {
                    using (StreamReader sr = new StreamReader(file, Encoding.UTF8, true))
                    {
                        char[] buffer = new char[4096];
                        int n = sr.Read(buffer, 0, buffer.Length);
                        string text = new string(buffer, 0, n);
                        return HasAmdMarker(text);
                    }
                }
                catch { }
            }
            return false;
        }

        private static bool HasAmdMarker(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return Regex.IsMatch(text, @"(?i)(fidelityfx|amd[_ -]?fidelityfx|\bfsr\b|fsr[0-9]|radeon|\bamd\b)");
        }

        private static bool HasAmdDocMarker(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return Regex.IsMatch(text, @"(?i)(\bamd\s+(?:port|build|version|edition|only|test|branch|variant)\b|\bwindows\s+amd\b|\bfor\s+amd\s+(?:radeon|cards?|gpus?|systems?)\b|\brequires?\s+amd\s+(?:gpu|card|radeon|hardware)\b|\bprofile\b[^a-z0-9]{0,8}amd\b)");
        }

        private static string ReadDocPrefix(string path, int maxChars)
        {
            try
            {
                using (StreamReader sr = new StreamReader(path, Encoding.UTF8, true))
                {
                    char[] buffer = new char[maxChars];
                    int n = sr.Read(buffer, 0, buffer.Length);
                    return new string(buffer, 0, n);
                }
            }
            catch { return ""; }
        }

        private static bool LooksLikeDocName(string name)
        {
            string n = Path.GetFileName(name ?? "");
            if (n.Length == 0) return false;
            if (n.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return true;
            return Regex.IsMatch(n, @"(?i)^(readme|build|build-info|version|release|notes|changelog|说明|安装)");
        }

        private static bool DocsLookAmd(string dir, string bodyRoot)
        {
            string[] roots = new string[] { dir, bodyRoot };
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // BUILD.txt 是发布包自己的构建清单，README 可能沿用了旧版本的说明。
            // 先看 BUILD.txt 的厂商字样，避免把 Intel Arc 包误标成 AMD。
            for (int i = 0; i < roots.Length; i++)
            {
                string root = (roots[i] ?? "").Trim();
                if (root.Length == 0 || !Directory.Exists(root)) continue;
                string build = Path.Combine(root, "BUILD.txt");
                if (!File.Exists(build)) continue;
                try { if (new FileInfo(build).Length > 200000) continue; }
                catch { continue; }
                string head = ReadDocPrefix(build, 4096);
                if (Regex.IsMatch(head, @"(?i)\b(?:intel\s+arc|nvidia)\b")) return false;
                if (HasAmdDocMarker(head)) return true;
            }

            for (int i = 0; i < roots.Length; i++)
            {
                string root = (roots[i] ?? "").Trim();
                if (root.Length == 0 || !Directory.Exists(root)) continue;
                if (!seen.Add(Path.GetFullPath(root))) continue;
                string[] files;
                try { files = Directory.GetFiles(root); }
                catch { continue; }
                for (int j = 0; j < files.Length; j++)
                {
                    if (!LooksLikeDocName(files[j])) continue;
                    try { if (new FileInfo(files[j]).Length > 200000) continue; }
                    catch { continue; }
                    if (HasAmdDocMarker(ReadDocPrefix(files[j], 4096))) return true;
                }
            }
            return false;
        }

        private static bool PackageLooksAmd(string file)
        {
            string name = Path.GetFileName(file);
            if (IsAmd(name)) return true;
            string ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext == ".exe")
            {
                if (IsAmdEntryFile(file)) return true;
                string dir = Path.GetDirectoryName(file);
                return dir != null && DocsLookAmd(dir, dir);
            }
            if (ext == ".zip")
            {
                try
                {
                    using (FileStream fs = File.OpenRead(file))
                    using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
                    {
                        foreach (ZipArchiveEntry entry in zip.Entries)
                        {
                            string entryName = Path.GetFileName(entry.FullName);
                            if (entryName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && IsAmd(entryName))
                                return true;
                            if (!LooksLikeDocName(entryName) || entry.Length > 200000) continue;
                            try
                            {
                                using (StreamReader sr = new StreamReader(entry.Open(), Encoding.UTF8, true))
                                {
                                    char[] buffer = new char[4096];
                                    int n = sr.Read(buffer, 0, buffer.Length);
                                    if (HasAmdDocMarker(new string(buffer, 0, n))) return true;
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        private static bool IsLinux(string name)
        {
            return name.IndexOf("-linux", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("_linux", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string FamilyFromForLayer(string dir, string name)
        {
            string branch = BranchMarkerFrom(dir, name);
            if (branch.Length > 0) return branch;
            return FamilyFrom(name);
        }

        private static bool IsDilihStableName(string name)
        {
            return Regex.IsMatch(name ?? "", @"(?i)(?:^|[-_ ])dilih[-_ ]?stable(?:$|[-_ .])");
        }

        private static string BranchMarkerFrom(string dir, string name)
        {
            if (IsDilihStableName(name)) return "Dilih-Stable";
            if (Regex.IsMatch(name ?? "", @"(?i)(larp-dilih|\bdilih\b|dropitlikeitshot)"))
                return "DropItLikeItsHot";
            string[] lines = new string[]
            {
                ReadFirstLine(Path.Combine(dir, "BUILD.txt")),
                ReadFirstLine(Path.Combine(dir, "README.txt")),
                ReadFirstLine(Path.Combine(dir, "README.md"))
            };
            for (int i = 0; i < lines.Length; i++)
            {
                if (Regex.IsMatch(lines[i] ?? "", @"(?i)^\s*(?:#+\s*)?dilih[-_ ]?stable\b"))
                    return "Dilih-Stable";
                if (Regex.IsMatch(lines[i] ?? "", @"(?i)^\s*(?:#+\s*)?(?:larp-dilih|dropitlikeitshot)\b"))
                    return "DropItLikeItsHot";
            }
            return "";
        }

        private static string FamilyFrom(string name)
        {
            if (IsDilihStableName(name)) return "Dilih-Stable";
            if (Regex.IsMatch(name ?? "", @"(?i)(larp-dilih|\bdilih\b|dropitlikeitshot)"))
                return "DropItLikeItsHot";
            if (name.StartsWith("LarpCity", StringComparison.OrdinalIgnoreCase)) return "LarpCity";
            if (name.StartsWith("OceanDrive", StringComparison.OrdinalIgnoreCase)) return "OceanDrive";
            if (name.StartsWith("Vertex", StringComparison.OrdinalIgnoreCase)) return "Vertex";
            if (name.StartsWith("Mandy", StringComparison.OrdinalIgnoreCase)) return "Mandy";
            if (name.StartsWith("sixmoon", StringComparison.OrdinalIgnoreCase)) return "sixmoon";
            if (name.StartsWith("vilauncher", StringComparison.OrdinalIgnoreCase)) return "VILauncher";
            if (name.StartsWith("victory-bogdy", StringComparison.OrdinalIgnoreCase)) return "BY BOGDY 6";
            if (name.StartsWith("bogdy", StringComparison.OrdinalIgnoreCase)) return "BY BOGDY 6";
            if (name.StartsWith("VIctory-Hydra", StringComparison.OrdinalIgnoreCase)) return "VIctory-Hydra";
            if (name.StartsWith("LARP", StringComparison.OrdinalIgnoreCase)) return "LARP";
            Match m = VersionRx.Match(name);
            string s = m.Success ? name.Substring(0, m.Index).TrimEnd('-', '_', ' ') : name;
            return s.Length == 0 ? name : s;
        }

        private static string FamilyKeyOf(string name)
        {
            return KeyFor(FamilyFrom(name), name);
        }

        private static string KeyFor(string family, string name)
        {
            string key = FamilyKey(family);
            if (key == "larp")
            {
                if (IsAmd(name)) return "larp-amd";
                if (IsLinux(name)) return "larp-linux";
            }
            if (key == "larpcity")
            {
                if (IsAmd(name)) return "larpcity-amd";
                if (IsArc(name)) return "larpcity-arc";
            }
            return key;
        }

        private static bool IsKnownFamilyKey(string key)
        {
            switch (key)
            {
                case "larp":
                case "larp-amd":
                case "larp-linux":
                case "larpcity":
                case "larpcity-amd":
                case "larpcity-arc":
                case "dilih":
                case "cnf":
                case "nerr":
                case "delusion":
                case "darner":
                case "gimzzy":
                case "foxhound":
                case "oceandrive":
                case "vertex":
                case "revictory":
                case "revictory-rdna3":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// 项目名优先从包内元数据读取：recomplauncher.json、README 标题、exe 产品名。
        /// 这样新项目不用在启动器里提前登记名字。
        /// </summary>
        private static string ProjectNameFrom(string dir, string fallback)
        {
            string project = ProjectNameFromJson(dir);
            if (project.Length > 0) return project;
            project = ProjectNameFromReadme(dir);
            if (project.Length > 0) return project;
            project = ProjectNameFromExe(dir);
            if (project.Length > 0) return project;
            return CleanProjectName(fallback);
        }

        private static string ProjectNameFromJson(string dir)
        {
            string path = Path.Combine(dir, "recomplauncher.json");
            if (!File.Exists(path)) return "";
            string text = ReadTextLimited(path, 4096);
            Match m = Regex.Match(text, "\"name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
            return m.Success ? CleanProjectName(m.Groups[1].Value) : "";
        }

        private static string ProjectNameFromReadme(string dir)
        {
            string[] names = new string[]
            {
                "README.md", "README.txt", "README-INSTALL.txt", "README",
                "readme.md", "readme.txt", "LEIA-ME.txt"
            };
            for (int i = 0; i < names.Length; i++)
            {
                string path = Path.Combine(dir, names[i]);
                if (!File.Exists(path)) continue;
                string text = ReadTextLimited(path, 4096);
                string[] lines = text.Replace("\r", "\n").Split('\n');
                for (int j = 0; j < lines.Length; j++)
                {
                    string line = lines[j].Trim().TrimStart('\uFEFF');
                    if (line.Length == 0) continue;
                    if (line.StartsWith("```")) continue;
                    // README 开头常是 HTML 居中块、徽章、图片和分隔线，
                    // 这些不是标题，跳过继续往下找真正的项目名。
                    if (IsMarkupLine(line)) continue;
                    if (!LooksLikeProjectTitle(lines, j)) break;
                    string cleaned = CleanProjectName(line.TrimStart('#').Trim());
                    if (cleaned.Length >= 2) return cleaned;
                    break;
                }
            }
            return "";
        }

        /// <summary>
        /// README 里的 HTML 标签、图片、徽章、引用块和分隔线不是项目名，
        /// 识别时整行跳过，避免把 "&lt;div align=\"center\"&gt;" 当成项目名和字母徽标。
        /// </summary>
        private static bool IsMarkupLine(string line)
        {
            string s = (line ?? "").Trim();
            if (s.Length == 0) return true;
            char c = s[0];
            if (c == '<' || c == '>' || c == '|' || c == '!' || c == '[' || c == '`') return true;
            if (c == '*' && s.Length > 1 && s[1] == '*') return true;
            if (c == '-' && Regex.IsMatch(s, @"^-{3,}$")) return true;
            if (c == '=' && Regex.IsMatch(s, @"^={3,}$")) return true;
            if (c == '~' && Regex.IsMatch(s, @"^~{3,}$")) return true;
            return false;
        }

        private static bool LooksLikeProjectTitle(string[] lines, int index)
        {
            string line = lines[index].Trim().TrimStart('\uFEFF');
            if (line.Length == 0) return false;
            if (line.StartsWith("#")) return true;            if (index + 1 < lines.Length)
            {
                string next = lines[index + 1].Trim();
                if (next.Length >= 3 && Regex.IsMatch(next, @"^[=\-_*#~]{3,}$")) return true;
            }
            if (line.Length > 80) return false;
            if (Regex.IsMatch(line, @"[,，;；]")) return false;
            if (line.EndsWith(".") || line.EndsWith("。")) return false;
            if (Regex.IsMatch(line, @"^\d+[\.\)]\s")) return false;
            if (Regex.IsMatch(line, @"(?i)\.(cmd|bat|exe|ini|dll|zip|7z|txt|md)\b")) return false;
            if (line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length > 8) return false;
            return true;
        }

        private static string ProjectNameFromExe(string dir)
        {
            string[] files;
            try { files = Directory.GetFiles(dir, "*.exe", System.IO.SearchOption.TopDirectoryOnly); }
            catch { return ""; }
            Array.Sort(files, delegate(string a, string b)
            {
                int sa = LayerEntryScore(dir, a);
                int sb = LayerEntryScore(dir, b);
                if (sa != sb) return sb.CompareTo(sa);
                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(files[i]);
                    string product = CleanProjectName(vi.ProductName);
                    if (product.Length >= 2) return product;
                    product = CleanProjectName(vi.FileDescription);
                    if (product.Length >= 2) return product;
                }
                catch { }
            }
            return "";
        }

        private static string ReadTextLimited(string path, int limit)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
                {
                    char[] buffer = new char[Math.Max(1, limit)];
                    int n = sr.Read(buffer, 0, buffer.Length);
                    return new string(buffer, 0, n);
                }
            }
            catch { return ""; }
        }

        private static string CleanProjectName(string raw)
        {
            if (raw == null) return "";
            string s = raw.Trim().TrimStart('\uFEFF').Trim();
            s = Regex.Replace(s, @"\s+", " ");
            s = s.Trim('=', '-', '_', '*', '#', ' ', ':');
            string[] cuts = new string[]
            {
                " PC EDITION", " Edition", " 简体", " 使用说明", " (", " （",
                " — ", " – ", " - ", " ["
            };
            for (int i = 0; i < cuts.Length; i++)
            {
                int at = s.IndexOf(cuts[i], StringComparison.OrdinalIgnoreCase);
                if (at > 0) s = s.Substring(0, at).Trim();
            }
            Match version = VersionRx.Match(s);
            if (version.Success && version.Index > 0)
                s = s.Substring(0, version.Index).TrimEnd('-', '_', ' ', ':');
            s = s.Trim('=', '-', '_', '*', '#', ' ', ':');
            // HTML 残渣（如 <div align="center">）不算项目名；没有字母数字的也不算。
            if (s.IndexOf('<') >= 0 || s.IndexOf('>') >= 0) return "";
            if (!Regex.IsMatch(s, @"[\p{L}\p{N}]")) return "";
            if (s.Length > 48) s = s.Substring(0, 48).Trim();
            if (s.Length == 0) return "";
            string lower = s.ToLowerInvariant();
            if (lower == "兼容层" || lower == "gta6" || lower == "launcher" ||
                lower == "readme" || lower == "unknown")
                return "";
            return s;
        }

        private sealed class LayerScanInfo
        {
            public string Root;
            public List<Dictionary<string, object>> Entries = new List<Dictionary<string, object>>();
            public List<Dictionary<string, object>> Hotkeys = new List<Dictionary<string, object>>();
        }

        private static readonly string[] LayerSkipDirs = new string[]
        {
            "cache", "data", "logs", "log", "shader-replace", "shaderreplace",
            "D3D12", "streamline", "source", "src", "docs", "doc", "mods", "mod",
            "redist", "third_party", "thirdparty", "licenses", "license",
            "__pycache__", "node_modules", ".git", "backup", "备份"
        };

        private static readonly string[] LayerSkipFileParts = new string[]
        {
            "update-from", "uninstall", "remove", "setup", "install",
            "nv-profile", "zip-logs", "crash", "report", "bootstrap", "vc_redist",
            "dxsetup", "readme", "license", "changelog", "optional", "defender",
            "exclusion", "runasadmin", "run-as-admin", "fixer", "gpufixer"
        };

        /// <summary>
        /// 通用兼容层扫描：不认项目名，只看目录结构。
        /// 先收整棵目录里的候选启动文件（脚本和 exe），按“位置浅、名字像入口”排序；
        /// 再扫文档/配置里的 F 键说明，作为这个层自带菜单和热键。
        /// </summary>
        private static LayerScanInfo ScanLayerGeneric(string topDir)
        {
            if (!Directory.Exists(topDir)) return null;
            List<string> files = new List<string>();
            CollectLayerEntryFiles(topDir, 0, files);
            if (files.Count == 0) return null;

            string topBest = "";
            int topScore = -1;
            for (int i = 0; i < files.Count; i++)
            {
                if (!IsDirectChild(topDir, files[i])) continue;
                int s = LayerEntryScore(topDir, files[i]);
                if (s > topScore) { topScore = s; topBest = files[i]; }
            }

            List<string> ranked = new List<string>(files);
            ranked.Sort(delegate(string a, string b)
            {
                int sa = LayerEntryScore(topDir, a);
                int sb = LayerEntryScore(topDir, b);
                if (sa != sb) return sb.CompareTo(sa);
                int da = PathDepth(topDir, a);
                int db = PathDepth(topDir, b);
                if (da != db) return da.CompareTo(db);
                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });

            string root = topBest.Length > 0 ? topDir : Path.GetDirectoryName(ranked[0]);
            LayerScanInfo info = new LayerScanInfo();
            info.Root = root;
            for (int i = 0; i < ranked.Count; i++)
            {
                string file = ranked[i];
                if (!IsUnder(root, file)) continue;
                string rel = RelativeTo(root, file);
                Dictionary<string, object> entry = new Dictionary<string, object>();
                entry["id"] = rel;
                entry["label"] = LayerEntryLabel(file);
                entry["file"] = rel;
                entry["amd"] = IsAmdEntryFile(file);
                info.Entries.Add(entry);
            }
            if (info.Entries.Count == 0) return null;
            info.Hotkeys = ScanLayerHotkeys(topDir);
            return info;
        }

        private static void CollectLayerEntryFiles(string dir, int depth, List<string> files)
        {
            if (depth > 4) return;
            try
            {
                string[] fs = Directory.GetFiles(dir);
                for (int i = 0; i < fs.Length; i++)
                {
                    if (IsLayerEntryCandidate(fs[i])) files.Add(fs[i]);
                }
                string[] subs = Directory.GetDirectories(dir);
                Array.Sort(subs, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < subs.Length; i++)
                {
                    string subName = Path.GetFileName(subs[i]);
                    if (subName.StartsWith(".")) continue;
                    if (IsLayerSkipDir(subName)) continue;
                    CollectLayerEntryFiles(subs[i], depth + 1, files);
                }
            }
            catch { }
        }

        private static bool IsLayerSkipDir(string name)
        {
            for (int i = 0; i < LayerSkipDirs.Length; i++)
                if (string.Equals(name, LayerSkipDirs[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsLayerEntryCandidate(string file)
        {
            string name = Path.GetFileName(file);
            string lower = name.ToLowerInvariant();
            string ext = Path.GetExtension(lower);
            if (ext != ".exe" && ext != ".cmd" && ext != ".bat") return false;
            if (lower.StartsWith(".")) return false;
            for (int i = 0; i < LayerSkipFileParts.Length; i++)
                if (lower.Contains(LayerSkipFileParts[i])) return false;
            return true;
        }

        private static int LayerEntryScore(string topDir, string file)
        {
            string name = Path.GetFileName(file).ToLowerInvariant();
            string ext = Path.GetExtension(name);
            string path = file.ToLowerInvariant();
            int depth = PathDepth(topDir, file);
            int score = depth == 0 ? 40 : (depth == 1 ? 20 : (depth == 2 ? 10 : 0));

            string folder = Path.GetFileName(topDir).ToLowerInvariant();
            string[] tokens = folder.Split(new char[] { '-', '_', ' ', '.' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                if (tokens[i].Length < 3) continue;
                if (!name.Contains(tokens[i])) continue;
                score += 45;
                break;
            }

            if (name == "series-x.cmd" || name == "series-s.cmd") score += 30;
            if (name == "series-x.cmd") score += 8;
            if (name.Contains("play") || name.Contains("launch") || name.Contains("start") ||
                name.Contains("run") || name.Contains("menu") || name.Contains("game") ||
                name.Contains("client")) score += 25;
            if (name.Contains("victory")) score -= 8;
            if (ext == ".cmd" || ext == ".bat" || ext == ".ps1") score += 20;
            else if (ext == ".exe") score += 12;
            if (name == "larp-nerr.exe" || name == "darner.exe") score += 20;
            if (path.Contains(@"\bin\larp.exe")) score += 5;
            return score;
        }

        private static int PathDepth(string root, string file)
        {
            try
            {
                string rel = RelativeTo(root, file);
                int n = 0;
                for (int i = 0; i < rel.Length; i++)
                    if (rel[i] == Path.DirectorySeparatorChar || rel[i] == Path.AltDirectorySeparatorChar) n++;
                return n;
            }
            catch { return 4; }
        }

        private static bool IsDirectChild(string root, string file)
        {
            return PathDepth(root, file) == 0;
        }

        private static bool IsUnder(string root, string file)
        {
            try
            {
                string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string fullFile = Path.GetFullPath(file);
                return fullFile.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static string RelativeTo(string root, string file)
        {
            try
            {
                string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
                string fullFile = Path.GetFullPath(file);
                if (fullFile.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    return fullFile.Substring(fullRoot.Length + 1);
            }
            catch { }
            return Path.GetFileName(file);
        }

        private static string LayerEntryLabel(string file)
        {
            string name = Path.GetFileName(file);
            string lower = name.ToLowerInvariant();
            if (lower == "series-x.cmd") return "Series X";
            if (lower == "series-s.cmd") return "Series S";
            if (lower == "play.cmd") return "菜单";
            if (lower == "launch.ps1") return "启动脚本";
            if (lower == "menu.ps1") return "菜单脚本";
            if (lower == "larp-nerr.exe") return "larp-nerr GUI";
            return name;
        }

        /// <summary>
        /// 从层目录里的 README、版本说明、配置和启动脚本里找 F 键说明。
        /// 只收带“菜单/设置/面板/监控/HUD/第一人称/按键”上下文的行，避免把无关的 F1 当热键。
        /// </summary>
        private static List<Dictionary<string, object>> ScanLayerHotkeys(string topDir)
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            List<string> files = new List<string>();
            CollectLayerTextFiles(topDir, 0, files);
            Regex rx = new Regex(@"\bF(?:[1-9]|1[0-2])\b", RegexOptions.IgnoreCase);
            for (int i = 0; i < files.Count; i++)
            {
                try
                {
                    FileInfo fi = new FileInfo(files[i]);
                    if (fi.Length > 1024 * 1024) continue;
                    string text = File.ReadAllText(files[i], Encoding.UTF8);
                    string[] lines = text.Replace("\r", "").Split('\n');
                    for (int j = 0; j < lines.Length; j++)
                    {
                        string line = lines[j].Trim();
                        if (line.Length == 0 || line.Length > 220) continue;
                        string lower = line.ToLowerInvariant();
                        // README 里「| 按键 | 作用 |」表格最准，先按表格逐行取键位和作用，再走关键词兜底。
                        if (TryReadHotkeyTableRow(line, list)) continue;
                        if (!HasHotkeyContext(lower)) continue;
                        MatchCollection ms = rx.Matches(line);
                        for (int k = 0; k < ms.Count; k++)
                        {
                            string key = ms[k].Value.ToUpperInvariant();
                            string label = HotkeyLabel(key, lower);
                            AddHotkey(list, key, label);
                        }
                    }
                }
                catch { }
            }
            return list;
        }

        private static void CollectLayerTextFiles(string dir, int depth, List<string> files)
        {
            if (depth > 4) return;
            try
            {
                string[] fs = Directory.GetFiles(dir);
                for (int i = 0; i < fs.Length; i++)
                {
                    string name = Path.GetFileName(fs[i]).ToLowerInvariant();
                    string ext = Path.GetExtension(name);
                    if (name == "readme" || name.StartsWith("readme.") ||
                        ext == ".txt" || ext == ".md" || ext == ".ini" || ext == ".cfg")
                        files.Add(fs[i]);
                }
                string[] subs = Directory.GetDirectories(dir);
                Array.Sort(subs, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < subs.Length; i++)
                {
                    string subName = Path.GetFileName(subs[i]);
                    if (subName.StartsWith(".")) continue;
                    if (IsLayerSkipDir(subName)) continue;
                    CollectLayerTextFiles(subs[i], depth + 1, files);
                }
            }
            catch { }
        }

        private static bool HasHotkeyContext(string lower)
        {
            string[] words = new string[]
            {
                "热键", "快捷键", "按键", "hotkey", "keybind", "key bind",
                "菜单", "设置", "面板", "监控", "性能", "hud", "overlay",
                "telemetry", "toggle", "open", "close", "first person",
                "第一人称", "camera", "相机", "map", "地图", "console",
                "控制台", "界面", "gui", "menu", "settings", "panel"
            };
            for (int i = 0; i < words.Length; i++)
                if (lower.Contains(words[i])) return true;
            return false;
        }

        private static string HotkeyLabel(string key, string lower)
        {
            bool hud = lower.Contains("hud") || lower.Contains("overlay") ||
                       lower.Contains("telemetry") || lower.Contains("监控") ||
                       lower.Contains("性能") || lower.Contains("面板") ||
                       lower.Contains("performance");
            bool first = lower.Contains("first person") || lower.Contains("第一人称") ||
                         lower.Contains("camera") || lower.Contains("相机");
            bool settings = lower.Contains("设置") || lower.Contains("settings") ||
                            lower.Contains("menu") || lower.Contains("菜单");
            if (key == "F1") return hud ? "HUD/监控" : "设置菜单";
            if (key == "F2" || key == "F9") return hud ? "HUD" : (settings ? "设置菜单" : "监控窗");
            if (key == "F3") return hud ? "性能面板" : (settings ? "设置菜单" : "");
            if (key == "F4") return (settings || lower.Contains("修改器") || lower.Contains("trainer")) ? "修改器菜单" : "";
            if (key == "F5") return lower.Contains("ray tracing") || lower.Contains("ray-tracing") ? "光线追踪" : "";
            if (key == "F6") return first ? "第一人称" : "";
            if (key == "F7") return first ? "第一人称" : "";
            if (key == "F8") return lower.Contains("bug") || lower.Contains("日志") || lower.Contains("log") ? "日志标记" : "";
            if (key == "F10") return "设置菜单";
            return "";
        }

        /// <summary>
        /// 读 README 里的键位表格：「| 按键 | 作用 |」。按键格可以有多个键、作用格用 "/" 分行，
        /// 键和作用数量一致时一一对应，否则这一行共用同一个作用。这样不用给每个项目写死标签。
        /// </summary>
        private static bool TryReadHotkeyTableRow(string line, List<Dictionary<string, object>> list)
        {
            string s = (line ?? "").Trim();
            if (s.Length < 5 || s[0] != '|') return false;
            if (Regex.IsMatch(s, @"^\|[\s:\-\|]+\|$")) return false;
            string[] cells = s.Trim('|').Split('|');
            if (cells.Length < 2) return false;
            string keyCell = cells[0].Trim();
            string actCell = cells[1].Trim();
            if (keyCell.Length == 0 || actCell.Length == 0) return false;

            List<string> allKeys = new List<string>();
            MatchCollection km = Regex.Matches(keyCell, @"\bF(?:[1-9]|1[0-2])\b", RegexOptions.IgnoreCase);
            for (int i = 0; i < km.Count; i++)
            {
                string k = km[i].Value.ToUpperInvariant();
                if (!allKeys.Contains(k)) allKeys.Add(k);
            }
            if (allKeys.Count == 0) return false;

            string action = Regex.Replace(actCell, @"\[([^\]]*)\]\([^)]*\)", "$1");
            action = action.Replace("`", "").Replace("**", "").Trim();
            string[] parts = action.Split(new string[] { " / " }, StringSplitOptions.RemoveEmptyEntries);
            // 按键格和作用格数量一致时按顺序一一对应，多键共用一个作用时整行同一个标签。
            bool paired = parts.Length == allKeys.Count && allKeys.Count > 1;

            bool added = false;
            for (int i = 0; i < allKeys.Count; i++)
            {
                string key = allKeys[i];
                string text = paired ? parts[i].Trim() : action;
                string label = HotkeyActionLabel(text);
                if (label.Length == 0) continue;
                AddHotkey(list, key, label);
                added = true;
            }
            return added;
        }

        private static string HotkeyActionLabel(string action)
        {
            string a = (action ?? "").Trim().ToLowerInvariant();
            if (a.Length == 0) return "";
            if (a.Contains("cheat menu")) return "作弊菜单";
            if (a.Contains("settings")) return "设置菜单";
            if (a.Contains("keybind")) return "键位";
            if (a.Contains("telemetry") || a.Contains("performance") || a.Contains("overlay")) return "性能监控";
            if (a.Contains("first-person") || a.Contains("first person")) return "第一人称";
            if (a.Contains("ghost")) return "幽灵观察";
            if (a.Contains("clean recording")) return "净屏录制";
            if (a.Contains("noclip")) return "穿墙";
            if (a.Contains("auto-center") || a.Contains("auto center")) return "镜头回正";
            if (a.Contains("mouse capture")) return "鼠标直采";
            if (a.Contains("hud")) return "HUD";
            if (a.Contains("map")) return "地图";
            if (a.Contains("menu")) return "菜单";
            return "";
        }

        private static void AddHotkey(List<Dictionary<string, object>> list, string key, string label)
        {
            if (label.Length == 0) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (!string.Equals(Convert.ToString(list[i]["key"]), key, StringComparison.OrdinalIgnoreCase)) continue;
                if (HotkeyRank(label) > HotkeyRank(Convert.ToString(list[i]["label"])))
                    list[i]["label"] = label;
                return;
            }
            Dictionary<string, object> item = new Dictionary<string, object>();
            item["key"] = key;
            item["label"] = label;
            list.Add(item);
        }

        private static int HotkeyRank(string label)
        {
            if (label == "HUD/监控") return 4;
            if (label == "性能面板") return 4;
            if (label == "修改器菜单") return 3;
            if (label == "第一人称") return 3;
            if (label == "设置菜单") return 2;
            if (label == "HUD") return 2;
            if (label == "监控窗") return 1;
            return label.Length > 0 ? 5 : 0;
        }

        private static string LayerBodyRoot(string dir)
        {
            LayerScanInfo scan = ScanLayerGeneric(dir);
            return scan != null ? scan.Root : dir;
        }

        /// <summary>
        /// 文件夹名只允许做一件事：当文件夹名末尾的版本段和实际版本格式一致，
        /// 并且实际版本更高（升级）时，只替换其中的数字；项目名、前缀、后缀和
        /// 其他文字一律不动。降级、同版本或格式不一致时，原样保留文件夹名。
        /// </summary>
        private static string FolderLabelFor(string name, string version, bool allowShapeChange = false)
        {
            if (string.IsNullOrEmpty(name)) return name;
            string actual = BaseVersion(CleanDisplayVersion(version));
            if (actual.Length == 0 || actual == "—") return name;

            Match m = VersionRx.Match(name);
            if (!m.Success) return name;
            if (!SameVersionShape(m.Value, actual) && !allowShapeChange) return name;
            // 只有升级才把文件夹名里的版本数字往上改；降级或同版本保持原名，
            // 因为磁盘上的文件夹本来就还是那个名字。
            if (CompareVersions(actual, m.Value) <= 0) return name;

            Match folderToken = VersionTokenRx.Match(m.Value);
            Match actualToken = VersionTokenRx.Match(actual);
            if (!folderToken.Success || !actualToken.Success) return name;

            string replacement = folderToken.Groups["v"].Value
                + actualToken.Groups["num"].Value
                + folderToken.Groups["suffix"].Value;
            return name.Substring(0, m.Index) + replacement + name.Substring(m.Index + m.Length);
        }

        private static bool SameVersionShape(string a, string b)
        {
            Match ma = VersionTokenRx.Match(a ?? "");
            Match mb = VersionTokenRx.Match(b ?? "");
            if (!ma.Success || !mb.Success) return false;

            bool va = ma.Groups["v"].Value.Length > 0;
            bool vb = mb.Groups["v"].Value.Length > 0;
            if (va != vb) return false;

            string[] na = ma.Groups["num"].Value.Split('.');
            string[] nb = mb.Groups["num"].Value.Split('.');
            if (na.Length != nb.Length) return false;
            for (int i = 0; i < na.Length; i++)
            {
                if (na[i].Length != nb[i].Length) return false;
            }
            return true;
        }

        /// <summary>
        /// 已装版本按“就近取”的顺序识别：
        /// 1. 包内明确的版本文件（version.txt / 版本.txt）；
        /// 2. 包内 BUILD 描述开头明确写出的 v 版本；
        /// 3. 启动器/兼容层 exe 的版本资源；
        /// 4. exe 文件名里的版本；
        /// 5. 最后才用文件夹/项目名里的版本；
        /// 6. 都没有就返回空，不造一个假版本号。
        /// </summary>
        private static string InstalledVersionFrom(string dir, string fallback)
        {
            string version = VersionFromVersionFiles(dir);
            if (version.Length > 0) return version;

            string exe = FindLayerExe(dir);
            if (exe.Length > 0)
            {
                version = VersionFromExeMetadata(exe);
                if (version.Length > 0) return version;

                version = VersionFrom(Path.GetFileName(exe));
                if (version.Length > 0 && version != "—" && !IsZeroVersion(version)) return version;
            }

            if (!string.IsNullOrEmpty(fallback) && fallback != "—" && !IsZeroVersion(fallback)) return fallback;
            return "";
        }

        private static string VersionFromVersionFiles(string dir)
        {
            string[] versionFiles = new string[] { "version.txt", "版本.txt" };
            for (int i = 0; i < versionFiles.Length; i++)
            {
                string line = ReadFirstLine(Path.Combine(dir, versionFiles[i]));
                if (line.Length == 0) continue;
                string v = VersionFromText(line, true);
                if (v.Length > 0) return v;
            }

            // BUILD 首行经常是长描述，里面会夹带别的版本号；
            // 这里只认明确带 v 的版本，避免把描述里的 1.1.8 之类当成包版本。
            string[] buildFiles = new string[] { "BUILD.txt", @"bin\BUILD.txt" };
            for (int i = 0; i < buildFiles.Length; i++)
            {
                string line = ReadFirstLine(Path.Combine(dir, buildFiles[i]));
                if (line.Length == 0) continue;
                string v = VersionFromText(line, false);
                if (v.Length == 0) v = VersionFromBuildLine(line);
                if (v.Length > 0) return v;
            }
            return "";
        }

        /// <summary>
        /// 有些发布包的 BUILD 首行写成“项目名 1.4, package …”，版本号没有 v 前缀。
        /// 只认“项目名 + 点分版本”这种明确格式，避免把 Built 日期或说明里的数字当成版本。
        /// </summary>
        private static string VersionFromBuildLine(string line)
        {
            string text = (line ?? "").Trim().TrimStart('\uFEFF');
            if (text.Length == 0) return "";
            Match m = Regex.Match(text, @"^\s*([A-Za-z][A-Za-z0-9._-]*(?:\s+[A-Za-z][A-Za-z0-9._-]*){0,2})\s+v?(\d+(?:\.\d+){1,3})(?=$|[\s,;])", RegexOptions.IgnoreCase);
            if (!m.Success) return "";
            string head = m.Groups[1].Value.Trim();
            if (Regex.IsMatch(head, @"(?i)^(built|build|packaged|compiled|generated|version)$")) return "";
            string v = "v" + m.Groups[2].Value;
            return IsZeroVersion(v) ? "" : v;
        }

        private static string VersionFromText(string text, bool allowBareVersion)
        {
            text = (text ?? "").Trim().TrimStart('\uFEFF');
            if (text.Length == 0) return "";
            Match m = Regex.Match(text, @"\bv\d+(?:\.\d+){1,3}(?:-rc(?:\.\d+)?(?:-test\d*)?|-[A-Za-z0-9]+)?\b", RegexOptions.IgnoreCase);
            if (!m.Success && allowBareVersion)
                m = Regex.Match(text, @"\b\d+(?:\.\d+){1,3}(?:-rc(?:\.\d+)?(?:-test\d*)?|-[A-Za-z0-9]+)?\b", RegexOptions.IgnoreCase);
            if (!m.Success) return "";
            string v = m.Value;
            if (IsZeroVersion(v)) return "";
            return v.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? v : "v" + v;
        }

        private static bool IsZeroVersion(string version)
        {
            string s = (version ?? "").Trim().TrimStart('v', 'V');
            string[] parts = s.Split('.');
            for (int i = 0; i < parts.Length; i++)
            {
                int n;
                if (int.TryParse(parts[i], out n) && n > 0) return false;
            }
            return parts.Length > 0;
        }

        private static string VersionFromExeMetadata(string exe)
        {
            try
            {
                FileVersionInfo vi = FileVersionInfo.GetVersionInfo(exe);
                string v = VersionFromText(vi.ProductVersion, true);
                if (v.Length == 0) v = VersionFromText(vi.FileVersion, true);
                return v;
            }
            catch { return ""; }
        }

        private static string VersionFrom(string name)
        {
            Match amdNum = Regex.Match(name, @"v?\d+(?:\.\d+){1,3}-amd\.\d+", RegexOptions.IgnoreCase);
            if (amdNum.Success)
                return amdNum.Value.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? amdNum.Value : "v" + amdNum.Value;
            Match m = VersionRx.Match(name);
            if (!m.Success)
            {
                string fv = FileVersion(name);
                if (fv.Length == 0) return "—";
                return fv.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? fv : "v" + fv;
            }
            string v = m.Value;
            if (v.EndsWith("-amd", StringComparison.OrdinalIgnoreCase)) v = v.Substring(0, v.Length - 4);
            if (v.EndsWith("-FULL", StringComparison.OrdinalIgnoreCase)) v = v.Substring(0, v.Length - 5);
            if (v.EndsWith("-UPDATE", StringComparison.OrdinalIgnoreCase)) v = v.Substring(0, v.Length - 7);
            return v.Length == 0 ? "—" : v;
        }

        private static string CleanDisplayVersion(string version)
        {
            string s = version ?? "";
            string[] suffixes = new string[] { "-windows", "-win64", "-x64", "-linux", "-znver2" };
            for (int i = 0; i < suffixes.Length; i++)
            {
                if (s.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(0, s.Length - suffixes[i].Length);
                    i = -1;
                }
            }
            return s;
        }

        private static string BaseVersion(string version)
        {
            string s = (version ?? "").Trim();
            s = Regex.Replace(s, @"^\s*AMD\s+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"[-_]amd(?:\.\d+)?$", "", RegexOptions.IgnoreCase);
            return s.Trim();
        }

        private static string DisplayVersionLabel(string version, bool isAmd, bool isArc = false)
        {
            string s = BaseVersion(CleanDisplayVersion(version));
            if (s.Length == 0 || s == "—") return "";
            if (isAmd) return "AMD " + s;
            if (isArc) return "ARC " + s;
            return s;
        }

        private static string DisplayUpdateLabel(UpdateInfo update, bool isAmd)
        {
            if (update == null) return "";
            string s = DisplayVersionLabel(update.Version, isAmd || update.Amd);
            if (update.Test && s.Length > 0) s += "（测试）";
            return s;
        }

        private static string BuildText(string dir, string fallback)
        {
            string[] files = new string[] { "BUILD.txt", "version.txt", "版本.txt", @"bin\BUILD.txt" };
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    string p = Path.Combine(dir, files[i]);
                    if (!File.Exists(p)) continue;
                    string s = ReadFirstLine(p);
                    if (s.Length > 0)
                    {
                        if (s.Length > 90) s = s.Substring(0, 90) + "…";
                        return s;
                    }
                }
                catch { }
            }
            return fallback;
        }

        private static string ReadFirstLine(string path)
        {
            try
            {
                if (!File.Exists(path)) return "";
                using (StreamReader sr = new StreamReader(path, Encoding.UTF8, true))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        line = line.Trim().TrimStart('\uFEFF');
                        if (line.Length > 0) return line;
                    }
                }
            }
            catch { }
            return "";
        }

        private static string ReadAllTextSafe(string path)
        {
            try
            {
                if (!File.Exists(path)) return "";
                return File.ReadAllText(path, Encoding.UTF8).TrimStart('\uFEFF');
            }
            catch { return ""; }
        }

        /// <summary>
        /// 精确 build：优先读版本文件，其次从 BUILD.txt 里抓 built 时间和 commit；
        /// 没有这些再退回 exe 文件版本，最后才用文件夹名里的版本。
        /// </summary>
        private static string BuildExact(string dir, string fallbackVersion)
        {
            string versionLine = ReadFirstLine(Path.Combine(dir, "version.txt"));
            if (versionLine.Length > 0) return CompactBuild(versionLine);

            string packageVersion = InstalledVersionFrom(dir, "");
            string buildLine = ReadFirstLine(Path.Combine(dir, "BUILD.txt"));
            string buildText = ReadAllTextSafe(Path.Combine(dir, "BUILD.txt"));
            if (buildText.Length == 0)
            {
                buildLine = ReadFirstLine(Path.Combine(dir, @"bin\BUILD.txt"));
                buildText = ReadAllTextSafe(Path.Combine(dir, @"bin\BUILD.txt"));
            }
            if (buildText.Length > 0)
            {
                Match commit = Regex.Match(buildText, @"(?:commit|checkout at commit)\s*[:=]?\s*([0-9a-fA-F]{7,40})", RegexOptions.IgnoreCase);
                Match date = Regex.Match(buildText, @"\bbuilt\s+(\d{4}-\d{2}-\d{2}(?:\s+\d{2}:\d{2}:\d{2})?)", RegexOptions.IgnoreCase);
                string commitText = commit.Success ? commit.Groups[1].Value.Substring(0, Math.Min(7, commit.Groups[1].Value.Length)) : "";
                string dateText = date.Success ? date.Groups[1].Value : "";
                if (dateText.Length > 0 || commitText.Length > 0)
                {
                    string detail = dateText.Length > 0 && commitText.Length > 0
                        ? dateText + " · " + commitText
                        : (dateText.Length > 0 ? dateText : "commit " + commitText);
                    return packageVersion.Length > 0 ? packageVersion + " · " + detail : detail;
                }
                string compact = CompactBuild(buildLine);
                if (compact.Length > 0 && compact.Length <= 60) return compact;
            }

            string localVersion = ReadFirstLine(Path.Combine(dir, "版本.txt"));
            if (localVersion.Length > 0) return CompactBuild(localVersion);

            string exe = FindLayerExe(dir);
            if (exe.Length > 0)
            {
                try
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(exe);
                    string v = string.IsNullOrEmpty(vi.ProductVersion) ? vi.FileVersion : vi.ProductVersion;
                    if (!string.IsNullOrEmpty(v) && !IsZeroVersion(v)) return "v" + v.TrimStart('v', 'V');
                }
                catch { }
            }

            return string.IsNullOrEmpty(fallbackVersion) ? "—" : fallbackVersion;
        }

        private static string CompactBuild(string text)
        {
            text = (text ?? "").Trim().TrimStart('\uFEFF');
            string[] prefixes = { "Darner ", "LARP ", "CNF-Larp-Nerr ", "CNF-Larp ", "DelusionFix ", "Gimzzy ", "Foxhound ", "ReVIctory " };
            for (int i = 0; i < prefixes.Length; i++)
            {
                if (text.StartsWith(prefixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    string rest = text.Substring(prefixes[i].Length).Trim();
                    if (rest.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = rest;
                    break;
                }
            }
            if (text.Length > 90) text = text.Substring(0, 90) + "…";
            return text;
        }

        private string ResolveLayer(string layer)
        {
            if (string.IsNullOrEmpty(layer)) return null;
            try
            {
                string root = Path.GetFullPath(victoryRoot).TrimEnd('\\') + "\\";
                string full = Path.GetFullPath(Path.Combine(victoryRoot, layer));
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
                if (Directory.Exists(full)) return full;
                if (File.Exists(full) && IsStandaloneExeFile(full)) return full;
                return null;
            }
            catch { return null; }
        }

        private void InstallUpdate(string layerId)
        {
            string dir = ResolveLayer(layerId);
            if (dir == null) { Toast("找不到这个兼容层目录。"); return; }
            if (File.Exists(dir)) { InstallFileUpdate(dir); return; }
            if (IsGameRunning()) { Toast("游戏或兼容层正在运行，先关闭游戏再更新。"); return; }

            string name = Path.GetFileName(dir);
            string family = FamilyFrom(name);
            string key = FamilyKeyOf(name);
            string folderVersion = VersionFrom(name);
            LayerScanInfo scan = ScanLayerGeneric(dir);
            string installedVersion = InstalledVersionFrom(scan != null ? scan.Root : dir, folderVersion);
            UpdateInfo info = FindUpdate(family, key, installedVersion, name);
            if (info == null) { Toast("本地仓库里没有比当前更高的版本。"); return; }

            string preflight = UpdatePreflightError(dir, info.PackagePath);
            if (preflight.Length > 0)
            {
                Boot.Trace("update preflight fail " + preflight);
                MessageBox.Show(preflight, "GTA6 启动器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string how = string.Equals(Path.GetExtension(info.PackagePath), ".exe", StringComparison.OrdinalIgnoreCase)
                && key != "darner"
                ? "做法是替换单文件启动程序；目录名只在原来是版本格式且这次升级时改数字，配置存档和缓存保留。"
                : "做法是解压覆盖：新包文件写进当前目录，options.ini、game-dir.txt、bindings.ini 和 data/cache 保留；目录名只在原来是版本格式且这次升级时改数字；配置存档和缓存保留。";
            string targetLabel = info.Version + (info.Test ? "（测试）" : "");
            DialogResult r = MessageBox.Show(
                "把 " + family + " 从 " + installedVersion + " 更新到 " + targetLabel + "？\r\n\r\n" + how,
                "GTA6 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            string package = info.PackagePath;
            string version = info.Version;
            Toast("正在更新 " + family + " 到 " + targetLabel + "…");
            Task.Run(delegate
            {
                string result;
                try { result = DoInstall(dir, family, key, version, package); }
                catch (Exception ex) { result = "更新失败：" + ex.Message; Boot.Trace("update fail " + ex); }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        Toast(result);
                        SendLayers(null);
                    }));
                }
                catch { }
            });
        }

        private void InstallFileUpdate(string file)
        {
            string name = Path.GetFileName(file);
            string lower = name.ToLowerInvariant();
            if (lower.Contains("setup") || lower.Contains("installer") || lower.Contains("install"))
            {
                Toast("这是安装器，不参与启动器的自动更新。");
                return;
            }
            if (IsGameRunning()) { Toast("游戏或兼容层正在运行，先关闭游戏再更新。"); return; }

            string family = FamilyFrom(name);
            string key = FamilyKeyOf(name);
            string version = VersionFrom(name);
            UpdateInfo info = FindUpdate(family, key, version, name, true);
            if (info == null) { Toast("本地仓库里没有比当前更高的版本。"); return; }
            if (!string.Equals(Path.GetExtension(info.PackagePath), ".exe", StringComparison.OrdinalIgnoreCase))
            {
                Toast("仓库里只有压缩包，单文件启动器需要单文件 exe 包才能直接替换。");
                return;
            }

            string targetLabel = info.Version + (info.Test ? "（测试）" : "");
            DialogResult r = MessageBox.Show(
                "把单文件启动器 " + family + " 从 " + version + " 更新到 " + targetLabel + "？\r\n\r\n"
                + "做法是替换 victory 根目录里的这个 exe；旧文件移入回收站。",
                "GTA6 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            string package = info.PackagePath;
            string targetVersion = info.Version;
            Toast("正在更新 " + family + " 到 " + targetLabel + "…");
            Task.Run(delegate
            {
                string result;
                try { result = DoInstallFile(file, family, key, targetVersion, package); }
                catch (Exception ex) { result = "更新失败：" + ex.Message; Boot.Trace("update file fail " + ex); }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        Toast(result);
                        SendLayers(null);
                    }));
                }
                catch { }
            });
        }

        private string DoInstallFile(string file, string family, string key, string version, string package)
        {
            if (!File.Exists(package) || !string.Equals(Path.GetExtension(package), ".exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("更新包不是可用的单文件 exe。");

            string oldName = Path.GetFileName(file);
            string newName = Path.GetFileName(package);
            string target = Path.Combine(victoryRoot, newName);
            string temp = Path.Combine(Path.GetTempPath(), "GTA6Launcher_file_" + Guid.NewGuid().ToString("N") + ".exe");
            File.Copy(package, temp, true);
            try
            {
                // 先把新包复制到临时位置，再回收旧文件，避免复制失败时把旧启动器弄丢。
                if (File.Exists(target)) RecycleFileSafe(target);
                if (File.Exists(file)) RecycleFileSafe(file);
                File.Copy(temp, target, true);
                try { File.Delete(temp); } catch { }
            }
            catch
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                throw;
            }

            if (string.Equals(ReadLastUsed(), oldName, StringComparison.OrdinalIgnoreCase))
                WriteLastUsed(newName);
            Boot.Trace("update file ok " + family + " " + version + " -> " + newName);
            return family + " 已更新到 " + version + "，旧单文件已移入回收站。";
        }

        private static void RecycleFileSafe(string path)
        {
            try { FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); }
            catch { try { File.Delete(path); } catch { } }
        }

        private string DoInstall(string dir, string family, string key, string version, string package)
        {
            string preflight = UpdatePreflightError(dir, package);
            if (preflight.Length > 0) throw new InvalidOperationException(preflight);

            string name = Path.GetFileName(dir);
            string installRoot = LayerBodyRoot(dir);
            // 不重建“项目名-版本”这种格式；只有原文件夹名里本来就有同格式的版本段，
            // 才替换版本数字，其他文字和顺序原样保留。识别不出就继续用原名。
            string targetName = FolderLabelFor(name, version, key == "dilih" || key == "revictory");
            string target = Path.Combine(victoryRoot, targetName);
            // 只更新当前这一份。目标版本目录已经存在时先停下来，绝不按同系列名称
            // 去清理其他稳定版或测试版，避免把用户保留的旧版本一起送进回收站。
            if (!string.Equals(name, targetName, StringComparison.OrdinalIgnoreCase) && Directory.Exists(target))
                throw new InvalidOperationException("目标版本文件夹已存在，未删除任何旧版本；请先确认要保留哪一份，再手动改名或移走其中一份。");
            string configTemp = Path.Combine(Path.GetTempPath(), "GTA6Launcher_cfg_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(configTemp);

            string[] configs = new string[] { "options.ini", "game-dir.txt", "bindings.ini", @"bin\options.ini", @"bin\bindings.ini" };
            for (int i = 0; i < configs.Length; i++)
            {
                string p = Path.Combine(installRoot, configs[i]);
                if (!File.Exists(p)) continue;
                string dest = Path.Combine(configTemp, configs[i]);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(p, dest, true);
            }

            if (key == "darner")
            {
                File.Copy(package, Path.Combine(installRoot, "darner.exe"), true);
                try { File.WriteAllText(Path.Combine(installRoot, "版本.txt"), version + Environment.NewLine, Encoding.UTF8); } catch { }
            }
            else if (string.Equals(Path.GetExtension(package), ".exe", StringComparison.OrdinalIgnoreCase))
            {
                // 单文件兼容层：目录里只能有一个启动 exe，替换掉旧的，不留重复程序。
                string[] oldExes = Directory.GetFiles(installRoot, "*.exe", System.IO.SearchOption.AllDirectories);
                if (oldExes.Length != 1)
                    throw new InvalidOperationException("这个兼容层目录里有多个 exe，不能自动判断该替换哪一个。");
                string oldExe = oldExes[0];
                string exeDir = Path.GetDirectoryName(oldExe);
                string newExe = Path.Combine(exeDir, Path.GetFileName(package));
                File.Copy(package, newExe, true);
                if (!string.Equals(oldExe, newExe, StringComparison.OrdinalIgnoreCase))
                {
                    try { FileSystem.DeleteFile(oldExe, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); }
                    catch { File.Delete(oldExe); }
                }
            }
            else
            {
                string staging = Path.Combine(Path.GetTempPath(), "GTA6Launcher_pkg_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(staging);
                try
                {
                    ZipFile.ExtractToDirectory(package, staging);
                    string root = FindPackageRoot(staging);
                    if (root == null) throw new InvalidOperationException("包内没有找到启动入口（bin\\launch.ps1 / darner.exe）。");
                    CopyDirectory(root, installRoot, true);
                }
                finally
                {
                    try { Directory.Delete(staging, true); } catch { }
                }
            }

            try { File.WriteAllText(Path.Combine(installRoot, "version.txt"), version + Environment.NewLine, Encoding.UTF8); } catch { }

            for (int i = 0; i < configs.Length; i++)
            {
                string saved = Path.Combine(configTemp, configs[i]);
                if (File.Exists(saved)) File.Copy(saved, Path.Combine(installRoot, configs[i]), true);
            }
            try { Directory.Delete(configTemp, true); } catch { }

            if (!string.Equals(name, targetName, StringComparison.OrdinalIgnoreCase))
            {
                if (Directory.Exists(target))
                    throw new InvalidOperationException("目标版本文件夹已存在，未删除任何旧版本；请先确认要保留哪一份，再手动改名或移走其中一份。");
                Directory.Move(dir, target);
            }

            string lastUsedBeforeUpdate = ReadLastUsed();
            if (string.Equals(lastUsedBeforeUpdate, name, StringComparison.OrdinalIgnoreCase))
                WriteLastUsed(targetName);

            Boot.Trace("update ok " + family + " " + version + " -> " + targetName);
            return family + " 已更新到 " + version + "，其他版本未动。";
        }


        private static string FindPackageRoot(string staging)
        {
            string best = null;
            int bestScore = 0;
            ScanPackageRoots(staging, 0, ref best, ref bestScore);
            return bestScore > 0 ? best : null;
        }

        private static void ScanPackageRoots(string dir, int depth, ref string best, ref int bestScore)
        {
            if (depth > 2 || !Directory.Exists(dir)) return;
            string name = Path.GetFileName(dir);
            if (!IsInternalPackageDir(name))
            {
                int score = PackageRootScore(dir);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = dir;
                }
            }
            string[] dirs = Directory.GetDirectories(dir);
            for (int i = 0; i < dirs.Length; i++)
            {
                string sub = Path.GetFileName(dirs[i]);
                if (sub.StartsWith(".") || IsInternalPackageDir(sub)) continue;
                ScanPackageRoots(dirs[i], depth + 1, ref best, ref bestScore);
            }
        }

        private static int PackageRootScore(string dir)
        {
            try
            {
                if (File.Exists(Path.Combine(dir, @"bin\launch.ps1"))) return 100;
                if (File.Exists(Path.Combine(dir, "launch.ps1"))) return 95;
                if (File.Exists(Path.Combine(dir, "darner.exe"))
                    || File.Exists(Path.Combine(dir, "larp-nerr.exe"))) return 90;
                if (File.Exists(Path.Combine(dir, "OceanDrive.exe"))
                    || File.Exists(Path.Combine(dir, "victory.exe"))
                    || File.Exists(Path.Combine(dir, "Vertex.exe"))) return 88;
                if (Directory.GetFiles(dir, "*.exe").Length > 0) return 70;
                string bin = Path.Combine(dir, "bin");
                if (Directory.Exists(bin) && Directory.GetFiles(bin, "*.exe").Length > 0) return 50;
                string[] scripts = Directory.GetFiles(dir, "*.cmd");
                for (int i = 0; i < scripts.Length; i++)
                {
                    string n = Path.GetFileName(scripts[i]).ToLowerInvariant();
                    if (n == "play.cmd" || n.StartsWith("series-")) return 40;
                }
            }
            catch { }
            return 0;
        }

        private static bool IsInternalPackageDir(string name)
        {
            string n = (name ?? "").Trim().ToLowerInvariant();
            return n == "bin" || n == "source" || n == "src" || n == "scripts"
                || n == "data" || n == "cache" || n == "docs" || n == "doc"
                || n == "licenses" || n == "license" || n == "third_party"
                || n == "thirdparty" || n == "node_modules" || n == "backup"
                || n == "备份" || n == "redist" || n == "runtime"
                || n == "lib" || n == "libs";
        }

        private static void CopyDirectory(string source, string target, bool overwrite)
        {
            Directory.CreateDirectory(target);
            string[] files = Directory.GetFiles(source);
            for (int i = 0; i < files.Length; i++)
            {
                string dest = Path.Combine(target, Path.GetFileName(files[i]));
                File.Copy(files[i], dest, overwrite);
            }
            string[] dirs = Directory.GetDirectories(source);
            for (int i = 0; i < dirs.Length; i++)
            {
                CopyDirectory(dirs[i], Path.Combine(target, Path.GetFileName(dirs[i])), overwrite);
            }
        }

        private static bool IsGameProcessName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name.Equals("game_scarlett_master", StringComparison.OrdinalIgnoreCase)) return true;
            if (name.Equals("darner", StringComparison.OrdinalIgnoreCase)) return true;
            // 不能把 gta6 当成游戏进程：启动器自己就叫 GTA6.exe，认它会让 IsGameRunning 永远为 true，
            // 更新时一直误报“游戏或兼容层正在运行”。
            if (name.Equals("larp", StringComparison.OrdinalIgnoreCase)) return true;
            // LARP 0.6.x 会按 CPU 自动切换到 larp-znver5.exe / larp-alderlake.exe 等，
            // 进程名不再是固定 larp.exe，统一按 larp- 前缀识别（larp-launcher 不是游戏进程）。
            if (name.StartsWith("larp-", StringComparison.OrdinalIgnoreCase)
                && !name.StartsWith("larp-launcher", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsGameRunning()
        {
            int selfPid = 0;
            try { selfPid = Process.GetCurrentProcess().Id; } catch { }
            Process[] ps = Process.GetProcesses();
            try
            {
                for (int i = 0; i < ps.Length; i++)
                {
                    try
                    {
                        if (selfPid != 0 && ps[i].Id == selfPid) continue;
                        if (IsGameProcessName(ps[i].ProcessName)) return true;
                    }
                    catch { }
                }
            }
            finally
            {
                for (int i = 0; i < ps.Length; i++) { try { ps[i].Dispose(); } catch { } }
            }
            return false;
        }

        private string UpdatePreflightError(string dir, string package)
        {
            if (!Directory.Exists(dir)) return "更新没有开始：兼容层目录不存在。";
            if (IsGameRunning()) return "更新没有开始：游戏或兼容层正在运行，请先关闭游戏。";
            if (string.IsNullOrEmpty(package) || !File.Exists(package)) return "更新没有开始：更新包不存在。";

            long expandedBytes = 0;
            try
            {
                if (string.Equals(Path.GetExtension(package), ".zip", StringComparison.OrdinalIgnoreCase))
                {
                    using (ZipArchive zip = ZipFile.OpenRead(package))
                    {
                        if (zip.Entries.Count == 0) return "更新没有开始：更新包是空包。";
                        for (int i = 0; i < zip.Entries.Count; i++)
                            expandedBytes += zip.Entries[i].Length;
                    }
                }
                else
                {
                    expandedBytes = new FileInfo(package).Length;
                }
            }
            catch
            {
                return "更新没有开始：更新包无法读取，可能已损坏。";
            }

            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(victoryRoot));
                DriveInfo drive = new DriveInfo(root);
                if (drive.AvailableFreeSpace < expandedBytes + 64L * 1024L * 1024L)
                    return "更新没有开始：D 盘空间不足，至少还需要 " +
                        ((expandedBytes + 64L * 1024L * 1024L) / (1024L * 1024L)) + " MB。";
            }
            catch { }

            string writeProbe = Path.Combine(dir, ".gta6_write_probe_" + Guid.NewGuid().ToString("N"));
            try
            {
                File.WriteAllText(writeProbe, "probe", Encoding.UTF8);
                File.Delete(writeProbe);
            }
            catch
            {
                try { if (File.Exists(writeProbe)) File.Delete(writeProbe); } catch { }
                return "更新没有开始：这个兼容层目录没有写入权限。";
            }

            string parentProbe = Path.Combine(victoryRoot, ".gta6_write_probe_" + Guid.NewGuid().ToString("N"));
            try
            {
                File.WriteAllText(parentProbe, "probe", Encoding.UTF8);
                File.Delete(parentProbe);
            }
            catch
            {
                try { if (File.Exists(parentProbe)) File.Delete(parentProbe); } catch { }
                return "更新没有开始：兼容层目录没有写入权限。";
            }

            // 目录改名探测：游戏、配置脚本、cmd/powershell 或杀软只要占着目录，
            // 这里就会失败，而且此时还没有覆盖任何文件。
            WaitForLayersScanIdle(3000);
            string probe = Path.Combine(Path.GetDirectoryName(dir), ".gta6_rename_probe_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.Move(dir, probe);
            }
            catch
            {
                return "更新没有开始：这个兼容层目录正被其他进程占用。请先关闭它的游戏、命令行、配置窗口，再重新更新。";
            }

            Exception restoreError = null;
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    Directory.Move(probe, dir);
                    restoreError = null;
                    break;
                }
                catch (Exception ex)
                {
                    restoreError = ex;
                    System.Threading.Thread.Sleep(200);
                }
            }
            if (restoreError != null)
                return "更新没有开始：目录占用检查后无法恢复原目录，请手动把 " + probe + " 改回 " + dir + "。";

            return "";
        }

        private void LaunchLayer(string layer, string entry, bool minimizeAfterLaunch, bool forceVisible)
        {
            string dir = ResolveLayer(layer);
            if (dir == null) { Toast("找不到这个兼容层目录，可能刚被移动或改名。"); return; }
            string name = Path.GetFileName(dir);
            Boot.Trace("launch " + name + " entry=" + entry);

            if (File.Exists(dir))
            {
                try
                {
                    StartVisible(dir, Path.GetDirectoryName(dir));
                    WriteLastUsed(name);
                    AfterLaunch(minimizeAfterLaunch);
                }
                catch (Exception ex)
                {
                    Boot.Trace("launch file fail " + ex);
                    Toast("启动失败：" + ex.Message);
                }
                return;
            }

            LayerScanInfo scan = ScanLayerGeneric(dir);
            if (scan == null) { Toast("这个层里没有扫到可启动的入口。"); return; }
            dir = scan.Root;

            try
            {
                Dictionary<string, object> picked = null;
                for (int i = 0; i < scan.Entries.Count; i++)
                {
                    if (string.Equals(Convert.ToString(scan.Entries[i]["id"]), entry, StringComparison.OrdinalIgnoreCase))
                    {
                        picked = scan.Entries[i];
                        break;
                    }
                }
                if (picked == null) picked = scan.Entries[0];

                string rel = Convert.ToString(picked["file"]);
                string full = Path.Combine(dir, rel);
                if (!File.Exists(full)) { Toast("这个启动入口不存在：" + rel); return; }

                string ext = Path.GetExtension(full).ToLowerInvariant();
                if (ext == ".exe")
                {
                    if (string.Equals(Path.GetFileName(full), "darner.exe", StringComparison.OrdinalIgnoreCase))
                        StartHiddenConsole(full, dir);
                    else
                        StartVisible(full, dir);
                }
                else if (ext == ".ps1")
                {
                    bool hidden = hideConsole && !forceVisible;
                    ProcessStartInfo ps = new ProcessStartInfo("powershell.exe");
                    ps.WorkingDirectory = dir;
                    ps.UseShellExecute = !hidden;
                    ps.CreateNoWindow = hidden;
                    ps.WindowStyle = hidden ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal;
                    ps.Arguments = "-NoProfile -ExecutionPolicy Bypass" +
                        (hidden ? " -WindowStyle Hidden" : "") +
                        " -File \"" + full + "\"";
                    Process.Start(ps);
                }
                else
                {
                    StartCmdFile(full, dir, forceVisible);
                }
                WriteLastUsed(name);
                AfterLaunch(minimizeAfterLaunch);
            }
            catch (Exception ex)
            {
                Boot.Trace("launch fail " + ex);
                Toast("启动失败：" + ex.Message);
            }
        }

        private void StartVisible(string exe, string workDir)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe);
            psi.WorkingDirectory = workDir;
            psi.UseShellExecute = true;
            Process.Start(psi);
        }

        private void StartMenu(string dir)
        {
            StartCmdFile(Path.Combine(dir, "play.cmd"), dir);
        }

        private void StartCmdFile(string cmdFile, string workDir, bool forceVisible = false)
        {
            if (!File.Exists(cmdFile)) { Toast("找不到这个启动脚本：" + cmdFile); return; }
            bool hidden = hideConsole && !forceVisible;
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe");
            psi.WorkingDirectory = workDir;
            if (hidden)
            {
                // 直接创建无控制台进程，避免“先弹一个最小化 CMD 再隐藏”的闪烁。
                // 脚本输出和 pause 都通过 <nul 丢弃，不留下占用目录的隐藏 cmd。
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
            }
            else
            {
                psi.UseShellExecute = true;
                psi.CreateNoWindow = false;
                psi.WindowStyle = ProcessWindowStyle.Normal;
            }
            // 隐藏窗口时把 stdin 接到 nul：脚本末尾的 pause 会立即读到 EOF 退出，
            // 不会留下一个看不见的 cmd 继续占着兼容层目录。
            psi.Arguments = "/c \"\"" + cmdFile + "\"\"" + (hidden ? " <nul" : "");
            Process p = Process.Start(psi);
            if (hidden && p != null)
            {
                lock (launchWatches)
                {
                    launchWatches.Add(new LaunchWatch
                    {
                        CmdPid = p.Id,
                        Started = DateTime.Now,
                        ConsoleHwnd = IntPtr.Zero
                    });
                }
            }
        }

        private static IntPtr WaitForConsoleWindow(Process p, int timeoutMs)
        {
            DateTime end = DateTime.Now.AddMilliseconds(timeoutMs);
            while (DateTime.Now < end)
            {
                try
                {
                    p.Refresh();
                    if (p.HasExited) return IntPtr.Zero;
                    IntPtr h = p.MainWindowHandle;
                    if (h != IntPtr.Zero) return h;
                }
                catch { return IntPtr.Zero; }
                System.Threading.Thread.Sleep(100);
            }
            try { return p.MainWindowHandle; } catch { return IntPtr.Zero; }
        }

        private void RevealHiddenConsoles()
        {
            lock (launchWatches)
            {
                for (int i = 0; i < launchWatches.Count; i++)
                {
                    LaunchWatch w = launchWatches[i];
                    if (!IsPidRunning(w.CmdPid)) continue;
                    IntPtr hwnd = w.ConsoleHwnd;
                    if (hwnd == IntPtr.Zero)
                    {
                        try
                        {
                            using (Process p = Process.GetProcessById(w.CmdPid))
                            {
                                p.Refresh();
                                hwnd = p.MainWindowHandle;
                            }
                        }
                        catch { }
                    }
                    if (hwnd != IntPtr.Zero)
                    {
                        ShowWindow(hwnd, 5);  // SW_SHOW
                        ShowWindow(hwnd, 9);  // SW_RESTORE
                    }
                }
            }
        }

        private void CheckLaunchWatches()
        {
            lock (launchWatches)
            {
                if (launchWatches.Count == 0) return;
                DateTime now = DateTime.Now;
                for (int i = launchWatches.Count - 1; i >= 0; i--)
                {
                    LaunchWatch w = launchWatches[i];
                    if (!IsPidRunning(w.CmdPid))
                    {
                        launchWatches.RemoveAt(i);
                        continue;
                    }
                    if (w.GamePid == 0)
                    {
                        int gid = FindGameStartedAfter(w.Started);
                        if (gid != 0) w.GamePid = gid;
                        else if ((now - w.Started).TotalMinutes > 10)
                        {
                            // 隐藏启动十分钟还没看到游戏，说明它不是正常游戏启动链，
                            // 不再保留这个隐藏 cmd，避免永久占着兼容层目录。
                            // 但动手前再确认一次：只要兼容层进程还活着（larp/darner），
                            // 就当成游戏在跑，绝不连带把它杀掉。
                            int still = FindGameStartedAfter(w.Started);
                            if (still != 0)
                            {
                                w.GamePid = still;
                                continue;
                            }
                            Boot.Trace("watch: no game process after 10 min, killing cmd tree pid " + w.CmdPid);
                            KillProcessTree(w.CmdPid);
                            launchWatches.RemoveAt(i);
                        }
                    }
                    else if (!IsPidRunning(w.GamePid))
                    {
                        // 游戏已经退出（正常退出、崩溃或被强关）。先给脚本几秒钟
                        // 自己收尾；如果它仍然卡着，再连带收掉 cmd 和它的子进程。
                        if (w.GameEndedAt == default(DateTime)) w.GameEndedAt = now;
                        else if ((now - w.GameEndedAt).TotalSeconds >= 4)
                        {
                            KillProcessTree(w.CmdPid);
                            launchWatches.RemoveAt(i);
                        }
                    }
                }
            }
        }

        private static bool IsPidRunning(int pid)
        {
            if (pid <= 0) return false;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                    return !p.HasExited;
            }
            catch { return false; }
        }

        private static int FindGameStartedAfter(DateTime started)
        {
            // 兼容层的游戏不一定以 game_scarlett_master 这个进程名出现：
            // LARP 系是把标题 exe 读进 larp.exe / larp-znver5.exe / larp-alderlake.exe 里跑，
            // Darner 是 darner.exe，所以只认固定名字会永远找不到游戏，十分钟后被当成“无效启动”杀掉。
            Process[] ps = Process.GetProcesses();
            try
            {
                for (int i = 0; i < ps.Length; i++)
                {
                    try
                    {
                        string pname = ps[i].ProcessName;
                        if (!IsGameProcessName(pname)) continue;
                        if (ps[i].StartTime >= started.AddSeconds(-2))
                        {
                            Boot.Trace("watch: game process " + pname + " pid " + ps[i].Id);
                            return ps[i].Id;
                        }
                    }
                    catch { }
                }
            }
            finally
            {
                for (int i = 0; i < ps.Length; i++) { try { ps[i].Dispose(); } catch { } }
            }
            return 0;
        }

        private static void KillProcessTree(int pid)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("taskkill.exe", "/PID " + pid + " /T /F");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
            }
            catch { }
        }

        private void StartHiddenConsole(string exe, string workDir)
        {
            if (!hideConsole)
            {
                StartVisible(exe, workDir);
                return;
            }
            ProcessStartInfo psi = new ProcessStartInfo(exe);
            psi.WorkingDirectory = workDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            Process p = new Process();
            p.StartInfo = psi;
            p.EnableRaisingEvents = true;
            p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (!string.IsNullOrEmpty(e.Data)) Boot.Trace("[darner] " + e.Data);
            };
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (!string.IsNullOrEmpty(e.Data)) Boot.Trace("[darner:err] " + e.Data);
            };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
        }

        private void OpenLayer(string layer)
        {
            string dir = ResolveLayer(layer);
            if (dir == null) { Toast("找不到这个兼容层目录。"); return; }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe");
                psi.UseShellExecute = true;
                psi.Arguments = File.Exists(dir) ? "/select,\"" + dir + "\"" : "\"" + dir + "\"";
                Process.Start(psi);
            }
            catch (Exception ex) { Toast("打开目录失败：" + ex.Message); }
        }

        private void OpenExternalUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) { Toast("地址是空的。"); return; }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(url.Trim());
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex) { Toast("打开浏览器失败：" + ex.Message); }
        }

        private void OpenLayersRoot()
        {
            try
            {
                if (!Directory.Exists(victoryRoot)) { Toast("找不到这个兼容层目录。"); return; }
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe");
                psi.UseShellExecute = true;
                psi.Arguments = "\"" + victoryRoot + "\"";
                Process.Start(psi);
            }
            catch (Exception ex) { Toast("打开目录失败：" + ex.Message); }
        }

        private void OpenTools()
        {
            try
            {
                if (!Directory.Exists(toolsRoot)) { Toast("还没有工具目录。"); return; }
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe");
                psi.UseShellExecute = true;
                psi.Arguments = "\"" + toolsRoot + "\"";
                Process.Start(psi);
            }
            catch (Exception ex) { Toast("打开工具目录失败：" + ex.Message); }
        }

        private void OpenToolPath(string raw)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(raw)) { Toast("工具路径是空的。"); return; }
                string full = Path.GetFullPath(raw);
                string root = Path.GetFullPath(toolsRoot).TrimEnd(Path.DirectorySeparatorChar);
                if (!full.Equals(root, StringComparison.OrdinalIgnoreCase)
                    && !full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    Toast("只能打开 victory\\工具 目录里的文件。");
                    return;
                }
                if (Directory.Exists(full))
                {
                    ProcessStartInfo psi = new ProcessStartInfo("explorer.exe");
                    psi.UseShellExecute = true;
                    psi.Arguments = "\"" + full + "\"";
                    Process.Start(psi);
                    return;
                }
                if (File.Exists(full))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(full);
                    psi.UseShellExecute = true;
                    psi.WorkingDirectory = Path.GetDirectoryName(full);
                    Process.Start(psi);
                    return;
                }
                Toast("工具文件不存在。");
            }
            catch (Exception ex) { Toast("打开工具失败：" + ex.Message); }
        }

        private void PickFolder(string kind)
        {
            bool isTools = string.Equals(kind, "tools", StringComparison.OrdinalIgnoreCase);
            bool isRepo = string.Equals(kind, "repo", StringComparison.OrdinalIgnoreCase);
            try
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.Description = isRepo
                        ? "选择本地仓库目录（存放各兼容层发布包的文件夹）"
                        : (isTools ? "选择工具目录（victory\\工具）" : "选择兼容层目录（victory）");
                    dlg.ShowNewFolderButton = true;
                    string current = isRepo ? repoRoot : (isTools ? toolsRoot : victoryRoot);
                    if (Directory.Exists(current)) dlg.SelectedPath = current;

                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    string selected = dlg.SelectedPath;
                    if (string.IsNullOrWhiteSpace(selected)) return;

                    if (isRepo)
                    {
                        repoRoot = selected;
                        SaveRepo();
                        ApplyRepoIntervalMode();
                        SendLayers("本地仓库已切换到 " + selected + "，正在重新比对。");
                        SendPaths();
                        return;
                    }

                    if (isTools)
                    {
                        toolsRoot = NormalizeToolsRoot(selected);
                    }
                    else
                    {
                        string oldVictory = victoryRoot;
                        victoryRoot = selected;
                        gameRoot = GameRootFromLayers(victoryRoot);
                        if (SamePath(toolsRoot, Path.Combine(oldVictory, "工具")))
                            toolsRoot = Path.Combine(victoryRoot, "工具");
                    }

                    SaveDirs();
                    ApplyIntervalMode();
                    SendLayers(isTools ? "工具目录已切换，正在重新扫描。" : "兼容层目录已切换，正在重新扫描。");
                    SendPaths();
                }
            }
            catch (Exception ex)
            {
                Toast("切换目录失败：" + ex.Message);
            }
        }

        private void SetInterval(int seconds)
        {
            if (seconds < 0) intervalSeconds = -1;
            else if (seconds == 0) intervalSeconds = 0;
            else intervalSeconds = Math.Max(5, Math.Min(3600, seconds));

            SaveInterval();
            ApplyIntervalMode();
            if (intervalSeconds < 0) Toast("后台监控已关闭。");
            else if (intervalSeconds == 0) Toast("检查频率已切换为实时检测。");
            else
            {
                string text = intervalSeconds >= 60
                    ? (intervalSeconds / 60) + " 分钟"
                    : intervalSeconds + " 秒";
                Toast("检查频率已改为每 " + text + " 一次。");
            }
            SendPaths();
        }

        private void SetRepoInterval(int seconds)
        {
            // 兼容旧消息：仓库监控现在不再单独调速，统一跟随后台监控。
            Toast("仓库监控已跟随后台监控，请在后台监控里调整扫描频率。");
            SendPaths();
        }

        private void ApplyRepoIntervalMode()
        {
            // 仓库监控已并到后台监控：不再单独按“仓库监控频率”起定时器。
            // 只有后台监控选“实时”时，才同时监听仓库目录。
            if (repoUpdateTimer != null) repoUpdateTimer.Stop();
            if (intervalSeconds == 0) StartRepoWatcher();
            else StopRepoWatcher();
        }

        private void StartRepoWatcher()
        {
            StopRepoWatcher();
            try { repoWatcher = CreateRepoWatcher(repoRoot); }
            catch (Exception ex) { Boot.Trace("repo watch start fail " + ex.Message); }
        }

        private FileSystemWatcher CreateRepoWatcher(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return null;
            FileSystemWatcher watcher = new FileSystemWatcher(path);
            watcher.IncludeSubdirectories = true;
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
            watcher.Created += delegate(object s, FileSystemEventArgs e) { if (RepoWatchRelevant(e.FullPath, path)) KickRepoWatch(); };
            watcher.Deleted += delegate(object s, FileSystemEventArgs e) { if (RepoWatchRelevant(e.FullPath, path)) KickRepoWatch(); };
            watcher.Renamed += delegate(object s, RenamedEventArgs e)
            {
                if (RepoWatchRelevant(e.FullPath, path) || RepoWatchRelevant(e.OldFullPath, path)) KickRepoWatch();
            };
            watcher.EnableRaisingEvents = true;
            return watcher;
        }

        private void StopRepoWatcher()
        {
            try { if (repoWatcher != null) { repoWatcher.EnableRaisingEvents = false; repoWatcher.Dispose(); } } catch { }
            repoWatcher = null;
        }

        private void KickRepoWatch()
        {
            // FileSystemWatcher 一次批量操作会连发大量事件；这里合并成一次 BeginInvoke，避免消息队列被灌满。
            if (System.Threading.Interlocked.Exchange(ref repoKickPending, 1) == 1) return;
            try
            {
                if (IsDisposed) { System.Threading.Interlocked.Exchange(ref repoKickPending, 0); return; }
                BeginInvoke(new Action(delegate
                {
                    System.Threading.Interlocked.Exchange(ref repoKickPending, 0);
                    if (intervalSeconds != 0 || repoDebounce == null) return;
                    repoDebounce.Stop();
                    repoDebounce.Start();
                }));
            }
            catch { System.Threading.Interlocked.Exchange(ref repoKickPending, 0); }
        }

        // FindUpdate 只列仓库根下一层和两层项目目录里的包文件；源码目录之类的深层变化不会影响比对结果。
        private static bool RepoWatchRelevant(string fullPath, string watchRoot)
        {
            try
            {
                string root = Path.GetFullPath(watchRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string full = Path.GetFullPath(fullPath ?? "");
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
                string[] parts = full.Substring(root.Length).Split(
                    new char[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                    StringSplitOptions.RemoveEmptyEntries);
                return parts.Length <= 3;
            }
            catch { return true; }
        }

        private void ApplyIntervalMode()
        {
            if (intervalSeconds < 0)
            {
                if (updateTimer != null) updateTimer.Stop();
                StopWatchers();
                StopRepoWatcher();
                return;
            }

            if (intervalSeconds == 0)
            {
                if (updateTimer != null) updateTimer.Stop();
                StartWatchers();
                StartRepoWatcher();
                return;
            }

            StopWatchers();
            StopRepoWatcher();
            if (updateTimer != null)
            {
                updateTimer.Stop();
                updateTimer.Interval = intervalSeconds * 1000;
                updateTimer.Start();
            }
        }

        private void StartWatchers()
        {
            StopWatchers();
            try
            {
                layersWatcher = CreateWatcher(victoryRoot, true);
                if (!SamePath(toolsRoot, victoryRoot))
                    toolsWatcher = CreateWatcher(toolsRoot, false);
            }
            catch (Exception ex)
            {
                Boot.Trace("watch start fail " + ex.Message);
            }
        }

        private FileSystemWatcher CreateWatcher(string path, bool layerFilter)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return null;
            FileSystemWatcher watcher = new FileSystemWatcher(path);
            watcher.IncludeSubdirectories = true;
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
            watcher.Created += delegate(object s, FileSystemEventArgs e) { if (!layerFilter || LayerWatchRelevant(e.FullPath, path)) KickWatch(); };
            watcher.Deleted += delegate(object s, FileSystemEventArgs e) { if (!layerFilter || LayerWatchRelevant(e.FullPath, path)) KickWatch(); };
            watcher.Renamed += delegate(object s, RenamedEventArgs e)
            {
                if (!layerFilter || LayerWatchRelevant(e.FullPath, path) || LayerWatchRelevant(e.OldFullPath, path)) KickWatch();
            };
            watcher.EnableRaisingEvents = true;
            return watcher;
        }

        // 扫描只看 victory 根目录和每个层的浅层文件（跳过 cache/data/logs/mods 等 LayerSkipDirs，最多 4 层子目录）。
        // 游戏运行时往这些被跳过目录里写日志/缓存很频繁，这些变化不会改变扫描结果，直接忽略，避免反复重扫。
        private static bool LayerWatchRelevant(string fullPath, string watchRoot)
        {
            try
            {
                string root = Path.GetFullPath(watchRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string full = Path.GetFullPath(fullPath ?? "");
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
                string[] parts = full.Substring(root.Length).Split(
                    new char[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                    StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length <= 1) return true;
                if (string.Equals(parts[0], "备份", StringComparison.OrdinalIgnoreCase)) return false;
                if (parts.Length > 6) return false;
                for (int i = 1; i < parts.Length; i++)
                {
                    if (IsLayerSkipDir(parts[i])) return false;
                }
                return true;
            }
            catch { return true; }
        }

        private void StopWatchers()
        {
            try { if (layersWatcher != null) { layersWatcher.EnableRaisingEvents = false; layersWatcher.Dispose(); } } catch { }
            try { if (toolsWatcher != null) { toolsWatcher.EnableRaisingEvents = false; toolsWatcher.Dispose(); } } catch { }
            layersWatcher = null;
            toolsWatcher = null;
        }

        private void KickWatch()
        {
            // FileSystemWatcher 一次批量操作会连发大量事件；这里合并成一次 BeginInvoke，避免消息队列被灌满。
            if (System.Threading.Interlocked.Exchange(ref watchKickPending, 1) == 1) return;
            try
            {
                if (IsDisposed) { System.Threading.Interlocked.Exchange(ref watchKickPending, 0); return; }
                BeginInvoke(new Action(delegate
                {
                    System.Threading.Interlocked.Exchange(ref watchKickPending, 0);
                    if (intervalSeconds != 0 || watchDebounce == null) return;
                    watchDebounce.Stop();
                    watchDebounce.Start();
                }));
            }
            catch { System.Threading.Interlocked.Exchange(ref watchKickPending, 0); }
        }

        private void InitTrayIcon()
        {
            try
            {
                if (trayIcon != null) return;
                trayIcon = new NotifyIcon();
                trayIcon.Icon = Icon ?? SystemIcons.Application;
                trayIcon.Text = uiLang == "en" ? "GTA6 Launcher" : "GTA6 启动器";
                ContextMenuStrip menu = new ContextMenuStrip();
                menu.Items.Add(uiLang == "en" ? "Show launcher" : "显示启动器", null, delegate { RestoreFromTray(); });
                menu.Items.Add(uiLang == "en" ? "Exit" : "退出", null, delegate { CloseFromTray(); });
                trayIcon.ContextMenuStrip = menu;
                trayIcon.DoubleClick += delegate { RestoreFromTray(); };
                trayIcon.Visible = false;
            }
            catch { trayIcon = null; }
        }

        private void AfterLaunch(bool minimizeAfterLaunch)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (minimizeAfterLaunch)
                    {
                        HideToTray();
                        return;
                    }
                    if (!Visible) Show();
                    ShowInTaskbar = true;
                    WindowState = FormWindowState.Minimized;
                }));
            }
            catch { }
        }

        private void HideToTray()
        {
            try
            {
                if (trayIcon == null) InitTrayIcon();
                if (trayIcon == null)
                {
                    WindowState = FormWindowState.Minimized;
                    return;
                }
                trayRestoreState = WindowState == FormWindowState.Minimized
                    ? FormWindowState.Normal : WindowState;
                trayIcon.Visible = true;
                ShowInTaskbar = false;
                Hide();
                if (!trayHintShown)
                {
                    trayHintShown = true;
                    try
                    {
                        trayIcon.ShowBalloonTip(2200,
                            uiLang == "en" ? "GTA6 Launcher" : "GTA6 启动器",
                            uiLang == "en" ? "Game launched. Double-click the tray icon to reopen the launcher."
                                           : "游戏已启动。双击托盘图标可重新打开启动器。",
                            ToolTipIcon.Info);
                    }
                    catch { }
                }
            }
            catch
            {
                try { WindowState = FormWindowState.Minimized; } catch { }
            }
        }

        private void RestoreFromTray()
        {
            try
            {
                if (trayIcon != null) trayIcon.Visible = false;
                ShowInTaskbar = true;
                Show();
                WindowState = trayRestoreState == FormWindowState.Minimized
                    ? FormWindowState.Normal : trayRestoreState;
                Activate();
                BringToFront();
            }
            catch { }
        }

        private void CloseFromTray()
        {
            forceExit = true;
            try
            {
                if (trayIcon != null)
                {
                    trayIcon.Visible = false;
                    trayIcon.Dispose();
                    trayIcon = null;
                }
            }
            catch { }
            Close();
        }

        private void CloseSoon()
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    Close();
                }));
            }
            catch { }
        }

        private void DragWindow()
        {
            try
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0); // WM_NCLBUTTONDOWN, HTCAPTION
            }
            catch { }
        }

        private static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private static string NormalizeToolsRoot(string path)
        {
            try
            {
                string full = Path.GetFullPath((path ?? "").Trim());
                string trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string name = Path.GetFileName(trimmed);
                // 用户选中“01-启动器可安装 / 02-必须手动打开 / 03-外部工具”时，工具库根应是它们的父目录“工具”。
                if (Regex.IsMatch(name ?? "", @"^\s*0?[123]\s*[-_ ]"))
                {
                    string parent = Path.GetDirectoryName(trimmed);
                    if (!string.IsNullOrEmpty(parent) && SamePath(Path.GetFileName(parent), "工具"))
                        return parent;
                }
                return full;
            }
            catch { return path ?? ""; }
        }

        private static string ReadResource(string name)
        {
            using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (st == null) throw new InvalidOperationException("缺少资源：" + name);
                using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
        }
    }
}

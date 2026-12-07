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
        [STAThread]
        private static void Main()
        {
            Boot.Init();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
        }
    }

    internal sealed class LauncherForm : Form
    {
        private string gameRoot;
        private string victoryRoot;
        private string toolsRoot;
        private readonly string windowFile;
        private readonly string sizeFile;
        private readonly string dirsFile;
        private readonly string intervalFile;
        private readonly string repoFile;
        private readonly string repoIntervalFile;
        private readonly string langFile;
        private readonly string settingsFile;
        private readonly string backgroundFile;
        private readonly string backgroundRoot;
        private string repoRoot;
        private int pctW = 61;
        private int pctH = 65;
        private int intervalSeconds = 30;
        private int repoIntervalSeconds = 30;
        private string uiLang = "zh";
        private const double DefaultBackgroundLuma = 0.10;
        private bool closeToTray = true;
        private bool restoreSize = true;
        private bool hideConsole = true;
        private bool desktopNotice = true;
        private bool showVersion = true;
        private bool minimizeAfterLaunch = false;
        private bool redDot = true;
        private string barTheme = "default";
        private bool forceExit;
        private bool backgroundHostReady;
        private FileSystemWatcher layersWatcher;
        private FileSystemWatcher toolsWatcher;
        private FileSystemWatcher repoWatcher;
        private System.Windows.Forms.Timer watchDebounce;
        private System.Windows.Forms.Timer repoDebounce;
        private const string LauncherVersion = "1.4";
        private const string LauncherManifestUrl = "https://raw.githubusercontent.com/forwardvday/Launcher/main/latest.json";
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
        private string lastUpdateSignature = "";
        private string defaultLayer;
        private System.Windows.Forms.Timer updateTimer;
        private System.Windows.Forms.Timer repoUpdateTimer;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();

        private static readonly Regex VersionRx = new Regex(
            @"(v?\d{4}\.\d{1,2}\.\d{1,2}(?:\.\d+)?(?:-[A-Za-z0-9]+)?|v?\d+(?:\.\d+){1,3}(?:-[A-Za-z0-9]+)?)$",
            RegexOptions.IgnoreCase);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        public LauncherForm()
        {
            gameRoot = "";
            victoryRoot = "";
            toolsRoot = "";
            windowFile = Path.Combine(Boot.DataDir, "window.txt");
            sizeFile = Path.Combine(Boot.DataDir, "size.txt");
            dirsFile = Path.Combine(Boot.DataDir, "dirs.txt");
            intervalFile = Path.Combine(Boot.DataDir, "interval.txt");
            repoFile = Path.Combine(Boot.DataDir, "repo.txt");
            repoIntervalFile = Path.Combine(Boot.DataDir, "repointerval.txt");
            langFile = Path.Combine(Boot.DataDir, "lang.txt");
            settingsFile = Path.Combine(Boot.DataDir, "settings.txt");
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

            Text = uiLang == "en" ? "GTA6 Launcher" : "GTA6 启动器";
            BackColor = Color.FromArgb(7, 7, 12);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            MinimumSize = new Size(980, 620);
            MaximizeBox = false;
            KeyPreview = true;

            LoadWindowSize();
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
                SyncPercentFromWindow();
                SaveWindowSize();
                SendWindowSize();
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
                SaveWindowSize();
                try { if (updateTimer != null) updateTimer.Stop(); } catch { }
                try { if (repoUpdateTimer != null) repoUpdateTimer.Stop(); } catch { }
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
            pctW = 61;
            pctH = 65;

            // size.txt 保存默认窗口比例；window.txt 保存上次退出时的实际大小。
            try
            {
                if (File.Exists(sizeFile))
                {
                    string[] p = File.ReadAllText(sizeFile).Split('x');
                    int w, h;
                    if (p.Length == 2 && int.TryParse(p[0], out w) && int.TryParse(p[1], out h))
                    {
                        pctW = Math.Max(40, Math.Min(100, w));
                        pctH = Math.Max(40, Math.Min(100, h));
                    }
                }
            }
            catch { }

            Width = Math.Max(980, (int)(wa.Width * pctW / 100.0));
            Height = Math.Max(620, (int)(wa.Height * pctH / 100.0));

            if (restoreSize)
            {
                try
                {
                    if (File.Exists(windowFile))
                    {
                        string[] p = File.ReadAllText(windowFile).Split('x');
                        int w, h;
                        if (p.Length == 2 && int.TryParse(p[0], out w) && int.TryParse(p[1], out h)
                            && w >= 980 && h >= 620 && w <= wa.Width + 40 && h <= wa.Height + 40)
                        {
                            Width = w;
                            Height = h;
                            pctW = Math.Max(40, Math.Min(100, (int)Math.Round(w * 100.0 / wa.Width)));
                            pctH = Math.Max(40, Math.Min(100, (int)Math.Round(h * 100.0 / wa.Height)));
                        }
                    }
                }
                catch { }
            }

            Left = wa.Left + (wa.Width - Width) / 2;
            Top = wa.Top + (wa.Height - Height) / 2;
        }

        private void SaveWindowSize()
        {
            try
            {
                Directory.CreateDirectory(Boot.DataDir);
                File.WriteAllText(windowFile, Width + "x" + Height, Encoding.UTF8);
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
                if (tools.Length > 0) toolsRoot = tools;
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
                    "barTheme=" + barTheme + "\r\n",
                    Encoding.UTF8);
            }
            catch { }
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
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
            }
            catch { }
        }

        private void ApplyWindowPercent(int w, int h)
        {
            pctW = Math.Max(40, Math.Min(100, w));
            pctH = Math.Max(40, Math.Min(100, h));
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            Width = Math.Max(980, (int)(wa.Width * pctW / 100.0));
            Height = Math.Max(620, (int)(wa.Height * pctH / 100.0));
            Left = wa.Left + (wa.Width - Width) / 2;
            Top = wa.Top + (wa.Height - Height) / 2;
            try
            {
                Directory.CreateDirectory(Boot.DataDir);
                File.WriteAllText(sizeFile, pctW + "x" + pctH, Encoding.UTF8);
            }
            catch { }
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
            Task.Delay(120).ContinueWith(delegate { try { BeginInvoke(new Action(delegate { SendLayers(null); SendWindowSize(); SendPaths(); SendSettings(); SendLauncherVersion(); SendBackground("init"); })); } catch { } });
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
                    LaunchLayer(layer, entry, minimizeAfterLaunch);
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
                if (cmd == "pickFolder")
                {
                    PickFolder(msg.ContainsKey("kind") ? Convert.ToString(msg["kind"]) : "");
                    return;
                }
                if (cmd == "pickBackground") { PickBackground(); return; }
                if (cmd == "resetBackground") { ResetBackground(); return; }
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
            try
            {
                List<Dictionary<string, object>> list = ScanLayers();
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["cmd"] = "layers";
                msg["list"] = list;
                msg["tools"] = ScanToolFolder();
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
                if (!string.IsNullOrEmpty(toast)) Toast(toast);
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
                if (updates > 0 && signature != lastUpdateSignature)
                {
                    lastUpdateSignature = signature;
                    Toast("仓库里有 " + updates + " 个新版：" + updateNames + "，请自行替换版本目录。");
                }
                if (updates == 0) lastUpdateSignature = "";
                Boot.Trace("layers " + list.Count + " default=" + (defaultLayer == null ? "" : defaultLayer));
            }
            catch (Exception ex)
            {
                Boot.Trace("send layers fail " + ex);
            }
        }

        private void Toast(string text)
        {
            try
            {
                if (!webReady) return;
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["cmd"] = "toast";
                msg["text"] = text;
                web.CoreWebView2.PostWebMessageAsJson(json.Serialize(msg));
            }
            catch { }
        }

        private string ReadDefault()
        {
            if (string.IsNullOrEmpty(victoryRoot)) return "";
            try
            {
                string p = Path.Combine(victoryRoot, "default-layer.txt");
                if (File.Exists(p))
                {
                    string s = File.ReadAllText(p).Trim();
                    if (s.Length > 0) return s;
                }
            }
            catch { }
            return "";
        }

        private List<Dictionary<string, object>> ScanLayers()
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            defaultLayer = ReadDefault();
            if (!Directory.Exists(victoryRoot)) { defaultLayer = ""; return list; }

            string[] dirs = Directory.GetDirectories(victoryRoot);
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i];
                string name = Path.GetFileName(dir);
                if (string.Equals(name, "工具", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(name, "备份", StringComparison.OrdinalIgnoreCase)) continue;
                if (!HasLayerEntry(LayerBodyRoot(dir))) continue;

                Dictionary<string, object> layer = BuildLayer(dir, name);
                if (layer != null) list.Add(layer);
            }

            // 不再按同一家只留最新版。用户选择哪个目录，就把目录里扫到的每一项都列出来；
            // 精确 build 相同的重复目录也保留，由用户自己判断要保留哪一份。
            list.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
            {
                int oa = FamilyOrder(Convert.ToString(a["family"]));
                int ob = FamilyOrder(Convert.ToString(b["family"]));
                if (oa != ob) return oa.CompareTo(ob);
                int c = string.Compare(Convert.ToString(b["version"]), Convert.ToString(a["version"]),
                    StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return string.Compare(Convert.ToString(a["folder"]), Convert.ToString(b["folder"]),
                    StringComparison.OrdinalIgnoreCase);
            });

            bool seenDefault = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (Convert.ToBoolean(list[i]["isDefault"])) seenDefault = true;
            }
            if (!seenDefault && list.Count > 0)
            {
                list[0]["isDefault"] = true;
                defaultLayer = Convert.ToString(list[0]["id"]);
            }
            if (list.Count == 0) defaultLayer = "";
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

        private Dictionary<string, object> BuildLayer(string dir, string name)
        {
            string family = FamilyFrom(name);
            string version = VersionFrom(name);
            string key = FamilyKeyOf(name);
            bool isAmd = key == "larp-amd";
            dir = LayerBodyRoot(dir);

            List<Dictionary<string, object>> entries = new List<Dictionary<string, object>>();
            string genericExe = FindLayerExe(dir);
            if (File.Exists(Path.Combine(dir, "larp-nerr.exe")))
                entries.Add(Entry("gui", "larp-nerr.exe", "larp-nerr.exe"));
            if (File.Exists(Path.Combine(dir, "series-x.cmd")))
                entries.Add(Entry("x", "Series X", "series-x.cmd"));
            if (File.Exists(Path.Combine(dir, "series-s.cmd")))
                entries.Add(Entry("s", "Series S", "series-s.cmd"));
            if (File.Exists(Path.Combine(dir, "darner.exe")))
                entries.Add(Entry("console", "darner.exe", "darner.exe"));
            if (File.Exists(Path.Combine(dir, "play.cmd")))
                entries.Add(Entry("menu", "菜单", "play.cmd"));
            if (entries.Count == 0 && genericExe.Length > 0)
                entries.Add(Entry("exe", Path.GetFileName(genericExe), Path.GetFileName(genericExe)));
            if (entries.Count == 0) return null;

            bool isDarner = key == "darner";
            Dictionary<string, object> layer = new Dictionary<string, object>();
            layer["id"] = name;
            layer["folder"] = name;
            layer["family"] = family;
            layer["familyKey"] = key;
            layer["badge"] = Badge(family);
            layer["smallBadge"] = family.StartsWith("CNF") || family == "DelusionFix";
            layer["version"] = isAmd
                ? (version.IndexOf("-amd", StringComparison.OrdinalIgnoreCase) >= 0 ? version : "AMD " + version)
                : version;
            layer["exactVersion"] = BuildExact(dir, version);
            layer["desc"] = Desc(key);
            layer["tag"] = Tag(key);
            layer["status"] = isDarner ? "测试" : "就绪";
            layer["statusKey"] = isDarner ? "test" : "ready";
            layer["accent"] = Accent(key);
            layer["build"] = BuildExact(dir, version);
            layer["buildDetail"] = BuildText(dir, name);
            layer["size"] = "—";
            layer["hotkeys"] = Hotkeys(key);
            layer["tools"] = Tools(key);
            layer["note"] = "扫描自 " + LayerRootName() + "\\" + name + "；启动器只负责选层、写默认层和隐藏命令行。";
            layer["entry"] = Convert.ToString(entries[0]["id"]);
            layer["entries"] = entries;
            layer["isDefault"] = string.Equals(name, defaultLayer, StringComparison.OrdinalIgnoreCase);

            UpdateInfo update = FindUpdate(key, version);
            layer["updateAvailable"] = update != null;
            layer["latestVersion"] = update != null ? (isAmd ? "AMD " + update.Version : update.Version) : (isAmd ? "AMD " + version : version);
            layer["latestPackage"] = update != null ? update.PackagePath : "";
            layer["updateNote"] = update != null ? "本地源码仓库已有 " + (isAmd ? "AMD " + update.Version : update.Version) : "";
            return layer;
        }

        private sealed class UpdateInfo
        {
            public string Version;
            public string PackagePath;
            public string FamilyKey;
        }

        private UpdateInfo FindUpdate(string key, string installedVersion)
        {
            string dir = RepoDir(key);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            string compareInstalled = installedVersion;
            // CNF-Larp 的目录名 v2.0 是整合包编号，实际 build 是 2026.12.05.11.18。
            if (key == "cnf" && string.Equals(installedVersion, "v2.0", StringComparison.OrdinalIgnoreCase))
                compareInstalled = "v2026.12.05.11.18";

            UpdateInfo best = null;
            string[] files = Directory.GetFiles(dir);
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileName(files[i]);
                if (!IsPackageFor(key, name)) continue;
                string v = FileVersion(name);
                if (v.Length == 0) continue;
                if (CompareVersions(v, compareInstalled) <= 0) continue;
                if (best == null || CompareVersions(v, best.Version) > 0)
                {
                    best = new UpdateInfo();
                    best.Version = v;
                    best.PackagePath = files[i];
                    best.FamilyKey = key;
                }
            }
            return best;
        }

        private string RepoDir(string key)
        {
            string root = (repoRoot ?? "").Trim();
            if (root.Length == 0) return "";
            if (key == "larp") return Path.Combine(root, "LARP");
            if (key == "larp-amd") return Path.Combine(root, "LARP");
            if (key == "larp-linux") return Path.Combine(root, "LARP");
            if (key == "cnf") return Path.Combine(root, "CNF-Larp");
            if (key == "nerr") return Path.Combine(root, "CNF-Larp-Nerr");
            if (key == "darner") return Path.Combine(root, "Darner");
            if (key == "delusion") return Path.Combine(root, "DelusionFix");
            if (key == "gimzzy") return Path.Combine(root, "Gimzzy");
            return "";
        }

        private static bool IsPackageFor(string key, string name)
        {
            if (key == "larp")
                return name.StartsWith("LARP-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith("-FULL.zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("-amd-", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("-linux-", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "larp-amd")
                return name.StartsWith("LARP-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith("-FULL.zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("-amd-", StringComparison.OrdinalIgnoreCase) >= 0
                    && name.IndexOf("-linux-", StringComparison.OrdinalIgnoreCase) < 0;
            if (key == "larp-linux")
                return name.StartsWith("LARP-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && name.IndexOf("-linux", StringComparison.OrdinalIgnoreCase) >= 0
                    && name.IndexOf("-amd-", StringComparison.OrdinalIgnoreCase) < 0;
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
            return false;
        }

        private static readonly Regex FileVersionRx = new Regex(
            @"(v?\d{4}\.\d{1,2}\.\d{1,2}(?:\.\d+)?(?:-test)?|v?\d+\.\d+(?:\.\d+)?(?:-test)?)",
            RegexOptions.IgnoreCase);

        private static string FileVersion(string name)
        {
            Match m = FileVersionRx.Match(name);
            return m.Success ? m.Value : "";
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
            string[] pa = a.Split(new char[] { '.', '-' }, StringSplitOptions.RemoveEmptyEntries);
            string[] pb = b.Split(new char[] { '.', '-' }, StringSplitOptions.RemoveEmptyEntries);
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

        private void CheckUpdates()
        {
            List<Dictionary<string, object>> list = ScanLayers();
            int n = 0;
            string names = "";
            for (int i = 0; i < list.Count; i++)
            {
                if (Convert.ToBoolean(list[i]["updateAvailable"]))
                {
                    n++;
                    if (names.Length > 0) names += "、";
                    names += Convert.ToString(list[i]["family"]) + " " + Convert.ToString(list[i]["latestVersion"]);
                }
            }
            SendLayers(null);
            if (n > 0) Toast("仓库里有 " + n + " 个新版：" + names + "，请自行替换版本目录后重扫。");
            else Toast("已是最新：仓库里没有比已装版本更高的包。");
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
            if (key == "darner" || key == "revictory") return list;
            if (key == "foxhound") { list.Add(Key("F1", "设置菜单")); return list; }
            list.Add(Key("F9", "监控窗"));
            list.Add(Key("F10", "设置菜单"));
            if (key == "larp" || key == "larp-amd" || key == "larp-linux") list.Add(Key("F7", "第一人称"));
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
            if (key == "larp" || key == "larp-amd" || key == "larp-linux") { t.Add("worldsmith"); t.Add("dlc"); t.Add("hdr"); return t; }
            if (key == "cnf") { t.Add("worldsmith"); t.Add("swap"); t.Add("dlc"); return t; }
            if (key == "nerr") { t.Add("worldsmith"); t.Add("swap"); t.Add("dlc"); t.Add("hdr"); return t; }
            if (key == "delusion") { t.Add("worldsmith"); t.Add("dlc"); t.Add("hdr"); return t; }
            if (key == "darner") { t.Add("worldsmith"); t.Add("swap"); t.Add("dlc"); return t; }
            if (key == "gimzzy") { t.Add("dlc"); t.Add("hdr"); return t; }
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
                    if (group.StartsWith("09")) continue;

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
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext != ".exe" && ext != ".cmd" && ext != ".bat" && ext != ".ps1" && ext != ".ct") return;
            result.Add(ToolItem(Path.GetFileName(file), group, file, file, 1, "", "", direct));
        }

        private static Dictionary<string, object> ToolItem(string name, string group, string path, string entry, int fileCount, string keys, string summary, bool direct)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["name"] = name;
            d["group"] = group;
            d["path"] = path;
            d["entry"] = entry ?? "";
            d["fileCount"] = fileCount;
            d["keys"] = keys ?? "";
            d["summary"] = summary ?? "";
            d["direct"] = direct;
            d["installable"] = direct || (group ?? "").StartsWith("01");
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

                MatchCollection km = Regex.Matches(text, @"\bF(?:[1-9]|1[0-2])\b", RegexOptions.IgnoreCase);
                List<string> found = new List<string>();
                for (int i = 0; i < km.Count; i++)
                {
                    string k = km[i].Value.ToUpperInvariant();
                    if (!found.Contains(k)) found.Add(k);
                }
                keys = string.Join(" / ", found.ToArray());

                string[] lines = text.Replace("\r", "").Split('\n');
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    if (line.StartsWith("热键") || line.Contains("热键：")) continue;
                    line = line.TrimStart('-', '*', ' ');
                    string lower = line.ToLowerInvariant();
                    if (lower.StartsWith("类型：") || lower.StartsWith("作用：") || lower.StartsWith("说明：")
                        || lower.StartsWith("功能：") || lower.StartsWith("内容："))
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
                        if (line.StartsWith("类型：") || line.StartsWith("作用：") || line.StartsWith("热键")) continue;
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
            string[] files;
            try
            {
                files = Directory.GetFiles(dir, "*.exe", System.IO.SearchOption.TopDirectoryOnly);
            }
            catch { return ""; }

            string fallback = "";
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
            return fallback;
        }

        private static string Desc(string key)
        {
            if (key == "larp") return "上游原版 · F9/F10 · X/S";
            if (key == "larp-amd") return "上游 AMD 版 · F9/F10 · X/S";
            if (key == "larp-linux") return "上游 Linux 版 · F9/F10 · X/S";
            if (key == "cnf") return "CNF 整合 · F9/F10 · X/S";
            if (key == "nerr") return "Nerr 启动器 · F9/F10 · GUI/X/S";
            if (key == "delusion") return "画质修正 · F9/F10 · X/S";
            if (key == "darner") return "测试版 · 控制台程序";
            if (key == "gimzzy") return "Gimzzy 包 · F9/F10 · 菜单";
            if (key == "foxhound") return "Foxhound 启动器 · F1 设置";
            if (key == "revictory") return "单文件兼容层 · 直接启动";
            return "兼容层 · 扫描目录";
        }

        private static string Tag(string key)
        {
            if (key == "larp" || key == "larp-amd" || key == "larp-linux") return "上游原版";
            if (key == "cnf") return "CNF 整合";
            if (key == "nerr") return "GUI 启动器";
            if (key == "delusion") return "画质修正";
            if (key == "darner") return "测试版";
            if (key == "gimzzy") return "自带菜单";
            if (key == "foxhound") return "Foxhound";
            if (key == "revictory") return "单文件";
            return "兼容层";
        }

        private static string Accent(string key)
        {
            if (key == "larp" || key == "larp-amd" || key == "larp-linux") return "#41e6ff";
            if (key == "cnf") return "#ff4d9d";
            if (key == "nerr") return "#5ce1a2";
            if (key == "delusion") return "#b388ff";
            if (key == "darner") return "#ffc857";
            if (key == "gimzzy") return "#ff9f43";
            if (key == "foxhound") return "#ff8a4c";
            if (key == "revictory") return "#7dd3fc";
            return "#9a9aab";
        }

        private static string Badge(string family)
        {
            if (family.StartsWith("CNF-Larp-Nerr")) return "N";
            if (family.StartsWith("CNF-Larp")) return "CNF";
            if (family.StartsWith("LARP")) return "L";
            if (family.StartsWith("DelusionFix")) return "DF";
            if (family.StartsWith("Darner")) return "D";
            if (family.StartsWith("Gimzzy")) return "G";
            if (family.StartsWith("Foxhound", StringComparison.OrdinalIgnoreCase)) return "FH";
            if (family.StartsWith("ReVIctory", StringComparison.OrdinalIgnoreCase)) return "RV";
            return family.Length > 2 ? family.Substring(0, 2) : family;
        }

        private static int FamilyOrder(string family)
        {
            if (family.StartsWith("LARP")) return 10;
            if (family.StartsWith("CNF-Larp-Nerr")) return 20;
            if (family.StartsWith("CNF-Larp")) return 30;
            if (family.StartsWith("DelusionFix")) return 40;
            if (family.StartsWith("Darner")) return 50;
            if (family.StartsWith("Gimzzy")) return 60;
            if (family.StartsWith("Foxhound", StringComparison.OrdinalIgnoreCase)) return 70;
            if (family.StartsWith("ReVIctory", StringComparison.OrdinalIgnoreCase)) return 80;
            return 90;
        }

        private static string FamilyKey(string family)
        {
            if (family.StartsWith("CNF-Larp-Nerr")) return "nerr";
            if (family.StartsWith("CNF-Larp")) return "cnf";
            if (family.StartsWith("LARP-AMD")) return "larp-amd";
            if (family.StartsWith("LARP")) return "larp";
            if (family.StartsWith("DelusionFix")) return "delusion";
            if (family.StartsWith("Darner")) return "darner";
            if (family.StartsWith("Gimzzy")) return "gimzzy";
            if (family.StartsWith("Foxhound", StringComparison.OrdinalIgnoreCase)) return "foxhound";
            if (family.StartsWith("ReVIctory", StringComparison.OrdinalIgnoreCase)) return "revictory";
            return family.ToLowerInvariant();
        }

        private static bool IsAmd(string name)
        {
            return name.IndexOf("-amd", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("_amd", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsLinux(string name)
        {
            return name.IndexOf("-linux", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("_linux", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string FamilyFrom(string name)
        {
            if (name.StartsWith("LARP", StringComparison.OrdinalIgnoreCase)) return "LARP";
            Match m = VersionRx.Match(name);
            string s = m.Success ? name.Substring(0, m.Index).TrimEnd('-', '_', ' ') : name;
            return s.Length == 0 ? name : s;
        }

        private static string FamilyKeyOf(string name)
        {
            if (IsAmd(name)) return "larp-amd";
            if (IsLinux(name)) return "larp-linux";
            return FamilyKey(FamilyFrom(name));
        }

        private static bool HasLayerEntry(string dir)
        {
            if (File.Exists(Path.Combine(dir, @"bin\launch.ps1"))) return true;
            if (File.Exists(Path.Combine(dir, @"bin\menu.ps1"))) return true;
            if (File.Exists(Path.Combine(dir, "larp-nerr.exe"))) return true;
            if (File.Exists(Path.Combine(dir, "darner.exe"))) return true;
            if (File.Exists(Path.Combine(dir, "play.cmd"))) return true;
            if (File.Exists(Path.Combine(dir, "series-x.cmd"))) return true;
            if (File.Exists(Path.Combine(dir, "series-s.cmd"))) return true;
            return FindLayerExe(dir).Length > 0;
        }

        private static string LayerBodyRoot(string dir)
        {
            if (HasLayerEntry(dir)) return dir;
            try
            {
                string[] subs = Directory.GetDirectories(dir);
                Array.Sort(subs, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < subs.Length; i++)
                {
                    if (string.Equals(Path.GetFileName(subs[i]), "Larp", StringComparison.OrdinalIgnoreCase))
                        return subs[i];
                }
                for (int i = 0; i < subs.Length; i++)
                {
                    if (HasLayerEntry(subs[i])) return subs[i];
                }
            }
            catch { }
            return dir;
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
            return v.Length == 0 ? "—" : v;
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
                    if (dateText.Length > 0 && commitText.Length > 0) return dateText + " · " + commitText;
                    return dateText.Length > 0 ? dateText : "commit " + commitText;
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
                    if (!string.IsNullOrEmpty(v)) return "v" + v.TrimStart('v', 'V');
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
                return Directory.Exists(full) ? full : null;
            }
            catch { return null; }
        }

        private void WriteDefault(string name)
        {
            try
            {
                File.WriteAllText(Path.Combine(victoryRoot, "default-layer.txt"), name, new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(victoryRoot, "默认兼容层.txt"), name, new UTF8Encoding(false));
                defaultLayer = name;
            }
            catch (Exception ex) { Boot.Trace("write default fail " + ex.Message); }
        }

        private void InstallUpdate(string layerId)
        {
            string dir = ResolveLayer(layerId);
            if (dir == null) { Toast("找不到这个兼容层目录。"); return; }
            if (IsGameRunning()) { Toast("游戏或兼容层正在运行，先关闭游戏再更新。"); return; }

            string name = Path.GetFileName(dir);
            string family = FamilyFrom(name);
            string key = FamilyKeyOf(name);
            UpdateInfo info = FindUpdate(key, VersionFrom(name));
            if (info == null) { Toast("本地仓库里没有比当前更高的版本。"); return; }

            DialogResult r = MessageBox.Show(
                "把 " + family + " 从 " + VersionFrom(name) + " 更新到 " + info.Version + "？\r\n\r\n" +
                "做法是解压覆盖：新包文件写进当前目录，options.ini、game-dir.txt、bindings.ini 和 data/cache 保留，目录名改成新版本号。",
                "GTA6 启动器", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            string package = info.PackagePath;
            string version = info.Version;
            Toast("正在更新 " + family + " 到 " + version + "…");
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

        private string DoInstall(string dir, string family, string key, string version, string package)
        {
            string name = Path.GetFileName(dir);
            string installRoot = LayerBodyRoot(dir);
            string suffix = "";
            if (key == "larp-amd" && version.IndexOf("-amd", StringComparison.OrdinalIgnoreCase) < 0) suffix = "-amd";
            if (key == "larp-linux" && version.IndexOf("-linux", StringComparison.OrdinalIgnoreCase) < 0) suffix = "-linux";
            string targetName = family + "-" + version + suffix;
            string target = Path.Combine(victoryRoot, targetName);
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

            for (int i = 0; i < configs.Length; i++)
            {
                string saved = Path.Combine(configTemp, configs[i]);
                if (File.Exists(saved)) File.Copy(saved, Path.Combine(installRoot, configs[i]), true);
            }
            try { Directory.Delete(configTemp, true); } catch { }

            if (!string.Equals(name, targetName, StringComparison.OrdinalIgnoreCase))
            {
                if (Directory.Exists(target))
                {
                    try { FileSystem.DeleteDirectory(target, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); }
                    catch { Directory.Delete(target, true); }
                }
                Directory.Move(dir, target);
            }

            string currentDefault = ReadDefault();
            if (string.Equals(currentDefault, name, StringComparison.OrdinalIgnoreCase) || currentDefault.Length == 0)
                WriteDefault(targetName);

            CleanupOldFamily(key, targetName);
            Boot.Trace("update ok " + family + " " + version + " -> " + targetName);
            return family + " 已更新到 " + version + "，旧版本已移入回收站。";
        }

        private void CleanupOldFamily(string key, string keepName)
        {
            try
            {
                string[] dirs = Directory.GetDirectories(victoryRoot);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string n = Path.GetFileName(dirs[i]);
                    if (string.Equals(n, keepName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.Equals(n, "工具", StringComparison.OrdinalIgnoreCase)) continue;
                    if (FamilyKeyOf(n) != key) continue;
                    try
                    {
                        FileSystem.DeleteDirectory(dirs[i], UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                        Boot.Trace("recycle old " + n);
                    }
                    catch (Exception ex) { Boot.Trace("recycle fail " + n + " " + ex.Message); }
                }
            }
            catch (Exception ex) { Boot.Trace("cleanup fail " + ex.Message); }
        }

        private static string FindPackageRoot(string staging)
        {
            if (File.Exists(Path.Combine(staging, @"bin\launch.ps1"))
                || File.Exists(Path.Combine(staging, "darner.exe"))
                || File.Exists(Path.Combine(staging, "larp-nerr.exe")))
                return staging;

            string[] dirs = Directory.GetDirectories(staging);
            for (int i = 0; i < dirs.Length; i++)
            {
                if (File.Exists(Path.Combine(dirs[i], @"bin\launch.ps1"))
                    || File.Exists(Path.Combine(dirs[i], "darner.exe"))
                    || File.Exists(Path.Combine(dirs[i], "larp-nerr.exe")))
                    return dirs[i];
            }
            return null;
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

        private static bool IsGameRunning()
        {
            string[] names = new string[] { "larp", "darner", "game_scarlett_master" };
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(names[i]);
                    if (ps.Length > 0) return true;
                }
                catch { }
            }
            return false;
        }

        private void LaunchLayer(string layer, string entry, bool minimizeAfterLaunch)
        {
            string dir = ResolveLayer(layer);
            if (dir == null) { Toast("找不到这个兼容层目录，可能刚被移动或改名。"); return; }
            string name = Path.GetFileName(dir);
            WriteDefault(name);
            Boot.Trace("launch " + name + " entry=" + entry);
            dir = LayerBodyRoot(dir);

            try
            {
                if (entry == "gui" && File.Exists(Path.Combine(dir, "larp-nerr.exe")))
                {
                    StartVisible(Path.Combine(dir, "larp-nerr.exe"), dir);
                    AfterLaunch(minimizeAfterLaunch);
                    return;
                }
                if (entry == "console" && File.Exists(Path.Combine(dir, "darner.exe")))
                {
                    StartHiddenConsole(Path.Combine(dir, "darner.exe"), dir);
                    AfterLaunch(minimizeAfterLaunch);
                    return;
                }
                if (entry == "menu" && File.Exists(Path.Combine(dir, "play.cmd")))
                {
                    StartMenu(dir);
                    AfterLaunch(minimizeAfterLaunch);
                    return;
                }
                if (entry == "exe")
                {
                    string exe = FindLayerExe(dir);
                    if (exe.Length == 0) { Toast("这个层没有找到可启动的 exe。"); return; }
                    StartVisible(exe, dir);
                    AfterLaunch(minimizeAfterLaunch);
                    return;
                }

                bool seriesS = entry == "s";

                string script = Path.Combine(dir, @"bin\launch.ps1");
                if (!File.Exists(script)) { Toast("这个层没有可用的 bin\\launch.ps1。"); return; }
                ProcessStartInfo ps = new ProcessStartInfo("powershell.exe");
                ps.WorkingDirectory = gameRoot;
                ps.UseShellExecute = !hideConsole;
                ps.CreateNoWindow = hideConsole;
                ps.WindowStyle = hideConsole ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal;
                ps.Arguments = "-NoProfile -ExecutionPolicy Bypass" +
                    (hideConsole ? " -WindowStyle Hidden" : "") +
                    " -File \"" + script + "\"" +
                    (seriesS ? " -SeriesS" : "");
                Process.Start(ps);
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
            string cmd = Path.Combine(dir, "play.cmd");
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe");
            psi.WorkingDirectory = dir;
            psi.UseShellExecute = !hideConsole;
            psi.CreateNoWindow = hideConsole;
            psi.WindowStyle = hideConsole ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal;
            psi.Arguments = "/c \"\"" + cmd + "\"\"";
            Process.Start(psi);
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
                psi.Arguments = "\"" + dir + "\"";
                Process.Start(psi);
            }
            catch (Exception ex) { Toast("打开目录失败：" + ex.Message); }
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
                        toolsRoot = selected;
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
            if (seconds < 0) repoIntervalSeconds = -1;
            else if (seconds == 0) repoIntervalSeconds = 0;
            else repoIntervalSeconds = Math.Max(5, Math.Min(3600, seconds));

            SaveRepoInterval();
            ApplyRepoIntervalMode();
            if (repoIntervalSeconds < 0) Toast("仓库监控已关闭。");
            else if (repoIntervalSeconds == 0) Toast("仓库监控已切换为实时检测。");
            else
            {
                string text = repoIntervalSeconds >= 60
                    ? (repoIntervalSeconds / 60) + " 分钟"
                    : repoIntervalSeconds + " 秒";
                Toast("仓库监控已改为每 " + text + " 一次。");
            }
            SendPaths();
        }

        private void ApplyRepoIntervalMode()
        {
            if (repoIntervalSeconds < 0)
            {
                if (repoUpdateTimer != null) repoUpdateTimer.Stop();
                StopRepoWatcher();
                return;
            }

            if (repoIntervalSeconds == 0)
            {
                if (repoUpdateTimer != null) repoUpdateTimer.Stop();
                StartRepoWatcher();
                return;
            }

            StopRepoWatcher();
            if (repoUpdateTimer != null)
            {
                repoUpdateTimer.Stop();
                repoUpdateTimer.Interval = repoIntervalSeconds * 1000;
                repoUpdateTimer.Start();
            }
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
            watcher.Created += delegate { KickRepoWatch(); };
            watcher.Deleted += delegate { KickRepoWatch(); };
            watcher.Renamed += delegate { KickRepoWatch(); };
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
            try
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(delegate
                {
                    if (repoIntervalSeconds != 0 || repoDebounce == null) return;
                    repoDebounce.Stop();
                    repoDebounce.Start();
                }));
            }
            catch { }
        }

        private void ApplyIntervalMode()
        {
            if (intervalSeconds < 0)
            {
                if (updateTimer != null) updateTimer.Stop();
                StopWatchers();
                return;
            }

            if (intervalSeconds == 0)
            {
                if (updateTimer != null) updateTimer.Stop();
                StartWatchers();
                return;
            }

            StopWatchers();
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
                layersWatcher = CreateWatcher(victoryRoot);
                if (!SamePath(toolsRoot, victoryRoot))
                    toolsWatcher = CreateWatcher(toolsRoot);
            }
            catch (Exception ex)
            {
                Boot.Trace("watch start fail " + ex.Message);
            }
        }

        private FileSystemWatcher CreateWatcher(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return null;
            FileSystemWatcher watcher = new FileSystemWatcher(path);
            watcher.IncludeSubdirectories = true;
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
            watcher.Created += delegate { KickWatch(); };
            watcher.Deleted += delegate { KickWatch(); };
            watcher.Renamed += delegate { KickWatch(); };
            watcher.EnableRaisingEvents = true;
            return watcher;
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
            try
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(delegate
                {
                    if (intervalSeconds != 0 || watchDebounce == null) return;
                    watchDebounce.Stop();
                    watchDebounce.Start();
                }));
            }
            catch { }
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
            if (!minimizeAfterLaunch) return;
            try
            {
                BeginInvoke(new Action(delegate { HideToTray(); }));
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

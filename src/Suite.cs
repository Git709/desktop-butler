using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using DeskUI;

namespace DeskSuite
{
    // ======================= 入口 =======================
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool background = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--background" || a == "--autostart" || a == "--min") { background = true; }
            }

            bool created = false;
#if MEMBER_TEST
            // 会员测试版用自己的实例名，可以和正式版同时开着
            const string mutexName = "DeskTidy_Suite_Member_SingleInstance";
            const string showName = "DeskTidy_Suite_Member_Show";
#else
            const string mutexName = "DeskTidy_Suite_SingleInstance";
            const string showName = "DeskTidy_Suite_Show";
#endif
            Mutex mutex = new Mutex(true, mutexName, out created);
            if (!created)
            {
                // 已经有一份在跑，叫它把面板亮出来
                try
                {
                    EventWaitHandle ev = EventWaitHandle.OpenExisting(showName);
                    ev.Set();
                    ev.Close();
                }
                catch (Exception) { }
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SuiteHost(background));
            GC.KeepAlive(mutex);
        }
    }

    // ======================= 配色 =======================
    // ======================= 主题 =======================
    internal sealed class ThemePack
    {
        public string Key;
        public string Name;
        public Color Bg;
        public Color Card;
        public Color Line;
        public Color TextMain;
        public Color TextSub;
        public Color Soft;
        public Color SoftHover;
        public Color Primary;
        public Color Swatch;
    }

    internal static class ThemePacks
    {
        public static readonly ThemePack[] List = new ThemePack[]
        {
            new ThemePack { Key = "origin", Name = "晨雾",
                Bg = Color.FromArgb(245, 246, 250), Card = Color.White,
                Line = Color.FromArgb(230, 234, 242), TextMain = Color.FromArgb(28, 33, 44),
                TextSub = Color.FromArgb(128, 136, 152), Soft = Color.FromArgb(238, 241, 247),
                SoftHover = Color.FromArgb(230, 234, 243), Primary = Color.FromArgb(58, 98, 240),
                Swatch = Color.FromArgb(120, 160, 255) },

            new ThemePack { Key = "frost", Name = "深空",
                Bg = Color.FromArgb(22, 24, 31), Card = Color.FromArgb(33, 36, 45),
                Line = Color.FromArgb(50, 54, 66), TextMain = Color.FromArgb(240, 243, 250),
                TextSub = Color.FromArgb(146, 154, 172), Soft = Color.FromArgb(43, 47, 57),
                SoftHover = Color.FromArgb(53, 58, 70), Primary = Color.FromArgb(84, 132, 255),
                Swatch = Color.FromArgb(56, 62, 84) },

            new ThemePack { Key = "classic", Name = "墨黑",
                Bg = Color.FromArgb(15, 15, 17), Card = Color.FromArgb(26, 26, 29),
                Line = Color.FromArgb(44, 44, 48), TextMain = Color.FromArgb(246, 246, 246),
                TextSub = Color.FromArgb(140, 140, 148), Soft = Color.FromArgb(38, 38, 42),
                SoftHover = Color.FromArgb(48, 48, 54), Primary = Color.FromArgb(120, 200, 255),
                Swatch = Color.FromArgb(34, 34, 38) },

            new ThemePack { Key = "flat", Name = "极简",
                Bg = Color.FromArgb(250, 250, 251), Card = Color.FromArgb(255, 255, 255),
                Line = Color.FromArgb(236, 236, 238), TextMain = Color.FromArgb(20, 20, 22),
                TextSub = Color.FromArgb(132, 132, 138), Soft = Color.FromArgb(244, 244, 246),
                SoftHover = Color.FromArgb(236, 236, 240), Primary = Color.FromArgb(28, 28, 32),
                Swatch = Color.FromArgb(196, 196, 200) },

            new ThemePack { Key = "neon", Name = "霓虹",
                Bg = Color.FromArgb(18, 16, 32), Card = Color.FromArgb(30, 26, 52),
                Line = Color.FromArgb(58, 46, 92), TextMain = Color.FromArgb(246, 240, 255),
                TextSub = Color.FromArgb(158, 144, 196), Soft = Color.FromArgb(42, 34, 74),
                SoftHover = Color.FromArgb(54, 44, 92), Primary = Color.FromArgb(150, 110, 255),
                Swatch = Color.FromArgb(150, 110, 255) },

            new ThemePack { Key = "paper", Name = "米白",
                Bg = Color.FromArgb(248, 245, 239), Card = Color.FromArgb(255, 252, 246),
                Line = Color.FromArgb(234, 228, 216), TextMain = Color.FromArgb(46, 40, 32),
                TextSub = Color.FromArgb(150, 140, 124), Soft = Color.FromArgb(240, 234, 224),
                SoftHover = Color.FromArgb(232, 225, 212), Primary = Color.FromArgb(180, 132, 64),
                Swatch = Color.FromArgb(214, 186, 140) }
        };

        public static ThemePack Get(string key)
        {
            for (int i = 0; i < List.Length; i++)
            {
                if (List[i].Key == key) { return List[i]; }
            }
            return List[0];
        }
    }

    internal static class Palette
    {
        public static Color Bg = Color.FromArgb(245, 246, 250);
        public static Color Card = Color.White;
        public static Color Line = Color.FromArgb(230, 234, 242);
        public static Color Primary = Color.FromArgb(58, 98, 240);
        public static Color PrimaryHover = Color.FromArgb(46, 84, 226);
        public static Color TextMain = Color.FromArgb(28, 33, 44);
        public static Color TextSub = Color.FromArgb(128, 136, 152);
        public static Color Soft = Color.FromArgb(238, 241, 247);
        public static Color SoftHover = Color.FromArgb(230, 234, 243);
        public static Color On = Color.FromArgb(56, 176, 122);
        public static Color Off = Color.FromArgb(212, 217, 227);
        public static Color Danger = Color.FromArgb(226, 78, 78);

        public static void Apply(ThemePack t)
        {
            Bg = t.Bg;
            Card = t.Card;
            Line = t.Line;
            TextMain = t.TextMain;
            TextSub = t.TextSub;
            Soft = t.Soft;
            SoftHover = t.SoftHover;
            Primary = t.Primary;
            PrimaryHover = ControlPaint.Dark(t.Primary, 0.06f);
            Off = Darken(t.Line, 0.04f);
        }

        private static Color Darken(Color c, float amount)
        {
            return Color.FromArgb(c.A,
                (int)(c.R * (1 - amount)),
                (int)(c.G * (1 - amount)),
                (int)(c.B * (1 - amount)));
        }
    }

    internal static class Shape
    {
        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            if (d <= 1 || d > Math.Min(r.Width, r.Height)) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // ======================= 设置 =======================
    internal sealed class SuiteSettings
    {
        public bool Dock = true;
        public bool Widget = true;
        public bool Figure = false;
        public bool BootAll = true;          // 开机时把挂件和 Dock 一起拉起来
        public string ThemeKey = "origin";

        private static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskTidy");
                return Path.Combine(dir, "suite.ini");
            }
        }

        public static SuiteSettings Load()
        {
            SuiteSettings s = new SuiteSettings();
            try
            {
                string f = FilePath;
                if (!File.Exists(f)) { return s; }
                string[] lines = File.ReadAllLines(f, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i].Trim();
                    if (ln.Length == 0 || ln.StartsWith("#")) { continue; }
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) { continue; }
                    string k = ln.Substring(0, eq).Trim();
                    string v = ln.Substring(eq + 1).Trim();
                    if (k.Equals("Dock", StringComparison.OrdinalIgnoreCase)) { s.Dock = (v == "1"); }
                    else if (k.Equals("Widget", StringComparison.OrdinalIgnoreCase)) { s.Widget = (v == "1"); }
                    else if (k.Equals("Figure", StringComparison.OrdinalIgnoreCase)) { s.Figure = (v == "1"); }
                    else if (k.Equals("BootAll", StringComparison.OrdinalIgnoreCase)) { s.BootAll = (v == "1"); }
                    else if (k.Equals("Theme", StringComparison.OrdinalIgnoreCase)) { s.ThemeKey = v; }
                }
            }
            catch (Exception) { }
            return s;
        }

        public void Save()
        {
            try
            {
                string f = FilePath;
                string dir = Path.GetDirectoryName(f);
                if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# 桌面管家设置：1 表示启动时自动打开，0 表示关闭");
                sb.AppendLine("Dock=" + (Dock ? "1" : "0"));
                sb.AppendLine("Widget=" + (Widget ? "1" : "0"));
                sb.AppendLine("Figure=" + (Figure ? "1" : "0"));
                sb.AppendLine("BootAll=" + (BootAll ? "1" : "0"));
                sb.AppendLine("Theme=" + ThemeKey);
                File.WriteAllText(f, sb.ToString(), new UTF8Encoding(true));
            }
            catch (Exception) { }
        }
    }

    // ======================= 主控 =======================
    internal sealed class SuiteHost : ApplicationContext
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "DeskTidySuite";

        private LauncherForm panel;
        private DeskDock.DockForm dock;
        private DeskWidget.DeskWidgetForm widget;

        private DeskTidy.MainForm organizer;
        private NotifyIcon tray;
        private SuiteSettings settings;
        private EventWaitHandle showEvent;
        private RegisteredWaitHandle showWait;
        private SynchronizationContext uiCtx;

        public bool DockOn { get { return dock != null && !dock.IsDisposed; } }
        public bool WidgetOn { get { return widget != null && !widget.IsDisposed; } }

        public bool OrganizerOn { get { return organizer != null && !organizer.IsDisposed; } }

        public SuiteHost(bool background)
        {
            uiCtx = SynchronizationContext.Current;
            settings = SuiteSettings.Load();

            // Dock 菜单里的开机自启，交给主程序统一处理
            DeskDock.DockForm.AutoRunQuery = new Func<bool>(IsAutoRun);
            DeskDock.DockForm.AutoRunApply = new Action<bool>(SetAutoRun);

            // 注意：StartWidget 内部会 PersistState，把内存里的 settings.Dock 覆写成当前状态，
            // 所以必须先取快照，再用快照决定要不要启动
            bool wantWidget = settings.Widget;
            bool wantDock = settings.Dock;
            // 开机启动时不管上次关掉没关掉，挂件和 Dock 都跟着起来
            if (settings.BootAll) { wantWidget = true; wantDock = true; }

#if MEMBER_TEST
            // 没开通（也没在试用）就不自动拉起模块，等用户开通后再用
            if (!MemberStore.IsActive) { wantWidget = false; wantDock = false; }
#endif

            // 开机自启时桌面 / 任务栏可能还没起来，等一下再拉模块，
            // 否则挂件和 Dock 会算错屏幕区域、贴不到屏幕边缘
            if (background && (wantWidget || wantDock)) { WaitForShell(25000); }


            ApplyTheme(settings.ThemeKey, false);

            if (wantWidget) { StartWidget(); }
            if (wantDock) { StartDock(); }


            SetupTray();
            SetupIpc();

            // 打开「开机一起启动」但注册项丢了（换过路径、卸过重装），这里补回来
            if (settings.BootAll && !IsAutoRun()) { SetAutoRun(true); }
#if MEMBER_TEST
            StartMemberWatch();
#endif

            if (!background) { ShowPanel(); }
        }

        // 等 explorer 的桌面窗口和任务栏就绪（开机自启时用），最多等 timeout 毫秒
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr FindWindowW(string cls, string title);

        private static void WaitForShell(int timeout)
        {
            int waited = 0;
            while (waited < timeout)
            {
                try
                {
                    IntPtr tray = FindWindowW("Shell_TrayWnd", null);
                    IntPtr prog = FindWindowW("Progman", null);
                    if (tray != IntPtr.Zero && prog != IntPtr.Zero) { return; }
                }
                catch (Exception) { return; }
                Thread.Sleep(250);
                waited += 250;
            }
        }

        // ---------------- 面板 ----------------
        public void ShowPanel()
        {
            if (panel == null || panel.IsDisposed)
            {
                panel = new LauncherForm(this);
            }
            panel.Show();
            panel.WindowState = FormWindowState.Normal;
            panel.BringToFront();
            panel.Activate();
            // 刚启动或被别的窗口压住时，Windows 的前台锁会拦住 Activate，用一次置顶闪一下把它抬到最前
            panel.TopMost = true;
            panel.TopMost = false;
            panel.RefreshStates();
        }

        public string ThemeKey { get { return settings.ThemeKey; } }

        // 切换外观主题：控制面板 / Dock / 挂件 一起换
        public void ApplyTheme(string key, bool persist)
        {
            ThemePack t = ThemePacks.Get(key);
            settings.ThemeKey = t.Key;
            Palette.Apply(t);

            if (persist) { settings.Save(); }
            if (dock != null && !dock.IsDisposed) { dock.SetTheme(t.Key); }
            if (widget != null && !widget.IsDisposed) { widget.ApplyTheme(t.Key); }
            if (panel != null && !panel.IsDisposed) { panel.Rebuild(); }
            if (tray != null && tray.Icon != null) { }
        }

        public void HidePanel()
        {
            if (panel != null && !panel.IsDisposed) { panel.Hide(); }
        }

        // ---------------- 三个模块 ----------------
        private static void LogError(string where, Exception ex)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskTidy");
                if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  [" + where + "]\r\n" + ex.ToString() + "\r\n\r\n";
                File.AppendAllText(Path.Combine(dir, "suite-error.log"), line, Encoding.UTF8);
            }
            catch (Exception) { }
        }

        public void StartDock()
        {
            if (DockOn) { return; }
            try
            {
                dock = new DeskDock.DockForm();
                dock.FormClosed += delegate(object s, FormClosedEventArgs ce)
                {
                    LogError("DockClosed", new Exception("reason=" + ce.CloseReason));
                    dock = null; PersistState(); RefreshPanel();
                };
                dock.Show();
                if (dock.IsDisposed || !dock.Visible)
                {
                    LogError("StartDockState", new Exception("disposed=" + dock.IsDisposed + " visible=" + dock.Visible + " rect=" + dock.Bounds));
                }
            }
            catch (Exception ex)
            {
                LogError("StartDock", ex);
                if (dock != null) { try { dock.Close(); } catch (Exception) { } dock = null; }
            }
            PersistState();
            RefreshPanel();
        }

        public void StopDock()
        {
            if (!DockOn) { return; }
            DeskDock.DockForm f = dock;
            dock = null;
            f.Close();
            PersistState();
            RefreshPanel();
        }

        public void StartWidget()
        {
            if (WidgetOn) { return; }
            try
            {
                widget = new DeskWidget.DeskWidgetForm();
                widget.FormClosed += delegate { widget = null; PersistState(); RefreshPanel(); };
                widget.Show();
            }
            catch (Exception ex)
            {
                LogError("StartWidget", ex);
                if (widget != null) { try { widget.Close(); } catch (Exception) { } widget = null; }
            }
            PersistState();
            RefreshPanel();
        }

        public void StopWidget()
        {
            if (!WidgetOn) { return; }
            DeskWidget.DeskWidgetForm f = widget;
            widget = null;
            f.Close();
            PersistState();
            RefreshPanel();
        }

        public void ToggleOrganizer()
        {
            if (OrganizerOn)
            {
                DeskTidy.MainForm f = organizer;
                organizer = null;
                f.Close();
            }
            else
            {
                organizer = new DeskTidy.MainForm();
                organizer.FormClosed += delegate { organizer = null; RefreshPanel(); };
                organizer.Show();
                organizer.BringToFront();
            }
            RefreshPanel();
        }

        public void StartAll()
        {
#if MEMBER_TEST
            if (!MemberGate.Allow(panel != null && !panel.IsDisposed ? panel : null)) { RefreshPanel(); return; }
#endif
            StartWidget();
            StartDock();
            if (!OrganizerOn) { ToggleOrganizer(); }

            RefreshPanel();
        }

        public void StopAll()
        {
            StopWidget();
            StopDock();
            if (OrganizerOn) { ToggleOrganizer(); }

            RefreshPanel();
        }



        public void RefreshPanel()
        {
            if (panel != null && !panel.IsDisposed) { panel.RefreshStates(); }
            if (tray != null) { tray.Text = TrayText(); }
        }

        private string TrayText()
        {
            StringBuilder sb = new StringBuilder("桌面管家");
            if (OrganizerOn) { sb.Append(" · 整理"); }
            if (DockOn) { sb.Append(" · Dock"); }
            if (WidgetOn) { sb.Append(" · 挂件"); }

            return sb.ToString();
        }

        private void PersistState()
        {
            settings.Dock = DockOn;
            settings.Widget = WidgetOn;

            settings.Save();
        }

        // ---------------- 托盘 ----------------
        private void SetupTray()
        {
            tray = new NotifyIcon();
            try { tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { tray.Icon = SystemIcons.Application; }
            tray.Text = TrayText();
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowPanel(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9f);
            menu.Opening += delegate
            {
                menu.Items.Clear();

                ToolStripMenuItem open = new ToolStripMenuItem("打开控制面板");
                open.Font = new Font(menu.Font, FontStyle.Bold);
                open.Click += delegate { ShowPanel(); };
                menu.Items.Add(open);

                menu.Items.Add(new ToolStripSeparator());

                ToolStripMenuItem og = new ToolStripMenuItem("桌面文件整理");
                og.Checked = OrganizerOn;
                og.Click += delegate { ToggleOrganizer(); };
                menu.Items.Add(og);

                ToolStripMenuItem wd = new ToolStripMenuItem("右侧整理挂件");
                wd.Checked = WidgetOn;
                wd.Click += delegate { if (WidgetOn) { StopWidget(); } else { StartWidget(); } };
                menu.Items.Add(wd);

                ToolStripMenuItem dk = new ToolStripMenuItem("底部 Dock");
                dk.Checked = DockOn;
                dk.Click += delegate { if (DockOn) { StopDock(); } else { StartDock(); } };
                menu.Items.Add(dk);


                menu.Items.Add(new ToolStripSeparator());

                ToolStripMenuItem auto = new ToolStripMenuItem("开机自动启动（管家）");
                auto.Checked = IsAutoRun();
                auto.Click += delegate { SetAutoRun(!IsAutoRun()); };
                menu.Items.Add(auto);

                ToolStripMenuItem autoAll = new ToolStripMenuItem("开机时连挂件和 Dock 一起打开");
                autoAll.Checked = settings.BootAll;
                autoAll.Click += delegate
                {
                    settings.BootAll = !settings.BootAll;
                    settings.Save();
                    if (settings.BootAll && !IsAutoRun()) { SetAutoRun(true); }
                    RefreshPanel();
                };
                menu.Items.Add(autoAll);

                ToolStripMenuItem quit = new ToolStripMenuItem("退出桌面管家");
                quit.Click += delegate { QuitAll(); };
                menu.Items.Add(quit);
            };
            tray.ContextMenuStrip = menu;
        }

        private void SetupIpc()
        {
            try
            {
                #if MEMBER_TEST
                showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "DeskTidy_Suite_Member_Show");
#else
                showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "DeskTidy_Suite_Show");
#endif
                showWait = ThreadPool.RegisterWaitForSingleObject(showEvent, delegate
                {
                    SynchronizationContext ctx = uiCtx;
                    if (ctx != null) { ctx.Post(delegate { ShowPanel(); }, null); }
                }, null, Timeout.Infinite, false);
            }
            catch (Exception) { }
        }

        // ---------------- 会员试用到期监控 ----------------
#if MEMBER_TEST
        private System.Windows.Forms.Timer memberTimer;
        private bool memberNotified;

        private void StartMemberWatch()
        {
            memberTimer = new System.Windows.Forms.Timer();
            memberTimer.Interval = 30000;
            memberTimer.Tick += delegate { CheckMembership(); };
            memberTimer.Start();
        }

        // 试用/会员到期就立刻把模块全关掉，并用托盘气泡说明
        public void CheckMembership()
        {
            MemberStore.Reload();
            if (MemberStore.IsActive) { memberNotified = false; return; }

            bool running = DockOn || WidgetOn || OrganizerOn;
            if (running) { StopAll(); }

            if (!memberNotified)
            {
                memberNotified = true;
                try
                {
                    if (tray != null)
                    {
                        tray.BalloonTipTitle = "会员功能已关闭";
                        tray.BalloonTipText = "试用期结束了，开通会员后才能继续用挂件、Dock 和整理工具。";
                        tray.ShowBalloonTip(4000);
                    }
                }
                catch (Exception) { }
            }
        }
#endif

        // ---------------- 开机自启 ----------------
        public bool IsAutoRun()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    if (k == null) { return false; }
                    return k.GetValue(RunName) != null;
                }
            }
            catch (Exception) { return false; }
        }

        public void SetAutoRun(bool on)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) { return; }
                    if (on)
                    {
                        k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --background");
                    }
                    else
                    {
                        k.DeleteValue(RunName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("设置开机启动失败：" + ex.Message, "桌面管家",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ---------------- 退出 ----------------
        public void QuitAll()
        {
            settings.Dock = DockOn;
            settings.Widget = WidgetOn;

            settings.Save();

            StopWidget();
            StopDock();

            if (OrganizerOn)
            {
                DeskTidy.MainForm f = organizer;
                organizer = null;
                try { f.Close(); } catch (Exception) { }
            }

            if (showWait != null) { showWait.Unregister(null); showWait = null; }
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            if (panel != null && !panel.IsDisposed) { panel.Dispose(); panel = null; }

            ExitThread();
        }
    }

    // ======================= 圆角卡片 =======================
    internal sealed class RoundCard : Panel
    {
        public RoundCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Palette.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Shape.Round(r, 14))
            {
                using (SolidBrush b = new SolidBrush(Palette.Card)) { g.FillPath(b, p); }
                using (Pen pen = new Pen(Palette.Line, 1f)) { g.DrawPath(pen, p); }
            }
        }
    }

    // ======================= 开关 =======================
    internal sealed class ToggleSwitch : Control
    {
        private bool on;
        public event EventHandler Toggled;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint, true);
            Size = new Size(50, 28);
            Cursor = Cursors.Hand;
            BackColor = Palette.Card;
        }

        public bool On
        {
            get { return on; }
            set { if (on != value) { on = value; Invalidate(); } }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle r = new Rectangle(0, (Height - 26) / 2, Width - 1, 26);
            using (GraphicsPath p = Shape.Round(r, 13))
            {
                using (SolidBrush b = new SolidBrush(on ? Palette.On : Palette.Off)) { g.FillPath(b, p); }
            }

            int d = 20;
            int x = on ? Width - d - 4 : 4;
            int y = (Height - d) / 2;
            using (SolidBrush kb = new SolidBrush(Color.White)) { g.FillEllipse(kb, x, y, d, d); }
            using (Pen sp = new Pen(Color.FromArgb(28, 0, 0, 0), 1f)) { g.DrawEllipse(sp, x, y, d, d); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) { return; }
            on = !on;
            Invalidate();
            if (Toggled != null) { Toggled(this, EventArgs.Empty); }
        }
    }

    // ======================= 按钮 =======================
    internal sealed class PillButton : Control
    {
        public bool Primary;
        public bool Soft;
        private bool hover;
        private bool down;

        public PillButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(120, 40);
            Cursor = Cursors.Hand;
            BackColor = Palette.Bg;
            Font = new Font("Microsoft YaHei UI", 9f);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill;
            Color fg;
            if (Primary)
            {
                fill = down ? Color.FromArgb(36, 70, 200) : (hover ? Palette.PrimaryHover : Palette.Primary);
                fg = Color.White;
            }
            else if (Soft)
            {
                fill = down ? Color.FromArgb(219, 232, 255) : (hover ? Color.FromArgb(238, 244, 255) : Color.FromArgb(243, 247, 255));
                fg = Palette.Primary;
            }
            else
            {
                fill = down ? Color.FromArgb(219, 224, 235) : (hover ? Palette.SoftHover : Palette.Soft);
                fg = Palette.TextMain;
            }

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Shape.Round(r, 10))
            {
                using (SolidBrush b = new SolidBrush(fill)) { g.FillPath(b, p); }
                if (Soft) { using (Pen pen = new Pen(Color.FromArgb(170, Palette.Primary), 1f)) { g.DrawPath(pen, p); } }
            }

            TextRenderer.DrawText(g, Text, Font, r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    // ======================= 图标块 =======================
    internal sealed class IconBadge : Control
    {
        public string Glyph = "▤";
        public Color Accent = Palette.Primary;

        // Kind >= 0 时改用矢量图标，四张卡共用同一套线宽和 22×22 画框，大小才真正一致
        public int Kind = -1;

        public IconBadge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint, true);
            Size = new Size(46, 46);
            BackColor = Palette.Card;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Shape.Round(r, 13))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(26, Accent))) { g.FillPath(b, p); }
            }

            if (Kind >= 0)
            {
                Rectangle box = new Rectangle((Width - 22) / 2, (Height - 22) / 2, 22, 22);
                DrawVector(g, Kind, box, Accent);
                return;
            }

            using (Font f = new Font("Microsoft YaHei UI", 17f))
            using (SolidBrush tb = new SolidBrush(Accent))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(Glyph, f, tb, new RectangleF(0f, 0f, Width, Height), sf);
                sf.Dispose();
            }
        }

        // 0=收纳挂件 1=Dock 2=整理 3=会员
        private static void DrawVector(Graphics g, int kind, Rectangle b, Color accent)
        {
            using (Pen pen = new Pen(accent, 2.05f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                if (kind == 0)
                {
                    // 窗口 + 左侧栏 + 一行内容
                    using (GraphicsPath p = Shape.Round(new Rectangle(b.X, b.Y + 1, b.Width - 1, b.Height - 3), 4))
                    {
                        g.DrawPath(pen, p);
                    }
                    g.DrawLine(pen, b.X + 7.5f, b.Y + 1.5f, b.X + 7.5f, b.Bottom - 2.5f);
                    g.DrawLine(pen, b.X + 12f, b.Y + 7f, b.Right - 3.5f, b.Y + 7f);
                }
                else if (kind == 1)
                {
                    // 三个应用方块 + 下面一条底座
                    for (int i = 0; i < 3; i++)
                    {
                        Rectangle q = new Rectangle(b.X + i * 8, b.Y + 1, 5, 5);
                        using (GraphicsPath p = Shape.Round(q, 2)) { g.DrawPath(pen, p); }
                    }
                    using (GraphicsPath p = Shape.Round(new Rectangle(b.X, b.Bottom - 6, b.Width - 1, 5), 3))
                    {
                        g.DrawPath(pen, p);
                    }
                }
                else if (kind == 2)
                {
                    // 三条清单：小方块 + 横线
                    for (int i = 0; i < 3; i++)
                    {
                        int yy = b.Y + 1 + i * 7;
                        using (GraphicsPath p = Shape.Round(new Rectangle(b.X, yy, 6, 6), 2)) { g.DrawPath(pen, p); }
                        g.DrawLine(pen, b.X + 9.5f, yy + 3f, b.Right - 1f, yy + 3f);
                    }
                }
                else if (kind == 3)
                {
                    // 五角星（描边，跟其它三个同线宽）
                    PointF[] pts = StarPoints(b.X + b.Width / 2f, b.Y + b.Height / 2f, 10.2f, 4.3f);
                    g.DrawPolygon(pen, pts);
                }
            }
        }

        private static PointF[] StarPoints(float cx, float cy, float outer, float inner)
        {
            PointF[] pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double ang = -Math.PI / 2 + i * Math.PI / 5;
                float rad = (i % 2 == 0) ? outer : inner;
                pts[i] = new PointF((float)(cx + rad * Math.Cos(ang)), (float)(cy + rad * Math.Sin(ang)));
            }
            return pts;
        }
    }

    // ======================= 主题选择条 =======================
    internal sealed class ThemeStrip : Control
    {
        public string Current = "origin";
        public event EventHandler Picked;

        public ThemeStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint, true);
            BackColor = Palette.Bg;
        }

        private Rectangle CellRect(int i, int n)
        {
            int left = 46;
            int totalW = Width - left;
            int cw = totalW / n;
            return new Rectangle(left + i * cw, 6, cw - 4, Height - 12);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            using (SolidBrush b = new SolidBrush(Palette.TextSub))
            using (Font f = new Font("Microsoft YaHei UI", 8.2f))
            {
                g.DrawString("外观", f, b, 0, Height / 2 - 8);
            }

            ThemePack[] list = ThemePacks.List;
            for (int i = 0; i < list.Length; i++)
            {
                Rectangle r = CellRect(i, list.Length);
                bool on = (list[i].Key == Current);

                using (GraphicsPath p = Shape.Round(r, 9))
                {
                    using (SolidBrush b = new SolidBrush(on ? Palette.Card : Palette.Soft)) { g.FillPath(b, p); }
                    using (Pen pen = new Pen(on ? Palette.Primary : Palette.Line, on ? 1.6f : 1f))
                    {
                        g.DrawPath(pen, p);
                    }
                }

                using (SolidBrush sb = new SolidBrush(list[i].Swatch))
                {
                    g.FillEllipse(sb, r.X + 8, r.Y + (r.Height - 12) / 2f, 12, 12);
                    using (Pen ring = new Pen(Color.FromArgb(48, 0, 0, 0), 1f))
                    {
                        g.DrawEllipse(ring, r.X + 8, r.Y + (r.Height - 12) / 2f, 12, 12);
                    }
                }

                using (SolidBrush tb = new SolidBrush(on ? Palette.TextMain : Palette.TextSub))
                using (Font f2 = new Font("Microsoft YaHei UI", 8f, on ? FontStyle.Bold : FontStyle.Regular))
                {
                    g.DrawString(list[i].Name, f2, tb,
                        new RectangleF(r.X + 25, r.Y + (r.Height - 15) / 2f, r.Width - 28, 15));
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            ThemePack[] list = ThemePacks.List;
            for (int i = 0; i < list.Length; i++)
            {
                if (CellRect(i, list.Length).Contains(e.Location))
                {
                    Current = list[i].Key;
                    Invalidate();
                    if (Picked != null) { Picked(this, EventArgs.Empty); }
                    return;
                }
            }
        }
    }

    // ======================= 控制面板 =======================
    internal sealed class LauncherForm : Form
    {
        private readonly SuiteHost host;
        private ToggleSwitch swDock;
        private ToggleSwitch swWidget;
        private ToggleSwitch swOrganizer;
#if MEMBER_TEST
        private Label lblMember;
        private PillButton btnMember;
#endif

        private ThemeStrip strip;
        private Bitmap appIcon;
        private Label lblHint;
        private bool building = true;

        private Point dragOffset;
        private bool dragging;

        public LauncherForm(SuiteHost host)
        {
            this.host = host;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            #if MEMBER_TEST
            ClientSize = new Size(560, 572);
#else
            ClientSize = new Size(560, 488);
#endif
            BackColor = Palette.Bg;
            DoubleBuffered = true;
            Font = new Font("Microsoft YaHei UI", 9f);
            Text = "桌面管家";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { }

            LoadAppIcon();
            BuildUi();
            building = false;
            RefreshStates();
        }

        private void BuildUi()
        {
            // 会员测试版多一张卡，下面的东西整体下移
            int extra = 0;
#if MEMBER_TEST
            extra = 84;
#endif
            // ---------- 标题栏 ----------
            Panel bar = new Panel();
            bar.Bounds = new Rectangle(0, 0, ClientSize.Width, 70);
            bar.BackColor = Palette.Bg;
            bar.MouseDown += OnBarDown;
            bar.MouseMove += OnBarMove;
            bar.MouseUp += OnBarUp;
            bar.Paint += OnBarPaint;
            Controls.Add(bar);

            Label title = new Label();
            title.Text = "桌面管家";
            title.Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold);
            title.ForeColor = Palette.TextMain;
            title.BackColor = Color.Transparent;
            title.AutoSize = false;
            title.Bounds = new Rectangle(66, 21, 220, 30);
            title.MouseDown += OnBarDown;
            title.MouseMove += OnBarMove;
            title.MouseUp += OnBarUp;
            bar.Controls.Add(title);

            Button close = MakeBarButton("✕", ClientSize.Width - 46, 22);
            close.Click += delegate { Hide(); };
            bar.Controls.Add(close);

            Button min = MakeBarButton("—", ClientSize.Width - 84, 22);
            min.Click += delegate { Hide(); };
            bar.Controls.Add(min);

            // ---------- 三张卡片 ----------
            AddCard(76, "◨", Color.FromArgb(120, 96, 232), "文档收纳挂件",
                "右侧玻璃面板：文件夹网格 + 按时间分组的文件", 0);
            AddCard(160, "▬", Color.FromArgb(40, 160, 220), "底部 Dock",
                "图标栏：左边常用、右边滚轮浏览，被遮挡时自动收起", 1);
            AddCard(244, "▤", Color.FromArgb(58, 130, 240), "桌面文件整理",
                "按类型把桌面文件归到文件夹，支持撤销和图标排列", 2);
#if MEMBER_TEST
            AddMemberCard(328);
#endif

            // ---------- 底部按钮 ----------
            PillButton startAll = new PillButton();
            startAll.Text = "全部启动";
            startAll.Primary = true;
            startAll.Bounds = new Rectangle(30, 400 + extra, 170, 42);
            startAll.Click += delegate { host.StartAll(); };
            Controls.Add(startAll);

            PillButton stopAll = new PillButton();
            stopAll.Text = "全部停止";
            stopAll.Bounds = new Rectangle(210, 400 + extra, 136, 42);
            stopAll.Click += delegate { host.StopAll(); };
            Controls.Add(stopAll);

            PillButton quit = new PillButton();
            quit.Text = "退出";
            quit.Bounds = new Rectangle(356, 400 + extra, 54, 42);
            quit.Font = new Font("Microsoft YaHei UI", 9f);
            quit.Click += delegate { host.QuitAll(); };
            Controls.Add(quit);

            PillButton donate = new PillButton();
            donate.Text = "请我喝一杯";
            donate.Soft = true;
            donate.Bounds = new Rectangle(420, 400 + extra, 110, 42);
            donate.Click += delegate { DonateForm.Open(this); };
            Controls.Add(donate);

            lblHint = new Label();
            lblHint.Text = "";
            lblHint.ForeColor = Palette.TextSub;
            lblHint.BackColor = Color.Transparent;
            lblHint.AutoSize = false;
            lblHint.Bounds = new Rectangle(30, 452 + extra, 500, 18);
            lblHint.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(lblHint);

            // ---------- 外观主题 ----------
            strip = new ThemeStrip();
            strip.Bounds = new Rectangle(30, 340 + extra, 500, 46);
            strip.Current = host.ThemeKey;
            strip.Picked += delegate { host.ApplyTheme(strip.Current, true); };
            Controls.Add(strip);
        }

        private Button MakeBarButton(string text, int x, int y)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Palette.Bg;
            b.ForeColor = Palette.TextSub;
            b.Font = new Font("Microsoft YaHei UI", 10f);
            b.Bounds = new Rectangle(x, y, 30, 26);
            b.Cursor = Cursors.Hand;
            b.TabStop = false;
            return b;
        }

        private void AddCard(int y, string glyph, Color accent, string name, string desc, int kind)
        {
            RoundCard card = new RoundCard();
            card.Bounds = new Rectangle(30, y, 500, 84);
            Controls.Add(card);

            IconBadge badge = new IconBadge();
            badge.Glyph = glyph;
            badge.Kind = kind;
            badge.Accent = accent;
            badge.Bounds = new Rectangle(18, 19, 46, 46);
            card.Controls.Add(badge);

            Label lbl = new Label();
            lbl.Text = name;
            lbl.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            lbl.ForeColor = Palette.TextMain;
            lbl.BackColor = Palette.Card;
            lbl.AutoSize = false;
            lbl.Bounds = new Rectangle(80, 16, 300, 24);
            card.Controls.Add(lbl);

            Label sub = new Label();
            sub.Text = desc;
            sub.ForeColor = Palette.TextSub;
            sub.BackColor = Palette.Card;
            sub.AutoSize = false;
            sub.Bounds = new Rectangle(80, 44, 330, 22);
            card.Controls.Add(sub);

            ToggleSwitch sw = new ToggleSwitch();
            sw.Bounds = new Rectangle(430, 28, 50, 28);
            card.Controls.Add(sw);

            if (kind == 0)
            {
                swWidget = sw;
                sw.Toggled += delegate
                {
                    if (building) { return; }
#if MEMBER_TEST
                    if (sw.On && !MemberGate.Allow(this)) { RefreshStates(); return; }
#endif
                    if (sw.On) { host.StartWidget(); } else { host.StopWidget(); }
                };
            }
            else if (kind == 1)
            {
                swDock = sw;
                sw.Toggled += delegate
                {
                    if (building) { return; }
#if MEMBER_TEST
                    if (sw.On && !MemberGate.Allow(this)) { RefreshStates(); return; }
#endif
                    if (sw.On) { host.StartDock(); } else { host.StopDock(); }
                };
            }
            else if (kind == 2)
            {
                swOrganizer = sw;
                sw.Toggled += delegate
                {
                    if (building) { return; }
#if MEMBER_TEST
                    if (sw.On && !MemberGate.Allow(this)) { RefreshStates(); return; }
#endif
                    // 整理工具是独立窗口，开关就是「打开 / 关掉」
                    host.ToggleOrganizer();
                };
            }

        }

#if MEMBER_TEST
        // ---------------- 会员卡（只有会员测试版编译进来） ----------------
        private void AddMemberCard(int y)
        {
            RoundCard card = new RoundCard();
            card.Bounds = new Rectangle(30, y, 500, 84);
            Controls.Add(card);

            IconBadge badge = new IconBadge();
            badge.Glyph = "★";
            badge.Kind = 3;
            badge.Accent = Color.FromArgb(226, 154, 40);
            badge.Bounds = new Rectangle(18, 19, 46, 46);
            card.Controls.Add(badge);

            Label lbl = new Label();
            lbl.Text = MemberStore.CardTitle;
            lbl.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            lbl.ForeColor = Palette.TextMain;
            lbl.BackColor = Palette.Card;
            lbl.AutoSize = false;
            lbl.Bounds = new Rectangle(80, 16, 300, 24);
            card.Controls.Add(lbl);

            lblMember = new Label();
            lblMember.Text = MemberStore.StatusText;
            lblMember.ForeColor = Palette.TextSub;
            lblMember.BackColor = Palette.Card;
            lblMember.AutoSize = false;
            lblMember.Bounds = new Rectangle(80, 44, 320, 22);
            card.Controls.Add(lblMember);

            btnMember = new PillButton();
            btnMember.Primary = true;
            btnMember.Text = MemberStore.IsActive ? "续费" : "开通";
            btnMember.Font = new Font("Microsoft YaHei UI", 8.6f);
            btnMember.Bounds = new Rectangle(398, 27, 84, 30);
            btnMember.BackColor = Palette.Card;
            btnMember.Click += delegate { OpenMemberDialog(); };
            card.Controls.Add(btnMember);
        }

        private void OpenMemberDialog()
        {
            MemberStore.Reload();
            using (SubscriptionForm dlg = new SubscriptionForm())
            {
                dlg.ShowDialog(this);
            }
            MemberStore.Reload();
            RefreshStates();
        }
#endif

        public void Rebuild()
        {
            building = true;
            SuspendLayout();
            for (int i = Controls.Count - 1; i >= 0; i--)
            {
                Control c = Controls[i];
                Controls.RemoveAt(i);
                c.Dispose();
            }
            backColorApply();
            LoadAppIcon();
            BuildUi();
            building = false;
            RefreshStates();
            ResumeLayout();
        }

        private void backColorApply()
        {
            BackColor = Palette.Bg;
        }

        public void RefreshStates()
        {
            building = true;
            if (swDock != null) { swDock.On = host.DockOn; }
            if (swWidget != null) { swWidget.On = host.WidgetOn; }
            if (swOrganizer != null) { swOrganizer.On = host.OrganizerOn; }

            if (strip != null) { strip.Current = host.ThemeKey; strip.Invalidate(); }
#if MEMBER_TEST
            if (lblMember != null) { lblMember.Text = MemberStore.StatusText; }
            if (btnMember != null)
            {
                btnMember.Text = MemberStore.IsActive ? "续费" : "开通";
                btnMember.Invalidate();
            }
#endif
            building = false;

            StringBuilder sb = new StringBuilder();
            sb.Append("整理 ");
            sb.Append(host.OrganizerOn ? "已打开" : "已关闭");
            sb.Append("　·　Dock ");
            sb.Append(host.DockOn ? "运行中" : "已关闭");
            sb.Append("　·　挂件 ");
            sb.Append(host.WidgetOn ? "运行中" : "已关闭");

            sb.Append("　·　设置存于本地 DeskTidy 目录");
            if (lblHint != null) { lblHint.Text = sb.ToString(); }
        }

        // ---------------- 标题栏绘制与拖动 ----------------
        private void LoadAppIcon()
        {
            try
            {
                Stream s = GetType().Assembly.GetManifestResourceStream("DeskSuite.AppIcon.ico");
                if (s != null)
                {
                    using (s)
                    {
                        byte[] all = new byte[s.Length];
                        int read = 0;
                        while (read < all.Length)
                        {
                            int n = s.Read(all, read, all.Length - read);
                            if (n <= 0) { break; }
                            read += n;
                        }
                        appIcon = IconFromIcoBytes(all);
                    }
                }
            }
            catch (Exception) { }

            if (appIcon == null)
            {
                try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath).ToBitmap(); }
                catch (Exception) { }
            }
        }

        // 直接从 ICO 容器里取最大的 PNG 条目，避免 Icon.ToBitmap 丢 alpha
        private static Bitmap IconFromIcoBytes(byte[] all)
        {
            if (all == null || all.Length < 22) { return null; }

            int count = BitConverter.ToUInt16(all, 4);
            int bestOff = 0, bestSize = 0, bestPix = -1;

            for (int i = 0; i < count; i++)
            {
                int o = 6 + i * 16;
                if (o + 16 > all.Length) { break; }
                int px = all[o] == 0 ? 256 : (int)all[o];
                int size = BitConverter.ToInt32(all, o + 8);
                int off = BitConverter.ToInt32(all, o + 12);
                if (size <= 0 || off <= 0 || off + size > all.Length) { continue; }
                if (px > bestPix) { bestPix = px; bestOff = off; bestSize = size; }
            }
            if (bestSize <= 0) { return null; }

            using (MemoryStream ms = new MemoryStream(all, bestOff, bestSize))
            {
                using (Image img = Image.FromStream(ms))
                {
                    Bitmap bmp = new Bitmap(256, 256, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.DrawImage(img, new Rectangle(0, 0, 256, 256));
                    }
                    return bmp;
                }
            }
        }

        private void OnBarPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle badge = new Rectangle(24, 22, 28, 28);

            if (appIcon != null)
            {
                using (GraphicsPath p = Shape.Round(badge, 9))
                {
                    Region old = g.Clip;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SetClip(p, CombineMode.Intersect);
                    g.DrawImage(appIcon, badge);
                    g.Clip = old;
                }
                using (GraphicsPath p = Shape.Round(badge, 9))
                using (Pen pen = new Pen(Color.FromArgb(28, 0, 0, 0), 1f))
                {
                    g.DrawPath(pen, p);
                }
                return;
            }

            using (GraphicsPath p = Shape.Round(badge, 9))
            {
                using (SolidBrush b = new SolidBrush(Palette.Primary)) { g.FillPath(b, p); }
            }
            using (SolidBrush wb = new SolidBrush(Color.White))
            {
                g.FillRectangle(wb, new Rectangle(31, 30, 6, 6));
                g.FillRectangle(wb, new Rectangle(39, 30, 6, 6));
                g.FillRectangle(wb, new Rectangle(31, 38, 6, 6));
            }
        }

        private void OnBarDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { return; }
            dragging = true;
            Control c = (Control)sender;
            dragOffset = new Point(c.PointToScreen(e.Location).X - Left, c.PointToScreen(e.Location).Y - Top);
        }

        private void OnBarMove(object sender, MouseEventArgs e)
        {
            if (!dragging) { return; }
            Control c = (Control)sender;
            Point sp = c.PointToScreen(e.Location);
            Location = new Point(sp.X - dragOffset.X, sp.Y - dragOffset.Y);
        }

        private void OnBarUp(object sender, MouseEventArgs e)
        {
            dragging = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(Palette.Line, 1f))
            {
                g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 关面板不退出程序，缩到托盘
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }
    }
}
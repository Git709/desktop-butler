using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using DeskUI;

namespace DeskDock
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool created = false;
            System.Threading.Mutex mutex = new System.Threading.Mutex(true, "DeskTidy_Dock_SingleInstance", out created);

            // 调试用：导出 Dock 画面快照后退出
            if (args != null && args.Length >= 2 && args[0] == "--snapshot")
            {
                if (!created) { return; }
                Application.EnableVisualStyles();
                DockForm snap = new DockForm();
                snap.Show();
                // 等后台把图标抽完，快照才不会是一排占位方块
                for (int i = 0; i < 120; i++)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(40);
                    if (i > 10 && !snap.HasPendingIcons()) { break; }
                }
                Application.DoEvents();
                int hover = -1;
                if (args.Length >= 3) { int.TryParse(args[2], out hover); }
                float scroll = -1f;
                if (args.Length >= 4) { float.TryParse(args[3], out scroll); }
                snap.SaveSnapshot(args[1], hover, scroll);
                snap.Close();
                GC.KeepAlive(mutex);
                return;
            }

            if (!created) { return; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new DockForm());
            GC.KeepAlive(mutex);
        }
    }

    internal sealed class DockItem
    {
        public string Path;
        public string Name;
        public Bitmap Icon;
        public float Scale = 1f;
        public float Target = 1f;
        public bool Pinned;     // 左侧常用区
        public float Left;      // 布局缓存：未缩放的左边界
    }

    // ================= 外观主题 =================
    internal sealed class DockTheme
    {
        public string Key;
        public string Name;
        public Color BgTop;
        public Color BgBottom;
        public bool Gradient;
        public float Radius;        // 逻辑像素，乘 dpi
        public Color BorderColor;
        public int BorderAlpha;
        public int TopSheen;        // 顶部高光强度
        public bool Noise;          // 磨砂颗粒
        public bool LightBase;      // 浅色底（箭头、投影要反过来）
        public bool IconShadow;     // 图标投影
        public Color GlowColor;
        public int GlowAlpha;
    }

    internal static class DockThemes
    {
        public static readonly DockTheme[] List = new DockTheme[]
        {
            new DockTheme
            {
                Key = "origin", Name = "橘子毛玻璃（浅色）",
                BgTop = Color.FromArgb(170, 252, 252, 255), BgBottom = Color.FromArgb(142, 236, 241, 251),
                Gradient = true, Radius = 26f,
                BorderColor = Color.FromArgb(255, 255, 255), BorderAlpha = 168,
                TopSheen = 92, Noise = true, LightBase = true, IconShadow = true,
                GlowColor = Color.FromArgb(255, 255, 255), GlowAlpha = 0
            },
            new DockTheme
            {
                Key = "frost", Name = "深色毛玻璃",
                BgTop = Color.FromArgb(152, 46, 50, 62), BgBottom = Color.FromArgb(132, 26, 29, 38),
                Gradient = true, Radius = 24f,
                BorderColor = Color.FromArgb(255, 255, 255), BorderAlpha = 78,
                TopSheen = 36, Noise = true, LightBase = false, IconShadow = true,
                GlowColor = Color.FromArgb(0, 0, 0), GlowAlpha = 0
            },
            new DockTheme
            {
                Key = "classic", Name = "经典深色玻璃",
                BgTop = Color.FromArgb(210, 32, 35, 44), BgBottom = Color.FromArgb(196, 20, 22, 30),
                Gradient = true, Radius = 16f,
                BorderColor = Color.FromArgb(255, 255, 255), BorderAlpha = 46,
                TopSheen = 0, Noise = false, LightBase = false, IconShadow = false,
                GlowColor = Color.FromArgb(0, 0, 0), GlowAlpha = 0
            },
            new DockTheme
            {
                Key = "flat", Name = "极简扁平",
                BgTop = Color.FromArgb(244, 30, 32, 40), BgBottom = Color.FromArgb(244, 30, 32, 40),
                Gradient = false, Radius = 18f,
                BorderColor = Color.FromArgb(255, 255, 255), BorderAlpha = 14,
                TopSheen = 0, Noise = false, LightBase = false, IconShadow = false,
                GlowColor = Color.FromArgb(0, 0, 0), GlowAlpha = 0
            },
            new DockTheme
            {
                Key = "neon", Name = "霓虹渐变",
                BgTop = Color.FromArgb(234, 126, 94, 255), BgBottom = Color.FromArgb(234, 50, 132, 255),
                Gradient = true, Radius = 22f,
                BorderColor = Color.FromArgb(255, 214, 200, 255), BorderAlpha = 150,
                TopSheen = 48, Noise = true, LightBase = false, IconShadow = true,
                GlowColor = Color.FromArgb(255, 132, 100, 255), GlowAlpha = 92
            },
            new DockTheme
            {
                Key = "paper", Name = "纯白卡片",
                BgTop = Color.FromArgb(238, 252, 252, 254), BgBottom = Color.FromArgb(232, 238, 240, 246),
                Gradient = true, Radius = 20f,
                BorderColor = Color.FromArgb(255, 120, 128, 145), BorderAlpha = 66,
                TopSheen = 0, Noise = false, LightBase = true, IconShadow = true,
                GlowColor = Color.FromArgb(0, 0, 0), GlowAlpha = 24
            }
        };

        public static DockTheme Get(string key)
        {
            for (int i = 0; i < List.Length; i++)
            {
                if (List[i].Key == key) { return List[i]; }
            }
            return List[0];
        }
    }

    internal sealed class DockForm : Form
    {
        // ---- 96 DPI 基准尺寸 ----
        private const int BASE_ICON = 48;
        private const int BASE_GAP = 8;
        private const int BASE_MARGIN = 22;
        private const int BASE_BOTTOM = 12;
        private const float MAX_SCALE = 1.55f;

        private float dpi = 1f;
        private int iconBase = BASE_ICON;
        private int gap = BASE_GAP;
        private int marginX = BASE_MARGIN;
        private int bottomPad = BASE_BOTTOM;

        private readonly List<DockItem> items = new List<DockItem>();
        private readonly Timer timer = new Timer();
        private Bitmap canvas;
        private bool ready;
        private int contentW;
        private float scrollX;
        private float scrollTarget;
        private Point lastMouse = Point.Empty;
        private DockTheme theme = DockThemes.Get("origin");
        private static Bitmap noiseTile;
        private IMessageFilter wheelFilter;

        // 图标后台加载：先空着，抽到一张刷一帧
        private readonly List<DockItem> iconPending = new List<DockItem>();
        private readonly object iconLock = new object();
        private bool iconWorking;
        private volatile bool iconDirty;

        // ---- 被窗口遮挡时自动隐藏 ----
        private bool autoHide = true;
        // ---- 不用时自动沉下去（留一条边，鼠标贴底边唤出）----
        private bool idleHide = true;
        private DateTime lastNearDock = DateTime.MinValue;
        private bool menuOpen;

        // ---- 拖入（桌面上拖过来的图标）/ 拖出（从 Dock 上拖走即移除）----
        private bool dropHot;      // 有外部图标悬在 Dock 上方
        private bool dragArmed;    // 在图标上按下了左键
        private bool dragOut;      // 已经拖离 Dock
        private bool dragMoved;    // 已经在图标上拖动了（还没离开 Dock）
        private Point dropPos;     // 外部文件拖进来时鼠标在窗口内的位置
        private int dragIdx = -1;
        private Point dragFrom;

        // ---- 悬停名牌 ----
        private DockTip tip;
        private System.Windows.Forms.Timer tipTimer;
        private int tipIdx = -1;
        private int normalX;
        private int normalY;
        private int normalW;
        private int normalH;
        private float hideOffsetF;
        private float hideTargetF;
        private int hideTick;
        private byte curAlpha = 255;
        private byte targetAlpha = 255;
        private int slideDist;

        // 整合版注入：开机自启交给主程序统一管理
        internal static Func<bool> AutoRunQuery;
        internal static Action<bool> AutoRunApply;

        // ================= Win32 =================
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst,
            ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint cb, uint flags);
        [DllImport("shell32.dll", EntryPoint = "#727")]
        private static extern int SHGetImageList(int iImageList, ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IImageList ppv);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("user32.dll")] private static extern IntPtr GetTopWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder sb, int n);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int idx);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx; public int cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IImageList
        {
            [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
            [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, ref int pi);
            [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
            [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            [PreserveSig] int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
            [PreserveSig] int Draw(IntPtr pimldp);
            [PreserveSig] int Remove(int i);
            [PreserveSig] int GetIcon(int i, int flags, ref IntPtr picon);
        }

        private const int ULW_ALPHA = 2;
        private const byte AC_SRC_ALPHA = 1;
        private const uint SHGFI_SYSICONINDEX = 0x4000;
        private const int SHIL_EXTRALARGE = 2;
        private const int SHIL_JUMBO = 4;
        private const int ILD_TRANSPARENT = 1;

        // ================= 配置 =================
        private static string ConfigDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskTidy");
            }
        }
        private static string ConfigFile { get { return Path.Combine(ConfigDir, "dock.txt"); } }
        private static string ThemeFile { get { return Path.Combine(ConfigDir, "dock-theme.txt"); } }
        private static string AutoHideFile { get { return Path.Combine(ConfigDir, "dock-autohide.txt"); } }
        private static string IdleHideFile { get { return Path.Combine(ConfigDir, "dock-idlehide.txt"); } }

        private void LoadIdleHide()
        {
            try
            {
                string f = IdleHideFile;
                if (!File.Exists(f)) { return; }
                idleHide = (File.ReadAllText(f, Encoding.UTF8).Trim() != "0");
            }
            catch (Exception) { }
        }

        private void SaveIdleHide()
        {
            try
            {
                if (!Directory.Exists(ConfigDir)) { Directory.CreateDirectory(ConfigDir); }
                File.WriteAllText(IdleHideFile, idleHide ? "1" : "0", Encoding.UTF8);
            }
            catch (Exception) { }
        }

        private void LoadAutoHide()
        {
            try
            {
                string f = AutoHideFile;
                if (!File.Exists(f)) { return; }
                string v = File.ReadAllText(f, Encoding.UTF8).Trim();
                autoHide = (v != "0");
            }
            catch (Exception) { }
        }

        private void SaveAutoHide()
        {
            try
            {
                if (!Directory.Exists(ConfigDir)) { Directory.CreateDirectory(ConfigDir); }
                File.WriteAllText(AutoHideFile, autoHide ? "1" : "0", Encoding.UTF8);
            }
            catch (Exception) { }
        }

        private void LoadTheme()
        {
            try
            {
                string f = ThemeFile;
                if (!File.Exists(f)) { return; }
                string key = File.ReadAllText(f, Encoding.UTF8).Trim();
                if (key.Length > 0) { theme = DockThemes.Get(key); }
            }
            catch (Exception) { }
        }

        private void SaveTheme()
        {
            try
            {
                if (!Directory.Exists(ConfigDir)) { Directory.CreateDirectory(ConfigDir); }
                File.WriteAllText(ThemeFile, theme.Key, Encoding.UTF8);
            }
            catch (Exception) { }
        }

        public DockForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            Text = "桌面 Dock";

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { }

            LoadTheme();
            LoadAutoHide();
            LoadIdleHide();
            LoadItems();

            timer.Interval = 16;
            timer.Tick += OnTick;

            // 桌面上的图标 / 快捷方式可以直接拖进来
            AllowDrop = true;
            DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effect = DragDropEffects.Copy;
                    dropPos = PointToClient(new Point(e.X, e.Y));
                    if (!dropHot) { dropHot = true; }
                    Render();
                }
                else { e.Effect = DragDropEffects.None; }
            };
            DragOver += delegate(object s, DragEventArgs e)
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effect = DragDropEffects.Copy;
                    Point np = PointToClient(new Point(e.X, e.Y));
                    if (np != dropPos) { dropPos = np; Render(); }
                }
            };
            DragLeave += delegate
            {
                if (dropHot) { dropHot = false; Render(); }
            };
            DragDrop += OnFilesDropped;

            // 鼠标停在图标上 240ms 弹一个小名牌，方便分辨同款软件的不同版本
            tipTimer = new System.Windows.Forms.Timer();
            tipTimer.Interval = 240;
            tipTimer.Tick += delegate { tipTimer.Stop(); ShowTipNow(); };

            // 让滚轮在窗口未激活时也能生效
            wheelFilter = new WheelRouter(this);
            Application.AddMessageFilter(wheelFilter);
        }

        // 由控制面板统一切换外观
        internal void SetTheme(string key)
        {
            theme = DockThemes.Get(key);
            SaveTheme();
            Render();
        }

        internal static void Trace(string msg)
        {
            try
            {
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "dock-trace.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg + "\r\n", Encoding.UTF8);
            }
            catch (Exception) { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (wheelFilter != null)
            {
                Application.RemoveMessageFilter(wheelFilter);
                wheelFilter = null;
            }
            timer.Stop();
            HideTip();
            if (tip != null) { tip.Dispose(); tip = null; }
            if (tipTimer != null) { tipTimer.Dispose(); tipTimer = null; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            using (Graphics g = CreateGraphics())
            {
                dpi = g.DpiX / 96f;
            }
            if (dpi < 1f) dpi = 1f;
            if (dpi > 3f) dpi = 3f;
            iconBase = (int)(BASE_ICON * dpi);
            gap = (int)(BASE_GAP * dpi);
            marginX = (int)(BASE_MARGIN * dpi);
            bottomPad = (int)(BASE_BOTTOM * dpi);

            ready = true;
            Relayout();
            timer.Start();
        }

        // ================= 图标读取 =================
        private static string ResolveShortcut(string lnk)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return null;
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                    null, shell, new object[] { lnk });
                string target = (string)sc.GetType().InvokeMember("TargetPath",
                    System.Reflection.BindingFlags.GetProperty, null, sc, null);
                return target;
            }
            catch (Exception) { return null; }
        }

        private static Bitmap LoadShellIcon(string path)
        {
            try
            {
                SHFILEINFO info = new SHFILEINFO();
                IntPtr res = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), SHGFI_SYSICONINDEX);
                if (res == IntPtr.Zero) return null;

                Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");

                Bitmap bmp = IconFromList(iid, SHIL_JUMBO, info.iIcon);
                if (bmp == null) { bmp = IconFromList(iid, SHIL_EXTRALARGE, info.iIcon); }
                if (bmp == null) { return null; }

                // 没有 256px 资源的程序会把小图标贴在画布一角，裁掉空白后统一填满
                Bitmap cropped = CropToContent(bmp);
                if (!object.ReferenceEquals(cropped, bmp)) { bmp.Dispose(); }
                return cropped;
            }
            catch (Exception) { return null; }
        }

        private static Bitmap IconFromList(Guid iid, int listType, int index)
        {
            IImageList list = null;
            int hr = SHGetImageList(listType, ref iid, out list);
            if (hr != 0 || list == null) { return null; }

            IntPtr hIcon = IntPtr.Zero;
            int gh = list.GetIcon(index, ILD_TRANSPARENT, ref hIcon);
            if (gh != 0 || hIcon == IntPtr.Zero) { return null; }

            Bitmap bmp = IconToBitmap(hIcon);
            DestroyIcon(hIcon);
            return bmp;
        }

        // 裁掉四周全透明像素，输出正方形（留 3% 边距）
        private static Bitmap CropToContent(Bitmap src)
        {
            int w = src.Width;
            int h = src.Height;
            if (w < 2 || h < 2) return src;

            int minX = w, minY = h, maxX = -1, maxY = -1;
            BitmapData data = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = data.Stride;
            byte[] buf = new byte[stride * h];
            try { Marshal.Copy(data.Scan0, buf, 0, buf.Length); }
            finally { src.UnlockBits(data); }

            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    if (buf[row + x * 4 + 3] > 12)
                    {
                        if (x < minX) { minX = x; }
                        if (x > maxX) { maxX = x; }
                        if (y < minY) { minY = y; }
                        if (y > maxY) { maxY = y; }
                    }
                }
            }
            if (maxX < 0) return src;

            int cw = maxX - minX + 1;
            int ch = maxY - minY + 1;
            int side = Math.Max(cw, ch);
            int pad = Math.Max(1, side / 32);
            side = Math.Min(side + pad * 2, Math.Max(w, h));

            // 几乎没空白就不折腾，省一次重采样
            if (side >= w - 2 && side <= w + 2 && minX <= 2 && minY <= 2) return src;

            Bitmap dst = new Bitmap(side, side, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                int dx = (side - cw) / 2;
                int dy = (side - ch) / 2;
                g.DrawImage(src,
                    new Rectangle(dx, dy, cw, ch),
                    new Rectangle(minX, minY, cw, ch),
                    GraphicsUnit.Pixel);
            }
            return dst;
        }

        // HICON -> 32bpp 带 alpha 位图（SourceCopy 避免黑边）
        private static Bitmap IconToBitmap(IntPtr hIcon)
        {
            try
            {
                using (Icon ico = Icon.FromHandle(hIcon))
                {
                    int w = ico.Width;
                    int h = ico.Height;
                    if (w <= 0 || h <= 0) return null;
                    Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawIcon(ico, new Rectangle(0, 0, w, h));
                    }
                    return bmp;
                }
            }
            catch (Exception) { return null; }
        }

        // 图标一张要几十毫秒，丢给后台线程，先空着显示占位色块
        private void QueueIcon(DockItem it)
        {
            bool start = false;
            lock (iconLock)
            {
                iconPending.Add(it);
                if (!iconWorking) { iconWorking = true; start = true; }
            }
            if (!start) { return; }
            try
            {
                System.Threading.Thread t = new System.Threading.Thread(IconWorker);
                t.IsBackground = true;
                t.SetApartmentState(System.Threading.ApartmentState.STA);
                t.Start();
            }
            catch (Exception)
            {
                lock (iconLock) { iconWorking = false; }
            }
        }

        private void IconWorker()
        {
            while (true)
            {
                DockItem it;
                lock (iconLock)
                {
                    if (iconPending.Count == 0) { iconWorking = false; return; }
                    it = iconPending[0];
                    iconPending.RemoveAt(0);
                }
                try
                {
                    Bitmap bmp = LoadIcon(it.Path);
                    if (bmp != null)
                    {
                        it.Icon = bmp;
                        iconDirty = true;
                    }
                }
                catch (Exception) { }
            }
        }

        private static Bitmap LoadIcon(string path)
        {
            string target = path;
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string r = ResolveShortcut(path);
                if (!string.IsNullOrEmpty(r) && (File.Exists(r) || Directory.Exists(r))) { target = r; }
            }

            Bitmap bmp = LoadShellIcon(target);
            if (bmp == null) { bmp = LoadShellIcon(path); }
            if (bmp == null)
            {
                try
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(target))
                    {
                        if (ico != null) { bmp = IconToBitmap(ico.Handle); }
                    }
                }
                catch (Exception) { }
            }
            return bmp;
        }

        // ================= 配置读写 =================
        private const int MaxPinned = 5;      // 左侧常驻区最多 5 个
        private const int MaxOthers = 20;     // 右侧候选区最多存 20 个
        private const int TargetCount = MaxPinned + MaxOthers;   // 整个图标池上限 25 个
        private const int DefaultPinned = 5;  // 左侧常用区默认个数
        private const int OthersView = 10;    // 右侧一次只露出 10 个候选，其余藏在后面靠滚轮滑出

        private void LoadItems()
        {
            items.Clear();
            List<string> paths = new List<string>();
            List<bool> pins = new List<bool>();
            bool hadConfig = File.Exists(ConfigFile);

            if (File.Exists(ConfigFile))
            {
                string[] lines = File.ReadAllLines(ConfigFile, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string p = lines[i].Trim();
                    if (p.Length == 0 || p.StartsWith("#")) continue;
                    bool pin = false;
                    if (p.StartsWith("*"))
                    {
                        pin = true;
                        p = p.Substring(1).Trim();
                    }
                    paths.Add(p);
                    pins.Add(pin);
                }
            }
            else
            {
                // 首次运行：取桌面前 20 个快捷方式
                try
                {
                    string[] lnks = Directory.GetFiles(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "*.lnk");
                    Array.Sort(lnks, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < lnks.Length && i < TargetCount; i++)
                    {
                        paths.Add(lnks[i]);
                        pins.Add(i < DefaultPinned);
                    }
                }
                catch (Exception) { }
            }

            bool changed = false;
            string deskRoot = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

            for (int i = 0; i < paths.Count; i++)
            {
                string p = paths[i];
                if (!File.Exists(p) && !Directory.Exists(p))
                {
                    // 配置里的路径被挪走了（比如桌面整理把快捷方式收进了分类文件夹）：按文件名再找一次
                    string found = ResolveMissingPath(p, deskRoot);
                    if (found != null) { p = found; changed = true; }
                }
                if (!File.Exists(p) && !Directory.Exists(p)) continue;
                DockItem it = new DockItem();
                it.Path = p;
                it.Name = Path.GetFileNameWithoutExtension(p);
                it.Pinned = pins[i];
                items.Add(it);
                QueueIcon(it);
            }

            // 老配置里没有常用区标记，补一份
            bool anyPinned = false;
            for (int i = 0; i < items.Count; i++) { if (items[i].Pinned) { anyPinned = true; break; } }
            if (!anyPinned && items.Count > 0)
            {
                for (int i = 0; i < items.Count && i < DefaultPinned; i++) { items[i].Pinned = true; }
                changed = true;
            }

            // 首次运行（还没有 dock.txt）才用桌面快捷方式铺满；已有配置就完全按配置来，
            // 免得把用户拖出去删掉的图标又自动补回来
            if (!hadConfig && items.Count < TargetCount)
            {
                try
                {
                    string desk = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    string[] lnks = Directory.GetFiles(desk, "*.lnk");
                    Array.Sort(lnks, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < lnks.Length && items.Count < TargetCount; i++)
                    {
                        bool exists = false;
                        for (int k = 0; k < items.Count; k++)
                        {
                            if (string.Equals(items[k].Path, lnks[i], StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                        }
                        if (exists) continue;

                        DockItem it = new DockItem();
                        it.Path = lnks[i];
                        it.Name = Path.GetFileNameWithoutExtension(lnks[i]);
                        it.Pinned = false;
                        items.Add(it);
                        QueueIcon(it);
                        changed = true;
                    }
                }
                catch (Exception) { }
            }

            // 常用项统一排到最前面
            List<DockItem> ordered = new List<DockItem>();
            for (int i = 0; i < items.Count; i++) { if (items[i].Pinned) ordered.Add(items[i]); }
            for (int i = 0; i < items.Count; i++) { if (!items[i].Pinned) ordered.Add(items[i]); }
            items.Clear();
            items.AddRange(ordered);

            // 常驻区最多 5 个，多出来的下放到右侧滚动区
            int pinSeen = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (!items[i].Pinned) { continue; }
                pinSeen++;
                if (pinSeen > MaxPinned) { items[i].Pinned = false; changed = true; }
            }

            if (changed) { SaveCurrentConfig(); }
        }

        // 原路径不在了：在桌面、公共桌面的根目录和各两层子文件夹里按文件名找，
        // 找不到再忽略空格 / 大小写 / .exe 差异模糊匹配一次
        private static string ResolveMissingPath(string path, string deskRoot)
        {
            try
            {
                string name = Path.GetFileName(path);
                if (string.IsNullOrEmpty(name)) { return null; }

                List<string> dirs = SearchDirs(deskRoot);

                for (int i = 0; i < dirs.Count; i++)
                {
                    string c = Path.Combine(dirs[i], name);
                    if (File.Exists(c)) { return c; }
                }

                string want = FuzzyName(name);
                for (int i = 0; i < dirs.Count; i++)
                {
                    try
                    {
                        string[] files = Directory.GetFiles(dirs[i]);
                        for (int k = 0; k < files.Length; k++)
                        {
                            if (FuzzyName(Path.GetFileName(files[k])) == want) { return files[k]; }
                        }
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return null;
        }

        // 桌面 + 公共桌面 + 各自两层子文件夹
        private static List<string> SearchDirs(string deskRoot)
        {
            List<string> dirs = new List<string>();
            List<string> roots = new List<string>();
            if (!string.IsNullOrEmpty(deskRoot)) { roots.Add(deskRoot); }
            try
            {
                string pub = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
                if (!string.IsNullOrEmpty(pub)) { roots.Add(pub); }
            }
            catch (Exception) { }

            for (int i = 0; i < roots.Count; i++)
            {
                if (!Directory.Exists(roots[i])) { continue; }
                dirs.Add(roots[i]);
                try
                {
                    string[] subs = Directory.GetDirectories(roots[i]);
                    for (int k = 0; k < subs.Length; k++)
                    {
                        dirs.Add(subs[k]);
                        try
                        {
                            string[] subs2 = Directory.GetDirectories(subs[k]);
                            for (int m = 0; m < subs2.Length; m++) { dirs.Add(subs2[m]); }
                        }
                        catch (Exception) { }
                    }
                }
                catch (Exception) { }
            }
            return dirs;
        }

        // 只留字母数字和中文，去掉空格 / 点 / 下划线 / 连字符 / 扩展名
        private static string FuzzyName(string name)
        {
            string s = (name ?? "").ToLowerInvariant();
            if (s.EndsWith(".lnk")) { s = s.Substring(0, s.Length - 4); }
            else if (s.EndsWith(".exe")) { s = s.Substring(0, s.Length - 4); }
            else if (s.EndsWith(".url")) { s = s.Substring(0, s.Length - 4); }
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == ' ' || c == '.' || c == '_' || c == '-' || c == '(' || c == ')') { continue; }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private void SaveConfig(List<string> paths, List<bool> pins)
        {
            try
            {
                if (!Directory.Exists(ConfigDir)) { Directory.CreateDirectory(ConfigDir); }
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# 桌面 Dock 图标清单：一行一个路径，删掉一行即移除图标");
                sb.AppendLine("# 行首加 * 表示放在左边常用区，不加则在右边滚动区");
                for (int i = 0; i < paths.Count; i++)
                {
                    if (pins[i]) { sb.Append("*"); }
                    sb.AppendLine(paths[i]);
                }
                File.WriteAllText(ConfigFile, sb.ToString(), new UTF8Encoding(true));
            }
            catch (Exception) { }
        }

        private void SaveCurrentConfig()
        {
            List<string> paths = new List<string>();
            List<bool> pins = new List<bool>();
            for (int i = 0; i < items.Count; i++)
            {
                paths.Add(items[i].Path);
                pins.Add(items[i].Pinned);
            }
            SaveConfig(paths, pins);
        }

        // ================= 布局 =================
        private float pinnedW;
        private float othersW;
        private float othersViewW;
        private float othersStartX;
        private float dividerW;
        private bool hasDivider;
        private float maxScrollX;

        private int TotalWidth
        {
            get
            {
                if (items.Count == 0) return (int)(200 * dpi);
                MeasureGroups();
                return (int)Math.Ceiling(marginX * 2 + pinnedW + dividerW + othersViewW);
            }
        }

        private void MeasureGroups()
        {
            int n1 = 0, n2 = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Pinned) { n1++; } else { n2++; }
            }

            int shown1 = Math.Min(n1, MaxPinned);
            int shown2 = Math.Min(n2, OthersView);

            pinnedW = shown1 > 0 ? shown1 * iconBase + (shown1 - 1) * gap : 0;
            othersW = n2 > 0 ? n2 * iconBase + (n2 - 1) * gap : 0;
            othersViewW = shown2 > 0 ? shown2 * iconBase + (shown2 - 1) * gap : 0;
            hasDivider = n1 > 0 && n2 > 0;
            dividerW = hasDivider ? (float)(12 * dpi) : 0f;
            othersStartX = marginX + pinnedW + dividerW;
        }

        // 计算每个图标的左边界：常用区固定，其他区跟随滚动
        private void LayoutItems()
        {
            MeasureGroups();
            float x = marginX;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Pinned)
                {
                    items[i].Left = x;
                    x += iconBase + gap;
                }
            }
            float ox = othersStartX - scrollX;
            for (int i = 0; i < items.Count; i++)
            {
                if (!items[i].Pinned)
                {
                    items[i].Left = ox;
                    ox += iconBase + gap;
                }
            }
        }

        private int TotalHeight
        {
            get { return (int)(iconBase * MAX_SCALE) + bottomPad + (int)(8 * dpi); }
        }

        private void Relayout()
        {
            if (!ready) return;

            MeasureGroups();
            contentW = (int)Math.Ceiling(marginX * 2 + pinnedW + dividerW + othersViewW);
            int h = TotalHeight;

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int maxW = (int)(wa.Width * 0.72);
            if (maxW > wa.Width - (int)(40 * dpi)) { maxW = wa.Width - (int)(40 * dpi); }
            if (maxW < (int)(320 * dpi)) { maxW = (int)(320 * dpi); }

            int w = contentW;
            if (w > maxW) { w = maxW; }

            // 只有右侧其他区滚动，左侧常驻区始终完整显示；
            // 右侧只露 OthersView 个，剩下的藏在后面靠滚轮滑出来
            maxScrollX = Math.Max(0f, othersW - othersViewW);
            float step = iconBase + gap;
            if (maxScrollX > 0f)
            {
                int maxIdx = (int)Math.Round(maxScrollX / step);
                maxScrollX = maxIdx * step;
            }
            if (scrollTarget > maxScrollX) { scrollTarget = maxScrollX; }
            if (scrollX > maxScrollX) { scrollX = maxScrollX; }

            int x = wa.Left + (wa.Width - w) / 2;
            int y = wa.Bottom - h - (int)(4 * dpi);

            normalX = x;
            normalY = y;
            normalW = w;
            normalH = h;
            slideDist = h + (int)(14 * dpi);
            ApplyPosition();
            LayoutItems();
            Render();
        }

        // 位置 = 基准位置 + 隐藏偏移（向下滑出屏幕）
        private void ApplyPosition()
        {
            if (!ready) { return; }
            int y = normalY + (int)Math.Round(hideOffsetF);
            if (Left != normalX || Top != y || Width != normalW || Height != normalH)
            {
                Bounds = new Rectangle(normalX, y, normalW, normalH);
            }
        }

        // 第 i 个图标中心 X（含滚动偏移）
        private float CenterX(int i)
        {
            return items[i].Left + iconBase / 2f;
        }

        // 常驻区 / 候选区的分界线：有分隔线就用分隔线，没有就按可见图标的中点分
        private float ZoneSplitX()
        {
            if (hasDivider) { return marginX + pinnedW + dividerW / 2f; }
            float iconsW = pinnedW + othersViewW;
            if (iconsW <= 0f) { return marginX + iconBase; }
            return marginX + iconsW / 2f;
        }

        private bool PointInPinnedZone(Point p)
        {
            return p.X < ZoneSplitX();
        }

        private RectangleF PinnedZoneRect()
        {
            float top = Height - bottomPad - iconBase - 6f * dpi;
            float h = iconBase + 12f * dpi;
            float w = Math.Max(iconBase + 8f * dpi, pinnedW + 8f * dpi);
            return new RectangleF(marginX - 4f * dpi, top, w, h);
        }

        private RectangleF OthersZoneRect()
        {
            float top = Height - bottomPad - iconBase - 6f * dpi;
            float h = iconBase + 12f * dpi;
            float x = hasDivider ? othersStartX - 4f * dpi : marginX + pinnedW + 4f * dpi;
            float w = Math.Max(iconBase + 8f * dpi, othersViewW + 8f * dpi);
            if (x + w > Width - 2f * dpi) { w = Width - 2f * dpi - x; }
            if (w < iconBase) { w = iconBase; }
            return new RectangleF(x, top, w, h);
        }

        // 正在往里拖 / 拖图标换区时，把落点所属的分区高亮出来
        private void DrawZoneHighlight(Graphics g, RectangleF zone)
        {
            using (GraphicsPath hp = RoundRect(zone, 12f * dpi))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(34, 70, 140, 255))) { g.FillPath(b, hp); }
                using (Pen p = new Pen(Color.FromArgb(230, 70, 140, 255), Math.Max(1.4f, 1.8f * dpi)))
                {
                    p.DashStyle = DashStyle.Dash;
                    g.DrawPath(p, hp);
                }
            }
        }

        private RectangleF ItemRect(int i)
        {
            float s = items[i].Scale;
            float size = iconBase * s;
            float cx = CenterX(i);
            float bottom = Height - bottomPad;
            return new RectangleF(cx - size / 2f, bottom - size, size, size);
        }

        // ================= 动画 =================
        private void OnTick(object sender, EventArgs e)
        {
            if (!ready) return;
            bool dirty = false;

            // 滚动动画
            float ds = scrollTarget - scrollX;
            if (Math.Abs(ds) > 0.4f)
            {
                scrollX += ds * 0.30f;
                dirty = true;
                if (lastMouse != Point.Empty) { UpdateHover(lastMouse); }
            }
            else if (scrollX != scrollTarget)
            {
                scrollX = scrollTarget;
                dirty = true;
                if (lastMouse != Point.Empty) { UpdateHover(lastMouse); }
            }

            for (int i = 0; i < items.Count; i++)
            {
                DockItem it = items[i];
                float diff = it.Target - it.Scale;
                if (Math.Abs(diff) > 0.003f)
                {
                    it.Scale += diff * 0.30f;
                    dirty = true;
                }
                else if (it.Scale != it.Target)
                {
                    it.Scale = it.Target;
                    dirty = true;
                }
            }
            StepAutoHide(ref dirty);

            // 名牌开着但鼠标已经离开 Dock（或鼠标落到别的窗口上）就收起来
            if (tip != null && !tip.IsDisposed && tip.Visible)
            {
                Point cp = Cursor.Position;
                if (!Bounds.Contains(cp) && !tip.Bounds.Contains(cp)) { HideTip(); }
            }

            if (iconDirty) { iconDirty = false; dirty = true; }
            if (dirty) { Render(); }
        }

        // ---------- 自动隐藏 ----------
        private static string ClassOf(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(256);
            GetClassNameW(h, sb, 256);
            return sb.ToString();
        }

        // Dock 所在区域下方是否有别的窗口占据（最大化窗口、全屏播放器等）
        private bool CoveredByOtherWindow()
        {
            if (!ready || normalW <= 0 || normalH <= 0) { return false; }

            Rectangle me = new Rectangle(normalX, normalY, normalW, normalH);
            uint myPid = (uint)Process.GetCurrentProcess().Id;

            IntPtr h = GetTopWindow(IntPtr.Zero);
            int guard = 0;
            while (h != IntPtr.Zero && guard++ < 300)
            {
                if (IsWindowVisible(h) && !IsIconic(h))
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid != myPid)
                    {
                        string cls = ClassOf(h);
                        if (cls != "Progman" && cls != "WorkerW" && cls != "Shell_TrayWnd" &&
                            cls != "Shell_Second_TrayWnd" && cls != "Windows.UI.Core.CoreWindow" &&
                            cls != "MultitaskingViewFrame" && cls != "ForegroundStaging" &&
                            cls != "Shell_InputSwitchTopLevelWindow" && cls != "CEF-OSC-WIDGET" &&
                            cls != "NVIDIA Overlay" && cls != "XamlExplorerHostIslandWindow" &&
                            cls != "Windows.Internal.Shell.TabProxyWindow" &&
                            cls != "ApplicationManager_DesktopShellWindow" && cls != "TaskListThumbnailWnd" &&
                            cls != "MediaPlayerOverlayWnd" && cls != "Chrome_SystemMessageWindow")
                        {
                            int ex = GetWindowLong(h, GWL_EXSTYLE);
                            // 点击穿透的假窗口（显卡驱动 / 录屏 / 输入法浮层）不算遮挡
                            if ((ex & WS_EX_TRANSPARENT) == 0 && (ex & WS_EX_TOOLWINDOW) == 0)
                            {
                                RECT r;
                                if (GetWindowRect(h, out r))
                                {
                                    int ow = r.Right - r.Left;
                                    int oh = r.Bottom - r.Top;
                                    if (ow > 40 && oh > 40)
                                    {
                                        Rectangle o = new Rectangle(r.Left, r.Top, ow, oh);
                                        Rectangle it = Rectangle.Intersect(me, o);
                                        if (it.Width > 0 && it.Height > 0)
                                        {
                                            double cov = (double)it.Width * it.Height /
                                                ((double)me.Width * me.Height);
                                            if (cov > 0.45) { return true; }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                h = GetWindow(h, 2); // GW_HWNDNEXT
            }
            return false;
        }

        private void EvaluateAutoHide()
        {
            if (!ready) { return; }

            // 正在拖图标进 / 出 Dock：别自动沉下去，也别收起来
            if (dragArmed || dragOut || dragMoved || dropHot)
            {
                lastNearDock = DateTime.Now;
                hideTargetF = 0f;
                targetAlpha = 255;
                if (!Visible) { Visible = true; Present(); }
                return;
            }

            POINT p;
            GetCursorPos(out p);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;

            Rectangle zone = new Rectangle(normalX - (int)(10 * dpi), normalY - (int)(12 * dpi),
                normalW + (int)(20 * dpi), normalH + (int)(26 * dpi));
            bool nearDock = zone.Contains(p.X, p.Y);
            if (nearDock) { lastNearDock = DateTime.Now; }

            bool atEdge = p.Y >= wa.Bottom - (int)(4 * dpi) &&
                          p.X >= normalX && p.X <= normalX + normalW;

            bool covered = CoveredByOtherWindow();
            bool alreadyHidden = (hideTargetF > 0f);
            float hideF = 0f;
            byte alpha = 255;

            if (covered)
            {
                // 被窗口压住：收得干净一点，只认「鼠标贴到底边」
                bool wake = alreadyHidden ? atEdge : (nearDock || atEdge);
                if (!wake)
                {
                    hideF = slideDist;
                    alpha = 0;
                }
            }
            else if (idleHide && !nearDock && !atEdge &&
                     (DateTime.Now - lastNearDock).TotalSeconds > 2.5 &&
                     !HasOpenMenu())
            {
                // 平时没人用：沉下去只留一条边，鼠标贴底边或靠近就升起来
                hideF = slideDist - (int)(7 * dpi);
                alpha = 190;
            }

            hideTargetF = hideF;
            targetAlpha = alpha;

            if (hideF <= 0f && !Visible) { Visible = true; Present(); }
        }

        // 右键菜单还开着的时候别把 Dock 沉下去
        private bool HasOpenMenu()
        {
            return menuOpen;
        }

        private void StepAutoHide(ref bool dirty)
        {
            if (!autoHide && !idleHide) { hideTargetF = 0f; targetAlpha = 255; }

            hideTick++;
            if (hideTick % 8 == 0) { EvaluateAutoHide(); }

            float dh = hideTargetF - hideOffsetF;
            if (Math.Abs(dh) > 0.6f)
            {
                hideOffsetF += dh * 0.28f;
                if (hideOffsetF < 0.5f) { hideOffsetF = 0f; }
                dirty = true;
            }
            else if (hideOffsetF != hideTargetF)
            {
                hideOffsetF = hideTargetF;
                dirty = true;
            }

            float da = targetAlpha - curAlpha;
            if (Math.Abs(da) > 1.5f)
            {
                curAlpha = (byte)(curAlpha + da * 0.3f);
                dirty = true;
            }
            else if (curAlpha != targetAlpha)
            {
                curAlpha = targetAlpha;
                dirty = true;
            }

            if (dirty) { ApplyPosition(); }

            if (hideTargetF > 0f && hideOffsetF >= slideDist - 1f && curAlpha == 0 && Visible)
            {
                Visible = false;
                curAlpha = 0;
            }
        }

        // 滚轮：一格滚一个图标，右侧候选区跟着滑出来
        internal void HandleWheel(int delta)
        {
            if (maxScrollX <= 0f) { return; }
            HideTip();
            float step = iconBase + gap;
            int idx = (int)Math.Round(scrollTarget / step);
            if (delta > 0) { idx--; }
            else if (delta < 0) { idx++; }
            int maxIdx = (int)Math.Round(maxScrollX / step);
            if (idx < 0) { idx = 0; }
            if (idx > maxIdx) { idx = maxIdx; }
            scrollTarget = idx * step;
            if (scrollTarget > maxScrollX) { scrollTarget = maxScrollX; }
            timer.Start();
        }

        private void UpdateHover(Point p)
        {
            float range = 78f * dpi;
            for (int i = 0; i < items.Count; i++)
            {
                float d = (p.X - CenterX(i)) / range;
                float t = 1f + (MAX_SCALE - 1f) * (float)Math.Exp(-(d * d));
                if (t < 1f) t = 1f;
                items[i].Target = t;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!ready) return;
            lastMouse = e.Location;

            if (dragArmed && (Control.MouseButtons & MouseButtons.Left) != 0)
            {
                int dx = e.X - dragFrom.X;
                int dy = e.Y - dragFrom.Y;
                int lim = (int)(6 * dpi);
                if (!dragMoved && dx * dx + dy * dy > lim * lim) { dragMoved = true; }

                bool outside = dragMoved && !ClientRectangle.Contains(e.Location);
                if (outside != dragOut)
                {
                    dragOut = outside;
                    Cursor = dragOut ? Cursors.Hand : Cursors.Default;
                }
                if (dragMoved) { Render(); }
            }

            UpdateHover(e.Location);

            int hit = HitTest(e.Location);
            if (hit != tipIdx)
            {
                tipIdx = hit;
                if (tipTimer != null) { tipTimer.Stop(); }
                if (tip != null && !tip.IsDisposed && tip.Visible) { tip.Hide(); }
                if (tipIdx >= 0 && tipTimer != null) { tipTimer.Start(); }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            // 名牌弹出/收回时系统可能补发一次假的离开事件，鼠标还在 Dock 上就不算
            if (Bounds.Contains(Cursor.Position)) { return; }
            lastMouse = Point.Empty;
            HideTip();
            for (int i = 0; i < items.Count; i++) { items[i].Target = 1f; }
        }

        private void DrawArrow(Graphics g, bool left, float cx)
        {
            float d = 24f * dpi;
            float cy = Height - bottomPad - iconBase / 2f;

            Color plate = theme.LightBase ? Color.FromArgb(205, 255, 255, 255) : Color.FromArgb(198, 12, 15, 26);
            Color tri = theme.LightBase ? Color.FromArgb(234, 46, 50, 62) : Color.FromArgb(238, 244, 247, 255);

            using (SolidBrush bgBrush = new SolidBrush(plate))
            {
                g.FillEllipse(bgBrush, cx - d / 2f, cy - d / 2f, d, d);
            }

            float size = 10f * dpi;
            PointF[] pts;
            if (left)
            {
                pts = new PointF[]
                {
                    new PointF(cx + size * 0.32f, cy - size * 0.52f),
                    new PointF(cx - size * 0.28f, cy),
                    new PointF(cx + size * 0.32f, cy + size * 0.52f)
                };
            }
            else
            {
                pts = new PointF[]
                {
                    new PointF(cx - size * 0.32f, cy - size * 0.52f),
                    new PointF(cx + size * 0.28f, cy),
                    new PointF(cx - size * 0.32f, cy + size * 0.52f)
                };
            }
            using (SolidBrush b = new SolidBrush(tri))
            {
                g.FillPolygon(b, pts);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            bool wasOut = dragOut;
            bool wasMoved = dragMoved;
            int idx = dragIdx;
            dragArmed = false;
            dragOut = false;
            dragMoved = false;
            dragIdx = -1;
            Cursor = Cursors.Default;

            if (e.Button != MouseButtons.Left) return;

            if (wasMoved)
            {
                // 拖到 Dock 外面松手 = 从 Dock 里移除（桌面上的原文件不动）
                if (wasOut || !Bounds.Contains(Cursor.Position))
                {
                    if (idx >= 0 && idx < items.Count) { RemoveFromDock(items[idx]); }
                    else { Render(); }
                    return;
                }

                // 在 Dock 里松手 = 按落点所在的分区，在常驻区和候选区之间搬
                if (idx >= 0 && idx < items.Count)
                {
                    bool wantPinned = PointInPinnedZone(e.Location);
                    if (wantPinned != items[idx].Pinned)
                    {
                        MoveToZone(items[idx], wantPinned);
                        return;
                    }
                }
                Render();
                return;
            }

            int hit = HitTest(e.Location);
            if (hit >= 0) { Launch(items[hit].Path); }
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (ItemRect(i).Contains(p)) return i;
            }
            return -1;
        }

        private void Launch(string path)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                FlatDialog.Error(this, "打不开这个程序", path + "\r\n\r\n" + ex.Message);
            }
        }

        // ================= 绘制 =================
        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0.5f || d > Math.Min(r.Width, r.Height)) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // ================= 悬停名牌 =================
        private void ShowTipNow()
        {
            if (tipIdx < 0 || tipIdx >= items.Count) { return; }
            string text = items[tipIdx].Name;
            if (string.IsNullOrEmpty(text)) { return; }
            text = DockTip.DisplayName(text);
            if (!Visible) { return; }

            if (tip == null || tip.IsDisposed) { tip = new DockTip(); }
            tip.SetText(text, dpi, theme);

            int cx = (int)CenterX(tipIdx);
            Point anchor = PointToScreen(new Point(cx, 0));
            Rectangle wa = Screen.FromPoint(anchor).WorkingArea;

            int x = anchor.X - tip.Width / 2;
            if (x < wa.Left + 4) { x = wa.Left + 4; }
            if (x + tip.Width > wa.Right - 4) { x = wa.Right - 4 - tip.Width; }

            int y = anchor.Y - tip.Height - (int)(8 * dpi);
            if (y < wa.Top + 2) { y = anchor.Y + Height + (int)(4 * dpi); }

            tip.Location = new Point(x, y);
            tip.ShowTip();
        }

        private void HideTip()
        {
            tipIdx = -1;
            if (tipTimer != null) { tipTimer.Stop(); }
            if (tip != null && !tip.IsDisposed && tip.Visible) { tip.Hide(); }
        }

        private void Render()
        {
            if (!ready || Width <= 0 || Height <= 0) return;

            LayoutItems();

            if (canvas == null || canvas.Width != Width || canvas.Height != Height)
            {
                if (canvas != null) { canvas.Dispose(); }
                canvas = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            }

            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;

                float bottom = Height - bottomPad;

                // 背景板
                RectangleF bg = new RectangleF(
                    (float)(3 * dpi),
                    bottom - iconBase - (float)(8 * dpi),
                    Width - (float)(6 * dpi),
                    iconBase + (float)(16 * dpi));

                DrawBackground(g, bg);

                // 常用区与滚动区之间的分隔线
                if (hasDivider)
                {
                    float dx = marginX + pinnedW + dividerW / 2f;
                    float half = iconBase * 0.30f;
                    float dy = Height - bottomPad - iconBase / 2f;
                    int alpha = theme.LightBase ? 66 : 78;
                    using (Pen p = new Pen(Color.FromArgb(alpha, 255, 255, 255), Math.Max(1f, 1.3f * dpi)))
                    {
                        g.DrawLine(p, dx, dy - half, dx, dy + half);
                    }
                }

                // 图标（右侧滚动区单独裁剪，滑出去的图标不会盖到左边常驻区）
                GraphicsState iconState = g.Save();
                for (int i = 0; i < items.Count; i++)
                {
                    DockItem it = items[i];
                    g.ResetClip();
                    if (!it.Pinned)
                    {
                        g.SetClip(new RectangleF(othersStartX - 2f * dpi, 0f,
                            Width - othersStartX + 2f * dpi, Height), CombineMode.Replace);
                    }
                    RectangleF rf = ItemRect(i);

                    // 对齐到整像素，避免半像素采样带来的糊边
                    Rectangle r = new Rectangle(
                        (int)Math.Round(rf.X),
                        (int)Math.Round(rf.Y),
                        (int)Math.Round(rf.Width),
                        (int)Math.Round(rf.Height));
                    if (r.Width < 1 || r.Height < 1) continue;

                    float radius = Math.Max(5f, 10f * dpi * it.Scale);

                    // 图标投影
                    if (theme.IconShadow)
                    {
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(theme.LightBase ? 26 : 48, 0, 0, 0)))
                        using (GraphicsPath sp = RoundRect(new RectangleF(r.X + 1f, r.Y + 2f, r.Width, r.Height), radius))
                        {
                            g.FillPath(sb, sp);
                        }
                    }

                    if (it.Icon != null)
                    {
                        GraphicsState st = g.Save();
                        using (GraphicsPath clip = RoundRect(r, radius))
                        {
                            g.SetClip(clip, CombineMode.Intersect);
                            g.DrawImage(it.Icon, r);
                        }
                        g.Restore(st);
                    }
                    else
                    {
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 90, 120, 200)))
                        {
                            g.FillRectangle(b, r);
                        }
                    }
                }
                g.Restore(iconState);

                // 滚动提示箭头
                if (maxScrollX > 1f)
                {
                    float leftX = othersStartX + (float)(9 * dpi);
                    float rightX = Width - marginX * 0.58f;
                    if (scrollX > 1f) { DrawArrow(g, true, leftX); }
                    if (scrollX < maxScrollX - 1f) { DrawArrow(g, false, rightX); }
                }

                // 外面拖进来的图标：按落点高亮「常驻区 / 候选区」，松手就进对应那边
                if (dropHot)
                {
                    DrawZoneHighlight(g, PointInPinnedZone(dropPos) ? PinnedZoneRect() : OthersZoneRect());
                }

                // 拖着 Dock 里的图标：高亮将要落到的分区，并跟着鼠标提示松手结果
                if (dragMoved)
                {
                    if (!dragOut)
                    {
                        DrawZoneHighlight(g, PointInPinnedZone(lastMouse) ? PinnedZoneRect() : OthersZoneRect());
                    }
                    DrawDragGhost(g);
                }
            }

            Present();
        }

        // ================= 背景主题绘制 =================
        private void DrawDragGhost(Graphics g)
        {
            if (lastMouse.IsEmpty) { return; }

            // 拖出去 = 移除（红）；在 Dock 内松手 = 换到鼠标所在的分区（蓝）
            string text;
            Color plate;
            if (dragOut)
            {
                text = "松开即从 Dock 移除";
                plate = Color.FromArgb(238, 226, 68, 68);
            }
            else
            {
                bool wantPinned = PointInPinnedZone(lastMouse);
                bool same = (dragIdx >= 0 && dragIdx < items.Count && items[dragIdx].Pinned == wantPinned);
                if (same) { text = "松开：放回原位"; }
                else { text = wantPinned ? "松开：移到左边常驻区" : "松开：移到右边候选区"; }
                plate = Color.FromArgb(238, 58, 132, 255);
            }

            using (Font f = new Font("Microsoft YaHei UI", 9f * dpi))
            {
                SizeF sz = g.MeasureString(text, f);
                float w = sz.Width + 18f * dpi;
                float h = 25f * dpi;
                float x = lastMouse.X - w / 2f;
                float y = lastMouse.Y - h - 12f * dpi;
                if (x < 2f) { x = 2f; }
                if (x + w > Width - 2f) { x = Width - w - 2f; }
                if (y < 2f) { y = lastMouse.Y + 12f * dpi; }

                RectangleF rr = new RectangleF(x, y, w, h);
                using (GraphicsPath p = RoundRect(rr, h / 2f))
                using (SolidBrush b = new SolidBrush(plate))
                {
                    g.FillPath(b, p);
                }
                using (SolidBrush tb = new SolidBrush(Color.White))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(text, f, tb, rr, sf);
                }
            }
        }

        private void DrawBackground(Graphics g, RectangleF bg)
        {
            float radius = theme.Radius * dpi;
            using (GraphicsPath gp = RoundRect(bg, radius))
            {
                // 外发光
                if (theme.GlowAlpha > 0)
                {
                    for (int k = 3; k >= 1; k--)
                    {
                        using (Pen glow = new Pen(Color.FromArgb(theme.GlowAlpha / (k * 3), theme.GlowColor), k * 2.2f))
                        {
                            g.DrawPath(glow, gp);
                        }
                    }
                }

                // 底色
                if (theme.Gradient)
                {
                    using (LinearGradientBrush br = new LinearGradientBrush(bg, theme.BgTop, theme.BgBottom, LinearGradientMode.Vertical))
                    {
                        g.FillPath(br, gp);
                    }
                }
                else
                {
                    using (SolidBrush br = new SolidBrush(theme.BgTop))
                    {
                        g.FillPath(br, gp);
                    }
                }

                // 磨砂颗粒
                if (theme.Noise)
                {
                    GraphicsState st = g.Save();
                    g.SetClip(gp);
                    using (TextureBrush tb = new TextureBrush(NoiseBitmap(), WrapMode.Tile))
                    {
                        g.FillRectangle(tb, bg);
                    }
                    g.Restore(st);
                }

                // 顶部柔光
                if (theme.TopSheen > 0)
                {
                    RectangleF sheen = new RectangleF(bg.X, bg.Y, bg.Width, Math.Max(4f, bg.Height * 0.55f));
                    GraphicsState st2 = g.Save();
                    g.SetClip(gp);
                    using (LinearGradientBrush sh = new LinearGradientBrush(
                        sheen, Color.FromArgb(theme.TopSheen, 255, 255, 255), Color.FromArgb(0, 255, 255, 255),
                        LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(sh, sheen);
                    }
                    g.Restore(st2);
                }

                // 描边
                using (Pen p = new Pen(Color.FromArgb(theme.BorderAlpha, theme.BorderColor), 1f))
                {
                    g.DrawPath(p, gp);
                }
            }
        }

        private static Bitmap NoiseBitmap()
        {
            if (noiseTile != null) { return noiseTile; }
            int n = 96;
            Bitmap bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            Random rnd = new Random(20261206);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int v = rnd.Next(255);
                    int a = rnd.Next(5, 15);
                    bmp.SetPixel(x, y, Color.FromArgb(a, v, v, v));
                }
            }
            noiseTile = bmp;
            return bmp;
        }

        private void Present()
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = canvas.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);

                SIZE size = new SIZE();
                size.cx = canvas.Width;
                size.cy = canvas.Height;
                POINT src = new POINT();
                src.X = 0;
                src.Y = 0;
                POINT dst = new POINT();
                dst.X = Left;
                dst.Y = Top;

                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = curAlpha;
                blend.AlphaFormat = AC_SRC_ALPHA;

                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
                if (hBitmap != IntPtr.Zero)
                {
                    SelectObject(memDc, oldBitmap);
                    DeleteObject(hBitmap);
                }
                DeleteDC(memDc);
            }
        }

        // ================= 右键菜单 =================
        // 调试快照用：后台图标还没抽完就继续等
        internal bool HasPendingIcons()
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Icon == null) { return true; }
            }
            return false;
        }

        internal void SaveSnapshot(string path, int hover, float scroll)
        {
            if (scroll >= 0f)
            {
                scrollX = scroll;
                scrollTarget = scroll;
                Relayout();
            }
            for (int i = 0; i < items.Count; i++)
            {
                if (hover >= 0)
                {
                    float d = i - hover;
                    items[i].Scale = 1f + (MAX_SCALE - 1f) * (float)Math.Exp(-(d * d) * 0.55);
                }
                else { items[i].Scale = 1f; }
            }
            Render();
            if (canvas == null) { return; }

            // 指定了 hover 就把悬停名牌一起画进快照，方便预览
            if (hover >= 0 && hover < items.Count && !string.IsNullOrEmpty(items[hover].Name))
            {
                string text = DockTip.DisplayName(items[hover].Name);
                Size tipSize = DockTip.MeasureTip(text, dpi);
                float tw = tipSize.Width;
                float th = tipSize.Height;
                float gapY = 10f * dpi;

                using (Bitmap big = new Bitmap(canvas.Width, canvas.Height + (int)(th + gapY), PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(big))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        float bx = CenterX(hover) - tw / 2f;
                        if (bx < 2f) { bx = 2f; }
                        if (bx + tw > big.Width - 2f) { bx = big.Width - tw - 2f; }
                        DockTip.DrawBubble(g, text, new RectangleF(bx, 0f, tw, th), dpi, theme);
                        g.DrawImage(canvas, 0, (int)(th + gapY));
                    }
                    big.Save(path, ImageFormat.Png);
                }
                return;
            }

            canvas.Save(path, ImageFormat.Png);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            // 左键按在图标上：先记下来，拖出去才算移除
            if (e.Button == MouseButtons.Left)
            {
                int li = HitTest(e.Location);
                if (li >= 0)
                {
                    dragArmed = true;
                    dragMoved = false;
                    dragIdx = li;
                    dragFrom = e.Location;
                    dragOut = false;
                    HideTip();
                }
                return;
            }

            if (e.Button != MouseButtons.Right) return;

            int idx = HitTest(e.Location);
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9f);

            ToolStripMenuItem tips = new ToolStripMenuItem("桌面图标拖到左边=加进常驻区，拖到右边=加进候选区；按住图标往左/右拖可换区，往上拖出 Dock 即移除");
            tips.Enabled = false;
            menu.Items.Add(tips);
            menu.Items.Add(new ToolStripSeparator());

            if (idx >= 0)
            {
                ToolStripMenuItem open = new ToolStripMenuItem("打开「" + items[idx].Name + "」");
                string path = items[idx].Path;
                open.Click += delegate { Launch(path); };
                menu.Items.Add(open);

                DockItem target = items[idx];
                if (target.Pinned)
                {
                    ToolStripMenuItem unpin = new ToolStripMenuItem("移出常用区（放到右侧滚动）");
                    unpin.Click += delegate { MoveToZone(target, false); };
                    menu.Items.Add(unpin);
                }
                else
                {
                    ToolStripMenuItem pin = new ToolStripMenuItem("添加到常用区（左侧固定）");
                    pin.Click += delegate { MoveToZone(target, true); };
                    menu.Items.Add(pin);
                }

                ToolStripMenuItem remove = new ToolStripMenuItem("从 Dock 移除");
                remove.Click += delegate
                {
                    items.Remove(target);
                    SaveCurrentConfig();
                    Relayout();
                };
                menu.Items.Add(remove);
                menu.Items.Add(new ToolStripSeparator());
            }

            ToolStripMenuItem addApp = new ToolStripMenuItem("添加程序…");
            addApp.Click += delegate { AddFiles(); };
            menu.Items.Add(addApp);

            ToolStripMenuItem addDir = new ToolStripMenuItem("添加文件夹…");
            addDir.Click += delegate { AddFolder(); };
            menu.Items.Add(addDir);

            ToolStripMenuItem import = new ToolStripMenuItem("从桌面导入全部快捷方式");
            import.Click += delegate { ImportDesktop(); };
            menu.Items.Add(import);

            ToolStripMenuItem appearance = new ToolStripMenuItem("外观风格");
            for (int i = 0; i < DockThemes.List.Length; i++)
            {
                DockTheme th = DockThemes.List[i];
                ToolStripMenuItem mi = new ToolStripMenuItem(th.Name);
                mi.Checked = (th.Key == theme.Key);
                string key = th.Key;
                mi.Click += delegate
                {
                    theme = DockThemes.Get(key);
                    SaveTheme();
                    Render();
                };
                appearance.DropDownItems.Add(mi);
            }
            menu.Items.Add(appearance);

            ToolStripMenuItem edit = new ToolStripMenuItem("编辑配置（dock.txt）");
            edit.Click += delegate
            {
                try
                {
                    if (!File.Exists(ConfigFile)) { SaveCurrentConfig(); }
                    Process.Start("notepad.exe", ConfigFile);
                }
                catch (Exception) { }
            };
            menu.Items.Add(edit);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem autoHideItem = new ToolStripMenuItem("被窗口遮挡时自动隐藏");
            autoHideItem.CheckOnClick = true;
            autoHideItem.Checked = autoHide;
            autoHideItem.Click += delegate
            {
                autoHide = autoHideItem.Checked;
                SaveAutoHide();
                if (!autoHide)
                {
                    hideTargetF = 0f;
                    targetAlpha = 255;
                    if (!Visible) { Visible = true; }
                }
                timer.Start();
            };
            menu.Items.Add(autoHideItem);

            ToolStripMenuItem idleHideItem = new ToolStripMenuItem("不用时自动沉下去（贴底边唤出）");
            idleHideItem.CheckOnClick = true;
            idleHideItem.Checked = idleHide;
            idleHideItem.Click += delegate
            {
                idleHide = idleHideItem.Checked;
                SaveIdleHide();
                if (idleHide) { lastNearDock = DateTime.MinValue; }
                else
                {
                    hideTargetF = 0f;
                    targetAlpha = 255;
                    if (!Visible) { Visible = true; }
                }
                timer.Start();
            };
            menu.Items.Add(idleHideItem);

            ToolStripMenuItem autoRun = new ToolStripMenuItem("开机自动启动");
            autoRun.CheckOnClick = true;
            autoRun.Checked = AutoRunQuery != null ? AutoRunQuery() : IsAutoRunEnabled();
            autoRun.Click += delegate
            {
                if (AutoRunApply != null) { AutoRunApply(autoRun.Checked); }
                else { SetAutoRun(autoRun.Checked); }
            };
            menu.Items.Add(autoRun);

            ToolStripMenuItem reload = new ToolStripMenuItem("重新载入图标");
            reload.Click += delegate { LoadItems(); Relayout(); };
            menu.Items.Add(reload);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem quit = new ToolStripMenuItem("退出 Dock");
            quit.Click += delegate { Close(); };
            menu.Items.Add(quit);

            menuOpen = true;
            menu.Closed += delegate { menuOpen = false; lastNearDock = DateTime.Now; };
            menu.Show(this, e.Location);
        }

        private void AddFiles()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择要放进 Dock 的程序";
                dlg.Filter = "程序与快捷方式|*.exe;*.lnk;*.bat;*.cmd;*.url|所有文件|*.*";
                dlg.Multiselect = true;
                if (dlg.ShowDialog() != DialogResult.OK) return;

                for (int i = 0; i < dlg.FileNames.Length; i++)
                {
                    AddPath(dlg.FileNames[i], true);
                }
                SaveCurrentConfig();
                Relayout();
            }
        }

        private void AddFolder()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择要放进 Dock 的文件夹";
                if (dlg.ShowDialog() != DialogResult.OK) return;
                AddPath(dlg.SelectedPath, true);
                SaveCurrentConfig();
                Relayout();
            }
        }


        // 在常驻区 / 候选区之间搬一个图标（拖拽换区、右键菜单都走这里）
        private void MoveToZone(DockItem it, bool pinned)
        {
            if (it == null) { return; }

            // 常驻位满了：把最左边的那个自动退回候选区，给这个腾位置
            if (pinned && PinnedCount() >= MaxPinned)
            {
                DockItem victim = null;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Pinned && items[i] != it) { victim = items[i]; break; }
                }
                if (victim != null)
                {
                    items.Remove(victim);
                    victim.Pinned = false;
                    items.Add(victim);
                }
            }

            items.Remove(it);
            it.Pinned = pinned;
            if (pinned)
            {
                int pos = 0;
                for (int i = 0; i < items.Count; i++) { if (items[i].Pinned) { pos = i + 1; } }
                items.Insert(pos, it);
            }
            else
            {
                items.Add(it);
            }

            SaveCurrentConfig();
            Relayout();
            Render();
        }

        private int OthersCount()
        {
            int n = 0;
            for (int i = 0; i < items.Count; i++) { if (!items[i].Pinned) { n++; } }
            return n;
        }

        private int PinnedCount()
        {
            int n = 0;
            for (int i = 0; i < items.Count; i++) { if (items[i].Pinned) { n++; } }
            return n;
        }

        private void AddPath(string path, bool pinned)
        {
            AddPath(path, pinned, false);
        }

        // quiet=true 时不做任何提示（批量导入用）
        private bool AddPath(string path, bool pinned, bool quiet)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].Path, path, StringComparison.OrdinalIgnoreCase)) return false;
            }
            if (pinned && PinnedCount() >= MaxPinned)
            {
                pinned = false;   // 常用区满了，就放到右边候选区
            }
            if (!pinned && OthersCount() >= MaxOthers)
            {
                if (!quiet)
                {
                    FlatDialog.Warn(this, "候选区已经满了",
                        "右边候选区最多存 " + MaxOthers + " 个。\r\n把不用的图标往上拖出 Dock 移除几个，再往里放。");
                }
                return false;
            }

            DockItem it = new DockItem();
            it.Path = path;
            it.Name = Path.GetFileNameWithoutExtension(path);
            it.Pinned = pinned;
            QueueIcon(it);

            if (pinned)
            {
                int pos = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Pinned) { pos = i + 1; }
                }
                items.Insert(pos, it);
            }
            else
            {
                items.Add(it);
            }
            return true;
        }

        // 外部文件拖进来：快捷方式 / 程序 / 文件夹都收，其他类型也照收（Dock 只负责启动）
        private void OnFilesDropped(object sender, DragEventArgs e)
        {
            dropHot = false;
            string[] files = null;
            try { files = e.Data.GetData(DataFormats.FileDrop) as string[]; }
            catch (Exception) { }
            if (files == null || files.Length == 0) { Render(); return; }

            bool wantPinned = PointInPinnedZone(dropPos);
            bool fellBack = false;
            int added = 0, dup = 0, full = 0;

            for (int i = 0; i < files.Length; i++)
            {
                string p = files[i];
                if (!File.Exists(p) && !Directory.Exists(p)) { continue; }

                bool exists = false;
                for (int j = 0; j < items.Count; j++)
                {
                    if (string.Equals(items[j].Path, p, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                }
                if (exists) { dup++; continue; }

                // 落在左边 = 进常驻区；落在右边 = 进候选区
                if (wantPinned && PinnedCount() < MaxPinned)
                {
                    if (AddPath(p, true, true)) { added++; }
                }
                else if (OthersCount() < MaxOthers)
                {
                    if (wantPinned) { fellBack = true; }
                    if (AddPath(p, false, true)) { added++; }
                }
                else { full++; }
            }

            if (added > 0)
            {
                scrollTarget = 0f;
                scrollX = 0f;
                SaveCurrentConfig();
                Relayout();
            }
            Render();

            if (full > 0)
            {
                FlatDialog.Warn(this, "候选区放不下了",
                    "候选区最多存 " + MaxOthers + " 个，这次只加进去 " + added + " 个。\r\n要加新图标，先把不用的从 Dock 上拖出去。");
            }
            else if (added == 0 && dup > 0)
            {
                FlatDialog.Info(this, "已经在 Dock 里了", "这些图标已经在 Dock 里了，不用再加一次。");
            }
            else if (fellBack && added > 0)
            {
                FlatDialog.Warn(this, "常驻区已经满了",
                    "左边常驻区已经满了，这次先放进了右边候选区。\r\n想把某个图标换到常驻区，按住它往左拖就行。");
            }
        }

        // 从 Dock 上拖出去 = 移除（桌面上的原文件不动）
        private void RemoveFromDock(DockItem it)
        {
            if (it == null) { return; }
            items.Remove(it);
            SaveCurrentConfig();
            Relayout();
            Render();
        }

        private void ImportDesktop()
        {
            try
            {
                string desk = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string[] lnks = Directory.GetFiles(desk, "*.lnk");
                Array.Sort(lnks, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < lnks.Length; i++) { AddPath(lnks[i], false); }
                SaveCurrentConfig();
                Relayout();
            }
            catch (Exception ex)
            {
                FlatDialog.Error(this, "导入失败", ex.Message);
            }
        }

        // ================= 开机启动 =================
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "DeskTidyDock";

        private static bool IsAutoRunEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    if (k == null) return false;
                    string v = k.GetValue(RunName) as string;
                    return !string.IsNullOrEmpty(v);
                }
            }
            catch (Exception) { return false; }
        }

        private static void SetAutoRun(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (on)
                    {
                        k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    }
                    else
                    {
                        k.DeleteValue(RunName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                FlatDialog.Error(null, "设置开机启动失败", ex.Message);
            }
        }
    }

    // ================= 滚轮路由（窗口未激活时也能收到）=================
    internal sealed class WheelRouter : IMessageFilter
    {
        private readonly DockForm owner;

        public WheelRouter(DockForm f) { owner = f; }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) { return false; }
            if (owner == null || !owner.IsHandleCreated || !owner.Visible) { return false; }

            Point p = Cursor.Position;
            if (!owner.Bounds.Contains(p)) { return false; }

            int raw = (int)(((long)m.WParam >> 16) & 0xFFFF);
            if (raw > 0x7FFF) { raw -= 0x10000; }
            owner.HandleWheel(raw);
            return true;
        }
    }

    // ================= 图标悬停名牌 =================
    // 逐像素透明窗口（UpdateLayeredWindow），边角与文字都是抗锯齿的，没有硬锯齿；
    // 高度只由字号决定、与具体名字无关，所以每个名字都严格垂直居中。
    internal sealed class DockTip : Form
    {
        // 统一内边距（按 dpi 缩放）：左右 12px、上下 5px
        private const float PAD_X = 12f;
        private const float PAD_Y = 5f;
        private const float FONT_PX = 13f;
        private const float MIN_H = 26f;

        private string text = "";
        private float dpi = 1f;
        private Bitmap surface;
        private DockTheme skin = DockThemes.List[0];

        public DockTip()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED：逐像素透明
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE：不抢焦点
                cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT：鼠标穿透
                return cp;
            }
        }

        // 画面全部由离屏位图逐像素贴上去，窗口自身不刷底色
        protected override void OnPaintBackground(PaintEventArgs e) { }

        // 名牌上只显示程序名：去掉 .exe / .lnk / .url
        internal static string DisplayName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) { return ""; }
            string t = raw;
            if (t.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                t.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                t = t.Substring(0, t.Length - 4);
            }
            return t;
        }

        internal static Font MakeFont(float dpi)
        {
            return new Font("Microsoft YaHei UI", FONT_PX * dpi, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        // 尺寸只跟“字高”有关，跟具体文字无关 —— 这样每个名字的框一样高、文字一样居中
        internal static Size MeasureTip(string text, float dpi)
        {
            using (Font f = MakeFont(dpi))
            {
                Size sz = TextRenderer.MeasureText(text, f, new Size(int.MaxValue, int.MaxValue),
                                                   TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                int w = sz.Width + (int)Math.Ceiling(PAD_X * 2f * dpi);
                int h = f.Height + (int)Math.Ceiling(PAD_Y * 2f * dpi);
                int minH = (int)Math.Ceiling(MIN_H * dpi);
                if (h < minH) { h = minH; }
                if (w < minH) { w = minH; }
                return new Size(w, h);
            }
        }

        public void SetText(string t, float scale, DockTheme th)
        {
            text = t;
            dpi = scale;
            skin = (th != null) ? th : DockThemes.List[0];
            Size = MeasureTip(text, dpi);
        }

        public void ShowTip()
        {
            if (!Visible) { Show(); }
            TopMost = true;
            PaintLayered();
        }

        private void PaintLayered()
        {
            int w = Math.Max(1, Width);
            int h = Math.Max(1, Height);

            if (surface != null && (surface.Width != w || surface.Height != h))
            {
                surface.Dispose();
                surface = null;
            }
            if (surface == null) { surface = new Bitmap(w, h, PixelFormat.Format32bppArgb); }

            using (Graphics g = Graphics.FromImage(surface))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                DrawBubble(g, text, new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), dpi, skin);
            }

            PushLayered();
        }

        private void PushLayered()
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = surface.GetHbitmap(Color.FromArgb(0));
            IntPtr old = SelectObject(memDc, hBmp);
            try
            {
                POINT src = new POINT();
                POINT dst = new POINT();
                dst.X = Left;
                dst.Y = Top;
                SIZE size = new SIZE();
                size.cx = surface.Width;
                size.cy = surface.Height;
                BLENDFUNCTION bf = new BLENDFUNCTION();
                bf.BlendOp = 0;      // AC_SRC_OVER
                bf.BlendFlags = 0;
                bf.SourceConstantAlpha = 255;
                bf.AlphaFormat = 1;  // AC_SRC_ALPHA
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref bf, 2);
            }
            finally
            {
                SelectObject(memDc, old);
                DeleteObject(hBmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // 半透明底色的透明度：主题本身越透，名片也越透，但保证字能看清
        internal static Color WithAlpha(Color c, int alpha)
        {
            return Color.FromArgb(alpha, c.R, c.G, c.B);
        }

        internal static int Clamp(int v, int lo, int hi)
        {
            if (v < lo) { return lo; }
            if (v > hi) { return hi; }
            return v;
        }

        // 画气泡本体：半透明主题底色 + 细描边 + 居中文字
        internal static void DrawBubble(Graphics g, string text, RectangleF box, float dpi, DockTheme theme)
        {
            if (theme == null) { theme = DockThemes.List[0]; }

            Rectangle r = Rectangle.Round(box);
            float radius = box.Height / 2f;

            // 底色透明度：比 Dock 底板再透一点，落在 132~206 之间
            int aTop = Clamp(theme.BgTop.A - 6, 150, 212);
            int aBottom = Clamp(theme.BgBottom.A - 10, 144, 206);

            using (GraphicsPath p = RoundShape(r, radius))
            {
                using (Brush b = theme.Gradient
                    ? (Brush)new LinearGradientBrush(r, WithAlpha(theme.BgTop, aTop), WithAlpha(theme.BgBottom, aBottom), LinearGradientMode.Vertical)
                    : (Brush)new SolidBrush(WithAlpha(theme.BgTop, aTop)))
                {
                    g.FillPath(b, p);
                }

                // 顶部一层玻璃高光，跟 Dock 底板呼应
                if (theme.TopSheen > 0)
                {
                    Rectangle sheenRect = new Rectangle(r.X, r.Y, r.Width, Math.Max(2, r.Height / 2));
                    using (LinearGradientBrush sheen = new LinearGradientBrush(sheenRect,
                        Color.FromArgb(theme.TopSheen / 2, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                    {
                        Region old = g.Clip;
                        g.SetClip(p, CombineMode.Intersect);
                        g.FillRectangle(sheen, sheenRect);
                        g.Clip = old;
                    }
                }

                using (Pen pen = new Pen(WithAlpha(theme.BorderColor, Clamp(theme.BorderAlpha + 34, 40, 190)), Math.Max(1f, dpi)))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, p);
                }
            }

            // 文字颜色跟着深浅底走
            Color fg = theme.LightBase
                ? Color.FromArgb(245, 20, 24, 33)
                : Color.FromArgb(253, 250, 252, 255);

            using (Font f = MakeFont(dpi))
            using (SolidBrush tb = new SolidBrush(fg))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags |= StringFormatFlags.FitBlackBox;
                g.DrawString(text, f, tb, box, sf);
            }
        }

        private static GraphicsPath RoundShape(Rectangle r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 1f || d > Math.Min(r.Width, r.Height)) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && surface != null) { surface.Dispose(); surface = null; }
            base.Dispose(disposing);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx; public int cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
            ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey,
            ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
    }
}
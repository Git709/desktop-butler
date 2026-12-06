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

namespace DeskWidget
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool created = false;
            System.Threading.Mutex mutex = new System.Threading.Mutex(true, "DeskTidy_Widget_SingleInstance", out created);

            if (args != null && args.Length >= 2 && args[0] == "--snapshot")
            {
                if (!created) { return; }
                Application.EnableVisualStyles();
                DeskWidgetForm f = new DeskWidgetForm();
                f.Show();
                Application.DoEvents();
                bool collapsed = false;
                int scroll = 0;
                string dumpBd = null;
                for (int i = 2; i < args.Length; i++)
                {
                    if (args[i] == "collapse") { collapsed = true; }
                    if (args[i].StartsWith("scroll=")) { int.TryParse(args[i].Substring(7), out scroll); }
                    if (args[i].StartsWith("bd=")) { dumpBd = args[i].Substring(3); }
                }
                f.SaveSnapshot(args[1], collapsed, scroll);
                if (dumpBd != null) { f.SaveBackdrop(dumpBd); }
                f.Close();
                GC.KeepAlive(mutex);
                return;
            }

            if (!created) { return; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args != null && args.Length >= 2 && args[0] == "--bench")
            {
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                DeskWidgetForm bf = new DeskWidgetForm();
                bf.Show();
                Application.DoEvents();
                long boot = sw.ElapsedMilliseconds;
                bf.Bench(args[1], boot);
                bf.Close();
                GC.KeepAlive(mutex);
                return;
            }

            Application.Run(new DeskWidgetForm());
            GC.KeepAlive(mutex);
        }
    }

    internal sealed class Entry
    {
        public string Name;
        public string FullName;
        public string Ext;
        public bool IsDir;
        public long Size;
        public DateTime Time;
        public int Count;
    }

    internal sealed class RowItem
    {
        public bool IsHeader;
        public string Label;
        public Entry Item;

        public RowItem(bool header, string label, Entry e)
        {
            IsHeader = header;
            Label = label;
            Item = e;
        }
    }

    // 窗口未激活时也能收到滚轮
    internal sealed class WheelRouter : IMessageFilter
    {
        private readonly DeskWidgetForm owner;

        public WheelRouter(DeskWidgetForm o) { owner = o; }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) { return false; }
            long lp = m.LParam.ToInt64();
            int sx = (short)(lp & 0xFFFF);
            int sy = (short)((lp >> 16) & 0xFFFF);
            Rectangle r = owner.Bounds;
            if (!r.Contains(sx, sy)) { return false; }
            int delta = (short)(((long)m.WParam.ToInt64() >> 16) & 0xFFFF);
            owner.ScrollBy(delta > 0 ? -1 : 1);
            return true;
        }
    }

    internal sealed class DeskWidgetForm : Form
    {
        // ---- 尺寸基准（96 DPI）----
        private const int EXPAND_W = 384;
        private const int EXPAND_H = 664;
        private const int COLLAPSE_W = 44;
        private const int COLLAPSE_H = 136;

        private float dpi = 1f;
        private int expandW = EXPAND_W, expandH = EXPAND_H, collapseW = COLLAPSE_W, collapseH = COLLAPSE_H;

        private float curW = COLLAPSE_W, curH = COLLAPSE_H;
        private float targetW = COLLAPSE_W, targetH = COLLAPSE_H;
        private bool expanded;
        private bool forcePinned;   // 双击强行展开的，不再被「被挡住」自动收起
        private DateTime lastBarClick = DateTime.MinValue;

        // 画布直接铺在 DIB 上，省掉每帧 GetHbitmap 的整图拷贝
        private Bitmap canvas;
        private IntPtr dib;
        private int dibW, dibH;
        private bool ready;

        // 毛玻璃：抓屏 -> 缩小 -> 模糊 -> 半透明色调盖上去
        private Bitmap backdrop;
        private Rectangle backdropRect;
        private DateTime backdropAt = DateTime.MinValue;
        private Bitmap noise;

        // 动画期间用烘焙帧缩放，避免每帧重排文字和图标
        private Bitmap frameCache;
        private bool frameExpanded;
        private float animAlpha = 1f;
        private bool wasMoving;
        private bool refinedThisAnim;
        private bool forceCrisp;
        private int animFrames;
        private DateTime animT0 = DateTime.Now;
        private long msCtor, msDpi, msFonts, msBounds, msCapture, msRender1;

        // 图标按需加载：先给占位图，慢的抽图标交给后台线程
        private readonly Dictionary<string, Bitmap> tileCache = new Dictionary<string, Bitmap>();
        private readonly List<Entry> iconQueue = new List<Entry>();
        private readonly HashSet<string> iconQueued = new HashSet<string>();
        private readonly object iconLock = new object();
        private bool iconWorking;
        private volatile bool iconDirty;

        private readonly List<Entry> files = new List<Entry>();
        private readonly List<Entry> folders = new List<Entry>();
        private readonly List<RowItem> flat = new List<RowItem>();
        private readonly List<Rectangle> folderRects = new List<Rectangle>();
        private readonly List<Rectangle> fileRects = new List<Rectangle>();
        private readonly List<int> fileRowIndex = new List<int>();
        private readonly Dictionary<string, Bitmap> iconCache = new Dictionary<string, Bitmap>();

        private Rectangle rectCollapse, rectRefresh, rectRun, rectUndo, rectHandle;
        private int hoverFolder = -1;
        private int hoverFile = -1;

        // ---- 把文件行拖到上面的文件夹格子 ----
        private Entry dragEntry;
        private Point dragFrom;
        private Point dragNow;
        private bool dragArmed;
        private bool dragging;
        private int dropFolder = -1;
        private bool hoverCollapse, hoverRefresh, hoverRun, hoverUndo;

        private int scrollY, maxScroll;
        private int viewTopCache, viewBottomCache;

        // 尺寸可调 + 点空白收起
        private Rectangle rectGrip;
        private bool resizing;
        private bool justResized;
        private Point resizeStart;
        private int resizeStartW, resizeStartH;
        private bool prevLBtn;
        private bool hoverGrip;
        private bool dialogOpen;    // 弹出确认框期间不因为「点了挂件外面」而收起
        private int coverTick;
        private readonly ToolTip tip = new ToolTip();

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] private static extern IntPtr GetTopWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out int val, int size);
        [DllImport("gdi32.dll")]
        private static extern bool StretchBlt(IntPtr hdcDst, int x, int y, int w, int h,
            IntPtr hdcSrc, int sx, int sy, int sw, int sh, uint rop);
        [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr hdc, int mode);
        [DllImport("gdi32.dll")] private static extern bool SetBrushOrgEx(IntPtr hdc, int x, int y, IntPtr pt);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage,
            out IntPtr bits, IntPtr hSection, uint offset);

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth, biHeight;
            public ushort biPlanes, biBitCount;
            public uint biCompression, biSizeImage;
            public int biXPelsPerMeter, biYPelsPerMeter;
            public uint biClrUsed, biClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER h;
            public uint c0, c1, c2;
        }

        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const uint GW_HWNDNEXT = 2;
        private const uint GA_ROOT = 2;
        private const int DWMWA_CLOAKED = 14;

        // 桌面/外壳层不计入遮挡
        private static bool ShellClass(string cls)
        {
            return cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                   cls == "Shell_Second_TrayWnd" || cls == "Windows.UI.Core.CoreWindow" ||
                   cls == "MultitaskingViewFrame" || cls == "ForegroundStaging" ||
                   cls == "Shell_InputSwitchTopLevelWindow" || cls == "CEF-OSC-WIDGET" ||
                   cls == "NVIDIA Overlay" || cls == "XamlExplorerHostIslandWindow" ||
                   cls == "Windows.Internal.Shell.TabProxyWindow" ||
                   cls == "ApplicationManager_DesktopShellWindow" ||
                   cls == "TaskListThumbnailWnd" || cls == "MediaPlayerOverlayWnd" ||
                   cls == "Chrome_SystemMessageWindow";
        }

        // 这块区域是否被别的程序窗口压住（只有桌面可见时才算空）
        // 改成逐点命中测试：只认「屏幕这一刻真正露在最上面的窗口」，
        // 不再靠枚举窗口矩形——explorer 留下的 ApplicationFrameWindow 幽灵窗口
        // 虽然是 WS_VISIBLE、矩形铺满全屏，但 DWM 把它 cloaked 掉了，肉眼看不见，
        // 按矩形算就会误判成「被挡住」。
        internal static bool IsCovered(Rectangle me, double threshold)
        {
            if (me.Width < 8 || me.Height < 8) { return false; }

            uint myPid = (uint)Process.GetCurrentProcess().Id;
            const int cols = 6, rows = 10;
            int total = 0, free = 0;

            for (int ry = 0; ry < rows; ry++)
            {
                for (int rx = 0; rx < cols; rx++)
                {
                    POINT p = new POINT();
                    p.X = me.Left + me.Width * (rx * 2 + 1) / (cols * 2);
                    p.Y = me.Top + me.Height * (ry * 2 + 1) / (rows * 2);
                    total++;

                    IntPtr h = WindowFromPoint(p);
                    if (h == IntPtr.Zero) { free++; continue; }

                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid == myPid) { free++; continue; }   // 自己的窗口不算挡自己

                    IntPtr root = GetAncestor(h, GA_ROOT);
                    if (IsCloaked(h) || (root != IntPtr.Zero && IsCloaked(root))) { free++; continue; }

                    StringBuilder sb = new StringBuilder(256);
                    if (root != IntPtr.Zero)
                    {
                        GetClassName(root, sb, 256);
                        string rc = sb.ToString();
                        if (rc == "Progman" || rc == "WorkerW" || ShellClass(rc)) { free++; continue; }
                    }
                    sb.Length = 0;
                    GetClassName(h, sb, 256);
                    if (ShellClass(sb.ToString())) { free++; continue; }
                }
            }

            if (total == 0) { return false; }
            double covered = 1.0 - (double)free / total;
            return covered > threshold;
        }

        // DWM 把窗口「隐身」了（UWP 挂起、幽灵 ApplicationFrameWindow），肉眼看不到
        private static bool IsCloaked(IntPtr h)
        {
            if (h == IntPtr.Zero) { return false; }
            int val = 0;
            try
            {
                if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out val, sizeof(int)) == 0) { return val != 0; }
            }
            catch (Exception) { }
            return false;
        }

        private string status = "";
        private DateTime statusTime = DateTime.MinValue;

        private Font fTitle, fBody, fSmall, fTiny, fBtn, fNum;
        private readonly Timer timer = new Timer();
        private WheelRouter wheelFilter;

        private static readonly string[] SkipNames = new string[] { "desktop.ini", "thumbs.db", ".ds_store" };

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

        // ---- 配色（深色毛玻璃）----
        private Color glassTop, glassBottom, textMain, textSub, textDim, accent, cellHover, rowHover, hairLine;
        private Color btnText = Color.White;
        private string themeKey = "frost";

        // 跟随控制面板的外观主题
        internal void ApplyTheme(string key)
        {
            themeKey = key == null ? "frost" : key;

            if (themeKey == "paper" || themeKey == "flat")
            {
                // 浅色玻璃
                glassTop = Color.FromArgb(190, 252, 252, 253);
                glassBottom = Color.FromArgb(176, 234, 236, 242);
                textMain = Color.FromArgb(26, 30, 38);
                textSub = Color.FromArgb(104, 112, 128);
                textDim = Color.FromArgb(150, 156, 170);
                cellHover = Color.FromArgb(18, 0, 0, 0);
                rowHover = Color.FromArgb(12, 0, 0, 0);
                hairLine = Color.FromArgb(26, 0, 0, 0);
                btnText = Color.White;
                if (themeKey == "paper") { accent = Color.FromArgb(180, 132, 64); }
                else if (themeKey == "flat") { accent = Color.FromArgb(38, 38, 44); }
                else { accent = Color.FromArgb(58, 110, 240); }
            }
            else if (themeKey == "neon")
            {
                glassTop = Color.FromArgb(164, 34, 26, 58);
                glassBottom = Color.FromArgb(150, 18, 14, 34);
                textMain = Color.FromArgb(246, 240, 255);
                textSub = Color.FromArgb(164, 148, 204);
                textDim = Color.FromArgb(126, 112, 164);
                cellHover = Color.FromArgb(26, 255, 255, 255);
                rowHover = Color.FromArgb(20, 255, 255, 255);
                hairLine = Color.FromArgb(30, 255, 255, 255);
                accent = Color.FromArgb(150, 110, 255);
                btnText = Color.White;
            }
            else if (themeKey == "classic")
            {
                glassTop = Color.FromArgb(168, 22, 22, 25);
                glassBottom = Color.FromArgb(152, 12, 12, 14);
                textMain = Color.FromArgb(246, 246, 246);
                textSub = Color.FromArgb(146, 146, 154);
                textDim = Color.FromArgb(112, 112, 120);
                cellHover = Color.FromArgb(26, 255, 255, 255);
                rowHover = Color.FromArgb(20, 255, 255, 255);
                hairLine = Color.FromArgb(24, 255, 255, 255);
                accent = Color.FromArgb(120, 200, 255);
                btnText = Color.FromArgb(14, 16, 20);
            }
            else
            {
                // frost：深色毛玻璃（默认）
                glassTop = Color.FromArgb(160, 36, 40, 52);
                glassBottom = Color.FromArgb(142, 17, 20, 28);
                textMain = Color.FromArgb(246, 248, 252);
                textSub = Color.FromArgb(150, 160, 180);
                textDim = Color.FromArgb(112, 122, 142);
                cellHover = Color.FromArgb(26, 255, 255, 255);
                rowHover = Color.FromArgb(20, 255, 255, 255);
                hairLine = Color.FromArgb(24, 255, 255, 255);
                accent = Color.FromArgb(84, 132, 255);
                btnText = Color.White;
            }

            if (ready) { Render(); }
        }

        // ================= 日志目录（与主程序共享）=================
        private static string LogDir
        {
            get
            {
                string local = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "logs");
                try
                {
                    if (Directory.Exists(local)) { return local; }
                }
                catch (Exception) { }
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskTidy", "logs");
            }
        }

        public DeskWidgetForm()
        {
            DateTime ctorT0 = DateTime.Now;
            FormBorderStyle = FormBorderStyle.None;
            MinimumSize = new Size(1, 1);
            MaximumSize = new Size(4096, 4096);
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = "整理挂件";

            ApplyTheme(ReadSharedTheme());
            noise = MakeNoise(64);

            timer.Interval = 33;
            timer.Tick += OnTick;

            wheelFilter = new WheelRouter(this);
            Application.AddMessageFilter(wheelFilter);

            msCtor = (long)(DateTime.Now - ctorT0).TotalMilliseconds;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000;
                return cp;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (wheelFilter != null)
            {
                Application.RemoveMessageFilter(wheelFilter);
                wheelFilter = null;
            }
            timer.Stop();
            base.OnFormClosed(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DateTime hT0 = DateTime.Now;
            using (Graphics g = CreateGraphics()) { dpi = g.DpiX / 96f; }
            if (dpi < 1f) dpi = 1f;
            if (dpi > 3f) dpi = 3f;
            msDpi = (long)(DateTime.Now - hT0).TotalMilliseconds;

            expandW = S(EXPAND_W);
            expandH = S(EXPAND_H);
            LoadSize();
            collapseW = S(COLLAPSE_W);
            collapseH = S(COLLAPSE_H);

            DateTime t1 = DateTime.Now;
            MakeFonts();
            msFonts = (long)(DateTime.Now - t1).TotalMilliseconds;

            curW = collapseW;
            curH = collapseH;
            targetW = collapseW;
            targetH = collapseH;
            ready = true;

            // 启动时不再扫描桌面（列表等第一次展开时再读），先出条子
            DateTime t2 = DateTime.Now;
            ApplyBounds();
            msBounds = (long)(DateTime.Now - t2).TotalMilliseconds;

            DateTime t3 = DateTime.Now;
            CaptureBackdrop();
            msCapture = (long)(DateTime.Now - t3).TotalMilliseconds;

            DateTime t4 = DateTime.Now;
            Render();
            msRender1 = (long)(DateTime.Now - t4).TotalMilliseconds;

            timer.Start();
        }

        private int S(int v) { return (int)Math.Round(v * dpi); }

        private static string ReadSharedTheme()
        {
            try
            {
                string f = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DeskTidy", "suite.ini");
                if (!File.Exists(f)) { return "frost"; }
                string[] lines = File.ReadAllLines(f, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i].Trim();
                    if (ln.StartsWith("Theme=", StringComparison.OrdinalIgnoreCase))
                    {
                        return ln.Substring(6).Trim();
                    }
                }
            }
            catch (Exception) { }
            return "frost";
        }

        private void MakeFonts()
        {
            fTitle = new Font("Microsoft YaHei UI", 10.8f, FontStyle.Bold, GraphicsUnit.Point);
            fBody = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular, GraphicsUnit.Point);
            fSmall = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular, GraphicsUnit.Point);
            fTiny = new Font("Microsoft YaHei UI", 7.6f, FontStyle.Regular, GraphicsUnit.Point);
            fNum = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular, GraphicsUnit.Point);
            fBtn = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold, GraphicsUnit.Point);
        }

        // ================= 布局 =================
        private void ApplyBounds()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = (int)curW;
            int h = (int)curH;
            if (w < 10) w = 10;
            if (h < 10) h = 10;

            int gap = S(12);
            int x;
            if (expanded)
            {
                x = wa.Right - w - gap;
                if (x < wa.Left) { x = wa.Left; }
            }
            else
            {
                x = wa.Right - w;
            }
            int y = wa.Top + (wa.Height - h) / 2;
            if (y < wa.Top) { y = wa.Top; }
            Bounds = new Rectangle(x, y, w, h);
            ForceResize(x, y, w, h);
        }

        private const int SWP_NOZORDER = 0x0004;
        private const int SWP_NOMOVE = 0x0002;
        private const int SWP_NOSIZE = 0x0001;
        private const int SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int x, int y, int cx, int cy, uint uFlags);

        // 把自己顶到最上层窗口带的最前面，强行展开时用
        private void RaiseTopmost()
        {
            if (Handle == IntPtr.Zero) { return; }
            try
            {
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            catch (Exception) { }
        }

        // 收起态只有 44 宽，WinForms 会把窗口宽度抬到系统最小窗口宽度，这里直接改回来
        private void ForceResize(int x, int y, int w, int h)
        {
            if (Handle == IntPtr.Zero) { return; }
            SetWindowPos(Handle, IntPtr.Zero, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!ready) { return; }

            bool dirty = false;
            float dw = targetW - curW;
            float dh = targetH - curH;
            if (Math.Abs(dw) > 0.5f || Math.Abs(dh) > 0.5f)
            {
                curW += dw * 0.34f;
                curH += dh * 0.34f;
                dirty = true;
            }
            else if (curW != targetW || curH != targetH)
            {
                curW = targetW;
                curH = targetH;
                dirty = true;
            }

            bool moving = dirty || resizing;
            if (moving && !wasMoving)
            {
                animFrames = 0;
                animT0 = DateTime.Now;
                // 动画开头先淡一点，让缩放不显生硬
                animAlpha = 0.66f;
                refinedThisAnim = false;
                timer.Interval = 15;
            }
            else if (!moving && wasMoving)
            {
                timer.Interval = 33;
                try
                {
                    File.AppendAllText(Path.Combine(Path.GetTempPath(), "widget-anim.log"),
                        string.Format("{0:HH:mm:ss} frames={1} ms={2} fps={3:0.0}\r\n",
                        DateTime.Now, animFrames, (int)(DateTime.Now - animT0).TotalMilliseconds,
                        animFrames * 1000.0 / Math.Max(1, (DateTime.Now - animT0).TotalMilliseconds)));
                }
                catch (Exception) { }
            }
            wasMoving = moving;

            if (moving)
            {
                animFrames++;
                animAlpha += (1f - animAlpha) * 0.34f;
                if (animAlpha > 0.995f) { animAlpha = 1f; }

                // 快到位时补一帧清晰图，收尾不会糊
                if (!refinedThisAnim && targetW > 8 && targetH > 8 &&
                    Math.Abs(targetW - curW) < targetW * 0.45f &&
                    Math.Abs(targetH - curH) < targetH * 0.45f)
                {
                    refinedThisAnim = true;
                    forceCrisp = true;
                }

                ApplyBounds();
                Render();
            }
            else if (expanded && iconDirty)
            {
                // 后台补到新图标了，空闲时刷一帧
                iconDirty = false;
                Render();
            }

            // 点了挂件以外的地方 -> 自动收起（挂件内部怎么点都不收）
            if (expanded)
            {
                bool down = (GetAsyncKeyState(0x01) & 0x8000) != 0;
                if (down && !prevLBtn)
                {
                    Point cp = Cursor.Position;
                    bool outside = !Bounds.Contains(cp);
                    if (!outside)
                    {
                        IntPtr at = WindowFromPoint(new POINT { X = cp.X, Y = cp.Y });
                        if (at != IntPtr.Zero && at != Handle && GetAncestor(at, 2) != Handle) { outside = true; }
                    }
                    if (outside && !dialogOpen) { ToggleExpand(false); }
                }
                prevLBtn = down;
            }
            else { prevLBtn = false; }

            // 展开状态下被别的软件压上来 -> 自动收起（双击强行展开的不收回）
            if (expanded && !forcePinned)
            {
                if (++coverTick >= 16)
                {
                    coverTick = 0;
                    if (IsCovered(Bounds, 0.30))
                    {
                        targetW = collapseW;
                        targetH = collapseH;
                        scrollY = 0;
                    }
                }
            }
            else
            {
                // 收起时空闲，顺手把背景重新采一次，展开时不会用到过期的模糊底
                if (++coverTick >= 90)
                {
                    coverTick = 0;
                    CaptureBackdrop();
                }
            }

            if (status.Length > 0 && (DateTime.Now - statusTime).TotalSeconds > 4.5)
            {
                status = "";
                Render();
            }
        }

        // 展开前先看看这块地方是不是被别的软件压着
        private bool DesktopIsFree()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = expandW;
            int h = expandH;
            int x = wa.Right - w - S(12);
            if (x < wa.Left) { x = wa.Left; }
            int y = wa.Top + (wa.Height - h) / 2;
            if (y < wa.Top) { y = wa.Top; }

            return !IsCovered(new Rectangle(x, y, w, h), 0.55);
        }

        private void ToggleExpand(bool on)
        {
            ToggleExpand(on, false);
        }

        // force = 用户双击竖条，无视「被挡住」直接弹出来
        private void ToggleExpand(bool on, bool force)
        {
            if (on)
            {
                if (!force && !DesktopIsFree())
                {
                    SetStatus("被窗口挡住，双击可强行展开");
                    try
                    {
                        tip.Show("被其他窗口挡住，双击竖条可以强行展开",
                            this, Width / 2 - 20, Height / 2, 2200);
                    }
                    catch (Exception) { }
                    return;
                }

                // 先把要露出来的那块背景拍下来，再开始长出来
                CaptureBackdrop();
                ScanDesk();
                expanded = true;
                targetW = expandW;
                targetH = expandH;
                forcePinned = force;
                if (force)
                {
                    status = "";
                    RaiseTopmost();
                }
            }
            else
            {
                expanded = false;
                forcePinned = false;
                targetW = collapseW;
                targetH = collapseH;
                scrollY = 0;
            }

            animAlpha = 0.66f;
            refinedThisAnim = false;
            wasMoving = true;
            timer.Interval = 15;
            timer.Start();
        }

        // ================= 尺寸配置 =================
        private static string SizeFile
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DeskTidy", "widget.ini");
            }
        }

        private void LoadSize()
        {
            try
            {
                if (!File.Exists(SizeFile)) { return; }
                string[] lines = File.ReadAllLines(SizeFile, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string[] kv = lines[i].Split('=');
                    if (kv.Length != 2) { continue; }
                    int v;
                    if (!int.TryParse(kv[1].Trim(), out v) || v <= 0) { continue; }
                    if (kv[0].Trim() == "w") { expandW = S(v); }
                    else if (kv[0].Trim() == "h") { expandH = S(v); }
                }
            }
            catch (Exception) { }

            // 存档里的尺寸异常（比如旧版上下缩放失灵时被拖成极值）就拉回可用范围
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int loW = S(300), hiW = Math.Max(S(320), (int)(wa.Width * 0.62));
            int loH = S(360), hiH = Math.Max(S(420), wa.Height - S(40));
            if (expandW < loW) { expandW = loW; }
            if (expandW > hiW) { expandW = hiW; }
            if (expandH < loH) { expandH = loH; }
            if (expandH > hiH) { expandH = hiH; }
        }

        private void SaveSize()
        {
            try
            {
                string dir = Path.GetDirectoryName(SizeFile);
                if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                File.WriteAllText(SizeFile,
                    "w=" + (int)Math.Round(expandW / dpi) + "\r\n" +
                    "h=" + (int)Math.Round(expandH / dpi) + "\r\n", Encoding.UTF8);
            }
            catch (Exception) { }
        }

        // 按鼠标位移算新尺寸：左边往左拖变宽、往上拖变高，反方向就是变窄变矮
        private void ApplyResizeDelta(int dx, int dy)
        {
            ResizeTo(resizeStartW - dx * 2, resizeStartH - dy * 2);
        }

        private void ResizeTo(int w, int h)
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;

            int minW = S(300), maxW = Math.Max(S(320), (int)(wa.Width * 0.62));
            int minH = S(360), maxH = Math.Max(S(420), wa.Height - S(40));

            if (w < minW) { w = minW; }
            if (w > maxW) { w = maxW; }
            if (h < minH) { h = minH; }
            if (h > maxH) { h = maxH; }

            expandW = w;
            expandH = h;
            targetW = w;
            targetH = h;
            curW = w;
            curH = h;
            wasMoving = true;
            refinedThisAnim = false;
            animAlpha = 0.9f;

            ApplyBounds();
            Render();
        }

        // ================= 扫描 =================
        private void ScanDesk()
        {
            files.Clear();
            folders.Clear();

            string desk = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            try
            {
                DirectoryInfo di = new DirectoryInfo(desk);

                DirectoryInfo[] dirs = di.GetDirectories();
                for (int i = 0; i < dirs.Length; i++)
                {
                    DirectoryInfo d = dirs[i];
                    if ((d.Attributes & FileAttributes.Hidden) == FileAttributes.Hidden) { continue; }
                    if ((d.Attributes & FileAttributes.System) == FileAttributes.System) { continue; }

                    Entry e = new Entry();
                    e.Name = d.Name;
                    e.FullName = d.FullName;
                    e.IsDir = true;
                    e.Ext = "";
                    e.Time = d.LastWriteTime;
                    e.Count = CountIn(d.FullName);
                    folders.Add(e);
                }
                folders.Sort(delegate(Entry a, Entry b)
                {
                    return string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
                });

                FileInfo[] arr = di.GetFiles();
                for (int i = 0; i < arr.Length; i++)
                {
                    FileInfo f = arr[i];
                    if ((f.Attributes & FileAttributes.Hidden) == FileAttributes.Hidden) { continue; }
                    if ((f.Attributes & FileAttributes.System) == FileAttributes.System) { continue; }
                    if (Array.IndexOf(SkipNames, f.Name.ToLowerInvariant()) >= 0) { continue; }
                    if (!IsDocOrImage(f.Extension)) { continue; }   // 挂件只收文档和图片，应用/快捷方式/压缩包等不显示

                    Entry fe = new Entry();
                    fe.Name = f.Name;
                    if (f.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                        f.Extension.Equals(".url", StringComparison.OrdinalIgnoreCase))
                    {
                        fe.Name = Path.GetFileNameWithoutExtension(f.Name);
                    }
                    fe.FullName = f.FullName;
                    fe.IsDir = false;
                    fe.Ext = f.Extension;
                    fe.Size = f.Length;
                    fe.Time = f.LastWriteTime;
                    files.Add(fe);
                }
            }
            catch (Exception ex)
            {
                SetStatus("读取桌面失败：" + ex.Message);
            }

            BuildRows();

            if (files.Count == 0 && folders.Count == 0) { SetStatus("桌面已经很干净了"); }
            if (expanded) { Render(); }
        }

        // 挂件只显示文档与图片：.doc/.pdf/.ppt/.xlsx 之类 + 常见图片
        private static readonly HashSet<string> DocImageExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // 文档
            ".doc", ".docx", ".docm", ".rtf", ".odt", ".txt", ".md", ".wps",
            ".pdf", ".xps", ".epub", ".mobi", ".djvu",
            // 表格 / 演示
            ".xls", ".xlsx", ".xlsm", ".csv", ".et", ".ppt", ".pptx", ".pps", ".ppsx", ".dps", ".key", ".numbers", ".pages",
            // 图片
            ".jpg", ".jpeg", ".jfif", ".png", ".gif", ".bmp", ".webp", ".heic", ".avif",
            ".tif", ".tiff", ".svg", ".ico", ".psd", ".ai", ".eps", ".raw", ".cr2", ".nef", ".arw", ".dng"
        };

        private static bool IsDocOrImage(string ext)
        {
            if (string.IsNullOrEmpty(ext)) { return false; }
            return DocImageExt.Contains(ext);
        }

        private static int CountIn(string dir)
        {
            try { return Directory.GetFiles(dir).Length; }
            catch (Exception) { return 0; }
        }

        private static string GroupName(DateTime t, DateTime today, DateTime now)
        {
            TimeSpan age = now - t;
            if (t.Date == today) { return "今天"; }
            if (age.TotalDays <= 7) { return "最近一周"; }
            if (age.TotalDays <= 30) { return "最近一月"; }
            return "更早";
        }

        private void BuildRows()
        {
            flat.Clear();
            if (files.Count == 0) { return; }

            List<Entry> sorted = new List<Entry>(files);
            sorted.Sort(delegate(Entry a, Entry b) { return b.Time.CompareTo(a.Time); });

            DateTime now = DateTime.Now;
            DateTime today = now.Date;
            string[] order = new string[] { "今天", "最近一周", "最近一月", "更早" };

            for (int gi = 0; gi < order.Length; gi++)
            {
                List<Entry> bucket = new List<Entry>();
                for (int i = 0; i < sorted.Count; i++)
                {
                    if (GroupName(sorted[i].Time, today, now) == order[gi]) { bucket.Add(sorted[i]); }
                }
                if (bucket.Count == 0) { continue; }
                flat.Add(new RowItem(true, order[gi] + "  (" + bucket.Count + ")", null));
                for (int i = 0; i < bucket.Count; i++) { flat.Add(new RowItem(false, null, bucket[i])); }
            }
        }

        private void SetStatus(string s)
        {
            status = s;
            statusTime = DateTime.Now;
        }

        // ================= 整理 / 撤销 =================
        private void RunOrganize()
        {
            if (files.Count == 0) { SetStatus("桌面没有可整理的文件"); Render(); return; }

            string desk = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            int moved = 0;
            int failed = 0;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + desk);

            for (int i = 0; i < files.Count; i++)
            {
                Entry fe = files[i];
                try
                {
                    string cat = Rules.Of(fe.Ext);
                    string dir = Path.Combine(desk, cat);
                    if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                    string dest = UniquePath(dir, fe.Name);
                    File.Move(fe.FullName, dest);
                    sb.AppendLine(fe.FullName + "\t" + dest);
                    moved++;
                }
                catch (Exception)
                {
                    failed++;
                }
            }

            if (moved > 0)
            {
                try
                {
                    if (!Directory.Exists(LogDir)) { Directory.CreateDirectory(LogDir); }
                    File.WriteAllText(Path.Combine(LogDir, "整理记录_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"),
                        sb.ToString(), new UTF8Encoding(true));
                }
                catch (Exception) { }
            }

            ScanDesk();
            SetStatus(failed > 0
                ? string.Format("已整理 {0} 个，{1} 个被占用", moved, failed)
                : string.Format("已整理 {0} 个文件", moved));
            Render();
        }

        private void RunUndo()
        {
            try
            {
                string logFile = FindLatestLog();
                int restored = 0;
                int missing = 0;
                int failed = 0;
                string firstError = "";
                int rounds = 0;

                // 记录可能已经被撤过、也可能格式不同，最多往前找 5 份
                while (logFile != null && rounds < 5)
                {
                    rounds++;
                    List<string[]> pairs = ReadLog(logFile);
                    if (pairs.Count == 0) { ArchiveLog(logFile); logFile = FindLatestLog(); continue; }

                    restored = 0;
                    missing = 0;
                    failed = 0;
                    firstError = "";

                    for (int i = pairs.Count - 1; i >= 0; i--)
                    {
                        string from = pairs[i][0];
                        string to = pairs[i][1];
                        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to)) { continue; }
                        if (!File.Exists(to))
                        {
                            if (File.Exists(from)) { continue; }
                            missing++;
                            continue;
                        }
                        try
                        {
                            string dir = Path.GetDirectoryName(from);
                            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                            File.Move(to, UniquePath(dir, Path.GetFileName(to)));
                            restored++;
                        }
                        catch (Exception ex)
                        {
                            failed++;
                            if (firstError.Length == 0) { firstError = ex.Message; }
                        }
                    }

                    ArchiveLog(logFile);
                    if (restored > 0 || failed > 0) { break; }
                    logFile = FindLatestLog();
                }

                ScanDesk();

                if (restored == 0 && failed == 0 && missing == 0)
                {
                    SetStatus("没有可撤销的整理记录");
                }
                else if (failed > 0)
                {
                    SetStatus(string.Format("已撤销 {0} 个，{1} 个失败：{2}", restored, failed, firstError));
                }
                else if (restored == 0)
                {
                    SetStatus(string.Format("原位置已存在同名文件，{0} 个未还原", missing));
                }
                else
                {
                    SetStatus(string.Format("已撤销，还原 {0} 个文件", restored));
                }
                Render();
            }
            catch (Exception ex)
            {
                SetStatus("撤销失败：" + ex.Message);
                Render();
            }
        }

        private static string FindLatestLog()
        {
            try
            {
                if (!Directory.Exists(LogDir)) { return null; }
                List<string> list = new List<string>();
                list.AddRange(Directory.GetFiles(LogDir, "整理记录_*.txt"));
                list.AddRange(Directory.GetFiles(LogDir, "整理记录_*.json"));
                list.Sort(StringComparer.OrdinalIgnoreCase);
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (list[i].IndexOf(".undone", StringComparison.OrdinalIgnoreCase) >= 0) { continue; }
                    if (list[i].EndsWith("_已撤销.log", StringComparison.OrdinalIgnoreCase)) { continue; }
                    return list[i];
                }
            }
            catch (Exception) { }
            return null;
        }

        private static List<string[]> ReadLog(string file)
        {
            List<string[]> pairs = new List<string[]>();
            string[] lines = File.ReadAllLines(file, Encoding.UTF8);
            bool json = file.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#")) { continue; }

                if (json || line.StartsWith("{"))
                {
                    string a = JsonValue(line, "from");
                    string b = JsonValue(line, "to");
                    if (a != null && b != null) { pairs.Add(new string[] { a, b }); }
                }
                else
                {
                    string[] parts = line.Split('\t');
                    if (parts.Length >= 2 && parts[0].Length > 0 && parts[1].Length > 0)
                    {
                        pairs.Add(new string[] { parts[0], parts[1] });
                    }
                }
            }
            return pairs;
        }

        private static string JsonValue(string line, string key)
        {
            string tag = "\"" + key + "\"";
            int i = line.IndexOf(tag, StringComparison.OrdinalIgnoreCase);
            if (i < 0) { return null; }
            i = line.IndexOf(':', i + tag.Length);
            if (i < 0) { return null; }
            i = line.IndexOf('"', i + 1);
            if (i < 0) { return null; }
            StringBuilder sb = new StringBuilder();
            i++;
            while (i < line.Length)
            {
                char c = line[i];
                if (c == '\\' && i + 1 < line.Length)
                {
                    char n = line[i + 1];
                    if (n == '\\') { sb.Append('\\'); i += 2; continue; }
                    if (n == '"') { sb.Append('"'); i += 2; continue; }
                    if (n == '/') { sb.Append('/'); i += 2; continue; }
                    if (n == 'n') { sb.Append('\n'); i += 2; continue; }
                    if (n == 'r') { sb.Append('\r'); i += 2; continue; }
                    if (n == 't') { sb.Append('\t'); i += 2; continue; }
                    sb.Append(n);
                    i += 2;
                    continue;
                }
                if (c == '"') { break; }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        private static void ArchiveLog(string file)
        {
            try
            {
                string dir = Path.GetDirectoryName(file);
                string name = Path.GetFileNameWithoutExtension(file);
                while (name.EndsWith(".undone", StringComparison.OrdinalIgnoreCase))
                {
                    name = name.Substring(0, name.Length - 7);
                }
                string dest = Path.Combine(dir, name + "_已撤销.log");
                if (File.Exists(dest))
                {
                    dest = Path.Combine(dir, name + "_已撤销_" + DateTime.Now.ToString("HHmmss") + ".log");
                }
                File.Move(file, dest);
            }
            catch (Exception) { }
        }

        private static string UniquePath(string dir, string name)
        {
            if (string.IsNullOrEmpty(dir)) { dir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop); }
            string p = Path.Combine(dir, name);
            if (!File.Exists(p)) { return p; }
            string b = Path.GetFileNameWithoutExtension(name);
            string e = Path.GetExtension(name);
            for (int i = 2; i < 1000; i++)
            {
                p = Path.Combine(dir, string.Format("{0} ({1}){2}", b, i, e));
                if (!File.Exists(p)) { return p; }
            }
            return Path.Combine(dir, string.Format("{0}_{1}{2}", b, Guid.NewGuid().ToString("N").Substring(0, 6), e));
        }

        private static void Open(string path)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = path;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception)
            {
                try { Process.Start("explorer.exe", "\"" + path + "\""); }
                catch (Exception) { }
            }
        }

        // ================= 滚轮 =================
        internal void ScrollBy(int dir)
        {
            if (!expanded) { return; }
            scrollY += dir * S(36) * 2;
            ClampScroll();
            Render();
        }

        private void ClampScroll()
        {
            int content = ContentHeight();
            int viewH = viewBottomCache - viewTopCache;
            if (viewH < 1) { viewH = 1; }
            maxScroll = content - viewH;
            if (maxScroll < 0) { maxScroll = 0; }
            if (scrollY < 0) { scrollY = 0; }
            if (scrollY > maxScroll) { scrollY = maxScroll; }
        }

        private int ContentHeight()
        {
            int total = 0;
            for (int i = 0; i < flat.Count; i++)
            {
                total += flat[i].IsHeader ? S(26) : S(36);
            }
            return total;
        }

        // ================= 鼠标 =================
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            justResized = false;

            if (expanded && e.Button == MouseButtons.Left && InGrip(e.Location))
            {
                resizing = true;
                resizeStart = Cursor.Position;
                resizeStartW = expandW;
                resizeStartH = expandH;
                return;
            }

            // 按在文件行上：先记下来，等真正拖起来再进入拖拽
            if (expanded && e.Button == MouseButtons.Left)
            {
                for (int i = 0; i < fileRects.Count; i++)
                {
                    if (fileRects[i].Contains(e.Location))
                    {
                        RowItem it = flat[fileRowIndex[i]];
                        if (it.Item != null)
                        {
                            dragEntry = it.Item;
                            dragFrom = e.Location;
                            dragNow = e.Location;
                            dragArmed = true;
                        }
                        break;
                    }
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (resizing)
            {
                Point now = Cursor.Position;
                ApplyResizeDelta(now.X - resizeStart.X, now.Y - resizeStart.Y);
                return;
            }

            if (!expanded)
            {
                bool inHandle = rectHandle.Contains(e.Location);
                if (inHandle != hoverCollapse) { hoverCollapse = inHandle; Render(); }
                return;
            }

            // 拖拽中：跟手更新落点，高亮目标文件夹
            if (dragArmed && (Control.MouseButtons & MouseButtons.Left) != 0)
            {
                dragNow = e.Location;
                int dx = e.Location.X - dragFrom.X;
                int dy = e.Location.Y - dragFrom.Y;
                if (!dragging && (Math.Abs(dx) > S(5) || Math.Abs(dy) > S(5))) { dragging = true; }

                if (dragging)
                {
                    int f = -1;
                    for (int i = 0; i < folderRects.Count; i++)
                    {
                        if (folderRects[i].Contains(e.Location)) { f = i; break; }
                    }
                    dropFolder = f;
                    hoverFolder = f;
                    hoverFile = -1;
                    Cursor = Cursors.Hand;
                    Render();
                    return;
                }
            }

            int oldFolder = hoverFolder;
            int oldFile = hoverFile;
            bool d1 = hoverCollapse, d2 = hoverRefresh, d3 = hoverRun, d4 = hoverUndo;

            hoverFolder = -1;
            hoverFile = -1;

            for (int i = 0; i < folderRects.Count; i++)
            {
                if (folderRects[i].Contains(e.Location)) { hoverFolder = i; break; }
            }
            for (int i = 0; i < fileRects.Count; i++)
            {
                if (fileRects[i].Contains(e.Location)) { hoverFile = fileRowIndex[i]; break; }
            }

            hoverCollapse = rectCollapse.Contains(e.Location);
            hoverRefresh = rectRefresh.Contains(e.Location);
            hoverRun = rectRun.Contains(e.Location);
            hoverUndo = rectUndo.Contains(e.Location);

            hoverGrip = InGrip(e.Location);
            Cursor = hoverGrip ? Cursors.SizeWE : Cursors.Default;

            if (oldFolder != hoverFolder || oldFile != hoverFile ||
                d1 != hoverCollapse || d2 != hoverRefresh || d3 != hoverRun || d4 != hoverUndo)
            {
                Render();
            }
            else if (hoverGrip || justResized) { Render(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverFolder = -1;
            hoverFile = -1;
            hoverCollapse = hoverRefresh = hoverRun = hoverUndo = false;
            hoverGrip = false;
            Cursor = Cursors.Default;
            Render();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (e.Button == MouseButtons.Right)
            {
                ContextMenuStrip menu = new ContextMenuStrip();
                menu.Font = new Font("Microsoft YaHei UI", 9f);

                // 点在文件夹格子上：给它单独一个「解散」入口
                int hitFolder = HitFolder(e.Location);
                if (expanded && hitFolder >= 0 && hitFolder < folders.Count)
                {
                    Entry fd = folders[hitFolder];
                    ToolStripMenuItem mDissolve = new ToolStripMenuItem(
                        "解散「" + fd.Name + "」（文件放回桌面）");
                    mDissolve.Click += delegate { DissolveFolder(fd); };
                    menu.Items.Add(mDissolve);
                    menu.Items.Add(new ToolStripSeparator());
                }

                ToolStripMenuItem mOpen = new ToolStripMenuItem("打开桌面文件夹");
                mOpen.Click += delegate { Open(Environment.GetFolderPath(Environment.SpecialFolder.Desktop)); };
                menu.Items.Add(mOpen);

                ToolStripMenuItem mRefresh = new ToolStripMenuItem("刷新列表");
                mRefresh.Click += delegate { ScanDesk(); SetStatus("已刷新"); Render(); };
                menu.Items.Add(mRefresh);

                menu.Items.Add(new ToolStripSeparator());

                ToolStripMenuItem mOrganize = new ToolStripMenuItem("一键整理");
                mOrganize.Click += delegate { RunOrganize(); };
                menu.Items.Add(mOrganize);

                ToolStripMenuItem mUndo = new ToolStripMenuItem("撤销上次整理");
                mUndo.Click += delegate { RunUndo(); };
                menu.Items.Add(mUndo);

                menu.Items.Add(new ToolStripSeparator());

                ToolStripMenuItem mQuit = new ToolStripMenuItem("退出挂件");
                mQuit.Click += delegate { Close(); };
                menu.Items.Add(mQuit);

                menu.Show(this, e.Location);
                return;
            }

            if (e.Button != MouseButtons.Left) { return; }

            if (resizing)
            {
                resizing = false;
                justResized = true;
                SaveSize();
                return;
            }

            if (!expanded)
            {
                if (rectHandle.Contains(e.Location))
                {
                    // 被窗口挡住时，双击竖条强行展开
                    bool dbl = lastBarClick != DateTime.MinValue &&
                               (DateTime.Now - lastBarClick).TotalMilliseconds < 450;
                    if (dbl)
                    {
                        lastBarClick = DateTime.MinValue;
                        ToggleExpand(true, true);
                    }
                    else
                    {
                        lastBarClick = DateTime.Now;
                        ToggleExpand(true);
                    }
                }
                return;
            }

            if (rectCollapse.Contains(e.Location)) { ToggleExpand(false); return; }
            if (rectRefresh.Contains(e.Location)) { ScanDesk(); SetStatus("已刷新"); Render(); return; }
            if (rectUndo.Contains(e.Location)) { RunUndo(); return; }
            if (rectRun.Contains(e.Location)) { RunOrganize(); return; }

            // 拖到文件夹格子上松手 = 把这个文件移进该文件夹
            if (dragging)
            {
                Entry moved = dragEntry;
                int f = dropFolder;
                ResetDrag();
                if (moved != null && f >= 0 && f < folders.Count)
                {
                    MoveIntoFolder(moved, folders[f]);
                }
                else
                {
                    SetStatus("取消移动");
                    Render();
                }
                return;
            }
            ResetDrag();

            for (int i = 0; i < folderRects.Count; i++)
            {
                if (folderRects[i].Contains(e.Location))
                {
                    if (i < folders.Count) { Open(folders[i].FullName); }
                    return;
                }
            }

            for (int i = 0; i < fileRects.Count; i++)
            {
                if (fileRects[i].Contains(e.Location))
                {
                    RowItem it = flat[fileRowIndex[i]];
                    if (it.Item != null) { Open(it.Item.FullName); }
                    return;
                }
            }

            // 点在挂件内部的空白处：什么都不做，只有点挂件以外的地方才收起
        }

        // ================= 拖拽 / 解散文件夹 =================
        private int HitFolder(Point p)
        {
            for (int i = 0; i < folderRects.Count; i++)
            {
                if (folderRects[i].Contains(p)) { return i; }
            }
            return -1;
        }

        private void ResetDrag()
        {
            dragArmed = false;
            dragging = false;
            dragEntry = null;
            dropFolder = -1;
            Cursor = Cursors.Default;
        }

        private void MoveIntoFolder(Entry file, Entry folder)
        {
            try
            {
                string dest = UniquePath(folder.FullName, file.Name);
                File.Move(file.FullName, dest);
                SetStatus("已移入「" + folder.Name + "」");
            }
            catch (Exception ex)
            {
                SetStatus("移动失败：" + ex.Message);
            }
            DragLog("移入", file.FullName, folder.FullName);
            ScanDesk();
            Render();
        }

        // 解散文件夹：里面的文件全部放回桌面，文件夹空了就删掉
        private void DissolveFolder(Entry folder)
        {
            int fileCount = 0;
            int subCount = 0;
            try
            {
                fileCount = Directory.GetFiles(folder.FullName).Length;
                subCount = Directory.GetDirectories(folder.FullName).Length;
            }
            catch (Exception) { }

            string ask = subCount > 0
                ? string.Format("「{0}」里有 {1} 个文件、{2} 个子文件夹。\r\n\r\n会把 {1} 个文件放回桌面（子文件夹保留），继续吗？",
                    folder.Name, fileCount, subCount)
                : string.Format("「{0}」里的 {1} 个文件会全部放回桌面，然后删掉这个文件夹。\r\n\r\n继续吗？",
                    folder.Name, fileCount);

            DialogResult ans;
            dialogOpen = true;
            try
            {
                ans = MessageBox.Show(ask, "解散文件夹", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
            }
            finally { dialogOpen = false; }
            if (ans != DialogResult.Yes) { return; }

            string desk = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            int moved = 0, failed = 0;
            try
            {
                string[] list = Directory.GetFiles(folder.FullName);
                for (int i = 0; i < list.Length; i++)
                {
                    try
                    {
                        string dest = UniquePath(desk, Path.GetFileName(list[i]));
                        File.Move(list[i], dest);
                        moved++;
                        DragLog("解散放回", list[i], dest);
                    }
                    catch (Exception) { failed++; }
                }

                if (subCount == 0 && Directory.GetFileSystemEntries(folder.FullName).Length == 0)
                {
                    Directory.Delete(folder.FullName, false);
                }
            }
            catch (Exception ex)
            {
                SetStatus("解散失败：" + ex.Message);
                ScanDesk();
                Render();
                return;
            }

            SetStatus(failed > 0
                ? string.Format("已放回 {0} 个文件，{1} 个失败", moved, failed)
                : string.Format("已解散「{0}」，放回 {1} 个文件", folder.Name, moved));
            ScanDesk();
            Render();
        }

        private void DragLog(string action, string from, string to)
        {
            try
            {
                string dir = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "logs");
                if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                File.AppendAllText(Path.Combine(dir, "挂件操作.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + action + "\t" + from + "\t" + to + "\r\n",
                    Encoding.UTF8);
            }
            catch (Exception) { }
        }

        // 拖拽时跟着鼠标的小标签
        private void DrawDragGhost(Graphics g)
        {
            if (!dragging || dragEntry == null) { return; }

            string text = dragEntry.Name;
            int maxW = S(200);
            using (Font f = new Font("Microsoft YaHei UI", 9f))
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                SizeF sz = g.MeasureString(text, f, maxW, sf);
                int w = (int)Math.Min(maxW, sz.Width) + S(20);
                int h = (int)Math.Max(S(26), sz.Height) + S(4);

                int x = dragNow.X + S(10);
                int y = dragNow.Y - h / 2;
                if (x + w > Width - S(4)) { x = Width - w - S(4); }
                if (y < S(4)) { y = S(4); }

                Rectangle box = new Rectangle(x, y, w, h);
                using (GraphicsPath gp = Round(box, S(8)))
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(226, 38, 44, 64))) { g.FillPath(b, gp); }
                    using (Pen pen = new Pen(Color.FromArgb(150, 120, 170, 255), 1f)) { g.DrawPath(pen, gp); }
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 244, 247, 255)))
                {
                    RectangleF tf = new RectangleF(box.X + S(10), box.Y + S(2), box.Width - S(16), box.Height - S(4));
                    g.DrawString(text, f, b, tf, sf);
                }
            }
        }

        // ================= 图标 =================
        private static string IconKey(Entry e)
        {
            string ext = e.Ext == null ? "" : e.Ext.ToLowerInvariant();
            if (e.IsDir) { return "<dir>"; }
            if (ext == ".lnk" || ext == ".url" || ext == ".exe") { return e.FullName; }
            return ext.Length > 0 ? ext : "<none>";
        }

        private Bitmap IconFor(Entry e, int size)
        {
            string ext = e.Ext == null ? "" : e.Ext.ToLowerInvariant();
            string key = IconKey(e);

            Bitmap bmp;
            bool startWorker = false;
            lock (iconLock)
            {
                if (iconCache.TryGetValue(key, out bmp) && bmp != null) { return bmp; }
                if (iconQueued.Add(key)) { iconQueue.Add(e); startWorker = true; }
            }

            if (startWorker) { StartIconWorker(); }

            return e.IsDir ? PlaceholderFolder(size) : PlaceholderTile(ext, size);
        }

        // 抽系统图标一张要 30~50ms，放到后台线程做，界面不等它
        private void StartIconWorker()
        {
            lock (iconLock)
            {
                if (iconWorking) { return; }
                iconWorking = true;
            }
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
                Entry item = null;
                lock (iconLock)
                {
                    if (iconQueue.Count == 0) { iconWorking = false; return; }
                    item = iconQueue[0];
                    iconQueue.RemoveAt(0);
                }

                try
                {
                    string key = IconKey(item);
                    Bitmap bmp = LoadIcon(item.FullName);
                    if (bmp == null) { continue; }
                    bool keep = false;
                    lock (iconLock)
                    {
                        if (!iconCache.ContainsKey(key)) { iconCache[key] = bmp; keep = true; }
                    }
                    if (!keep) { bmp.Dispose(); }
                    else { iconDirty = true; }
                }
                catch (Exception) { }
            }
        }

        private void WarmIcon(Entry e)
        {
            try
            {
                string key = IconKey(e);
                lock (iconLock)
                {
                    if (iconCache.ContainsKey(key)) { return; }
                }
                Bitmap bmp = LoadIcon(e.FullName);
                if (bmp != null)
                {
                    lock (iconLock)
                    {
                        if (!iconCache.ContainsKey(key)) { iconCache[key] = bmp; return; }
                    }
                    bmp.Dispose();
                }
            }
            catch (Exception) { }
        }

        private Bitmap PlaceholderTile(string ext, int size)
        {
            string k = "t" + size + "|" + ext;
            Bitmap b;
            if (tileCache.TryGetValue(k, out b) && b != null) { return b; }
            b = FileTile(ext, size);
            tileCache[k] = b;
            return b;
        }

        private Bitmap PlaceholderFolder(int size)
        {
            string k = "d" + size;
            Bitmap b;
            if (tileCache.TryGetValue(k, out b) && b != null) { return b; }
            b = FolderTile(size);
            tileCache[k] = b;
            return b;
        }

        private Bitmap FolderTile(int size)
        {
            int s = Math.Max(size, 16);
            Bitmap bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(150, accent)))
                using (GraphicsPath body = Round(new RectangleF(0, s * 0.20f, s * 0.98f, s * 0.70f), s * 0.14f))
                using (GraphicsPath tab = Round(new RectangleF(0, s * 0.12f, s * 0.50f, s * 0.22f), s * 0.08f))
                {
                    g.FillPath(br, tab);
                    g.FillPath(br, body);
                }
            }
            return bmp;
        }

        private static Bitmap LoadIcon(string path)
        {
            // 快捷方式本身就有系统图标（目标图标 + 小箭头），先直接取，省掉解析 COM 的几十毫秒
            Bitmap bmp = LoadShellIcon(path);

            string target = path;
            if (bmp == null && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string r = ResolveShortcut(path);
                if (!string.IsNullOrEmpty(r) && (File.Exists(r) || Directory.Exists(r))) { target = r; }
                bmp = LoadShellIcon(target);
            }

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

        private static object shellShell;

        private static string ResolveShortcut(string lnk)
        {
            try
            {
                if (shellShell == null)
                {
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    if (t == null) { return null; }
                    shellShell = Activator.CreateInstance(t);
                }
                Type st = shellShell.GetType();
                object sc = st.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                    null, shellShell, new object[] { lnk });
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
                if (!File.Exists(path) && !Directory.Exists(path)) { return null; }
                SHFILEINFO info = new SHFILEINFO();
                IntPtr res = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), SHGFI_SYSICONINDEX);
                if (res == IntPtr.Zero) { return null; }

                Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                // 列表里最大只画 40px，用 48px 那档就够，Jumbo(256) 每张要几十毫秒
                Bitmap bmp = IconFromList(iid, SHIL_EXTRALARGE, info.iIcon);
                if (bmp == null) { bmp = IconFromList(iid, SHIL_JUMBO, info.iIcon); }
                if (bmp == null) { return null; }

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

        private static Bitmap CropToContent(Bitmap src)
        {
            int w = src.Width;
            int h = src.Height;
            if (w < 2 || h < 2) { return src; }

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
            if (maxX < 0) { return src; }

            int cw = maxX - minX + 1;
            int ch = maxY - minY + 1;
            int side = Math.Max(cw, ch);
            int pad = Math.Max(1, side / 32);
            side = Math.Min(side + pad * 2, Math.Max(w, h));

            if (side >= w - 2 && side <= w + 2 && minX <= 2 && minY <= 2) { return src; }

            Bitmap dst = new Bitmap(side, side, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src,
                    new Rectangle((side - cw) / 2, (side - ch) / 2, cw, ch),
                    new Rectangle(minX, minY, cw, ch),
                    GraphicsUnit.Pixel);
            }
            return dst;
        }

        private static Bitmap IconToBitmap(IntPtr hIcon)
        {
            try
            {
                using (Icon ico = Icon.FromHandle(hIcon))
                {
                    int w = ico.Width;
                    int h = ico.Height;
                    if (w <= 0 || h <= 0) { return null; }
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

        // 拿不到系统图标时，用扁平色块 + 扩展名兜底
        private static Bitmap FileTile(string ext, int size)
        {
            int s = Math.Max(size, 16);
            Bitmap bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (GraphicsPath gp = Round(new RectangleF(0, 0, s, s), s * 0.22f))
                {
                    using (SolidBrush b = new SolidBrush(TileColor(ext))) { g.FillPath(b, gp); }
                }
                string label = (ext ?? "").Replace(".", "").ToUpperInvariant();
                if (label.Length > 4) { label = label.Substring(0, 4); }
                if (label.Length == 0) { label = "FILE"; }
                using (Font f = new Font("Segoe UI", Math.Max(5f, s * 0.30f), FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(label, f, tb, new RectangleF(0, 0, s, s), sf);
                }
            }
            return bmp;
        }

        private static Color TileColor(string ext)
        {
            switch ((ext ?? "").ToLowerInvariant())
            {
                case ".psd": case ".ai": case ".eps":
                case ".max": case ".ma": case ".mb": case ".blend": case ".c4d": case ".ztl": case ".spp":
                    return Color.FromArgb(255, 96, 128);
                case ".png": case ".jpg": case ".jpeg": case ".gif": case ".webp": case ".bmp":
                    return Color.FromArgb(96, 176, 255);
                case ".mp4": case ".mov": case ".avi": case ".mkv":
                    return Color.FromArgb(160, 118, 255);
                case ".zip": case ".rar": case ".7z":
                    return Color.FromArgb(255, 176, 80);
                case ".exe": case ".msi":
                    return Color.FromArgb(96, 200, 160);
                case ".txt": case ".md": case ".pdf": case ".doc": case ".docx":
                    return Color.FromArgb(120, 168, 255);
                default:
                    return Color.FromArgb(126, 142, 168);
            }
        }

        // ================= 绘制 =================
        private static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static string SizeText(long b)
        {
            if (b < 1024L) { return b + " B"; }
            if (b < 1024L * 1024L) { return (b / 1024.0).ToString("0") + " KB"; }
            if (b < 1024L * 1024L * 1024L) { return (b / (1024.0 * 1024.0)).ToString("0.#") + " MB"; }
            return (b / (1024.0 * 1024.0 * 1024.0)).ToString("0.##") + " GB";
        }

        private bool IsMoving()
        {
            if (forceCrisp) { return false; }
            if (resizing) { return true; }
            return Math.Abs(curW - targetW) > 0.35f || Math.Abs(curH - targetH) > 0.35f;
        }

        private void Render()
        {
            if (!ready || Width <= 0 || Height <= 0) { return; }

            EnsureSurface(Width, Height);
            bool moving = IsMoving();

            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                RectangleF board = new RectangleF(0, 0, Width, Height);
                using (GraphicsPath gp = Round(board, S(20)))
                {
                    g.SetClip(gp);

                    if (moving)
                    {
                        // 缩放过程只贴一张烘焙帧，不做文字排版和图标抽取
                        DrawCachedFrame(g);
                    }
                    else
                    {
                        DrawBackdrop(g);
                        DrawGlass(g);
                    }

                    g.ResetClip();

                    if (!moving)
                    {
                        using (Pen pen = new Pen(Color.FromArgb(34, 255, 255, 255), 1f)) { g.DrawPath(pen, gp); }
                        using (Pen hl = new Pen(Color.FromArgb(62, 255, 255, 255), 1f))
                        {
                            g.DrawLine(hl, S(22), 1.2f, Width - S(22), 1.2f);
                        }

                        if (expanded && Width > S(240)) { DrawExpanded(g); DrawGrip(g); DrawDragGhost(g); }
                        else { DrawHandle(g); }
                    }
                }
            }

            Present();
            forceCrisp = false;

            if (!moving) { BakeFrame(); }
        }

        // ================= 画布：直接画在 DIB 上 =================
        private void EnsureSurface(int w, int h)
        {
            if (canvas != null && dibW == w && dibH == h) { return; }

            if (canvas != null) { canvas.Dispose(); canvas = null; }
            if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }

            BITMAPINFO bmi = new BITMAPINFO();
            bmi.h.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.h.biWidth = w;
            bmi.h.biHeight = -h;          // 负高度 = 自上而下
            bmi.h.biPlanes = 1;
            bmi.h.biBitCount = 32;
            bmi.h.biCompression = 0;

            IntPtr bits = IntPtr.Zero;
            dib = CreateDIBSection(IntPtr.Zero, ref bmi, 0, out bits, IntPtr.Zero, 0);
            if (dib != IntPtr.Zero && bits != IntPtr.Zero)
            {
                canvas = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
            }
            else
            {
                dib = IntPtr.Zero;
                canvas = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            }
            dibW = w;
            dibH = h;
        }

        // ================= 毛玻璃底 =================
        private void CaptureBackdrop()
        {
            try
            {
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                int cw = Math.Max(S(320), (int)(wa.Width * 0.66));
                Rectangle cap = new Rectangle(wa.Right - cw, wa.Top, cw, wa.Height);

                int sw = Math.Max(24, cap.Width / 4);
                int sh = Math.Max(24, cap.Height / 4);

                Bitmap raw = new Bitmap(sw, sh, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(raw))
                {
                    IntPtr dstDc = g.GetHdc();
                    IntPtr screenDc = GetDC(IntPtr.Zero);
                    try
                    {
                        SetStretchBltMode(dstDc, 4);          // HALFTONE
                        SetBrushOrgEx(dstDc, 0, 0, IntPtr.Zero);
                        StretchBlt(dstDc, 0, 0, sw, sh, screenDc,
                            cap.X, cap.Y, cap.Width, cap.Height, 0x00CC0020);
                    }
                    finally
                    {
                        ReleaseDC(IntPtr.Zero, screenDc);
                        g.ReleaseHdc(dstDc);
                    }
                }

                // GDI 不写 alpha，补满；同时把挂件自己那块位置镜像补掉
                FillAlpha(raw);
                RepairSelf(raw, cap);

                BoxBlur(raw, 2, 2);

                if (backdrop != null) { backdrop.Dispose(); }
                backdrop = raw;
                backdropRect = cap;
                backdropAt = DateTime.Now;
            }
            catch (Exception) { }
        }

        private static void FillAlpha(Bitmap bmp)
        {
            BitmapData d = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = d.Stride;
                byte[] buf = new byte[stride * bmp.Height];
                Marshal.Copy(d.Scan0, buf, 0, buf.Length);
                for (int y = 0; y < bmp.Height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < bmp.Width; x++) { buf[row + x * 4 + 3] = 255; }
                }
                Marshal.Copy(buf, 0, d.Scan0, buf.Length);
            }
            finally { bmp.UnlockBits(d); }
        }

        // 抓屏时挂件自己压在图上，把重叠那几列用左边的像素镜像补上
        private void RepairSelf(Bitmap bmp, Rectangle cap)
        {
            if (Bounds.Width <= 0 || Bounds.Height <= 0) { return; }

            float sx = (float)bmp.Width / cap.Width;
            float sy = (float)bmp.Height / cap.Height;

            int x0 = (int)Math.Floor((Bounds.Left - cap.X) * sx);
            int x1 = (int)Math.Ceiling((Bounds.Right - cap.X) * sx);
            int y0 = (int)Math.Floor((Bounds.Top - cap.Y) * sy);
            int y1 = (int)Math.Ceiling((Bounds.Bottom - cap.Y) * sy);

            x0 = Math.Max(0, x0);
            y0 = Math.Max(0, y0);
            x1 = Math.Min(bmp.Width, x1);
            y1 = Math.Min(bmp.Height, y1);
            if (x1 <= x0 || y1 <= y0) { return; }
            // 只有自己只压了一小条时才补；整块都是自己就没得补
            if (x1 - x0 > bmp.Width * 0.45) { return; }

            BitmapData d = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = d.Stride;
                byte[] buf = new byte[stride * bmp.Height];
                Marshal.Copy(d.Scan0, buf, 0, buf.Length);

                for (int y = y0; y < y1; y++)
                {
                    int row = y * stride;
                    for (int x = x0; x < x1; x++)
                    {
                        int srcX = 2 * x0 - 1 - x;
                        if (srcX < 0) { srcX = 0; }
                        int si = row + srcX * 4;
                        int di = row + x * 4;
                        buf[di] = buf[si];
                        buf[di + 1] = buf[si + 1];
                        buf[di + 2] = buf[si + 2];
                        buf[di + 3] = 255;
                    }
                }
                Marshal.Copy(buf, 0, d.Scan0, buf.Length);
            }
            finally { bmp.UnlockBits(d); }
        }

        // 两遍盒式模糊，逼近高斯，小图上跑很快
        private static void BoxBlur(Bitmap bmp, int radius, int passes)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            if (radius < 1 || w < 4 || h < 4) { return; }

            BitmapData d = bmp.LockBits(new Rectangle(0, 0, w, h),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = d.Stride;
                byte[] buf = new byte[stride * h];
                Marshal.Copy(d.Scan0, buf, 0, buf.Length);
                byte[] tmp = new byte[buf.Length];

                for (int p = 0; p < passes; p++)
                {
                    BlurLine(buf, tmp, w, h, stride, radius, true);
                    BlurLine(tmp, buf, w, h, stride, radius, false);
                }

                Marshal.Copy(buf, 0, d.Scan0, buf.Length);
            }
            finally { bmp.UnlockBits(d); }
        }

        private static void BlurLine(byte[] src, byte[] dst, int w, int h, int stride, int radius, bool horizontal)
        {
            int len = horizontal ? w : h;
            int lines = horizontal ? h : w;
            int win = radius * 2 + 1;

            for (int ln = 0; ln < lines; ln++)
            {
                int baseIdx = horizontal ? ln * stride : ln * 4;
                int step = horizontal ? 4 : stride;

                int sumB = 0, sumG = 0, sumR = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int i = Math.Min(len - 1, Math.Max(0, k));
                    int o = baseIdx + i * step;
                    sumB += src[o]; sumG += src[o + 1]; sumR += src[o + 2];
                }

                for (int i = 0; i < len; i++)
                {
                    int o = baseIdx + i * step;
                    dst[o] = (byte)(sumB / win);
                    dst[o + 1] = (byte)(sumG / win);
                    dst[o + 2] = (byte)(sumR / win);
                    dst[o + 3] = 255;

                    int add = Math.Min(len - 1, i + radius + 1);
                    int rem = Math.Max(0, i - radius);
                    int oa = baseIdx + add * step;
                    int orr = baseIdx + rem * step;
                    sumB += src[oa] - src[orr];
                    sumG += src[oa + 1] - src[orr + 1];
                    sumR += src[oa + 2] - src[orr + 2];
                }
            }
        }

        private void DrawBackdrop(Graphics g)
        {
            if (backdrop == null || backdropRect.Width < 8) { return; }
            Rectangle W = Bounds;
            Rectangle C = backdropRect;
            if (W.Width < 8 || W.Height < 8) { return; }
            if (W.Left < C.Left || W.Top < C.Top || W.Right > C.Right || W.Bottom > C.Bottom) { return; }

            float sx = (float)backdrop.Width / C.Width;
            float sy = (float)backdrop.Height / C.Height;
            RectangleF src = new RectangleF((W.X - C.X) * sx, (W.Y - C.Y) * sy, W.Width * sx, W.Height * sy);

            g.DrawImage(backdrop, new RectangleF(0, 0, W.Width, W.Height), src, GraphicsUnit.Pixel);
        }

        private void DrawGlass(Graphics g)
        {
            RectangleF board = new RectangleF(0, 0, Width, Height);

            // 没有抓到背景（比如桌面上正压着窗口）就多给点不透明度，保证字看得清
            int boost = backdrop == null ? 74 : 0;
            Color top = Color.FromArgb(Math.Min(255, glassTop.A + boost), glassTop.R, glassTop.G, glassTop.B);
            Color bot = Color.FromArgb(Math.Min(255, glassBottom.A + boost), glassBottom.R, glassBottom.G, glassBottom.B);

            using (LinearGradientBrush br = new LinearGradientBrush(board, top, bot, LinearGradientMode.Vertical))
            {
                g.FillRectangle(br, board);
            }

            if (noise != null)
            {
                using (TextureBrush tb = new TextureBrush(noise, WrapMode.Tile)) { g.FillRectangle(tb, board); }
            }
        }

        private static Bitmap MakeNoise(int s)
        {
            Bitmap b = new Bitmap(s, s, PixelFormat.Format32bppArgb);
            BitmapData d = b.LockBits(new Rectangle(0, 0, s, s), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = d.Stride;
                byte[] buf = new byte[stride * s];
                Random rnd = new Random(20261206);
                for (int i = 0; i < s * s; i++)
                {
                    int o = (i / s) * stride + (i % s) * 4;
                    byte a = (byte)rnd.Next(0, 7);
                    byte v = rnd.Next(0, 2) == 0 ? (byte)255 : (byte)0;
                    buf[o] = v; buf[o + 1] = v; buf[o + 2] = v; buf[o + 3] = a;
                }
                Marshal.Copy(buf, 0, d.Scan0, buf.Length);
            }
            finally { b.UnlockBits(d); }
            return b;
        }

        // ================= 动画帧缓存 =================
        private void DrawCachedFrame(Graphics g)
        {
            if (frameCache == null || frameCache.Width < 4 || frameCache.Height < 4) { return; }
            Rectangle dst = new Rectangle(0, 0, Width, Height);
            float a = animAlpha;
            if (a >= 0.999f)
            {
                g.DrawImage(frameCache, dst);
                return;
            }
            ColorMatrix cm = new ColorMatrix();
            cm.Matrix33 = a;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                g.DrawImage(frameCache, dst, 0, 0, frameCache.Width, frameCache.Height,
                    GraphicsUnit.Pixel, ia);
            }
        }

        private void BakeFrame()
        {
            if (canvas == null) { return; }
            if (frameCache == null || frameCache.Width != canvas.Width || frameCache.Height != canvas.Height)
            {
                if (frameCache != null) { frameCache.Dispose(); }
                frameCache = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppPArgb);
            }
            using (Graphics cg = Graphics.FromImage(frameCache))
            {
                cg.CompositingMode = CompositingMode.SourceCopy;
                cg.DrawImageUnscaled(canvas, 0, 0);
            }
            frameExpanded = expanded;
        }

        // 左边缘的尺寸把手：上下拖改高度、左右拖改宽度
        private bool InGrip(Point p)
        {
            // 中间那个半透明把手，整条左边缝都算（想上下拖的时候好按）
            return rectGrip.Contains(p) || (p.X <= S(9) && p.Y > S(30) && p.Y < Height - S(60));
        }

        private void DrawGrip(Graphics g)
        {
            int gw = S(14);
            int gh = S(64);
            int gy = Height / 2 - gh / 2;
            rectGrip = new Rectangle(0, gy, gw, gh);

            bool lit = hoverGrip || resizing;
            bool dark = textMain.GetBrightness() > 0.5f;   // 深色玻璃：文字是亮的

            if (lit)
            {
                using (GraphicsPath hp = Round(new RectangleF(1, gy, gw - 2, gh), S(7)))
                using (SolidBrush hb = new SolidBrush(dark
                    ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(28, 0, 0, 0)))
                {
                    g.FillPath(hb, hp);
                }
            }

            int dotW = S(3);
            int dotH = S(14);
            int gapY = S(5);
            Color col = dark
                ? Color.FromArgb(lit ? 210 : 140, 255, 255, 255)
                : Color.FromArgb(lit ? 150 : 100, 20, 22, 28);

            int cx = gw / 2 - dotW / 2;
            using (SolidBrush b = new SolidBrush(col))
            {
                using (GraphicsPath p1 = Round(new RectangleF(cx, gy + gh / 2 - dotH - gapY / 2, dotW, dotH), dotW / 2f))
                { g.FillPath(b, p1); }
                using (GraphicsPath p2 = Round(new RectangleF(cx, gy + gh / 2 + gapY / 2, dotW, dotH), dotW / 2f))
                { g.FillPath(b, p2); }
            }
        }

        private void DrawHandle(Graphics g)
        {
            int w = Width;
            int cx = w / 2;
            int cy = Height / 2;

            using (SolidBrush b = new SolidBrush(hoverCollapse ? Color.White : textSub))
            {
                for (int i = 0; i < 3; i++)
                {
                    g.FillEllipse(b, cx - S(2), cy - S(20) + i * S(13), S(4), S(4));
                }
            }
            using (Font f = new Font("Segoe UI", 11f * 1f))
            using (SolidBrush b = new SolidBrush(hoverCollapse ? Color.White : textSub))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("\u2039", f, b, new RectangleF(0, cy + S(14), w, S(26)), sf);
            }

            rectHandle = new Rectangle(0, 0, Width, Height);
        }

        private void DrawExpanded(Graphics g)
        {
            int pad = S(18);
            int w = Width;
            int right = w - pad;

            folderRects.Clear();
            fileRects.Clear();
            fileRowIndex.Clear();

            // ---- 标题 ----
            using (SolidBrush b = new SolidBrush(textMain))
            {
                g.DrawString("文档收纳", fTitle, b, pad, S(14));
            }

            rectCollapse = new Rectangle(w - S(42), S(10), S(26), S(28));
            using (SolidBrush b = new SolidBrush(hoverCollapse ? Color.White : textSub))
            using (Font f = new Font("Segoe UI", 12f))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("\u203A", f, b, rectCollapse, sf);
            }

            rectRefresh = new Rectangle(w - S(88), S(13), S(42), S(22));
            using (SolidBrush b = new SolidBrush(hoverRefresh ? Color.White : textSub))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("刷新", fSmall, b, rectRefresh, sf);
            }

            using (SolidBrush b = new SolidBrush(textDim))
            {
                g.DrawString(string.Format("{0} 个文件 · {1} 个文件夹", files.Count, folders.Count),
                    fSmall, b, pad, S(43));
            }

            using (Pen p = new Pen(hairLine, 1f))
            {
                g.DrawLine(p, pad, S(66), right, S(66));
            }

            // ---- 文件夹网格 ----
            using (SolidBrush b = new SolidBrush(textSub))
            {
                g.DrawString("文件夹", fSmall, b, pad, S(74));
            }

            int cols = 3;
            int gridTop = S(96);
            int cellW = (right - pad) / cols;
            int cellH = S(86);
            int maxCells = 6;
            int show = Math.Min(folders.Count, maxCells);
            bool overflow = folders.Count > maxCells;
            int rows = (show + cols - 1) / cols;
            if (rows < 1) { rows = 1; }

            for (int i = 0; i < show; i++)
            {
                int cx = pad + (i % cols) * cellW;
                int cyy = gridTop + (i / cols) * cellH;
                DrawFolderCell(g, folders[i], new Rectangle(cx, cyy, cellW, cellH), i == hoverFolder);
            }
            if (overflow)
            {
                int i = show;
                int cx = pad + (i % cols) * cellW;
                int cyy = gridTop + (i / cols) * cellH;
                Rectangle cell = new Rectangle(cx, cyy, cellW, cellH);
                using (GraphicsPath gp = Round(new RectangleF(cell.X + S(6), cell.Y + S(4), cell.Width - S(12), cell.Height - S(8)), S(12)))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(18, 255, 255, 255)))
                {
                    g.FillPath(b, gp);
                }
                using (SolidBrush b = new SolidBrush(textSub))
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("+" + (folders.Count - maxCells), fBody, b,
                        new RectangleF(cell.X, cell.Y, cell.Width, cell.Height - S(10)), sf);
                }
            }
            if (folders.Count == 0)
            {
                using (SolidBrush b = new SolidBrush(textDim))
                {
                    g.DrawString("桌面还没有文件夹", fSmall, b, pad + S(2), gridTop + S(22));
                }
            }

            int gridBottom = gridTop + rows * cellH;

            // ---- 文件列表 ----
            using (SolidBrush b = new SolidBrush(textSub))
            {
                g.DrawString("文件", fSmall, b, pad, gridBottom + S(4));
            }

            int viewTop = gridBottom + S(24);
            int btnH = S(42);
            int btnY = Height - S(16) - btnH;
            int statusY = btnY - S(20);
            int viewBottom = statusY - S(6);

            if (viewBottom < viewTop + S(20)) { viewBottom = viewTop + S(20); }

            viewTopCache = viewTop;
            viewBottomCache = viewBottom;
            ClampScroll();

            Rectangle clip = new Rectangle(0, viewTop, w, viewBottom - viewTop);
            g.SetClip(clip);

            int y = viewTop - scrollY;
            for (int i = 0; i < flat.Count; i++)
            {
                RowItem it = flat[i];
                int h = it.IsHeader ? S(26) : S(36);

                if (y + h > viewTop && y < viewBottom)
                {
                    if (it.IsHeader)
                    {
                        using (SolidBrush b = new SolidBrush(textDim))
                        {
                            g.DrawString(it.Label, fSmall, b, pad, y + S(6));
                        }
                        using (Pen p = new Pen(Color.FromArgb(18, 255, 255, 255), 1f))
                        {
                            int tw = (int)g.MeasureString(it.Label, fSmall).Width;
                            g.DrawLine(p, pad + tw + S(8), y + S(15), right, y + S(15));
                        }
                    }
                    else
                    {
                        Rectangle rr = new Rectangle(pad - S(6), y, right - pad + S(12), h);
                        if (i == hoverFile)
                        {
                            using (GraphicsPath hp = Round(rr, S(8)))
                            using (SolidBrush hb = new SolidBrush(rowHover))
                            {
                                g.FillPath(hb, hp);
                            }
                        }

                        Entry e = it.Item;
                        int iconSize = S(22);
                        Bitmap bmp = IconFor(e, iconSize);
                        if (bmp != null)
                        {
                            g.DrawImage(bmp, new Rectangle(pad + S(2), y + (h - iconSize) / 2, iconSize, iconSize));
                        }

                        int textX = pad + S(2) + iconSize + S(10);
                        int sizeW = S(56);
                        using (SolidBrush b = new SolidBrush(textMain))
                        {
                            StringFormat sf = new StringFormat();
                            sf.Trimming = StringTrimming.EllipsisCharacter;
                            sf.FormatFlags = StringFormatFlags.NoWrap;
                            g.DrawString(e.Name, fBody, b,
                                new RectangleF(textX, y + S(3), right - sizeW - textX - S(4), h - S(6)), sf);
                        }
                        using (SolidBrush b = new SolidBrush(textDim))
                        {
                            StringFormat sf = new StringFormat();
                            sf.Alignment = StringAlignment.Far;
                            g.DrawString(SizeText(e.Size), fTiny, b,
                                new RectangleF(right - sizeW, y + S(4), sizeW, h - S(8)), sf);
                        }

                        fileRects.Add(rr);
                        fileRowIndex.Add(i);
                    }
                }

                y += h;
                if (y - scrollY > viewBottom + S(60)) { break; }
            }

            g.ResetClip();

            if (maxScroll > 0)
            {
                int trackH = viewBottom - viewTop;
                int barH = Math.Max(S(28), (int)(trackH * (float)trackH / Math.Max(1, ContentHeight())));
                int barY = viewTop + (int)((trackH - barH) * (float)scrollY / Math.Max(1, maxScroll));
                using (SolidBrush b = new SolidBrush(Color.FromArgb(56, 255, 255, 255)))
                using (GraphicsPath gp = Round(new RectangleF(w - S(7), barY, S(3), barH), S(2)))
                {
                    g.FillPath(b, gp);
                }
            }

            // ---- 底部按钮 ----
            int runW = (int)((right - pad) * 0.64f);
            rectRun = new Rectangle(pad, btnY, runW, btnH);
            rectUndo = new Rectangle(rectRun.Right + S(8), btnY + S(3), right - rectRun.Right - S(8), btnH - S(6));

            Color runFill = hoverRun ? Color.FromArgb(255, 104, 150, 255) : accent;
            using (GraphicsPath bp = Round(rectRun, S(11)))
            {
                using (SolidBrush b = new SolidBrush(runFill)) { g.FillPath(b, bp); }
            }
            using (SolidBrush b = new SolidBrush(btnText))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("一键整理", fBtn, b, rectRun, sf);
            }

            using (GraphicsPath bp = Round(rectUndo, S(9)))
            {
                using (SolidBrush b = new SolidBrush(hoverUndo ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(14, 255, 255, 255)))
                {
                    g.FillPath(b, bp);
                }
            }
            using (SolidBrush b = new SolidBrush(hoverUndo ? Color.White : textSub))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("撤销", fBody, b, rectUndo, sf);
            }

            if (status.Length > 0)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(196, 148, 196, 255)))
                {
                    StringFormat sf = new StringFormat();
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString(status, fTiny, b, new RectangleF(pad, statusY, right - pad, S(18)), sf);
                }
            }
        }

        private void DrawFolderCell(Graphics g, Entry e, Rectangle cell, bool hot)
        {
            using (GraphicsPath gp = Round(new RectangleF(cell.X + S(4), cell.Y + S(2), cell.Width - S(8), cell.Height - S(6)), S(12)))
            {
                if (hot)
                {
                    using (SolidBrush b = new SolidBrush(cellHover)) { g.FillPath(b, gp); }
                }
            }

            int iconSize = S(40);
            Bitmap bmp = IconFor(e, iconSize);
            if (bmp != null)
            {
                g.DrawImage(bmp, new Rectangle(cell.X + (cell.Width - iconSize) / 2, cell.Y + S(6), iconSize, iconSize));
            }

            using (SolidBrush b = new SolidBrush(hot ? Color.White : textMain))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(e.Name, fSmall, b,
                    new RectangleF(cell.X + S(4), cell.Y + S(51), cell.Width - S(8), S(16)), sf);
            }

            using (SolidBrush b = new SolidBrush(textDim))
            {
                if (e.Count > 0)
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    g.DrawString(e.Count + " 个", fTiny, b,
                        new RectangleF(cell.X + S(4), cell.Y + S(70), cell.Width - S(8), S(13)), sf);
                }
            }

            folderRects.Add(new Rectangle(cell.X, cell.Y, cell.Width, cell.Height - S(4)));
        }

        internal void SaveSnapshot(string path, bool collapsed, int scroll)
        {
            if (collapsed)
            {
                expanded = false;
                targetW = collapseW; targetH = collapseH;
                curW = collapseW; curH = collapseH;
            }
            else
            {
                expanded = true;
                targetW = expandW; targetH = expandH;
                curW = expandW; curH = expandH;
                ScanDesk();
                scrollY = scroll * S(36);
            }
            ApplyBounds();
            CaptureBackdrop();
            Render();
            // 截图时把图标一次性补全，正式运行是后台慢慢补
            List<Entry> pend;
            lock (iconLock) { pend = new List<Entry>(iconQueue); iconQueue.Clear(); }
            for (int i = 0; i < pend.Count; i++) { WarmIcon(pend[i]); }
            Render();
            if (canvas != null) { canvas.Save(path, ImageFormat.Png); }
        }

        internal void SaveBackdrop(string path)
        {
            if (backdrop != null) { backdrop.Save(path, ImageFormat.Png); }
        }

        // 开发用：量一下启动、动画帧、清晰帧各要多久
        internal void Bench(string path, long bootMs)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("boot(show)=" + bootMs + "ms");
            sb.AppendLine("  ctor=" + msCtor + " dpi=" + msDpi + " fonts=" + msFonts +
                " bounds=" + msBounds + " capture=" + msCapture + " render1=" + msRender1);

            expanded = true;
            DateTime ts = DateTime.Now;
            ScanDesk();
            sb.AppendLine("scan=" + (long)(DateTime.Now - ts).TotalMilliseconds + "ms");

            for (int i = 0; i < folders.Count; i++) { IconFor(folders[i], S(22)); }
            for (int i = 0; i < files.Count; i++) { IconFor(files[i], S(22)); }

            // 后台抽图标，等它跑完（量“全部图标就位”要多久）
            DateTime tw = DateTime.Now;
            while (true)
            {
                bool busy;
                lock (iconLock) { busy = iconWorking; }
                if (!busy) { break; }
                System.Threading.Thread.Sleep(10);
                if ((DateTime.Now - tw).TotalSeconds > 8) { break; }
            }
            sb.AppendLine("iconFill=" + (long)(DateTime.Now - tw).TotalMilliseconds + "ms keys=" + iconCache.Count);
            lock (iconLock) { iconQueue.Clear(); }

            CaptureBackdrop();

            double total = 0, max = 0;
            int frames = 31;
            for (int i = 0; i <= 30; i++)
            {
                float p = i / 30f;
                curW = collapseW + (expandW - collapseW) * p;
                curH = collapseH + (expandH - collapseH) * p;
                targetW = expandW;
                targetH = expandH;
                DateTime t0 = DateTime.Now;
                ApplyBounds();
                Render();
                double ms = (DateTime.Now - t0).TotalMilliseconds;
                total += ms;
                if (ms > max) { max = ms; }
            }
            sb.AppendLine("anim  avg=" + (total / frames).ToString("0.00") + "ms max=" + max.ToString("0.00") + "ms");

            curW = expandW; curH = expandH;
            ApplyBounds();
            total = 0; max = 0;
            for (int i = 0; i < 20; i++)
            {
                DateTime t0 = DateTime.Now;
                Render();
                double ms = (DateTime.Now - t0).TotalMilliseconds;
                total += ms;
                if (ms > max) { max = ms; }
            }
            sb.AppendLine("crisp avg=" + (total / 20).ToString("0.00") + "ms max=" + max.ToString("0.00") + "ms");
            sb.AppendLine("icons=" + iconCache.Count);

            try { File.WriteAllText(path, sb.ToString(), Encoding.UTF8); }
            catch (Exception) { }
        }

        private void Present()
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            bool ownBitmap = false;
            try
            {
                if (dib != IntPtr.Zero) { hBitmap = dib; }
                else { hBitmap = canvas.GetHbitmap(Color.FromArgb(0)); ownBitmap = true; }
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
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = AC_SRC_ALPHA;

                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
                if (hBitmap != IntPtr.Zero)
                {
                    SelectObject(memDc, oldBitmap);
                    if (ownBitmap) { DeleteObject(hBitmap); }
                }
                DeleteDC(memDc);
            }
        }
    }

    // ================= 分类规则（与主程序一致）=================
    internal static class Rules
    {
        public static readonly string Other = "其他";

        private static readonly string[][] Table = new string[][]
        {
            new string[] { "图片",
                ".jpg .jpeg .png .gif .bmp .webp .svg .ico .tif .tiff .heic .avif " +
                ".psd .ai .eps .exr .hdr .clip .kra .raw .cr2 .nef .arw .dng" },
            new string[] { "视频",
                ".mp4 .mov .avi .mkv .wmv .flv .webm .m4v .mpg .mpeg .ts .rmvb .3gp .mxf .braw" },
            new string[] { "音频",
                ".mp3 .wav .flac .aac .ogg .m4a .wma .aiff .mid .opus" },
            new string[] { "文档",
                ".doc .docx .odt .rtf .txt .md .pdf .xls .xlsx .xlsm .csv .ppt .pptx " +
                ".epub .mobi .pages .numbers .key .wps" },
            new string[] { "压缩包",
                ".zip .rar .7z .tar .gz .bz2 .xz .tgz .iso .zst" },
            new string[] { "安装包",
                ".exe .msi .msix .appx .apk .dmg .pkg .deb .rpm" },
            new string[] { "3D与设计",
                ".max .ma .mb .blend .c4d .ztl .zpr .ztp .ztn .fbx .obj .abc .usd .usda .usdc " +
                ".usdz .uasset .umap .gltf .glb .dae .3ds .stl .step .stp .igs .iges " +
                ".spp .sbs .sbsar .hip .hiplc .rvt .rfa .skp .terrain .tmd" },
            new string[] { "代码与脚本",
                ".py .js .ts .jsx .tsx .html .htm .css .json .xml .yml .yaml .ini .cfg .conf " +
                ".ps1 .bat .cmd .sh .c .h .cpp .hpp .cs .java .lua .go .rs .sql .ipynb .toml .log" },
            new string[] { "字体",
                ".ttf .otf .woff .woff2 .fon" },
            new string[] { "快捷方式",
                ".lnk .url" }
        };

        private static Dictionary<string, string> map;

        private static void Ensure()
        {
            if (map != null) { return; }
            map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Table.Length; i++)
            {
                string cat = Table[i][0];
                string[] exts = Table[i][1].Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < exts.Length; k++)
                {
                    if (!map.ContainsKey(exts[k])) { map[exts[k]] = cat; }
                }
            }
        }

        public static string Of(string ext)
        {
            Ensure();
            if (string.IsNullOrEmpty(ext)) { return Other; }
            string c;
            if (map.TryGetValue(ext.ToLowerInvariant(), out c)) { return c; }
            return Other;
        }
    }
}
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DeskTidy
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    // ======================= 配色 =======================
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(244, 246, 250);
        public static readonly Color Card = Color.White;
        public static readonly Color Line = Color.FromArgb(228, 232, 240);
        public static readonly Color Primary = Color.FromArgb(58, 98, 240);
        public static readonly Color PrimaryHover = Color.FromArgb(44, 82, 222);
        public static readonly Color PrimaryDown = Color.FromArgb(36, 70, 200);
        public static readonly Color TextMain = Color.FromArgb(28, 33, 44);
        public static readonly Color TextSub = Color.FromArgb(126, 134, 150);
        public static readonly Color Soft = Color.FromArgb(238, 241, 247);
        public static readonly Color SoftHover = Color.FromArgb(229, 233, 242);
        public static readonly Color SoftDown = Color.FromArgb(218, 224, 236);
        public static readonly Color Danger = Color.FromArgb(232, 78, 78);
        public static readonly Color DangerDown = Color.FromArgb(200, 56, 56);
    }

    // ======================= 绘图工具 =======================
    internal static class Ui
    {
        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            if (d <= 0 || d > Math.Min(r.Width, r.Height))
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // ======================= 扁平按钮 =======================
    internal sealed class FlatButton : Control
    {
        public Color FillColor = Color.White;
        public Color HoverColor = Theme.Soft;
        public Color DownColor = Theme.SoftDown;
        public Color BorderColor = Color.Empty;
        public Color HoverForeColor = Color.Empty;
        public int Radius = 8;

        private bool hover;
        private bool down;

        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = down ? DownColor : (hover ? HoverColor : FillColor);
            using (GraphicsPath path = Ui.RoundRect(r, Radius))
            {
                using (SolidBrush b = new SolidBrush(fill)) { g.FillPath(b, path); }
                if (BorderColor != Color.Empty)
                {
                    using (Pen p = new Pen(BorderColor)) { g.DrawPath(p, path); }
                }
            }

            Color fc = ForeColor;
            if (hover && HoverForeColor != Color.Empty) { fc = HoverForeColor; }
            TextRenderer.DrawText(g, Text, Font, r, fc,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    // ======================= 圆角卡片 =======================
    internal sealed class RoundPanel : Panel
    {
        public Color FillColor = Color.White;
        public Color BorderColor = Theme.Line;
        public int Radius = 12;

        public RoundPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Ui.RoundRect(r, Radius))
            {
                using (SolidBrush b = new SolidBrush(FillColor)) { g.FillPath(b, path); }
                if (BorderColor != Color.Empty)
                {
                    using (Pen p = new Pen(BorderColor)) { g.DrawPath(p, path); }
                }
            }
        }
    }

    // ======================= 文件条目 =======================
    internal sealed class FileItem
    {
        public string Name;
        public string FullName;
        public string Category;
        public string SizeText;
        public long Size;
        public DateTime Modified;
    }

    // ======================= 分类规则 =======================
    internal static class Rules
    {
        public static readonly string Other = "其他";

        public static readonly string[] Categories = new string[]
        {
            "图片", "视频", "音频", "文档", "压缩包", "安装包",
            "3D与设计", "代码与脚本", "字体", "快捷方式", Other
        };

        // 同扩展名以靠前的规则为准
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

        // 默认不勾选
        public static readonly string[] DefaultOff = new string[] { "快捷方式" };

        private static Dictionary<string, string> map;

        private static void EnsureMap()
        {
            if (map != null) return;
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
            EnsureMap();
            if (string.IsNullOrEmpty(ext)) return Other;
            string c;
            if (map.TryGetValue(ext.ToLowerInvariant(), out c)) return c;
            return Other;
        }
    }

    // ======================= 主窗口 =======================
    internal sealed class MainForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HTCAPTION = 0x2;

        // ---- 桌面图标视图消息 ----
        private const int LVM_GETITEMCOUNT = 0x1004;
        private const int LVM_SETITEMPOSITION = 0x100F;
        private const int LVM_ARRANGE = 0x1012;
        private const int LVM_REDRAWITEMS = 0x1015;
        private const int LVM_GETITEMSPACING = 0x1033;
        private const int GWL_STYLE = -16;
        private const int LVS_AUTOARRANGE = 0x0100;
        private const int LVA_DEFAULT = 0x0001;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string cls, string win);
        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessagePtr(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT r);

        private static readonly string[] SkipNames = new string[] { "desktop.ini", "thumbs.db", ".ds_store" };

        private static string logDirCache;

        private static string LogDir
        {
            get
            {
                if (logDirCache != null) return logDirCache;
                try
                {
                    string baseDir = Path.GetDirectoryName(Application.ExecutablePath);
                    string dir = Path.Combine(baseDir, "logs");
                    if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
                    string probe = Path.Combine(dir, ".write-test");
                    File.WriteAllText(probe, "1");
                    File.Delete(probe);
                    logDirCache = dir;
                }
                catch (Exception)
                {
                    logDirCache = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "DeskTidy", "logs");
                    if (!Directory.Exists(logDirCache)) { Directory.CreateDirectory(logDirCache); }
                }
                return logDirCache;
            }
        }

        private readonly List<FileItem> items = new List<FileItem>();
        private readonly List<string> catOrder = new List<string>();
        private readonly Dictionary<string, bool> checkedCats = new Dictionary<string, bool>();

        private TextBox txtPath;
        private CheckedListBox clb;
        private ListView lv;
        private Label lblStatus;
        private CheckBox chkGroup;
        private bool busy;

        public MainForm()
        {
            Text = "桌面文件整理";
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 646);
            BackColor = Theme.Bg;
            Font = new Font("Microsoft YaHei UI", 9f);
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { }
            BuildUi();
            Shown += delegate { Scan(); };
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
            }
        }

        private void BuildUi()
        {
            // ---------- 标题栏 ----------
            Panel header = new Panel();
            header.SetBounds(0, 0, ClientSize.Width, 66);
            header.BackColor = Theme.Bg;
            header.MouseDown += DragWindow;
            Controls.Add(header);

            try
            {
                PictureBox logo = new PictureBox();
                logo.SetBounds(24, 15, 32, 32);
                logo.SizeMode = PictureBoxSizeMode.Zoom;
                logo.BackColor = Color.Transparent;
                logo.Image = Icon.ExtractAssociatedIcon(Application.ExecutablePath).ToBitmap();
                logo.MouseDown += DragWindow;
                header.Controls.Add(logo);
            }
            catch (Exception) { }

            Label title = new Label();
            title.Text = "桌面文件整理";
            title.Font = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold);
            title.ForeColor = Theme.TextMain;
            title.AutoSize = true;
            title.Location = new Point(66, 12);
            title.MouseDown += DragWindow;
            header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = "按扩展名归类 · 可预览 · 可撤回 5 步 · 可存布局";
            subtitle.Font = new Font("Microsoft YaHei UI", 8.5f);
            subtitle.ForeColor = Theme.TextSub;
            subtitle.AutoSize = true;
            subtitle.Location = new Point(68, 38);
            subtitle.MouseDown += DragWindow;
            header.Controls.Add(subtitle);

            FlatButton btnClose = new FlatButton();
            btnClose.Text = "\u2715";
            btnClose.Font = new Font("Segoe UI", 10f);
            btnClose.ForeColor = Theme.TextSub;
            btnClose.HoverForeColor = Color.White;
            btnClose.BackColor = Theme.Bg;
            btnClose.FillColor = Theme.Bg;
            btnClose.HoverColor = Theme.Danger;
            btnClose.DownColor = Theme.DangerDown;
            btnClose.Radius = 0;
            btnClose.SetBounds(ClientSize.Width - 54, 0, 54, 66);
            btnClose.Click += delegate { Close(); };
            header.Controls.Add(btnClose);

            FlatButton btnMin = new FlatButton();
            btnMin.Text = "\u2014";
            btnMin.Font = new Font("Segoe UI", 9f);
            btnMin.ForeColor = Theme.TextSub;
            btnMin.BackColor = Theme.Bg;
            btnMin.FillColor = Theme.Bg;
            btnMin.HoverColor = Theme.Soft;
            btnMin.DownColor = Theme.SoftDown;
            btnMin.Radius = 0;
            btnMin.SetBounds(ClientSize.Width - 108, 0, 54, 66);
            btnMin.Click += delegate { WindowState = FormWindowState.Minimized; };
            header.Controls.Add(btnMin);

            // ---------- 路径行 ----------
            RoundPanel pathBox = new RoundPanel();
            pathBox.SetBounds(24, 84, 652, 42);
            pathBox.Radius = 10;
            Controls.Add(pathBox);

            txtPath = new TextBox();
            txtPath.BorderStyle = BorderStyle.None;
            txtPath.BackColor = Theme.Card;
            txtPath.ForeColor = Theme.TextMain;
            txtPath.Font = new Font("Microsoft YaHei UI", 10f);
            txtPath.SetBounds(14, 11, 622, 24);
            txtPath.Text = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            pathBox.Controls.Add(txtPath);

            FlatButton btnScan = new FlatButton();
            btnScan.Text = "扫描";
            btnScan.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            btnScan.ForeColor = Color.White;
            btnScan.BackColor = Theme.Bg;
            btnScan.FillColor = Theme.Primary;
            btnScan.HoverColor = Theme.PrimaryHover;
            btnScan.DownColor = Theme.PrimaryDown;
            btnScan.Radius = 10;
            btnScan.SetBounds(686, 84, 96, 42);
            btnScan.Click += delegate { Scan(); };
            Controls.Add(btnScan);

            FlatButton btnDesktop = new FlatButton();
            btnDesktop.Text = "回桌面";
            btnDesktop.Font = new Font("Microsoft YaHei UI", 9.5f);
            btnDesktop.ForeColor = Theme.TextMain;
            btnDesktop.BackColor = Theme.Bg;
            btnDesktop.FillColor = Theme.Card;
            btnDesktop.HoverColor = Theme.Soft;
            btnDesktop.DownColor = Theme.SoftDown;
            btnDesktop.BorderColor = Theme.Line;
            btnDesktop.Radius = 10;
            btnDesktop.SetBounds(790, 84, 86, 42);
            btnDesktop.Click += delegate
            {
                string desk = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                txtPath.Text = desk;
                Scan();
                ShowDesktop();
            };
            Controls.Add(btnDesktop);

            // ---------- 分类卡片 ----------
            RoundPanel cardCat = new RoundPanel();
            cardCat.SetBounds(24, 142, 264, 398);
            cardCat.Padding = new Padding(14, 12, 14, 12);
            Controls.Add(cardCat);

            Label lblCat = new Label();
            lblCat.Text = "分类 · 勾选要整理的类型";
            lblCat.Font = new Font("Microsoft YaHei UI", 8.5f);
            lblCat.ForeColor = Theme.TextSub;
            lblCat.BackColor = Theme.Card;
            lblCat.TextAlign = ContentAlignment.MiddleLeft;
            lblCat.Dock = DockStyle.Top;
            lblCat.Height = 30;

            clb = new CheckedListBox();
            clb.Dock = DockStyle.Fill;
            clb.BorderStyle = BorderStyle.None;
            clb.BackColor = Theme.Card;
            clb.ForeColor = Theme.TextMain;
            clb.Font = new Font("Microsoft YaHei UI", 10f);
            clb.CheckOnClick = true;
            clb.IntegralHeight = false;
            clb.ItemCheck += ClbItemCheck;
            cardCat.Controls.Add(clb);
            cardCat.Controls.Add(lblCat);

            // ---------- 预览卡片 ----------
            RoundPanel cardList = new RoundPanel();
            cardList.SetBounds(300, 142, 576, 398);
            cardList.Padding = new Padding(14, 12, 14, 12);
            Controls.Add(cardList);

            Label lblList = new Label();
            lblList.Text = "预览 · 这些文件将被移动";
            lblList.Font = new Font("Microsoft YaHei UI", 8.5f);
            lblList.ForeColor = Theme.TextSub;
            lblList.BackColor = Theme.Card;
            lblList.TextAlign = ContentAlignment.MiddleLeft;
            lblList.Dock = DockStyle.Top;
            lblList.Height = 30;

            lv = new ListView();
            lv.Dock = DockStyle.Fill;
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.GridLines = false;
            lv.BorderStyle = BorderStyle.None;
            lv.BackColor = Theme.Card;
            lv.ForeColor = Theme.TextMain;
            lv.Font = new Font("Microsoft YaHei UI", 9f);
            lv.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lv.MultiSelect = false;
            lv.Columns.Add("文件名", 258);
            lv.Columns.Add("分类", 96);
            lv.Columns.Add("大小", 82);
            lv.Columns.Add("修改时间", 100);
            cardList.Controls.Add(lv);
            cardList.Controls.Add(lblList);

            // ---------- 底部 ----------
            chkGroup = new CheckBox();
            chkGroup.Text = "统一收纳进「_分类整理」文件夹";
            chkGroup.Font = new Font("Microsoft YaHei UI", 9f);
            chkGroup.ForeColor = Theme.TextMain;
            chkGroup.AutoSize = true;
            chkGroup.Location = new Point(26, 552);
            Controls.Add(chkGroup);

            lblStatus = new Label();
            lblStatus.Text = "点「扫描」查看当前文件";
            lblStatus.Font = new Font("Microsoft YaHei UI", 8.5f);
            lblStatus.ForeColor = Theme.TextSub;
            lblStatus.AutoSize = true;
            lblStatus.Location = new Point(26, 582);
            Controls.Add(lblStatus);

            FlatButton btnUndo = new FlatButton();
            btnUndo.Text = "撤销整理";
            btnUndo.Font = new Font("Microsoft YaHei UI", 9.5f);
            btnUndo.ForeColor = Theme.TextMain;
            btnUndo.BackColor = Theme.Bg;
            btnUndo.FillColor = Theme.Card;
            btnUndo.HoverColor = Theme.Soft;
            btnUndo.DownColor = Theme.SoftDown;
            btnUndo.BorderColor = Theme.Line;
            btnUndo.Radius = 10;
            btnUndo.SetBounds(586, 556, 130, 44);
            btnUndo.Click += delegate { OpenUndoDialog(); };
            Controls.Add(btnUndo);

            // 布局方案：记住 / 摆回桌面图标的位置，最多 5 套
            FlatButton btnLayout = new FlatButton();
            btnLayout.Text = "布局方案";
            btnLayout.Font = new Font("Microsoft YaHei UI", 9.5f);
            btnLayout.ForeColor = Theme.TextMain;
            btnLayout.BackColor = Theme.Bg;
            btnLayout.FillColor = Theme.Card;
            btnLayout.HoverColor = Theme.Soft;
            btnLayout.DownColor = Theme.SoftDown;
            btnLayout.BorderColor = Theme.Line;
            btnLayout.Radius = 8;
            btnLayout.SetBounds(466, 560, 110, 36);
            btnLayout.Click += delegate { OpenLayoutDialog(); };
            Controls.Add(btnLayout);

            FlatButton btnRun = new FlatButton();
            btnRun.Text = "开始整理";
            btnRun.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            btnRun.ForeColor = Color.White;
            btnRun.BackColor = Theme.Bg;
            btnRun.FillColor = Theme.Primary;
            btnRun.HoverColor = Theme.PrimaryHover;
            btnRun.DownColor = Theme.PrimaryDown;
            btnRun.Radius = 10;
            btnRun.SetBounds(726, 556, 150, 44);
            btnRun.Click += delegate { Organize(); };
            Controls.Add(btnRun);

            FlatButton btnLog = new FlatButton();
            btnLog.Text = "记录";
            btnLog.Font = new Font("Microsoft YaHei UI", 9.5f);
            btnLog.ForeColor = Theme.TextSub;
            btnLog.BackColor = Theme.Bg;
            btnLog.FillColor = Theme.Bg;
            btnLog.HoverColor = Theme.Soft;
            btnLog.DownColor = Theme.SoftDown;
            btnLog.Radius = 8;
            btnLog.SetBounds(388, 560, 70, 36);
            btnLog.Click += delegate
            {
                try
                {
                    if (!Directory.Exists(LogDir)) { Directory.CreateDirectory(LogDir); }
                    Process.Start("explorer.exe", LogDir);
                }
                catch (Exception) { }
            };
            Controls.Add(btnLog);

            FlatButton btnShape = new FlatButton();
            btnShape.Text = "排列图标";
            btnShape.Font = new Font("Microsoft YaHei UI", 9.5f);
            btnShape.ForeColor = Theme.TextMain;
            btnShape.BackColor = Theme.Bg;
            btnShape.FillColor = Theme.Card;
            btnShape.HoverColor = Theme.Soft;
            btnShape.DownColor = Theme.SoftDown;
            btnShape.BorderColor = Theme.Line;
            btnShape.Radius = 8;
            btnShape.SetBounds(276, 560, 104, 36);
            btnShape.Click += delegate
            {
                try
                {
                    using (ShapePicker picker = new ShapePicker())
                    {
                        if (picker.ShowDialog(this) == DialogResult.OK && picker.Choice >= 0)
                        {
                            ArrangeIcons(picker.Choice);
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("排列图标失败：\r\n" + ex.Message, "提示",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            Controls.Add(btnShape);
        }

        // ---------- 扫描 ----------
        // 回到桌面：把别人家的窗口逐个最小化（等价于 Win+D），比 Shell 的 ToggleDesktop 稳，
        // 因为 ToggleDesktop 是开关，桌面已经露着的时候按一下反而把窗口全弹回来。
        [DllImport("user32.dll")] private static extern IntPtr GetTopWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);

        private const int GWL_EXSTYLE_ = -20;
        private const int WS_EX_TOOLWINDOW_ = 0x80;
        private const int SW_MINIMIZE_ = 6;

        private static bool CloakedWindow(IntPtr h)
        {
            int v = 0;
            try
            {
                if (DwmGetWindowAttribute(h, 14, out v, sizeof(int)) == 0) { return v != 0; }
            }
            catch (Exception) { }
            return false;
        }

        private static bool ShellLike(string cls)
        {
            return cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                   cls == "Shell_Second_TrayWnd" || cls == "Windows.UI.Core.CoreWindow" ||
                   cls == "ApplicationManager_DesktopShellWindow" || cls == "XamlExplorerHostIslandWindow" ||
                   cls == "ForegroundStaging" || cls == "TopLevelWindowForOverflowXamlIsland" ||
                   cls == "MultitaskingViewFrame" || cls == "NVIDIA Overlay";
        }

        private void ShowDesktop()
        {
            try
            {
                uint myPid = (uint)Process.GetCurrentProcess().Id;

                // 先把要收的窗口攒成列表再统一最小化：
                // 最小化会改变 Z 序，边遍历边最小化会漏掉一批窗口。
                List<IntPtr> victims = new List<IntPtr>();
                IntPtr h = GetTopWindow(IntPtr.Zero);
                int guard = 0;

                while (h != IntPtr.Zero && guard++ < 400)
                {
                    IntPtr next = GetWindow(h, 2);   // GW_HWNDNEXT

                    if (IsWindowVisible(h) && !IsIconic(h))
                    {
                        uint pid;
                        GetWindowThreadProcessId(h, out pid);

                        if (pid != myPid)
                        {
                            StringBuilder sb = new StringBuilder(128);
                            GetClassName(h, sb, 128);
                            string cls = sb.ToString();

                            RECT r;
                            bool big = GetWindowRect(h, out r) &&
                                       (r.Right - r.Left) > 160 && (r.Bottom - r.Top) > 120;
                            int ex = GetWindowLong(h, GWL_EXSTYLE_);
                            bool tool = (ex & WS_EX_TOOLWINDOW_) != 0;

                            if (big && !tool && !ShellLike(cls) && !CloakedWindow(h))
                            {
                                victims.Add(h);
                            }
                        }
                    }

                    h = next;
                }

                foreach (IntPtr v in victims)
                {
                    ShowWindow(v, SW_MINIMIZE_);
                }

                try
                {
                    StringBuilder log = new StringBuilder();
                    log.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " 回桌面：收起 " + victims.Count + " 个窗口");
                    foreach (IntPtr v in victims)
                    {
                        StringBuilder tt = new StringBuilder(128);
                        GetClassName(v, tt, 128);
                        log.AppendLine("    " + v + " 结果最小化=" + IsIconic(v) + "  [" + tt + "]");
                    }
                    if (!Directory.Exists(LogDir)) { Directory.CreateDirectory(LogDir); }
                    File.AppendAllText(Path.Combine(LogDir, "showdesktop.log"), log.ToString(), Encoding.UTF8);
                }
                catch (Exception) { }

                // 把自己也收起来，桌面才真正露出来
                try { WindowState = FormWindowState.Minimized; }
                catch (Exception) { }
            }
            catch (Exception) { }
        }

        private void Scan()
        {
            string target = txtPath.Text.Trim();
            if (target.Length == 0 || !Directory.Exists(target))
            {
                MessageBox.Show("路径不存在：\r\n" + target, "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Cursor = Cursors.WaitCursor;
            try
            {
                items.Clear();
                FileInfo[] files;
                try
                {
                    files = new DirectoryInfo(target).GetFiles();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("无法读取该文件夹：\r\n" + ex.Message, "提示",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                for (int i = 0; i < files.Length; i++)
                {
                    FileInfo f = files[i];
                    if ((f.Attributes & FileAttributes.Hidden) == FileAttributes.Hidden) continue;
                    if ((f.Attributes & FileAttributes.System) == FileAttributes.System) continue;
                    if (Array.IndexOf(SkipNames, f.Name.ToLowerInvariant()) >= 0) continue;
                    if (string.Equals(f.FullName, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) continue;

                    FileItem it = new FileItem();
                    it.Name = f.Name;
                    it.FullName = f.FullName;
                    it.Category = Rules.Of(f.Extension);
                    it.Size = f.Length;
                    it.SizeText = FormatSize(f.Length);
                    it.Modified = f.LastWriteTime;
                    items.Add(it);
                }

                RebuildList();
                UpdatePreview();
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void RebuildList()
        {
            busy = true;
            try
            {
                clb.Items.Clear();
                catOrder.Clear();

                Dictionary<string, int> counts = new Dictionary<string, int>();
                for (int i = 0; i < items.Count; i++)
                {
                    string c = items[i].Category;
                    if (!counts.ContainsKey(c)) { counts[c] = 0; }
                    counts[c]++;
                }
                if (!counts.ContainsKey(Rules.Other)) { counts[Rules.Other] = 0; }

                for (int i = 0; i < Rules.Categories.Length; i++)
                {
                    string c = Rules.Categories[i];
                    int n = counts.ContainsKey(c) ? counts[c] : 0;
                    if (c == Rules.Other && n == 0) continue;

                    catOrder.Add(c);
                    int idx = clb.Items.Add(string.Format("{0}    {1}", c, n));
                    if (!checkedCats.ContainsKey(c))
                    {
                        checkedCats[c] = Array.IndexOf(Rules.DefaultOff, c) < 0;
                    }
                    clb.SetItemChecked(idx, checkedCats[c]);
                }
            }
            finally
            {
                busy = false;
            }
        }

        private void ClbItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (busy) return;
            if (e.Index < 0 || e.Index >= catOrder.Count) return;
            checkedCats[catOrder[e.Index]] = (e.NewValue == CheckState.Checked);
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            lv.BeginUpdate();
            try
            {
                lv.Items.Clear();
                int shown = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    FileItem it = items[i];
                    bool on;
                    if (!checkedCats.TryGetValue(it.Category, out on) || !on) continue;

                    ListViewItem row = new ListViewItem(it.Name);
                    row.SubItems.Add(it.Category);
                    row.SubItems.Add(it.SizeText);
                    row.SubItems.Add(it.Modified.ToString("MM-dd HH:mm"));
                    lv.Items.Add(row);
                    shown++;
                }
                lblStatus.Text = string.Format("共 {0} 个文件 · 已选 {1} 个待整理", items.Count, shown);
            }
            finally
            {
                lv.EndUpdate();
            }
        }

        // ---------- 整理 ----------
        private void Organize()
        {
            Scan();

            List<FileItem> pending = new List<FileItem>();
            for (int i = 0; i < items.Count; i++)
            {
                bool on;
                if (checkedCats.TryGetValue(items[i].Category, out on) && on) { pending.Add(items[i]); }
            }
            if (pending.Count == 0)
            {
                MessageBox.Show("没有需要整理的文件。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string target = txtPath.Text.Trim();
            string root = chkGroup.Checked ? Path.Combine(target, "_分类整理") : target;
            string msg = string.Format(
                "即将把 {0} 个文件移动到：\r\n{1}\r\n\r\n整理后会生成记录，「撤销整理」里可以撤回最近 5 步。\r\n\r\n确定继续吗？",
                pending.Count, root);
            if (MessageBox.Show(msg, "确认整理", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes) return;

            Cursor = Cursors.WaitCursor;
            int moved = 0;
            List<string> errors = new List<string>();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + root);
            try
            {
                for (int i = 0; i < pending.Count; i++)
                {
                    FileItem it = pending[i];
                    try
                    {
                        string destDir = Path.Combine(root, it.Category);
                        if (!Directory.Exists(destDir)) { Directory.CreateDirectory(destDir); }
                        string dest = UniquePath(destDir, it.Name);
                        File.Move(it.FullName, dest);
                        sb.AppendLine(it.FullName + "\t" + dest);
                        moved++;
                    }
                    catch (Exception ex)
                    {
                        errors.Add(Path.GetFileName(it.FullName) + "  —  " + ex.Message);
                    }
                }

                if (moved > 0)
                {
                    if (!Directory.Exists(LogDir)) { Directory.CreateDirectory(LogDir); }
                    string logFile = Path.Combine(LogDir,
                        "整理记录_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
                    File.WriteAllText(logFile, sb.ToString(), new UTF8Encoding(true));
                }
            }
            finally
            {
                Cursor = Cursors.Default;
            }

            Scan();

            string text = string.Format("完成：成功 {0} 个，失败 {1} 个。", moved, errors.Count);
            if (errors.Count > 0)
            {
                text += "\r\n\r\n未处理的文件：\r\n· ";
                int show = Math.Min(errors.Count, 8);
                for (int i = 0; i < show; i++)
                {
                    if (i > 0) text += "\r\n· ";
                    text += errors[i];
                }
                if (errors.Count > show) { text += "\r\n…"; }
            }
            MessageBox.Show(text, "整理完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---------- 撤销 ----------
        private string FindLatestLog()
        {
            if (!Directory.Exists(LogDir)) return null;
            List<string> all = new List<string>();
            all.AddRange(Directory.GetFiles(LogDir, "整理记录_*.txt"));
            all.AddRange(Directory.GetFiles(LogDir, "整理记录_*.json"));
            if (all.Count == 0) return null;
            all.Sort(StringComparer.OrdinalIgnoreCase);
            return all[all.Count - 1];
        }

        private static string JsonValue(string line, string key)
        {
            string marker = "\"" + key + "\"";
            int i = line.IndexOf(marker, StringComparison.Ordinal);
            if (i < 0) return null;
            int colon = line.IndexOf(':', i + marker.Length);
            if (colon < 0) return null;
            int q1 = line.IndexOf('"', colon + 1);
            if (q1 < 0) return null;
            int q2 = line.IndexOf('"', q1 + 1);
            if (q2 < 0) return null;
            string raw = line.Substring(q1 + 1, q2 - q1 - 1);
            return raw.Replace("\\\\", "\\");
        }

        // 同时支持新版的 TSV 记录和早期脚本版的 JSON 记录
        private static List<string[]> ReadLog(string file)
        {
            List<string[]> list = new List<string[]>();
            try
            {
                if (file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    string[] lines = File.ReadAllLines(file, Encoding.UTF8);
                    string from = null;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string ln = lines[i];
                        string f = JsonValue(ln, "from");
                        if (f != null) { from = f; continue; }
                        string t = JsonValue(ln, "to");
                        if (t != null && from != null)
                        {
                            if (!string.IsNullOrEmpty(t)) { list.Add(new string[] { from, t }); }
                            from = null;
                        }
                    }
                }
                else
                {
                    string[] lines = File.ReadAllLines(file, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        string[] parts = line.Split('\t');
                        if (parts.Length < 2) continue;
                        list.Add(new string[] { parts[0], parts[1] });
                    }
                }
            }
            catch (Exception) { }
            return list;
        }

        private static string ArchiveName(string logFile)
        {
            string dir = Path.GetDirectoryName(logFile);
            string name = Path.GetFileNameWithoutExtension(logFile);
            while (name.EndsWith(".undone", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 7);
            }
            string archive = Path.Combine(dir, name + "_已撤销.log");
            if (File.Exists(archive))
            {
                archive = Path.Combine(dir, name + "_已撤销_" + DateTime.Now.ToString("HHmmss") + ".log");
            }
            return archive;
        }

// 最近几次还没撤过的整理（最多 max 步，新的在前）
        internal List<UndoStep> RecentSteps(int max)
        {
            List<UndoStep> res = new List<UndoStep>();
            if (!Directory.Exists(LogDir)) { return res; }

            List<string> all = new List<string>();
            all.AddRange(Directory.GetFiles(LogDir, "整理记录_*.txt"));
            all.AddRange(Directory.GetFiles(LogDir, "整理记录_*.json"));
            if (all.Count == 0) { return res; }
            all.Sort(StringComparer.OrdinalIgnoreCase);

            for (int i = all.Count - 1; i >= 0 && res.Count < max; i--)
            {
                List<string[]> pairs = ReadLog(all[i]);
                if (pairs.Count == 0) { continue; }
                int movable = 0;
                for (int k = 0; k < pairs.Count; k++)
                {
                    if (File.Exists(pairs[k][1])) { movable++; }
                }
                // 文件已经被手动挪走 / 撤过的记录不算一步，但记录本身留着不动
                if (movable == 0) { continue; }

                UndoStep st = new UndoStep();
                st.File = all[i];
                st.Total = pairs.Count;
                st.Restorable = movable;
                st.When = LogTime(all[i]);
                res.Add(st);
            }
            return res;
        }

        private static DateTime LogTime(string file)
        {
            string name = Path.GetFileNameWithoutExtension(file);
            int p = name.IndexOf('_');
            DateTime t;
            if (p >= 0 && name.Length >= p + 16 &&
                DateTime.TryParseExact(name.Substring(p + 1, 15), "yyyyMMdd_HHmmss",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out t))
            {
                return t;
            }
            try { return File.GetLastWriteTime(file); }
            catch (Exception) { return DateTime.Now; }
        }

        // 撤回一条整理记录，返回给用户看的结果说明
        internal string UndoRecord(string file)
        {
            List<string[]> pairs = ReadLog(file);
            int restored = 0, missing = 0, fail = 0;
            string firstError = null;

            Cursor = Cursors.WaitCursor;
            try
            {
                for (int i = pairs.Count - 1; i >= 0; i--)
                {
                    string from = pairs[i][0];
                    string to = pairs[i][1];
                    if (!File.Exists(to)) { missing++; continue; }
                    try
                    {
                        string dir = Path.GetDirectoryName(from);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        {
                            Directory.CreateDirectory(dir);
                        }
                        string dest = UniquePath(dir, Path.GetFileName(to));
                        File.Move(to, dest);
                        restored++;
                    }
                    catch (Exception ex)
                    {
                        fail++;
                        if (firstError == null) { firstError = Path.GetFileName(to) + "：" + ex.Message; }
                    }
                }

                try { File.Move(file, ArchiveName(file)); } catch (Exception) { }
            }
            finally
            {
                Cursor = Cursors.Default;
            }

            Scan();

            StringBuilder msg = new StringBuilder();
            msg.AppendLine("已恢复 " + restored + " 个文件回原位置。");
            if (missing > 0) { msg.AppendLine("跳过 " + missing + " 个（文件已不在整理后的位置）。"); }
            if (fail > 0)
            {
                msg.AppendLine("失败 " + fail + " 个。");
                if (firstError != null) { msg.AppendLine("首个错误：" + firstError); }
            }
            return msg.ToString();
        }

        private void OpenUndoDialog()
        {
            try
            {
                using (UndoDialog d = new UndoDialog(this))
                {
                    d.ShowDialog(this);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开撤回列表失败：\r\n" + ex.Message, "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenLayoutDialog()
        {
            try
            {
                using (LayoutDialog d = new LayoutDialog())
                {
                    d.ShowDialog(this);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开布局方案失败：\r\n" + ex.Message, "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ---------- 桌面图标按形状排列 ----------
        private static IntPtr GetDesktopListView()
        {
            IntPtr defView = IntPtr.Zero;
            IntPtr progman = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null);
            if (progman != IntPtr.Zero)
            {
                defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            }
            if (defView == IntPtr.Zero)
            {
                IntPtr worker = IntPtr.Zero;
                while (true)
                {
                    worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
                    if (worker == IntPtr.Zero) break;
                    defView = FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (defView != IntPtr.Zero) break;
                }
            }
            if (defView == IntPtr.Zero) return IntPtr.Zero;
            return FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
        }

        private void ArrangeIcons(int shape)
        {
            string[] names = new string[] { "圆形", "方框", "心形", "螺旋", "网格", "系统默认排列" };

            IntPtr lv = GetDesktopListView();
            if (lv == IntPtr.Zero)
            {
                MessageBox.Show("没有找到桌面图标视图。\r\n请先回到桌面再试一次。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int count = (int)SendMessagePtr(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero);
            if (count <= 0)
            {
                MessageBox.Show("桌面上没有图标。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (shape == 5)
            {
                if (MessageBox.Show("将恢复系统默认的图标排列（整齐网格）。\r\n\r\n继续吗？", "排列图标",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                int st = GetWindowLong(lv, GWL_STYLE);
                SetWindowLong(lv, GWL_STYLE, st | LVS_AUTOARRANGE);
                SendMessagePtr(lv, LVM_ARRANGE, (IntPtr)LVA_DEFAULT, IntPtr.Zero);
                SendMessagePtr(lv, LVM_REDRAWITEMS, IntPtr.Zero, (IntPtr)(count - 1));
                return;
            }

            string ask = string.Format(
                "将把桌面上的 {0} 个图标排成「{1}」。\r\n\r\n排列会关闭桌面的「自动排列图标」；想还原就再点「排列图标」→「系统默认排列」。\r\n\r\n继续吗？",
                count, names[shape]);
            if (MessageBox.Show(ask, "排列图标", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes) return;

            int spacing = (int)SendMessagePtr(lv, LVM_GETITEMSPACING, (IntPtr)1, IntPtr.Zero);
            int gapX = spacing & 0xFFFF;
            if (gapX <= 0 || gapX > 400) gapX = 78;

            RECT rc;
            GetClientRect(lv, out rc);
            int W = rc.Right - rc.Left;
            int H = rc.Bottom - rc.Top;
            if (W < 200 || H < 200)
            {
                MessageBox.Show("桌面区域太小，无法排列。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int style = GetWindowLong(lv, GWL_STYLE);
            SetWindowLong(lv, GWL_STYLE, style & ~LVS_AUTOARRANGE);

            List<Point> pts = BuildShape(shape, count, W, H, gapX);
            for (int i = 0; i < pts.Count && i < count; i++)
            {
                int x = pts[i].X;
                int y = pts[i].Y;
                if (x < 0) x = 0;
                if (y < 0) y = 0;
                if (x > W - gapX) x = W - gapX;
                if (y > H - gapX) y = H - gapX;
                SendMessagePtr(lv, LVM_SETITEMPOSITION, (IntPtr)i, (IntPtr)((y << 16) | (x & 0xFFFF)));
            }
            SendMessagePtr(lv, LVM_REDRAWITEMS, IntPtr.Zero, (IntPtr)(count - 1));
        }

        // ---------- 桌面布局方案：读 / 写桌面图标位置 ----------
        private const int LVM_GETITEMPOSITION = 0x1010;
        private const int LVM_GETITEMTEXTW = 0x1073;
        private const int PROC_VM = 0x0008 | 0x0010 | 0x0020;

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(int access, bool inherit, uint pid);
        [DllImport("kernel32.dll")]
        private static extern IntPtr VirtualAllocEx(IntPtr h, IntPtr addr, IntPtr size, int type, int protect);
        [DllImport("kernel32.dll")]
        private static extern bool VirtualFreeEx(IntPtr h, IntPtr addr, IntPtr size, int type);
        [DllImport("kernel32.dll")]
        private static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr size, out IntPtr written);
        [DllImport("kernel32.dll")]
        private static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr size, out IntPtr read);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr h);
        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr h, IntPtr rect, bool erase);

        [StructLayout(LayoutKind.Sequential)]
        private struct LVITEMW
        {
            public uint mask;
            public int iItem;
            public int iSubItem;
            public uint state;
            public uint stateMask;
            public IntPtr pszText;
            public int cchTextMax;
            public int iImage;
            public IntPtr lParam;
            public int iIndent;
            public int iGroupId;
            public uint cColumns;
            public IntPtr puColumns;
            public IntPtr piColFmt;
            public int iGroup;
        }

        // 桌面图标视图是 explorer 的窗口，名字和坐标都得借它的进程内存来读
        internal static bool ReadDeskIcons(out List<DeskIcon> list, out string err)
        {
            list = new List<DeskIcon>();
            err = null;

            IntPtr lv = GetDesktopListView();
            if (lv == IntPtr.Zero) { err = "没有找到桌面图标视图，先回到桌面再试。"; return false; }
            int count = (int)SendMessagePtr(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero);
            if (count <= 0) { err = "桌面上没有图标。"; return false; }

            uint pid;
            GetWindowThreadProcessId(lv, out pid);
            IntPtr hp = OpenProcess(PROC_VM, false, pid);
            if (hp == IntPtr.Zero) { err = "读不到桌面进程（explorer）的内存。"; return false; }

            int structSize = Marshal.SizeOf(typeof(LVITEMW));
            IntPtr buf = VirtualAllocEx(hp, IntPtr.Zero, (IntPtr)(structSize + 2048), 0x3000, 0x04);
            if (buf == IntPtr.Zero)
            {
                CloseHandle(hp);
                err = "内存分配失败。";
                return false;
            }
            IntPtr textBuf = (IntPtr)(buf.ToInt64() + structSize);

            try
            {
                byte[] data = new byte[1040];
                IntPtr done;
                for (int i = 0; i < count; i++)
                {
                    LVITEMW it = new LVITEMW();
                    it.iItem = i;
                    it.iSubItem = 0;
                    it.pszText = textBuf;
                    it.cchTextMax = 260;

                    byte[] raw = new byte[structSize];
                    IntPtr tmp = Marshal.AllocHGlobal(structSize);
                    Marshal.StructureToPtr(it, tmp, false);
                    Marshal.Copy(tmp, raw, 0, structSize);
                    Marshal.FreeHGlobal(tmp);

                    WriteProcessMemory(hp, buf, raw, (IntPtr)structSize, out done);
                    SendMessagePtr(lv, LVM_GETITEMTEXTW, (IntPtr)i, buf);
                    ReadProcessMemory(hp, textBuf, data, (IntPtr)data.Length, out done);
                    string name = Encoding.Unicode.GetString(data);
                    int z = name.IndexOf('\0');
                    if (z >= 0) { name = name.Substring(0, z); }

                    SendMessagePtr(lv, LVM_GETITEMPOSITION, (IntPtr)i, textBuf);
                    ReadProcessMemory(hp, textBuf, data, (IntPtr)8, out done);

                    DeskIcon d = new DeskIcon();
                    d.Name = name;
                    d.X = BitConverter.ToInt32(data, 0);
                    d.Y = BitConverter.ToInt32(data, 4);
                    list.Add(d);
                }
            }
            finally
            {
                VirtualFreeEx(hp, buf, IntPtr.Zero, 0x8000);
                CloseHandle(hp);
            }
            return true;
        }

        internal static int ApplyDeskIcons(List<DeskIcon> saved, out int missing, out string err)
        {
            missing = 0;
            err = null;

            IntPtr lv = GetDesktopListView();
            if (lv == IntPtr.Zero) { err = "没有找到桌面图标视图，先回到桌面再试。"; return 0; }

            List<DeskIcon> now;
            string readErr;
            if (!ReadDeskIcons(out now, out readErr)) { err = readErr; return 0; }

            Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < now.Count; i++)
            {
                if (!index.ContainsKey(now[i].Name)) { index[now[i].Name] = i; }
            }

            int style = GetWindowLong(lv, GWL_STYLE);
            bool hadAuto = (style & LVS_AUTOARRANGE) != 0;
            if (hadAuto) { SetWindowLong(lv, GWL_STYLE, style & ~LVS_AUTOARRANGE); }

            int applied = 0;
            for (int i = 0; i < saved.Count; i++)
            {
                int idx;
                if (!index.TryGetValue(saved[i].Name, out idx)) { missing++; continue; }
                int x = saved[i].X;
                int y = saved[i].Y;
                if (x < 0) x = 0;
                if (y < 0) y = 0;
                SendMessagePtr(lv, LVM_SETITEMPOSITION, (IntPtr)idx, (IntPtr)((y << 16) | (x & 0xFFFF)));
                applied++;
            }
            SendMessagePtr(lv, LVM_REDRAWITEMS, IntPtr.Zero, (IntPtr)(now.Count - 1));
            InvalidateRect(lv, IntPtr.Zero, true);
            return applied;
        }

        private static List<PointF> SampleCurve(Func<double, PointF> f, double t0, double t1, int n, int dense)
        {
            List<PointF> pts = new List<PointF>();
            for (int i = 0; i <= dense; i++)
            {
                pts.Add(f(t0 + (t1 - t0) * i / dense));
            }

            double[] acc = new double[pts.Count];
            for (int i = 1; i < pts.Count; i++)
            {
                double dx = pts[i].X - pts[i - 1].X;
                double dy = pts[i].Y - pts[i - 1].Y;
                acc[i] = acc[i - 1] + Math.Sqrt(dx * dx + dy * dy);
            }
            double total = acc[acc.Length - 1];
            List<PointF> res = new List<PointF>();
            if (total <= 0.0001) { res.Add(pts[0]); return res; }

            int j = 0;
            for (int k = 0; k < n; k++)
            {
                double target = total * k / n;
                while (j < acc.Length - 2 && acc[j + 1] < target) { j++; }
                res.Add(pts[j]);
            }
            return res;
        }

        private static List<Point> BuildShape(int shape, int n, int W, int H, int gap)
        {
            List<Point> result = new List<Point>();

            if (shape == 4)
            {
                int cols = Math.Max(1, (W - gap) / gap);
                for (int i = 0; i < n; i++)
                {
                    result.Add(new Point((i % cols) * gap + gap / 3, (i / cols) * gap + gap / 3));
                }
                return result;
            }

            Func<double, PointF> f;
            double t1;
            switch (shape)
            {
                case 0:
                    f = delegate(double t) { return new PointF((float)Math.Cos(t), (float)Math.Sin(t)); };
                    t1 = Math.PI * 2;
                    break;
                case 1:
                    f = delegate(double t)
                    {
                        double u = t / (Math.PI * 2) * 4.0;
                        if (u < 1) return new PointF((float)u, 0f);
                        if (u < 2) return new PointF(1f, (float)(u - 1));
                        if (u < 3) return new PointF((float)(3 - u), 1f);
                        return new PointF(0f, (float)(4 - u));
                    };
                    t1 = Math.PI * 2;
                    break;
                case 2:
                    f = delegate(double t)
                    {
                        double x = 16 * Math.Pow(Math.Sin(t), 3);
                        double y = 13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t);
                        return new PointF((float)x, (float)(-y));
                    };
                    t1 = Math.PI * 2;
                    break;
                default:
                    f = delegate(double t)
                    {
                        double r = 0.30 + 0.62 * (t / (Math.PI * 5));
                        return new PointF((float)(r * Math.Cos(t)), (float)(r * Math.Sin(t)));
                    };
                    t1 = Math.PI * 5;
                    break;
            }

            List<PointF> raw = SampleCurve(f, 0, t1, n, 4000);

            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < raw.Count; i++)
            {
                if (raw[i].X < minX) minX = raw[i].X;
                if (raw[i].X > maxX) maxX = raw[i].X;
                if (raw[i].Y < minY) minY = raw[i].Y;
                if (raw[i].Y > maxY) maxY = raw[i].Y;
            }
            float bw = Math.Max(maxX - minX, 0.001f);
            float bh = Math.Max(maxY - minY, 0.001f);

            float areaW = W * 0.80f;
            float areaH = H * 0.78f;
            float s = Math.Min(areaW / bw, areaH / bh);
            float offX = (W - bw * s) / 2f - minX * s;
            float offY = (H - bh * s) / 2f - minY * s;

            for (int i = 0; i < raw.Count; i++)
            {
                result.Add(new Point(
                    (int)(raw[i].X * s + offX) - gap / 2,
                    (int)(raw[i].Y * s + offY) - gap / 2));
            }
            return result;
        }

        // ---------- 辅助 ----------
        private static string UniquePath(string dir, string name)
        {
            string candidate = Path.Combine(dir, name);
            if (!File.Exists(candidate)) return candidate;

            string baseName = Path.GetFileNameWithoutExtension(name);
            string ext = Path.GetExtension(name);
            for (int i = 2; i < 1000; i++)
            {
                candidate = Path.Combine(dir, string.Format("{0} ({1}){2}", baseName, i, ext));
                if (!File.Exists(candidate)) return candidate;
            }
            return Path.Combine(dir, string.Format("{0}_{1}{2}", baseName,
                Guid.NewGuid().ToString("N").Substring(0, 6), ext));
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1073741824L) return string.Format("{0:N2} GB", bytes / 1073741824d);
            if (bytes >= 1048576L) return string.Format("{0:N2} MB", bytes / 1048576d);
            if (bytes >= 1024L) return string.Format("{0:N0} KB", bytes / 1024d);
            return string.Format("{0} B", bytes);
        }
    }

    // ======================= 形状选择窗 =======================
    internal sealed class ShapePicker : Form
    {
        private static readonly string[] Names = new string[] { "圆形", "方框", "心形", "螺旋", "网格", "系统默认排列" };
        private static readonly string[] Hints = new string[]
        {
            "沿圆周均匀排开", "沿屏幕边缘围一圈", "排成心形", "由内向外螺旋", "整齐行列", "还原系统自动排列"
        };

        public int Choice = -1;

        public ShapePicker()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(320, 58 + Names.Length * 50);
            BackColor = Theme.Card;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei UI", 9f);
            KeyPreview = true;

            using (GraphicsPath gp = Ui.RoundRect(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), 14))
            {
                Region = new Region(gp);
            }

            Label title = new Label();
            title.Text = "图标排列形状";
            title.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            title.ForeColor = Theme.TextMain;
            title.AutoSize = true;
            title.Location = new Point(18, 14);
            Controls.Add(title);

            FlatButton close = new FlatButton();
            close.Text = "\u2715";
            close.Font = new Font("Segoe UI", 9f);
            close.ForeColor = Theme.TextSub;
            close.HoverForeColor = Color.White;
            close.BackColor = Theme.Card;
            close.FillColor = Theme.Card;
            close.HoverColor = Theme.Danger;
            close.DownColor = Theme.DangerDown;
            close.Radius = 0;
            close.SetBounds(ClientSize.Width - 42, 0, 42, 42);
            close.Click += delegate { Close(); };
            Controls.Add(close);

            for (int i = 0; i < Names.Length; i++)
            {
                int idx = i;
                bool last = (i == Names.Length - 1);
                FlatButton b = new FlatButton();
                b.Text = Names[i] + "    ·    " + Hints[i];
                b.Font = new Font("Microsoft YaHei UI", 9f);
                b.ForeColor = Theme.TextMain;
                b.BackColor = Theme.Card;
                if (last)
                {
                    b.FillColor = Theme.Soft;
                    b.HoverColor = Theme.SoftHover;
                    b.DownColor = Theme.SoftDown;
                    b.BorderColor = Color.Empty;
                }
                else
                {
                    b.FillColor = Theme.Card;
                    b.HoverColor = Theme.Soft;
                    b.DownColor = Theme.SoftDown;
                    b.BorderColor = Theme.Line;
                }
                b.Radius = 9;
                b.SetBounds(18, 50 + i * 50, ClientSize.Width - 36, 42);
                b.Click += delegate { Choice = idx; DialogResult = DialogResult.OK; Close(); };
                Controls.Add(b);
            }

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { Close(); }
            };
        }
    }

    // ======================= 撤回 / 布局 用的数据 =======================
    internal sealed class UndoStep
    {
        public string File;
        public DateTime When;
        public int Total;
        public int Restorable;
    }

    internal sealed class DeskIcon
    {
        public string Name;
        public int X;
        public int Y;
    }

    // 5 个方案存成 5 个文件，每个文件一行一个图标：名字<TAB>x<TAB>y
    internal static class LayoutStore
    {
        internal const int Slots = 5;

        internal static string Dir
        {
            get
            {
                string d = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DeskTidy", "layouts");
                if (!Directory.Exists(d)) { Directory.CreateDirectory(d); }
                return d;
            }
        }

        internal static string FileOf(int slot)
        {
            return Path.Combine(Dir, "布局" + (slot + 1) + ".tsv");
        }

        internal static bool Has(int slot)
        {
            return File.Exists(FileOf(slot));
        }

        internal static string Info(int slot)
        {
            if (!Has(slot)) { return "空着 · 可以存一套图标位置"; }
            try
            {
                string[] lines = File.ReadAllLines(FileOf(slot), Encoding.UTF8);
                string when = (lines.Length > 0 && lines[0].StartsWith("#")) ? lines[0].Substring(1) : "";
                int n = 0;
                for (int i = 1; i < lines.Length; i++)
                {
                    if (lines[i].Trim().Length > 0) { n++; }
                }
                return when + " · " + n + " 个图标";
            }
            catch (Exception) { return "读取失败"; }
        }

        internal static void Save(int slot, List<DeskIcon> icons)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("#" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            for (int i = 0; i < icons.Count; i++)
            {
                sb.AppendLine(icons[i].Name + "\t" + icons[i].X + "\t" + icons[i].Y);
            }
            File.WriteAllText(FileOf(slot), sb.ToString(), new UTF8Encoding(true));
        }

        internal static List<DeskIcon> Load(int slot)
        {
            List<DeskIcon> list = new List<DeskIcon>();
            if (!Has(slot)) { return list; }
            string[] lines = File.ReadAllLines(FileOf(slot), Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                if (ln.Length == 0 || ln.StartsWith("#")) { continue; }
                string[] p = ln.Split('\t');
                if (p.Length < 3) { continue; }
                int x, y;
                if (!int.TryParse(p[1], out x) || !int.TryParse(p[2], out y)) { continue; }
                DeskIcon d = new DeskIcon();
                d.Name = p[0];
                d.X = x;
                d.Y = y;
                list.Add(d);
            }
            return list;
        }

        internal static void Delete(int slot)
        {
            try { if (Has(slot)) { File.Delete(FileOf(slot)); } }
            catch (Exception) { }
        }
    }

    // ======================= 撤回窗（最近 5 步） =======================
    internal sealed class UndoDialog : Form
    {
        private readonly MainForm host;
        private Panel body;
        private Label lblEmpty;

        public UndoDialog(MainForm hostForm)
        {
            host = hostForm;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(560, 52 + 5 * 56 + 46);
            BackColor = Theme.Card;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei UI", 9f);
            KeyPreview = true;

            using (GraphicsPath gp = Ui.RoundRect(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), 14))
            {
                Region = new Region(gp);
            }

            Label title = new Label();
            title.Text = "撤回整理 · 最近 5 步";
            title.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            title.ForeColor = Theme.TextMain;
            title.AutoSize = true;
            title.Location = new Point(18, 14);
            Controls.Add(title);

            FlatButton close = new FlatButton();
            close.Text = "\u2715";
            close.Font = new Font("Segoe UI", 9f);
            close.ForeColor = Theme.TextSub;
            close.HoverForeColor = Color.White;
            close.BackColor = Theme.Card;
            close.FillColor = Theme.Card;
            close.HoverColor = Theme.Danger;
            close.DownColor = Theme.DangerDown;
            close.Radius = 0;
            close.SetBounds(ClientSize.Width - 42, 0, 42, 42);
            close.Click += delegate { Close(); };
            Controls.Add(close);

            Label hint = new Label();
            hint.Text = "上面是最近 5 次整理，点那一行就把这一步撤回来；撤完还能接着撤上一步。";
            hint.Font = new Font("Microsoft YaHei UI", 8.5f);
            hint.ForeColor = Theme.TextSub;
            hint.BackColor = Theme.Card;
            hint.AutoSize = true;
            hint.Location = new Point(20, 42);
            Controls.Add(hint);

            body = new Panel();
            body.SetBounds(14, 68, ClientSize.Width - 28, 5 * 56);
            body.BackColor = Theme.Card;
            Controls.Add(body);

            lblEmpty = new Label();
            lblEmpty.Text = "现在没有可撤回的整理了。";
            lblEmpty.Font = new Font("Microsoft YaHei UI", 9.5f);
            lblEmpty.ForeColor = Theme.TextSub;
            lblEmpty.BackColor = Theme.Card;
            lblEmpty.AutoSize = true;
            lblEmpty.Location = new Point(10, 18);
            lblEmpty.Visible = false;
            body.Controls.Add(lblEmpty);

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { Close(); }
            };

            RefreshRows();
        }

        private void RefreshRows()
        {
            List<Control> old = new List<Control>();
            for (int i = 0; i < body.Controls.Count; i++)
            {
                if (body.Controls[i] != lblEmpty) { old.Add(body.Controls[i]); }
            }
            for (int i = 0; i < old.Count; i++) { body.Controls.Remove(old[i]); old[i].Dispose(); }

            List<UndoStep> steps = host.RecentSteps(LayoutStore.Slots);
            lblEmpty.Visible = steps.Count == 0;

            for (int i = 0; i < steps.Count; i++)
            {
                UndoStep st = steps[i];
                string tail = st.Restorable == st.Total
                    ? st.Restorable + " 个文件，都能撤回"
                    : st.Restorable + " / " + st.Total + " 个文件";
                FlatButton b = new FlatButton();
                b.Text = (i + 1) + "    " + st.When.ToString("MM-dd HH:mm") + "    ·    " + tail;
                b.Font = new Font("Microsoft YaHei UI", 9.5f);
                b.ForeColor = Theme.TextMain;
                b.BackColor = Theme.Card;
                b.FillColor = Theme.Card;
                b.HoverColor = Theme.Soft;
                b.DownColor = Theme.SoftDown;
                b.BorderColor = Theme.Line;
                b.Radius = 9;
                b.SetBounds(0, i * 56, body.Width, 48);
                string file = st.File;
                int n = i + 1;
                b.Click += delegate
                {
                    string ask = "撤回第 " + n + " 步整理？\r\n\r\n会把 " + st.Restorable +
                                 " 个文件移回整理前的位置。\r\n\r\n继续吗？";
                    if (MessageBox.Show(ask, "撤回确认", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question) != DialogResult.Yes) { return; }
                    string msg = host.UndoRecord(file);
                    MessageBox.Show(msg, "撤回完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    RefreshRows();
                };
                body.Controls.Add(b);
            }
        }
    }

    // ======================= 布局方案窗（5 个） =======================
    internal sealed class LayoutDialog : Form
    {
        private readonly Label[] infos = new Label[LayoutStore.Slots];
        private readonly FlatButton[] applyBtns = new FlatButton[LayoutStore.Slots];
        private readonly FlatButton[] delBtns = new FlatButton[LayoutStore.Slots];
        private Label lblTip;

        public LayoutDialog()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(520, 60 + LayoutStore.Slots * 62 + 52);
            BackColor = Theme.Card;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei UI", 9f);
            KeyPreview = true;

            using (GraphicsPath gp = Ui.RoundRect(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), 14))
            {
                Region = new Region(gp);
            }

            Label title = new Label();
            title.Text = "桌面布局方案";
            title.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            title.ForeColor = Theme.TextMain;
            title.AutoSize = true;
            title.Location = new Point(18, 14);
            Controls.Add(title);

            FlatButton close = new FlatButton();
            close.Text = "\u2715";
            close.Font = new Font("Segoe UI", 9f);
            close.ForeColor = Theme.TextSub;
            close.HoverForeColor = Color.White;
            close.BackColor = Theme.Card;
            close.FillColor = Theme.Card;
            close.HoverColor = Theme.Danger;
            close.DownColor = Theme.DangerDown;
            close.Radius = 0;
            close.SetBounds(ClientSize.Width - 42, 0, 42, 42);
            close.Click += delegate { Close(); };
            Controls.Add(close);

            Label hint = new Label();
            hint.Text = "记住桌面图标现在的位置，最多 5 套；以后「应用」一下就能摆回来。";
            hint.Font = new Font("Microsoft YaHei UI", 8.5f);
            hint.ForeColor = Theme.TextSub;
            hint.BackColor = Theme.Card;
            hint.AutoSize = true;
            hint.Location = new Point(20, 40);
            Controls.Add(hint);

            for (int i = 0; i < LayoutStore.Slots; i++)
            {
                int slot = i;
                int y = 66 + i * 62;

                Label name = new Label();
                name.Text = "方案 " + (i + 1);
                name.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
                name.ForeColor = Theme.TextMain;
                name.BackColor = Theme.Card;
                name.AutoSize = true;
                name.Location = new Point(20, y + 4);
                Controls.Add(name);

                Label info = new Label();
                info.Font = new Font("Microsoft YaHei UI", 8.5f);
                info.ForeColor = Theme.TextSub;
                info.BackColor = Theme.Card;
                info.AutoSize = true;
                info.Location = new Point(20, y + 26);
                Controls.Add(info);
                infos[i] = info;

                FlatButton save = new FlatButton();
                save.Text = "保存";
                save.Font = new Font("Microsoft YaHei UI", 9f);
                save.ForeColor = Theme.TextMain;
                save.BackColor = Theme.Card;
                save.FillColor = Theme.Soft;
                save.HoverColor = Theme.SoftHover;
                save.DownColor = Theme.SoftDown;
                save.Radius = 8;
                save.SetBounds(300, y + 12, 62, 34);
                save.Click += delegate { SaveSlot(slot); };
                Controls.Add(save);

                FlatButton apply = new FlatButton();
                apply.Text = "应用";
                apply.Font = new Font("Microsoft YaHei UI", 9f);
                apply.ForeColor = Color.White;
                apply.BackColor = Theme.Card;
                apply.FillColor = Theme.Primary;
                apply.HoverColor = Theme.PrimaryHover;
                apply.DownColor = Theme.PrimaryDown;
                apply.Radius = 8;
                apply.SetBounds(370, y + 12, 62, 34);
                apply.Click += delegate { ApplySlot(slot); };
                Controls.Add(apply);
                applyBtns[i] = apply;

                FlatButton del = new FlatButton();
                del.Text = "清空";
                del.Font = new Font("Microsoft YaHei UI", 8.5f);
                del.ForeColor = Theme.TextSub;
                del.BackColor = Theme.Card;
                del.FillColor = Theme.Card;
                del.HoverColor = Theme.Soft;
                del.DownColor = Theme.SoftDown;
                del.Radius = 8;
                del.SetBounds(440, y + 12, 60, 34);
                del.Click += delegate { DeleteSlot(slot); };
                Controls.Add(del);
                delBtns[i] = del;
            }

            lblTip = new Label();
            lblTip.Text = "";
            lblTip.Font = new Font("Microsoft YaHei UI", 8.5f);
            lblTip.ForeColor = Theme.TextSub;
            lblTip.BackColor = Theme.Card;
            lblTip.AutoSize = true;
            lblTip.Location = new Point(20, ClientSize.Height - 30);
            Controls.Add(lblTip);

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { Close(); }
            };

            RefreshInfo();
        }

        private void RefreshInfo()
        {
            for (int i = 0; i < LayoutStore.Slots; i++)
            {
                infos[i].Text = LayoutStore.Info(i);
                bool has = LayoutStore.Has(i);
                applyBtns[i].Enabled = has;
                delBtns[i].Enabled = has;
                applyBtns[i].FillColor = has ? Theme.Primary : Theme.Soft;
                delBtns[i].ForeColor = has ? Theme.TextSub : Theme.TextSub;
            }
        }

        private void SaveSlot(int slot)
        {
            if (LayoutStore.Has(slot) &&
                MessageBox.Show("方案 " + (slot + 1) + " 里已经有一套布局，覆盖掉吗？", "保存布局",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) { return; }

            List<DeskIcon> icons;
            string err;
            if (!MainForm.ReadDeskIcons(out icons, out err))
            {
                MessageBox.Show(err, "保存布局", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                LayoutStore.Save(slot, icons);
                lblTip.Text = "已保存 " + icons.Count + " 个图标的位置到方案 " + (slot + 1) + "。";
                RefreshInfo();
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败：" + ex.Message, "保存布局", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ApplySlot(int slot)
        {
            if (!LayoutStore.Has(slot)) { return; }
            List<DeskIcon> icons = LayoutStore.Load(slot);
            if (icons.Count == 0)
            {
                MessageBox.Show("方案 " + (slot + 1) + " 里没有内容。", "应用布局",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string ask = "把桌面图标摆回方案 " + (slot + 1) + " 的位置？\r\n\r\n" +
                         "会按图标名字对应，可能有个别新图标对不上而留在原地。\r\n" +
                         "如果桌面开着「自动排列图标」，会自动关掉。\r\n\r\n继续吗？";
            if (MessageBox.Show(ask, "应用布局", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes) { return; }

            int missing;
            string err;
            int applied = MainForm.ApplyDeskIcons(icons, out missing, out err);
            if (err != null)
            {
                MessageBox.Show(err, "应用布局", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string msg = "已按方案 " + (slot + 1) + " 摆好 " + applied + " 个图标。";
            if (missing > 0) { msg += "\r\n有 " + missing + " 个图标现在桌面上找不到（可能已删除）。"; }
            MessageBox.Show(msg, "应用布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            lblTip.Text = msg.Replace("\r\n", " ");
        }

        private void DeleteSlot(int slot)
        {
            if (!LayoutStore.Has(slot)) { return; }
            if (MessageBox.Show("清空方案 " + (slot + 1) + "？桌面图标不会动。", "清空方案",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) { return; }
            LayoutStore.Delete(slot);
            lblTip.Text = "方案 " + (slot + 1) + " 已清空。";
            RefreshInfo();
        }
    }
}

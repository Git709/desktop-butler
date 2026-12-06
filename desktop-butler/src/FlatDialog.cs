using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskUI
{
    internal enum FlatKind { Info, Success, Warning, Error }

    // ================= 扁平化提示框 =================
    // 逐像素透明的自绘圆角卡片（带柔和投影），不是系统原生 MessageBox：
    // 大标题 + 灰色正文 + 圆角主按钮，鼠标悬停/按下都有状态，Enter 确定、Esc 关闭。
    internal sealed class FlatDialog : Form
    {
        // 96dpi 基准尺寸
        private const float MAX_W = 388f;    // 正文最多排这么宽，再长就换行
        private const float MIN_W = 316f;    // 内容很短也不会缩成一条
        private const float PAD = 18f;
        private const float ICON = 28f;
        private const float SHADOW = 15f;
        private const float TITLE_PX = 16f;
        private const float BODY_PX = 13.6f;
        private const float BTN_H = 29f;
        private const float RADIUS = 10f;

        private float dpi = 1f;
        private float w, h;
        private RectangleF card;
        private RectangleF btnPrimary, btnClose;
        private float bodyTop, bodyH;

        private FlatKind kind = FlatKind.Info;
        private string title = "";
        private string message = "";
        private string primaryText = "知道了";

        private bool hoverPrimary, hoverClose, pressPrimary;
        private int fade = 1;
        private System.Windows.Forms.Timer fadeTimer;
        private Bitmap surface;

        private FlatDialog() { }

        public static void Show(IWin32Window owner, FlatKind kind, string title, string message, string button)
        {
            using (FlatDialog d = new FlatDialog())
            {
                d.kind = kind;
                d.title = title;
                d.message = message;
                d.primaryText = string.IsNullOrEmpty(button) ? "知道了" : button;
                d.Build();
                d.ShowDialog(owner);
            }
        }

        public static void Info(IWin32Window owner, string title, string message) { Show(owner, FlatKind.Info, title, message, "知道了"); }
        public static void Warn(IWin32Window owner, string title, string message) { Show(owner, FlatKind.Warning, title, message, "知道了"); }
        public static void Error(IWin32Window owner, string title, string message) { Show(owner, FlatKind.Error, title, message, "知道了"); }

        private void Build()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint, true);

            using (Graphics g = CreateGraphics())
            {
                dpi = g.DpiX / 96f;
                MeasureAll(g);
            }

            int totalW = (int)Math.Ceiling(w + SHADOW * 2f);
            int totalH = (int)Math.Ceiling(h + SHADOW * 2f);
            ClientSize = new Size(totalW, totalH);
        }

        // 贴着 Dock 上方居中；Dock 贴边放不下就落在屏幕中间
        private void PlaceNearOwner()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int totalW = ClientSize.Width;
            int totalH = ClientSize.Height;
            int x, y;

            Form owner = Owner as Form;
            if (owner != null && owner.Visible)
            {
                Rectangle ob = owner.Bounds;
                x = ob.Left + (ob.Width - totalW) / 2;
                y = ob.Top - totalH - (int)(14 * dpi);
                if (y < wa.Top + 8) { y = ob.Top + (ob.Height - totalH) / 2; }
            }
            else
            {
                x = wa.Left + (wa.Width - totalW) / 2;
                y = wa.Top + (wa.Height - totalH) / 2;
            }
            if (x < wa.Left + 4) { x = wa.Left + 4; }
            if (x + totalW > wa.Right - 4) { x = wa.Right - 4 - totalW; }
            if (y < wa.Top + 4) { y = wa.Top + 4; }
            Location = new Point(x, y);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            PlaceNearOwner();
            PaintLayered();
            fadeTimer = new System.Windows.Forms.Timer();
            fadeTimer.Interval = 16;
            fadeTimer.Tick += delegate
            {
                fade += 55;
                if (fade >= 255) { fade = 255; fadeTimer.Stop(); fadeTimer.Dispose(); fadeTimer = null; }
                PushLayered();
            };
            fadeTimer.Start();
        }


        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000;   // WS_EX_LAYERED：逐像素透明 + 柔化圆角
                cp.ExStyle |= 0x00000001;   // WS_EX_DLGMODALFRAME
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        // ---------- 布局 ----------
        private void MeasureAll(Graphics g)
        {
            float s = dpi;
            float textX = PAD * s + ICON * s + 13f * s;      // 正文/标题左边
            float rightRoom = PAD * s + 26f * s;             // 右上角留出关闭 ×
            float maxBody = MAX_W * s - PAD * 2f * s;

            // 先按单行量出每行自然宽度，宽度跟着内容走（短消息不会空出一大片）
            float widest = 0f;
            using (Font bf = BodyFont())
            using (StringFormat nw = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip))
            {
                nw.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                string[] lines = message.Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].Length == 0) continue;
                    SizeF l = g.MeasureString(lines[i], bf, new PointF(0, 0), nw);
                    if (l.Width > widest) widest = l.Width;
                }
            }

            float needBody = Math.Min(widest, maxBody) + PAD * 2f * s;
            float titleW;
            using (Font tf = TitleFont())
            using (StringFormat nw2 = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip))
            {
                titleW = g.MeasureString(title, tf, new PointF(0, 0), nw2).Width;
            }
            float needTitle = titleW + textX + rightRoom;

            w = Math.Min(MAX_W * s, Math.Max(MIN_W * s, Math.Max(needBody, needTitle)));
            float bodyW = w - PAD * 2f * s;

            bodyTop = PAD * s + ICON * s + 11f * s;
            using (Font bf = BodyFont())
            {
                SizeF sz = g.MeasureString(message, bf, new SizeF(bodyW, 9999f));
                bodyH = (float)Math.Ceiling(sz.Height);
            }

            float btnY = bodyTop + bodyH + 16f * s;
            using (Font pf = ButtonFont())
            {
                SizeF bsz = g.MeasureString(primaryText, pf);
                float bw = Math.Max(80f * s, bsz.Width + 30f * s);
                btnPrimary = new RectangleF(w - PAD * s - bw, btnY, bw, BTN_H * s);
            }
            h = btnY + BTN_H * s + PAD * s;
            card = new RectangleF(0f, 0f, w, h);
            btnClose = new RectangleF(w - PAD * s - 18f * s, PAD * s - 4f * s, 20f * s, 20f * s);
        }

        private Font TitleFont() { return new Font("Microsoft YaHei UI", TITLE_PX * dpi, FontStyle.Bold, GraphicsUnit.Pixel); }
        private Font BodyFont() { return new Font("Microsoft YaHei UI", BODY_PX * dpi, FontStyle.Regular, GraphicsUnit.Pixel); }
        private Font ButtonFont() { return new Font("Microsoft YaHei UI", 12.5f * dpi, FontStyle.Regular, GraphicsUnit.Pixel); }

        // ---------- 绘制 ----------
        private void PaintLayered()
        {
            int tw = Math.Max(1, ClientSize.Width);
            int th = Math.Max(1, ClientSize.Height);
            if (surface != null && (surface.Width != tw || surface.Height != th))
            {
                surface.Dispose();
                surface = null;
            }
            if (surface == null) { surface = new Bitmap(tw, th, PixelFormat.Format32bppArgb); }

            using (Graphics g = Graphics.FromImage(surface))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float s = dpi;
                g.TranslateTransform(SHADOW * s, SHADOW * s);

                // 柔和投影：几层不同大小的圆角矩形叠出弥散感
                DrawShadow(g, card, RADIUS * s);

                // 卡片：顶部带一点极淡的冷色，往下过渡到纯白，避免整块死白
                using (GraphicsPath cp = Round(card, RADIUS * s))
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(
                        new RectangleF(card.X, card.Y, card.Width, card.Height * 0.62f),
                        Color.FromArgb(255, 250, 251, 255), Color.FromArgb(255, 255, 255, 255),
                        LinearGradientMode.Vertical))
                    {
                        g.FillPath(b, cp);
                    }
                    using (SolidBrush b2 = new SolidBrush(Color.White))
                    {
                        GraphicsState st = g.Save();
                        g.SetClip(new RectangleF(card.X, card.Y + card.Height * 0.62f, card.Width, card.Height * 0.38f + 2f));
                        g.FillPath(b2, cp);
                        g.Restore(st);
                    }
                    using (Pen pen = new Pen(Color.FromArgb(255, 231, 234, 241), Math.Max(1f, s))) { g.DrawPath(pen, cp); }
                }

                DrawKindIcon(g);
                DrawCloseButton(g);
                DrawTexts(g);
                DrawPrimaryButton(g);
            }

            PushLayered();
        }

        private void DrawShadow(Graphics g, RectangleF r, float radius)
        {
            for (int i = 6; i >= 1; i--)
            {
                float spread = i * 2.2f * dpi;
                int alpha = 5 + (7 - i) * 3;
                RectangleF rr = new RectangleF(r.X - spread * 0.35f, r.Y + spread * 0.55f,
                                              r.Width + spread * 0.7f, r.Height + spread * 0.35f);
                using (GraphicsPath p = Round(rr, radius + spread * 0.4f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 20, 28, 45)))
                {
                    g.FillPath(b, p);
                }
            }
        }

        private void DrawKindIcon(Graphics g)
        {
            float s = dpi;
            RectangleF cir = new RectangleF(PAD * s, PAD * s, ICON * s, ICON * s);
            Color c1, c2;
            switch (kind)
            {
                case FlatKind.Warning: c1 = Color.FromArgb(255, 184, 56); c2 = Color.FromArgb(250, 140, 22); break;
                case FlatKind.Error: c1 = Color.FromArgb(255, 120, 117); c2 = Color.FromArgb(245, 63, 63); break;
                case FlatKind.Success: c1 = Color.FromArgb(62, 213, 152); c2 = Color.FromArgb(0, 180, 42); break;
                default: c1 = Color.FromArgb(74, 132, 255); c2 = Color.FromArgb(42, 91, 238); break;
            }

            // 图标底色一圈晕染，让实心圆不那么"贴纸"
            for (int i = 5; i >= 1; i--)
            {
                float g2 = i * 2.6f * s;
                RectangleF halo = new RectangleF(cir.X - g2, cir.Y - g2, cir.Width + g2 * 2f, cir.Height + g2 * 2f);
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(9 + (5 - i) * 3, c2)))
                {
                    g.FillEllipse(hb, halo);
                }
            }

            using (LinearGradientBrush b = new LinearGradientBrush(cir, c1, c2, 90f))
            {
                g.FillEllipse(b, cir);
            }
            // 圆内顶部一道淡高光
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(cir);
                GraphicsState st = g.Save();
                g.SetClip(gp, CombineMode.Intersect);
                RectangleF top = new RectangleF(cir.X, cir.Y, cir.Width, cir.Height * 0.55f);
                using (LinearGradientBrush hb = new LinearGradientBrush(top,
                    Color.FromArgb(48, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                {
                    g.FillRectangle(hb, top);
                }
                g.Restore(st);
            }

            float gk = ICON / 32f * s;   // 字形按图标大小等比缩放
            float cx = cir.X + cir.Width / 2f;
            float cy = cir.Y + cir.Height / 2f;
            using (Pen pen = new Pen(Color.White, Math.Max(1.6f, 2.4f * gk)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                if (kind == FlatKind.Success)
                {
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(cx - 7f * gk, cy + 0.5f * gk),
                        new PointF(cx - 1.5f * gk, cy + 6f * gk),
                        new PointF(cx + 7.5f * gk, cy - 6f * gk)
                    });
                }
                else if (kind == FlatKind.Error)
                {
                    g.DrawLine(pen, cx - 6f * gk, cy - 6f * gk, cx + 6f * gk, cy + 6f * gk);
                    g.DrawLine(pen, cx + 6f * gk, cy - 6f * gk, cx - 6f * gk, cy + 6f * gk);
                }
                else if (kind == FlatKind.Warning)
                {
                    // 感叹号
                    g.DrawLine(pen, cx, cy - 7.5f * gk, cx, cy + 1f * gk);
                    using (SolidBrush dot = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(dot, cx - 1.2f * gk, cy + 5f * gk, 2.4f * gk, 2.4f * gk);
                    }
                }
                else
                {
                    // 信息 i：上面一个点，下面一竖
                    using (SolidBrush dot = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(dot, cx - 1.2f * gk, cy - 7f * gk, 2.4f * gk, 2.4f * gk);
                    }
                    g.DrawLine(pen, cx, cy - 2f * gk, cx, cy + 7f * gk);
                }
            }
        }

        private void DrawCloseButton(Graphics g)
        {
            float s = dpi;
            if (hoverClose)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 243, 245, 249)))
                using (GraphicsPath p = Round(btnClose, 6f * s))
                {
                    g.FillPath(b, p);
                }
            }
            Color cc = hoverClose ? Color.FromArgb(255, 60, 66, 78) : Color.FromArgb(255, 154, 161, 174);
            using (Pen pen = new Pen(cc, Math.Max(1.4f, 1.6f * s)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float m = 6.8f * s;
                g.DrawLine(pen, btnClose.X + m, btnClose.Y + m, btnClose.Right - m, btnClose.Bottom - m);
                g.DrawLine(pen, btnClose.Right - m, btnClose.Y + m, btnClose.X + m, btnClose.Bottom - m);
            }
        }

        private void DrawTexts(Graphics g)
        {
            float s = dpi;
            float tx = PAD * s + ICON * s + 13f * s;

            using (Font tf = TitleFont())
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 17, 20, 28)))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip))
            {
                sf.LineAlignment = StringAlignment.Center;
                RectangleF tr = new RectangleF(tx, PAD * s + ICON * s / 2f - 12f * s, w - tx - PAD * s - 22f * s, 24f * s);
                g.DrawString(title, tf, tb, tr, sf);
            }

            using (Font bf = BodyFont())
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(255, 82, 90, 106)))
            using (StringFormat sf2 = new StringFormat())
            {
                sf2.Trimming = StringTrimming.None;
                RectangleF br = new RectangleF(PAD * s, bodyTop, w - PAD * s * 2f, bodyH + 3f * s);
                g.DrawString(message, bf, bb, br, sf2);
            }
        }

        private void DrawPrimaryButton(Graphics g)
        {
            float s = dpi;
            Color c1 = Color.FromArgb(255, 46, 107, 255);
            Color c2 = Color.FromArgb(255, 74, 128, 255);
            Color fill = pressPrimary ? Color.FromArgb(255, 27, 80, 214) : (hoverPrimary ? c2 : c1);

            // 按钮自带一层品牌色投影，扁平但不飘
            if (!pressPrimary)
            {
                for (int i = 3; i >= 1; i--)
                {
                    float sp = i * 1.8f * s;
                    RectangleF sr = new RectangleF(btnPrimary.X + sp * 0.4f, btnPrimary.Y + sp * 0.9f,
                                                   btnPrimary.Width - sp * 0.8f, btnPrimary.Height);
                    using (GraphicsPath sp2 = Round(sr, 7f * s))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(14 + (3 - i) * 5, 46, 107, 255)))
                    {
                        g.FillPath(sb, sp2);
                    }
                }
            }

            using (GraphicsPath p = Round(btnPrimary, 7f * s))
            {
                using (SolidBrush b = new SolidBrush(fill)) { g.FillPath(b, p); }

                if (!pressPrimary)
                {
                    // 顶部一道很淡的高光，扁平但不死板
                    RectangleF top = new RectangleF(btnPrimary.X + 1f, btnPrimary.Y + 1f, btnPrimary.Width - 2f, btnPrimary.Height / 2f);
                    using (LinearGradientBrush hb = new LinearGradientBrush(top,
                        Color.FromArgb(26, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                    {
                        GraphicsState st = g.Save();
                        g.SetClip(p, CombineMode.Intersect);
                        g.FillRectangle(hb, top);
                        g.Restore(st);
                    }
                }
            }

            using (Font pf = ButtonFont())
            using (SolidBrush tb = new SolidBrush(Color.White))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(primaryText, pf, tb, btnPrimary, sf);
            }
        }

        private static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0.5f || d > Math.Min(r.Width, r.Height)) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---------- 交互 ----------
        private PointF ToCard(Point p)
        {
            return new PointF(p.X - SHADOW * dpi, p.Y - SHADOW * dpi);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = ToCard(e.Location);
            bool hp = btnPrimary.Contains(p);
            bool hc = btnClose.Contains(p);
            if (hp != hoverPrimary || hc != hoverClose)
            {
                hoverPrimary = hp;
                hoverClose = hc;
                Cursor = (hp || hc) ? Cursors.Hand : Cursors.Default;
                PaintLayered();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = ToCard(e.Location);
            if (btnPrimary.Contains(p)) { pressPrimary = true; PaintLayered(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            bool wasPress = pressPrimary;
            pressPrimary = false;

            PointF p = ToCard(e.Location);
            if (btnPrimary.Contains(p))
            {
                if (wasPress) { DialogResult = DialogResult.OK; Close(); }
                return;
            }
            if (btnClose.Contains(p)) { DialogResult = DialogResult.Cancel; Close(); return; }
            PaintLayered();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                DialogResult = DialogResult.Cancel;
                Close();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (fadeTimer != null) { fadeTimer.Stop(); fadeTimer.Dispose(); fadeTimer = null; }
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && surface != null) { surface.Dispose(); surface = null; }
            base.Dispose(disposing);
        }

        // ---------- 逐像素贴图 ----------
        private void PushLayered()
        {
            if (surface == null) return;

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
                bf.BlendOp = 0;
                bf.BlendFlags = 0;
                bf.SourceConstantAlpha = (byte)(fade < 1 ? 1 : (fade > 255 ? 255 : fade));
                bf.AlphaFormat = 1;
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
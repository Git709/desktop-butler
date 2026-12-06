using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskUI
{
    // ================= 捐赠支持 =================
    // 自绘圆形/圆角卡片：左边支付宝、右边微信收款码，上方三枚「请我喝咖啡/吃汉堡/喝奶茶」的心意胶囊。
    internal sealed class DonateForm : Form
    {
        private const float W = 560f;
        private const float PAD = 24f;
        private const float SHADOW = 18f;
        private const float RADIUS = 16f;
        private const float CHIP_H = 30f;
        private const float CARD_H = 242f;
        private const float TILE = 176f;
        private const float QR = 146f;

        private float dpi = 1f;
        private float w, h;
        private RectangleF card;

        private RectangleF[] chips = new RectangleF[3];
        private RectangleF cardA, cardB;
        private RectangleF tileA, tileB;
        private RectangleF closeBtn;
        private float hintY;

        private int sel = 0;          // 当前选中的心意
        private int hoverChip = -1;
        private int hoverQr = -1;
        private bool hoverClose;

        // 空白处按住可以拖动窗口
        private bool dragging;
        private Point dragOrigin;
        private Point pressPoint;

        private Bitmap surface;
        private Image qrA, qrB;

        private static readonly string[] ChipText = { "请我喝咖啡", "请我吃汉堡", "请我喝奶茶" };

        private DonateForm() { }

        public static void Open(IWin32Window owner)
        {
            using (DonateForm f = new DonateForm())
            {
                f.Build();
                f.ShowDialog(owner);
            }
        }

        private void Build()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint, true);

            qrA = LoadRes("DeskSuite.QrAlipay");
            qrB = LoadRes("DeskSuite.QrWechat");

            using (Graphics g = CreateGraphics())
            {
                dpi = g.DpiX / 96f;
                MeasureAll(g);
            }
            ClientSize = new Size((int)Math.Ceiling(w + SHADOW * 2f), (int)Math.Ceiling(h + SHADOW * 2f));
        }

        private static Image LoadRes(string name)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(name))
                {
                    if (s == null) return null;
                    using (Image im = Image.FromStream(s)) { return new Bitmap(im); }
                }
            }
            catch { return null; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000;   // WS_EX_LAYERED
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Place();
            PaintLayered();
        }

        private void Place()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Form owner = Owner as Form;
            int x = wa.Left + (wa.Width - ClientSize.Width) / 2;
            int y = wa.Top + (wa.Height - ClientSize.Height) / 2;
            if (owner != null && owner.Visible)
            {
                x = owner.Left + (owner.Width - ClientSize.Width) / 2;
                y = owner.Top + (owner.Height - ClientSize.Height) / 2;
            }
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            if (x + ClientSize.Width > wa.Right) x = wa.Right - ClientSize.Width;
            if (y + ClientSize.Height > wa.Bottom) y = wa.Bottom - ClientSize.Height;
            Location = new Point(x, y);
        }

        // ---------- 布局 ----------
        private void MeasureAll(Graphics g)
        {
            float s = dpi;
            w = W * s;
            h = (404f + 18f + 20f) * s;
            card = new RectangleF(0, 0, w, h);

            // 三枚心意胶囊
            float cx = PAD * s;
            float chipY = 104f * s;
            using (Font f = ChipFont())
            {
                for (int i = 0; i < 3; i++)
                {
                    SizeF sz = g.MeasureString(ChipText[i], f);
                    float cw = sz.Width + 56f * s;
                    chips[i] = new RectangleF(cx, chipY, cw, CHIP_H * s);
                    cx += cw + 10f * s;
                }
            }

            float gap = 18f * s;
            float cardW = (w - PAD * 2f * s - gap) / 2f;
            float cardY = 150f * s;
            cardA = new RectangleF(PAD * s, cardY, cardW, CARD_H * s);
            cardB = new RectangleF(PAD * s + cardW + gap, cardY, cardW, CARD_H * s);

            tileA = new RectangleF(cardA.X + (cardA.Width - TILE * s) / 2f, cardA.Y + 16f * s, TILE * s, TILE * s);
            tileB = new RectangleF(cardB.X + (cardB.Width - TILE * s) / 2f, cardB.Y + 16f * s, TILE * s, TILE * s);

            hintY = 404f * s;
            closeBtn = new RectangleF(w - PAD * s - 18f * s, 20f * s, 20f * s, 20f * s);
        }

        private Font TitleFont() { return new Font("Microsoft YaHei UI", 17f * dpi, FontStyle.Bold, GraphicsUnit.Pixel); }
        private Font SubFont() { return new Font("Microsoft YaHei UI", 12.6f * dpi, FontStyle.Regular, GraphicsUnit.Pixel); }
        private Font ChipFont() { return new Font("Microsoft YaHei UI", 12.4f * dpi, FontStyle.Regular, GraphicsUnit.Pixel); }
        private Font LabelFont() { return new Font("Microsoft YaHei UI", 13f * dpi, FontStyle.Bold, GraphicsUnit.Pixel); }
        private Font HintFont() { return new Font("Microsoft YaHei UI", 12f * dpi, FontStyle.Regular, GraphicsUnit.Pixel); }

        // ---------- 绘制 ----------
        private void PaintLayered()
        {
            int tw = Math.Max(1, ClientSize.Width), th = Math.Max(1, ClientSize.Height);
            if (surface != null && (surface.Width != tw || surface.Height != th))
            {
                surface.Dispose(); surface = null;
            }
            if (surface == null) surface = new Bitmap(tw, th, PixelFormat.Format32bppArgb);

            using (Graphics g = Graphics.FromImage(surface))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.TranslateTransform(SHADOW * dpi, SHADOW * dpi);

                float s = dpi;

                // 投影
                for (int i = 6; i >= 1; i--)
                {
                    float spread = i * 2.4f * s;
                    int alpha = 5 + (7 - i) * 3;
                    RectangleF rr = new RectangleF(card.X - spread * 0.3f, card.Y + spread * 0.6f,
                                                   card.Width + spread * 0.6f, card.Height + spread * 0.3f);
                    using (GraphicsPath p = Round(rr, RADIUS * s + spread * 0.4f))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 20, 28, 45)))
                    {
                        g.FillPath(b, p);
                    }
                }

                // 白卡
                using (GraphicsPath cp = Round(card, RADIUS * s))
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(
                        new RectangleF(0, 0, w, h * 0.5f),
                        Color.FromArgb(255, 250, 251, 255), Color.FromArgb(255, 255, 255, 255), LinearGradientMode.Vertical))
                    {
                        g.FillPath(b, cp);
                    }
                    using (Pen pen = new Pen(Color.FromArgb(255, 231, 234, 241), Math.Max(1f, s))) { g.DrawPath(pen, cp); }
                }

                DrawHeader(g);
                DrawChips(g);
                DrawQrCard(g, cardA, tileA, qrA, true);
                DrawQrCard(g, cardB, tileB, qrB, false);
                DrawHint(g);
                DrawClose(g);
            }

            PushLayered();
        }

        private void DrawHeader(Graphics g)
        {
            float s = dpi;
            using (Font tf = TitleFont())
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 17, 20, 28)))
            {
                g.DrawString("请我喝一杯？", tf, tb, PAD * s, 18f * s);
            }
            using (Font sf = SubFont())
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 96, 104, 120)))
            {
                RectangleF r = new RectangleF(PAD * s, 52f * s, w - PAD * 2f * s - 26f * s, 46f * s);
                g.DrawString("这个工具一直免费，没有广告也不会弹窗。\r\n要是它帮你省了点时间，欢迎请我喝点东西 —— 你开心，我也有动力。", sf, sb, r);
            }
        }

        private void DrawChips(Graphics g)
        {
            float s = dpi;
            using (Font f = ChipFont())
            using (StringFormat fmt = new StringFormat())
            {
                fmt.Alignment = StringAlignment.Center;
                fmt.LineAlignment = StringAlignment.Center;

                for (int i = 0; i < 3; i++)
                {
                    bool on = (i == sel);
                    bool hv = (i == hoverChip);
                    Color fill = on ? Color.FromArgb(255, 233, 241, 255) : (hv ? Color.FromArgb(255, 244, 247, 252) : Color.FromArgb(255, 248, 249, 252));
                    Color line = on ? Color.FromArgb(255, 46, 107, 255) : Color.FromArgb(255, 230, 234, 242);
                    Color txt = on ? Color.FromArgb(255, 35, 92, 235) : Color.FromArgb(255, 74, 84, 104);

                    using (GraphicsPath p = Round(chips[i], chips[i].Height / 2f))
                    {
                        using (SolidBrush b = new SolidBrush(fill)) { g.FillPath(b, p); }
                        using (Pen pen = new Pen(line, Math.Max(1f, s))) { g.DrawPath(pen, p); }
                    }

                    // 小图标：咖啡 / 汉堡 / 奶茶
                    float ix = chips[i].X + 15f * s;
                    float iy = chips[i].Y + chips[i].Height / 2f;
                    Color ico = on ? Color.FromArgb(255, 46, 107, 255) : Color.FromArgb(255, 108, 118, 134);
                    if (i == 0) DrawCup(g, ix, iy, s, ico);
                    else if (i == 1) DrawBurger(g, ix, iy, s, ico);
                    else DrawMilkTea(g, ix, iy, s, ico);

                    RectangleF tr = new RectangleF(chips[i].X + 38f * s, chips[i].Y, chips[i].Width - 44f * s, chips[i].Height);
                    using (SolidBrush tb = new SolidBrush(txt)) { g.DrawString(ChipText[i], f, tb, tr, fmt); }
                }
            }
        }

        // 三个小图标都用实心形状，13px 下比细线更清楚
        private void DrawCup(Graphics g, float x, float y, float s, Color c)
        {
            using (SolidBrush b = new SolidBrush(c))
            {
                // 杯身（上宽下窄）
                GraphicsPath p = new GraphicsPath();
                p.AddPolygon(new PointF[]
                {
                    new PointF(x + 0.6f * s, y - 4.4f * s),
                    new PointF(x + 10.4f * s, y - 4.4f * s),
                    new PointF(x + 8.9f * s, y + 5.4f * s),
                    new PointF(x + 2.1f * s, y + 5.4f * s)
                });
                g.FillPath(b, p);
                p.Dispose();
                // 把手
                using (Pen pen = new Pen(c, Math.Max(1.2f, 1.7f * s)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, x + 9f * s, y - 2.6f * s, 5.2f * s, 6.2f * s, -75f, 190f);
                }
                // 热气
                g.FillRectangle(b, x + 3f * s, y - 7.6f * s, 1.5f * s, 2.2f * s);
                g.FillRectangle(b, x + 6.6f * s, y - 7.6f * s, 1.5f * s, 2.2f * s);
            }
        }

        private void DrawBurger(Graphics g, float x, float y, float s, Color c)
        {
            using (SolidBrush b = new SolidBrush(c))
            {
                // 上层面包（半圆）
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddArc(x, y - 7.4f * s, 11.4f * s, 8.6f * s, 180f, 180f);
                    p.CloseFigure();
                    g.FillPath(b, p);
                }
                // 肉饼
                g.FillRectangle(b, x + 0.4f * s, y - 1.4f * s, 10.6f * s, 1.9f * s);
                // 下层面包
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddArc(x + 0.6f * s, y + 0.4f * s, 10.2f * s, 8.2f * s, 0f, 180f);
                    p.CloseFigure();
                    g.FillPath(b, p);
                }
            }
        }

        private void DrawMilkTea(Graphics g, float x, float y, float s, Color c)
        {
            using (SolidBrush b = new SolidBrush(c))
            {
                // 杯身
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddPolygon(new PointF[]
                    {
                        new PointF(x + 1f * s, y - 3.6f * s),
                        new PointF(x + 10f * s, y - 3.6f * s),
                        new PointF(x + 8.6f * s, y + 6f * s),
                        new PointF(x + 2.4f * s, y + 6f * s)
                    });
                    g.FillPath(b, p);
                }
                // 杯盖
                g.FillRectangle(b, x + 0.2f * s, y - 4.9f * s, 10.6f * s, 1.6f * s);
                // 吸管
                using (Pen pen = new Pen(c, Math.Max(1.2f, 1.6f * s)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, x + 7.2f * s, y - 8.2f * s, x + 5.6f * s, y - 4.6f * s);
                }
                // 珍珠
                g.FillEllipse(b, x + 3.2f * s, y + 2.2f * s, 2.1f * s, 2.1f * s);
                g.FillEllipse(b, x + 5.9f * s, y + 2.2f * s, 2.1f * s, 2.1f * s);
            }
        }

        private void DrawQrCard(Graphics g, RectangleF r, RectangleF tile, Image qr, bool ali)
        {
            float s = dpi;
            bool hv = (ali ? hoverQr == 0 : hoverQr == 1);

            Color fill = ali ? Color.FromArgb(255, 243, 248, 255) : Color.FromArgb(255, 242, 251, 245);
            Color line = ali ? (hv ? Color.FromArgb(255, 150, 186, 255) : Color.FromArgb(255, 201, 219, 255))
                             : (hv ? Color.FromArgb(255, 150, 216, 172) : Color.FromArgb(255, 199, 235, 211));

            using (GraphicsPath p = Round(r, 14f * s))
            {
                using (SolidBrush b = new SolidBrush(fill)) { g.FillPath(b, p); }
                using (Pen pen = new Pen(line, Math.Max(1f, s))) { g.DrawPath(pen, p); }
            }

            // 白色码片
            using (GraphicsPath p = Round(tile, 12f * s))
            {
                using (SolidBrush b = new SolidBrush(Color.White)) { g.FillPath(b, p); }
                using (Pen pen = new Pen(Color.FromArgb(255, 234, 238, 245), Math.Max(1f, s))) { g.DrawPath(pen, p); }
                GraphicsState st = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                RectangleF q = new RectangleF(
                    tile.X + (tile.Width - QR * s) / 2f,
                    tile.Y + (tile.Height - QR * s) / 2f,
                    QR * s, QR * s);
                if (qr != null) g.DrawImage(qr, q);
                g.Restore(st);
            }

            // 平台标签
            float ly = r.Y + 16f * s + TILE * s + 16f * s;
            float lx = r.X + r.Width / 2f;
            using (Font f = LabelFont())
            using (StringFormat fmt = new StringFormat())
            {
                string name = ali ? "支付宝" : "微信支付";
                fmt.Alignment = StringAlignment.Near;
                fmt.LineAlignment = StringAlignment.Center;
                SizeF sz = g.MeasureString(name, f);
                float iconW = 16f * s;
                float total = iconW + 7f * s + sz.Width;
                float x0 = lx - total / 2f;

                if (ali) DrawAliIcon(g, x0, ly + 10f * s, s);
                else DrawWxIcon(g, x0, ly + 10f * s, s);

                using (SolidBrush b = new SolidBrush(ali ? Color.FromArgb(255, 22, 119, 255) : Color.FromArgb(255, 7, 193, 96)))
                {
                    g.DrawString(name, f, b, new RectangleF(x0 + iconW + 7f * s, ly - 2f * s, sz.Width + 4f * s, 24f * s), fmt);
                }
            }
        }

        private void DrawAliIcon(Graphics g, float x, float y, float s)
        {
            // 蓝色圆角方块 + 白色「支」
            RectangleF r = new RectangleF(x, y - 8f * s, 16f * s, 16f * s);
            using (GraphicsPath p = Round(r, 4.5f * s))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 22, 119, 255)))
            {
                g.FillPath(b, p);
            }
            using (Font f = new Font("Microsoft YaHei UI", 11f * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush b = new SolidBrush(Color.White))
            using (StringFormat fmt = new StringFormat())
            {
                fmt.Alignment = StringAlignment.Center;
                fmt.LineAlignment = StringAlignment.Center;
                g.DrawString("支", f, b, r, fmt);
            }
        }

        private void DrawWxIcon(Graphics g, float x, float y, float s)
        {
            // 绿色对话气泡 + 两个点
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 7, 193, 96)))
            {
                g.FillEllipse(b, x, y - 8f * s, 16f * s, 13.5f * s);
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddPolygon(new PointF[]
                    {
                        new PointF(x + 3.6f * s, y + 4f * s),
                        new PointF(x + 8.4f * s, y + 5.6f * s),
                        new PointF(x + 4.2f * s, y + 8.4f * s)
                    });
                    g.FillPath(b, p);
                }
            }
            using (SolidBrush b = new SolidBrush(Color.White))
            {
                g.FillEllipse(b, x + 4.2f * s, y - 3.2f * s, 2.4f * s, 2.4f * s);
                g.FillEllipse(b, x + 9.2f * s, y - 3.2f * s, 2.4f * s, 2.4f * s);
            }
        }

        private void DrawHint(Graphics g)
        {
            float s = dpi;
            string t = "扫完不用告诉我，心意我收到了 —— 金额随心意，多少都算请到我。";
            using (Font f = HintFont())
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 132, 140, 156)))
            {
                g.DrawString(t, f, b, PAD * s, hintY);
            }
        }

        private void DrawClose(Graphics g)
        {
            float s = dpi;
            if (hoverClose)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 243, 245, 249)))
                using (GraphicsPath p = Round(new RectangleF(closeBtn.X - 5f * s, closeBtn.Y - 5f * s, 30f * s, 30f * s), 7f * s))
                {
                    g.FillPath(b, p);
                }
            }
            Color cc = hoverClose ? Color.FromArgb(255, 60, 66, 78) : Color.FromArgb(255, 158, 165, 178);
            using (Pen pen = new Pen(cc, Math.Max(1.3f, 1.5f * s)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                float m = closeBtn.Width / 2f - 3.4f * s;
                float cx = closeBtn.X + closeBtn.Width / 2f, cy = closeBtn.Y + closeBtn.Height / 2f;
                g.DrawLine(pen, cx - m, cy - m, cx + m, cy + m);
                g.DrawLine(pen, cx + m, cy - m, cx - m, cy + m);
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
        private PointF ToCard(Point p) { return new PointF(p.X - SHADOW * dpi, p.Y - SHADOW * dpi); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (dragging)
            {
                Point cur = Cursor.Position;
                Location = new Point(dragOrigin.X + cur.X - pressPoint.X, dragOrigin.Y + cur.Y - pressPoint.Y);
                return;
            }

            PointF p = ToCard(e.Location);

            int hc = -1;
            for (int i = 0; i < 3; i++) if (chips[i].Contains(p)) hc = i;

            int hq = -1;
            if (cardA.Contains(p)) hq = 0;
            else if (cardB.Contains(p)) hq = 1;

            bool cl = closeBtn.Contains(p) || new RectangleF(closeBtn.X - 5f * dpi, closeBtn.Y - 5f * dpi, 30f * dpi, 30f * dpi).Contains(p);

            if (hc != hoverChip || hq != hoverQr || cl != hoverClose)
            {
                hoverChip = hc; hoverQr = hq; hoverClose = cl;
                Cursor = (hc >= 0 || cl) ? Cursors.Hand : Cursors.Default;
                PaintLayered();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverChip != -1 || hoverQr != -1 || hoverClose)
            {
                hoverChip = -1; hoverQr = -1; hoverClose = false;
                Cursor = Cursors.Default;
                PaintLayered();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            PointF p = ToCard(e.Location);
            for (int i = 0; i < 3; i++) if (chips[i].Contains(p)) return;
            if (cardA.Contains(p) || cardB.Contains(p)) return;
            if (new RectangleF(closeBtn.X - 6f * dpi, closeBtn.Y - 6f * dpi, 32f * dpi, 32f * dpi).Contains(p)) return;

            dragging = true;
            pressPoint = Cursor.Position;
            dragOrigin = Location;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            bool wasDrag = dragging;
            dragging = false;
            if (wasDrag) return;

            PointF p = ToCard(e.Location);

            for (int i = 0; i < 3; i++)
            {
                if (chips[i].Contains(p))
                {
                    sel = i;
                    PaintLayered();
                    return;
                }
            }
            if (closeBtn.Contains(p) || hoverClose)
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
            {
                sel = (sel + (e.KeyCode == Keys.Right ? 1 : 2)) % 3;
                PaintLayered();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (surface != null) { surface.Dispose(); surface = null; }
                if (qrA != null) { qrA.Dispose(); qrA = null; }
                if (qrB != null) { qrB.Dispose(); qrB = null; }
            }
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
                dst.X = Left; dst.Y = Top;
                SIZE size = new SIZE();
                size.cx = surface.Width; size.cy = surface.Height;
                BLENDFUNCTION bf = new BLENDFUNCTION();
                bf.BlendOp = 0; bf.BlendFlags = 0; bf.SourceConstantAlpha = 255; bf.AlphaFormat = 1;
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
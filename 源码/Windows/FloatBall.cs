using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WarpShare
{
    // 精致 3D 水波球悬浮球（70x70，DIB32 分层窗口 -> 边缘细腻无白边/黑边）
    class FloatBall : Form
    {
        #region Win32
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; public SIZE(int w, int h) { W = w; H = h; } }
        [StructLayout(LayoutKind.Sequential)] struct BLENDFUNCTION
        { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER
        {
            public uint biSize; public int biWidth, biHeight;
            public ushort biPlanes, biBitCount; public uint biCompression, biSizeImage;
            public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; }

        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
            ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey,
            ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO bmi,
            uint usage, out IntPtr ppvBits, IntPtr hSection, int offset);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
        const int ULW_ALPHA = 2, AC_SRC_OVER = 0, AC_SRC_ALPHA = 1;
        const int BI_RGB = 0, DIB_RGB_COLORS = 0, WS_EX_LAYERED = 0x80000;
        #endregion

        RelayEngine engine;
        Timer anim;
        bool dragging = false, moved = false, running = false;
        Point dragOff, downScreen;
        int frame = 0;
        Bitmap canvas;

        // DIB section 资源
        IntPtr hdcScreen, hdcMem, hBmp, hOldBmp, pBits;
        BITMAPINFO bmi;

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= WS_EX_LAYERED; return cp; }
        }

        public FloatBall(RelayEngine eng)
        {
            engine = eng;
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.Manual;
            this.Size = new Size(70, 70);
            this.Location = new Point(Screen.PrimaryScreen.WorkingArea.Right - 96, Screen.PrimaryScreen.WorkingArea.Top + 180);
            this.BackColor = Color.FromArgb(14, 17, 24);
            canvas = new Bitmap(70, 70, PixelFormat.Format32bppArgb);

            // 创建 DIB section（bottom-up 32bpp）
            hdcScreen = GetDC(IntPtr.Zero);
            hdcMem = CreateCompatibleDC(hdcScreen);
            bmi = new BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = 70;
            bmi.bmiHeader.biHeight = 70;   // 正数 -> bottom-up
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = BI_RGB;
            hBmp = CreateDIBSection(hdcMem, ref bmi, DIB_RGB_COLORS, out pBits, IntPtr.Zero, 0);
            hOldBmp = SelectObject(hdcMem, hBmp);

            anim = new Timer();
            anim.Interval = 33;
            anim.Tick += (s, e) => { frame++; Render(); };
            anim.Start();

            this.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) { dragging = true; moved = false; dragOff = e.Location; downScreen = Cursor.Position; }
            };
            this.MouseMove += (s, e) =>
            {
                if (!dragging) return;
                if (Math.Abs(Cursor.Position.X - downScreen.X) > 4 || Math.Abs(Cursor.Position.Y - downScreen.Y) > 4) moved = true;
                if (moved) { this.Location = new Point(Cursor.Position.X - dragOff.X, Cursor.Position.Y - dragOff.Y); Render(); }
            };
            this.MouseUp += (s, e) =>
            {
                if (dragging && e.Button == MouseButtons.Left) { dragging = false; if (!moved) Toggle(); }
            };
            this.MouseClick += (s, e) => { if (e.Button == MouseButtons.Right) this.Close(); };

            Render();
        }

        void Toggle()
        {
            if (engine.Running) engine.Stop();
            else engine.Start(engine.LocalPort > 0 ? engine.LocalPort : RelayEngine.PickBestProxyPort(), 0);
            SetRunning(engine.Running);
        }

        public void SetRunning(bool r) { running = r; Render(); }

        protected override void OnLoad(EventArgs e) { base.OnLoad(e); Render(); }

        void Render()
        {
            if (canvas == null || this.IsDisposed || pBits == IntPtr.Zero) return;

            // 1) 高质量绘制到 32bpp ARGB 画布
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                float cx = 35, cy = 35, R = 34;
                RectangleF circle = new RectangleF(1, 1, 68, 68);

                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddEllipse(circle);
                    using (PathGradientBrush bg = new PathGradientBrush(path))
                    {
                        bg.CenterColor = running ? Color.FromArgb(255, 130, 250, 210) : Color.FromArgb(255, 180, 188, 205);
                        bg.SurroundColors = new Color[] { running ? Color.FromArgb(255, 50, 205, 150) : Color.FromArgb(255, 95, 105, 125) };
                        bg.CenterPoint = new PointF(cx - R * 0.3f, cy - R * 0.35f);
                        g.FillPath(bg, path);
                    }
                    g.SetClip(path);
                    if (running)
                    {
                        for (int layer = 0; layer < 5; layer++)
                        {
                            int alpha = 22 + layer * 16;
                            float baseY = cy - 3 + layer * 5f;
                            using (SolidBrush wb = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                            using (GraphicsPath wave = new GraphicsPath())
                            {
                                wave.AddLine(0, baseY, 0, 80);
                                for (float x = 0; x <= 80; x += 1f)
                                {
                                    double y = baseY + Math.Sin(x * 0.14 + frame * 0.14 + layer * 1.1) * 3.5;
                                    wave.AddLine(x, (float)y, x + 1, (float)y);
                                }
                                wave.AddLine(80, 80, 0, 80); wave.CloseFigure();
                                g.FillPath(wb, wave);
                            }
                        }
                    }
                    using (SolidBrush hi = new SolidBrush(Color.FromArgb(110, 255, 255, 255)))
                        g.FillEllipse(hi, cx - R * 0.6f, cy - R * 0.75f, R * 0.9f, R * 0.5f);
                    using (PathGradientBrush sh = new PathGradientBrush(path))
                    {
                        sh.CenterColor = Color.FromArgb(0, 0, 0, 0);
                        sh.SurroundColors = new Color[] { running ? Color.FromArgb(35, 20, 130, 95) : Color.FromArgb(30, 50, 55, 70) };
                        sh.CenterPoint = new PointF(cx, cy - R * 0.5f);
                        g.FillPath(sh, path);
                    }
                    g.ResetClip();
                }
                string t = running ? "ON" : "OFF";
                using (Font f = new Font("Segoe UI", 10, FontStyle.Bold))
                {
                    SizeF sz = g.MeasureString(t, f);
                    float tx = cx - sz.Width / 2, ty = cy - sz.Height / 2;
                    using (SolidBrush sh = new SolidBrush(Color.FromArgb(80, 0, 0, 0)))
                        g.DrawString(t, f, sh, tx + 0.5f, ty + 0.5f);
                    g.DrawString(t, f, Brushes.White, tx, ty);
                }
            }

            // 2) 把画布像素拷到 DIB（bottom-up，BGRA），手动做 alpha 预乘，避免 GDI 白边
            BitmapData bd = canvas.LockBits(new Rectangle(0, 0, 70, 70), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = bd.Stride;
                byte[] src = new byte[stride * 70];
                Marshal.Copy(bd.Scan0, src, 0, src.Length);
                for (int y = 0; y < 70; y++)
                {
                    int sy = y * stride;                  // GDI+ top-down
                    int dy = (69 - y) * 70 * 4;           // DIB bottom-up
                    long baseD = pBits.ToInt64() + dy;
                    for (int x = 0; x < 70; x++)
                    {
                        int s = sy + x * 4;
                        long d = baseD + x * 4;
                        byte b = src[s], gg = src[s + 1], r = src[s + 2], a = src[s + 3];
                        if (a == 0) { Marshal.WriteInt32(new IntPtr(d), 0); continue; }
                        // 预乘 alpha（分层窗口要求）
                        Marshal.WriteByte(new IntPtr(d), (byte)(b * a / 255));
                        Marshal.WriteByte(new IntPtr(d + 1), (byte)(gg * a / 255));
                        Marshal.WriteByte(new IntPtr(d + 2), (byte)(r * a / 255));
                        Marshal.WriteByte(new IntPtr(d + 3), a);
                    }
                }
            }
            finally { canvas.UnlockBits(bd); }

            // 3) 分层窗口显示
            POINT ptDst = new POINT(this.Left, this.Top);
            SIZE winSize = new SIZE(70, 70);
            POINT ptSrc = new POINT(0, 0);
            BLENDFUNCTION blend = new BLENDFUNCTION
            { BlendOp = AC_SRC_OVER, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            UpdateLayeredWindow(this.Handle, hdcScreen, ref ptDst, ref winSize, hdcMem, ref ptSrc, 0, ref blend, ULW_ALPHA);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (anim != null) anim.Dispose();
                if (canvas != null) canvas.Dispose();
            }
            try { if (hOldBmp != IntPtr.Zero) SelectObject(hdcMem, hOldBmp); } catch { }
            try { if (hBmp != IntPtr.Zero) DeleteObject(hBmp); } catch { }
            try { if (hdcMem != IntPtr.Zero) DeleteDC(hdcMem); } catch { }
            try { if (hdcScreen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, hdcScreen); } catch { }
            base.Dispose(disposing);
        }
    }
}

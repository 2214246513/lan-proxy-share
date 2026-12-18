using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WarpShare
{
    class MainForm : Form
    {
        RelayEngine engine = new RelayEngine();
        NotifyIcon tray;
        FloatBall ball;
        bool ballEnabled = false;
        CapsuleButton btnToggle;
        Label lblStatus, lblIp, lblAddr, lblHint;
        int localPort = 0, lanPort = 0;

        public MainForm()
        {
            this.Text = "局域网代理共享";
            this.ClientSize = new Size(440, 440);
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.MaximizeBox = false;
            this.BackColor = Color.FromArgb(14, 17, 24);
            this.ForeColor = Color.FromArgb(234, 238, 246);
            this.Font = new Font("Microsoft YaHei UI", 9f);
            this.Icon = Program.Icon;

            BuildUI();
            BuildTray();
            engine.StateChanged += on => UpdateStatus();

            this.Resize += (s, e) => { if (this.WindowState == FormWindowState.Minimized) { this.Hide(); tray.ShowBalloonTip(1200, "局域网代理共享", "已最小化到托盘", ToolTipIcon.Info); } };
            this.FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; this.Hide(); tray.ShowBalloonTip(1200, "局域网代理共享", "已最小化到托盘，右键托盘退出", ToolTipIcon.Info); } };
        }

        void BuildUI()
        {
            Label title = new Label();
            title.Text = "局域网代理共享";
            title.Bounds = new Rectangle(24, 18, 300, 34);
            title.Font = new Font("Segoe UI", 20, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(64, 156, 255);
            this.Controls.Add(title);
            Label sub = new Label();
            sub.Text = "一键把本机代理共享到局域网（iOS / 其他设备）";
            sub.Bounds = new Rectangle(24, 52, 392, 20);
            sub.ForeColor = Color.FromArgb(140, 150, 168);
            this.Controls.Add(sub);

            // 状态卡片
            Panel card = new Panel();
            card.Bounds = new Rectangle(24, 84, 392, 104);
            card.BackColor = Color.FromArgb(24, 29, 38);
            this.Controls.Add(card);
            lblStatus = new Label();
            lblStatus.Bounds = new Rectangle(16, 12, 360, 26);
            lblStatus.Font = new Font("Microsoft YaHei UI", 13, FontStyle.Bold);
            card.Controls.Add(lblStatus);
            lblIp = new Label();
            lblIp.Bounds = new Rectangle(16, 42, 360, 18);
            lblIp.ForeColor = Color.FromArgb(140, 150, 168);
            card.Controls.Add(lblIp);
            lblAddr = new Label();
            lblAddr.Bounds = new Rectangle(16, 64, 360, 22);
            lblAddr.ForeColor = Color.FromArgb(56, 205, 131);
            lblAddr.Font = new Font("Consolas", 12, FontStyle.Bold);
            card.Controls.Add(lblAddr);
            lblHint = new Label();
            lblHint.Bounds = new Rectangle(16, 86, 360, 16);
            lblHint.ForeColor = Color.FromArgb(100, 110, 128);
            lblHint.Font = new Font("Microsoft YaHei UI", 8f);
            card.Controls.Add(lblHint);

            // 一键共享胶囊按钮
            btnToggle = new CapsuleButton();
            btnToggle.Text = "一键共享";
            btnToggle.Bounds = new Rectangle(24, 208, 392, 56);
            btnToggle.Click += btnToggle_Click;
            this.Controls.Add(btnToggle);

            // 悬浮球开关
            CheckBox chkBall = new CheckBox();
            chkBall.Text = "显示悬浮球（3D水波动画，可拖动，单击开关）";
            chkBall.Bounds = new Rectangle(24, 284, 392, 24);
            chkBall.ForeColor = Color.FromArgb(200, 210, 230);
            chkBall.Checked = ballEnabled;
            chkBall.CheckedChanged += (s, e) => {
                ballEnabled = chkBall.Checked;
                if (ballEnabled) { ball = new FloatBall(engine); ball.SetRunning(engine.Running); ball.Show(); }
                else if (ball != null) { ball.Close(); ball = null; }
            };
            this.Controls.Add(chkBall);

            Label tip = new Label();
            tip.Text = "自动识别本机代理端口（v2rayN / Clash / 官方WARP 等）\n关闭和最小化都只在托盘，右键托盘退出";
            tip.Bounds = new Rectangle(24, 320, 392, 50);
            tip.ForeColor = Color.FromArgb(100, 110, 128);
            tip.Font = new Font("Microsoft YaHei UI", 8.5f);
            this.Controls.Add(tip);

            UpdateStatus();
        }

        public void AutoStart() { DoShare(); }

        void btnToggle_Click(object sender, EventArgs e) { DoShare(); }

        void DoShare()
        {
            if (engine.Running) { engine.Stop(); UpdateStatus(); return; }
            localPort = RelayEngine.PickBestProxyPort();
            if (localPort <= 0)
            {
                if (Environment.CommandLine.Contains("--start")) return;
                MessageBox.Show("没检测到本机代理端口。\n请先启动 v2rayN / Clash / 官方 WARP 等代理软件，再打开开关。", "局域网代理共享");
                UpdateStatus();
                return;
            }
            if (!engine.Start(localPort, lanPort))
            {
                if (Environment.CommandLine.Contains("--start")) return;
                MessageBox.Show("共享端口启动失败，可能被占用。", "局域网代理共享");
            }
            UpdateStatus();
        }

        void BuildTray()
        {
            tray = new NotifyIcon();
            tray.Icon = Program.Icon;
            tray.Text = "局域网代理共享";
            tray.Visible = true;
            var menu = new ContextMenu();
            menu.MenuItems.Add("显示主界面", (s, e) => { this.Show(); this.WindowState = FormWindowState.Normal; this.BringToFront(); });
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("退出", (s, e) => {
                engine.Stop();
                if (ball != null) { ball.Close(); ball = null; }
                tray.Visible = false;
                Application.ExitThread();
            });
            tray.ContextMenu = menu;
            tray.DoubleClick += (s, e) => { this.Show(); this.WindowState = FormWindowState.Normal; this.BringToFront(); };
        }

        void UpdateStatus()
        {
            if (btnToggle == null) return;
            btnToggle.Text = engine.Running ? "关闭共享" : "一键共享";
            btnToggle.SetOn(engine.Running);
            lblStatus.Text = engine.Running ? "● 共享中" : "○ 未共享";
            lblStatus.ForeColor = engine.Running ? Color.FromArgb(56, 205, 131) : Color.FromArgb(140, 150, 168);
            lblIp.Text = "本机局域网 IP：" + RelayEngine.GetLanIP();
            lblAddr.Text = engine.Running ? ("其他设备填：" + RelayEngine.GetLanIP() + ":" + engine.LanPort) : "点击下方按钮一键共享";
            lblHint.Text = engine.Running ? ("本机代理端口 " + engine.LocalPort + " → 局域网 " + engine.LanPort) : "";
            if (ball != null) ball.SetRunning(engine.Running);
        }
    }

    // 胶囊按钮（继承Button，点击可靠）
    class CapsuleButton : Button
    {
        bool on = false;
        public CapsuleButton()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.DoubleBuffer, true);
            this.FlatStyle = FlatStyle.Standard;
            this.Cursor = Cursors.Hand;
            this.Font = new Font("Microsoft YaHei UI", 14, FontStyle.Bold);
            this.ForeColor = Color.White;
        }
        public void SetOn(bool v) { on = v; this.Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                // 先铺与窗体一致的底色，圆角外四角不再露黑
                g.Clear(Color.FromArgb(14, 17, 24));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int w = this.Width, h = this.Height;
                Rectangle r = new Rectangle(0, 0, w - 1, h - 1);
                int rad = Math.Min(h - 1, 28);

                // 纯扁平胶囊（无渐变、无高光、无3D）
                using (GraphicsPath p = RoundedRect(r, rad))
                using (SolidBrush b = new SolidBrush(
                    on ? Color.FromArgb(224, 76, 76) : Color.FromArgb(58, 140, 235)))
                    g.FillPath(b, p);

                Font f = this.Font;
                SizeF sz = g.MeasureString(this.Text, f);
                g.DrawString(this.Text, f, Brushes.White,
                    (w - sz.Width) / 2, (h - sz.Height) / 2 - 1);
            }
            catch (Exception ex)
            {
                try
                {
                    System.IO.File.AppendAllText(System.IO.Path.Combine(Application.StartupPath, "ws_error.log"),
                        "OnPaint: " + ex.ToString() + "\r\n");
                }
                catch { }
                e.Graphics.Clear(on ? Color.FromArgb(224, 76, 76) : Color.FromArgb(58, 140, 235));
                e.Graphics.DrawString(this.Text, this.Font, Brushes.White, 20, 16);
            }
        }

        static GraphicsPath RoundedRect(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            int d = rad * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}

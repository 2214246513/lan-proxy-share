// 局域网代理共享 - generic local proxy LAN sharer
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WarpShare
{
    static class Program
    {
        static System.Threading.Mutex singleMutex;

        [STAThread]
        static void Main()
        {
            bool created;
            singleMutex = new System.Threading.Mutex(true, "GoFly_LanProxyShare_SingleInstance", out created);
            if (!created) return;   // 禁止多开

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => LogErr(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => LogErr(e.ExceptionObject as Exception);
            var f = new MainForm();
            foreach (string a in Environment.GetCommandLineArgs())
                if (a == "--start") f.AutoStart();
            Application.Run(f);
        }

        static void LogErr(Exception ex)
        {
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(Application.StartupPath, "ws_error.log"), ex == null ? "unknown" : ex.ToString()); } catch { }
        }

        static Icon AppIcon()
        {
            Bitmap bmp = new Bitmap(64, 64);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                // 圆角方形背景（现代App图标风格）
                Rectangle bg = new Rectangle(3, 3, 58, 58);
                using (GraphicsPath bgPath = new GraphicsPath())
                {
                    bgPath.AddArc(bg.X, bg.Y, 16, 16, 180, 90);
                    bgPath.AddArc(bg.Right - 16, bg.Y, 16, 16, 270, 90);
                    bgPath.AddArc(bg.Right - 16, bg.Bottom - 16, 16, 16, 0, 90);
                    bgPath.AddArc(bg.X, bg.Bottom - 16, 16, 16, 90, 90);
                    bgPath.CloseFigure();
                    using (LinearGradientBrush b = new LinearGradientBrush(bg,
                        Color.FromArgb(56, 190, 255), Color.FromArgb(126, 82, 232), 45f))
                        g.FillPath(b, bgPath);
                }

                // 中心分享节点图：三节点 + 连线
                using (Pen line = new Pen(Color.FromArgb(230, 255, 255, 255), 3f))
                {
                    g.DrawLine(line, 22, 26, 42, 20);
                    g.DrawLine(line, 22, 26, 40, 44);
                    g.DrawLine(line, 42, 20, 40, 44);
                }
                using (SolidBrush dot = new SolidBrush(Color.White))
                {
                    g.FillEllipse(dot, 17, 21, 11, 11);
                    g.FillEllipse(dot, 37, 15, 11, 11);
                    g.FillEllipse(dot, 35, 39, 11, 11);
                }
                // 小箭头（分享含义）
                using (Pen arr = new Pen(Color.FromArgb(200, 255, 255, 255), 2f))
                {
                    g.DrawLine(arr, 44, 12, 52, 12);
                    g.DrawLine(arr, 49, 9, 52, 12);
                    g.DrawLine(arr, 49, 15, 52, 12);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        public static Icon Icon { get { return AppIcon(); } }
    }
}

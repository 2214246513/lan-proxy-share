// 局域网代理共享 安装器（自包含：载荷 zip 追加在自身末尾，Magic + len + zip）
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace LanShareSetup
{
    static class Program
    {
        public static readonly string AppName = "局域网代理共享";
        public static readonly string InstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "LanProxyShare");
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("LPSHZIP!");

        [STAThread]
        static void Main(string[] args)
        {
            if (args != null && args.Length > 0 && (args[0] == "/U" || args[0] == "--uninstall"))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new UninstallForm());
                return;
            }
            if (args != null && args.Length > 0 && args[0] == "/S")
            {
                string err;
                bool ok = Install(out err);
                Environment.ExitCode = ok ? 0 : 1;
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }

        // 是否已安装（主程序存在且有卸载信息）
        public static bool IsInstalled()
        {
            try
            {
                return File.Exists(Path.Combine(InstallDir, AppName + ".exe"));
            }
            catch { return false; }
        }

        public static bool Install(out string err)
        {
            err = null;
            try
            {
                // 已安装：不允许重复安装
                if (IsInstalled()) { err = "已安装，请先卸载后再安装"; return false; }

                if (!ExtractPayload(Assembly.GetExecutingAssembly().Location)) { err = "安装包载荷解压失败"; return false; }
                string exe = Path.Combine(InstallDir, AppName + ".exe");
                if (!File.Exists(exe)) { err = "主程序解压失败"; return false; }
                MakeShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    AppName + ".lnk"), exe);
                string sm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
                Directory.CreateDirectory(sm);
                MakeShortcut(Path.Combine(sm, AppName + ".lnk"), exe);
                string un = Path.Combine(InstallDir, "uninstall.exe");
                try { File.Copy(Assembly.GetExecutingAssembly().Location, un, true); } catch { }
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
                        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\LanProxyShare"))
                    {
                        k.SetValue("DisplayName", AppName);
                        k.SetValue("UninstallString", "\"" + un + "\" /U");
                        k.SetValue("DisplayIcon", exe);
                        k.SetValue("InstallLocation", InstallDir);
                    }
                }
                catch { }
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        static bool ExtractPayload(string selfPath)
        {
            byte[] all = File.ReadAllBytes(selfPath);
            int pos = FindLastMagic(all);
            if (pos < 0) return false;
            int zipLen = BitConverter.ToInt32(all, pos + Magic.Length);
            int zipStart = pos + Magic.Length + 4;
            if (zipLen <= 0 || zipStart + zipLen > all.Length) return false;
            Directory.CreateDirectory(InstallDir);
            using (var ms = new MemoryStream(all, zipStart, zipLen))
            using (var za = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                foreach (var e in za.Entries)
                {
                    string dest = Path.Combine(InstallDir, e.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    e.ExtractToFile(dest, true);
                }
            }
            return true;
        }

        static int FindLastMagic(byte[] data)
        {
            for (int i = data.Length - Magic.Length - 4; i >= 0; i--)
            {
                bool ok = true;
                for (int j = 0; j < Magic.Length; j++) if (data[i + j] != Magic[j]) { ok = false; break; }
                if (ok) return i;
            }
            return -1;
        }

        static void MakeShortcut(string lnk, string target)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { InstallDir });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { AppName });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch { }
        }

        // 执行卸载（删快捷方式/注册表/目录），返回错误或 null
        public static string UninstallCore()
        {
            try
            {
                foreach (string n in new[] { AppName, "WarpShare" })
                    foreach (Process p in Process.GetProcessesByName(n))
                        try { p.Kill(); p.WaitForExit(2000); } catch { }
                try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk")); } catch { }
                try { Directory.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName), true); } catch { }
                try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\LanProxyShare", false); } catch { }
                string bat = Path.Combine(Path.GetTempPath(), "lps_un_" + Guid.NewGuid().ToString("N") + ".bat");
                File.WriteAllText(bat,
                    "@echo off\r\ntimeout /t 2 /nobreak >nul\r\nrmdir /s /q \"" + InstallDir + "\"\r\ndel /f /q \"" + bat + "\"\r\n");
                Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + bat + "\"") { UseShellExecute = false, CreateNoWindow = true });
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }

    // ===================== 安装界面 =====================
    class SetupForm : Form
    {
        Label lbl;
        Button btn, btn2;
        ProgressBar bar;

        public SetupForm()
        {
            Text = "局域网代理共享 安装程序";
            ClientSize = new Size(420, 220);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(14, 17, 24);
            ForeColor = Color.FromArgb(234, 238, 246);
            Font = new Font("Microsoft YaHei UI", 9f);
            try { Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { }

            Label title = new Label();
            title.Text = "局域网代理共享";
            title.Bounds = new Rectangle(24, 18, 372, 30);
            title.Font = new Font("Microsoft YaHei UI", 15, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(86, 168, 255);
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = "一键把本机代理共享到局域网（iOS / 其他设备）";
            sub.Bounds = new Rectangle(24, 50, 372, 20);
            sub.ForeColor = Color.FromArgb(140, 150, 168);
            Controls.Add(sub);

            Label path = new Label();
            path.Text = "安装位置：" + Program.InstallDir;
            path.Bounds = new Rectangle(24, 82, 372, 20);
            path.ForeColor = Color.FromArgb(120, 130, 148);
            path.Font = new Font("Consolas", 8.2f);
            Controls.Add(path);

            lbl = new Label();
            lbl.Bounds = new Rectangle(24, 112, 372, 40);
            lbl.ForeColor = Color.FromArgb(160, 170, 186);
            Controls.Add(lbl);

            bar = new ProgressBar();
            bar.Bounds = new Rectangle(24, 156, 372, 14);
            bar.Minimum = 0; bar.Maximum = 100;
            Controls.Add(bar);

            btn = new Button();
            btn.Bounds = new Rectangle(24, 180, 180, 36);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor = Color.FromArgb(58, 140, 235);
            btn.ForeColor = Color.White;
            btn.Font = new Font("Microsoft YaHei UI", 11, FontStyle.Bold);
            btn.Cursor = Cursors.Hand;
            Controls.Add(btn);

            btn2 = new Button();
            btn2.Text = "取消";
            btn2.Bounds = new Rectangle(216, 180, 180, 36);
            btn2.FlatStyle = FlatStyle.Flat;
            btn2.FlatAppearance.BorderSize = 0;
            btn2.BackColor = Color.FromArgb(40, 46, 58);
            btn2.ForeColor = Color.FromArgb(200, 210, 224);
            btn2.Click += (s, e) => Close();
            Controls.Add(btn2);

            // 已安装检测：显示卸载按钮，可直接卸载
            if (Program.IsInstalled())
            {
                lbl.Text = "检测到已安装该程序。\n点击「卸载」可移除，或关闭本窗口保留。";
                lbl.ForeColor = Color.FromArgb(240, 180, 90);
                bar.Value = 100;
                btn.Text = "卸载";
                btn.BackColor = Color.FromArgb(224, 76, 76);
                btn.Click += (s, e) =>
                {
                    btn.Enabled = false;
                    lbl.Text = "正在卸载…"; bar.Value = 50;
                    Application.DoEvents();
                    string err = Program.UninstallCore();
                    bar.Value = 100;
                    if (err == null)
                    {
                        lbl.Text = "卸载完成。";
                        lbl.ForeColor = Color.FromArgb(56, 205, 131);
                        btn.Text = "完成";
                        btn.BackColor = Color.FromArgb(58, 140, 235);
                        btn.Enabled = true;
                        btn.Click += (s2, e2) => Close();
                        btn2.Visible = false;
                    }
                    else
                    {
                        lbl.Text = "卸载失败：" + err;
                        lbl.ForeColor = Color.FromArgb(240, 92, 92);
                        btn.Enabled = true;
                    }
                };
                return;
            }

            lbl.Text = "点击「安装」开始";
            btn.Text = "安装";
            btn.Click += (s, e) =>
            {
                btn.Enabled = false;
                lbl.Text = "正在安装…"; bar.Value = 40;
                Application.DoEvents();
                string err;
                bool ok = Program.Install(out err);
                bar.Value = 100;
                if (ok)
                {
                    lbl.Text = "安装完成，已创建桌面快捷方式。";
                    lbl.ForeColor = Color.FromArgb(56, 205, 131);
                    btn.Text = "完成";
                    btn.Enabled = true;
                    btn.Click += (s2, e2) => Close();
                    btn2.Visible = false;
                }
                else
                {
                    lbl.Text = "安装失败：" + (err ?? "未知");
                    lbl.ForeColor = Color.FromArgb(240, 92, 92);
                    btn.Enabled = true;
                }
            };
        }
    }

    // ===================== 卸载界面 =====================
    class UninstallForm : Form
    {
        Label lbl;
        Button btn;
        ProgressBar bar;

        public UninstallForm()
        {
            Text = "局域网代理共享 卸载程序";
            ClientSize = new Size(420, 220);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(14, 17, 24);
            ForeColor = Color.FromArgb(234, 238, 246);
            Font = new Font("Microsoft YaHei UI", 9f);
            try { Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { }

            Label title = new Label();
            title.Text = "卸载局域网代理共享";
            title.Bounds = new Rectangle(24, 18, 372, 30);
            title.Font = new Font("Microsoft YaHei UI", 15, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(86, 168, 255);
            Controls.Add(title);

            lbl = new Label();
            lbl.Text = "点击「卸载」开始";
            lbl.Bounds = new Rectangle(24, 70, 372, 40);
            lbl.ForeColor = Color.FromArgb(160, 170, 186);
            Controls.Add(lbl);

            bar = new ProgressBar();
            bar.Bounds = new Rectangle(24, 124, 372, 14);
            bar.Minimum = 0; bar.Maximum = 100;
            Controls.Add(bar);

            btn = new Button();
            btn.Text = "卸载";
            btn.Bounds = new Rectangle(24, 160, 180, 36);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor = Color.FromArgb(224, 76, 76);
            btn.ForeColor = Color.White;
            btn.Font = new Font("Microsoft YaHei UI", 11, FontStyle.Bold);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) =>
            {
                btn.Enabled = false;
                lbl.Text = "正在卸载…"; bar.Value = 50;
                Application.DoEvents();
                string err = Program.UninstallCore();
                bar.Value = 100;
                if (err == null)
                {
                    lbl.Text = "卸载完成。";
                    lbl.ForeColor = Color.FromArgb(56, 205, 131);
                    btn.Text = "完成";
                    btn.BackColor = Color.FromArgb(58, 140, 235);
                    btn.Enabled = true;
                    btn.Click += (s2, e2) => Close();
                }
                else
                {
                    lbl.Text = "卸载失败：" + err;
                    lbl.ForeColor = Color.FromArgb(240, 92, 92);
                    btn.Enabled = true;
                }
            };
            Controls.Add(btn);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Bounds = new Rectangle(216, 160, 180, 36);
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderSize = 0;
            cancel.BackColor = Color.FromArgb(40, 46, 58);
            cancel.ForeColor = Color.FromArgb(200, 210, 224);
            cancel.Click += (s, e) => Close();
            Controls.Add(cancel);
        }
    }
}

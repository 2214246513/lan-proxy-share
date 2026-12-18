using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace WarpShare
{
    // 转发核心：0.0.0.0:LanPort -> 127.0.0.1:LocalPort (TCP透明中继，SOCKS5/HTTP通用)
    public class RelayEngine
    {
        TcpListener listener;
        Thread acceptThread;
        volatile bool running = false;
        public int LocalPort = 40000;
        public int LanPort = 0;   // 0=自动选空闲端口

        // 自动选一个不冲突的局域网端口（避开本地代理端口和系统常用端口）
        public static int PickFreeLanPort(int avoidPort)
        {
            TcpListener probe = null;
            // 从 18080 开始找空闲端口
            for (int p = 18080; p < 19000; p++)
            {
                if (p == avoidPort) continue;
                try
                {
                    probe = new TcpListener(IPAddress.Any, p);
                    probe.Start();
                    probe.Stop();
                    return p;
                }
                catch { }
            }
            return 18080;
        }
        public event Action<bool> StateChanged;

        public bool Running { get { return running; } }

        public bool Start(int localPort, int lanPort)
        {
            LocalPort = localPort;
            if (lanPort <= 0 || lanPort == localPort) lanPort = PickFreeLanPort(localPort);
            LanPort = lanPort;
            try
            {
                listener = new TcpListener(IPAddress.Any, LanPort);
                listener.Start();
                running = true;
                acceptThread = new Thread(AcceptLoop);
                acceptThread.IsBackground = true;
                acceptThread.Start();
                if (StateChanged != null) StateChanged(true);
                return true;
            }
            catch { running = false; return false; }
        }

        public void Stop()
        {
            running = false;
            try { listener.Stop(); } catch { }
            if (StateChanged != null) StateChanged(false);
        }

        void AcceptLoop()
        {
            while (running)
            {
                TcpClient client = null;
                try { client = listener.AcceptTcpClient(); }
                catch { break; }
                ThreadPool.QueueUserWorkItem(o => Relay(client));
            }
        }

        void Relay(TcpClient client)
        {
            TcpClient upstream = new TcpClient();
            try
            {
                if (!upstream.ConnectAsync("127.0.0.1", LocalPort).Wait(3000)) { client.Close(); return; }
                NetworkStream c = client.GetStream(), u = upstream.GetStream();
                ThreadPool.QueueUserWorkItem(o => Pump(c, u));
                Pump(u, c);
            }
            catch { }
            finally { try { client.Close(); } catch { } try { upstream.Close(); } catch { } }
        }

        void Pump(NetworkStream from, NetworkStream to)
        {
            byte[] buf = new byte[16384];
            try { int n; while ((n = from.Read(buf, 0, buf.Length)) > 0) { to.Write(buf, 0, n); to.Flush(); } }
            catch { }
        }

        // 自动探测本机所有监听端口中「可能是代理」的端口：
        // 进程名含 v2ray/xray/clash/sing-box/warp 等，或端口是常见代理端口。
        public static System.Collections.Generic.List<string> DetectProxies()
        {
            var result = new System.Collections.Generic.List<string>();
            try
            {
                string netstat = RunCmd("netstat", "-ano -p TCP");
                foreach (string line in netstat.Split('\n'))
                {
                    if (!line.Contains("LISTENING")) continue;
                    // 只看 127.0.0.1 或 0.0.0.0 监听
                    if (!line.Contains("127.0.0.1:") && !line.Contains("0.0.0.0:")) continue;
                    string[] parts = System.Text.RegularExpressions.Regex.Split(line.Trim(), @"\s+");
                    if (parts.Length < 5) continue;
                    string local = parts[1];
                    string pid = parts[4];
                    int colon = local.LastIndexOf(':');
                    if (colon < 0) continue;
                    int port;
                    if (!int.TryParse(local.Substring(colon + 1), out port)) continue;
                    string proc = PidName(pid);
                    string pl = proc.ToLower();
                    bool proxyProc = pl.Contains("v2ray") || pl.Contains("xray") || pl.Contains("clash") ||
                                     pl.Contains("sing") || pl.Contains("warp") || pl.Contains("shadowsocks") ||
                                     pl.Contains("ss") || pl.Contains("trojan") || pl.Contains("proxy") ||
                                     pl.Contains("mihomo") || pl.Contains("nameless") || pl.Contains("nekoray");
                    // 常见代理端口段：1080-1099, 7890-7899, 40000, 17890, 10808 等
                    bool proxyPort = (port >= 1080 && port <= 1099) || (port >= 7890 && port <= 7899) ||
                                     port == 40000 || port == 17890 || (port >= 10800 && port <= 10899) ||
                                     port == 8888 || port == 8118 || port == 2080 || port == 20171;
                    if (proxyProc || proxyPort)
                        result.Add(port + "  (" + (string.IsNullOrEmpty(proc) ? "本地代理" : proc) + ")");
                }
            }
            catch { }
            if (result.Count == 0) result.Add("未检测到（请先启动代理软件）");
            return result;
        }

        // 自动挑最佳代理端口：扫描所有本地监听端口，用 SOCKS5 握手识别真正的代理
        // 不依赖任何固定端口/进程名规则，任何软件任何端口都能识别
        public static int PickBestProxyPort()
        {
            try
            {
                string ns = RunCmd("netstat", "-ano -p TCP");
                var candidates = new System.Collections.Generic.List<int>();
                foreach (string line in ns.Split('\n'))
                {
                    if (!line.Contains("LISTENING")) continue;
                    if (!line.Contains("127.0.0.1:") && !line.Contains("0.0.0.0:")) continue;
                    string[] parts = System.Text.RegularExpressions.Regex.Split(line.Trim(), @"\s+");
                    if (parts.Length < 2) continue;
                    int colon = parts[1].LastIndexOf(':');
                    if (colon < 0) continue;
                    int p;
                    if (!int.TryParse(parts[1].Substring(colon + 1), out p)) continue;
                    if (p < 1024 || p > 65535) continue;       // 跳过系统低端口
                    if (candidates.Contains(p)) continue;
                    // 先对常见端口做 SOCKS5 探测，命中即返回（速度优先）
                    if ((p >= 1080 && p <= 1099) || (p >= 7890 && p <= 7899) ||
                        p == 40000 || p == 17890 || (p >= 17800 && p <= 17899) ||
                        (p >= 10800 && p <= 10899) || p == 8888 || p == 2080)
                    {
                        if (IsSocks5(p)) return p;
                    }
                    candidates.Add(p);
                }
                // 再对其余端口做 SOCKS5 探测
                foreach (int p in candidates)
                    if (IsSocks5(p)) return p;
            }
            catch { }
            return 0;
        }

        // SOCKS5 握手探测：发 05 01 00，期望应答 05 00 或 05 02
        static bool IsSocks5(int port)
        {
            TcpClient c = new TcpClient();
            try
            {
                if (!c.ConnectAsync("127.0.0.1", port).Wait(300)) return false;
                NetworkStream s = c.GetStream();
                s.ReadTimeout = 400;
                byte[] hello = { 0x05, 0x01, 0x00 };
                s.Write(hello, 0, hello.Length);
                s.Flush();
                byte[] resp = new byte[2];
                int n = s.Read(resp, 0, 2);
                return n >= 2 && resp[0] == 0x05 && (resp[1] == 0x00 || resp[1] == 0x02);
            }
            catch { return false; }
            finally { try { c.Close(); } catch { } }
        }

        static bool IsListening(string netstat, int port)
        {
            string tag = ":" + port + " ";
            foreach (string line in netstat.Split('\n'))
                if (line.Contains("LISTENING") && line.Contains(tag)) return true;
            return false;
        }

        static string RunCmd(string exe, string args)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(exe, args)
                { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                var p = System.Diagnostics.Process.Start(psi);
                string s = p.StandardOutput.ReadToEnd();
                p.WaitForExit(3000);
                return s;
            }
            catch { return ""; }
        }

        static string PidName(string pid)
        {
            try
            {
                int p;
                if (!int.TryParse(pid, out p)) return "";
                return System.Diagnostics.Process.GetProcessById(p).ProcessName;
            }
            catch { return ""; }
        }

        public static string GetLanIP()
        {
            try
            {
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up ||
                        ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork &&
                            !IPAddress.IsLoopback(ua.Address) && !ua.Address.ToString().StartsWith("169.254"))
                            return ua.Address.ToString();
                }
            }
            catch { }
            return "N/A";
        }
    }
}

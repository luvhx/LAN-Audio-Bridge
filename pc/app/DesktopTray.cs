using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using LanAudioBridge;

/// <summary>Windows tray and dedicated dashboard window for LAN Audio Bridge.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly string url;
    private readonly NotifyIcon icon;
    private readonly ContextMenuStrip menu;
    private readonly ToolStripMenuItem stateItem;
    private readonly ToolStripMenuItem toggleItem;
    private readonly System.Windows.Forms.Timer poll;
    private readonly EventWaitHandle showEvent;
    private readonly Control invoker;
    private System.Windows.Application wpfApp;
    private DashboardWindow dashboard;
    private bool senderRunning;
    private bool busy;
    private bool disposed;

    public TrayContext(string url, EventWaitHandle showEvent, bool silentStart)
    {
        this.url = url;
        this.showEvent = showEvent;
        Program.Log("托盘：初始化。");
        invoker = new Control();
        invoker.CreateControl();
        ManualResetEventSlim wpfReady = new ManualResetEventSlim(false);
        Thread wpfThread = new Thread(delegate()
        {
            try
            {
                wpfApp = new System.Windows.Application();
                wpfApp.ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
                wpfReady.Set();
                wpfApp.Run();
            }
            catch (Exception ex) { wpfReady.Set(); Program.Log("原生界面线程失败：" + ex); }
        });
        wpfThread.IsBackground = true;
        wpfThread.SetApartmentState(ApartmentState.STA);
        wpfThread.Name = "Native dashboard (WPF)";
        wpfThread.Start();
        wpfReady.Wait(3500);
        menu = new ContextMenuStrip();
        ToolStripMenuItem open = new ToolStripMenuItem("打开控制台");
        open.Font = new Font(open.Font, FontStyle.Bold);
        open.Click += delegate { ShowDashboard(); };
        stateItem = new ToolStripMenuItem("发送端：检查中…");
        stateItem.Enabled = false;
        toggleItem = new ToolStripMenuItem("开始发送");
        toggleItem.Click += delegate { ToggleSender(); };
        ToolStripMenuItem tone = new ToolStripMenuItem("播放测试音");
        tone.Click += delegate { PlayTone(); };
        ToolStripMenuItem refresh = new ToolStripMenuItem("刷新状态");
        refresh.Click += delegate { RefreshState(); };
        ToolStripMenuItem exit = new ToolStripMenuItem("退出 LAN Audio Bridge");
        exit.Click += delegate { ExitApplication(); };
        menu.Items.Add(open);
        menu.Items.Add(stateItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(toggleItem);
        menu.Items.Add(tone);
        menu.Items.Add(refresh);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exit);
        icon = new NotifyIcon();
        icon.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
            icon.Text = "LAN Audio Bridge：正在启动";
        icon.ContextMenuStrip = menu;
        icon.Visible = true;
        Program.Log("托盘：NotifyIcon 已显示。");
        icon.MouseClick += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) ShowDashboard();
        };
        poll = new System.Windows.Forms.Timer();
        poll.Interval = 3500;
        poll.Tick += delegate { RefreshState(); };
        poll.Start();
        Thread waiter = new Thread(delegate()
        {
            try
            {
                while (!disposed && showEvent.WaitOne()) ShowDashboard();
            }
            catch { }
        });
        waiter.IsBackground = true;
        waiter.Name = "Show dashboard signal";
        waiter.Start();
        RefreshState();
        Program.Log("托盘：初始化完成，发送状态=" + senderRunning);
        if (!silentStart) ShowDashboard();
        if (silentStart && icon.Visible)
            icon.ShowBalloonTip(1800, "LAN Audio Bridge", "服务正在后台运行，点击托盘图标打开控制台。", ToolTipIcon.Info);
    }

    private void ShowDashboard()
    {
        if (disposed) return;
        try
        {
            if (invoker.InvokeRequired) { invoker.BeginInvoke(new Action(ShowDashboard)); return; }
            if (wpfApp == null) { SetStateText("原生界面尚未就绪"); return; }
            wpfApp.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (dashboard == null)
                {
                    dashboard = new DashboardWindow(url);
                    dashboard.Closed += delegate { dashboard = null; };
                }
                if (dashboard.WindowState == System.Windows.WindowState.Minimized) dashboard.WindowState = System.Windows.WindowState.Normal;
                if (!dashboard.IsVisible) dashboard.Show();
                dashboard.Activate();
                dashboard.Focus();
            }));
        }
        catch (Exception ex) { SetStateText("窗口打开失败：" + ex.Message); Program.Log("托盘：窗口打开失败 " + ex); }
    }

    private string Request(string method, string path, string body, int timeout)
    {
        HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url.TrimEnd('/') + path);
        request.Method = method;
        request.Proxy = null;
        request.Timeout = timeout;
        request.ReadWriteTimeout = timeout;
        request.KeepAlive = false;
        if (body != null)
        {
            request.ContentType = "application/x-www-form-urlencoded";
            byte[] data = Encoding.UTF8.GetBytes(body);
            request.ContentLength = data.Length;
            using (Stream s = request.GetRequestStream()) s.Write(data, 0, data.Length);
        }
        using (WebResponse response = request.GetResponse())
        using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            return reader.ReadToEnd();
    }

    private void RefreshState()
    {
        if (disposed || busy) return;
        if (invoker.InvokeRequired) { invoker.BeginInvoke(new Action(RefreshState)); return; }
        try
        {
            string raw = Request("GET", "/api/state", null, 3000);
            bool running = raw.IndexOf("\"senderRunning\":true", StringComparison.Ordinal) >= 0;
            senderRunning = running;
            icon.Text = running ? "LAN Audio Bridge：正在发送" : "LAN Audio Bridge：服务在线";
            stateItem.Text = running ? "发送端：正在发送" : "发送端：已停止";
            toggleItem.Text = running ? "停止发送" : "开始发送";
            toggleItem.Enabled = true;
        }
        catch
        {
            icon.Text = "LAN Audio Bridge：连接中断";
            stateItem.Text = "服务未响应";
            toggleItem.Enabled = false;
        }
    }

    private void SetStateText(string text)
    {
        try
        {
            if (disposed || !icon.Visible) return;
            stateItem.Text = text.Length > 50 ? text.Substring(0, 50) : text;
        }
        catch { }
    }

    private void ToggleSender()
    {
        if (busy) return;
        busy = true;
        toggleItem.Enabled = false;
        stateItem.Text = senderRunning ? "正在停止发送…" : "正在启动发送…";
        Task.Run(delegate()
        {
            try
            {
                string path = senderRunning ? "/api/sender/stop" : "/api/sender/start";
                Request("POST", path, "", 16000);
            }
            catch { }
            finally { busy = false; RefreshState(); }
        });
    }

    private void PlayTone()
    {
        if (busy) return;
        Task.Run(delegate()
        {
            try { Request("POST", "/api/test-tone", "", 2000); }
            catch { }
        });
    }

    private void ExitApplication()
    {
        if (disposed) return;
        disposed = true;
        try { poll.Stop(); poll.Dispose(); } catch { }
        try { icon.Visible = false; icon.Dispose(); } catch { }
        try
        {
            if (wpfApp != null) wpfApp.Dispatcher.Invoke(new Action(delegate
            {
                if (dashboard != null) dashboard.Close();
                wpfApp.Shutdown();
            }));
        }
        catch { }
        try { Program.RequestExit(); } catch { }
        ExitThread();
    }
}

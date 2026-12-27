using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class InstallerEngine
{
    internal const string AppName = "LAN Audio Bridge";
    internal const string Version = "1.0.0";
    internal static string DefaultDestination
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName); }
    }

    private static void StopRunning()
    {
        for (int port = 17865; port < 17890; port++)
        {
            foreach (string path in new[] { "/api/sender/stop", "/api/shutdown" })
            {
                try
                {
                    HttpWebRequest r = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + path);
                    r.Method = "POST"; r.Proxy = null; r.Timeout = 500; r.ReadWriteTimeout = 500;
                    r.ContentLength = 0;
                    using (r.GetResponse()) { }
                }
                catch { }
            }
        }
        Thread.Sleep(700);
        foreach (string name in new[] { "LanAudioBridge", "LanAudioSender" })
        {
            foreach (Process p in Process.GetProcessesByName(name))
            { try { p.Kill(); } catch { } p.Dispose(); }
        }
        Thread.Sleep(450);
    }

    internal static void Install(string destination, bool desktopShortcut, Action<string> progress)
    {
        destination = Path.GetFullPath(destination);
        if (destination.Length < 8 || destination.IndexOf(':') != 1)
            throw new InvalidOperationException("安装目录无效。");
        progress("正在停止正在运行的服务…");
        StopRunning();
        string temp = Path.Combine(Path.GetTempPath(), "LANAudioBridgeSetup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            progress("正在解压程序文件…");
            using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            {
                if (resource == null) throw new InvalidOperationException("安装包载荷缺失。");
                string zipPath = Path.Combine(temp, "payload.zip");
                using (FileStream file = File.Create(zipPath)) resource.CopyTo(file);
                ZipFile.ExtractToDirectory(zipPath, Path.Combine(temp, "files"));
            }
            string source = Path.Combine(temp, "files");
            progress("正在安装到 " + destination + "…");
            Directory.CreateDirectory(destination);
            string sourceFull = Path.GetFullPath(source).TrimEnd('\\') + "\\";
            foreach (string srcName in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string rel = srcName.Substring(sourceFull.Length);
                bool preserve = rel.StartsWith("config\\", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("logs\\", StringComparison.OrdinalIgnoreCase);
                string dstName = Path.Combine(destination, rel);
                if (preserve && File.Exists(dstName)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dstName));
                File.Copy(srcName, dstName, true);
                if (dstName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || dstName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) { }
            }
            // Remove retired WPF/source files that older packages copied next to
            // the runtime. The portable/installed app only needs binaries and web assets.
            foreach (string obsolete in new[]
            {
                "app\\NativeDashboard.cs", "app\\DesktopTray.cs", "app\\LanAudioBridge.cs", "app\\MicReceiver.cs",
                "app\\app.js", "app\\index.html", "app\\styles.css",
                "sender\\LanAudioEndpoint.cs", "sender\\LanAudioSender.cs", "sender\\Link3ScreamSender.cs"
            })
            {
                string old = Path.Combine(destination, obsolete);
                if (File.Exists(old)) File.Delete(old);
            }
            Directory.CreateDirectory(Path.Combine(destination, "logs"));
            Directory.CreateDirectory(Path.Combine(destination, "config"));
            progress("正在创建快捷方式…");
            string exe = Path.Combine(destination, "app", "LanAudioBridge.exe");
            string wizard = Path.Combine(destination, "driver-wizard.exe");
            string runningSetup = Path.GetFullPath(Application.ExecutablePath);
            if (!runningSetup.Equals(Path.GetFullPath(wizard), StringComparison.OrdinalIgnoreCase))
                File.Copy(runningSetup, wizard, true);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            CreateShortcut(Path.Combine(programs, AppName + ".lnk"), exe, "", Path.Combine(destination, "app"), AppName);
            CreateShortcut(Path.Combine(programs, "虚拟声卡驱动向导.lnk"), wizard, "--driver-wizard", destination, "虚拟声卡驱动向导");
            if (desktopShortcut) CreateShortcut(Path.Combine(desktop, AppName + ".lnk"), exe, "", Path.Combine(destination, "app"), AppName);
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\LANAudioBridge"))
            {
                key.SetValue("DisplayName", AppName);
                key.SetValue("DisplayVersion", Version);
                key.SetValue("Publisher", "LAN Audio Bridge");
                key.SetValue("InstallLocation", destination);
                key.SetValue("DisplayIcon", exe + ",0");
                key.SetValue("UninstallString", "powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(destination, "uninstall.ps1") + "\"");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            progress("安装完成");
        }
        finally { try { Directory.Delete(temp, true); } catch { } }
    }

    private static void CreateShortcut(string path, string target, string arguments, string workDir, string description)
    {
        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
        dynamic shell = Activator.CreateInstance(shellType);
        dynamic link = shell.CreateShortcut(path);
        link.TargetPath = target;
        link.Arguments = arguments;
        link.WorkingDirectory = workDir;
        link.IconLocation = target + ",0";
        link.Description = description;
        link.Save();
    }
}

internal sealed class InstallerForm : Form
{
    private readonly TextBox destination;
    private readonly CheckBox desktop;
    private readonly CheckBox launch;
    private readonly CheckBox driverWizard;
    private readonly Label status;
    private readonly Button install;
    private readonly Button close;
    private string installedExe;
    private bool completed;

    internal InstallerForm()
    {
        Text = "LAN Audio Bridge 安装程序";
        ClientSize = new Size(610, 460);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = new Font("Microsoft YaHei UI", 9f);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        Panel header = new Panel { Dock = DockStyle.Top, Height = 112, BackColor = Color.FromArgb(18, 39, 78) };
        Label title = new Label { Text = "LAN Audio Bridge", ForeColor = Color.White, Font = new Font("Segoe UI", 22f, FontStyle.Bold), AutoSize = true, Location = new Point(30, 20), BackColor = Color.Transparent };
        Label subtitle = new Label { Text = "浏览器Web控制台 · 双向音频 · 虚拟声卡", ForeColor = Color.FromArgb(204, 224, 247), Font = new Font("Microsoft YaHei UI", 10f), AutoSize = true, Location = new Point(33, 70), BackColor = Color.Transparent };
        header.Controls.Add(title); header.Controls.Add(subtitle);
        Controls.Add(header);

        Label intro = new Label { Text = "安装Web控制台、托盘服务、音频发送和原版虚拟声卡安装包。", AutoSize = true, Location = new Point(34, 137), ForeColor = Color.FromArgb(51, 65, 85) };
        Label pathLabel = new Label { Text = "安装位置", AutoSize = true, Location = new Point(34, 174), ForeColor = Color.FromArgb(71, 85, 105) };
        destination = new TextBox { Text = InstallerEngine.DefaultDestination, Location = new Point(34, 197), Width = 448, Height = 28 };
        Button browse = new Button { Text = "浏览…", Location = new Point(492, 195), Size = new Size(82, 30) };
        browse.Click += delegate
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.SelectedPath = destination.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK) destination.Text = dlg.SelectedPath;
            }
        };
        desktop = new CheckBox { Text = "创建桌面快捷方式", Checked = true, AutoSize = true, Location = new Point(34, 244) };
        launch = new CheckBox { Text = "安装完成后启动 LAN Audio Bridge", Checked = true, AutoSize = true, Location = new Point(34, 274) };
        bool cableInstalled = DriverCheck.IsInstalled();
        driverWizard = new CheckBox
        {
            Text = cableInstalled ? "安装完成后打开虚拟声卡驱动向导（当前已安装）" : "安装完成后打开虚拟声卡驱动向导（推荐）",
            Checked = !cableInstalled,
            AutoSize = true,
            Location = new Point(34, 304)
        };
        status = new Label
        {
            Text = cableInstalled ? "已检测到 VB-Audio Virtual Cable。程序安装不需要管理员权限。" : "未检测到 VB-Audio Virtual Cable，可由向导启动原版驱动安装程序。",
            AutoSize = true,
            Location = new Point(34, 342),
            ForeColor = Color.FromArgb(71, 85, 105)
        };
        install = new Button { Text = "安装", Location = new Point(354, 404), Size = new Size(106, 36), BackColor = Color.FromArgb(37, 99, 235), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        install.FlatAppearance.BorderSize = 0;
        close = new Button { Text = "取消", Location = new Point(470, 404), Size = new Size(106, 36), DialogResult = DialogResult.Cancel };
        install.Click += delegate { StartInstall(); };
        Controls.Add(intro); Controls.Add(pathLabel); Controls.Add(destination); Controls.Add(browse);
        Controls.Add(desktop); Controls.Add(launch); Controls.Add(driverWizard); Controls.Add(status); Controls.Add(install); Controls.Add(close);
        AcceptButton = install; CancelButton = close;
    }

    private void StartInstall()
    {
        if (completed) { Finish(); return; }
        string dest = destination.Text.Trim();
        if (dest.Length == 0) { status.Text = "请选择安装位置。"; return; }
        install.Enabled = false; close.Enabled = false; destination.Enabled = false; desktop.Enabled = false; launch.Enabled = false; driverWizard.Enabled = false;
        install.BackColor = Color.FromArgb(100, 116, 139);
        status.Text = "正在准备安装…"; status.ForeColor = Color.FromArgb(37, 99, 235);
        bool desktopWanted = desktop.Checked;
        Task.Run(delegate
        {
            try
            {
                InstallerEngine.Install(dest, desktopWanted, delegate(string text) { BeginInvoke(new Action(delegate { status.Text = text; })); });
                installedExe = Path.Combine(Path.GetFullPath(dest), "app", "LanAudioBridge.exe");
                BeginInvoke(new Action(delegate
                {
                    completed = true;
                    status.Text = "安装完成。可以从桌面、开始菜单或系统托盘在浏览器打开Web控制台。"; status.ForeColor = Color.FromArgb(5, 150, 105);
                    install.Text = "完成"; install.BackColor = Color.FromArgb(5, 150, 105); install.Enabled = true;
                    close.Visible = false;
                }));
            }
            catch (Exception ex)
            {
                BeginInvoke(new Action(delegate
                {
                    status.Text = "安装失败：" + ex.Message; status.ForeColor = Color.FromArgb(220, 38, 38);
                    install.Enabled = true; close.Enabled = true; destination.Enabled = true; desktop.Enabled = true; launch.Enabled = true; driverWizard.Enabled = true;
                }));
            }
        });
    }

    private void Finish()
    {
        if (driverWizard.Checked && installedExe != null)
        {
            try
            {
                string destination = Path.GetDirectoryName(Path.GetDirectoryName(installedExe));
                string driverZip = Path.Combine(destination, "drivers", "VBCABLE_Driver_Pack43.zip");
                using (DriverWizardForm wizard = new DriverWizardForm(driverZip)) wizard.ShowDialog();
            }
            catch { }
        }
        if (launch.Checked && installedExe != null && File.Exists(installedExe))
        {
            try { Process.Start(new ProcessStartInfo(installedExe) { WorkingDirectory = Path.GetDirectoryName(installedExe) }); } catch { }
        }
        Close();
    }
}

internal static class InstallerProgram
{
    [STAThread]
    private static int Main(string[] args)
    {
        int wizardMode = Array.IndexOf(args, "--driver-wizard");
        if (wizardMode >= 0)
        {
            string driverZip = wizardMode + 1 < args.Length ? args[wizardMode + 1] : null;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new DriverWizardForm(driverZip));
            return 0;
        }
        bool silent = Array.IndexOf(args, "--silent") >= 0;
        if (silent)
        {
            try
            {
                string dest = InstallerEngine.DefaultDestination;
                InstallerEngine.Install(dest, true, delegate(string text) { });
                if (Array.IndexOf(args, "--no-launch") < 0)
                    Process.Start(new ProcessStartInfo(Path.Combine(dest, "app", "LanAudioBridge.exe")) { WorkingDirectory = Path.Combine(dest, "app") });
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "LanAudioBridgeSetup-error.txt"), ex.ToString());
                return 1;
            }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new InstallerForm());
        return 0;
    }
}

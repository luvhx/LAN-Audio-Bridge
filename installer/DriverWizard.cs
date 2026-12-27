using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class DriverCheck
{
    internal static bool IsInstalled()
    {
        try
        {
            using (RegistryKey render = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
            {
                if (render == null) return false;
                foreach (string id in render.GetSubKeyNames())
                {
                    using (RegistryKey props = render.OpenSubKey(id + @"\Properties"))
                    {
                        if (props == null) continue;
                        string name = Convert.ToString(props.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2"));
                        if (!string.IsNullOrEmpty(name) &&
                            (name.IndexOf("CABLE Input", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             name.IndexOf("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase) >= 0))
                            return true;
                    }
                }
            }
        }
        catch { }
        return false;
    }
}

internal sealed class DriverWizardForm : Form
{
    private readonly string zipPath;
    private readonly Label stepLabel;
    private readonly Label heading;
    private readonly Label detail;
    private readonly Button primary;
    private readonly Button check;
    private readonly Button back;
    private readonly Button close;
    private bool installed;
    private int step;

    internal DriverWizardForm(string driverZipPath)
    {
        zipPath = string.IsNullOrEmpty(driverZipPath)
            ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "drivers", "VBCABLE_Driver_Pack43.zip")
            : driverZipPath;
        installed = DriverCheck.IsInstalled();
        Text = "虚拟声卡驱动向导 - LAN Audio Bridge";
        ClientSize = new Size(660, 520);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = new Font("Microsoft YaHei UI", 9f);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        Panel header = new Panel { Dock = DockStyle.Top, Height = 104, BackColor = Color.FromArgb(18, 39, 78) };
        Label title = new Label { Text = "虚拟声卡驱动向导", ForeColor = Color.White, Font = new Font("Segoe UI", 21f, FontStyle.Bold), AutoSize = true, Location = new Point(28, 20), BackColor = Color.Transparent };
        Label sub = new Label { Text = "VB-CABLE · 原版驱动安装引导", ForeColor = Color.FromArgb(204, 224, 247), AutoSize = true, Location = new Point(31, 66), BackColor = Color.Transparent };
        header.Controls.Add(title); header.Controls.Add(sub); Controls.Add(header);

        stepLabel = new Label { AutoSize = true, Location = new Point(34, 128), ForeColor = Color.FromArgb(37, 99, 235), Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold) };
        heading = new Label { AutoSize = true, Location = new Point(34, 158), ForeColor = Color.FromArgb(15, 23, 42), Font = new Font("Microsoft YaHei UI", 17f, FontStyle.Bold) };
        detail = new Label { AutoSize = false, Location = new Point(36, 211), Size = new Size(588, 197), ForeColor = Color.FromArgb(51, 65, 85), Font = new Font("Microsoft YaHei UI", 9.5f), UseMnemonic = false };
        Controls.Add(stepLabel); Controls.Add(heading); Controls.Add(detail);

        check = new Button { Text = "重新检测", Location = new Point(34, 448), Size = new Size(118, 38), BackColor = Color.FromArgb(241, 245, 249), ForeColor = Color.FromArgb(30, 41, 59), FlatStyle = FlatStyle.Flat };
        check.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
        check.Click += delegate { installed = DriverCheck.IsInstalled(); if (installed) step = 0; RenderStep(); };
        back = new Button { Text = "上一步", Location = new Point(162, 448), Size = new Size(100, 38), BackColor = Color.White, ForeColor = Color.FromArgb(30, 41, 59), FlatStyle = FlatStyle.Flat };
        back.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
        back.Click += delegate { step = 0; installed = DriverCheck.IsInstalled(); RenderStep(); };
        primary = new Button { Location = new Point(338, 448), Size = new Size(198, 38), BackColor = Color.FromArgb(37, 99, 235), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        primary.FlatAppearance.BorderSize = 0;
        primary.Click += delegate
        {
            if (step == 0)
            {
                if (installed) { Close(); return; }
                step = 1; RenderStep();
            }
            else if (primary.Text == "重新检测")
            {
                installed = DriverCheck.IsInstalled();
                if (installed) step = 0;
                RenderStep();
            }
            else LaunchVendor();
        };
        close = new Button { Text = "关闭", Location = new Point(546, 448), Size = new Size(80, 38), BackColor = Color.White, ForeColor = Color.FromArgb(30, 41, 59), FlatStyle = FlatStyle.Flat };
        close.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
        close.Click += delegate { Close(); };
        Controls.Add(check); Controls.Add(back); Controls.Add(primary); Controls.Add(close);
        AcceptButton = primary;
        CancelButton = close;
        RenderStep();
    }

    private void RenderStep()
    {
        if (step == 0)
        {
            stepLabel.Text = "第 1 步 / 共 2 步 · 检查环境";
            back.Visible = false;
            check.Location = new Point(34, 448);
            if (installed)
            {
                heading.Text = "虚拟声卡已就绪";
                heading.ForeColor = Color.FromArgb(5, 150, 105);
                detail.Text = "已检测到 VB-Audio Virtual Cable。\r\n\r\nWindows 播放：CABLE Input\r\nWindows 录音：CABLE Output\r\n\r\n无需重复安装。若声音异常，可点击“重新检测”或在Windows声音设置中检查设备。";
                primary.Text = "完成";
            }
            else
            {
                heading.Text = "未检测到 VB-Audio Virtual Cable";
                heading.ForeColor = Color.FromArgb(180, 83, 9);
                detail.Text = "Windows→手机的回环音频和“手机当麦克风”都需要该虚拟声卡。\r\n\r\n点击“下一步”查看安装向导。安装驱动需要管理员权限，且可能需要重启Windows。";
                primary.Text = "下一步";
            }
        }
        else
        {
            stepLabel.Text = "第 2 步 / 共 2 步 · 安装原版驱动";
            heading.Text = "安装 VB-Audio Virtual Cable";
            heading.ForeColor = Color.FromArgb(15, 23, 42);
            detail.Text = "此处附带VB-Cable原作者提供的未修改安装包。\r\n\r\n1. 点击“打开VB-CABLE安装程序”。\r\n2. Windows将请求管理员权限，由原版安装程序完成驱动安装。\r\n3. 安装结束后回到本向导，点击“重新检测”。\r\n4. 建议重启Windows使虚拟声卡稳定可用。\r\n\r\n来源：www.vb-cable.com · VB-CABLE is donationware.\r\n原包按原样分发；驱动由原版安装程序安装。";
            back.Visible = true;
            primary.Text = "打开VB-CABLE安装程序";
        }
    }

    private void LaunchVendor()
    {
        try
        {
            if (!File.Exists(zipPath))
                throw new FileNotFoundException("未找到随附的VB-CABLE原版安装包。", zipPath);
            string folder = Path.Combine(Path.GetDirectoryName(zipPath), "VBCABLE_Driver_Pack43");
            string setupName = Environment.Is64BitOperatingSystem ? "VBCABLE_Setup_x64.exe" : "VBCABLE_Setup.exe";
            string setup = Path.Combine(folder, setupName);
            if (!File.Exists(setup))
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                ZipFile.ExtractToDirectory(zipPath, folder);
            }
            if (!File.Exists(setup)) throw new FileNotFoundException("原版安装程序中缺少 " + setupName, setup);
            Process.Start(new ProcessStartInfo(setup)
            {
                WorkingDirectory = folder,
                UseShellExecute = true,
                Verb = "runas"
            });
            heading.Text = "原版安装程序已启动";
            heading.ForeColor = Color.FromArgb(37, 99, 235);
            detail.Text = "请在VB-CABLE原版窗口中完成安装。\r\n\r\n完成后返回本窗口，点击“重新检测”。\r\n如驱动要求重启，请先保存其他工作再重启Windows。";
            primary.Text = "重新检测";
        }
        catch (Win32Exception ex)
        {
            if (ex.NativeErrorCode == 1223) return;
            MessageBox.Show(this, "无法启动原版安装程序：\r\n" + ex.Message, "虚拟声卡驱动向导", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法准备原版安装程序：\r\n" + ex.Message, "虚拟声卡驱动向导", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace LanAudioBridge
{
    /// <summary>Native WPF dashboard. No embedded browser or external UI process.</summary>
    public sealed class DashboardWindow : Window
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private readonly string baseUrl;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly DispatcherTimer poll;
        private bool polling;
        private bool busy;
        private Dictionary<string, object> state;
        private TextBlock ActionStatus, DefaultOutputText, LatencyFramesText, PhoneHead, PhoneHint, SenderBadgeText, HeaderTitle;
        private TextBlock PhDelay, PhErrors, PhFormat, PhInserted, PhLatency, PhMode, PhPid, PhState, PhStatsAge, PhUnderruns, PhUsb, PhWake;
        private Button BtnAdvanced, BtnApplyForce, BtnApplyLatency, BtnAutoForce, BtnBackendAlsa, BtnBackendAndroid, BtnCable, BtnDiscover, BtnLocal, BtnRefresh, BtnSave, BtnToggle, BtnTone;
        private Button Preset50, Preset100, Preset200, Preset300, Preset500, Preset1000;
        private Button TransportStable, TransportLow, TransportHiFi;
        private TextBlock TransportPresetText;
        private Button TabConsole, TabAdvanced, TabLogs;
        private Button CardSender, CardPhone;
        private TextBox CaptureBufferBox, DestBox, EndpointBox, ForceChannels, ForceDevice, ForceRate, LatencyBox, LogView, PortBox;
        private ComboBox DeviceCombo, ForceFormat;
        private CheckBox AutoStartCheck, PolicyMax;
        private StackPanel AdvancedPanel;
        private Grid Page;
        private StackPanel CardSwitchPanel;
        private string narrowCard = "sender";
        private Grid LogsPage;
        private Border AdvancedPage;
        private Border PhoneCard, PhonePanel, SenderBadgeBorder, SenderCard;
        private Ellipse PhoneDot;
        private Ellipse SenderBadgeDot;
        private Grid ResponsiveGrid;
        private UniformGrid StatusGrid;
        private ScrollViewer RootScroll;
        private readonly Dictionary<string, TextBlock> metrics = new Dictionary<string, TextBlock>();
        private Button[] presets;
        private string transportChoice = "";
        private TextBox UniIpBox, UniPortBox, UniBufferBox;
        private ComboBox UniDeviceCombo;
        private CheckBox UniAutoStartCheck;
        private Button BtnUniDiscover, BtnUniSave, BtnUniToggle, BtnUniTone, BtnUniCable, BtnUniLocal, BtnUniMic;
        private TextBlock UniStatusTitle, UniLinkSummary, UniTelemetry, UniDiscoveryStatus, UniDefaultOutput, UniLatencyValue, UniLatencyFramesText, UniMicStatus, UniMicDevice;
        private StackPanel UniDiscoveryPanel, UnifiedPanel, HeaderPanel;
        private Popup UniDiscoveryPopup;
        private Border advancedBackdrop;
        private int targetWpx, targetHpx;

        public DashboardWindow(string url)
        {
            baseUrl = url.TrimEnd('/');
            InitializeComponent();
            Loaded += delegate
            {
                Program.Log("原生界面已加载：" + ActualWidth + "×" + ActualHeight + " DIP, Left=" + Left + ", Top=" + Top + ", screen=" +
                    System.Windows.Forms.Screen.PrimaryScreen.WorkingArea + ", wpfWork=" + SystemParameters.WorkArea);
                ApplyResponsive(ActualWidth);
                WireEvents();
                Refresh();
            };
            SizeChanged += delegate(object sender, SizeChangedEventArgs e) { ApplyResponsive(e.NewSize.Width); };
            poll = new DispatcherTimer(DispatcherPriority.Background);
            poll.Interval = TimeSpan.FromSeconds(2.2);
            poll.Tick += delegate { Refresh(); };
            poll.Start();
            Closed += delegate { poll.Stop(); };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    // Windows 11 native shell rounding and light caption theme.
                    int rounded = 2;
                    DwmSetWindowAttribute(hwnd, 33, ref rounded, 4);
                    int dark = 0;
                    DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
                }
                double scale = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
                if (scale <= 0) scale = 1;
                Width = targetWpx / scale;
                Height = targetHpx / scale;
                Left = Math.Max(0, (System.Windows.Forms.Screen.PrimaryScreen.WorkingArea.Width - targetWpx) / 2.0) / scale;
                Top = Math.Max(0, (System.Windows.Forms.Screen.PrimaryScreen.WorkingArea.Height - targetHpx) / 2.0) / scale;
            }
            catch (Exception ex) { Program.Log("原生界面DPI适配失败：" + ex.Message); }
        }

        private void InitializeComponent()
        {
            Window parsed = (Window)System.Windows.Markup.XamlReader.Parse(Xaml);
            Content = parsed.Content;
            Resources = parsed.Resources;
            // XamlReader has no generated fields; bind the names from its NameScope.
            foreach (FieldInfo field in GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if (field.FieldType == typeof(bool) || field.FieldType == typeof(string)) continue;
                object named = parsed.FindName(field.Name);
                if (named != null && field.FieldType.IsInstanceOfType(named)) field.SetValue(this, named);
            }
            Title = "LAN Audio Bridge";
            MinWidth = 920;
            MinHeight = 760;
            // WPF Window size is DIP while SystemParameters.WorkArea on some
            // mixed-DPI desktops is already virtualized. Use the primary
            // screen's reported working pixels and its DPI explicitly.
            System.Drawing.Rectangle pixels = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            float dpiScale;
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) dpiScale = g.DpiX / 96f;
            if (dpiScale <= 0f) dpiScale = 1f;
            int wpx = Math.Max((int)(MinWidth * dpiScale), Math.Min(1800, pixels.Width - 32));
            int hpx = Math.Max((int)(MinHeight * dpiScale), Math.Min(1012, pixels.Height - 8));
            targetWpx = wpx; targetHpx = hpx;
            Width = MinWidth; Height = MinHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Background = new SolidColorBrush(Color.FromRgb(243, 243, 243));
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            try { Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location).Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()); } catch { }
            metrics["PhPid"] = PhPid; metrics["PhUsb"] = PhUsb; metrics["PhFormat"] = PhFormat; metrics["PhMode"] = PhMode;
            metrics["PhState"] = PhState; metrics["PhLatency"] = PhLatency; metrics["PhWake"] = PhWake; metrics["PhErrors"] = PhErrors;
            metrics["PhDelay"] = PhDelay; metrics["PhUnderruns"] = PhUnderruns; metrics["PhInserted"] = PhInserted; metrics["PhStatsAge"] = PhStatsAge;
            presets = new[] { Preset50, Preset100, Preset200, Preset300, Preset500, Preset1000 };
        }

        private T Find<T>(string name) where T : class { return FindName(name) as T; }

        private void WireEvents()
        {
            UniDiscoveryPopup.PlacementTarget = BtnUniDiscover;
            BtnUniDiscover.Click += delegate { DiscoverForSelection(); };
            BtnUniSave.Click += delegate { SaveUnified(); };
            UniAutoStartCheck.Click += delegate { SaveAutoStart(); };
            BtnUniMic.Click += delegate { ToggleMic(); };
            BtnUniToggle.Click += delegate { ToggleUnified(); };
            BtnUniTone.Click += delegate { RunAction("正在播放测试音…", delegate { return Request("POST", "/api/test-tone", ""); }, "正在通过 Windows 默认输出播放测试音"); };
            BtnUniCable.Click += delegate { SwitchOutput("cable"); };
            BtnUniLocal.Click += delegate { SwitchOutput("realtek"); };
            UniIpBox.TextChanged += delegate { if (UniIpBox.IsKeyboardFocusWithin) UniDiscoveryPopup.IsOpen = false; };
            BtnSave.Click += delegate { SaveWindows(); };
            BtnToggle.Click += delegate
            {
                bool running = state != null && Bool(Nested(state, "runtime"), "senderRunning");
                if (running) RunAction("正在停止发送…", delegate { return Request("POST", "/api/sender/stop", ""); }, "发送端已停止");
                else SaveWindows();
            };
            BtnTone.Click += delegate
            {
                RunAction("正在播放测试音…", delegate { return Request("POST", "/api/test-tone", ""); }, "正在通过 Windows 默认输出播放测试音");
                BtnTone.Content = "▸ 正在播放…";
                var reset = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
                reset.Tick += delegate { reset.Stop(); BtnTone.Content = "▸ 播放测试音"; };
                reset.Start();
            };
            BtnCable.Click += delegate { SwitchOutput("cable"); };
            BtnLocal.Click += delegate { SwitchOutput("realtek"); };
            BtnDiscover.Click += delegate { Discover(); };
            BtnRefresh.Click += delegate { RefreshPhone(true); };
            BtnApplyLatency.Click += delegate { ApplyLatency(); };
            BtnApplyForce.Click += delegate { ApplyOutput(false); };
            BtnAutoForce.Click += delegate
            {
                PolicyMax.IsChecked = false;
                ForceDevice.Text = ""; ForceFormat.SelectedIndex = 0; ForceRate.Text = ""; ForceChannels.Text = "";
                ApplyOutput(false);
            };
            BtnBackendAndroid.Click += delegate { SelectBackend("android"); };
            BtnBackendAlsa.Click += delegate { SelectBackend("alsa"); };
            TabConsole.Click += delegate { ShowPage("console"); };
            TabAdvanced.Click += delegate { ShowPage("advanced"); };
            TabLogs.Click += delegate { ShowPage("logs"); };
            CardSender.Click += delegate { narrowCard = "sender"; ApplyResponsive(ActualWidth); };
            CardPhone.Click += delegate { narrowCard = "phone"; ApplyResponsive(ActualWidth); };
            foreach (Button b in presets) b.Click += delegate(object s, RoutedEventArgs e)
            {
                LatencyBox.Text = Convert.ToString(((Button)s).Tag);
                UpdateLatencyFrames();
            };
            TransportStable.Click += delegate { ApplyTransportPreset("stable"); };
            TransportLow.Click += delegate { ApplyTransportPreset("low"); };
            TransportHiFi.Click += delegate { ApplyTransportPreset("hifi"); };
            LatencyBox.TextChanged += delegate { UpdateLatencyFrames(); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) Close();
            };
        }

        private void ShowPage(string page)
        {
            Page.Visibility = page == "console" ? Visibility.Visible : Visibility.Collapsed;
            AdvancedPage.Visibility = page == "advanced" ? Visibility.Visible : Visibility.Collapsed;
            LogsPage.Visibility = page == "logs" ? Visibility.Visible : Visibility.Collapsed;
            HeaderTitle.Text = page == "logs" ? "运行日志" : page == "advanced" ? "高级设置" : "状态与发送";
            TabConsole.Style = (Style)FindResource(page == "console" ? "NavTabActive" : "NavTab");
            TabAdvanced.Style = (Style)FindResource(page == "advanced" ? "NavTabActive" : "NavTab");
            TabLogs.Style = (Style)FindResource(page == "logs" ? "NavTabActive" : "NavTab");
            CardSwitchPanel.Visibility = Visibility.Collapsed;
            if (page == "logs") Dispatcher.BeginInvoke(new Action(delegate { LogView.ScrollToEnd(); }));
        }

        private string Request(string method, string path, string body)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(baseUrl + path);
            req.Method = method; req.Proxy = null; req.Timeout = 18000; req.ReadWriteTimeout = 18000;
            req.KeepAlive = false;
            if (body != null)
            {
                req.ContentType = "application/x-www-form-urlencoded";
                byte[] data = Encoding.UTF8.GetBytes(body);
                req.ContentLength = data.Length;
                using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            }
            using (WebResponse response = req.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        private static string Enc(string text) { return Uri.EscapeDataString(text ?? ""); }

        private void Refresh()
        {
            if (polling || busy) return;
            polling = true;
            Task.Run(delegate
            {
                try
                {
                    Dictionary<string, object> st = (Dictionary<string, object>)json.DeserializeObject(Request("GET", "/api/state", null));
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        polling = false;
                        try { ApplyState(st); }
                        catch (Exception ex) { SetAction("界面更新失败：" + ex.Message, true); Program.Log("原生界面更新异常：" + ex); }
                    }));
                }
                catch (Exception ex) { Dispatcher.BeginInvoke(new Action(delegate { polling = false; SetAction("后台连接失败：" + ex.Message, true); })); }
            });
        }

        private void RefreshPhone(bool announce)
        {
            string endpoint = EndpointBox.Text.Trim();
            RunAction("正在读取设备状态…", delegate
            {
                string raw = Request("GET", "/api/phone/status?endpoint=" + Enc(endpoint), null);
                Dictionary<string, object> reply = (Dictionary<string, object>)json.DeserializeObject(raw);
                Dictionary<string, object> status = Dict(reply, "status");
                if (status == null) throw new Exception(Str(reply, "error", "设备无响应"));
                Dispatcher.BeginInvoke(new Action(delegate { ApplyPhone(status); }));
                return raw;
            }, announce ? "设备状态已刷新" : "");
        }

        private void RunAction(string label, Func<string> work, string success)
        {
            if (busy) return;
            busy = true; SetAction(label, false); SetButtonsEnabled(false);
            Task.Run(delegate
            {
                try
                {
                    string raw = work();
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        busy = false; SetButtonsEnabled(true);
                        if (!string.IsNullOrEmpty(success)) SetAction(success, false);
                        if (!string.IsNullOrEmpty(raw)) TryApply(raw);
                        Refresh();
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { busy = false; SetButtonsEnabled(true); SetAction(ShortError(ex), true); }));
                }
            });
        }

        private static string ShortError(Exception ex)
        {
            WebException we = ex as WebException;
            if (we != null && we.Response != null)
            {
                try
                {
                    using (StreamReader r = new StreamReader(we.Response.GetResponseStream(), Encoding.UTF8))
                    {
                        Dictionary<string, object> error = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(r.ReadToEnd());
                        return Str(error, "error", "请求失败");
                    }
                }
                catch { }
            }
            return ex.Message;
        }

        private void TryApply(string raw)
        {
            try
            {
                Dictionary<string, object> obj = (Dictionary<string, object>)json.DeserializeObject(raw);
                if (obj.ContainsKey("ok") && !Bool(obj, "ok"))
                {
                    SetAction(Str(obj, "error", "操作失败"), true);
                    return;
                }
                if (obj.ContainsKey("phone") && obj["phone"] is Dictionary<string, object>) { ApplyState(obj); return; }
                if (obj.ContainsKey("status") && obj["status"] is Dictionary<string, object>)
                {
                    ApplyPhone(Dict(obj, "status"));
                    if (!Bool(obj, "ok")) SetAction(Str(obj, "error", "操作失败"), true);
                    return;
                }
                if (obj.ContainsKey("runtime")) ApplyState(obj);
            }
            catch { }
        }

        private void SetButtonsEnabled(bool enabled)
        {
            foreach (Button b in new[] { BtnSave, BtnToggle, BtnTone, BtnCable, BtnLocal, BtnDiscover, BtnRefresh, BtnApplyLatency, BtnApplyForce, BtnAutoForce, BtnBackendAndroid, BtnBackendAlsa, BtnUniDiscover, BtnUniSave, BtnUniToggle, BtnUniTone, BtnUniCable, BtnUniLocal, BtnUniMic })
                if (b != null) b.IsEnabled = enabled;
            if (UniAutoStartCheck != null) UniAutoStartCheck.IsEnabled = enabled;
        }

        private void SetAction(string text, bool error)
        {
            ActionStatus.Text = text ?? "";
            ActionStatus.Foreground = Brush(error ? "#C42B1C" : "#616161");
        }

        private static Dictionary<string, object> Dict(Dictionary<string, object> source, string key)
        {
            if (source == null) return null;
            object value;
            return source.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }
        private static Dictionary<string, object> Nested(Dictionary<string, object> source, string key) { return Dict(source, key); }
        private static string Str(Dictionary<string, object> source, string key, string fallback)
        {
            object v; if (source == null || !source.TryGetValue(key, out v) || v == null) return fallback;
            return Convert.ToString(v);
        }
        private static bool Bool(Dictionary<string, object> source, string key)
        {
            object v; if (source == null || !source.TryGetValue(key, out v) || v == null) return false;
            try { return Convert.ToBoolean(v); } catch { return false; }
        }
        private static int Int(Dictionary<string, object> source, string key, int fallback)
        {
            object v; if (source == null || !source.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt32(v); } catch { return fallback; }
        }
        private static long Long(Dictionary<string, object> source, string key, long fallback)
        {
            object v; if (source == null || !source.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt64(v); } catch { return fallback; }
        }
        private static SolidColorBrush Brush(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        private void ApplyState(Dictionary<string, object> st)
        {
            if (st == null) return;
            state = st;
            Dictionary<string, object> cfg = Dict(st, "config"), rt = Dict(st, "runtime");
            if (cfg != null)
            {
                if (!DestBox.IsKeyboardFocusWithin) DestBox.Text = Str(cfg, "destination", "");
                if (!PortBox.IsKeyboardFocusWithin) PortBox.Text = Str(cfg, "port", "4010");
                if (!CaptureBufferBox.IsKeyboardFocusWithin) CaptureBufferBox.Text = Str(cfg, "captureBufferMs", "20");
                if (!EndpointBox.IsKeyboardFocusWithin) EndpointBox.Text = Str(cfg, "controlEndpoint", "");
                AutoStartCheck.IsChecked = Bool(cfg, "autoStart");
                string capture = Str(cfg, "captureDevice", "");
                if (!DeviceCombo.IsKeyboardFocusWithin && !DeviceCombo.IsDropDownOpen)
                {
                    DeviceCombo.Items.Clear();
                    object[] devices = st.ContainsKey("devices") ? st["devices"] as object[] : null;
                    if (devices != null) foreach (object d in devices) DeviceCombo.Items.Add(Convert.ToString(d));
                    if (DeviceCombo.Items.Count == 0 && capture.Length > 0) DeviceCombo.Items.Add(capture);
                    object selected = null;
                    foreach (object item in DeviceCombo.Items)
                    {
                        string value = Convert.ToString(item);
                        if (value == capture || value.StartsWith(capture + " (", StringComparison.OrdinalIgnoreCase)) { selected = item; break; }
                    }
                    DeviceCombo.SelectedItem = selected;
                }
            }
            if (rt != null)
            {
                bool sending = Bool(rt, "senderRunning");
                SenderBadgeText.Text = sending ? "正在发送" : "已停止";
                SenderBadgeBorder.Background = Brush(sending ? "#DFF6DD" : "#F0F0F0");
                SenderBadgeText.Foreground = Brush(sending ? "#0F7B0F" : "#424242");
                SenderBadgeDot.Fill = Brush(sending ? "#0F7B0F" : "#757575");
                BtnToggle.Content = sending ? "停止发送" : "开始发送";
                DefaultOutputText.Text = Str(rt, "defaultOutput", "未检测到默认输出");
            }
            Dictionary<string, object> phone = Dict(st, "phone");
            if (phone != null && phone.Count > 0) ApplyPhone(phone);
            else ApplyPhone(new Dictionary<string, object> { { "ok", false }, { "error", "后台暂时无法读取设备状态，请检查网络后点“刷新”。" } });
            Dictionary<string, object> logs = Dict(st, "logs");
            if (logs != null)
            {
                StringBuilder b = new StringBuilder();
                object[] actions = logs.ContainsKey("actions") ? logs["actions"] as object[] : null;
                object[] sender = logs.ContainsKey("sender") ? logs["sender"] as object[] : null;
                if (actions != null) foreach (object line in actions) b.AppendLine(Convert.ToString(line));
                if (sender != null && sender.Length > 0)
                {
                    b.AppendLine("──── 发送端日志 ────");
                    foreach (object line in sender) b.AppendLine(Convert.ToString(line));
                }
                if (LogView.Text != b.ToString()) LogView.Text = b.ToString();
                if (LogView.Text.Length > 0) LogView.ScrollToEnd();
            }
            ApplyUnifiedState(st);
        }

        private void ApplyUnifiedState(Dictionary<string, object> st)
        {
            if (st == null) return;
            Dictionary<string, object> cfg = Dict(st, "config"), rt = Dict(st, "runtime"), phone = Dict(st, "phone");
            Dictionary<string, object> mic = Dict(st, "mic");
            if (mic != null && BtnUniMic != null)
            {
                bool micEnabled = Bool(mic, "enabled");
                string micState = Str(mic, "state", "off");
                string micError = Str(mic, "error", "");
                string micText;
                string micColor;
                if (!micEnabled) { micText = "未开启"; micColor = "#616161"; }
                else if (micError.Length > 0) { micText = micError; micColor = "#C42B1C"; }
                else if (micState == "receiving") { micText = "正在接收 · 48 kHz · 单声道"; micColor = "#0F7B0F"; }
                else if (micState == "connected") { micText = "已连接，等待音频"; micColor = "#8A5700"; }
                else { micText = "等待手机连接"; micColor = "#8A5700"; }
                BtnUniMic.Content = micEnabled ? "停止麦克风" : "开启麦克风";
                UniMicStatus.Text = micText;
                UniMicStatus.Foreground = Brush(micColor);
                string micDevice = Str(mic, "microphone", "");
                UniMicDevice.Text = "虚拟麦克风：" + (micDevice.Length > 0 ? micDevice : "—");
            }
            if (cfg != null)
            {
                if (!UniIpBox.IsKeyboardFocusWithin) UniIpBox.Text = Str(cfg, "destination", "");
                if (!UniPortBox.IsKeyboardFocusWithin) UniPortBox.Text = Str(cfg, "port", "4010");
                if (!UniBufferBox.IsKeyboardFocusWithin) UniBufferBox.Text = Str(cfg, "captureBufferMs", "20");
                if (rt != null) UniAutoStartCheck.IsChecked = Bool(rt, "autoStartEnabled");
                string capture = Str(cfg, "captureDevice", "");
                if (!UniDeviceCombo.IsKeyboardFocusWithin && !UniDeviceCombo.IsDropDownOpen)
                {
                    UniDeviceCombo.Items.Clear();
                    object[] devices = st.ContainsKey("devices") ? st["devices"] as object[] : null;
                    if (devices != null) foreach (object d in devices) UniDeviceCombo.Items.Add(Convert.ToString(d));
                    if (UniDeviceCombo.Items.Count == 0 && capture.Length > 0) UniDeviceCombo.Items.Add(capture);
                    foreach (object item in UniDeviceCombo.Items)
                    {
                        string value = Convert.ToString(item);
                        if (value == capture || value.StartsWith(capture + " (", StringComparison.OrdinalIgnoreCase)) { UniDeviceCombo.SelectedItem = item; break; }
                    }
                }
            }
            if (rt != null)
            {
                bool sending = Bool(rt, "senderRunning");
                BtnUniToggle.Content = sending ? "停止发送" : "开始发送";
                string endpointRate = Str(rt, "endpointRate", "0");
                UniDefaultOutput.Text = Str(rt, "defaultOutput", "未检测到默认输出");
                string wire = cfg == null ? "" : Str(cfg, "wireFormat", "");
                string cap = cfg == null ? "" : Str(cfg, "captureBufferMs", "");
                string bitrate = wire == "opus" && cfg != null ? " " + Str(cfg, "opusBitrateKbps", "128") + "kbps" : "";
                UniStatusTitle.Text = (sending ? "正在发送" : "已停止") + (wire.Length > 0 ? "，" + wire.ToUpperInvariant() + bitrate : "") + (cap.Length > 0 ? "，采集 " + cap + "ms" : "") + (endpointRate != "0" && endpointRate.Length > 0 ? "，端点 " + endpointRate + " Hz" : "");
                UniStatusTitle.Foreground = Brush(sending ? "#0F7B0F" : "#424242");
            }
            if (phone == null || !Bool(phone, "ok"))
            {
                UniLinkSummary.Text = "接收端未连接";
                UniLinkSummary.Foreground = Brush("#8A5700");
                UniTelemetry.Text = phone == null ? "等待读取手机接收端状态。" : Str(phone, "error", "请确认手机App正在运行并与电脑处于同一局域网。");
                UniLatencyValue.Text = "—";
                UniLatencyFramesText.Text = "";
                return;
            }
            int currentLatency = Int(phone, "latency_ms", Int(phone, "preferred_receiver_latency_ms", 200));
            if (currentLatency > 0)
            {
                UniLatencyValue.Text = currentLatency + " ms";
                int frames = Int(phone, "buffer_frames", 0);
            UniLatencyFramesText.Text = frames > 0 ? "目标分配约 " + frames + " 帧" : "";
            }
            bool present = Bool(phone, "pcm_present"), run = Bool(phone, "receiver_running");
            string backend = Str(phone, "active_backend", Str(phone, "backend", ""));
            string route = Str(phone, "preferred_route", "");
            bool rootMode = backend == "alsa" || backend == "root_alsa" || Str(phone, "engine_mode", "") == "root_alsa" || route == "alsa";
            UniLinkSummary.Text = run ? (present ? "USB DAC 已连接" : "未检测到 USB DAC") : "接收端未运行";
            UniLinkSummary.Foreground = Brush(present && run ? "#0F7B0F" : "#8A5700");
            string pcm = Str(phone, "pcm_state", "—");
            string fmt = Str(phone, "pcm_format", "—");
            bool audioActive = pcm == "RUNNING";
            string activeWire = Str(phone, "wire_format", "");
            string preferredWire = Str(phone, "preferred_wire_format", "");
            string expectedWire = rootMode ? "s32" : (preferredWire.Length > 0 ? preferredWire : activeWire);
            string formatLine = audioActive
                ? "编码 " + expectedWire.ToUpperInvariant() + (expectedWire == "opus" ? " 48 kHz" : "") + " · 输出 " + fmt + " / " + Str(phone, "pcm_rate", "—") + " Hz / " + Str(phone, "pcm_channels", "—") + "声道"
                : "编码 " + (expectedWire.Length > 0 ? expectedWire.ToUpperInvariant() : "—") + (expectedWire == "opus" ? " 48 kHz" : "") + " · 等待音频流";
            bool stats = Bool(phone, "has_android_stats");
            int underruns = stats ? Int(phone, "underruns", 0) : 0;
            int errorCount = Int(phone, "log_errors", 0);
            UniTelemetry.Text = "PID " + Str(phone, "receiver_pid", "—") + " · " + backend + " · " + pcm + "\n" +
                formatLine +
                (underruns > 0 ? " · 欠载 " + underruns : "") +
                (errorCount > 0 ? " · 错误 " + errorCount : "");
        }

        private static readonly Dictionary<string, string> ModeNames = new Dictionary<string, string>
        {
            {"android","系统原生"},{"direct","ALSA 直通"},{"compat_plug","ALSA 兼容"},{"manual","手动设备"},{"forced","强制参数"},{"max","上限模式"}
        };

        private void ApplyPhone(Dictionary<string, object> s)
        {
            if (s == null) return;
            bool ok = Bool(s, "ok");
            if (!ok)
            {
                PhoneHead.Text = "设备未响应";
                PhoneHead.Foreground = Brush("#8A5700");
                PhoneDot.Fill = Brush("#9D5D00");
                PhonePanel.Background = Brush("#FFF7E0");
                PhonePanel.BorderBrush = Brush("#F5E7BD");
                PhoneHint.Text = Str(s, "error", "请确认手机模块正在运行，并与电脑处于同一局域网。");
                BtnApplyLatency.IsEnabled = false;
                return;
            }
            BtnApplyLatency.IsEnabled = true;
            PhoneHead.Foreground = Brush("#0F7B0F"); PhoneDot.Fill = Brush("#0F7B0F");
            PhonePanel.Background = Brush("#FAFAFA"); PhonePanel.BorderBrush = Brush("#E5E5E5");
            bool running = Bool(s, "receiver_running");
            PhoneHead.Text = running ? "接收端运行中，PID " + Str(s, "receiver_pid", "0") : "设备在线，接收端未运行";
            SetMetric("PhPid", running ? "PID " + Str(s, "receiver_pid", "0") : "未运行", running ? "#0F7B0F" : "#C42B1C");
            bool present = Bool(s, "pcm_present");
            SetMetric("PhUsb", present ? ("USB DAC，卡 " + Str(s, "pcm_card", "?")) : "未检测到", present ? "#0F7B0F" : "#C42B1C");
            string format = Str(s, "pcm_format", "");
            SetMetric("PhFormat", format.Length > 0 ? format + "，" + Str(s, "pcm_rate", "0") + " Hz，" + Str(s, "pcm_channels", "0") + " 声道" : "等待音频数据", null);
            string mode = Str(s, "output_mode", "");
            string modeName; ModeNames.TryGetValue(mode ?? "", out modeName);
            string device = mode == "android" ? "" : "，root ALSA helper";
            SetMetric("PhMode", modeName != null ? modeName + device : (mode ?? "—"), (mode == "android" || mode == "direct") ? "#0F7B0F" : "#8A5700");
            string pcmState = Str(s, "pcm_state", "");
            string stateName = pcmState == "RUNNING" ? "RUNNING，正在播放" : pcmState == "PREPARED" ? "就绪，等待音频" : pcmState == "XRUN" ? "欠载 / 已排空" : (pcmState.Length > 0 ? pcmState : "—");
            SetMetric("PhState", stateName, pcmState == "RUNNING" ? "#0F7B0F" : null);
            SetMetric("PhLatency", Str(s, "latency_ms", "—") + " ms，" + Str(s, "buffer_frames", "—") + " 帧", null);
            bool wake = Bool(s, "wakelock"); SetMetric("PhWake", wake ? "已持有" : "未持有", wake ? "#0F7B0F" : "#8A5700");
            SetMetric("PhErrors", s.ContainsKey("log_errors") ? Str(s, "log_errors", "0") + " 行" : "—", null);
            long delay = Long(s, "delay_frames", 0); SetMetric("PhDelay", delay > 0 ? Math.Round(delay / 48.0) + " ms" : "—", null);
            bool stats = Bool(s, "has_android_stats");
            long under = Long(s, "underruns", 0);
            SetMetric("PhUnderruns", stats ? under + " 次" : "—", stats ? (under > 0 ? "#C42B1C" : "#0F7B0F") : null);
            SetMetric("PhInserted", stats ? Str(s, "inserted_frames", "0") + " 帧" : "—", null);
            SetMetric("PhStatsAge", stats ? Math.Round(Long(s, "receiver_elapsed_ms", 0) / 1000.0) + " 秒" : "—", null);
            string hint = mode == "android" ? "由手机系统路由到 USB 音频，优先保证稳定。"
                : mode == "direct" ? "ALSA 原生输出，不经过格式转换。"
                : mode == "compat_plug" ? "由 ALSA 自动适配设备支持的格式。"
                : mode == "max" ? "按设备标称上限输出；升采样不会增加音质。"
                : mode == "forced" ? "使用自定义的 ALSA 输出参数。" : "使用手动指定的输出设备。";
            PhoneHint.Text = (running ? "" : "接收端尚未运行，正在自动重试。") + hint + (present ? "" : " 请检查 USB 连接。");
            BtnBackendAndroid.Style = (Style)FindResource(mode == "android" || Str(s, "backend", "") == "android" ? "Primary" : "Secondary");
            BtnBackendAlsa.Style = (Style)FindResource(Str(s, "backend", "") == "alsa" ? "Primary" : "Secondary");
            if (!LatencyBox.IsKeyboardFocusWithin && Int(s, "latency_ms", 0) > 0) { LatencyBox.Text = Str(s, "latency_ms", "300"); UpdateLatencyFrames(); }
            if (!ForceDevice.IsKeyboardFocusWithin) ForceDevice.Text = mode == "forced" ? Str(s, "force_device", "auto") : "";
            string ff = Str(s, "force_format", "auto"); foreach (ComboBoxItem it in ForceFormat.Items) if (Convert.ToString(it.Content) == ff) ForceFormat.SelectedItem = it;
            if (!ForceRate.IsKeyboardFocusWithin) ForceRate.Text = Int(s, "force_rate", 0) > 0 ? Str(s, "force_rate", "") : "";
            if (!ForceChannels.IsKeyboardFocusWithin) ForceChannels.Text = Int(s, "force_channels", 0) > 0 ? Str(s, "force_channels", "") : "";
            PolicyMax.IsChecked = Str(s, "policy", "source") == "max";
        }

        private void SetMetric(string id, string text, string color)
        {
            TextBlock block; if (!metrics.TryGetValue(id, out block) || block == null) return;
            block.Text = text ?? "—";
            block.Foreground = Brush(color ?? "#1C1C1C");
            block.FontWeight = color != null ? FontWeights.SemiBold : FontWeights.Medium;
        }

        private void ApplyTransportPreset(string preset)
        {
            if (preset == "low")
            {
                transportChoice = "opus"; CaptureBufferBox.Text = "10"; LatencyBox.Text = "200";
                TransportPresetText.Text = "低延迟：Opus 128k，采集 10ms，接收 200ms。需要较稳 WiFi。";
            }
            else if (preset == "hifi")
            {
                transportChoice = "float32"; CaptureBufferBox.Text = "20"; LatencyBox.Text = "500";
                TransportPresetText.Text = "高保真：FLOAT32 原生浮点，采集 20ms，接收 500ms。需要稳定 WiFi/有线。";
            }
            else
            {
                transportChoice = "opus"; CaptureBufferBox.Text = "20"; LatencyBox.Text = "500";
                TransportPresetText.Text = "稳定推荐：Opus 128k + FEC，采集 20ms，接收 500ms。";
            }
            UpdateTransportPresetVisual();
            UpdateLatencyFrames();
        }

        private void UpdateTransportPresetVisual()
        {
            string wire = transportChoice;
            if (string.IsNullOrEmpty(wire) && state != null) wire = Str(Dict(state, "config"), "wireFormat", "");
            bool hifi = wire == "float32";
            bool low = wire == "opus" && LatencyBox != null && LatencyBox.Text.Trim() == "200";
            bool stable = !hifi && !low;
            TransportStable.Style = (Style)FindResource(stable ? "PresetActive" : "Preset");
            TransportLow.Style = (Style)FindResource(low ? "PresetActive" : "Preset");
            TransportHiFi.Style = (Style)FindResource(hifi ? "PresetActive" : "Preset");
            if (TransportPresetText != null && string.IsNullOrEmpty(transportChoice) && !string.IsNullOrEmpty(wire))
                TransportPresetText.Text = "当前配置：" + wire.ToUpperInvariant() + "，采集 " + CaptureBufferBox.Text + "ms，接收 " + LatencyBox.Text + "ms";
        }

        private void UpdateLatencyFrames()
        {
            double ms; double.TryParse(LatencyBox.Text, out ms);
            int rate = 48000;
            Dictionary<string, object> phone = state == null ? null : Dict(state, "phone");
            if (phone != null && Int(phone, "pcm_rate", 0) > 0) rate = Int(phone, "pcm_rate", 48000);
            LatencyFramesText.Text = ms >= 50 ? "≈ " + Math.Round(ms * rate / 1000.0) + " 帧" : "—";
            foreach (Button b in presets)
            {
                bool active = Convert.ToString(b.Tag) == LatencyBox.Text.Trim();
                b.Style = (Style)FindResource(active ? "PresetActive" : "Preset");
            }
            UpdateTransportPresetVisual();
        }

        private void SaveWindows()
        {
            if (string.IsNullOrEmpty(transportChoice) && state != null)
                transportChoice = Str(Dict(state, "config"), "wireFormat", "opus");
            string body = "destination=" + Enc(DestBox.Text.Trim()) + "&port=" + Enc(PortBox.Text.Trim()) +
                "&captureDevice=" + Enc(Convert.ToString(DeviceCombo.SelectedItem ?? "")) +
                "&captureBufferMs=" + Enc(CaptureBufferBox.Text.Trim()) + "&receiverLatencyMs=" + Enc(LatencyBox.Text.Trim()) +
                "&controlEndpoint=" + Enc(EndpointBox.Text.Trim()) + "&autoStart=" + (AutoStartCheck.IsChecked == true ? "1" : "0") +
                "&wireFormat=" + Enc(transportChoice);
            RunAction("正在保存并应用…", delegate { return Request("POST", "/api/windows/save", body); }, "设置已应用");
        }

        private void SaveUnified()
        {
            string ip = UniIpBox.Text.Trim();
            int udpPort;
            if (!int.TryParse(UniPortBox.Text.Trim(), out udpPort) || udpPort < 1 || udpPort > 65535) { SetAction("UDP端口必须是1–65535", true); return; }
            if (string.IsNullOrEmpty(ip)) { SetAction("请输入手机接收端IP", true); return; }
            Dictionary<string, object> cfg = state == null ? null : Dict(state, "config");
            string receiverLatency = cfg == null ? "500" : Str(cfg, "receiverLatencyMs", "500");
            string wire = cfg == null ? "opus" : Str(cfg, "wireFormat", "opus");
            string body = "destination=" + Enc(ip) + "&port=" + Enc(udpPort.ToString()) +
                "&captureDevice=" + Enc(Convert.ToString(UniDeviceCombo.SelectedItem ?? "")) +
                "&captureBufferMs=" + Enc(UniBufferBox.Text.Trim()) + "&receiverLatencyMs=" + Enc(receiverLatency) +
                "&controlEndpoint=" + Enc(ip + ":4011") + "&autoStart=" + (UniAutoStartCheck.IsChecked == true ? "1" : "0") +
                "&wireFormat=" + Enc(wire);
            RunAction("正在保存并应用…", delegate { return Request("POST", "/api/windows/save", body); }, "配置已应用");
        }

        private void ToggleUnified()
        {
            bool running = state != null && Bool(Nested(state, "runtime"), "senderRunning");
            if (running) RunAction("正在停止发送…", delegate { return Request("POST", "/api/sender/stop", ""); }, "已停止发送");
            else
            {
                Dictionary<string, object> mic = state == null ? null : Dict(state, "mic");
                if (mic != null && Bool(mic, "enabled")) { SetAction("请先停止手机麦克风", true); return; }
                SaveUnified();
            }
        }

        private void SaveAutoStart()
        {
            bool enabled = UniAutoStartCheck.IsChecked == true;
            RunAction(enabled ? "正在开启开机自启…" : "正在关闭开机自启…",
                delegate { return Request("POST", "/api/windows/autostart", "enabled=" + (enabled ? "1" : "0")); },
                enabled ? "开机自启已开启" : "开机自启已关闭");
        }

        private void ToggleMic()
        {
            Dictionary<string, object> mic = state == null ? null : Dict(state, "mic");
            bool enabled = mic != null && Bool(mic, "enabled");
            RunAction(enabled ? "正在停止手机麦克风…" : "正在开启手机麦克风…",
                delegate { return Request("POST", enabled ? "/api/mic/stop" : "/api/mic/start", ""); },
                enabled ? "手机麦克风已停止" : "手机麦克风已开启");
        }

        private void DiscoverForSelection()
        {
            UniDiscoveryPopup.IsOpen = false;
            UniDiscoveryPanel.Children.Clear();
            UniDiscoveryStatus.Text = "正在搜索局域网接收端…";
            RunAction("正在搜索局域网接收端…", delegate
            {
                string raw = Request("POST", "/api/discover/list", "");
                Dictionary<string, object> reply = (Dictionary<string, object>)json.DeserializeObject(raw);
                Dispatcher.BeginInvoke(new Action(delegate { PopulateDiscovery(reply); }));
                return "";
            }, "");
        }

        private void PopulateDiscovery(Dictionary<string, object> reply)
        {
            if (busy) { busy = false; SetButtonsEnabled(true); }
            UniDiscoveryPanel.Children.Clear();
            object[] devices = reply != null && reply.ContainsKey("devices") ? reply["devices"] as object[] : null;
            int count = devices == null ? 0 : devices.Length;
                UniDiscoveryStatus.Text = count == 0 ? Str(reply, "message", "未发现接收端") : "发现 " + count + " 台设备：";
            if (count == 0) { UniDiscoveryPopup.IsOpen = false; return; }
            foreach (object o in devices)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                string endpoint = Str(d, "endpoint", "");
                Button b = new Button();
                b.Content = Str(d, "name", "接收端") + "\n" + Str(d, "detail", endpoint) + (Bool(d, "saved") ? " ，当前目标" : "");
                b.Style = (Style)FindResource(Bool(d, "saved") ? "Primary" : "Secondary");
                b.Height = 54; b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(12, 5, 12, 5);
                b.Margin = new Thickness(0, 0, 0, 6); b.Tag = endpoint;
                b.Click += delegate(object sender, RoutedEventArgs e) { SelectDiscovered(Convert.ToString(((Button)sender).Tag)); };
                UniDiscoveryPanel.Children.Add(b);
            }
            UniDiscoveryPopup.IsOpen = true;
        }

        private void SelectDiscovered(string endpoint)
        {
            string body = "endpoint=" + Enc(endpoint);
            RunAction("正在切换到所选设备…", delegate { return Request("POST", "/api/discover/select", body); }, "已切换目标：" + endpoint);
            UniDiscoveryPopup.IsOpen = false;
        }

        private void Discover()
        {
            RunAction("正在发送局域网发现广播…", delegate
            {
                string raw = Request("POST", "/api/discover", "");
                Dictionary<string, object> r = (Dictionary<string, object>)json.DeserializeObject(raw);
                if (!Bool(r, "discovered")) throw new Exception(Str(r, "message", "未发现兼容设备"));
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    DestBox.Text = Str(r, "phoneIp", "");
                    EndpointBox.Text = Str(r, "controlEndpoint", "");
                    SetAction("发现 " + EndpointBox.Text, false);
                }));
                return raw;
            }, "");
        }

        private void ApplyLatency()
        {
            int ms;
            if (!int.TryParse(LatencyBox.Text.Trim(), out ms) || ms < 50 || ms > 1000) { SetAction("请输入 50–1000 ms", true); return; }
            string body = "endpoint=" + Enc(EndpointBox.Text.Trim()) + "&latencyMs=" + ms;
            RunAction("正在应用缓冲设置…", delegate { return Request("POST", "/api/phone/latency", body); }, "接收缓冲已设为 " + ms + " ms");
        }

        private void SelectBackend(string backend)
        {
            string body = OutputForm(backend);
            RunAction(backend == "android" ? "正在切换到系统原生输出…" : "正在切换到 ALSA 直通…",
                delegate { return Request("POST", "/api/phone/output", body); }, "已切换到" + (backend == "android" ? "系统原生输出" : " ALSA 直通"));
        }

        private string OutputForm(string backend)
        {
            string b = "endpoint=" + Enc(EndpointBox.Text.Trim()) + "&device=" + Enc(string.IsNullOrWhiteSpace(ForceDevice.Text) ? "auto" : ForceDevice.Text.Trim()) +
                "&format=" + Enc(SelectedFormat()) + "&rate=" + Enc(string.IsNullOrWhiteSpace(ForceRate.Text) ? "auto" : ForceRate.Text.Trim()) +
                "&channels=" + Enc(string.IsNullOrWhiteSpace(ForceChannels.Text) ? "auto" : ForceChannels.Text.Trim()) + "&policy=" + (PolicyMax.IsChecked == true ? "max" : "source");
            if (backend != null) b += "&backend=" + Enc(backend);
            return b;
        }

        private string SelectedFormat()
        {
            ComboBoxItem item = ForceFormat.SelectedItem as ComboBoxItem;
            return item == null ? "auto" : Convert.ToString(item.Content);
        }

        private void ApplyOutput(bool resetAuto)
        {
            if (resetAuto) { ForceDevice.Text = ""; ForceFormat.SelectedIndex = 0; ForceRate.Text = ""; ForceChannels.Text = ""; PolicyMax.IsChecked = false; }
            RunAction("正在写入输出参数并重启接收端…", delegate { return Request("POST", "/api/phone/output", OutputForm(null)); }, "输出参数已应用");
        }

        private void SwitchOutput(string mode)
        {
            RunAction(mode == "cable" ? "正在切换到虚拟声卡并开始发送…" : "正在恢复本机扬声器…",
                delegate { return Request("POST", "/api/output/switch", "mode=" + mode); }, mode == "cable" ? "默认输出已切到虚拟声卡" : "已恢复本机扬声器");
        }

        // WinForms uses Form.SelectedItem only on ComboBox; these helpers cast explicitly.
        private static string SelectedText(Control c)
        {
            ComboBox cb = c as ComboBox; if (cb == null) return "";
            return cb.SelectedItem == null ? "" : Convert.ToString(cb.SelectedItem);
        }

        private void ApplyResponsive(double width)
        {
            double contentWidth = Math.Min(900, Math.Max(620, width - 232 - 56));
            if (UnifiedPanel != null) UnifiedPanel.Width = contentWidth;
            if (HeaderPanel != null) HeaderPanel.Width = contentWidth;
            if (ResponsiveGrid == null) return;
            // Keep both sender and receiver cards visible at the default
            // 960-DIP window on a 150% DPI display; allow switching below it.
            bool wide = width >= 930;
            ResponsiveGrid.ColumnDefinitions.Clear();
            if (wide)
            {
                ResponsiveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                ResponsiveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                ResponsiveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                ResponsiveGrid.RowDefinitions.Clear();
                ResponsiveGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetColumn(SenderCard, 0); Grid.SetColumn(PhoneCard, 2);
                Grid.SetRow(SenderCard, 0); Grid.SetRow(PhoneCard, 0);
                PhoneCard.Margin = new Thickness(0);
                SenderCard.Visibility = Visibility.Visible;
                PhoneCard.Visibility = Visibility.Visible;
                CardSwitchPanel.Visibility = Visibility.Collapsed;
                StatusGrid.Columns = 3;
                Page.Margin = new Thickness(28, 10, 28, 12);
            }
            else
            {
                ResponsiveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                ResponsiveGrid.RowDefinitions.Clear();
                ResponsiveGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetColumn(SenderCard, 0); Grid.SetColumn(PhoneCard, 0);
                Grid.SetRow(SenderCard, 0); Grid.SetRow(PhoneCard, 0);
                PhoneCard.Margin = new Thickness(0);
                bool phone = narrowCard == "phone";
                SenderCard.Visibility = phone ? Visibility.Collapsed : Visibility.Visible;
                PhoneCard.Visibility = phone ? Visibility.Visible : Visibility.Collapsed;
                CardSwitchPanel.Visibility = Visibility.Visible;
                CardSender.Style = (Style)FindResource(phone ? "NavTab" : "NavTabActive");
                CardPhone.Style = (Style)FindResource(phone ? "NavTabActive" : "NavTab");
                StatusGrid.Columns = width < 680 ? 2 : 4;
                double edge = width < 940 ? 16 : 22;
                Page.Margin = new Thickness(edge, 10, edge, 12);
            }
        }

        private const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Window.Resources>
    <Style TargetType='TextBlock'><Setter Property='TextWrapping' Value='Wrap'/><Setter Property='VerticalAlignment' Value='Center'/></Style>
    <Style x:Key='Label' TargetType='TextBlock'><Setter Property='FontSize' Value='12.5'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Foreground' Value='#424242'/><Setter Property='Margin' Value='0,0,0,6'/></Style>
    <Style x:Key='Input' TargetType='TextBox'>
      <Setter Property='Background' Value='#FFFFFF'/><Setter Property='Foreground' Value='#1C1C1C'/><Setter Property='BorderBrush' Value='#CCCCCC'/><Setter Property='BorderThickness' Value='1'/>
      <Setter Property='FontSize' Value='14'/><Setter Property='Padding' Value='10,6'/><Setter Property='MinHeight' Value='36'/><Setter Property='VerticalContentAlignment' Value='Center'/><Setter Property='CaretBrush' Value='#0067C0'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><Border x:Name='Bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='4' Padding='{TemplateBinding Padding}'><ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Border><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Bd' Property='BorderBrush' Value='#0067C0'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.55'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='LogBox' TargetType='TextBox' BasedOn='{StaticResource Input}'><Setter Property='Background' Value='#0C0C0C'/><Setter Property='Foreground' Value='#CCCCCC'/><Setter Property='BorderThickness' Value='0'/><Setter Property='FontFamily' Value='Consolas'/><Setter Property='FontSize' Value='12'/><Setter Property='Padding' Value='16'/><Setter Property='IsReadOnly' Value='True'/><Setter Property='TextWrapping' Value='Wrap'/><Setter Property='VerticalContentAlignment' Value='Top'/><Setter Property='VerticalScrollBarVisibility' Value='Auto'/><Setter Property='Height' Value='174'/></Style>
    <Style x:Key='BaseBtn' TargetType='Button'><Setter Property='FontFamily' Value='Segoe UI Variable Text, Segoe UI'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='FontSize' Value='14'/><Setter Property='Height' Value='32'/><Setter Property='Padding' Value='14,0'/><Setter Property='Cursor' Value='Hand'/><Setter Property='BorderThickness' Value='1'/><Setter Property='BorderBrush' Value='Transparent'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='Bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='4' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Opacity' Value='.86'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='Bd' Property='Opacity' Value='.72'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='Bd' Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    <Style x:Key='Primary' TargetType='Button' BasedOn='{StaticResource BaseBtn}'><Setter Property='Background' Value='#0067C0'/><Setter Property='Foreground' Value='White'/></Style>
    <Style x:Key='Secondary' TargetType='Button' BasedOn='{StaticResource BaseBtn}'><Setter Property='Background' Value='#F3F3F3'/><Setter Property='Foreground' Value='#303030'/><Setter Property='BorderBrush' Value='#D2D2D2'/></Style>
    <Style x:Key='Accent' TargetType='Button' BasedOn='{StaticResource BaseBtn}'><Setter Property='Background' Value='#0067C0'/><Setter Property='Foreground' Value='White'/></Style>
    <Style x:Key='Preset' TargetType='Button' BasedOn='{StaticResource BaseBtn}'><Setter Property='Background' Value='#F3F3F3'/><Setter Property='Foreground' Value='#303030'/><Setter Property='BorderBrush' Value='#D2D2D2'/><Setter Property='Height' Value='32'/><Setter Property='FontSize' Value='12.5'/><Setter Property='FontWeight' Value='Normal'/><Setter Property='Padding' Value='4,0'/></Style>
    <Style x:Key='PresetActive' TargetType='Button' BasedOn='{StaticResource Preset}'><Setter Property='Background' Value='#0067C0'/><Setter Property='BorderBrush' Value='#0067C0'/><Setter Property='Foreground' Value='White'/></Style>
    <Style x:Key='Switch' TargetType='CheckBox'><Setter Property='Foreground' Value='#242424'/><Setter Property='FontSize' Value='12.5'/><Setter Property='VerticalAlignment' Value='Center'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><StackPanel Orientation='Horizontal' VerticalAlignment='Center'><Border x:Name='Track' Width='40' Height='20' CornerRadius='10' Background='#CCCCCC'><Ellipse x:Name='Knob' Width='12' Height='12' Fill='White' HorizontalAlignment='Left' Margin='4,0,0,0'/></Border><ContentPresenter Margin='9,0,0,0' VerticalAlignment='Center'/></StackPanel><ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='Track' Property='Background' Value='#0067C0'/><Setter TargetName='Knob' Property='HorizontalAlignment' Value='Right'/><Setter TargetName='Knob' Property='Margin' Value='0,0,4,0'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    <Style x:Key='Combo' TargetType='ComboBox'>
      <Setter Property='Foreground' Value='#1C1C1C'/><Setter Property='FontSize' Value='14'/><Setter Property='MinHeight' Value='36'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
        <ToggleButton x:Name='ToggleButton' Background='Transparent' BorderThickness='0' Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
          <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border x:Name='Bd' Background='#FFFFFF' BorderBrush='#CCCCCC' BorderThickness='1' CornerRadius='4'><Grid><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='36'/></Grid.ColumnDefinitions><Path Grid.Column='1' Data='M 0,0 L 5,6 L 10,0' Stroke='#0067C0' StrokeThickness='1.8' StrokeStartLineCap='Round' StrokeEndLineCap='Round' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='BorderBrush' Value='#005A9E'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template>
        </ToggleButton>
        <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='14,0,36,0' VerticalAlignment='Center'/>
        <Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' PopupAnimation='Fade' Focusable='False'>
          <Border Background='#F9F9F9' BorderBrush='#CCCCCC' BorderThickness='1' CornerRadius='4' Margin='0,4,0,0' Padding='5' MinWidth='{Binding PlacementTarget.ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='260'>
            <ScrollViewer VerticalScrollBarVisibility='Auto'><ItemsPresenter/></ScrollViewer>
          </Border>
        </Popup>
      </Grid><ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.55'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
      <Setter Property='ItemContainerStyle'><Setter.Value><Style TargetType='ComboBoxItem'><Setter Property='Foreground' Value='#1C1C1C'/><Setter Property='Padding' Value='10,8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Border x:Name='B' Background='Transparent' CornerRadius='4' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='B' Property='Background' Value='#F0F0F0'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='B' Property='Background' Value='#E5E5E5'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style></Setter.Value></Setter>
    </Style>
    <Style x:Key='MetricLabel' TargetType='TextBlock'><Setter Property='FontSize' Value='11'/><Setter Property='Foreground' Value='#616161'/><Setter Property='Margin' Value='0,0,0,2'/></Style>
    <Style x:Key='MetricValue' TargetType='TextBlock'><Setter Property='FontSize' Value='13'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Foreground' Value='#1C1C1C'/><Setter Property='TextTrimming' Value='CharacterEllipsis'/></Style>
    <Style x:Key='CardTitle' TargetType='TextBlock'><Setter Property='FontSize' Value='20'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Foreground' Value='#1C1C1C'/><Setter Property='Margin' Value='0,0,0,4'/></Style>
    <Style x:Key='CardSub' TargetType='TextBlock'><Setter Property='FontSize' Value='12'/><Setter Property='Foreground' Value='#616161'/></Style>
    <Style x:Key='Hint' TargetType='TextBlock'><Setter Property='FontSize' Value='11.5'/><Setter Property='Foreground' Value='#616161'/><Setter Property='Margin' Value='0,8,0,0'/></Style>
    <Style x:Key='Card' TargetType='Border'><Setter Property='Background' Value='#FCFCFC'/><Setter Property='BorderBrush' Value='#E5E5E5'/><Setter Property='BorderThickness' Value='1'/><Setter Property='CornerRadius' Value='8'/><Setter Property='Padding' Value='20,16'/></Style>
    <Style x:Key='NavTab' TargetType='Button'><Setter Property='Foreground' Value='#1C1C1C'/><Setter Property='Background' Value='Transparent'/><Setter Property='FontFamily' Value='Segoe UI Variable Text, Segoe UI'/><Setter Property='FontSize' Value='14'/><Setter Property='Height' Value='42'/><Setter Property='Padding' Value='14,0'/><Setter Property='Cursor' Value='Hand'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Grid><Border x:Name='Bg' Background='{TemplateBinding Background}' CornerRadius='4'/><Border x:Name='Rail' Width='3' Height='18' CornerRadius='1.5' Background='#0067C0' HorizontalAlignment='Left' VerticalAlignment='Center' Visibility='Hidden'/><ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Left' VerticalAlignment='Center'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bg' Property='Background' Value='#F0F0F0'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='Bg' Property='Background' Value='#E5E5E5'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    <Style x:Key='NavTabActive' TargetType='Button' BasedOn='{StaticResource NavTab}'><Setter Property='Foreground' Value='#0067C0'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Background' Value='#F0F0F0'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Grid><Border x:Name='Bg' Background='{TemplateBinding Background}' CornerRadius='4'/><Border x:Name='Rail' Width='3' Height='18' CornerRadius='1.5' Background='#0067C0' HorizontalAlignment='Left' VerticalAlignment='Center'/><ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Left' VerticalAlignment='Center'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bg' Property='Background' Value='#EAEAEA'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='Bg' Property='Background' Value='#E0E0E0'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
  </Window.Resources>
  <Grid x:Name='RootFrame' Background='#F3F3F3'>
    <Grid.ColumnDefinitions><ColumnDefinition Width='232'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
    <Border Grid.Column='0' Background='#F9F9F9' BorderBrush='#E5E5E5' BorderThickness='0,0,1,0'><Grid Margin='12,22,12,16'>
      <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='*'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
      <StackPanel Grid.Row='0' Margin='8,0,8,28'>
        <StackPanel Orientation='Horizontal'>
          <Border Width='36' Height='36' CornerRadius='8' Margin='0,0,10,0' Background='#0067C0'><Viewbox Width='24' Height='24'><Canvas Width='48' Height='48'><Path Data='M 6,26 L 13,26 L 17,16 L 22,35 L 27,9 L 31,31 L 35,22 L 39,26 L 43,26' Stroke='White' StrokeThickness='3.8' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/></Canvas></Viewbox></Border>
          <StackPanel VerticalAlignment='Center'><TextBlock Text='LAN Audio Bridge' Foreground='#1C1C1C' FontFamily='Segoe UI Variable Display, Segoe UI' FontWeight='SemiBold' FontSize='17'/></StackPanel>
        </StackPanel>
      </StackPanel>
      <StackPanel Grid.Row='1'>
        
        <Button x:Name='TabConsole' Style='{StaticResource NavTabActive}' Margin='0,0,0,4'><StackPanel Orientation='Horizontal'><TextBlock Text='&#xE80F;' FontFamily='Segoe Fluent Icons' FontSize='16' Margin='0,0,12,0'/><TextBlock Text='状态与发送'/></StackPanel></Button>
        <Button x:Name='TabAdvanced' Content='高级设置' Style='{StaticResource NavTab}' Margin='0,0,0,4' Visibility='Collapsed'/>
        <Button x:Name='TabLogs' Style='{StaticResource NavTab}' Margin='0,0,0,4'><StackPanel Orientation='Horizontal'><TextBlock Text='&#xE8A5;' FontFamily='Segoe Fluent Icons' FontSize='16' Margin='0,0,12,0'/><TextBlock Text='运行日志'/></StackPanel></Button>
        <StackPanel x:Name='CardSwitchPanel' Orientation='Horizontal' Visibility='Collapsed'><Border Width='1' Height='18' Background='#E5E5E5' Margin='14,0,10,0'/><Button x:Name='CardSender' Content='发送端' Style='{StaticResource NavTabActive}' Height='30' Margin='0,0,4,0'/><Button x:Name='CardPhone' Content='手机接收端' Style='{StaticResource NavTab}' Height='30'/></StackPanel>
      </StackPanel>
          </Grid></Border>
    <Grid Grid.Column='1'>
      <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='*'/></Grid.RowDefinitions>
      <StackPanel x:Name='HeaderPanel' Grid.Row='0' Width='900' HorizontalAlignment='Center'>
        <Border Margin='28,28,28,0' Padding='0' Background='Transparent' BorderThickness='0'><Grid><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
          <StackPanel><TextBlock x:Name='HeaderTitle' Text='状态与发送' Foreground='#1C1C1C' FontFamily='Segoe UI Variable Display, Segoe UI' FontWeight='SemiBold' FontSize='30'/></StackPanel>
          <Border x:Name='SenderBadgeBorder' Grid.Column='1' Background='#F0F0F0' CornerRadius='4' Padding='12,7' VerticalAlignment='Center'><StackPanel Orientation='Horizontal'><Ellipse x:Name='SenderBadgeDot' Width='8' Height='8' Fill='#757575' Margin='0,0,8,0'/><TextBlock x:Name='SenderBadgeText' Text='检查发送状态' Foreground='#202020' FontWeight='SemiBold' FontSize='12.5'/></StackPanel></Border>
        </Grid></Border>
      </StackPanel>
      <Grid Grid.Row='1'><Grid x:Name='Page' Margin='28,10,28,10'>
<ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
<StackPanel x:Name='UnifiedPanel' Margin='0,12,0,0'>
  <Border Style='{StaticResource Card}' Margin='0,0,0,8' Padding='18,10'><StackPanel>
    
    <TextBlock x:Name='UniStatusTitle' Text='正在读取状态…' FontSize='18' FontWeight='SemiBold' Foreground='#1C1C1C' Margin='0,2,0,4'/>
    <TextBlock x:Name='UniLinkSummary' Text='接收端未连接' FontSize='14' FontWeight='SemiBold' Foreground='#8A5700' Margin='0,0,0,3'/>
    <TextBlock x:Name='UniTelemetry' Text='等待读取手机状态。' FontSize='12' Foreground='#616161' LineHeight='17' TextWrapping='Wrap'/>
  </StackPanel></Border>
  <Border Style='{StaticResource Card}' Margin='0,0,0,8' Padding='18,10'><Grid><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><StackPanel><TextBlock Text='手机麦克风' FontSize='18' FontWeight='SemiBold' Foreground='#1C1C1C'/><TextBlock x:Name='UniMicStatus' Text='未开启' FontSize='12' Foreground='#616161' Margin='0,3,0,0'/><TextBlock x:Name='UniMicDevice' Text='虚拟麦克风：—' FontSize='11' Foreground='#616161' Margin='0,1,0,0'/></StackPanel><Button x:Name='BtnUniMic' Grid.Column='1' Content='开启麦克风' Style='{StaticResource Secondary}' Height='36' Padding='16,0' VerticalAlignment='Center'/></Grid></Border>
  <Border Style='{StaticResource Card}' Padding='20,13'><StackPanel>
    <TextBlock Text='连接与发送设置' Style='{StaticResource CardTitle}' FontSize='18'/>
    <Grid><Grid.ColumnDefinitions><ColumnDefinition Width='1.08*'/><ColumnDefinition Width='18'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
      <StackPanel>
        <Grid Margin='0,0,0,3'><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='10'/><ColumnDefinition Width='92'/><ColumnDefinition Width='10'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
          <StackPanel><TextBlock Text='目标手机IP' Style='{StaticResource Label}' Margin='0,0,0,3'/><TextBox x:Name='UniIpBox' Style='{StaticResource Input}' MinHeight='38' Padding='11,6'/></StackPanel>
          <StackPanel Grid.Column='2'><TextBlock Text='UDP端口' Style='{StaticResource Label}' Margin='0,0,0,3'/><TextBox x:Name='UniPortBox' Style='{StaticResource Input}' MinHeight='38' Padding='11,6'/></StackPanel>
          <Button x:Name='BtnUniDiscover' Grid.Column='4' Content='自动发现设备' Style='{StaticResource Accent}' Height='38' Margin='0,20,0,0' Padding='12,0' FontSize='12.5'/>
        </Grid>
        <TextBlock x:Name='UniDiscoveryStatus' Text='' Style='{StaticResource Hint}' Margin='0,0,0,6' FontSize='11'/>
        <Popup x:Name='UniDiscoveryPopup' Placement='Bottom' StaysOpen='False' AllowsTransparency='True' PopupAnimation='Fade'><Border Background='#F9F9F9' BorderBrush='#CCCCCC' BorderThickness='1' CornerRadius='4' Margin='0,4,0,0' Padding='6' MinWidth='430' MaxHeight='260'><ScrollViewer VerticalScrollBarVisibility='Auto'><StackPanel x:Name='UniDiscoveryPanel'/></ScrollViewer></Border></Popup>
        <StackPanel Margin='0,0,0,7'><TextBlock Text='捕获的声卡' Style='{StaticResource Label}' Margin='0,0,0,3'/><ComboBox x:Name='UniDeviceCombo' Style='{StaticResource Combo}' Height='40'/></StackPanel>
        <Grid><Grid.ColumnDefinitions><ColumnDefinition Width='160'/><ColumnDefinition Width='12'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
          <StackPanel><TextBlock Text='采集缓冲（ms）' Style='{StaticResource Label}' Margin='0,0,0,3'/><TextBox x:Name='UniBufferBox' Style='{StaticResource Input}' MinHeight='38' Padding='11,6'/></StackPanel>
          <CheckBox x:Name='UniAutoStartCheck' Grid.Column='2' Content='开机自启' ToolTip='登录Windows后自动启动并开始发送' Style='{StaticResource Switch}' VerticalAlignment='Bottom' Margin='0,0,0,8'/>
        </Grid>
      </StackPanel>
      <StackPanel Grid.Column='2'>
        
        <Border Background='#FAFAFA' BorderBrush='#E5E5E5' BorderThickness='1' CornerRadius='4' Padding='11,8'><StackPanel><TextBlock Text='默认输出' FontSize='11' Foreground='#616161'/><TextBlock x:Name='UniDefaultOutput' Text='正在读取…' FontSize='12' FontWeight='SemiBold' Foreground='#0F7B0F' TextTrimming='CharacterEllipsis' Margin='0,2,0,6'/><StackPanel Orientation='Horizontal'><Button x:Name='BtnUniCable' Content='切到虚拟声卡' Style='{StaticResource Primary}' Height='32' Padding='10,0' FontSize='11.5'/><Button x:Name='BtnUniLocal' Content='恢复扬声器' Style='{StaticResource Secondary}' Height='32' Padding='10,0' FontSize='11.5' Margin='6,0,0,0'/></StackPanel></StackPanel></Border>
      </StackPanel>
    </Grid>
    <Grid Margin='0,9,0,0'><Grid.ColumnDefinitions><ColumnDefinition Width='1.4*'/><ColumnDefinition Width='9'/><ColumnDefinition Width='*'/><ColumnDefinition Width='9'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions><Button x:Name='BtnUniSave' Content='保存并应用' Style='{StaticResource Primary}' Height='36'/><Button x:Name='BtnUniToggle' Grid.Column='2' Content='开始发送' Style='{StaticResource Secondary}' Height='36'/><Button x:Name='BtnUniTone' Grid.Column='4' Content='播放测试音' Style='{StaticResource Secondary}' Height='36'/></Grid>
  </StackPanel></Border>
  <Border Style='{StaticResource Card}' Margin='0,8,0,0' Padding='20,13'><StackPanel>
    <TextBlock Text='接收端缓冲' Style='{StaticResource CardTitle}' FontSize='18'/>
    
    <StackPanel Orientation='Horizontal' VerticalAlignment='Center'><TextBlock x:Name='UniLatencyValue' Text='—' FontSize='24' FontWeight='SemiBold' Foreground='#1C1C1C'/><TextBlock x:Name='UniLatencyFramesText' Text='' FontSize='12.5' Foreground='#616161' Margin='12,0,0,0' VerticalAlignment='Bottom'/></StackPanel>
    
  </StackPanel></Border>
</StackPanel></ScrollViewer>
<Grid x:Name='ResponsiveGrid' Margin='0,12,0,0' Visibility='Collapsed'>
        <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='22'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
        <Border x:Name='SenderCard' Style='{StaticResource Card}'><StackPanel>
          <Grid Margin='0,0,0,13'><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><StackPanel><TextBlock Text='发送端' Style='{StaticResource CardTitle}'/><TextBlock Text='选择声音来源并发送到局域网设备' Style='{StaticResource CardSub}'/></StackPanel><Border Grid.Column='1' Width='40' Height='40' CornerRadius='4' Background='#F3F3F3' VerticalAlignment='Top'><TextBlock Text='&#xE7F8;' FontFamily='Segoe Fluent Icons' FontSize='18' Foreground='#0067C0' HorizontalAlignment='Center'/></Border></Grid>
          <Border Height='1' Background='#E5E5E5' Margin='0,-2,0,12'/>
          <Grid Margin='0,0,0,14'><Grid.ColumnDefinitions><ColumnDefinition Width='1.45*'/><ColumnDefinition Width='16'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions><StackPanel><TextBlock Text='目标设备 IP' Style='{StaticResource Label}'/><TextBox x:Name='DestBox' Style='{StaticResource Input}'/></StackPanel><StackPanel Grid.Column='2'><TextBlock Text='UDP 端口' Style='{StaticResource Label}'/><TextBox x:Name='PortBox' Style='{StaticResource Input}'/></StackPanel></Grid>
          <StackPanel Margin='0,0,0,14'><TextBlock Text='声音来源' Style='{StaticResource Label}'/><ComboBox x:Name='DeviceCombo' Style='{StaticResource Combo}'/><!-- DeviceCombo actual type is ComboBox via XAML below --></StackPanel>
          <Grid Margin='0,0,0,11'><Grid.ColumnDefinitions><ColumnDefinition Width='1.45*'/><ColumnDefinition Width='16'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions><StackPanel><TextBlock Text='采集缓冲（ms）' Style='{StaticResource Label}'/><TextBox x:Name='CaptureBufferBox' Style='{StaticResource Input}'/></StackPanel><CheckBox x:Name='AutoStartCheck' Grid.Column='2' Content='登录后自动启动' ToolTip='登录 Windows 后自动启动并驻留托盘' Style='{StaticResource Switch}' VerticalAlignment='Bottom' Margin='0,0,0,8'/></Grid>
          <StackPanel Margin='0,0,0,12'><TextBlock Text='传输偏好（由手机App设置）' Style='{StaticResource Label}'/><UniformGrid Columns='3' Visibility='Collapsed'><Button x:Name='TransportStable' Content='稳定推荐' Tag='stable' Style='{StaticResource Preset}' Margin='0,0,5,0'/><Button x:Name='TransportLow' Content='低延迟' Tag='low' Style='{StaticResource Preset}' Margin='0,0,5,0'/><Button x:Name='TransportHiFi' Content='高保真' Tag='hifi' Style='{StaticResource Preset}'/></UniformGrid><TextBlock x:Name='TransportPresetText' Text='请在手机接收端App选择稳定推荐/低延迟/高保真；Windows保存或自动协商时读取。' Style='{StaticResource Hint}' Margin='0,5,0,0'/></StackPanel>
          
          <Border Background='#FBFBFB' BorderBrush='#E5E5E5' BorderThickness='1' CornerRadius='4' Padding='12,10'><Grid><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><StackPanel><TextBlock Text='Windows 当前默认输出' FontSize='11' Foreground='#616161'/><TextBlock x:Name='DefaultOutputText' Text='正在读取…' FontSize='13' FontWeight='SemiBold' Foreground='#0F7B0F' TextTrimming='CharacterEllipsis' Margin='0,3,0,0'/></StackPanel><StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center' Margin='8,0,0,0'><Button x:Name='BtnCable' Content='切到虚拟声卡' Style='{StaticResource Primary}' Margin='0,0,6,0'/><Button x:Name='BtnLocal' Content='恢复本机扬声器' Style='{StaticResource Secondary}'/></StackPanel></Grid></Border>
          <Grid Margin='0,18,0,0'><Grid.ColumnDefinitions><ColumnDefinition Width='1.4*'/><ColumnDefinition Width='9'/><ColumnDefinition Width='*'/><ColumnDefinition Width='9'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions><Button x:Name='BtnSave' Content='✓  保存并应用' Style='{StaticResource Primary}'/><Button x:Name='BtnToggle' Grid.Column='2' Content='停止发送' Style='{StaticResource Secondary}'/><Button x:Name='BtnTone' Grid.Column='4' Content='▸ 播放测试音' Style='{StaticResource Secondary}'/></Grid>
        </StackPanel></Border>

        <Border x:Name='PhoneCard' Grid.Column='2' Style='{StaticResource Card}'><StackPanel>
          <Grid Margin='0,0,0,13'><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><StackPanel><TextBlock Text='手机接收端（只读）' Style='{StaticResource CardTitle}'/><TextBlock Text='输出路线与参数由手机App管理；Windows只读取状态和能力' Style='{StaticResource CardSub}'/></StackPanel><Border Grid.Column='1' Width='40' Height='40' CornerRadius='4' Background='#F3F3F3' VerticalAlignment='Top'><TextBlock Text='&#xE8EA;' FontFamily='Segoe Fluent Icons' FontSize='19' Foreground='#0067C0' HorizontalAlignment='Center'/></Border></Grid>
          <Border Height='1' Background='#E5E5E5' Margin='0,-2,0,12'/>
          <Grid Margin='0,0,0,11'><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><StackPanel><TextBlock Text='设备控制地址' Style='{StaticResource Label}'/><TextBox x:Name='EndpointBox' Style='{StaticResource Input}'/><!-- endpoint --></StackPanel><Button x:Name='BtnDiscover' Grid.Column='1' Content='自动发现' Style='{StaticResource Accent}' Margin='8,20,0,0'/><Button x:Name='BtnRefresh' Grid.Column='2' Content='刷新' Style='{StaticResource Secondary}' Margin='6,20,0,0'/></Grid>
          <Border x:Name='PhonePanel' Background='#FAFAFA' BorderBrush='#E5E5E5' BorderThickness='1' CornerRadius='4' Padding='15,13'><StackPanel>
            <StackPanel Orientation='Horizontal' Margin='0,0,0,11'><Ellipse x:Name='PhoneDot' Width='9' Height='9' Fill='#0F7B0F' Margin='0,0,8,0'/><TextBlock x:Name='PhoneHead' Text='正在查找设备…' Foreground='#0F7B0F' FontSize='14' FontWeight='SemiBold'/></StackPanel>
            <UniformGrid x:Name='StatusGrid' Columns='3'>
              <StackPanel Margin='0,0,12,8'><TextBlock Text='接收进程' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhPid' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,8'><TextBlock Text='USB 设备' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhUsb' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,8'><TextBlock Text='硬件格式' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhFormat' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,8'><TextBlock Text='输出方式' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhMode' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,8'><TextBlock Text='播放状态' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhState' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,8'><TextBlock Text='接收缓冲' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhLatency' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,8'><TextBlock Text='唤醒锁' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhWake' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,8'><TextBlock Text='错误记录' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhErrors' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,8'><TextBlock Text='排队帧数' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhDelay' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,4'><TextBlock Text='欠载计数' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhUnderruns' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,4'><TextBlock Text='时钟补偿帧' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhInserted' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
              <StackPanel Margin='0,0,12,4'><TextBlock Text='统计运行时长' Style='{StaticResource MetricLabel}'/><TextBlock x:Name='PhStatsAge' Text='—' Style='{StaticResource MetricValue}'/></StackPanel>
            </UniformGrid>
            <TextBlock x:Name='PhoneHint' Text='正在查询局域网设备。' FontSize='11.5' Foreground='#616161' Margin='0,6,0,0'/>
          </StackPanel></Border>
          <StackPanel Margin='0,12,0,0' Visibility='Collapsed'>
            <Grid Margin='0,0,0,8'><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><TextBlock Text='接收缓冲' FontSize='12.5' FontWeight='SemiBold' Foreground='#424242'/><TextBlock x:Name='LatencyFramesText' Grid.Column='1' Text='≈ 14400 帧' FontSize='11.5' Foreground='#757575'/></Grid>
            <Grid><Grid.ColumnDefinitions><ColumnDefinition Width='112'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions><TextBox x:Name='LatencyBox' Style='{StaticResource Input}' Text='300' Margin='0,0,9,0' Height='36' Padding='10,4' FontSize='14' VerticalContentAlignment='Center'/><UniformGrid Grid.Column='1' Columns='6'><Button x:Name='Preset50' Content='50' Tag='50' Style='{StaticResource Preset}' Margin='0,0,4,0'/><Button x:Name='Preset100' Content='100' Tag='100' Style='{StaticResource Preset}' Margin='0,0,4,0'/><Button x:Name='Preset200' Content='200' Tag='200' Style='{StaticResource Preset}' Margin='0,0,4,0'/><Button x:Name='Preset300' Content='300' Tag='300' Style='{StaticResource Preset}' Margin='0,0,4,0'/><Button x:Name='Preset500' Content='500' Tag='500' Style='{StaticResource Preset}' Margin='0,0,4,0'/><Button x:Name='Preset1000' Content='1000' Tag='1000' Style='{StaticResource Preset}'/></UniformGrid></Grid>
            <TextBlock Text='接收缓冲同时作用于免root和root路线；低于200 ms更易欠载，50/100 ms为实验档，默认建议200 ms。' Style='{StaticResource Hint}' Margin='0,6,0,0'/>
            <Button x:Name='BtnApplyLatency' Content='应用缓冲设置' Style='{StaticResource Primary}' Margin='0,8,0,0'/>
          </StackPanel>
        </StackPanel></Border>
      </Grid>

      
      </Grid>
      <Grid x:Name='LogsPage' Visibility='Collapsed'>
<Border Style='{StaticResource Card}' Margin='28,1,28,18' Padding='22,18'>
        <Grid><Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='*'/></Grid.RowDefinitions><Grid Margin='0,0,0,12'><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><TextBlock x:Name='ActionStatus' Grid.Column='1' Text='就绪' Foreground='#616161' FontSize='12' Margin='12,0,0,0'/></Grid>
          <TextBox x:Name='LogView' Grid.Row='1' Style='{StaticResource LogBox}' Height='Auto' VerticalAlignment='Stretch' Text='正在加载日志…'/></Grid>
      </Border>
      </Grid>
      <Border x:Name='AdvancedPage' Visibility='Collapsed' Style='{StaticResource Card}' Margin='28,1,28,18'>
        <StackPanel>
          <TextBlock Text='高级设置' Style='{StaticResource CardTitle}'/>
          <TextBlock Text='输出后端、ALSA 参数与 Windows 采样率匹配' Style='{StaticResource CardSub}'/>
          <Border Height='1' Background='#E5E5E5' Margin='0,12,0,14'/>
<StackPanel x:Name='AdvancedPanel' Visibility='Visible' Margin='0'>
            <Border Background='#F3F3F3' BorderBrush='#E5E5E5' BorderThickness='1' CornerRadius='4' Padding='11,10'><Grid><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><StackPanel Margin='0,0,8,0'><TextBlock Text='手机输出后端' FontSize='12.5' FontWeight='SemiBold' Foreground='#424242'/><TextBlock Text='系统原生优先稳定；ALSA 直通用于兼容或实验。' FontSize='11' Foreground='#616161' Margin='0,3,0,0'/></StackPanel><Button x:Name='BtnBackendAndroid' Grid.Column='1' Content='系统原生' Style='{StaticResource Secondary}' Height='34' Padding='10,0' FontSize='11.5' Margin='4,0,0,0'/><Button x:Name='BtnBackendAlsa' Grid.Column='2' Content='ALSA 直通' Style='{StaticResource Secondary}' Height='34' Padding='10,0' FontSize='11.5' Margin='6,0,0,0'/></Grid></Border>
            <StackPanel Margin='0,12,0,0'><TextBlock Text='输出参数' FontSize='13' FontWeight='SemiBold' Foreground='#242424'/><TextBlock Text='通常保持自动' FontSize='11' Foreground='#757575' Margin='0,2,0,7'/>
              <CheckBox x:Name='PolicyMax' Content='DAC 上限模式：由 ALSA 上采样到设备标称上限；不增加音质。' Foreground='#8A5700' FontSize='11.5'/>
              <Grid Margin='0,9,0,0'><Grid.ColumnDefinitions><ColumnDefinition Width='1.3*'/><ColumnDefinition Width='7'/><ColumnDefinition Width='1.15*'/><ColumnDefinition Width='7'/><ColumnDefinition Width='.8*'/><ColumnDefinition Width='7'/><ColumnDefinition Width='.7*'/></Grid.ColumnDefinitions>
                <StackPanel><TextBlock Text='ALSA 设备' Style='{StaticResource Label}' FontSize='11' Margin='0,0,0,4'/><TextBox x:Name='ForceDevice' Style='{StaticResource Input}' MinHeight='36' Padding='8,5' FontSize='12.5'/></StackPanel>
                <StackPanel Grid.Column='2'><TextBlock Text='格式' Style='{StaticResource Label}' FontSize='11' Margin='0,0,0,4'/><ComboBox x:Name='ForceFormat' Style='{StaticResource Combo}' MinHeight='36' FontSize='12.5' SelectedIndex='0'><ComboBoxItem Content='auto'/><ComboBoxItem Content='S16_LE'/><ComboBoxItem Content='S24_LE'/><ComboBoxItem Content='S24_3LE'/><ComboBoxItem Content='S32_LE'/><ComboBoxItem Content='S32_BE'/></ComboBox></StackPanel>
                <StackPanel Grid.Column='4'><TextBlock Text='采样率 Hz' Style='{StaticResource Label}' FontSize='11' Margin='0,0,0,4'/><TextBox x:Name='ForceRate' Style='{StaticResource Input}' MinHeight='36' Padding='8,5' FontSize='12.5'/></StackPanel>
                <StackPanel Grid.Column='6'><TextBlock Text='声道' Style='{StaticResource Label}' FontSize='11' Margin='0,0,0,4'/><TextBox x:Name='ForceChannels' Style='{StaticResource Input}' MinHeight='36' Padding='8,5' FontSize='12.5'/></StackPanel>
              </Grid><StackPanel Orientation='Horizontal' Margin='0,10,0,0'><Button x:Name='BtnApplyForce' Content='应用参数' Style='{StaticResource Secondary}' Height='34' FontSize='12' Margin='0,0,7,0'/><Button x:Name='BtnAutoForce' Content='恢复自动' Style='{StaticResource Secondary}' Height='34' FontSize='12'/></StackPanel>
            </StackPanel>
            
            <TextBlock Text='高级选项主要面向 ALSA 后端或兼容排障。系统原生后端的实际输出规格由手机系统和 USB 硬件决定。' Style='{StaticResource Hint}'/>
          </StackPanel>
        </StackPanel>
      </Border>
    </Grid>
  </Grid>
</Grid>
</Window>";
    }
}

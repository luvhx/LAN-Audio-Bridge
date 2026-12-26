using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Link3AudioCenter.DeviceDetection;
using NAudio.CoreAudioApi;

namespace LanAudioBridge
{
    internal sealed class Settings
    {
        private static bool IsStandardRate(string text)
        {
            int value;
            if (!int.TryParse(text, out value)) return false;
            switch (value)
            {
                case 8000: case 11025: case 12000: case 16000: case 22050: case 24000: case 32000:
                case 44100: case 48000: case 64000: case 88200: case 96000: case 128000:
                case 176400: case 192000: case 352800: case 384000: case 705600: case 768000: return true;
                default: return false;
            }
        }
        private static bool IsStandardRate(int value) { return IsStandardRate(value.ToString()); }

        public string Destination = "192.168.137.2";
        public int Port = 4010;
        public string CaptureDevice = "CABLE Input";
        public int CaptureBufferMs = 20;
        public int ReceiverLatencyMs = 500;
        public string ControlEndpoint = "192.168.137.2:4011";
        public bool AutoStart;
        public string WireFormat = "float32";
        public int OpusBitrateKbps = 128;
        public int OpusComplexity = 6;
        public bool OpusVbr;
        public bool OpusFec = true;
        public int OpusLossPercent = 10;
        public string OpusApplication = "audio";
        public string OpusSignal = "auto";
        public string OpusBandwidth = "fullband";
        public bool OpusDtx;
        public bool OpusConstrainedVbr;
        public bool Pcm16Dither;
        public string Float32Clipping = "hard";
        public int RawGainTenths;

        public static Settings Load(string path)
        {
            Settings s = new Settings();
            if (!File.Exists(path)) return s;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                int n;
                if (key == "destination" && value.Length > 0) s.Destination = value;
                else if (key == "port" && int.TryParse(value, out n)) s.Port = n;
                else if (key == "capture_device" && value.Length > 0) s.CaptureDevice = value;
                else if (key == "capture_buffer_ms" && int.TryParse(value, out n)) s.CaptureBufferMs = n;
                else if (key == "receiver_latency_ms" && int.TryParse(value, out n)) s.ReceiverLatencyMs = n;
                // Legacy key name kept on disk for compatibility with earlier builds.
                else if (key == "adb_endpoint" && value.Length > 0) s.ControlEndpoint = value;
                else if (key == "autostart") s.AutoStart = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (key == "wire_format" && (value == "float32" || value == "float16" || value == "float64" || value == "s32" || value == "pcm8" || value == "pcm16" || value == "pcm24" || value == "pcm32" || value == "opus")) s.WireFormat = value;
                else if (key == "opus_bitrate_kbps" && int.TryParse(value, out n) && n >= 16 && n <= 256) s.OpusBitrateKbps = n;
                else if (key == "opus_complexity" && int.TryParse(value, out n) && n >= 0 && n <= 10) s.OpusComplexity = n;
                else if (key == "opus_vbr") s.OpusVbr = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (key == "opus_fec") s.OpusFec = value != "0" && !value.Equals("false", StringComparison.OrdinalIgnoreCase);
                else if (key == "opus_loss_percent" && int.TryParse(value, out n) && n >= 0 && n <= 100) s.OpusLossPercent = n;
                else if (key == "opus_application" && (value == "audio" || value == "voip" || value == "lowdelay")) s.OpusApplication = value;
                else if (key == "opus_signal" && (value == "auto" || value == "voice" || value == "music")) s.OpusSignal = value;
                else if (key == "opus_bandwidth" && (value == "auto" || value == "narrowband" || value == "mediumband" || value == "wideband" || value == "superwideband" || value == "fullband")) s.OpusBandwidth = value;
                else if (key == "opus_dtx") s.OpusDtx = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (key == "opus_constrained_vbr") s.OpusConstrainedVbr = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (key == "pcm16_dither") s.Pcm16Dither = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (key == "float32_clipping" && (value == "hard" || value == "soft" || value == "none")) s.Float32Clipping = value;
                else if (key == "raw_gain_tenths" && int.TryParse(value, out n) && n >= -240 && n <= 240) s.RawGainTenths = n;
            }
            return s;
        }

        public bool Validate(out string error)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(Destination, out ip) || ip.AddressFamily != AddressFamily.InterNetwork) { error = "目标手机 IP 必须是有效的 IPv4 地址。"; return false; }
            if (Port < 1 || Port > 65535) { error = "UDP 端口必须在 1–65535 之间。"; return false; }
            if (string.IsNullOrWhiteSpace(CaptureDevice)) { error = "捕获设备不能为空。"; return false; }
            if (CaptureBufferMs < 5 || CaptureBufferMs > 200) { error = "捕获缓冲必须在 5–200 ms 之间。"; return false; }
            if (ReceiverLatencyMs < 50 || ReceiverLatencyMs > 1000) { error = "接收延迟必须在 50–1000 ms 之间。"; return false; }
            string h; int p;
            if (!TryEndpoint(ControlEndpoint, out h, out p) || !IPAddress.TryParse(h, out ip)) { error = "手机控制地址应为 IP:端口，例如 192.168.1.50:4011。"; return false; }
            error = null; return true;
        }

        public static bool TryEndpoint(string text, out string host, out int port)
        {
            host = null; port = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            int colon = text.LastIndexOf(':');
            if (colon <= 0 || colon == text.Length - 1) return false;
            host = text.Substring(0, colon).Trim();
            return int.TryParse(text.Substring(colon + 1), out port) && port > 0 && port <= 65535;
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            StringBuilder b = new StringBuilder();
            b.AppendLine("# LAN Audio Bridge settings");
            b.AppendLine("destination=" + Destination);
            b.AppendLine("port=" + Port);
            b.AppendLine("capture_device=" + CaptureDevice);
            b.AppendLine("capture_buffer_ms=" + CaptureBufferMs);
            b.AppendLine("receiver_latency_ms=" + ReceiverLatencyMs);
            b.AppendLine("adb_endpoint=" + ControlEndpoint);
            b.AppendLine("autostart=" + (AutoStart ? "1" : "0"));
            b.AppendLine("wire_format=" + WireFormat);
            b.AppendLine("opus_bitrate_kbps=" + OpusBitrateKbps);
            b.AppendLine("opus_complexity=" + OpusComplexity);
            b.AppendLine("opus_vbr=" + (OpusVbr ? "1" : "0"));
            b.AppendLine("opus_fec=" + (OpusFec ? "1" : "0"));
            b.AppendLine("opus_loss_percent=" + OpusLossPercent);
            b.AppendLine("opus_application=" + OpusApplication);
            b.AppendLine("opus_signal=" + OpusSignal);
            b.AppendLine("opus_bandwidth=" + OpusBandwidth);
            b.AppendLine("opus_dtx=" + (OpusDtx ? "1" : "0"));
            b.AppendLine("opus_constrained_vbr=" + (OpusConstrainedVbr ? "1" : "0"));
            b.AppendLine("pcm16_dither=" + (Pcm16Dither ? "1" : "0"));
            b.AppendLine("float32_clipping=" + Float32Clipping);
            b.AppendLine("raw_gain_tenths=" + RawGainTenths);
            File.WriteAllText(path, b.ToString(), new UTF8Encoding(true));
        }
    }

    internal static class Program
    {
        private const string AppName = "LAN Audio Bridge";
        private const string Version = "1.0.0";
        private static string appDir, root, configPath, logsDir, senderDir, webDir, startupLink;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        private static readonly object LogLock = new object();
        private static readonly List<string> Actions = new List<string>();
        private static volatile bool running = true;
        private static System.Media.SoundPlayer player;
        private static TcpListener activeListener;
        private static readonly MicReceiver micReceiver = new MicReceiver();
        private static readonly object RecoveryLock = new object();
        private static EventWaitHandle desktopShowEvent;
        private const string ShowEventName = "Local\\LANAudioBridge.Desktop.Show";

        [STAThread]
        private static int Main(string[] args)
        {
            appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            root = Path.GetFullPath(Path.Combine(appDir, ".."));
            configPath = Path.Combine(root, "config", "lan-audio.ini");
            logsDir = Path.Combine(root, "logs");
            senderDir = Path.Combine(root, "sender");
            webDir = Path.Combine(appDir, "web");
            startupLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "LAN Audio Bridge Sender.lnk");
            Directory.CreateDirectory(logsDir);
            bool noShell = args.Any(a => a == "--no-browser");
            bool autoStart = args.Any(a => a == "--autostart");
            int requestedPort = 17865;
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--port") int.TryParse(args[i + 1], out requestedPort);
            TcpListener listener = null;
            int port = requestedPort;
            bool alreadyRunning = false;
            for (; port < requestedPort + 25; port++)
            {
                try { listener = new TcpListener(IPAddress.Loopback, port); listener.Start(); break; }
                catch
                {
                    listener = null;
                    try
                    {
                        HttpWebRequest probe = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/api/state");
                        // /api/state enumerates sender processes and can take
                        // around a second on a busy machine; allow for it so a
                        // second launch reuses the first desktop instance.
                        probe.Timeout = 2500; probe.Proxy = null;
                        using (WebResponse response = probe.GetResponse())
                        using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                        {
                            string body = reader.ReadToEnd();
                            if (body.IndexOf("\"app\":\"LAN Audio Bridge\"", StringComparison.Ordinal) >= 0) { alreadyRunning = true; break; }
                        }
                    }
                    catch { }
                }
            }
            if (alreadyRunning)
            {
                string existingUrl = "http://127.0.0.1:" + port + "/";
                if (!noShell && !autoStart) SignalExistingDesktop(existingUrl);
                return 0;
            }
            if (listener == null) return 2;
            File.WriteAllText(Path.Combine(logsDir, "server.pid"), Process.GetCurrentProcess().Id.ToString());
            string url = "http://127.0.0.1:" + port + "/";
            activeListener = listener;
            Log("LAN Audio Bridge web console " + Version + " at " + url);
            if (!noShell)
            {
                try
                {
                    bool created;
                    desktopShowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName, out created);
                    Thread trayThread = new Thread(delegate()
                    {
                        TrayContext tray = new TrayContext(url, desktopShowEvent, autoStart);
                        System.Windows.Forms.Application.Run(tray);
                    });
                    trayThread.IsBackground = true;
                    trayThread.SetApartmentState(ApartmentState.STA);
                    trayThread.Start();
                    if (autoStart) ThreadPool.QueueUserWorkItem(delegate { try { StartSender(); } catch { } });
                }
                catch (Exception ex) { Log("桌面外壳启动失败: " + ex.Message); }
            }
            Console.CancelKeyPress += delegate { running = false; try { listener.Stop(); } catch { } };
            Thread healthThread = new Thread(delegate() { PhoneHealthLoop(); });
            healthThread.IsBackground = true;
            healthThread.Name = "LAN Audio phone target recovery";
            healthThread.Start();
            while (running)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); } catch { if (!running) break; continue; }
                ThreadPool.QueueUserWorkItem(delegate { try { Handle(client); } catch (Exception ex) { Log("request error: " + ex.Message); } finally { try { client.Close(); } catch { } } });
            }
            return 0;
        }

        private static void SignalExistingDesktop(string fallbackUrl)
        {
            try
            {
                using (EventWaitHandle signal = EventWaitHandle.OpenExisting(ShowEventName)) { signal.Set(); }
            }
            catch
            {
                // An older build may own the port and have no tray listener.
                try { Process.Start(new ProcessStartInfo(fallbackUrl) { UseShellExecute = true }); } catch { }
            }
        }

        internal static void RequestExit()
        {
            try { StopSender(); } catch { }
            running = false;
            try { if (activeListener != null) activeListener.Stop(); } catch { }
            try { if (desktopShowEvent != null) desktopShowEvent.Dispose(); } catch { }
            new Thread(delegate() { Thread.Sleep(250); Environment.Exit(0); }) { IsBackground = true }.Start();
        }

        internal static void Log(string text)
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text;
            lock (LogLock)
            {
                Actions.Add(line);
                if (Actions.Count > 120) Actions.RemoveAt(0);
                try { File.AppendAllText(Path.Combine(logsDir, "server.log"), DateTime.Now.ToString("yyyy-MM-dd ") + line + Environment.NewLine); } catch { }
            }
        }

        private static string ReadRequestBody(NetworkStream stream, int length)
        {
            if (length <= 0) return "";
            byte[] data = new byte[length];
            int got = 0;
            while (got < length)
            {
                int n = stream.Read(data, got, length - got);
                if (n <= 0) break;
                got += n;
            }
            return Encoding.UTF8.GetString(data, 0, got);
        }

        private static Dictionary<string, string> ParseForm(string body)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string pair in (body ?? "").Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq < 0) continue;
                result[WebUtility.UrlDecode(pair.Substring(0, eq))] = WebUtility.UrlDecode(pair.Substring(eq + 1));
            }
            return result;
        }

        private static void Handle(TcpClient client)
        {
            NetworkStream stream = client.GetStream();
            stream.ReadTimeout = 10000; stream.WriteTimeout = 10000;
            byte[] buffer = new byte[131072];
            int total = 0;
            while (total < buffer.Length)
            {
                int n = stream.Read(buffer, total, buffer.Length - total);
                if (n <= 0) return;
                total += n;
                if (Encoding.ASCII.GetString(buffer, 0, total).IndexOf("\r\n\r\n", StringComparison.Ordinal) >= 0) break;
            }
            string all = Encoding.UTF8.GetString(buffer, 0, total);
            int headerEnd = all.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (headerEnd < 0) { Send(stream, 400, "text/plain", "Bad Request"); return; }
            string header = all.Substring(0, headerEnd);
            string[] lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] requestLine = lines[0].Split(' ');
            if (requestLine.Length < 2) { Send(stream, 400, "text/plain", "Bad Request"); return; }
            string method = requestLine[0], target = requestLine[1];
            int bodyStart = headerEnd + 4;
            int contentLength = 0;
            foreach (string line in lines)
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(line.Substring(15).Trim(), out contentLength);
            int bodyHave = Encoding.UTF8.GetByteCount(all.Substring(bodyStart));
            while (bodyHave < contentLength)
            {
                int n = stream.Read(buffer, 0, Math.Min(buffer.Length, contentLength - bodyHave));
                if (n <= 0) break;
                bodyHave += n;
                all += Encoding.UTF8.GetString(buffer, 0, n);
            }
            string body = contentLength > 0 ? all.Substring(bodyStart) : "";
            int q = target.IndexOf('?');
            string path = q >= 0 ? target.Substring(0, q) : target;
            string query = q >= 0 ? target.Substring(q + 1) : "";
            if (!path.StartsWith("/api/", StringComparison.Ordinal))
            {
                if (method == "GET") ServeStatic(stream, path);
                else Send(stream, 405, "text/plain", "Method Not Allowed");
                return;
            }
            try
            {
                Dictionary<string, object> response;
                if (path == "/api/state") response = State();
                else if (path == "/api/windows/save" && method == "POST") response = SaveWindows(ParseForm(body), true);
                else if (path == "/api/windows/autostart" && method == "POST") response = SetWindowsAutoStart(ParseForm(body));
                else if (path == "/api/mic/start" && method == "POST") response = StartMicReceiver();
                else if (path == "/api/mic/stop" && method == "POST") response = StopMicReceiver();
                else if (path == "/api/sender/start" && method == "POST") response = StartSenderResponse();
                else if (path == "/api/sender/stop" && method == "POST") { StopSender(); response = Ok(); }
                else if (path == "/api/output/switch" && method == "POST") response = SwitchOutput(ParseForm(body));
                else if (path == "/api/test-tone" && method == "POST") { PlayTone(); response = Ok(); }
                else if (path == "/api/discover" && method == "POST") response = DiscoverAndSave();
                else if (path == "/api/discover/list" && method == "POST") response = DiscoverList();
                else if (path == "/api/discover/select" && method == "POST") response = SelectDiscovered(ParseForm(body));
                else if (path == "/api/phone/status" && method == "GET") response = PhoneStatus(ParseForm(query));
                else if ((path == "/api/phone/latency" || path == "/api/phone/output") && method == "POST")
                    response = Error("输出路线与接收参数仅由手机接收端App配置；Windows只保留发送端配置和只读状态。");
                else if (path == "/api/logs" && method == "GET") { response = Ok(); response["sender"] = Tail(Path.Combine(logsDir, "windows-sender.log"), 14); response["actions"] = SnapshotActions(); }
                else if (path == "/api/shutdown" && method == "POST") { response = Ok(); running = false; new Thread(delegate () { Thread.Sleep(250); Environment.Exit(0); }).Start(); }
                else { Send(stream, 404, "application/json", Json.Serialize(new Dictionary<string, object> { { "ok", false }, { "error", "not found" } })); return; }
                Send(stream, 200, "application/json; charset=utf-8", Json.Serialize(response));
            }
            catch (Exception ex)
            {
                Log("API error: " + ex.Message);
                Send(stream, 500, "application/json; charset=utf-8", Json.Serialize(new Dictionary<string, object> { { "ok", false }, { "error", ex.Message } }));
            }
        }

        private static Dictionary<string, object> Ok() { Dictionary<string, object> d = new Dictionary<string, object>(); d["ok"] = true; return d; }

        private static List<string> SnapshotActions() { lock (LogLock) return new List<string>(Actions); }

        private static List<string> Tail(string path, int count)
        {
            List<string> list = new List<string>();
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader reader = new StreamReader(fs, Encoding.UTF8, true))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null) { list.Add(line); if (list.Count > count) list.RemoveAt(0); }
                }
            }
            catch { }
            return list;
        }

        private static bool IsSenderRunning() { Process[] p = Process.GetProcessesByName("LanAudioSender"); bool any = p.Length > 0; foreach (Process x in p) x.Dispose(); return any; }

        private static string DefaultOutputName()
        {
            try { using (MMDeviceEnumerator e = new MMDeviceEnumerator()) using (MMDevice d = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)) return d.FriendlyName; }
            catch { return ""; }
        }

        private static List<string> CaptureDevices()
        {
            List<string> names = new List<string>();
            try { using (MMDeviceEnumerator e = new MMDeviceEnumerator()) foreach (MMDevice d in e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)) { names.Add(d.FriendlyName); d.Dispose(); } }
            catch { }
            return names;
        }

        private static Dictionary<string, object> State()
        {
            Settings s = Settings.Load(configPath);
            string def = DefaultOutputName();
            Dictionary<string, object> cfg = new Dictionary<string, object>();
            cfg["destination"] = s.Destination; cfg["port"] = s.Port; cfg["captureDevice"] = s.CaptureDevice;
            cfg["captureBufferMs"] = s.CaptureBufferMs; cfg["receiverLatencyMs"] = s.ReceiverLatencyMs;
            cfg["controlEndpoint"] = s.ControlEndpoint; cfg["autoStart"] = s.AutoStart;
            cfg["wireFormat"] = s.WireFormat;
            cfg["opusBitrateKbps"] = s.OpusBitrateKbps;
            cfg["opusComplexity"] = s.OpusComplexity;
            cfg["opusVbr"] = s.OpusVbr;
            cfg["opusFec"] = s.OpusFec;
            cfg["opusLossPercent"] = s.OpusLossPercent;
            cfg["opusApplication"] = s.OpusApplication;
            cfg["opusSignal"] = s.OpusSignal;
            cfg["opusBandwidth"] = s.OpusBandwidth;
            cfg["opusDtx"] = s.OpusDtx;
            cfg["opusConstrainedVbr"] = s.OpusConstrainedVbr;
            cfg["pcm16Dither"] = s.Pcm16Dither;
            cfg["float32Clipping"] = s.Float32Clipping;
            cfg["rawGainTenths"] = s.RawGainTenths;
            Dictionary<string, object> rt = new Dictionary<string, object>();
            rt["senderRunning"] = IsSenderRunning();
            rt["defaultOutput"] = def;
            rt["defaultIsVirtual"] = def.IndexOf("CABLE Input", StringComparison.OrdinalIgnoreCase) >= 0;
            rt["autoStartEnabled"] = File.Exists(startupLink);
            rt["configPath"] = configPath;
            Dictionary<string, string> ep = EndpointInfo(s.CaptureDevice);
            string epRate; int endpointRate = 0;
            ep.TryGetValue("mix_rate", out epRate); int.TryParse(epRate, out endpointRate);
            rt["endpointRate"] = endpointRate;
            rt["endpointBits"] = IntValue(ep, "mix_bits", 0);
            rt["endpointChannels"] = IntValue(ep, "mix_channels", 0);
            rt["transportFollowsEndpoint"] = true;
            Dictionary<string, object> r = Ok();
            r["app"] = AppName; r["version"] = Version; r["config"] = cfg; r["runtime"] = rt;
            r["devices"] = CaptureDevices();
            r["logs"] = new Dictionary<string, object> { { "sender", Tail(Path.Combine(logsDir, "windows-sender.log"), 14) }, { "actions", SnapshotActions() } };
            r["phone"] = PhoneCache;
            r["mic"] = micReceiver.Snapshot();
            return r;
        }

        private static ProcessResult Run(string file, string args, int timeoutMs)
        {
            ProcessResult r = new ProcessResult();
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
                using (Process p = Process.Start(info))
                {
                    System.Threading.Tasks.Task<string> o = p.StandardOutput.ReadToEndAsync();
                    System.Threading.Tasks.Task<string> e = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } r.ExitCode = -1; }
                    else r.ExitCode = p.ExitCode;
                    try { r.Out = o.GetAwaiter().GetResult(); } catch { }
                    try { r.Err = e.GetAwaiter().GetResult(); } catch { }
                }
            }
            catch (Exception ex) { r.ExitCode = -1; r.Err = ex.Message; }
            return r;
        }

        private sealed class ProcessResult { public int ExitCode; public string Out = "", Err = ""; }

        private static Dictionary<string, object> SaveWindows(Dictionary<string, string> f, bool restart)
        {
            Settings previous = Settings.Load(configPath);
            Settings s = new Settings();
            s.Destination = f.ContainsKey("destination") ? f["destination"].Trim() : "";
            int v;
            s.Port = f.ContainsKey("port") && int.TryParse(f["port"], out v) ? v : 0;
            s.CaptureDevice = f.ContainsKey("captureDevice") ? f["captureDevice"].Trim() : "";
            s.CaptureBufferMs = f.ContainsKey("captureBufferMs") && int.TryParse(f["captureBufferMs"], out v) ? v : 0;
            s.ReceiverLatencyMs = f.ContainsKey("receiverLatencyMs") && int.TryParse(f["receiverLatencyMs"], out v) ? v : 0;
            s.ControlEndpoint = f.ContainsKey("controlEndpoint") ? f["controlEndpoint"].Trim() : "";
            s.AutoStart = f.ContainsKey("autoStart") && (f["autoStart"] == "1" || f["autoStart"].Equals("true", StringComparison.OrdinalIgnoreCase));
            s.WireFormat = f.ContainsKey("wireFormat") && (f["wireFormat"] == "float32" || f["wireFormat"] == "float16" || f["wireFormat"] == "float64" || f["wireFormat"] == "s32" || f["wireFormat"] == "pcm8" || f["wireFormat"] == "pcm16" || f["wireFormat"] == "pcm24" || f["wireFormat"] == "pcm32" || f["wireFormat"] == "opus") ? f["wireFormat"] : previous.WireFormat;
            s.OpusBitrateKbps = previous.OpusBitrateKbps;
            if (f.ContainsKey("opusBitrateKbps") && int.TryParse(f["opusBitrateKbps"], out v) && v >= 16 && v <= 256) s.OpusBitrateKbps = v;
            s.OpusComplexity = previous.OpusComplexity;
            if (f.ContainsKey("opusComplexity") && int.TryParse(f["opusComplexity"], out v) && v >= 0 && v <= 10) s.OpusComplexity = v;
            s.OpusVbr = previous.OpusVbr;
            if (f.ContainsKey("opusVbr")) s.OpusVbr = f["opusVbr"] == "1" || f["opusVbr"].Equals("true", StringComparison.OrdinalIgnoreCase);
            s.OpusFec = previous.OpusFec;
            if (f.ContainsKey("opusFec")) s.OpusFec = f["opusFec"] != "0" && !f["opusFec"].Equals("false", StringComparison.OrdinalIgnoreCase);
            s.OpusLossPercent = previous.OpusLossPercent;
            if (f.ContainsKey("opusLossPercent") && int.TryParse(f["opusLossPercent"], out v) && v >= 0 && v <= 100) s.OpusLossPercent = v;
            s.OpusApplication = previous.OpusApplication;
            if (f.ContainsKey("opusApplication") && (f["opusApplication"] == "audio" || f["opusApplication"] == "voip" || f["opusApplication"] == "lowdelay")) s.OpusApplication = f["opusApplication"];
            s.OpusSignal = previous.OpusSignal;
            if (f.ContainsKey("opusSignal") && (f["opusSignal"] == "auto" || f["opusSignal"] == "voice" || f["opusSignal"] == "music")) s.OpusSignal = f["opusSignal"];
            s.OpusBandwidth = previous.OpusBandwidth;
            if (f.ContainsKey("opusBandwidth") && (f["opusBandwidth"] == "auto" || f["opusBandwidth"] == "narrowband" || f["opusBandwidth"] == "mediumband" || f["opusBandwidth"] == "wideband" || f["opusBandwidth"] == "superwideband" || f["opusBandwidth"] == "fullband")) s.OpusBandwidth = f["opusBandwidth"];
            s.OpusDtx = previous.OpusDtx;
            if (f.ContainsKey("opusDtx")) s.OpusDtx = f["opusDtx"] == "1" || f["opusDtx"].Equals("true", StringComparison.OrdinalIgnoreCase);
            s.OpusConstrainedVbr = previous.OpusConstrainedVbr;
            if (f.ContainsKey("opusConstrainedVbr")) s.OpusConstrainedVbr = f["opusConstrainedVbr"] == "1" || f["opusConstrainedVbr"].Equals("true", StringComparison.OrdinalIgnoreCase);
            s.Pcm16Dither = previous.Pcm16Dither;
            if (f.ContainsKey("pcm16Dither")) s.Pcm16Dither = f["pcm16Dither"] == "1" || f["pcm16Dither"].Equals("true", StringComparison.OrdinalIgnoreCase);
            s.Float32Clipping = previous.Float32Clipping;
            if (f.ContainsKey("float32Clipping") && (f["float32Clipping"] == "hard" || f["float32Clipping"] == "soft" || f["float32Clipping"] == "none")) s.Float32Clipping = f["float32Clipping"];
            s.RawGainTenths = previous.RawGainTenths;
            if (f.ContainsKey("rawGainTenths") && int.TryParse(f["rawGainTenths"], out v) && v >= -240 && v <= 240) s.RawGainTenths = v;
            string error;
            if (!s.Validate(out error)) return Error(error);
            // Re-negotiate the wire sample format when the target/backend changes.
            // Android AudioTrack accepts native float32 (code 33); legacy ALSA
            // receivers require S32_LE (code 32). Keep the previous value if the
            // phone cannot be queried right now.
            try
            {
                string host; int apiPort;
                if (Settings.TryEndpoint(s.ControlEndpoint, out host, out apiPort))
                {
                    string probeError;
                    string raw = Http("GET", "http://" + s.ControlEndpoint + "/api/status", null, 1200, out probeError);
                    object parsed = raw == null ? null : ParseJson(raw);
                    Dictionary<string, object> info = parsed as Dictionary<string, object>;
                    if (info != null && info.ContainsKey("backend"))
                    {
                        ApplyPhoneTransport(info, s);
                    }
                }
            }
            catch { }
            s.Save(configPath);
            string helper = Path.Combine(senderDir, "Ensure-StartupShortcut.ps1");
            ProcessResult sr = Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + helper + "\"" + (s.AutoStart ? "" : " -Disable"), 8000);
            Log("配置已保存。发送端重启=" + restart + "，登录自启=" + s.AutoStart);
            if (restart) { StopSender(); }
            if (restart && !micReceiver.IsEnabled) StartSender();
            return State();
        }

        private static Dictionary<string, object> Error(string error) { Dictionary<string, object> d = new Dictionary<string, object>(); d["ok"] = false; d["error"] = error; return d; }

        private static Dictionary<string, object> SetWindowsAutoStart(Dictionary<string, string> f)
        {
            bool enabled = f.ContainsKey("enabled") && (f["enabled"] == "1" || f["enabled"].Equals("true", StringComparison.OrdinalIgnoreCase));
            string helper = Path.Combine(senderDir, "Ensure-StartupShortcut.ps1");
            ProcessResult sr = Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + helper + "\"" + (enabled ? "" : " -Disable"), 8000);
            if (sr.ExitCode != 0) return Error("开机自启设置失败：" + (string.IsNullOrEmpty(sr.Err) ? sr.Out : sr.Err).Trim());
            if (File.Exists(startupLink) != enabled) return Error("开机自启快捷方式未按预期更新，请检查启动文件夹权限。");
            Settings s = Settings.Load(configPath);
            s.AutoStart = enabled;
            s.Save(configPath);
            Log(enabled ? "开机自启已开启。" : "开机自启已关闭。");
            return State();
        }

        private static Dictionary<string, object> StartMicReceiver()
        {
            try
            {
                if (IsSenderRunning())
                {
                    StopSender();
                    Log("手机麦克风开启，已停止Windows音频发送以避免回环。");
                }
            }
            catch (Exception ex) { Log("开启手机麦克风前停止发送器异常：" + ex.Message); }
            Settings s = Settings.Load(configPath);
            string phoneHost; int phoneControlPort;
            if (!Settings.TryEndpoint(s.ControlEndpoint, out phoneHost, out phoneControlPort))
                return Error("手机控制地址无效，请先保存正确的目标手机IP。");
            string error;
            if (!micReceiver.Start(phoneHost, out error)) return Error("开启手机麦克风失败：" + error);
            string probeError;
            string raw = Http("POST", "http://" + s.ControlEndpoint + "/api/mic/start", "port=4014", 2200, out probeError);
            Dictionary<string, object> reply = raw == null ? null : ParseJson(raw) as Dictionary<string, object>;
            if (reply == null)
                micReceiver.SetNotice("请在手机App首页点“开启手机麦克风”");
            else if (reply.ContainsKey("ok") && !Convert.ToBoolean(reply["ok"]))
                micReceiver.SetNotice("手机：" + Convert.ToString(reply.ContainsKey("error") ? reply["error"] : "无法开启麦克风"));
            Log("手机麦克风接收已开启。");
            return State();
        }

        private static Dictionary<string, object> StopMicReceiver()
        {
            Settings s = Settings.Load(configPath);
            string ignored;
            Http("POST", "http://" + s.ControlEndpoint + "/api/mic/stop", "", 1200, out ignored);
            micReceiver.Stop();
            return State();
        }

        private static void StopSender()
        {
            string pidFile = Path.Combine(logsDir, "sender-supervisor.pid");
            try { if (File.Exists(pidFile)) { int pid; if (int.TryParse(File.ReadAllText(pidFile).Trim(), out pid)) Process.GetProcessById(pid).Kill(); } } catch { }
            foreach (Process p in Process.GetProcessesByName("LanAudioSender")) { try { p.Kill(); } catch { } p.Dispose(); }
            try { if (File.Exists(pidFile)) File.Delete(pidFile); } catch { }
            // Process.Kill is asynchronous. Wait for the old sender to really
            // disappear before a restart; otherwise StartSender can see the
            // dying process, return "already running", and leave no sender.
            for (int i = 0; i < 40 && IsSenderRunning(); i++) Thread.Sleep(100);
            Log("发送端已停止。");
        }

        private static bool StartSender()
        {
            if (micReceiver.IsEnabled) return false;
            if (IsSenderRunning()) return true;
            Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + Path.Combine(senderDir, "run-sender.ps1") + "\"") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
            for (int i = 0; i < 40; i++) { Thread.Sleep(300); if (IsSenderRunning()) { Log("发送端已启动。"); return true; } }
            Log("发送端启动超时，请查看发送器日志。"); return false;
        }

        private static Dictionary<string, object> StartSenderResponse()
        {
            if (IsSenderRunning()) return State();
            if (micReceiver.IsEnabled) return Error("请先停止手机麦克风，再开始发送Windows音频。");
            // Starting after the phone moved to a new DHCP lease: a quick
            // probe/re-discovery avoids launching against a known-dead address.
            try { if (TryAutoRecoverTarget(false)) return State(); } catch { }
            // Apply the phone's latest codec/bitrate immediately before launch,
            // even if the 2-second background poll has not run yet.
            try
            {
                Settings pending = Settings.Load(configPath);
                string syncError;
                string syncRaw = Http("GET", "http://" + pending.ControlEndpoint + "/api/status", null, 1200, out syncError);
                Dictionary<string, object> syncInfo = syncRaw == null ? null : ParseJson(syncRaw) as Dictionary<string, object>;
                if (syncInfo != null)
                {
                    PhoneCache = syncInfo;
                    Settings beforeSync = Settings.Load(configPath);
                    ApplyPhoneTransport(syncInfo, pending);
                    if (pending.WireFormat != beforeSync.WireFormat || OpusTuningDiff(pending, beforeSync) || RawTuningDiff(pending, beforeSync))
                    {
                        pending.Save(configPath);
                        Log("发送前同步手机最新传输参数：格式=" + pending.WireFormat + "，Opus=" + pending.OpusBitrateKbps + "kbps。");
                    }
                }
            }
            catch { }
            Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + Path.Combine(senderDir, "run-sender.ps1") + "\"") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
            for (int i = 0; i < 40; i++) { Thread.Sleep(300); if (IsSenderRunning()) { Log("发送端已启动。"); return State(); } }
            Dictionary<string, object> d = State(); d["ok"] = false; d["error"] = "发送端未在预期时间内启动，请查看日志。"; return d;
        }

        private static Dictionary<string, object> SwitchOutput(Dictionary<string, string> f)
        {
            string mode = f.ContainsKey("mode") ? f["mode"] : "";
            string needle = mode == "cable" ? "CABLE Input" : "Realtek";
            ProcessResult r = Run(Path.Combine(senderDir, "SetDefaultAudio.exe"), "set \"" + needle + "\"", 8000);
            if (r.ExitCode != 0) return Error("切换默认输出失败：" + r.Err);
            if (mode == "cable") { if (!IsSenderRunning()) { Dictionary<string, object> started = StartSenderResponse(); if (!(bool)started["ok"]) return started; } Log("Windows 默认输出已切到虚拟声卡。"); }
            else { StopSender(); Log("已停止发送端并恢复 Realtek 本机扬声器。"); }
            return State();
        }

        private static void PlayTone()
        {
            string wav = Path.Combine(logsDir, "windows-default-test.wav");
            EnsureTestTone(wav);
            if (player != null) { try { player.Stop(); player.Dispose(); } catch { } }
            player = new System.Media.SoundPlayer(wav); player.Load(); player.Play();
            Log("正在通过 Windows 默认输出播放 8 秒测试音。");
        }

        private static void EnsureTestTone(string path)
        {
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length > 44) return;
                const int rate = 48000, seconds = 8, channels = 2;
                int samples = rate * seconds;
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
                using (BinaryWriter w = new BinaryWriter(fs))
                {
                    w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + samples * channels * 2);
                    w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1);
                    w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2);
                    w.Write((short)(channels * 2)); w.Write((short)16);
                    w.Write(Encoding.ASCII.GetBytes("data")); w.Write(samples * channels * 2);
                    for (int i = 0; i < samples; i++)
                    {
                        short v = (short)(Math.Sin(2 * Math.PI * 440.0 * i / rate) * 5500);
                        w.Write(v); w.Write(v);
                    }
                }
            }
            catch (Exception ex) { Log("测试音生成失败: " + ex.Message); }
        }

        private static Dictionary<string, object> PhoneCache;

        private static string Http(string method, string url, string body, int timeout, out string error)
        {
            error = null;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url); req.Method = method; req.Proxy = null; req.Timeout = timeout; req.ReadWriteTimeout = timeout; req.KeepAlive = false;
                if (body != null) { byte[] b = Encoding.UTF8.GetBytes(body); req.ContentType = "application/x-www-form-urlencoded"; req.ContentLength = b.Length; using (Stream s = req.GetRequestStream()) s.Write(b, 0, b.Length); }
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse()) using (Stream s = res.GetResponseStream()) using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        private static object ParseJson(string json) { try { return Json.DeserializeObject(json); } catch { return null; } }

        // Capability-based wire selection. The root AudioTrack/ALSA receivers
        // keep their tested formats. The root-free APK supports the lower-rate
        // PCM16 profile, which halves network load and is its default.
        private static string PreferredWire(Dictionary<string, object> info)
        {
            if (info == null || !info.ContainsKey("backend")) return null;
            string backend = Convert.ToString(info["backend"]);
            if (backend == "alsa") return "s32";
            if (backend == "android") return "opus";
            return null;
        }

        // Keep an explicit user choice (for example PCM16/FLOAT32 presets)
        // when the connected receiver advertises it. Only fall back to the
        // receiver's safe default when that format is unsupported.
        private static string ResolveWire(Dictionary<string, object> info, string requested)
        {
            string preferred = PreferredWire(info);
            if (preferred == null) return requested;
            object prefObj;
            if (info.TryGetValue("preferred_wire_format", out prefObj) && prefObj != null)
            {
                string phonePref = Convert.ToString(prefObj);
                if (!string.IsNullOrEmpty(phonePref)) requested = phonePref;
            }
            // Current product offers only Opus and raw FLOAT32. Never
            // re-negotiate to legacy PCM/FLOAT16/FLOAT64 choices.
            if (requested != "opus" && requested != "float32") requested = null;
            if (!string.IsNullOrEmpty(requested) && info.ContainsKey("supported_wire_formats"))
            {
                System.Collections.IEnumerable list = info["supported_wire_formats"] as System.Collections.IEnumerable;
                if (list != null && !(info["supported_wire_formats"] is string))
                    foreach (object item in list) if (Convert.ToString(item) == requested) return requested;
            }
            return preferred;
        }

        private static bool IsStandardRate(string text)
        {
            int value;
            if (!int.TryParse(text, out value)) return false;
            switch (value)
            {
                case 8000: case 11025: case 12000: case 16000: case 22050: case 24000: case 32000:
                case 44100: case 48000: case 64000: case 88200: case 96000: case 128000:
                case 176400: case 192000: case 352800: case 384000: case 705600: case 768000: return true;
                default: return false;
            }
        }
        private static bool IsStandardRate(int value) { return IsStandardRate(value.ToString()); }

        private static int PhoneInt(Dictionary<string, object> info, string key, int min, int max, int fallback)
        {
            if (info == null || !info.ContainsKey(key)) return fallback;
            try { int n = Convert.ToInt32(info[key]); return n >= min && n <= max ? n : fallback; } catch { return fallback; }
        }

        private static bool PhoneBool(Dictionary<string, object> info, string key, bool fallback)
        {
            if (info == null || !info.ContainsKey(key) || info[key] == null) return fallback;
            object raw = info[key];
            try { return raw is bool ? (bool)raw : Convert.ToInt32(raw) != 0; } catch { return fallback; }
        }

        private static void ApplyPhoneTransport(Dictionary<string, object> info, Settings s)
        {
            s.WireFormat = ResolveWire(info, s.WireFormat);
            s.OpusBitrateKbps = PhoneInt(info, "preferred_opus_bitrate_kbps", 16, 256, s.OpusBitrateKbps);
            s.OpusComplexity = PhoneInt(info, "preferred_opus_complexity", 0, 10, s.OpusComplexity);
            s.OpusVbr = PhoneBool(info, "preferred_opus_vbr", s.OpusVbr);
            s.OpusFec = PhoneBool(info, "preferred_opus_fec", s.OpusFec);
            s.OpusLossPercent = PhoneInt(info, "preferred_opus_loss_percent", 0, 100, s.OpusLossPercent);
            string app = info != null && info.ContainsKey("preferred_opus_application") ? Convert.ToString(info["preferred_opus_application"]) : "";
            if (app == "audio" || app == "voip" || app == "lowdelay") s.OpusApplication = app;
            string sig = info != null && info.ContainsKey("preferred_opus_signal") ? Convert.ToString(info["preferred_opus_signal"]) : "";
            if (sig == "auto" || sig == "voice" || sig == "music") s.OpusSignal = sig;
            string bw = info != null && info.ContainsKey("preferred_opus_bandwidth") ? Convert.ToString(info["preferred_opus_bandwidth"]) : "";
            if (bw == "auto" || bw == "narrowband" || bw == "mediumband" || bw == "wideband" || bw == "superwideband" || bw == "fullband") s.OpusBandwidth = bw;
            s.OpusDtx = PhoneBool(info, "preferred_opus_dtx", s.OpusDtx);
            s.OpusConstrainedVbr = PhoneBool(info, "preferred_opus_constrained_vbr", s.OpusConstrainedVbr);
            s.Pcm16Dither = PhoneBool(info, "preferred_pcm16_dither", s.Pcm16Dither);
            string clip = info != null && info.ContainsKey("preferred_float32_clipping") ? Convert.ToString(info["preferred_float32_clipping"]) : "";
            if (clip == "hard" || clip == "soft" || clip == "none") s.Float32Clipping = clip;
            s.RawGainTenths = PhoneInt(info, "preferred_raw_gain_tenths", -240, 240, s.RawGainTenths);
        }

        private static bool OpusTuningDiff(Settings a, Settings b)
        {
            return a.OpusBitrateKbps != b.OpusBitrateKbps || a.OpusComplexity != b.OpusComplexity || a.OpusVbr != b.OpusVbr ||
                a.OpusFec != b.OpusFec || a.OpusLossPercent != b.OpusLossPercent || a.OpusApplication != b.OpusApplication ||
                a.OpusSignal != b.OpusSignal || a.OpusBandwidth != b.OpusBandwidth || a.OpusDtx != b.OpusDtx || a.OpusConstrainedVbr != b.OpusConstrainedVbr;
            // Raw-format controls are compared separately by RawTuningDiff.
        }

        private static bool RawTuningDiff(Settings a, Settings b)
        {
            return a.Pcm16Dither != b.Pcm16Dither || a.Float32Clipping != b.Float32Clipping || a.RawGainTenths != b.RawGainTenths;
        }

        private static Dictionary<string, object> PhoneStatus(Dictionary<string, string> q)
        {
            string endpoint = q.ContainsKey("endpoint") ? q["endpoint"] : "";
            string h; int p; if (!Settings.TryEndpoint(endpoint, out h, out p)) return Error("手机控制地址格式错误。");
            string err; string raw = Http("GET", "http://" + endpoint + "/api/status", null, 2500, out err);
            if (raw == null) { PhoneCache = null; return Error("无法连接手机模块控制 API：" + err); }
            object parsed = ParseJson(raw); if (!(parsed is Dictionary<string, object>)) return Error("手机返回的数据格式无效。");
            PhoneCache = (Dictionary<string, object>)parsed;
            Dictionary<string, object> r = Ok(); r["status"] = parsed; return r;
        }

        private static Dictionary<string, object> PhoneLatency(Dictionary<string, string> f)
        {
            string endpoint = f.ContainsKey("endpoint") ? f["endpoint"] : "";
            int latency; if (!f.ContainsKey("latencyMs") || !int.TryParse(f["latencyMs"], out latency) || latency < 50 || latency > 1000) return Error("延迟必须在 50–1000 ms 之间。");
            string err; string raw = Http("POST", "http://" + endpoint + "/api/config", "latency_ms=" + latency, 4000, out err);
            if (raw == null) return Error("写入手机模块失败：" + err);
            Log("已向手机写入接收延迟 " + latency + " ms，接收端正在重启。");
            Thread.Sleep(3300);
            Dictionary<string, object> status = PhoneStatus(new Dictionary<string, string> { { "endpoint", endpoint } });
            if (!(bool)status["ok"]) return status;
            status["appliedLatencyMs"] = latency; return status;
        }

        private static Dictionary<string, object> PhoneOutput(Dictionary<string, string> f)
        {
            string endpoint = f.ContainsKey("endpoint") ? f["endpoint"] : "";
            string device = f.ContainsKey("device") && f["device"].Trim().Length > 0 ? f["device"].Trim() : "auto";
            string format = f.ContainsKey("format") && f["format"].Trim().Length > 0 ? f["format"].Trim() : "auto";
            string rate = f.ContainsKey("rate") && f["rate"].Trim().Length > 0 ? f["rate"].Trim() : "auto";
            string channels = f.ContainsKey("channels") && f["channels"].Trim().Length > 0 ? f["channels"].Trim() : "auto";
            string policy = f.ContainsKey("policy") && f["policy"].Trim().Length > 0 ? f["policy"].Trim() : "source";
            if (policy != "source" && policy != "max") return Error("输出策略必须是 source 或 max。");
            string backend = f.ContainsKey("backend") && f["backend"].Trim().Length > 0 ? f["backend"].Trim() : "android";
            if (backend != "android" && backend != "alsa") return Error("手机输出后端必须是 android 或 alsa。");
            string[] formats = { "auto", "S16_LE", "S24_LE", "S24_3LE", "S32_LE", "S32_BE" };
            if (!formats.Contains(format)) return Error("不支持的强制格式：" + format);
            int rv, cv;
            if (rate != "auto" && (!int.TryParse(rate, out rv) || rv < 8000 || rv > 384000)) return Error("采样率应为 auto 或 8000–384000。");
            if (channels != "auto" && (!int.TryParse(channels, out cv) || cv < 1 || cv > 8)) return Error("声道数应为 auto 或 1–8。");
            // The phone agent accepts raw ALSA device IDs such as hw:1,0 and
            // plughw:1,0. Escaping the colon/comma made it reject the field.
            string body = "device=" + device + "&format=" + Uri.EscapeDataString(format) + "&rate=" + Uri.EscapeDataString(rate) + "&channels=" + Uri.EscapeDataString(channels) + "&policy=" + Uri.EscapeDataString(policy) + "&backend=" + Uri.EscapeDataString(backend);
            string err; string raw = Http("POST", "http://" + endpoint + "/api/config", body, 4000, out err);
            if (raw == null) return Error("写入手机输出参数失败：" + err);
            Log("已向手机写入输出参数：device=" + device + ", format=" + format + ", rate=" + rate + ", channels=" + channels + ", policy=" + policy + "；接收端重启中。");
            Thread.Sleep(3300);
            Dictionary<string, object> status = PhoneStatus(new Dictionary<string, string> { { "endpoint", endpoint } });
            if ((bool)status["ok"])
            {
                status["appliedOutput"] = device + " / " + format + " / " + rate + " / " + channels + " / " + policy;
                Settings wire = Settings.Load(configPath);
                Dictionary<string, object> phoneInfo = status.ContainsKey("status")
                    ? status["status"] as Dictionary<string, object> : status;
                string wantedWire = PreferredWire(phoneInfo);
                if (wantedWire == null) wantedWire = backend == "android" ? "opus" : "s32";
                if (wire.WireFormat != wantedWire)
                {
                    wire.WireFormat = wantedWire;
                    wire.Save(configPath);
                    StopSender();
                    StartSender();
                    Log("网络 PCM 格式随手机后端切换为 " + wantedWire);
                }
            }
            return status;
        }

        private static int IntValue(Dictionary<string, string> map, string key, int fallback)
        {
            string text; int value;
            return map != null && map.TryGetValue(key, out text) && int.TryParse(text, out value) ? value : fallback;
        }

        private static Dictionary<string, string> EndpointInfo(string deviceName)
        {
            Dictionary<string, string> map = new Dictionary<string, string>();
            string helper = Path.Combine(senderDir, "LanAudioEndpoint.exe");
            if (!File.Exists(helper)) return map;
            ProcessResult r = Run(helper, "get \"" + (deviceName ?? "").Replace("\"", "\\\"") + "\"", 3000);
            foreach (string line in (r.Out ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) map[line.Substring(0, eq)] = line.Substring(eq + 1).Trim();
            }
            return map;
        }

        // Background target recovery. Only acts after the running sender's
        // current phone endpoint fails two consecutive probes. Discovery
        // considers only LAN Audio Receiver APK responders, then rewrites
        // destination/controlEndpoint and restarts the sender at the new DHCP
        // address. No manual IP edit is needed.
        private static void PhoneHealthLoop()
        {
            int failures = 0;
            while (running)
            {
                Thread.Sleep(2000);
                if (!running) break;
                Settings s = Settings.Load(configPath);
                string probeError;
                string raw = Http("GET", "http://" + s.ControlEndpoint + "/api/status", null, 1200, out probeError);
                if (raw != null)
                {
                    failures = 0;
                    // Keep the receiver snapshot fresh even while the Windows
                    // sender is stopped. The UI reads /api/state, so a stale or
                    // empty cache made a healthy phone look disconnected.
                    Dictionary<string, object> liveInfo = ParseJson(raw) as Dictionary<string, object>;
                    PhoneCache = liveInfo;
                    if (liveInfo == null) continue;
                    // The integrated APK can switch between AudioTrack/Opus
                    // and optional root ALSA/S32 while its HTTP endpoint stays
                    // online. Follow the advertised backend even without a
                    // network outage.
                    Settings proposed = Settings.Load(configPath);
                    ApplyPhoneTransport(liveInfo, proposed);
                    bool tuningChanged = proposed.WireFormat != s.WireFormat || OpusTuningDiff(proposed, s) || RawTuningDiff(proposed, s);
                    if (tuningChanged)
                    {
                        lock (RecoveryLock)
                        {
                            Settings live = Settings.Load(configPath);
                            ApplyPhoneTransport(liveInfo, live);
                            if ((live.WireFormat != s.WireFormat || OpusTuningDiff(live, s) || RawTuningDiff(live, s)) && live.ControlEndpoint == s.ControlEndpoint)
                            {
                                live.Save(configPath);
                                Log("手机App传输参数变化，自动重协商：格式=" + live.WireFormat + "，Opus=" + live.OpusBitrateKbps + "kbps/complexity" + live.OpusComplexity + "/" + (live.OpusVbr ? "VBR" : "CBR") + "/FEC=" + (live.OpusFec ? "on" : "off") + "/loss" + live.OpusLossPercent + "%。");
                                // Persist negotiated format even while stopped;
                                // only restart an already-running sender.
                                if (IsSenderRunning())
                                {
                                    StopSender();
                                    StartSender();
                                }
                            }
                        }
                    }
                    continue;
                }
                PhoneCache = null;
                if (!IsSenderRunning()) { failures = 0; continue; }
                failures++;
                if (failures < 2) continue;
                failures = 0;
                Log("自动恢复：手机目标 " + s.ControlEndpoint + " 连续无响应，开始局域网重新发现。");
                try
                {
                    if (TryAutoRecoverTarget(true)) Log("自动恢复成功，发送端已使用新的手机地址重启。");
                    else Log("自动恢复未找到可用的新APK地址，将继续保留原目标并重试。");
                }
                catch (Exception ex) { Log("自动恢复异常：" + ex.Message); }
            }
        }
        private static bool TryAutoRecoverTarget(bool requireSender)
        {
            lock (RecoveryLock)
            {
                if (requireSender && !IsSenderRunning()) return false;
                Settings before = Settings.Load(configPath);
                string err;
                string current = Http("GET", "http://" + before.ControlEndpoint + "/api/status", null, 1200, out err);
                if (current != null) return false; // reachable: never churn a working target
                Settings probe = Settings.Load(configPath);
                string adb = Path.Combine(root, ".tools", "platform-tools", "adb.exe");
                string h; int p; Settings.TryEndpoint(probe.ControlEndpoint, out h, out p);
                DiscoveryResult found = DeviceDiscovery.Discover(adb, probe.ControlEndpoint, p, true);
                if (found.PhoneIp.Length == 0 || string.IsNullOrEmpty(found.AdbEndpoint)) return false;
                // Automatic recovery may only choose a LAN Audio Receiver APK.
                // Obsolete standalone root modules are not discovered at all.
                if (!found.IsApk) return false;
                string wantedWire = probe.WireFormat;
                try
                {
                    string recErr;
                    string recRaw = Http("GET", "http://" + found.AdbEndpoint + "/api/status", null, 1500, out recErr);
                    Dictionary<string, object> recInfo = recRaw == null ? null : ParseJson(recRaw) as Dictionary<string, object>;
                    string resolved = ResolveWire(recInfo, wantedWire);
                    if (!string.IsNullOrEmpty(resolved)) wantedWire = resolved;
                }
                catch { }
                bool changed = probe.Destination != found.PhoneIp || probe.ControlEndpoint != found.AdbEndpoint || probe.WireFormat != wantedWire;
                probe.Destination = found.PhoneIp; probe.ControlEndpoint = found.AdbEndpoint; probe.WireFormat = wantedWire;
                probe.Save(configPath);
                Log("自动发现选中 LAN Audio Receiver APK：" + probe.Destination + " / " + probe.ControlEndpoint + " / " + wantedWire);
                if (changed)
                {
                    StopSender();
                    bool started = StartSender();
                    if (!started) Log("新目标已保存，但发送端启动超时。");
                }
                return changed;
            }
        }

        private static Dictionary<string, object> DiscoverList()
        {
            Settings before = Settings.Load(configPath);
            string adb = Path.Combine(root, ".tools", "platform-tools", "adb.exe");
            string h; int p; Settings.TryEndpoint(before.ControlEndpoint, out h, out p);
            DiscoveryResult scan = DeviceDiscovery.Discover(adb, before.ControlEndpoint, p, true);
            List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();
            foreach (DiscoveredDevice found in scan.Devices)
            {
                Dictionary<string, object> item = new Dictionary<string, object>();
                item["ip"] = found.Ip; item["endpoint"] = found.Endpoint; item["kind"] = "LAN Audio Receiver APK";
                item["isApk"] = found.IsApk;
                string name = "LAN Audio Receiver APK";
                string detail = found.Endpoint;
                try
                {
                    string err;
                    string raw = Http("GET", "http://" + found.Endpoint + "/api/status", null, 1200, out err);
                    Dictionary<string, object> info = raw == null ? null : ParseJson(raw) as Dictionary<string, object>;
                    if (info != null)
                    {
                        string backend = Convert.ToString(info.ContainsKey("backend") ? info["backend"] : "android");
                        string profile = Convert.ToString(info.ContainsKey("transport_profile") ? info["transport_profile"] : "");
                        string route = Convert.ToString(info.ContainsKey("preferred_route") ? info["preferred_route"] : "");
                        bool present = info.ContainsKey("pcm_present") && Convert.ToBoolean(info["pcm_present"]);
                        detail = (present ? "USB DAC 已连接" : "未检测到 USB DAC") + "，" + backend + (profile.Length > 0 ? "，" + profile : "") + (route.Length > 0 ? "，" + route : "");
                        if (info.ContainsKey("version")) name += "  " + Convert.ToString(info["version"]);
                    }
                }
                catch { detail = found.Endpoint + "，状态暂不可读"; }
                item["name"] = name; item["detail"] = detail; item["saved"] = found.Endpoint == before.ControlEndpoint;
                items.Add(item);
            }
            Dictionary<string, object> ok = Ok();
            ok["count"] = items.Count; ok["devices"] = items.ToArray();
            ok["message"] = items.Count == 0 ? scan.Message : "发现 " + items.Count + " 台接收端，请手动选择目标。";
            return ok;
        }

        private static Dictionary<string, object> SelectDiscovered(Dictionary<string, string> f)
        {
            string endpoint = f.ContainsKey("endpoint") ? f["endpoint"].Trim() : "";
            string host; int port;
            if (!Settings.TryEndpoint(endpoint, out host, out port)) return Error("设备地址格式无效。");
            string err;
            string raw = Http("GET", "http://" + endpoint + "/api/status", null, 1800, out err);
            Dictionary<string, object> info = raw == null ? null : ParseJson(raw) as Dictionary<string, object>;
            if (info == null || !info.ContainsKey("backend")) return Error("该设备当前无法确认接收端身份，未切换目标：" + err);
            Settings before = Settings.Load(configPath);
            Dictionary<string, string> form = new Dictionary<string, string>();
            form["destination"] = host; form["port"] = before.Port.ToString(); form["captureDevice"] = before.CaptureDevice;
            form["captureBufferMs"] = before.CaptureBufferMs.ToString(); form["receiverLatencyMs"] = before.ReceiverLatencyMs.ToString();
            form["controlEndpoint"] = endpoint; form["autoStart"] = before.AutoStart ? "1" : "0"; form["wireFormat"] = before.WireFormat;
            Dictionary<string, object> selected = SaveWindows(form, true);
            if (selected.ContainsKey("ok") && !Convert.ToBoolean(selected["ok"])) return selected;
            Log("手动选择发现设备：" + endpoint + " / " + before.WireFormat);
            selected["message"] = "已手动选择 " + endpoint + " 并应用发送配置。";
            return selected;
        }

        private static Dictionary<string, object> DiscoverAndSave()
        {
            lock (RecoveryLock)
            {
            Settings before = Settings.Load(configPath);
            // Do not switch away from an already reachable preferred APK just
            // because another phone's faster broadcast reply arrived first.
            string existingError;
            string existingRaw = Http("GET", "http://" + before.ControlEndpoint + "/api/status", null, 1200, out existingError);
            Dictionary<string, object> existingInfo = existingRaw == null ? null : ParseJson(existingRaw) as Dictionary<string, object>;
            if (PreferredWire(existingInfo) == "opus")
            {
                Dictionary<string, object> keep = Ok();
                keep["message"] = "当前已连接免root APK（优先），无需切换。";
                keep["phoneIp"] = before.Destination; keep["controlEndpoint"] = before.ControlEndpoint;
                keep["discovered"] = true; keep["senderRunning"] = IsSenderRunning(); keep["config"] = before;
                return keep;
            }
            string adb = Path.Combine(root, ".tools", "platform-tools", "adb.exe");
            string h; int p; Settings.TryEndpoint(before.ControlEndpoint, out h, out p);
            DiscoveryResult found = DeviceDiscovery.Discover(adb, before.ControlEndpoint, p, true);
            Dictionary<string, object> r = Ok();
            r["message"] = found.Message; r["phoneIp"] = found.PhoneIp; r["controlEndpoint"] = found.AdbEndpoint; r["discovered"] = found.PhoneIp.Length > 0;
            if (found.PhoneIp.Length > 0)
            {
                string wantedWire = before.WireFormat;
                if (!string.IsNullOrEmpty(found.AdbEndpoint))
                {
                    string err;
                    string foundRaw = Http("GET", "http://" + found.AdbEndpoint + "/api/status", null, 1500, out err);
                    Dictionary<string, object> info = foundRaw == null ? null : ParseJson(foundRaw) as Dictionary<string, object>;
                    string resolved = ResolveWire(info, wantedWire);
                    if (!string.IsNullOrEmpty(resolved)) wantedWire = resolved;
                }
                bool changed = before.Destination != found.PhoneIp || before.ControlEndpoint != found.AdbEndpoint || before.WireFormat != wantedWire;
                before.Destination = found.PhoneIp;
                if (!string.IsNullOrEmpty(found.AdbEndpoint)) before.ControlEndpoint = found.AdbEndpoint;
                before.WireFormat = wantedWire;
                before.Save(configPath);
                Log("自动发现选中 LAN Audio Receiver APK：" + found.PhoneIp + " / " + before.ControlEndpoint + " / " + wantedWire);
                if (changed && IsSenderRunning()) { StopSender(); StartSender(); Log("手机 IP 改变，发送端已按新地址重启。"); }
                r["config"] = Settings.Load(configPath);
            }
            r["senderRunning"] = IsSenderRunning();
            return r;
            }
        }

        private static void ServeStatic(NetworkStream stream, string path)
        {
            if (path == "/") path = "/index.html";
            string relative = Uri.UnescapeDataString(path.TrimStart('/')).Replace('/', Path.DirectorySeparatorChar);
            string full = Path.GetFullPath(Path.Combine(webDir, relative));
            if (!full.StartsWith(Path.GetFullPath(webDir), StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) { Send(stream, 404, "text/plain; charset=utf-8", "Not Found"); return; }
            string ext = Path.GetExtension(full).ToLowerInvariant();
            string mime = ext == ".html" ? "text/html; charset=utf-8" : ext == ".css" ? "text/css; charset=utf-8" : ext == ".js" ? "application/javascript; charset=utf-8" : ext == ".svg" ? "image/svg+xml" : ext == ".png" ? "image/png" : "application/octet-stream";
            Send(stream, 200, mime, File.ReadAllText(full, Encoding.UTF8));
        }

        private static void Send(NetworkStream stream, int status, string mime, string body)
        {
            byte[] data = Encoding.UTF8.GetBytes(body ?? "");
            string reason = status == 200 ? "OK" : status == 404 ? "Not Found" : status == 400 ? "Bad Request" : status == 405 ? "Method Not Allowed" : "Error";
            string head = "HTTP/1.1 " + status + " " + reason + "\r\nContent-Type: " + mime + "\r\nContent-Length: " + data.Length + "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(head);
            try { stream.Write(hb, 0, hb.Length); stream.Write(data, 0, data.Length); stream.Flush(); } catch { }
        }
    }
}

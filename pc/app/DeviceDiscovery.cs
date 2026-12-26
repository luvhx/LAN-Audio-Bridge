using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Link3AudioCenter.DeviceDetection
{
    public sealed class DiscoveryResult
    {
        public string LanInterfaces = "";
        public readonly List<string> Candidates = new List<string>();
        public string PhoneIp = "";
        public string AdbEndpoint = "";
        public bool AdbConnected;
        public string Message = "";

        public string ToKeyValues()
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("LAN_INTERFACES=" + LanInterfaces);
            b.AppendLine("CANDIDATE_COUNT=" + Candidates.Count);
            foreach (string candidate in Candidates) b.AppendLine("CANDIDATE=" + candidate);
            b.AppendLine("PHONE_IP=" + PhoneIp);
            // Keep the legacy field names for run-sender.ps1. ADB is not used
            // by the generic program; this is the TCP control endpoint now.
            b.AppendLine("ADB_ENDPOINT=" + AdbEndpoint);
            b.AppendLine("CONTROL_ENDPOINT=" + AdbEndpoint);
            b.AppendLine("ADB_CONNECTED=" + (AdbConnected ? "1" : "0"));
            b.AppendLine("API_ONLINE=" + (AdbConnected ? "1" : "0"));
            b.AppendLine("MESSAGE=" + Message.Replace("\r", " ").Replace("\n", " "));
            return b.ToString();
        }
    }

    internal sealed class CommandOutput
    {
        public int ExitCode = -1;
        public string StdOut = "";
        public string StdErr = "";
    }

    /// <summary>
    /// Finds LAN Audio Bridge phones on the local network. No Windows Mobile
    /// Hotspot control is used. The preferred path is a UDP broadcast to 4012;
    /// the fallback enumerates active LAN interfaces and probes TCP 4011.
    /// </summary>
    public static class DeviceDiscovery
    {
        private const int DiscoveryPort = 4012;
        private const int ApiPort = 4011;

        public static DiscoveryResult Discover(string adbPath, string savedEndpoint, int savedPort, bool fastMode)
        {
            DiscoveryResult result = new DiscoveryResult();
            List<string> interfaces = GetLanAddresses(out result.LanInterfaces);

            // Primary: phone module answers a LAN broadcast, independent of ARP
            // cache, DHCP lease and Windows hotspot state.
            string broadcastIp;
            int controlPort;
            if (TryUdpBroadcastDiscover(out broadcastIp, out controlPort))
            {
                result.PhoneIp = broadcastIp;
                result.AdbEndpoint = broadcastIp + ":" + controlPort;
                result.AdbConnected = true;
                result.Message = "已通过局域网广播发现 LAN Audio Bridge 手机模块。";
                return result;
            }

            // Fallback for networks that filter broadcast: local ARP/neighbors
            // plus a short ping sweep, then probe the module's HTTP status API.
            List<string> candidates = GetNeighbors(interfaces);
            if (candidates.Count == 0)
            {
                foreach (string local in interfaces) PingSweep(local);
                Thread.Sleep(300);
                candidates = GetNeighbors(interfaces);
            }
            result.Candidates.AddRange(candidates);
            foreach (string candidate in candidates)
            {
                if (TryLink3Api(candidate, ApiPort))
                {
                    result.PhoneIp = candidate;
                    result.AdbEndpoint = candidate + ":" + ApiPort;
                    result.AdbConnected = true;
                    result.Message = "已在局域网客户端中发现 LAN Audio Bridge 控制 API。";
                    return result;
                }
            }
            if (candidates.Count == 1)
            {
                result.PhoneIp = candidates[0];
                result.AdbEndpoint = candidates[0] + ":" + ApiPort;
                result.Message = "已发现局域网设备 " + candidates[0] + "，但 LAN Audio Bridge 控制 API（TCP " + ApiPort + "）无响应。请确认手机模块已安装并运行。";
            }
            else if (candidates.Count > 1)
            {
                result.Message = "局域网发现多个设备，但 LAN Audio Bridge 控制 API（TCP " + ApiPort + "）无响应。";
            }
            else
            {
                result.Message = "未发现手机模块。请确认手机连接到与电脑相同的局域网，并且 LAN Audio Bridge 模块正在运行。";
            }
            return result;
        }

        private static List<string> GetLanAddresses(out string summary)
        {
            List<string> addresses = new List<string>();
            List<string> labels = new List<string>();
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (info.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] b = info.Address.GetAddressBytes();
                        bool privateAddress = b[0] == 10 ||
                                              (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                                              (b[0] == 192 && b[1] == 168);
                        if (!privateAddress) continue; // excludes Tailscale/CGNAT and public adapters
                        string text = info.Address.ToString();
                        if (!addresses.Contains(text))
                        {
                            addresses.Add(text);
                            labels.Add(nic.Name + "=" + text + "/" + info.PrefixLength);
                        }
                    }
                }
            }
            catch { }
            summary = string.Join(";", labels.ToArray());
            return addresses;
        }

        private static bool TryUdpBroadcastDiscover(out string phoneIp, out int controlPort)
        {
            phoneIp = "";
            controlPort = ApiPort;
            UdpClient client = null;
            try
            {
                client = new UdpClient(AddressFamily.InterNetwork);
                client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                client.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
                client.EnableBroadcast = true;
                client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Broadcast, true);
                byte[] query = Encoding.ASCII.GetBytes("LINK3_DISCOVER");
                List<IPEndPoint> targets = new List<IPEndPoint>();
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (info.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] b = info.Address.GetAddressBytes();
                        bool privateAddress = b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
                        if (!privateAddress) continue;
                        byte[] mask = info.IPv4Mask.GetAddressBytes();
                        byte[] broadcast = new byte[4];
                        for (int i = 0; i < 4; i++) broadcast[i] = (byte)(b[i] | (byte)~mask[i]);
                        IPEndPoint endpoint = new IPEndPoint(new IPAddress(broadcast), DiscoveryPort);
                        if (!targets.Any(delegate(IPEndPoint e) { return e.Address.Equals(endpoint.Address); })) targets.Add(endpoint);
                    }
                }
                if (targets.Count == 0) targets.Add(new IPEndPoint(IPAddress.Broadcast, DiscoveryPort));
                foreach (IPEndPoint target in targets) client.Send(query, query.Length, target);
                client.Client.ReceiveTimeout = 250;
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(1700);
                while (DateTime.UtcNow < deadline)
                {
                    try
                    {
                        IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                        byte[] reply = client.Receive(ref remote);
                        string text = Encoding.UTF8.GetString(reply);
                        if (text.IndexOf("\"service\":\"link3-audio-bridge\"", StringComparison.Ordinal) < 0) continue;
                        phoneIp = remote.Address.ToString();
                        Match portMatch = Regex.Match(text, "\"control_port\"\\s*:\\s*(\\d+)");
                        if (portMatch.Success)
                        {
                            int parsed;
                            if (int.TryParse(portMatch.Groups[1].Value, out parsed)) controlPort = parsed;
                        }
                        return true;
                    }
                    catch (SocketException) { /* receive timeout, keep waiting until deadline */ }
                }
            }
            catch { }
            finally
            {
                if (client != null) { try { client.Close(); } catch { } }
            }
            return false;
        }

        private static List<string> GetNeighbors(List<string> localAddresses)
        {
            List<string> found = new List<string>();
            try
            {
                CommandOutput output = Exec("arp.exe", "-a", 5000);
                Regex row = new Regex(@"^\s*(\d{1,3}(?:\.\d{1,3}){3})\s+([0-9a-fA-F]{2}(?:[-:][0-9a-fA-F]{2}){5})\s+", RegexOptions.Multiline);
                foreach (Match match in row.Matches(output.StdOut))
                {
                    IPAddress address;
                    if (!IPAddress.TryParse(match.Groups[1].Value, out address)) continue;
                    byte[] bytes = address.GetAddressBytes();
                    bool inLan = localAddresses.Any(delegate(string local)
                    {
                        byte[] lb = IPAddress.Parse(local).GetAddressBytes();
                        return lb[0] == bytes[0] && lb[1] == bytes[1] && lb[2] == bytes[2] && local != address.ToString();
                    });
                    if (!inLan || bytes[3] == 0 || bytes[3] == 255) continue;
                    string mac = match.Groups[2].Value.ToUpperInvariant();
                    if (mac.StartsWith("FF-FF-FF") || mac.StartsWith("01-00-5E")) continue;
                    if (!found.Contains(address.ToString())) found.Add(address.ToString());
                }
            }
            catch { }
            found.Sort(delegate(string a, string b) { return CompareIpv4(a, b); });
            return found;
        }

        private static int CompareIpv4(string a, string b)
        {
            byte[] aa = IPAddress.Parse(a).GetAddressBytes();
            byte[] bb = IPAddress.Parse(b).GetAddressBytes();
            for (int i = 0; i < 4; i++)
            {
                int diff = aa[i].CompareTo(bb[i]);
                if (diff != 0) return diff;
            }
            return 0;
        }

        private static void PingSweep(string localAddress)
        {
            try
            {
                byte[] bytes = IPAddress.Parse(localAddress).GetAddressBytes();
                List<Ping> pings = new List<Ping>();
                List<Task> tasks = new List<Task>();
                for (int host = 1; host <= 254; host++)
                {
                    if (host == bytes[3]) continue;
                    byte[] target = new byte[] { bytes[0], bytes[1], bytes[2], (byte)host };
                    Ping ping = new Ping();
                    pings.Add(ping);
                    try { tasks.Add(ping.SendPingAsync(new IPAddress(target).ToString(), 300)); }
                    catch { }
                }
                try { Task.WaitAll(tasks.ToArray(), 5000); } catch { }
                foreach (Ping ping in pings) { try { ping.Dispose(); } catch { } }
            }
            catch { }
        }

        private static bool TryLink3Api(string address, int port)
        {
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create("http://" + address + ":" + port + "/api/status");
                request.Method = "GET";
                request.Proxy = null;
                request.Timeout = 1500;
                request.ReadWriteTimeout = 1500;
                request.KeepAlive = false;
                using (WebResponse response = request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string json = reader.ReadToEnd();
                    return json.IndexOf("\"ok\":true", StringComparison.Ordinal) >= 0 &&
                           json.IndexOf("\"version\"", StringComparison.Ordinal) >= 0;
                }
            }
            catch { return false; }
        }

        internal static CommandOutput Exec(string fileName, string arguments, int timeoutMs)
        {
            CommandOutput result = new CommandOutput();
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = fileName;
                info.Arguments = arguments;
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                info.StandardOutputEncoding = Encoding.UTF8;
                info.StandardErrorEncoding = Encoding.UTF8;
                using (Process process = Process.Start(info))
                {
                    Task<string> stdout = process.StandardOutput.ReadToEndAsync();
                    Task<string> stderr = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(timeoutMs))
                    {
                        try { process.Kill(); } catch { }
                        try { process.WaitForExit(1000); } catch { }
                        result.ExitCode = -1;
                    }
                    else result.ExitCode = process.ExitCode;
                    try { result.StdOut = stdout.GetAwaiter().GetResult(); } catch { }
                    try { result.StdErr = stderr.GetAwaiter().GetResult(); } catch { }
                }
            }
            catch (Exception ex) { result.StdErr = ex.Message; }
            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace LanAudioBridge
{
    /// <summary>
    /// Receives one authenticated-by-magic PCM16 mono 48 kHz stream over the
    /// LAN and renders it to VB-Cable Input. Its paired CABLE Output recording
    /// endpoint is then selectable as a normal Windows microphone.
    /// </summary>
    internal sealed class MicReceiver
    {
        private const int Port = 4014;
        private const int SampleRate = 48000;
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("LANMIC1\n");
        private readonly object sync = new object();
        private volatile bool running;
        private volatile bool connected;
        private volatile string notice = "";
        private string sinkName = "";
        private string micName = "CABLE Output (VB-Audio Virtual Cable)";
        private MMDeviceEnumerator enumerator;
        private MMDevice sink;
        private WasapiOut output;
        private BufferedWaveProvider buffer;
        private TcpClient client;
        private Thread worker;
        private long framesReceived, bytesReceived, blocksReceived, connections;
        private long lastDataTick;

        internal bool IsEnabled { get { return running; } }

        internal bool Start(string phoneHost, out string error)
        {
            error = null;
            lock (sync)
            {
                if (running) return true;
                if (string.IsNullOrWhiteSpace(phoneHost)) { error = "无法确定手机地址"; return false; }
                CleanupLocked();
                framesReceived = bytesReceived = blocksReceived = connections = 0;
                lastDataTick = 0;
                notice = "";
                try
                {
                    enumerator = new MMDeviceEnumerator();
                    foreach (MMDevice d in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    {
                        if (sink == null && d.FriendlyName.IndexOf("CABLE Input", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            sink = d;
                            sinkName = d.FriendlyName;
                        }
                        else d.Dispose();
                    }
                    if (sink == null) throw new InvalidOperationException("未找到 CABLE Input 虚拟播放端点，请先安装 VB-Audio Virtual Cable。");
                    foreach (MMDevice d in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                    {
                        if (d.FriendlyName.IndexOf("CABLE Output", StringComparison.OrdinalIgnoreCase) >= 0)
                            micName = d.FriendlyName;
                        d.Dispose();
                    }
                    buffer = new BufferedWaveProvider(new WaveFormat(SampleRate, 16, 1));
                    buffer.BufferDuration = TimeSpan.FromMilliseconds(500);
                    buffer.DiscardOnBufferOverflow = true;
                    buffer.ReadFully = true;
                    output = new WasapiOut(sink, AudioClientShareMode.Shared, true, 80);
                    output.Init(buffer);
                    output.Play();
                    running = true;
                    connected = false;
                    worker = new Thread(delegate() { ReceiveLoop(phoneHost); }) { IsBackground = true, Name = "LanAudioPhoneMic" };
                    worker.Start();
                    Program.Log("手机麦克风接收已开启：CABLE Input → " + micName);
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    CleanupLocked();
                    return false;
                }
            }
        }

        internal void Stop()
        {
            lock (sync)
            {
                bool wasRunning = running;
                running = false;
                CleanupLocked();
                notice = "";
                if (wasRunning) Program.Log("手机麦克风接收已停止。");
            }
        }

        internal void SetNotice(string text)
        {
            notice = text ?? "";
        }

        private void CleanupLocked()
        {
            try { if (client != null) client.Close(); } catch { }
            Thread t = worker;
            worker = null;
            if (t != null && t != Thread.CurrentThread)
            {
                try { t.Join(1200); } catch { }
            }
            try { if (output != null) output.Stop(); } catch { }
            try { if (output != null) output.Dispose(); } catch { }
            output = null;
            client = null;
            try { if (buffer != null) buffer.ClearBuffer(); } catch { }
            buffer = null;
            try { if (sink != null) sink.Dispose(); } catch { }
            sink = null;
            try { if (enumerator != null) enumerator.Dispose(); } catch { }
            enumerator = null;
            connected = false;
        }

        private static bool ReadMagic(NetworkStream s, byte[] data)
        {
            int have = 0;
            while (have < data.Length)
            {
                int n = s.Read(data, have, data.Length - have);
                if (n <= 0) return false;
                have += n;
            }
            for (int i = 0; i < data.Length; i++) if (data[i] != Magic[i]) return false;
            return true;
        }

        private void ReceiveLoop(string host)
        {
            while (running)
            {
                TcpClient c = new TcpClient();
                try
                {
                    IAsyncResult ar = c.BeginConnect(host, Port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(1000)) { c.Close(); throw new IOException("连接手机超时"); }
                    c.EndConnect(ar);
                    c.NoDelay = true;
                    client = c;
                    NetworkStream s = c.GetStream();
                    s.ReadTimeout = 4000;
                    byte[] probe = new byte[Magic.Length];
                    if (!ReadMagic(s, probe)) { notice = "手机麦克风握手失败"; continue; }
                    connected = true;
                    notice = "";
                    Interlocked.Increment(ref connections);
                    Program.Log("手机麦克风已连接：" + host + ":" + Port);
                    byte[] data = new byte[4096];
                    int carry = 0;
                    while (running)
                    {
                        int n = s.Read(data, carry, data.Length - carry);
                        if (n <= 0) break;
                        int total = n + carry;
                        int usable = total & ~1;
                        if (usable > 0)
                        {
                            buffer.AddSamples(data, 0, usable);
                            Interlocked.Add(ref bytesReceived, usable);
                            Interlocked.Add(ref framesReceived, usable / 2);
                            Interlocked.Increment(ref blocksReceived);
                            Interlocked.Exchange(ref lastDataTick, Stopwatch.GetTimestamp());
                        }
                        if ((total & 1) != 0) { data[0] = data[total - 1]; carry = 1; }
                        else carry = 0;
                    }
                }
                catch (Exception ex)
                {
                    if (running && !(ex is IOException)) notice = "手机麦克风接收错误：" + ex.Message;
                }
                finally
                {
                    connected = false;
                    try { c.Close(); } catch { }
                    if (client == c) client = null;
                    if (running)
                    {
                        try { buffer.ClearBuffer(); } catch { }
                        Interlocked.Exchange(ref lastDataTick, 0);
                    }
                }
                if (running) Thread.Sleep(250);
            }
        }
        internal Dictionary<string, object> Snapshot()
        {
            long tick = Interlocked.Read(ref lastDataTick);
            double age = tick == 0 ? -1 : (Stopwatch.GetTimestamp() - tick) * 1000.0 / Stopwatch.Frequency;
            bool receiving = running && connected && tick != 0 && age >= 0 && age < 2000;
            string state = !running ? "off" : !connected ? "waiting" : receiving ? "receiving" : "connected";
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["enabled"] = running;
            d["state"] = state;
            d["error"] = notice ?? "";
            d["connected"] = connected;
            d["receiving"] = receiving;
            d["sampleRate"] = SampleRate;
            d["channels"] = 1;
            d["bits"] = 16;
            d["port"] = Port;
            d["frames"] = Interlocked.Read(ref framesReceived);
            d["bytes"] = Interlocked.Read(ref bytesReceived);
            d["blocks"] = Interlocked.Read(ref blocksReceived);
            d["connections"] = Interlocked.Read(ref connections);
            d["dataAgeMs"] = age < 0 ? -1 : (long)Math.Round(age);
            d["sink"] = sinkName;
            d["microphone"] = micName;
            return d;
        }
    }
}

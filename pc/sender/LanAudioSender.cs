using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Concentus.Enums;
using Concentus.Structs;

namespace Link3Bridge
{
    /// <summary>
    /// A low-latency WASAPI loopback capture. NAudio's stock loopback class uses
    /// a long capture buffer; this subclass selects a caller-selected buffer
    /// while keeping the loopback stream flag.
    /// </summary>
    internal sealed class LowLatencyLoopbackCapture : WasapiCapture
    {
        public LowLatencyLoopbackCapture(MMDevice device, int bufferMilliseconds)
            : base(device, true, bufferMilliseconds)
        {
        }

        protected override AudioClientStreamFlags GetAudioClientStreamFlags()
        {
            return AudioClientStreamFlags.Loopback;
        }
    }

    internal static class Program
    {
        // Keep each UDP payload below the typical Wi-Fi MTU. Growing it with the
        // sample rate (for example 2304 bytes at 96 kHz) causes IP fragmentation
        // and fragment loss, which showed up as ALSA underruns. At higher rates
        // packets become more frequent instead; the Scream rate code tells the
        // phone how to interpret the same 144 S32 stereo frames per packet.
        private static int packetPayloadBytes = 1152;
        private static readonly object LogLock = new object();
        private static string logPath;
        private static UdpClient udp;
        private static TcpClient tcpClient;
        private static NetworkStream tcpStream;
        private static int tcpPort;
        private static readonly object TcpLock = new object();
        private static BlockingCollection<byte[]> sendQueue;
        private static long queueDrops;
        private static IPEndPoint destination;
        private static long callbacks;
        private static long packetsSent;
        private static long samplesConverted;
        private static long sendErrors;
        private static long droppedCallbacks;
        private static long lastCallbackTimestamp;
        private static long maxGapTicks;
        private static int channels;
        private static int bytesPerFrame;
        private static int payloadFrames;
        private static int rateCode;
        private static MMDevice captureDevice;
        private static float appliedMasterVolume = -1f;
        private static bool wireFloat;
        private static bool wirePcm16;
        private static bool wireOpus;
        private static OpusEncoder opusEncoder;
        private static float[] opusInput;
        private static int opusFill;
        private static ushort opusSequence;
        private static long opusEncodedCount;
        private static long opusTestDrops;
        private static int opusTestDropEvery;
        private static int opusTestDropBurst = 1;
        private static int wireBits;
        private static readonly ManualResetEventSlim StopSignal = new ManualResetEventSlim(false);

        private static void Log(string message)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message;
            lock (LogLock)
            {
                Console.WriteLine(line);
                if (!string.IsNullOrEmpty(logPath))
                {
                    try { File.AppendAllText(logPath, line + Environment.NewLine); }
                    catch { }
                }
            }
        }

        private static void Usage()
        {
            Console.WriteLine("Usage: Link3ScreamSender.exe [--device SUBSTRING] [--dest IP] [--port PORT] [--buffer-ms MS] [--log FILE]");
            Console.WriteLine("Default: --device \"CABLE Input\" --dest 192.168.1.4 --port 4010 --buffer-ms 20");
        }

        private static string Arg(string[] args, string name, string fallback)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return fallback;
        }

        private static int RateCodeFor(int rate)
        {
            if (rate % 48000 == 0 && rate / 48000 >= 1 && rate / 48000 < 128)
                return rate / 48000;
            if (rate % 44100 == 0 && rate / 44100 >= 1 && rate / 44100 < 128)
                return 128 + rate / 44100;
            return -1;
        }

        private static int Main(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--help" || args[i] == "-h") { Usage(); return 0; }
            }

            string deviceName = Arg(args, "--device", "CABLE Input");
            string destIp = Arg(args, "--dest", "192.168.1.4");
            string portText = Arg(args, "--port", "4010");
            string bufferText = Arg(args, "--buffer-ms", "20");
            string pcmFormat = Arg(args, "--pcm-format", "s32");
            opusTestDropEvery = int.Parse(Arg(args, "--opus-test-drop-every", "0"));
            opusTestDropBurst = Math.Max(1, int.Parse(Arg(args, "--opus-test-drop-burst", "1")));
            tcpPort = int.Parse(Arg(args, "--tcp-port", "0"));
            wireFloat = string.Equals(pcmFormat, "float32", StringComparison.OrdinalIgnoreCase);
            wirePcm16 = string.Equals(pcmFormat, "pcm16", StringComparison.OrdinalIgnoreCase);
            wireOpus = string.Equals(pcmFormat, "opus", StringComparison.OrdinalIgnoreCase);
            if (!wireFloat && !wirePcm16 && !wireOpus && !string.Equals(pcmFormat, "s32", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("Invalid --pcm-format (expected s32, float32, pcm16 or opus)");
                return 2;
            }
            wireBits = wireOpus ? 34 : wirePcm16 ? 16 : wireFloat ? 33 : 32;
            packetPayloadBytes = wirePcm16 ? 576 : 1152;
            logPath = Arg(args, "--log", null);
            int port;
            int bufferMs;
            IPAddress address;
            if (!int.TryParse(portText, out port) || port < 1 || port > 65535)
            {
                Console.Error.WriteLine("Invalid --port");
                return 2;
            }
            if (!int.TryParse(bufferText, out bufferMs) || bufferMs < 5 || bufferMs > 500)
            {
                Console.Error.WriteLine("Invalid --buffer-ms (expected 5..500)");
                return 2;
            }
            if (!IPAddress.TryParse(destIp, out address))
            {
                Console.Error.WriteLine("Invalid --dest");
                return 2;
            }

            try
            {
                using (MMDeviceEnumerator enumerator = new MMDeviceEnumerator())
                {
                    MMDevice selected = null;
                    foreach (MMDevice candidate in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    {
                        string name = candidate.FriendlyName;
                        if (name.IndexOf(deviceName, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            selected = candidate;
                            break;
                        }
                    }
                    if (selected == null)
                    {
                        Log("ERROR: active render device not found: " + deviceName);
                        return 3;
                    }
                    captureDevice = selected;

                    WaveFormat format = selected.AudioClient.MixFormat;
                    bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat ||
                                   (format.Encoding == WaveFormatEncoding.Extensible &&
                                    format.BitsPerSample == 32 && format.BitsPerSample == 32);
                    // WAVEFORMATEXTENSIBLE from VB-CABLE reports 32-bit IEEE float.
                    // NAudio's ToString/Encoding may expose it as Extensible, so the
                    // subformat is checked from the GUID below rather than guessed.
                    bool floatSubformat = isFloat;
                    WaveFormatExtensible ext = format as WaveFormatExtensible;
                    if (ext != null)
                        floatSubformat = ext.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");

                    rateCode = RateCodeFor(format.SampleRate);
                    if (!floatSubformat || format.BitsPerSample != 32 || format.Channels != 2 || rateCode < 0)
                    {
                        Log("ERROR: unsupported input format: " + format + " subformat=" + (ext == null ? "n/a" : ext.SubFormat.ToString()));
                        Log("Expected 32-bit float, stereo, at an integer multiple of 44.1 or 48 kHz.");
                        return 4;
                    }

                    channels = format.Channels;
                    bytesPerFrame = format.Channels * (wirePcm16 ? 2 : 4);
                    payloadFrames = packetPayloadBytes / bytesPerFrame;
                    if (wireOpus)
                    {
                        if (format.SampleRate != 48000 || tcpPort <= 0)
                        {
                            Log("ERROR: Opus requires 48000 Hz capture and --tcp-port.");
                            return 2;
                        }
                        opusEncoder = new OpusEncoder(48000, 2, OpusApplication.OPUS_APPLICATION_AUDIO);
                        opusEncoder.Bitrate = 128000;
                        opusEncoder.Complexity = 6;
                        opusEncoder.UseVBR = false;
                        opusEncoder.UseInbandFEC = true;
                        opusEncoder.PacketLossPercent = 10;
                        opusInput = new float[960 * 2]; // 20 ms stereo
                        // Warm native-managed JIT paths before capture starts so
                        // the first real callback is not delayed hundreds of ms.
                        opusEncoder.Encode(opusInput, 0, 960, new byte[1275], 0, 1275);
                        Array.Clear(opusInput, 0, opusInput.Length);
                    }
                    Log("Capture device: " + selected.FriendlyName);
                    Log("Input format: " + format.SampleRate + " Hz, " + format.BitsPerSample + " bit float, " + format.Channels + " ch");
                    if (wireOpus)
                    {
                        Log("Scream stream: 48000 Hz, OPUS 128 kbps stereo with in-band FEC; destination " + address + ":" + tcpPort + "; buffer=" + bufferMs + " ms");
                        Log("TCP reliable Opus frames: 960 frames / 20 ms per encoded packet, variable payload with 2-byte sequence");
                    }
                    else
                    {
                        Log("Scream stream: " + format.SampleRate + " Hz, " + (wireFloat ? "32 bit FLOAT" : wirePcm16 ? "16 bit PCM" : "32 bit PCM") + ", stereo; destination " + address + ":" + (tcpPort > 0 ? tcpPort : port) + "; buffer=" + bufferMs + " ms");
                        Log((tcpPort > 0 ? "TCP reliable" : "UDP") + " payload: " + payloadFrames + " frames / " + packetPayloadBytes + " bytes (" +
                            Math.Round(1000.0 * payloadFrames / format.SampleRate, 2) + " ms per packet)");
                    }

                    if (tcpPort > 0)
                    {
                        destination = new IPEndPoint(address, tcpPort);
                        if (!OpenTcp()) { Log("ERROR: cannot connect to reliable TCP receiver."); return 5; }
                    }
                    else
                    {
                        udp = new UdpClient();
                        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.SendBuffer, 1024 * 1024);
                        destination = new IPEndPoint(address, port);
                        udp.Connect(destination);
                    }

                    // Capture callbacks must never perform network I/O. A slow
                    // hotspot TCP write previously blocked WASAPI for seconds.
                    sendQueue = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>(), wireOpus ? 512 : 2048);
                    Thread senderThread = new Thread(SendLoop);
                    senderThread.IsBackground = true;
                    senderThread.Name = "LAN audio network writer";
                    senderThread.Start();

                    using (LowLatencyLoopbackCapture capture = new LowLatencyLoopbackCapture(selected, bufferMs))
                    {
                        capture.DataAvailable += OnDataAvailable;
                        capture.RecordingStopped += OnRecordingStopped;
                        capture.StartRecording();
                        Log("Sender started (loopback capture).");

                        Stopwatch statusClock = Stopwatch.StartNew();
                        while (!StopSignal.Wait(500))
                        {
                            if (statusClock.ElapsedMilliseconds >= 5000)
                            {
                                statusClock.Restart();
                                Log("status callbacks=" + Interlocked.Read(ref callbacks) +
                                    " samples=" + Interlocked.Read(ref samplesConverted) +
                                    " packets=" + Interlocked.Read(ref packetsSent) +
                                    " send_errors=" + Interlocked.Read(ref sendErrors) +
                                    " dropped_callbacks=" + Interlocked.Read(ref droppedCallbacks) +
                                    " queue_drops=" + Interlocked.Read(ref queueDrops) +
                                    " queued=" + sendQueue.Count +
                                    " opus_test_drops=" + Interlocked.Read(ref opusTestDrops) +
                                    " max_callback_gap_ms=" + Math.Round(Interlocked.Read(ref maxGapTicks) * 1000.0 / Stopwatch.Frequency, 1));
                                Interlocked.Exchange(ref maxGapTicks, 0);
                            }
                        }
                        Log("Capture stopped unexpectedly; exiting for supervisor restart.");
                        return 5;
                    }
                }
            }
            catch (Exception ex)
            {
                Log("FATAL: " + ex.ToString());
                return 1;
            }
        }

        private static void OnRecordingStopped(object sender, StoppedEventArgs e)
        {
            if (e.Exception != null)
                Log("RecordingStopped exception: " + e.Exception.ToString());
            else
                Log("RecordingStopped cleanly.");
            StopSignal.Set();
        }

        private static void OnDataAvailable(object sender, WaveInEventArgs e)
        {
            try
            {
                Interlocked.Increment(ref callbacks);
                long callbackTimestamp = Stopwatch.GetTimestamp();
                long previousCallbackTimestamp = Interlocked.Exchange(ref lastCallbackTimestamp, callbackTimestamp);
                if (previousCallbackTimestamp != 0)
                {
                    long gapTicks = callbackTimestamp - previousCallbackTimestamp;
                    long observedMax;
                    do
                    {
                        observedMax = Interlocked.Read(ref maxGapTicks);
                        if (gapTicks <= observedMax)
                            break;
                    }
                    while (Interlocked.CompareExchange(ref maxGapTicks, gapTicks, observedMax) != observedMax);
                }
                if (e.BytesRecorded == 0)
                    return;

                // WASAPI loopback delivers the pre-endpoint-volume mix. Apply
                // the Windows master volume/mute ourselves so the slider and
                // mute button control what is sent to the phone, and so users
                // can attenuate before the S32/USB path to avoid clipping.
                float masterVolume = 1f;
                try
                {
                    AudioEndpointVolume endpointVolume = captureDevice.AudioEndpointVolume;
                    masterVolume = endpointVolume.Mute ? 0f : endpointVolume.MasterVolumeLevelScalar;
                }
                catch { masterVolume = appliedMasterVolume >= 0f ? appliedMasterVolume : 1f; }
                if (Math.Abs(masterVolume - appliedMasterVolume) > 0.0001f)
                {
                    appliedMasterVolume = masterVolume;
                    Log("Windows endpoint volume applied to stream: " + Math.Round(masterVolume * 100.0, 1) + "%" + (masterVolume == 0f ? " (muted)" : ""));
                }

                int floatCount = e.BytesRecorded / 4;
                int frameCount = floatCount / channels;
                samplesConverted += (long)frameCount * channels;
                if (wireOpus)
                {
                    for (int i = 0; i < floatCount; i++)
                    {
                        float sample = BitConverter.ToSingle(e.Buffer, i * 4);
                        float scaled = float.IsNaN(sample) || float.IsInfinity(sample) ? 0f : sample * masterVolume;
                        if (scaled > 1f) scaled = 1f;
                        if (scaled < -1f) scaled = -1f;
                        opusInput[opusFill++] = scaled;
                        if (opusFill == opusInput.Length)
                        {
                            EncodeOpusFrame();
                            opusFill = 0;
                        }
                    }
                    return;
                }
                byte[] pcm = new byte[frameCount * bytesPerFrame];
                int payloadOffset = 0;
                if (wireFloat)
                {
                    // Native little-endian IEEE-754 float32; no integer round trip.
                    unsafe
                    {
                        fixed (byte* dst = pcm)
                        {
                            for (int i = 0; i < floatCount; i++)
                            {
                                float sample = BitConverter.ToSingle(e.Buffer, i * 4);
                                float scaled = float.IsNaN(sample) || float.IsInfinity(sample) ? 0f : sample * masterVolume;
                                if (scaled > 1f) scaled = 1f;
                                if (scaled < -1f) scaled = -1f;
                                *(float*)(dst + payloadOffset) = scaled;
                                payloadOffset += 4;
                            }
                        }
                    }
                }
                else if (wirePcm16)
                {
                    for (int i = 0; i < floatCount; i++)
                    {
                        float sample = BitConverter.ToSingle(e.Buffer, i * 4);
                        double scaled = double.IsNaN(sample) || double.IsInfinity(sample) ? 0.0 : (double)sample * masterVolume * 32767.0;
                        if (scaled > 32767.0) scaled = 32767.0;
                        if (scaled < -32768.0) scaled = -32768.0;
                        short pcmValue = (short)Math.Round(scaled, MidpointRounding.AwayFromZero);
                        pcm[payloadOffset++] = (byte)pcmValue;
                        pcm[payloadOffset++] = (byte)(pcmValue >> 8);
                    }
                }
                else
                {
                    for (int i = 0; i < floatCount; i++)
                    {
                        float sample = BitConverter.ToSingle(e.Buffer, i * 4);
                        double scaled = double.IsNaN(sample) || double.IsInfinity(sample) ? 0.0 : (double)sample * masterVolume * 2147483647.0;
                        if (scaled > 2147483647.0) scaled = 2147483647.0;
                        if (scaled < -2147483648.0) scaled = -2147483648.0;
                        int pcmValue = (int)Math.Round(scaled, MidpointRounding.AwayFromZero);

                        pcm[payloadOffset++] = (byte)pcmValue;
                        pcm[payloadOffset++] = (byte)(pcmValue >> 8);
                        pcm[payloadOffset++] = (byte)(pcmValue >> 16);
                        pcm[payloadOffset++] = (byte)(pcmValue >> 24);
                    }
                }

                // Normally every WASAPI buffer is an integer number of 3 ms packets.
                // If not, carry the exact remainder to the next callback instead of
                // padding or dropping samples.
                CarryRemainder(pcm);
            }
            catch (Exception ex)
            {
                droppedCallbacks++;
                if (droppedCallbacks <= 5)
                    Log("DataAvailable error: " + ex.Message);
            }
        }

        private static byte[] carry = new byte[0];

        private static void EncodeOpusFrame()
        {
            byte[] packet = new byte[5 + 2 + 1275];
            packet[0] = (byte)rateCode;
            packet[1] = 34;
            packet[2] = 2;
            packet[5] = (byte)opusSequence;
            packet[6] = (byte)(opusSequence >> 8);
            opusSequence++;
            int encoded = opusEncoder.Encode(opusInput, 0, 960, packet, 7, packet.Length - 7);
            if (encoded <= 0) throw new IOException("Opus encode failed: " + encoded);
            long ordinal = ++opusEncodedCount;
            long cycle = opusTestDropEvery > 0 ? ordinal % opusTestDropEvery : -1;
            if (opusTestDropEvery > 0 && cycle >= 0 && cycle < opusTestDropBurst)
            {
                // Diagnostic fault injection only: behave as if this whole
                // sequenced Opus packet was lost on the network. The sequence
                // number was already consumed, so the receiver sees a gap.
                Interlocked.Increment(ref opusTestDrops);
                return;
            }
            int payload = encoded + 2;
            packet[3] = (byte)payload;
            packet[4] = (byte)(payload >> 8);
            byte[] outgoing = new byte[5 + payload];
            Buffer.BlockCopy(packet, 0, outgoing, 0, outgoing.Length);
            if (!sendQueue.TryAdd(outgoing))
            {
                byte[] stale;
                if (sendQueue.TryTake(out stale))
                {
                    Interlocked.Increment(ref queueDrops);
                    if (!sendQueue.TryAdd(outgoing)) Interlocked.Increment(ref queueDrops);
                }
                else Interlocked.Increment(ref queueDrops);
            }
        }

        private static bool OpenTcp()
        {
            TcpClient c = new TcpClient();
            try
            {
                c.NoDelay = true;
                IAsyncResult ar = c.BeginConnect(destination.Address, destination.Port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(1000)) { c.Close(); return false; }
                c.EndConnect(ar);
                NetworkStream s = c.GetStream();
                s.WriteTimeout = 5000;
                lock (TcpLock) { tcpClient = c; tcpStream = s; }
                Log("Reliable TCP audio stream connected.");
                return true;
            }
            catch { try { c.Close(); } catch { } return false; }
        }

        private static void CarryRemainder(byte[] pcm)
        {
            // Prefix any previous partial frame bytes, then enqueue full packets.
            // This method runs on the WASAPI capture thread and must stay O(n)
            // memory copies only: never put sockets or sleeps here.
            byte[] combined = new byte[carry.Length + pcm.Length];
            Buffer.BlockCopy(carry, 0, combined, 0, carry.Length);
            Buffer.BlockCopy(pcm, 0, combined, carry.Length, pcm.Length);
            int full = (combined.Length / packetPayloadBytes) * packetPayloadBytes;
            for (int offset = 0; offset < full; offset += packetPayloadBytes)
            {
                byte[] outgoing = new byte[5 + packetPayloadBytes];
                // Scream five-byte header: rate code, sample width, channel count,
                // then little-endian WAVEFORMATEXTENSIBLE channel mask.
                outgoing[0] = (byte)rateCode;
                outgoing[1] = (byte)wireBits;
                outgoing[2] = (byte)channels;
                outgoing[3] = 3; // SPEAKER_FRONT_LEFT | SPEAKER_FRONT_RIGHT
                outgoing[4] = 0;
                Buffer.BlockCopy(combined, offset, outgoing, 5, packetPayloadBytes);
                if (!sendQueue.TryAdd(outgoing))
                {
                    // Network cannot sustain real-time PCM. Keep the freshest
                    // audio: remove one oldest whole packet, then enqueue this
                    // packet. Frame boundaries are preserved on both streaming
                    // protocols; the drop is counted rather than hidden.
                    byte[] stale;
                    if (sendQueue.TryTake(out stale))
                    {
                        Interlocked.Increment(ref queueDrops);
                        if (!sendQueue.TryAdd(outgoing)) Interlocked.Increment(ref queueDrops);
                    }
                    else Interlocked.Increment(ref queueDrops);
                }
            }
            int remaining = combined.Length - full;
            carry = new byte[remaining];
            if (remaining > 0)
                Buffer.BlockCopy(combined, full, carry, 0, remaining);
        }

        private static void SendLoop()
        {
            while (true)
            {
                byte[] packet = sendQueue.Take();
                if (tcpPort > 0)
                {
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        NetworkStream s;
                        lock (TcpLock) { s = tcpStream; }
                        try
                        {
                            if (s == null) throw new IOException("TCP stream unavailable");
                            s.Write(packet, 0, packet.Length);
                            packetsSent++;
                            break;
                        }
                        catch (Exception)
                        {
                            sendErrors++;
                            lock (TcpLock)
                            {
                                try { if (tcpStream != null) tcpStream.Close(); } catch { }
                                try { if (tcpClient != null) tcpClient.Close(); } catch { }
                                tcpStream = null; tcpClient = null;
                            }
                            if (!OpenTcp()) Thread.Sleep(80);
                        }
                    }
                }
                else
                {
                    try { udp.Send(packet, packet.Length); packetsSent++; }
                    catch (Exception) { sendErrors++; }
                }
            }
        }
    }
}

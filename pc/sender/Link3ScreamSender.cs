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
        private static long lastTcpOpenAttemptTick;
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
        private static bool wireFloat64;
        private static bool wirePcm24;
        private static bool wirePcm32;
        private static bool wirePcm8;
        private static bool wireFloat16;
        private static readonly int[] StandardRates = new int[]{8000,11025,12000,16000,22050,24000,32000,44100,48000,64000,88200,96000,128000,176400,192000,352800,384000,705600,768000};
        private static int extendedRateIndex = -1;
        private static int requestedOutputRate;
        private static int captureSampleRate;
        private static float[] resampleInput;
        private static float[] resampleOutput;
        private static float resamplePrevL, resamplePrevR;
        private static bool resampleHasPrev;
        private static double resamplePosition;
        private static int resampleOutFrames;
        private static OpusEncoder opusEncoder;
        private static float[] opusInput;
        private static int opusFill;
        private static ushort opusSequence;
        private static long opusEncodedCount;
        private static long opusTestDrops;
        private static int opusTestDropEvery;
        private static int opusTestDropBurst = 1;
        private static int wireBits;
        private static int opusBitrateKbps = 128;
        private static int opusComplexity = 6;
        private static bool opusVbr = false;
        private static bool opusFec = true;
        private static int opusLossPercent = 10;
        private static OpusApplication opusApplication = OpusApplication.OPUS_APPLICATION_AUDIO;
        private static OpusSignal opusSignal = OpusSignal.OPUS_SIGNAL_AUTO;
        private static OpusBandwidth opusMaxBandwidth = OpusBandwidth.OPUS_BANDWIDTH_FULLBAND;
        private static bool opusDtx = false;
        private static bool opusConstrainedVbr = false;
        private static int rawGainTenths = 0;
        private static bool pcm16Dither = false;
        private static string float32Clipping = "hard";
        private static uint ditherState = 0x9E3779B9u;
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
            string opusBitrateText = Arg(args, "--opus-bitrate", "128");
            if (!int.TryParse(opusBitrateText, out opusBitrateKbps) || opusBitrateKbps < 16 || opusBitrateKbps > 256)
            {
                Console.Error.WriteLine("Invalid --opus-bitrate: expected 16..256 kbps");
                return 2;
            }
            if (!int.TryParse(Arg(args, "--opus-complexity", "6"), out opusComplexity) || opusComplexity < 0 || opusComplexity > 10) { Console.Error.WriteLine("Invalid --opus-complexity: expected 0..10"); return 2; }
            string vbrText = Arg(args, "--opus-vbr", "0"); opusVbr = vbrText == "1" || string.Equals(vbrText, "true", StringComparison.OrdinalIgnoreCase);
            string fecText = Arg(args, "--opus-fec", "1"); opusFec = fecText != "0" && !string.Equals(fecText, "false", StringComparison.OrdinalIgnoreCase);
            if (!int.TryParse(Arg(args, "--opus-loss-percent", "10"), out opusLossPercent) || opusLossPercent < 0 || opusLossPercent > 100) { Console.Error.WriteLine("Invalid --opus-loss-percent: expected 0..100"); return 2; }
            string appText = Arg(args, "--opus-application", "audio").ToLowerInvariant();
            if (appText == "voip") opusApplication = OpusApplication.OPUS_APPLICATION_VOIP;
            else if (appText == "lowdelay" || appText == "restricted-lowdelay") opusApplication = OpusApplication.OPUS_APPLICATION_RESTRICTED_LOWDELAY;
            else if (appText == "audio") opusApplication = OpusApplication.OPUS_APPLICATION_AUDIO;
            else { Console.Error.WriteLine("Invalid --opus-application: expected audio, voip or lowdelay"); return 2; }
            string signalText = Arg(args, "--opus-signal", "auto").ToLowerInvariant();
            if (signalText == "voice") opusSignal = OpusSignal.OPUS_SIGNAL_VOICE;
            else if (signalText == "music") opusSignal = OpusSignal.OPUS_SIGNAL_MUSIC;
            else if (signalText == "auto") opusSignal = OpusSignal.OPUS_SIGNAL_AUTO;
            else { Console.Error.WriteLine("Invalid --opus-signal: expected auto, voice or music"); return 2; }
            string bwText = Arg(args, "--opus-bandwidth", "fullband").ToLowerInvariant();
            if (bwText == "auto") opusMaxBandwidth = OpusBandwidth.OPUS_BANDWIDTH_AUTO;
            else if (bwText == "narrowband") opusMaxBandwidth = OpusBandwidth.OPUS_BANDWIDTH_NARROWBAND;
            else if (bwText == "mediumband") opusMaxBandwidth = OpusBandwidth.OPUS_BANDWIDTH_MEDIUMBAND;
            else if (bwText == "wideband") opusMaxBandwidth = OpusBandwidth.OPUS_BANDWIDTH_WIDEBAND;
            else if (bwText == "superwideband") opusMaxBandwidth = OpusBandwidth.OPUS_BANDWIDTH_SUPERWIDEBAND;
            else if (bwText == "fullband") opusMaxBandwidth = OpusBandwidth.OPUS_BANDWIDTH_FULLBAND;
            else { Console.Error.WriteLine("Invalid --opus-bandwidth: expected auto/narrowband/mediumband/wideband/superwideband/fullband"); return 2; }
            string dtxText = Arg(args, "--opus-dtx", "0"); opusDtx = dtxText == "1" || string.Equals(dtxText, "true", StringComparison.OrdinalIgnoreCase);
            string cvbrText = Arg(args, "--opus-constrained-vbr", "0"); opusConstrainedVbr = cvbrText == "1" || string.Equals(cvbrText, "true", StringComparison.OrdinalIgnoreCase);
            string rawGainText = Arg(args, "--raw-gain-db", "0").Trim();
            double rawGainParsed;
            if (!double.TryParse(rawGainText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rawGainParsed) || rawGainParsed < -24.0 || rawGainParsed > 24.0) { Console.Error.WriteLine("Invalid --raw-gain-db: expected -24..24 dB"); return 2; }
            rawGainTenths = (int)Math.Round(rawGainParsed * 10.0);
            string ditherText = Arg(args, "--pcm16-dither", "0"); pcm16Dither = ditherText == "1" || string.Equals(ditherText, "true", StringComparison.OrdinalIgnoreCase);
            float32Clipping = Arg(args, "--float-clipping", "hard").ToLowerInvariant();
            if (float32Clipping != "hard" && float32Clipping != "soft" && float32Clipping != "none") { Console.Error.WriteLine("Invalid --float-clipping: expected hard, soft or none"); return 2; }
            if (!int.TryParse(Arg(args, "--sample-rate", "0"), out requestedOutputRate)) { Console.Error.WriteLine("Invalid --sample-rate"); return 2; }
            opusTestDropEvery = int.Parse(Arg(args, "--opus-test-drop-every", "0"));
            opusTestDropBurst = Math.Max(1, int.Parse(Arg(args, "--opus-test-drop-burst", "1")));
            tcpPort = int.Parse(Arg(args, "--tcp-port", "0"));
            wireFloat = string.Equals(pcmFormat, "float32", StringComparison.OrdinalIgnoreCase);
            wirePcm16 = string.Equals(pcmFormat, "pcm16", StringComparison.OrdinalIgnoreCase);
            wireOpus = string.Equals(pcmFormat, "opus", StringComparison.OrdinalIgnoreCase);
            wireFloat64 = string.Equals(pcmFormat, "float64", StringComparison.OrdinalIgnoreCase);
            wirePcm24 = string.Equals(pcmFormat, "pcm24", StringComparison.OrdinalIgnoreCase);
            wirePcm32 = string.Equals(pcmFormat, "pcm32", StringComparison.OrdinalIgnoreCase);
            wirePcm8 = string.Equals(pcmFormat, "pcm8", StringComparison.OrdinalIgnoreCase);
            wireFloat16 = string.Equals(pcmFormat, "float16", StringComparison.OrdinalIgnoreCase);
            if (!wireFloat && !wireFloat64 && !wireFloat16 && !wirePcm8 && !wirePcm16 && !wirePcm24 && !wirePcm32 && !wireOpus && !string.Equals(pcmFormat, "s32", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("Invalid --pcm-format (expected s32,pcm32,pcm24,pcm16,pcm8,float32,float64,float16,opus)");
                return 2;
            }
            wireBits = wireOpus ? 34 : wireFloat64 ? 35 : wirePcm24 ? 36 : wirePcm8 ? 37 : wireFloat16 ? 38 : wirePcm16 ? 16 : wireFloat ? 33 : 32;
            packetPayloadBytes = wirePcm8 ? 288 : wirePcm16 ? 576 : wireFloat16 ? 576 : wirePcm24 ? 864 : 1152;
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
                    captureSampleRate = format.SampleRate;
                    bytesPerFrame = format.Channels * (wirePcm8 ? 1 : wirePcm16 || wireFloat16 ? 2 : wirePcm24 ? 3 : wireFloat64 ? 8 : 4);
                    payloadFrames = packetPayloadBytes / bytesPerFrame;
                    if (wireOpus)
                    {
                        if (tcpPort <= 0)
                        {
                            Log("ERROR: Opus requires --tcp-port.");
                            return 2;
                        }
                        opusEncoder = new OpusEncoder(48000, 2, opusApplication);
                        opusEncoder.Bitrate = opusBitrateKbps * 1000;
                        opusEncoder.Complexity = opusComplexity;
                        opusEncoder.UseVBR = opusVbr;
                        opusEncoder.UseInbandFEC = opusFec;
                        opusEncoder.PacketLossPercent = opusLossPercent;
                        opusEncoder.SignalType = opusSignal;
                        opusEncoder.MaxBandwidth = opusMaxBandwidth;
                        opusEncoder.UseDTX = opusDtx && opusVbr;
                        opusEncoder.UseConstrainedVBR = opusConstrainedVbr && opusVbr;
                        opusInput = new float[960 * 2]; // 20 ms stereo
                        // Warm native-managed JIT paths before capture starts so
                        // the first real callback is not delayed hundreds of ms.
                        opusEncoder.Encode(opusInput, 0, 960, new byte[1275], 0, 1275);
                        Array.Clear(opusInput, 0, opusInput.Length);
                    }
                    if (wireOpus)
                    {
                        requestedOutputRate = 48000;
                        // The network Opus frame rate is fixed 48 kHz. The
                        // header must advertise 48000 even when WASAPI captured
                        // at 96/192 kHz and the resampler produced 48k frames.
                        rateCode = RateCodeFor(48000);
                        extendedRateIndex = -1;
                    }
                    else
                    {
                        if (requestedOutputRate <= 0) requestedOutputRate = captureSampleRate;
                        int rc = RateCodeFor(requestedOutputRate);
                        if (rc >= 0) { rateCode = rc; extendedRateIndex = -1; }
                        else
                        {
                            extendedRateIndex = Array.IndexOf(StandardRates, requestedOutputRate);
                            if (extendedRateIndex < 0) { Log("ERROR: unsupported --sample-rate " + requestedOutputRate); return 2; }
                            rateCode = 0;
                        }
                    }
                    if (requestedOutputRate != captureSampleRate)
                    {
                        // Non-Opus follows the endpoint mix rate by default. Opus
                        // remains 48 kHz on the wire and resamples for that codec.
                        resampleInput = new float[4096 * 2];
                        resampleOutput = new float[8192 * 2 + 32];
                    }
                    Log("Capture device: " + selected.FriendlyName);
                    Log("Input format: " + format.SampleRate + " Hz, " + format.BitsPerSample + " bit float, " + format.Channels + " ch");
                    if (wireOpus)
                    {
                        Log("Scream stream: 48000 Hz, OPUS " + opusBitrateKbps + " kbps stereo " + (opusVbr ? "VBR" : "CBR") + ", complexity=" + opusComplexity + ", FEC=" + (opusFec ? "on" : "off") + ", loss=" + opusLossPercent + "%, app=" + appText + ", signal=" + signalText + ", maxBandwidth=" + bwText + ", DTX=" + ((opusDtx && opusVbr) ? "on" : "off") + ", constrainedVBR=" + ((opusConstrainedVbr && opusVbr) ? "on" : "off") + "; destination " + address + ":" + tcpPort + "; buffer=" + bufferMs + " ms");
                        Log("TCP reliable Opus frames: 960 frames / 20 ms per encoded packet, variable payload with 2-byte sequence");
                    }
                    else
                    {
                    bool anyFloat = wireFloat || wireFloat64 || wireFloat16; bool anyRawGain = anyFloat || wirePcm8 || wirePcm16 || wirePcm24 || wirePcm32;
                    Log("Scream stream: " + requestedOutputRate + " Hz, " + (wireFloat ? "32 bit FLOAT" : wireFloat64 ? "64 bit FLOAT" : wireFloat16 ? "16 bit FLOAT" : wirePcm8 ? "8 bit PCM" : wirePcm16 ? "16 bit PCM" : wirePcm24 ? "24 bit PCM" : "32 bit PCM") + ", stereo" +
                        (anyRawGain ? ", rawGain=" + (rawGainTenths / 10.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "dB" : "") +
                        (wirePcm16 ? ", dither=" + (pcm16Dither ? "TPDF" : "off") : "") + (anyFloat ? ", clipping=" + float32Clipping : "") +
                        (requestedOutputRate != captureSampleRate ? ", resample=" + captureSampleRate + "->" + requestedOutputRate + "Hz(linear)" : "") +
                        "; destination " + address + ":" + (tcpPort > 0 ? tcpPort : port) + "; buffer=" + bufferMs + " ms");
                        Log((tcpPort > 0 ? "TCP reliable" : "UDP") + " payload: " + payloadFrames + " frames / " + packetPayloadBytes + " bytes (" +
                            Math.Round(1000.0 * payloadFrames / requestedOutputRate, 2) + " ms per packet)");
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
                float[] work;
                int workFrames;
                if (requestedOutputRate != captureSampleRate)
                {
                    if (resampleInput == null || resampleInput.Length < frameCount * 2) resampleInput = new float[frameCount * 2];
                    for (int i = 0; i < floatCount; i++) resampleInput[i] = BitConverter.ToSingle(e.Buffer, i * 4);
                    work = ResampleStereo(resampleInput, frameCount);
                    workFrames = resampleOutFrames;
                }
                else
                {
                    work = new float[floatCount];
                    for (int i = 0; i < floatCount; i++) work[i] = BitConverter.ToSingle(e.Buffer, i * 4);
                    workFrames = frameCount;
                }
                if (wireOpus)
                {
                    int resampledFloatCount = workFrames * channels;
                    for (int i = 0; i < resampledFloatCount; i++)
                    {
                        float sample = work[i];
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
                int workFloatCount = workFrames * channels;
                byte[] pcm = new byte[workFrames * bytesPerFrame];
                int payloadOffset = 0;
                bool anyFloat = wireFloat || wireFloat64 || wireFloat16;
                bool anyRawGain = anyFloat || wirePcm8 || wirePcm16 || wirePcm24 || wirePcm32;
                double rawGain = anyRawGain ? Math.Pow(10.0, rawGainTenths / 200.0) : 1.0;
                if (anyFloat)
                {
                    for (int i = 0; i < workFloatCount; i++)
                    {
                        float sample = work[i];
                        float scaled = float.IsNaN(sample) || float.IsInfinity(sample) ? 0f : (float)(sample * masterVolume * rawGain);
                        if (float32Clipping == "hard") { if (scaled > 1f) scaled = 1f; if (scaled < -1f) scaled = -1f; }
                        else if (float32Clipping == "soft" && (scaled > 0.5f || scaled < -0.5f)) { float a = Math.Abs(scaled); float mapped = 0.5f + 0.5f * (float)Math.Tanh((a - 0.5f) / 0.5f); scaled = scaled < 0 ? -mapped : mapped; }
                        if (wireFloat16)
                        {
                            ushort h = FloatToHalf(scaled); pcm[payloadOffset++] = (byte)h; pcm[payloadOffset++] = (byte)(h >> 8);
                        }
                        else if (wireFloat64)
                        {
                            double d = scaled;
                            byte[] db = BitConverter.GetBytes(d); Buffer.BlockCopy(db, 0, pcm, payloadOffset, 8); payloadOffset += 8;
                        }
                        else
                        {
                            byte[] fb = BitConverter.GetBytes(scaled); Buffer.BlockCopy(fb, 0, pcm, payloadOffset, 4); payloadOffset += 4;
                        }
                    }
                }
                else if (wirePcm8)
                {
                    for (int i = 0; i < workFloatCount; i++)
                    {
                        float sample = work[i];
                        double scaled = double.IsNaN(sample) || double.IsInfinity(sample) ? 0.0 : (double)sample * masterVolume * rawGain * 127.0;
                        if (scaled > 127.0) scaled = 127.0;
                        if (scaled < -128.0) scaled = -128.0;
                        sbyte v = (sbyte)Math.Round(scaled, MidpointRounding.AwayFromZero); pcm[payloadOffset++] = (byte)v;
                    }
                }
                else if (wirePcm16)
                {
                    for (int i = 0; i < workFloatCount; i++)
                    {
                        float sample = work[i];
                        double scaled = double.IsNaN(sample) || double.IsInfinity(sample) ? 0.0 : (double)sample * masterVolume * rawGain * 32767.0;
                        if (pcm16Dither) scaled += NextTpdfDither();
                        if (scaled > 32767.0) scaled = 32767.0;
                        if (scaled < -32768.0) scaled = -32768.0;
                        short pcmValue = (short)Math.Round(scaled, MidpointRounding.AwayFromZero);
                        pcm[payloadOffset++] = (byte)pcmValue;
                        pcm[payloadOffset++] = (byte)(pcmValue >> 8);
                    }
                }
                else if (wirePcm24)
                {
                    for (int i = 0; i < workFloatCount; i++)
                    {
                        float sample = work[i];
                        double scaled = double.IsNaN(sample) || double.IsInfinity(sample) ? 0.0 : (double)sample * masterVolume * rawGain * 8388607.0;
                        if (scaled > 8388607.0) scaled = 8388607.0;
                        if (scaled < -8388608.0) scaled = -8388608.0;
                        int pcmValue = (int)Math.Round(scaled, MidpointRounding.AwayFromZero);
                        pcm[payloadOffset++] = (byte)pcmValue;
                        pcm[payloadOffset++] = (byte)(pcmValue >> 8);
                        pcm[payloadOffset++] = (byte)(pcmValue >> 16);
                    }
                }
                else
                {
                    for (int i = 0; i < workFloatCount; i++)
                    {
                        float sample = work[i];
                        double scaled = double.IsNaN(sample) || double.IsInfinity(sample) ? 0.0 : (double)sample * masterVolume * rawGain * 2147483647.0;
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
        private static float[] ResampleStereo(float[] input, int frames)
        {
            double step = (double)captureSampleRate / requestedOutputRate;
            int needed = (int)Math.Ceiling(frames * (double)requestedOutputRate / captureSampleRate) + 8;
            if (resampleOutput == null || resampleOutput.Length < needed * channels) resampleOutput = new float[Math.Max(needed * channels, 1024)];
            int outCount = 0;
            if (!resampleHasPrev) { resamplePrevL = input[0]; resamplePrevR = input[1]; resampleHasPrev = true; }
            while (resamplePosition <= frames - 1)
            {
                double p = resamplePosition;
                int idx = (int)Math.Floor(p);
                double frac = p - idx;
                float l0, r0, l1, r1;
                if (idx < 0) { l0 = resamplePrevL; r0 = resamplePrevR; l1 = input[0]; r1 = input[1]; }
                else
                {
                    l0 = input[idx * 2]; r0 = input[idx * 2 + 1];
                    if (idx + 1 < frames) { l1 = input[(idx + 1) * 2]; r1 = input[(idx + 1) * 2 + 1]; }
                    else { l1 = l0; r1 = r0; }
                }
                if (outCount * 2 + 1 >= resampleOutput.Length) Array.Resize(ref resampleOutput, resampleOutput.Length * 2);
                resampleOutput[outCount * 2] = (float)(l0 + (l1 - l0) * frac);
                resampleOutput[outCount * 2 + 1] = (float)(r0 + (r1 - r0) * frac);
                outCount++;
                resamplePosition += step;
            }
            resamplePrevL = input[(frames - 1) * 2]; resamplePrevR = input[(frames - 1) * 2 + 1];
            resamplePosition -= frames;
            resampleOutFrames = outCount;
            return resampleOutput;
        }

        private static ushort FloatToHalf(float value)
        {
            uint bits = BitConverter.ToUInt32(BitConverter.GetBytes(value), 0);
            uint sign = (bits >> 16) & 0x8000u;
            int exp = (int)((bits >> 23) & 0xff);
            uint mant = bits & 0x7fffffu;
            if (exp == 255) return (ushort)(sign | (mant == 0 ? 0x7c00u : 0x7e00u));
            int he = exp - 112;
            if (he >= 31) return (ushort)(sign | 0x7c00u);
            if (he <= 0)
            {
                if (he < -10) return (ushort)sign;
                mant |= 0x800000u;
                int shift = 14 - he;
                uint hm = mant >> shift;
                uint rem = mant & ((1u << shift) - 1u);
                uint halfway = 1u << (shift - 1);
                if (rem > halfway || (rem == halfway && (hm & 1u) != 0)) hm++;
                return (ushort)(sign | hm);
            }
            uint half = sign | ((uint)he << 10) | (mant >> 13);
            uint rest = mant & 0x1fffu;
            if (rest > 0x1000u || (rest == 0x1000u && (half & 1u) != 0)) half++;
            return (ushort)half;
        }

        private static double NextTpdfDither()
        {
            // Deterministic xorshift32, sum of two uniform values => triangular
            // PDF in [-1, +1) LSB. Only enabled explicitly for PCM16.
            uint a = ditherState; a ^= a << 13; a ^= a >> 17; a ^= a << 5; ditherState = a;
            uint b = ditherState; b ^= b << 13; b ^= b >> 17; b ^= b << 5; ditherState = b;
            return ((a & 0xFFFFFFu) / 16777216.0 - 0.5) + ((b & 0xFFFFFFu) / 16777216.0 - 0.5);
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
                lastTcpOpenAttemptTick = Environment.TickCount;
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
                int headerBytes = extendedRateIndex >= 0 ? 6 : 5;
                byte[] outgoing = new byte[headerBytes + packetPayloadBytes];
                // Scream five-byte header: rate code, sample width, channel count,
                // then little-endian WAVEFORMATEXTENSIBLE channel mask.
                outgoing[0] = (byte)rateCode;
                outgoing[1] = (byte)wireBits;
                outgoing[2] = (byte)channels;
                outgoing[3] = 3; // SPEAKER_FRONT_LEFT | SPEAKER_FRONT_RIGHT
                outgoing[4] = 0;
                if (extendedRateIndex >= 0) outgoing[5] = (byte)extendedRateIndex;
                Buffer.BlockCopy(combined, offset, outgoing, headerBytes, packetPayloadBytes);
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
                            // When the phone is switching formats it may close
                            // the stream briefly. Retry, but never spawn a TCP
                            // reconnect storm once per queued audio packet.
                            bool mayOpen = (uint)(Environment.TickCount - lastTcpOpenAttemptTick) >= 500;
                            if (!mayOpen || !OpenTcp()) Thread.Sleep(20);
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

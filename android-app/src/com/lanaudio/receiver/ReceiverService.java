package com.lanaudio.receiver;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.pm.ServiceInfo;
import android.hardware.usb.UsbDevice;
import android.hardware.usb.UsbManager;
import android.media.AudioAttributes;
import android.media.AudioDeviceInfo;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioTrack;
import android.os.Build;
import android.os.IBinder;
import android.os.Handler;
import android.os.Looper;
import android.os.PowerManager;

import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.Closeable;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.BindException;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetSocketAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.Locale;
import io.github.jaredmdobson.concentus.OpusApplication;
import io.github.jaredmdobson.concentus.OpusDecoder;

/**
 * Root-free primary receiver. Audio is written to a normal AudioTrack using
 * USAGE_MEDIA / CONTENT_TYPE_MUSIC and explicitly prefers Android's USB output
 * device. It never opens ALSA and never writes to the built-in speaker when a
 * USB DAC is required.
 *
 * Wire protocol is intentionally the existing LAN Audio Bridge TCP contract:
 * 5-byte Scream header (sample width 33 = little-endian FLOAT32 stereo),
 * followed by 1152 bytes (144 stereo frames, 3 ms at 48 kHz).
 */
public final class ReceiverService extends Service {
    public static final String ACTION_START = "com.lanaudio.receiver.START";
    public static final String ACTION_STOP = "com.lanaudio.receiver.STOP";
    public static final String ACTION_START_ALSA = "com.lanaudio.receiver.START_ALSA";
    public static final String ACTION_START_AUTO = "com.lanaudio.receiver.START_AUTO";
    public static final String ACTION_RELOAD = "com.lanaudio.receiver.RELOAD";
    public static final String ACTION_MIC_START = "com.lanaudio.receiver.MIC_START";
    public static final String ACTION_MIC_STOP = "com.lanaudio.receiver.MIC_STOP";
    public static final String PREFS = "receiver_preferences";
    public static volatile String preferredRoute = "audiotrack";
    public static volatile String preferredWireFormat = "opus";
    public static volatile String preferredCodec = "opus";
    public static volatile int preferredPcmBits = 16;
    public static volatile int preferredFloatBits = 32;
    public static volatile int preferredAlsaBits = 32;
    public static volatile String preferredAlsaFormat = "S32_LE";
    public static volatile int preferredAlsaRate = 48000;
    public static volatile String rootAlsaFormat = "S32_LE";
    public static volatile int rootAlsaRate = 48000;
    public static volatile boolean rootAlsaSupports16 = true;
    public static volatile int preferredCaptureBufferMs = 20;
    public static volatile int preferredReceiverLatencyMs = 500;
    public static volatile int preferredOpusBitrateKbps = 128;
    public static volatile int preferredOpusComplexity = 6;
    public static volatile boolean preferredOpusVbr = false;
    public static volatile boolean preferredOpusFec = true;
    public static volatile int preferredOpusLossPercent = 10;
    public static volatile String preferredOpusApplication = "audio";
    public static volatile String preferredOpusSignal = "auto";
    public static volatile String preferredOpusBandwidth = "fullband";
    public static volatile boolean preferredOpusDtx = false;
    public static volatile boolean preferredOpusConstrainedVbr = false;
    public static volatile boolean preferredPcm16Dither = false;
    public static volatile String preferredFloat32Clipping = "hard";
    public static volatile int preferredRawGainTenths = 0;
    public static volatile String engineMode = "audiotrack";
    public static volatile boolean rootAlsaRunning = false;
    private static volatile boolean rootRetargetRequested = false;
    public static volatile String rootAlsaMessage = "";
    public static volatile int rootAlsaCard = -1;
    public static volatile String rootAlsaId = "";
    private static final String CHANNEL = "lan_audio_receiver";
    private static final int NOTICE = 4013;

    public static volatile String phase = "尚未启动";
    public static volatile boolean active = false;
    public static volatile boolean usbReady = false;
    public static volatile String routeName = "未检测到 USB DAC";
    public static volatile int targetLatencyMs = 200;
    public static volatile int sampleRate = 0;
    public static volatile int bufferFrames = 0;
    public static volatile long packets = 0;
    public static volatile long insertedFrames = 0;
    public static volatile long underruns = 0;
    public static volatile long errors = 0;
    public static volatile long startupErrors = 0;
    public static volatile long runtimeErrors = 0;
    public static volatile long httpErrors = 0;
    public static volatile long helperRestarts = 0;
    public static volatile long usbRouteErrors = 0;
    public static volatile long usbStableSinceMs = 0;
    public static volatile long packetsDropped = 0;
    public static volatile long startedAtMs = 0;
    public static volatile boolean preferredRouteAccepted = false;
    public static volatile String devicesText = "";
    public static volatile String routeDiagnostic = "";
    public static volatile String wireFormat = "float32";
    public static volatile long plcFrameCount = 0;
    public static volatile long fecFrameCount = 0;
    public static volatile String usbPresenceDiag = "";
    public static volatile String usbEventHistory = "";

    private volatile boolean running = false;
    private volatile int engineGeneration = 0;
    private ServerSocket audioServer, controlServer;
    private DatagramSocket discoverySocket;
    private Thread audioThread, httpThread, discoveryThread;
    private volatile Socket client;
    private volatile String lastControllerIp = "";
    private volatile AudioTrack currentTrack;
    private PowerManager.WakeLock wakeLock;
    private AudioManager audioManager;
    // 0 = normal, 1 = duck for AUDIOFOCUS_LOSS_TRANSIENT_CAN_DUCK, 2 = mute.
    private volatile int focusMode = 0;
    private final Object usbNamesLock = new Object();
    private final java.util.HashSet<String> attachedUsbNames = new java.util.HashSet<String>();
    private volatile boolean usbRouteRemoved = false;
    private android.media.AudioDeviceCallback usbAudioCallback;
    private BroadcastReceiver usbReceiver;

    private final AudioManager.OnAudioFocusChangeListener focusListener =
            new AudioManager.OnAudioFocusChangeListener() {
                @Override public void onAudioFocusChange(int change) {
                    int mode = change == AudioManager.AUDIOFOCUS_LOSS_TRANSIENT_CAN_DUCK ? 1
                            : (change == AudioManager.AUDIOFOCUS_LOSS
                            || change == AudioManager.AUDIOFOCUS_LOSS_TRANSIENT) ? 2 : 0;
                    focusMode = mode;
                    applyFocusVolume(currentTrack, mode);
                }
            };

    private static void applyFocusVolume(AudioTrack track, int mode) {
        if (track == null) return;
        try { track.setVolume(mode == 2 ? 0f : mode == 1 ? 0.2f : 1f); } catch (Throwable ignored) { }
    }

    @Override public void onCreate() {
        super.onCreate();
        loadPreferences(this);
        NotificationManager nm = (NotificationManager)getSystemService(NOTIFICATION_SERVICE);
        NotificationChannel channel = new NotificationChannel(CHANNEL,
                "无线音频接收", NotificationManager.IMPORTANCE_LOW);
        channel.setDescription("保持 USB DAC 无线音频接收运行");
        nm.createNotificationChannel(channel);
        Intent open = new Intent(this, MainActivity.class);
        PendingIntent pending = PendingIntent.getActivity(this, 0, open,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        Notification notification = new Notification.Builder(this, CHANNEL)
                .setSmallIcon(android.R.drawable.stat_sys_headset)
                .setContentTitle("LAN Audio Receiver")
                .setContentText("无线接收端正在运行，USB DAC 输出")
                .setContentIntent(pending)
                .setOngoing(true)
                .build();
        startForeground(NOTICE, notification);
        PowerManager pm = (PowerManager)getSystemService(POWER_SERVICE);
        wakeLock = pm.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "LanAudio:receiver");
        wakeLock.setReferenceCounted(false);
        wakeLock.acquire();
        audioManager = (AudioManager)getSystemService(AUDIO_SERVICE);
        registerUsbLifecycle();
        try {
            audioManager.requestAudioFocus(focusListener, AudioManager.STREAM_MUSIC,
                    AudioManager.AUDIOFOCUS_GAIN);
        } catch (Throwable ignored) { }
        phase = "正在启动";
    }

    @Override public int onStartCommand(Intent intent, int flags, int startId) {
        if (intent != null && ACTION_STOP.equals(intent.getAction())) {
            stopSelf();
            return START_NOT_STICKY;
        }
        String action = intent == null ? ACTION_START : intent.getAction();
        if (ACTION_MIC_STOP.equals(action)) {
            PhoneMic.stop(this, true);
            return START_NOT_STICKY;
        }
        boolean micStart = ACTION_MIC_START.equals(action);
        if (micStart) PhoneMic.start(this);
        boolean reload = ACTION_RELOAD.equals(action);
        String wanted;
        if (reload || micStart) wanted = explicitRoute(this);
        else if (ACTION_START_ALSA.equals(action)) wanted = "alsa";
        else if (ACTION_START_AUTO.equals(action)) wanted = explicitRoute(this);
        else wanted = "audiotrack";
        preferredRoute = explicitRoute(this);
        // The buffer target is shared by both explicit routes. Low targets are
        // experimental and may underrun on some devices, but must be honored.
        targetLatencyMs = Math.max(50, Math.min(1000, preferredReceiverLatencyMs));
        if (!running || reload || !wanted.equals(engineMode)) {
            if (running && !stopEngineOnly()) return START_NOT_STICKY;
            engineMode = wanted;
            rootRetargetRequested = false;
            startEngine();
        }
        return START_NOT_STICKY;
    }

    private Notification foregroundNotification(String text) {
        Intent open = new Intent(this, MainActivity.class);
        PendingIntent pending = PendingIntent.getActivity(this, 0, open,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        return new Notification.Builder(this, CHANNEL)
                .setSmallIcon(android.R.drawable.stat_sys_headset)
                .setContentTitle("LAN Audio Receiver")
                .setContentText(text)
                .setContentIntent(pending)
                .setOngoing(true)
                .build();
    }

    void activateMicForeground() {
        Notification n = foregroundNotification("手机麦克风正在发送");
        if (Build.VERSION.SDK_INT >= 30) {
            startForeground(NOTICE, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK
                    | ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE);
        } else startForeground(NOTICE, n);
    }

    void restoreReceiverForeground() {
        Notification n = foregroundNotification("无线接收端正在运行，USB DAC 输出");
        if (Build.VERSION.SDK_INT >= 30) {
            startForeground(NOTICE, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK);
        } else startForeground(NOTICE, n);
    }

    public static void loadPreferences(Context c) {
        android.content.SharedPreferences p = c.getSharedPreferences(PREFS, 0);
        preferredRoute = p.getString("route", "audiotrack");
        if (!"audiotrack".equals(preferredRoute) && !"alsa".equals(preferredRoute)) preferredRoute = "audiotrack";
        // Two user-facing codecs only: Opus and raw FLOAT32. Old PCM /
        // FLOAT16 / FLOAT64 selections migrate to Opus.
        preferredCodec = "float".equals(p.getString("codec", "opus")) ? "float" : "opus";
        // Raw tuning UI was removed; keep safe fixed values for the legacy
        // decoder fields and for clearing old Windows-side tuning in status.
        preferredPcmBits = 16;
        preferredFloatBits = 32;
        preferredAlsaBits = p.getInt("alsa_bits", 32);
        if (preferredAlsaBits != 16 && preferredAlsaBits != 32) preferredAlsaBits = 32;
        preferredAlsaRate = validRate(p.getInt("alsa_sample_rate", 48000));
        preferredAlsaFormat = p.getString("alsa_format", preferredAlsaBits == 16 ? "S16_LE" : preferredAlsaBits == 24 ? "S24_LE" : "S32_LE");
        if (!"U8".equals(preferredAlsaFormat) && !"S16_LE".equals(preferredAlsaFormat) && !"S24_LE".equals(preferredAlsaFormat) && !"S32_LE".equals(preferredAlsaFormat) && !"FLOAT_LE".equals(preferredAlsaFormat) && !"FLOAT64_LE".equals(preferredAlsaFormat)) preferredAlsaFormat = "S32_LE";
        rootAlsaSupports16 = p.getBoolean("dac_supports_s16", true);
        preferredAlsaBits = "U8".equals(preferredAlsaFormat) ? 8 : "S16_LE".equals(preferredAlsaFormat) ? 16 : "S24_LE".equals(preferredAlsaFormat) ? 24 : "FLOAT64_LE".equals(preferredAlsaFormat) ? 64 : 32;
        rootAlsaFormat = preferredAlsaFormat;
        rootAlsaRate = preferredAlsaRate;
        preferredWireFormat = "float".equals(preferredCodec) ? "float32" : "opus";
        preferredOpusBitrateKbps = clamp(p.getInt("opus_bitrate_kbps", 128), 16, 256);
        preferredOpusComplexity = clamp(p.getInt("opus_complexity", 6), 0, 10);
        preferredOpusVbr = p.getBoolean("opus_vbr", false);
        preferredOpusFec = p.getBoolean("opus_fec", true);
        preferredOpusLossPercent = clamp(p.getInt("opus_loss_percent", 10), 0, 100);
        // Opus UI is intentionally simplified: advanced encoder knobs stay at safe defaults.
        preferredOpusApplication = "audio";
        preferredOpusSignal = "auto";
        preferredOpusBandwidth = "fullband";
        preferredOpusDtx = false;
        preferredOpusConstrainedVbr = false;
        preferredPcm16Dither = false;
        preferredFloat32Clipping = "hard";
        preferredRawGainTenths = 0;
        preferredReceiverLatencyMs = clamp(p.getInt("receiver_latency_ms", 200), 50, 1000);
        preferredCaptureBufferMs = 20;
    }

    private static String explicitRoute(Context c) {
        String r = c.getSharedPreferences(PREFS, 0).getString("route", "audiotrack");
        return "alsa".equals(r) ? "alsa" : "audiotrack";
    }

    private static int clamp(int value, int min, int max) { return Math.max(min, Math.min(max, value)); }
    private static int validRate(int value) { switch (value) { case 8000: case 11025: case 12000: case 16000: case 22050: case 24000: case 32000: case 44100: case 48000: case 64000: case 88200: case 96000: case 128000: case 176400: case 192000: case 352800: case 384000: case 705600: case 768000: return value; default: return 48000; } }

    @Override public IBinder onBind(Intent intent) { return null; }

    @Override public void onDestroy() {
        PhoneMic.stop(this, false);
        shutdown();
        unregisterUsbLifecycle();
        if (audioManager != null) {
            try { audioManager.abandonAudioFocus(focusListener); } catch (Throwable ignored) { }
        }
        if (wakeLock != null && wakeLock.isHeld()) {
            try { wakeLock.release(); } catch (Throwable ignored) { }
        }
        stopForeground(STOP_FOREGROUND_REMOVE);
        super.onDestroy();
    }

    private synchronized void startEngine() {
        if (running) return;
        running = true;
        active = true;
        startedAtMs = System.currentTimeMillis();
        phase = "正在打开网络端口";
        final int generation = ++engineGeneration;
        audioThread = new Thread(new Runnable() { @Override public void run() { engineLoop(generation); } },
                "lan-audio-receiver");
        audioThread.start();
    }

    private void shutdown() {
        running = false;
        active = false;
        phase = "已停止";
        stopRootAlsaHelper();
        close(client);
        close(audioServer);
        close(controlServer);
        close(discoverySocket);
        if (httpThread != null) httpThread.interrupt();
        if (discoveryThread != null) discoveryThread.interrupt();
        if (audioThread != null) audioThread.interrupt();
        AudioTrack t = currentTrack;
        if (t != null) { try { t.pause(); t.flush(); t.release(); } catch (Throwable ignored) { } }
        currentTrack = null;
    }

    private synchronized boolean stopEngineOnly() {
        Thread old = audioThread;
        shutdown();
        try { if (old != null && old != Thread.currentThread()) old.join(12000); } catch (Throwable ignored) { }
        if (old != null && old.isAlive()) { phase = "切换失败：旧输出引擎未停止，请重试"; return false; }
        audioThread = null;
        return true;
    }

    private static String runSu(String command) {
        try {
            Process p = Runtime.getRuntime().exec(new String[]{"su", "-c", command});
            if (!p.waitFor(12, java.util.concurrent.TimeUnit.SECONDS)) { try { p.destroy(); } catch (Throwable ignored) { } return null; }
            java.io.ByteArrayOutputStream out = new java.io.ByteArrayOutputStream();
            java.io.InputStream in = p.getInputStream(); byte[] b = new byte[2048]; int n;
            while ((n = in.read(b)) > 0) out.write(b, 0, n);
            return new String(out.toByteArray(), StandardCharsets.UTF_8);
        } catch (Throwable t) { return null; }
    }

    private boolean launchRootAlsaHelper() {
        rootAlsaRunning = false; rootAlsaCard = -1; rootAlsaId = "";
        String cards = runSu("cat /proc/asound/cards");
        if (cards == null) { rootAlsaMessage = "未获得root授权：请允许APK的root请求后重试"; usbEvent(rootAlsaMessage); return false; }
        java.util.regex.Matcher m = java.util.regex.Pattern.compile("(?m)^\\s*(\\d+)\\s+\\[([^\\]]+)\\].*USB-Audio").matcher(cards);
        if (!m.find()) { rootAlsaMessage = "root可访问，但未发现ALSA USB DAC声卡"; usbEvent(rootAlsaMessage); return false; }
        rootAlsaCard = Integer.parseInt(m.group(1)); rootAlsaId = m.group(2).trim();
        if (!ensureBundledRootHelper()) { rootAlsaMessage = "APK内置root helper解包/校验失败"; usbEvent(rootAlsaMessage); return false; }
        String mod = "/data/adb/lanaudio-helper";
        runSu("pkill -9 -f " + mod + "/bin/link3-receiver >/dev/null 2>&1; true");
        String streamCaps = runSu("cat /proc/asound/card" + rootAlsaCard + "/stream0");
        boolean dacSupports16 = streamCaps != null && streamCaps.contains("Format: S16_LE");
        rootAlsaSupports16 = dacSupports16;
        getSharedPreferences(PREFS, 0).edit().putBoolean("dac_supports_s16", dacSupports16).apply();
        rootAlsaFormat = preferredAlsaFormat;
        rootAlsaRate = preferredAlsaRate;
        boolean customAlsa = !("S32_LE".equals(rootAlsaFormat) && preferredAlsaRate == 48000);
        String alsaConfigPath = mod + "/share/alsa/alsa.conf";
        String alsaDevice = "hw:" + rootAlsaCard + ",0";
        if (customAlsa) {
            String alsaCfg = "<" + mod + "/share/alsa/alsa.conf>\npcm.lanforce {\n type plug\n slave {\n pcm \"hw:" + rootAlsaCard + ",0\"\n format \"" + rootAlsaFormat + "\"\n rate " + rootAlsaRate + "\n channels 2\n }\n}\n";
            String encoded = android.util.Base64.encodeToString(alsaCfg.getBytes(StandardCharsets.UTF_8), android.util.Base64.NO_WRAP);
            runSu("echo " + encoded + " | base64 -d > " + mod + "/alsa-selected.conf");
            alsaConfigPath = mod + "/alsa-selected.conf";
            alsaDevice = "lanforce";
        }
        String cmd = "export ALSA_CONFIG_PATH=" + alsaConfigPath + "; " + (customAlsa ? "export LANAUDIO_ALLOW_CONVERSION=1; " : "") +
                "( " + mod + "/lib/ld-musl-aarch64.so.1 --library-path " + mod + "/lib " + mod + "/bin/link3-receiver" +
                " -u -p 4010 -o alsa -d " + alsaDevice + " -t " + targetLatencyMs + " -v > " + mod + "/helper.log 2>&1 < /dev/null & echo $! > " + mod + "/helper.pid )";
        String result = runSu(cmd);
        try { Thread.sleep(1200); } catch (Throwable ignored) { }
        String alive = runSu("pid=$(cat " + mod + "/helper.pid 2>/dev/null); if test -n \"$pid\" && kill -0 \"$pid\" 2>/dev/null && tr '\\000' ' ' < /proc/$pid/cmdline 2>/dev/null | grep -q '/data/adb/lanaudio-helper/'; then echo ALIVE; fi");
        rootAlsaRunning = alive != null && alive.contains("ALIVE");
        rootAlsaMessage = rootAlsaRunning ? "root ALSA helper已启动" : "root ALSA helper启动失败，请检查DAC是否被占用或输出格式是否受支持";
        usbEvent(rootAlsaMessage + " card=" + rootAlsaCard + " id=" + rootAlsaId);
        return rootAlsaRunning;
    }

    private void stopRootAlsaHelper() {
        if ("alsa".equals(engineMode) || rootAlsaRunning) {
            runSu("p=$(cat /data/adb/lanaudio-helper/helper.pid 2>/dev/null); if [ -n \"$p\" ] && tr '\\000' ' ' < /proc/$p/cmdline 2>/dev/null | grep -q '/data/adb/lanaudio-helper/'; then kill \"$p\" 2>/dev/null; fi; true");
            rootAlsaRunning = false;
        }
    }

    private boolean ensureBundledRootHelper() {
        String dest = "/data/adb/lanaudio-helper";
        try {
            java.io.ByteArrayOutputStream mf = new java.io.ByteArrayOutputStream();
            try (java.io.InputStream mi = getAssets().open("helper-version.txt")) { byte[] mb = new byte[1024]; int mn; while ((mn = mi.read(mb)) > 0) mf.write(mb, 0, mn); }
            String expected = new String(mf.toByteArray(), StandardCharsets.US_ASCII).trim();
            if (expected.length() == 0) return false;
            String ready = runSu("test -x " + dest + "/bin/link3-receiver && test -x " + dest + "/lib/ld-musl-aarch64.so.1 && test -f " + dest + "/share/alsa/alsa.conf && cat " + dest + "/helper-version.txt 2>/dev/null");
            if (ready != null && ready.contains(expected)) return true;
            java.io.File stage = new java.io.File(getFilesDir(), "root-helper");
            copyAssetTree("", stage);
            runSu("rm -rf " + dest + "; cp -R \"" + stage.getAbsolutePath() + "\" " + dest + "; chmod 755 " + dest + " " + dest + "/bin " + dest + "/lib " + dest + "/bin/link3-receiver " + dest + "/lib/ld-musl-aarch64.so.1; chown -R 0:0 " + dest + "; chcon -R u:object_r:system_file:s0 " + dest + "; echo COPIED");
            String verify = runSu("test -x " + dest + "/bin/link3-receiver && test -x " + dest + "/lib/ld-musl-aarch64.so.1 && cat " + dest + "/helper-version.txt");
            return verify != null && verify.contains(expected);
        } catch (Throwable t) { return false; }
    }

    private void copyAssetTree(String assetPath, java.io.File target) throws IOException {
        String[] children = getAssets().list(assetPath);
        if (children == null || children.length == 0) {
            target.getParentFile().mkdirs();
            try (java.io.InputStream in = getAssets().open(assetPath); java.io.FileOutputStream out = new java.io.FileOutputStream(target)) {
                byte[] buf = new byte[8192]; int n; while ((n = in.read(buf)) > 0) out.write(buf, 0, n);
            }
        } else {
            target.mkdirs();
            for (String child : children) copyAssetTree(assetPath.length() == 0 ? child : assetPath + "/" + child, new java.io.File(target, child));
        }
    }

    private static void close(Closeable c) {
        if (c != null) { try { c.close(); } catch (Throwable ignored) { } }
    }

    private void engineLoop(int generation) {
        try {
            controlServer = new ServerSocket();
            controlServer.setReuseAddress(true);
            controlServer.bind(new InetSocketAddress(4011));
            discoverySocket = new DatagramSocket(null);
            discoverySocket.setReuseAddress(true);
            discoverySocket.setBroadcast(true);
            discoverySocket.bind(new InetSocketAddress(4012));
            if (!"alsa".equals(engineMode)) {
                audioServer = new ServerSocket();
                audioServer.setReuseAddress(true);
                audioServer.bind(new InetSocketAddress(4013));
                audioServer.setSoTimeout(300);
            }
        } catch (Exception ex) {
            startupErrors++;
            phase = "端口被占用：请关闭其他占用4011控制端口的接收端后重试（" + shortMessage(ex) + "）";
            active = false;
            running = false;
            close(controlServer); close(discoverySocket); close(audioServer);
            return;
        }

        httpThread = new Thread(new Runnable() { @Override public void run() { httpLoop(); } },
                "lan-audio-control");
        discoveryThread = new Thread(new Runnable() { @Override public void run() { discoveryLoop(); } },
                "lan-audio-discovery");
        httpThread.start();
        discoveryThread.start();
        try {
            if ("alsa".equals(engineMode)) {
                boolean started = launchRootAlsaHelper();
                boolean everStarted = started;
                int startupFailures = 0;
                int restartCount = 0;
                long nextProbe = System.currentTimeMillis() + 1200;
                long nextDacProbe = System.currentTimeMillis() + 2500;
                long nextStartProbe = System.currentTimeMillis() + 3000;
                while (running) {
                    boolean waitingForDac = !started && rootAlsaId.isEmpty()
                            && (rootAlsaMessage.isEmpty() || rootAlsaMessage.contains("未发现ALSA USB DAC"));
                    if (rootRetargetRequested) {
                        rootRetargetRequested = false;
                        if (started) {
                            started = launchRootAlsaHelper();
                            if (started) { everStarted = true; restartCount = 0; startupFailures = 0; }
                        }
                    }
                    if (started) phase = "root ALSA兼容：" + rootAlsaId + "，UDP/S32";
                    else if (waitingForDac) phase = "等待 USB DAC 插入";
                    else if (!everStarted && !rootAlsaId.isEmpty() && startupFailures < 5) phase = "正在准备 root ALSA 输出";
                    else phase = rootAlsaMessage;
                    Thread.sleep(500);
                    long now = System.currentTimeMillis();
                    if (waitingForDac) {
                        // No DAC is a normal idle state for root ALSA. Do not spawn a
                        // helper on a bogus card and never report "helper exited".
                        // Probe gently; when a USB DAC appears, launch automatically.
                        if (now >= nextDacProbe) {
                            nextDacProbe = now + 2500;
                            started = launchRootAlsaHelper();
                            if (started) { restartCount = 0; everStarted = true; startupFailures = 0; }
                        }
                        continue;
                    }
                    if (!started && rootAlsaId.isEmpty()) continue; // no root grant / unpack failure: preserve its message
                    if (!started && !everStarted) {
                        // Just-plugged USB DACs can need a moment to create /dev/snd nodes.
                        // Retry initial startup a bounded number of times without counting
                        // a helper crash/restart.
                        if (startupFailures < 5 && now >= nextStartProbe) {
                            nextStartProbe = now + 3000;
                            started = launchRootAlsaHelper();
                            if (started) { everStarted = true; restartCount = 0; startupFailures = 0; }
                            else if (!rootAlsaId.isEmpty()) {
                                startupFailures++;
                                usbEvent("root ALSA initial start failed; retry " + startupFailures);
                            }
                        }
                        continue;
                    }
                    if (now < nextProbe) continue;
                    nextProbe = now + 1200;
                    String aliveProbe = runSu("if grep -q 'USB-Audio' /proc/asound/cards 2>/dev/null; then p=$(cat /data/adb/lanaudio-helper/helper.pid 2>/dev/null); if [ -n \"$p\" ] && kill -0 \"$p\" 2>/dev/null && tr '\\000' ' ' < /proc/$p/cmdline 2>/dev/null | grep -q '/data/adb/lanaudio-helper/'; then echo ALIVE; fi; else echo NO_DAC; fi");
                    boolean alive = aliveProbe != null && aliveProbe.contains("ALIVE");
                    if (alive) { rootAlsaRunning = true; started = true; continue; }
                    rootAlsaRunning = false;
                    boolean dacGone = aliveProbe != null && aliveProbe.contains("NO_DAC");
                    if (dacGone) {
                        // The DAC may be physically removed while the receiver process is
                        // still alive. Never keep advertising a phantom DAC to discovery.
                        stopRootAlsaHelper();
                        rootAlsaId = ""; rootAlsaCard = -1;
                        rootAlsaMessage = "root可访问，但未发现ALSA USB DAC声卡";
                        started = false; everStarted = false; startupFailures = 0; restartCount = 0;
                        phase = "等待 USB DAC 插入";
                        continue;
                    }
                    if (started && restartCount < 2) {
                        restartCount++;
                        helperRestarts++;
                        usbEvent("root ALSA helper exited; restart attempt " + restartCount);
                        started = launchRootAlsaHelper();
                        if (started) { everStarted = true; restartCount = Math.max(1, restartCount); }
                        else startupFailures = 5;
                    } else if (started) {
                        started = false;
                        startupFailures = 5;
                        phase = "root ALSA helper启动失败，请检查DAC格式或切回免root";
                        rootAlsaMessage = phase;
                    }
                }
            }
            while (running) {
                AudioDeviceInfo available = findUsbDac();
                usbReady = available != null;
                if (available != null) routeName = deviceName(available);
                phase = usbReady ? "等待 Windows 发送端" : "等待 USB DAC 插入";
                if (!usbReady)
                {
                    // Do not accept/reject a reconnecting sender in a tight
                    // loop while the DAC is physically absent. Back off until
                    // USB attach callbacks clear usbRouteRemoved and the audio
                    // device list contains a DAC again.
                    Thread.sleep(300);
                    continue;
                }
                Socket socket;
                try { socket = audioServer.accept(); }
                catch (java.net.SocketTimeoutException idlePoll) { continue; }
                client = socket;
                socket.setTcpNoDelay(true);
                try { socket.setReceiveBufferSize(256 * 1024); } catch (Throwable ignored) { }
                if (!running) break;
                // Some vendor ROMs hide the USB route from getDevices() for
                // unprivileged apps but still route a media AudioTrack to it.
                // Create the track, then verify getRoutedDevice() before any
                // real PCM is written. A non-USB route is rejected explicitly.
                AudioDeviceInfo dac = available != null ? available : findUsbDac();
                phase = dac == null ? "正在验证系统 USB 自动路由" : "正在准备 AudioTrack / USB 输出";
                receiveStream(socket.getInputStream(), dac);
                close(socket);
                client = null;
            }
        } catch (Exception ex) {
            if (running) {
                runtimeErrors++;
                phase = "接收错误：" + shortMessage(ex);
            }
        } finally {
            if (generation != engineGeneration) return;
            if ("alsa".equals(engineMode)) stopRootAlsaHelper();
            close(client); client = null;
            close(audioServer); audioServer = null;
            close(controlServer); controlServer = null;
            close(discoverySocket); discoverySocket = null;
            active = false;
            if (running) running = false;
        }
    }

    private static String shortMessage(Throwable t) {
        String s = t.getMessage();
        return s == null || s.length() == 0 ? t.getClass().getSimpleName() : s;
    }

    private boolean usbPresent() { return findUsbDac() != null; }

    private static synchronized void usbEvent(String text) {
        String stamp = new java.text.SimpleDateFormat("HH:mm:ss.SSS", Locale.US).format(new java.util.Date());
        String next = stamp + " " + text + " | " + usbEventHistory;
        usbEventHistory = next.length() > 1800 ? next.substring(0, 1800) : next;
    }

    private void registerUsbLifecycle() {
        refreshAttachedUsbNames("initial");
        usbAudioCallback = new android.media.AudioDeviceCallback() {
            @Override public void onAudioDevicesAdded(AudioDeviceInfo[] addedDevices) {
                boolean usb = false;
                for (AudioDeviceInfo d : addedDevices) if (d.getType() == AudioDeviceInfo.TYPE_USB_HEADSET || d.getType() == AudioDeviceInfo.TYPE_USB_DEVICE) usb = true;
                if (usb) {
                    usbRouteRemoved = false;
                    usbStableSinceMs = System.currentTimeMillis();
                    String added = "";
                    for (AudioDeviceInfo d : addedDevices) if (d.getType() == AudioDeviceInfo.TYPE_USB_HEADSET || d.getType() == AudioDeviceInfo.TYPE_USB_DEVICE) added = deviceName(d);
                    usbPresenceDiag = "audio route added: " + added;
                    usbEvent("AudioDeviceCallback added " + added);
                }
            }
            @Override public void onAudioDevicesRemoved(AudioDeviceInfo[] removedDevices) {
                boolean usb = false;
                for (AudioDeviceInfo d : removedDevices) if (d.getType() == AudioDeviceInfo.TYPE_USB_HEADSET || d.getType() == AudioDeviceInfo.TYPE_USB_DEVICE) usb = true;
                if (usb) {
                    usbRouteRemoved = true;
                    applyFocusVolume(currentTrack, 2);
                    usbPresenceDiag = "audio route removed callback fired";
                    usbStableSinceMs = 0;
                    usbEvent("AudioDeviceCallback removed USB device");
                }
            }
        };
        try { audioManager.registerAudioDeviceCallback(usbAudioCallback, new Handler(Looper.getMainLooper())); } catch (Throwable ignored) { }
        usbReceiver = new BroadcastReceiver() {
            @Override public void onReceive(android.content.Context context, Intent intent) {
                UsbDevice dev = intent.getParcelableExtra(UsbManager.EXTRA_DEVICE);
                String key = dev == null ? "unknown" : dev.getDeviceName();
                boolean detached = UsbManager.ACTION_USB_DEVICE_DETACHED.equals(intent.getAction());
                synchronized (usbNamesLock) {
                    if (detached) attachedUsbNames.remove(key); else attachedUsbNames.add(key);
                    usbPresenceDiagRebuild(detached ? "broadcast detached " + key : "broadcast attached " + key);
                }
                if (detached) {
                    usbRouteRemoved = true;
                    usbStableSinceMs = 0;
                    applyFocusVolume(currentTrack, 2);
                    usbEvent("USB_DEVICE_DETACHED " + key);
                } else {
                    usbRouteRemoved = false;
                    usbStableSinceMs = System.currentTimeMillis();
                    usbEvent("USB_DEVICE_ATTACHED " + key);
                }
            }
        };
        IntentFilter filter = new IntentFilter();
        filter.addAction(UsbManager.ACTION_USB_DEVICE_ATTACHED);
        filter.addAction(UsbManager.ACTION_USB_DEVICE_DETACHED);
        try {
            if (Build.VERSION.SDK_INT >= 33) registerReceiver(usbReceiver, filter, android.content.Context.RECEIVER_NOT_EXPORTED);
            else registerReceiver(usbReceiver, filter);
        } catch (Throwable ignored) { }
    }

    private void unregisterUsbLifecycle() {
        try { if (audioManager != null && usbAudioCallback != null) audioManager.unregisterAudioDeviceCallback(usbAudioCallback); } catch (Throwable ignored) { }
        try { if (usbReceiver != null) unregisterReceiver(usbReceiver); } catch (Throwable ignored) { }
    }

    private void refreshAttachedUsbNames(String reason) {
        try {
            UsbManager um = (UsbManager)getSystemService(USB_SERVICE);
            if (um == null) return;
            synchronized (usbNamesLock) {
                attachedUsbNames.clear();
                for (UsbDevice d : um.getDeviceList().values()) attachedUsbNames.add(d.getDeviceName());
                usbPresenceDiagRebuild(reason);
            }
        } catch (Throwable ignored) { }
    }

    private void usbPresenceDiagRebuild(String reason) {
        usbPresenceDiag = reason + "; attached=" + attachedUsbNames.size() + " [" + android.text.TextUtils.join(",", attachedUsbNames) + "]";
    }

    // Android's vendor audio policy can keep a routed USB device cached after
    // the kernel has already removed its sound card. Trust the unprivileged
    // /proc/asound/cards view as an additional physical-presence check.
    private boolean kernelUsbAudioPresent() {
        try {
            android.hardware.usb.UsbManager um = (android.hardware.usb.UsbManager)getSystemService(USB_SERVICE);
            if (um != null) {
                java.util.Map<String, android.hardware.usb.UsbDevice> attached = um.getDeviceList();
                if (attached != null) return !attached.isEmpty();
            }
            java.io.File[] cards = new java.io.File("/sys/class/sound").listFiles();
            if (cards != null) {
                for (java.io.File card : cards) {
                    if (card.getName().matches("card[1-9][0-9]*")) return true;
                }
                return false;
            }
            byte[] raw = java.nio.file.Files.readAllBytes(java.nio.file.Paths.get("/proc/asound/cards"));
            String text = new String(raw, StandardCharsets.UTF_8).toLowerCase(Locale.US);
            return text.contains("usb-audio") || text.contains("usb audio");
        } catch (Throwable unavailable) {
            return true; // fall back to AudioManager route checks on restricted ROMs
        }
    }

    private AudioDeviceInfo findUsbDac() {
        if (usbRouteRemoved) return null;
        if (!kernelUsbAudioPresent()) {
            devicesText = "kernel USB-Audio card absent";
            return null;
        }
        AudioDeviceInfo headset = null;
        AudioDeviceInfo fallback = null;
        StringBuilder seen = new StringBuilder();
        for (AudioDeviceInfo d : audioManager.getDevices(AudioManager.GET_DEVICES_OUTPUTS)) {
            if (seen.length() > 0) seen.append(", ");
            seen.append(d.getType()).append(":").append(deviceName(d));
            if (d.getType() == AudioDeviceInfo.TYPE_USB_HEADSET) headset = d;
            if (d.getType() == AudioDeviceInfo.TYPE_USB_DEVICE) fallback = d;
        }
        devicesText = seen.toString();
        return headset != null ? headset : fallback;
    }

    private static String deviceName(AudioDeviceInfo d) {
        CharSequence p = d.getProductName();
        return p == null ? "USB Audio" : p.toString();
    }

    private static void readFully(InputStream in, byte[] b) throws IOException {
        readFully(in, b, 0, b.length);
    }

    private static void readFully(InputStream in, byte[] b, int offset, int length) throws IOException {
        int got = 0;
        while (got < length) {
            int n = in.read(b, offset + got, length - got);
            if (n < 0) throw new IOException("发送端已关闭连接");
            got += n;
        }
    }

    /**
     * One TCP connection = one AudioTrack lifetime. Normal sender disconnect is
     * not an error: the engine returns to accept() and is ready for reconnect.
     * Fixed low-latency target avoids the old experimental adaptive logic.
     */
    private void receiveStream(InputStream raw, AudioDeviceInfo dac) {
        BufferedInputStream in = new BufferedInputStream(raw, 16 * 1024);
        AudioTrack track = null;
        int currentRate = 0;
        int capacity = 0;
        int activeFrames = 0;
        long localPackets = 0;
        long overfeed = 0;
        final int payloadFloats = 288;   // legacy FLOAT32/PCM16 packet has 288 samples
        final int opusSamples = 960 * 2; // 20 ms at 48 kHz, stereo
        byte[] frame = new byte[5 + 1300];
        float[] samples = new float[opusSamples * 6 + 32];
        // Concentus' FEC path can write a full 20 ms concealment frame while
        // reporting its per-channel sample count. Keep extra room here.
        short[] opusDecoded = new short[opusSamples * 3];
        OpusDecoder opusDecoder = null;
        int expectedSequence = -1;
        long plcFrames = 0;
        routeName = dac == null ? "正在验证系统 USB 自动路由" : deviceName(dac);
        try {
            while (running) {
                if (usbRouteRemoved) throw new RouteException("USB DAC 路由已移除，已停止输出");
                readFully(in, frame, 0, 5);
                int code = frame[0] & 0xff;
                int bits = frame[1] & 0xff;
                int channels = frame[2] & 0xff;
                int headerBytes = 5;
                int rate;
                if (code == 0) {
                    readFully(in, frame, 5, 1); headerBytes = 6;
                    int[] rates = new int[]{8000,11025,12000,16000,22050,24000,32000,44100,48000,64000,88200,96000,128000,176400,192000,352800,384000,705600,768000};
                    int ix = frame[5] & 0xff; rate = ix < rates.length ? rates[ix] : 0;
                } else rate = (code >= 128 ? 44100 : 48000) * (code % 128);
                if ((bits != 16 && bits != 32 && bits != 33 && bits != 34 && bits != 35 && bits != 36 && bits != 37 && bits != 38) || channels != 2 || rate < 8000 || rate > 768000) {
                    throw new IOException("协议不匹配：未知编码bits=" + bits);
                }
                int payloadBytes = bits == 34 ? (frame[3] & 0xff) | ((frame[4] & 0xff) << 8) : bits == 37 ? 288 : bits == 16 || bits == 38 ? 576 : bits == 36 ? 864 : 1152;
                if (bits == 34 && (payloadBytes < 4 || payloadBytes > 1300))
                    throw new IOException("Opus包长度无效: " + payloadBytes);
                readFully(in, frame, headerBytes, payloadBytes);
                wireFormat = bits == 34 ? "opus" : bits == 37 ? "pcm8" : bits == 16 ? "pcm16" : bits == 36 ? "pcm24" : bits == 32 ? "pcm32" : bits == 38 ? "float16" : bits == 35 ? "float64" : "float32";
                if (track == null || currentRate != rate) {
                    if (track != null) { try { track.pause(); track.flush(); track.release(); } catch (Throwable ignored) { } }
                    track = createTrack(rate, dac);
                    currentTrack = track;
                    currentRate = rate;
                    capacity = track.getBufferSizeInFrames();
                    activeFrames = capacity;
                    sampleRate = rate;
                    bufferFrames = capacity;
                    underruns = 0;
                    insertedFrames = 0;
                    localPackets = 0;
                    overfeed = 0;
                    opusDecoder = bits == 34 ? new OpusDecoder(rate, 2) : null;
                    expectedSequence = -1;
                    plcFrames = 0;
                    plcFrameCount = 0;
                    fecFrameCount = 0;
                    int prefill = capacity * 85 / 100;
                    float[] zeros = new float[8192];
                    while (prefill > 0) {
                        int count = Math.min(prefill, zeros.length / 2);
                        int wrote = track.write(zeros, 0, count * 2, AudioTrack.WRITE_BLOCKING);
                        if (wrote <= 0) throw new IOException("AudioTrack 预填充失败: " + wrote);
                    prefill -= wrote / 2;
                    }
                    phase = "AudioTrack 已预填充，正在启动输出";
                    track.play();
                    applyFocusVolume(track, focusMode);
                    phase = "正在核对 AudioTrack 实际输出设备";
                    AudioDeviceInfo routed = track.getRoutedDevice();
                    if (routed == null) { Thread.sleep(60); routed = track.getRoutedDevice(); }
                    int routedType = routed == null ? -1 : routed.getType();
                    routeDiagnostic = "after play=" + routedType + ":"
                            + (routed == null ? "null" : deviceName(routed)) + "; preferred=" + preferredRouteAccepted;
                    if (routedType == AudioDeviceInfo.TYPE_USB_HEADSET || routedType == AudioDeviceInfo.TYPE_USB_DEVICE) {
                        routeName = deviceName(routed);
                        usbReady = true;
                    } else {
                        usbReady = false;
                        routeName = "系统未路由到 USB：" + (routed == null ? "未知输出" : deviceName(routed));
                        throw new RouteException("系统将 AudioTrack 路由到内置/非USB输出；已拒绝发送声音");
                    }
                    phase = "正在接收：" + wireFormat.toUpperCase(Locale.US) + "，输出 " + (rate / 1000) + " kHz";
                }
                int decodedFrames = 144;
                if (bits == 34) {
                    int sequence = (frame[5] & 0xff) | ((frame[6] & 0xff) << 8);
                    int gap = expectedSequence < 0 ? 0 : (sequence - expectedSequence) & 0xffff;
                    int fill = 0;
                    int rawLength = payloadBytes - 2;
                    if (gap == 1) {
                        // The next Opus packet carries LBRR redundancy for the
                        // missing previous frame. Decode it as FEC first, then
                        // decode the same packet normally for the current frame.
                        int recovered = opusDecoder.decode(frame, 7, rawLength, opusDecoded, 0, opusSamples, true);
                        if (recovered > 0) {
                            int useFrames = Math.min(recovered, 960);
                            for (int k = 0; k < useFrames * 2; k++) samples[fill++] = opusDecoded[k] / 32768f;
                            fecFrameCount++;
                        }
                    }
                    if (gap > 0 && gap <= 8) {
                        int missingCount = gap - (fill > 0 ? 1 : 0);
                        for (int missing = 0; missing < missingCount; missing++) {
                            int n = opusDecoder.decode(null, 0, 0, opusDecoded, 0, opusSamples, false);
                            if (n <= 0) break;
                            for (int k = 0; k < n * 2; k++) samples[fill++] = opusDecoded[k] / 32768f;
                            plcFrames++;
                            plcFrameCount++;
                        }
                    }
                    expectedSequence = (sequence + 1) & 0xffff;
                    int n = opusDecoder.decode(frame, 7, rawLength, opusDecoded, 0, opusSamples, false);
                    if (n <= 0) throw new IOException("Opus解码失败: " + n);
                    for (int k = 0; k < n * 2; k++) samples[fill++] = opusDecoded[k] / 32768f;
                    decodedFrames = fill / 2;
                } else {
                    int sampleBytes = bits == 37 ? 1 : (bits == 16 || bits == 38) ? 2 : bits == 36 ? 3 : (bits == 33 || bits == 32) ? 4 : 8;
                    int rawSamples = payloadBytes / sampleBytes;
                    decodedFrames = rawSamples / 2;
                    if (bits == 37) {
                        for (int j = 0, pos = headerBytes; j < rawSamples; j++, pos++)
                            samples[j] = frame[pos] / 128f;
                    } else if (bits == 38) {
                        for (int j = 0, pos = headerBytes; j < rawSamples; j++, pos += 2) {
                            int h = (frame[pos] & 0xff) | ((frame[pos + 1] & 0xff) << 8);
                            samples[j] = halfToFloat(h);
                        }
                    } else if (bits == 16) {
                        for (int j = 0, pos = headerBytes; j < rawSamples; j++, pos += 2)
                            samples[j] = (short)((frame[pos] & 0xff) | (frame[pos + 1] << 8)) / 32768f;
                    } else if (bits == 36) {
                        for (int j = 0, pos = headerBytes; j < rawSamples; j++, pos += 3) {
                            int v = (frame[pos] & 0xff) | ((frame[pos + 1] & 0xff) << 8) | (frame[pos + 2] << 16);
                            if ((v & 0x800000) != 0) v |= 0xff000000;
                            samples[j] = v / 8388608f;
                        }
                    } else if (bits == 32) {
                        for (int j = 0, pos = headerBytes; j < rawSamples; j++, pos += 4) {
                            int v = (frame[pos] & 0xff) | ((frame[pos + 1] & 0xff) << 8) | ((frame[pos + 2] & 0xff) << 16) | (frame[pos + 3] << 24);
                            samples[j] = v / 2147483648f;
                        }
                    } else if (bits == 33) {
                        for (int j = 0, pos = headerBytes; j < rawSamples; j++, pos += 4) {
                            int v = (frame[pos] & 0xff) | ((frame[pos + 1] & 0xff) << 8) | ((frame[pos + 2] & 0xff) << 16) | (frame[pos + 3] << 24);
                            samples[j] = Float.intBitsToFloat(v);
                        }
                    } else if (bits == 35) {
                        for (int j = 0, pos = headerBytes; j < rawSamples; j++, pos += 8) {
                            long v = 0;
                            for (int b = 0; b < 8; b++) v |= ((long)(frame[pos + b] & 0xff)) << (8 * b);
                            samples[j] = (float)Double.longBitsToDouble(v);
                        }
                    }
                }
                // Clock drift compensation: duplicate one stereo frame per 1000
                // input frames (0.1%), using the last real sample pair.
                overfeed += decodedFrames;
                int extra = (int)(overfeed / 1000);
                if (extra > 0) {
                    int last = decodedFrames * 2;
                    float l = samples[last - 2], r = samples[last - 1];
                    for (int k = 0; k < extra; k++) {
                        samples[last + k * 2] = l;
                        samples[last + k * 2 + 1] = r;
                    }
                    overfeed -= (long)extra * 1000L;
                    insertedFrames += extra;
                }
                int off = 0, remain = decodedFrames * 2 + extra * 2;
                while (remain > 0) {
                    int wrote = track.write(samples, off, remain, AudioTrack.WRITE_BLOCKING);
                    if (wrote < 0) throw new IOException("AudioTrack.write=" + wrote);
                    if (wrote == 0) { Thread.sleep(2); continue; }
                    off += wrote;
                    remain -= wrote;
                }
                localPackets++;
                packets++;
                if ((localPackets % 120) == 0) {
                    if (!running) break;
                    if (!kernelUsbAudioPresent()) {
                        usbReady = false;
                        routeName = "USB DAC 已断开（内核声卡消失）";
                        throw new RouteException("USB DAC 已断开，已停止真实输出");
                    } else if (usbPresent() || usbReady) {
                        // A previously verified routed USB device may be hidden
                        // from getDevices on this ROM. getRoutedDevice above
                        // established the route; watch for detach below.
                        AudioDeviceInfo now = track.getRoutedDevice();
                        if (now == null || (now.getType() != AudioDeviceInfo.TYPE_USB_HEADSET
                                && now.getType() != AudioDeviceInfo.TYPE_USB_DEVICE)) {
                            usbReady = false;
                            routeDiagnostic += "; detached check="
                                    + (now == null ? "null" : now.getType() + ":" + deviceName(now));
                            throw new RouteException("USB DAC 已断开");
                        }
                    } else if (findUsbDac() == null) throw new RouteException("USB DAC 已断开");
                    if (focusMode > 0) {
                        // Keep consuming the stream so TCP stays healthy, but
                        // duck/mute AudioTrack while a call or other app owns
                        // focus. AUDIOFOCUS_GAIN restores full volume.
                        applyFocusVolume(track, focusMode);
            phase = focusMode == 1 ? "音频焦点被占用，已降低音量" : "音频焦点被占用，已静音";
                    } else {
                        if (track != null) { try { track.setVolume(1f); } catch (Throwable ignored) { } }
                        if ((localPackets % 1200) == 0) {
                        underruns = track.getUnderrunCount();
                        bufferFrames = track.getBufferSizeInFrames();
            phase = "正在接收：" + wireFormat.toUpperCase(Locale.US) + "，输出 " + (currentRate / 1000) + " kHz";
                        }
                    }
                }
            }
        } catch (RouteException ex) {
            if (running) { errors++; usbRouteErrors++; phase = ex.getMessage(); routeDiagnostic += "; rejected: " + ex.getMessage(); usbEvent("route rejected: " + ex.getMessage()); }
        } catch (Exception ex) {
            if (running) {
                phase = "发送端已断开，等待重连";
                routeDiagnostic += "; stream=" + ex.getClass().getSimpleName() + ": " + shortMessage(ex);
            }
        } finally {
            currentTrack = null;
            if (track != null) { try { track.pause(); track.flush(); track.release(); } catch (Throwable ignored) { } }
            sampleRate = 0;
            bufferFrames = 0;
            usbReady = usbPresent();
            if (running) phase = usbReady ? "等待 Windows 发送端" : "等待 USB DAC 插入";
        }
    }

    private static float halfToFloat(int h) {
        int sign = (h & 0x8000) << 16;
        int exp = (h >> 10) & 0x1f;
        int mant = h & 0x3ff;
        int bits;
        if (exp == 0) {
            if (mant == 0) bits = sign;
            else {
                while ((mant & 0x400) == 0) { mant <<= 1; exp--; }
                exp++;
                bits = sign | ((exp + 112) << 23) | ((mant & 0x3ff) << 13);
            }
        } else if (exp == 31) bits = sign | 0x7f800000 | (mant << 13);
        else bits = sign | ((exp + 112) << 23) | (mant << 13);
        return Float.intBitsToFloat(bits);
    }

    private AudioTrack createTrack(int rate, AudioDeviceInfo dac) throws IOException {
        phase = "正在创建 AudioTrack（FLOAT32）";
        int min = AudioTrack.getMinBufferSize(rate, AudioFormat.CHANNEL_OUT_STEREO,
                AudioFormat.ENCODING_PCM_FLOAT);
        if (min <= 0) throw new IOException("AudioTrack.getMinBufferSize=" + min);
        int requestedMs = Math.max(50, Math.min(1000, targetLatencyMs));
        int maxMs = Math.min(1000, requestedMs + 400);
        int maxBytes = Math.max(min, rate * 8 * maxMs / 1000);
        AudioAttributes attrs = new AudioAttributes.Builder()
                .setUsage(AudioAttributes.USAGE_MEDIA)
                .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build();
        AudioFormat format = new AudioFormat.Builder()
                .setEncoding(AudioFormat.ENCODING_PCM_FLOAT)
                .setSampleRate(rate)
                .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO).build();
        AudioTrack t = new AudioTrack.Builder()
                .setAudioAttributes(attrs).setAudioFormat(format)
                .setBufferSizeInBytes(maxBytes)
                .setTransferMode(AudioTrack.MODE_STREAM).build();
        phase = "AudioTrack 已创建，正在设置缓冲";
        if (t.getState() != AudioTrack.STATE_INITIALIZED) {
            int state = t.getState();
            t.release();
            throw new IOException("AudioTrack 初始化失败 state=" + state);
        }
        preferredRouteAccepted = dac != null && t.setPreferredDevice(dac);
        int wantedFrames = rate * requestedMs / 1000;
        int resized = t.setBufferSizeInFrames(wantedFrames);
        phase = "AudioTrack 缓冲就绪，正在预填充";
        if (resized <= 0) resized = t.getBufferSizeInFrames();
        // If a device/HAL enforces a larger minimum, report the real value
        // instead of pretending the requested low-latency size was applied.
        if (dac != null) routeName = deviceName(dac);
        return t;
    }

    private static final class RouteException extends IOException {
        RouteException(String msg) { super(msg); }
    }

    private void discoveryLoop() {
        byte[] buf = new byte[512];
        DatagramPacket packet = new DatagramPacket(buf, buf.length);
        while (running) {
            try {
                discoverySocket.receive(packet);
                String request = new String(packet.getData(), packet.getOffset(), packet.getLength(),
                        StandardCharsets.US_ASCII);
                if (request.startsWith("LINK3_DISCOVER")) {
                    boolean alsaMode = "alsa".equals(engineMode);
                    String reply = "{\"service\":\"link3-audio-bridge\",\"version\":\"1.0.0-apk\","
                            + "\"control_port\":4011,\"receiver_port\":4010,"
                            + "\"name\":\"LAN Audio Receiver (APK)\",\"transport\":\"" + (alsaMode ? "udp-s32" : "tcp-float32") + "\",\"backend\":\"" + (alsaMode ? "alsa" : "android") + "\"}";
                    byte[] b = reply.getBytes(StandardCharsets.UTF_8);
                    discoverySocket.send(new DatagramPacket(b, b.length, packet.getSocketAddress()));
                }
            } catch (Exception ex) {
                if (!running) break;
            }
        }
    }

    private void httpLoop() {
        while (running) {
            Socket c = null;
            try {
                c = controlServer.accept();
                lastControllerIp = c.getInetAddress().getHostAddress();
                PhoneMic.setAllowedHost(lastControllerIp);
                c.setSoTimeout(2500);
                InputStream in = c.getInputStream();
                ByteArrayOutputStream header = new ByteArrayOutputStream();
                int matched = 0;
                while (header.size() < 16384) {
                    int b = in.read();
                    if (b < 0) break;
                    header.write(b);
                    matched = (matched == 0 && b == 13) ? 1 : (matched == 1 && b == 10) ? 2
                            : (matched == 2 && b == 13) ? 3 : (matched == 3 && b == 10) ? 4 : (b == 13 ? 1 : 0);
                    if (matched == 4) break;
                }
                String[] lines = header.toString("UTF-8").split("\\r?\\n");
                if (lines.length == 0) { c.close(); continue; }
                String[] first = lines[0].split(" ");
                String method = first.length > 0 ? first[0] : "GET";
                String path = first.length > 1 ? first[1] : "/";
                int contentLength = 0;
                for (String line : lines) {
                    if (line.toLowerCase(Locale.US).startsWith("content-length:")) {
                        try { contentLength = Integer.parseInt(line.substring(15).trim()); } catch (Throwable ignored) { }
                    }
                }
                byte[] bodyBytes = new byte[Math.max(0, Math.min(8192, contentLength))];
                int have = 0;
                while (have < bodyBytes.length) {
                    int n = in.read(bodyBytes, have, bodyBytes.length - have);
                    if (n < 0) break;
                    have += n;
                }
                String body = new String(bodyBytes, 0, have, StandardCharsets.UTF_8);
                String json;
                if ("/api/mic/start".equals(path) && "POST".equals(method)) {
                    boolean ok = PhoneMic.start(this);
                    json = "{\"ok\":" + ok + ",\"error\":\"" + json(PhoneMic.error()) + "\"" + PhoneMic.jsonFields() + "}";
                } else if ("/api/mic/stop".equals(path) && "POST".equals(method)) {
                    PhoneMic.stop(this, true);
                    json = "{\"ok\":true,\"error\":\"\"" + PhoneMic.jsonFields() + "}";
                } else if ("/api/config".equals(path) && "POST".equals(method)) {
                    String backend = form(body, "backend");
                    String lat = form(body, "latency_ms");
                    if (lat.length() > 0) {
                        try {
                            int v = Math.max(50, Math.min(1000, Integer.parseInt(lat)));
                            if (v != targetLatencyMs) {
                                targetLatencyMs = v;
                                preferredReceiverLatencyMs = v;
                                getSharedPreferences(PREFS, 0).edit().putInt("receiver_latency_ms", v).apply();
                                if ("alsa".equals(engineMode)) rootRetargetRequested = true;
                                else {
                                    Socket activeClient = client;
                                    if (activeClient != null) close(activeClient);
                                }
                            }
                        } catch (Throwable ignored) { }
                    }
                    if (!"alsa".equals(engineMode) && backend.length() > 0 && !"android".equals(backend)) {
                        json = "{\"ok\":false,\"error\":\"免root APK仅支持 Android 原生 AudioTrack 后端\"}";
                    } else json = statusJson();
                } else if ("/api/restart".equals(path) && "POST".equals(method)) {
                    Socket activeClient = client;
                    if (activeClient != null) close(activeClient);
                    json = statusJson();
                } else if ("/api/status".equals(path)) {
                    json = statusJson();
                } else {
                    json = "{\"ok\":false,\"error\":\"not found\"}";
                }
                byte[] outBytes = json.getBytes(StandardCharsets.UTF_8);
                OutputStream out = c.getOutputStream();
                String headerOut = "HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\n"
                        + "Content-Length: " + outBytes.length + "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
                out.write(headerOut.getBytes(StandardCharsets.US_ASCII));
                out.write(outBytes);
                out.flush();
            } catch (Throwable ex) {
                // HTTP serving is control-plane only. Probe timeouts, resets,
                // malformed requests and client disconnects must never enter
                // the audio diagnostics; keep this field reserved and at zero.
            } finally { close(c); }
        }
    }

    private static String form(String body, String key) {
        if (body == null) return "";
        for (String part : body.split("&")) {
            int eq = part.indexOf('=');
            if (eq > 0 && key.equals(part.substring(0, eq))) {
                try { return java.net.URLDecoder.decode(part.substring(eq + 1), "UTF-8"); }
                catch (Throwable ignored) { return part.substring(eq + 1); }
            }
        }
        return "";
    }

    private static String json(String s) {
        if (s == null) return "";
        return s.replace("\\", "\\\\").replace("\"", "\\\"").replace("\r", " ").replace("\n", " ");
    }

    private static String statusJson() {
        if ("alsa".equals(engineMode)) {
            return "{\"ok\":true,\"version\":\"1.0.0-apk-alsa\",\"receiver_pid\":" + android.os.Process.myPid()
                    + ",\"receiver_running\":" + active + ",\"latency_ms\":" + targetLatencyMs
                    + ",\"buffer_frames\":" + (Math.max(1, rootAlsaRate) * Math.max(0, targetLatencyMs) / 1000)
                    + ",\"pcm_present\":" + rootAlsaRunning + ",\"pcm_card\":" + rootAlsaCard
                    + ",\"pcm_id\":\"" + json(rootAlsaId) + "\",\"pcm_format\":\"" + json(rootAlsaFormat) + "\",\"pcm_rate\":" + rootAlsaRate
                    + ",\"pcm_channels\":2,\"pcm_state\":\"" + (rootAlsaRunning ? "RUNNING" : "NO_USB")
                    + "\",\"delay_frames\":0,\"wakelock\":true,\"log_errors\":" + errors
                    + ",\"usb_route_errors\":" + usbRouteErrors + ",\"helper_restarts\":" + helperRestarts
                    + ",\"usb_stable_ms\":" + (usbStableSinceMs == 0 ? 0 : Math.max(0, System.currentTimeMillis() - usbStableSinceMs))
                    + ",\"startup_errors\":" + startupErrors + ",\"runtime_errors\":" + runtimeErrors + ",\"http_client_errors\":" + httpErrors
                    + ",\"output_mode\":\"" + (("S32_LE".equals(rootAlsaFormat) && preferredAlsaRate == 48000) ? "direct" : "compat_plug") + "\",\"output_device\":\"lanforce→hw:" + rootAlsaCard + ",0 (root ALSA helper)\""
                    + ",\"policy\":\"source\",\"backend\":\"alsa\",\"force_device\":\"auto\",\"force_format\":\"auto\""
                    + ",\"force_rate\":0,\"force_channels\":0,\"dac_max_format\":\"S32_LE\",\"dac_max_rate\":384000"
                    + ",\"dac_max_channels\":2,\"underruns\":0,\"inserted_frames\":0,\"has_android_stats\":false"
                    + ",\"receiver_port\":4010,\"control_port\":4011,\"transport\":\"udp-s32\",\"root_required\":true"
                    + ",\"supported_wire_formats\":[\"s32\"],\"wire_format\":\"s32\",\"codec\":\"s32\""
                    + ",\"engine_mode\":\"root_alsa\",\"status\":\"" + json(phase) + "\""
                    + ",\"preferred_route\":\"" + json(preferredRoute) + "\",\"active_backend\":\"root_alsa\""
                    + ",\"supported_sample_rates\":[8000,11025,12000,16000,22050,24000,32000,44100,48000,64000,88200,96000,128000,176400,192000,352800,384000,705600,768000],\"supported_channels\":[2]"
                    + ",\"preferred_wire_format\":\"s32\",\"preferred_opus_bitrate_kbps\":" + preferredOpusBitrateKbps
                    + ",\"preferred_opus_complexity\":" + preferredOpusComplexity + ",\"preferred_opus_vbr\":" + preferredOpusVbr
                    + ",\"preferred_opus_fec\":" + preferredOpusFec + ",\"preferred_opus_loss_percent\":" + preferredOpusLossPercent
                    + ",\"preferred_opus_application\":\"" + json(preferredOpusApplication) + "\",\"preferred_opus_signal\":\"" + json(preferredOpusSignal) + "\""
                    + ",\"preferred_opus_bandwidth\":\"" + json(preferredOpusBandwidth) + "\",\"preferred_opus_dtx\":" + preferredOpusDtx + ",\"preferred_opus_constrained_vbr\":" + preferredOpusConstrainedVbr
                    + ",\"preferred_pcm16_dither\":" + preferredPcm16Dither + ",\"preferred_float32_clipping\":\"" + json(preferredFloat32Clipping) + "\",\"preferred_raw_gain_tenths\":" + preferredRawGainTenths
                    + ",\"preferred_codec\":\"s32\""
                    + ",\"preferred_alsa_bits\":" + preferredAlsaBits + ",\"preferred_alsa_format\":\"" + json(preferredAlsaFormat) + "\",\"preferred_alsa_sample_rate\":" + preferredAlsaRate
                    + ",\"preferred_receiver_latency_ms\":" + preferredReceiverLatencyMs
                    + ",\"receiver_latency_ms\":" + targetLatencyMs + PhoneMic.jsonFields() + "}";
        }
        boolean ready = usbReady;
        long elapsed = startedAtMs == 0 ? 0 : System.currentTimeMillis() - startedAtMs;
        return "{\"ok\":true,\"version\":\"1.0.0-apk\",\"receiver_pid\":" + android.os.Process.myPid()
                + ",\"receiver_running\":" + active
                + ",\"latency_ms\":" + targetLatencyMs + ",\"buffer_frames\":" + bufferFrames
                + ",\"pcm_present\":" + ready + ",\"pcm_card\":-1,\"pcm_id\":\"" + json(routeName)
                + "\",\"pcm_format\":\"" + (sampleRate > 0 ? "FLOAT32" : "") + "\",\"pcm_rate\":" + sampleRate
                + ",\"pcm_channels\":" + (sampleRate > 0 ? 2 : 0) + ",\"pcm_state\":\"" + (sampleRate > 0 ? "RUNNING" : ready ? "WAITING" : "NO_USB")
                + "\",\"delay_frames\":0,\"wakelock\":" + true + ",\"log_errors\":" + errors
                + ",\"usb_route_errors\":" + usbRouteErrors + ",\"helper_restarts\":" + helperRestarts
                    + ",\"usb_stable_ms\":" + (usbStableSinceMs == 0 ? 0 : Math.max(0, System.currentTimeMillis() - usbStableSinceMs))
                + ",\"startup_errors\":" + startupErrors + ",\"runtime_errors\":" + runtimeErrors + ",\"http_client_errors\":" + httpErrors
                + ",\"output_mode\":\"apk\",\"output_device\":\"AudioTrack / 系统 USB 路由（免root）\""
                + ",\"policy\":\"source\",\"backend\":\"android\",\"force_device\":\"auto\",\"force_format\":\"auto\""
                + ",\"force_rate\":0,\"force_channels\":0,\"dac_max_format\":\"S32_LE\",\"dac_max_rate\":768000,\"dac_max_channels\":2"
                + ",\"underruns\":" + underruns + ",\"inserted_frames\":" + insertedFrames
                + ",\"receiver_elapsed_ms\":" + elapsed + ",\"has_android_stats\":true"
                + ",\"receiver_port\":4010,\"control_port\":4011,\"transport\":\"tcp-" + (sampleRate > 0 ? wireFormat : preferredWireFormat) + "\",\"root_required\":false"
                + ",\"engine_mode\":\"audiotrack\",\"preferred_route\":\"" + json(preferredRoute) + "\",\"active_backend\":\"audiotrack\""
                + ",\"supported_sample_rates\":[8000,11025,12000,16000,22050,24000,32000,44100,48000,64000,88200,96000,128000,176400,192000,352800,384000,705600,768000],\"supported_channels\":[2]"
                    + ",\"preferred_wire_format\":\"" + json(preferredWireFormat) + "\",\"preferred_opus_bitrate_kbps\":" + preferredOpusBitrateKbps
                    + ",\"preferred_opus_complexity\":" + preferredOpusComplexity + ",\"preferred_opus_vbr\":" + preferredOpusVbr
                    + ",\"preferred_opus_fec\":" + preferredOpusFec + ",\"preferred_opus_loss_percent\":" + preferredOpusLossPercent
                    + ",\"preferred_opus_application\":\"" + json(preferredOpusApplication) + "\",\"preferred_opus_signal\":\"" + json(preferredOpusSignal) + "\""
                    + ",\"preferred_opus_bandwidth\":\"" + json(preferredOpusBandwidth) + "\",\"preferred_opus_dtx\":" + preferredOpusDtx + ",\"preferred_opus_constrained_vbr\":" + preferredOpusConstrainedVbr
                    + ",\"preferred_pcm16_dither\":" + preferredPcm16Dither + ",\"preferred_float32_clipping\":\"" + json(preferredFloat32Clipping) + "\",\"preferred_raw_gain_tenths\":" + preferredRawGainTenths
                + ",\"preferred_codec\":\"" + json(preferredCodec) + "\""
                    + ",\"preferred_alsa_bits\":" + preferredAlsaBits + ",\"preferred_alsa_format\":\"" + json(preferredAlsaFormat) + "\",\"preferred_alsa_sample_rate\":" + preferredAlsaRate
                    + ",\"preferred_receiver_latency_ms\":" + preferredReceiverLatencyMs
                + ",\"receiver_latency_ms\":" + targetLatencyMs
                + ",\"supported_wire_formats\":[\"opus\",\"float32\"],\"wire_format\":\"" + (sampleRate > 0 ? wireFormat : preferredWireFormat) + "\""
                + ",\"codec\":\"" + (sampleRate > 0 ? wireFormat : preferredWireFormat) + "\",\"opus_plc_frames\":" + plcFrameCount
                + ",\"opus_fec_frames\":" + fecFrameCount
                + ",\"preferred_route_accepted\":" + preferredRouteAccepted
                + ",\"output_devices\":\"" + json(devicesText) + "\""
                + ",\"route_diagnostic\":\"" + json(routeDiagnostic) + "\""
                + ",\"usb_presence\":\"" + json(usbPresenceDiag) + "\""
                + ",\"usb_event_history\":\"" + json(usbEventHistory) + "\""
                + ",\"packets\":" + packets + ",\"status\":\"" + json(phase) + "\"" + PhoneMic.jsonFields() + "}";
    }

}

package com.lanaudio.receiver;

import android.Manifest;
import android.content.Context;
import android.content.pm.PackageManager;
import android.media.AudioFormat;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.os.Process;

import java.io.OutputStream;
import java.net.InetSocketAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.charset.StandardCharsets;

/**
 * Phone-as-microphone source. Listens on TCP 4014; the Windows receiver
 * connects outbound to avoid requiring an inbound Windows firewall rule.
 * Audio is raw PCM16 little-endian, mono, 48 kHz, in 20 ms blocks after magic.
 */
final class PhoneMic {
    static final int PORT = 4014;
    static final int SAMPLE_RATE = 48000;
    private static final int BLOCK_BYTES = 1920;
    private static final byte[] MAGIC = "LANMIC1\n".getBytes(StandardCharsets.US_ASCII);

    private static final Object LOCK = new Object();
    private static volatile boolean running = false;
    private static volatile String state = "off";
    private static volatile String lastError = "";
    private static volatile String target = "";
    private static volatile String allowedHost = "";
    private static volatile long framesSent = 0;
    private static volatile long blocksSent = 0;
    private static volatile int generation = 0;
    private static volatile AudioRecord recorder;
    private static volatile Socket activeSocket;
    private static volatile ServerSocket serverSocket;
    private static Thread worker;

    private PhoneMic() { }

    static boolean isActive() { return running; }
    static String state() { return state; }
    static String error() { return lastError == null ? "" : lastError; }
    static long framesSent() { return framesSent; }
    static void setAllowedHost(String host) { allowedHost = host == null ? "" : host.trim(); }

    static boolean start(Context context) {
        synchronized (LOCK) {
            if (running) return true;
            lastError = "";
            target = "";
            if (context.checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
                state = "error";
                lastError = "需要麦克风权限";
                return false;
            }
            if (allowedHost.length() == 0) {
                state = "error";
                lastError = "请先启动Windows端";
                return false;
            }
            ServerSocket server = null;
            try {
                ((ReceiverService)context).activateMicForeground();
                server = new ServerSocket();
                server.setReuseAddress(true);
                server.bind(new InetSocketAddress(PORT));
                serverSocket = server;
                framesSent = 0;
                blocksSent = 0;
                running = true;
                state = "waiting";
                target = "tcp://0.0.0.0:" + PORT;
                final int mine = ++generation;
                final ReceiverService service = (ReceiverService)context;
                final ServerSocket listening = server;
                worker = new Thread(new Runnable() {
                    @Override public void run() { sendLoop(service, listening, mine); }
                }, "lan-audio-phone-mic");
                worker.start();
                return true;
            } catch (Throwable ex) {
                running = false;
                if (server != null) { try { server.close(); } catch (Throwable ignored) { } }
                serverSocket = null;
                state = "error";
                lastError = ex instanceof SecurityException ? "系统拒绝开启麦克风，请保持App在前台重试" : "麦克风服务无法启动";
                try { ((ReceiverService)context).restoreReceiverForeground(); } catch (Throwable ignored) { }
                return false;
            }
        }
    }

    static void stop(Context context, boolean restoreForeground) {
        synchronized (LOCK) {
            boolean wasRunning = running;
            running = false;
            generation++;
            ServerSocket server = serverSocket;
            serverSocket = null;
            if (server != null) { try { server.close(); } catch (Throwable ignored) { } }
            Socket socket = activeSocket;
            activeSocket = null;
            if (socket != null) { try { socket.close(); } catch (Throwable ignored) { } }
            AudioRecord r = recorder;
            recorder = null;
            if (r != null) {
                try { r.stop(); } catch (Throwable ignored) { }
                try { r.release(); } catch (Throwable ignored) { }
            }
            Thread t = worker;
            worker = null;
            if (t != null && t != Thread.currentThread()) { try { t.join(600); } catch (Throwable ignored) { } }
            state = "off";
            lastError = "";
            target = "";
            if (restoreForeground && wasRunning && context != null) {
                try { ((ReceiverService)context).restoreReceiverForeground(); } catch (Throwable ignored) { }
            }
        }
    }

    private static AudioRecord openRecorder() {
        int min = AudioRecord.getMinBufferSize(SAMPLE_RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT);
        if (min <= 0) throw new IllegalStateException("不支持的麦克风采样率");
        AudioRecord r = new AudioRecord(MediaRecorder.AudioSource.MIC, SAMPLE_RATE,
                AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, Math.max(min * 2, BLOCK_BYTES * 4));
        if (r.getState() != AudioRecord.STATE_INITIALIZED) {
            try { r.release(); } catch (Throwable ignored) { }
            throw new IllegalStateException("麦克风初始化失败");
        }
        r.startRecording();
        if (r.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING) {
            try { r.stop(); r.release(); } catch (Throwable ignored) { }
            throw new IllegalStateException("麦克风无法开始录音");
        }
        recorder = r;
        return r;
    }

    private static void sendLoop(ReceiverService service, ServerSocket server, int mine) {
        try { Process.setThreadPriority(Process.THREAD_PRIORITY_AUDIO); } catch (Throwable ignored) { }
        byte[] block = new byte[BLOCK_BYTES];
        while (running && generation == mine) {
            Socket socket = null;
            AudioRecord r = null;
            try {
                state = "waiting";
                socket = server.accept();
                String peer = socket.getInetAddress().getHostAddress();
                String allowed = allowedHost;
                if (allowed.length() == 0 || !allowed.equals(peer)) {
                    try { socket.close(); } catch (Throwable ignored) { }
                    continue;
                }
                socket.setTcpNoDelay(true);
                activeSocket = socket;
                r = openRecorder();
                OutputStream out = socket.getOutputStream();
                out.write(MAGIC);
                out.flush();
                state = "sending";
                while (running && generation == mine) {
                    int n = r.read(block, 0, block.length);
                    if (n < 0) throw new IllegalStateException("麦克风读取失败");
                    if (n == 0) { try { Thread.sleep(2); } catch (InterruptedException ignored) { } continue; }
                    out.write(block, 0, n);
                    out.flush();
                    framesSent += n / 2;
                    blocksSent++;
                }
            } catch (Throwable ex) {
                if (running && generation == mine) {
                    if (r != null) {
                        // Windows closed the stream; keep listening for the
                        // next outbound connection without restarting capture.
                        state = "waiting";
                        lastError = "";
                    } else {
                        state = "error";
                        lastError = ex instanceof SecurityException ? "系统拒绝开启麦克风，请保持App在前台重试" : "麦克风无法启动";
                    }
                }
            } finally {
                if (activeSocket == socket) activeSocket = null;
                if (socket != null) { try { socket.close(); } catch (Throwable ignored) { } }
                if (r != null) {
                    recorder = null;
                    try { r.stop(); } catch (Throwable ignored) { }
                    try { r.release(); } catch (Throwable ignored) { }
                }
            }
            if (running && generation == mine && "sending".equals(state)) state = "waiting";
            if (running && generation == mine && "error".equals(state)) {
                // A recorder setup failure is not recoverable while backgrounded.
                running = false;
                try { server.close(); } catch (Throwable ignored) { }
                try { service.restoreReceiverForeground(); } catch (Throwable ignored) { }
            }
        }
    }

    private static String json(String s) {
        if (s == null) return "";
        return s.replace("\\", "\\\\").replace("\"", "\\\"").replace("\r", " ").replace("\n", " ");
    }

    static String jsonFields() {
        return ",\"mic_active\":" + running
                + ",\"mic_state\":\"" + json(state) + "\""
                + ",\"mic_error\":\"" + json(lastError) + "\""
                + ",\"mic_target\":\"" + json(target) + "\""
                + ",\"mic_frames\":" + framesSent
                + ",\"mic_blocks\":" + blocksSent
                + ",\"mic_port\":" + PORT;
    }
}

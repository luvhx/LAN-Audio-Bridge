package com.lanaudio.bridge;

import android.media.AudioAttributes;
import android.media.AudioFormat;
import android.media.AudioTrack;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.InetSocketAddress;
import java.io.InputStream;

/**
 * LAN Audio Bridge phone receiver that renders through Android's AudioTrack /
 * AudioFlinger / vendor USB Audio HAL instead of opening ALSA hw directly.
 *
 * Packet format is Scream: rateCode, sampleSize, channels, 16-bit channel mask,
 * followed by interleaved little-endian S32_LE PCM for 48000 Hz family only.
 */
public final class AudioTrackReceiver {
    private static void log(String s) {
        System.out.println(s);
        System.out.flush();
    }

    private static AudioTrack createTrack(int rate, int latencyMs) {
        int min = AudioTrack.getMinBufferSize(rate, AudioFormat.CHANNEL_OUT_STEREO,
                AudioFormat.ENCODING_PCM_FLOAT);
        if (min <= 0) throw new IllegalStateException("AudioTrack.getMinBufferSize failed: " + min);
        // Allocate enough AudioTrack capacity for the adaptive ceiling. The
        // active buffer starts at the requested low-latency value and grows
        // only if the underrun feedback controller asks for more headroom.
        int minMs = Math.max(200, latencyMs);
        int maxMs = Math.min(1000, minMs + 400);
        int wanted = rate * 8 * maxMs / 1000;
        int bufferBytes = Math.max(min, wanted);
        AudioAttributes attrs = new AudioAttributes.Builder()
                .setUsage(AudioAttributes.USAGE_MEDIA)
                .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                .build();
        AudioFormat format = new AudioFormat.Builder()
                .setEncoding(AudioFormat.ENCODING_PCM_FLOAT)
                .setSampleRate(rate)
                .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO)
                .build();
        AudioTrack track = new AudioTrack.Builder()
                .setAudioAttributes(attrs)
                .setAudioFormat(format)
                .setBufferSizeInBytes(bufferBytes)
                .setTransferMode(AudioTrack.MODE_STREAM)
                .build();
        if (track.getState() != AudioTrack.STATE_INITIALIZED) {
            int st = track.getState();
            track.release();
            throw new IllegalStateException("AudioTrack not initialized: state=" + st);
        }
        log("Android AudioTrack ready: rate=" + rate + " format=FLOAT32(bufferBytes=" + bufferBytes +
                " minBuffer=" + min + " session=" + track.getAudioSessionId() +
                " performanceMode=" + track.getPerformanceMode() + " adaptiveRangeMs=" + minMs + ".." + maxMs);
        return track;
    }

    public static void main(String[] args) {
        try {
            android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_URGENT_AUDIO);
            log("Audio thread priority=URGENT_AUDIO");
        } catch (Throwable t) {
            log("Audio thread priority unchanged: " + t);
        }
        int port = 4010;
        int latencyMs = 500;
        int tcpPort = 0;
        for (int i = 0; i + 1 < args.length; i++) {
            if ("-p".equals(args[i])) port = Integer.parseInt(args[++i]);
            else if ("-t".equals(args[i])) latencyMs = Integer.parseInt(args[++i]);
            else if ("-q".equals(args[i])) tcpPort = Integer.parseInt(args[++i]);
        }
        try {
            DatagramSocket socket = null;
            InputStream tcpInput = null;
            if (tcpPort > 0) {
                ServerSocket server = new ServerSocket(tcpPort);
                log("Starting unicast receiver (Android AudioTrack / USB HAL, reliable TCP), port=" + tcpPort +
                        ", requestedLatencyMs=" + latencyMs + ", bufferMs=" + Math.max(200, latencyMs));
                Socket client = server.accept();
                client.setTcpNoDelay(true);
                tcpInput = client.getInputStream();
                log("Reliable TCP audio stream connected.");
            } else {
                socket = new DatagramSocket(null);
                socket.setReuseAddress(true);
                try { socket.setReceiveBufferSize(4 * 1024 * 1024); } catch (Exception ignored) {}
                socket.bind(new InetSocketAddress(port));
                log("Starting unicast receiver (Android AudioTrack / USB HAL), port=" + port +
                        ", requestedLatencyMs=" + latencyMs + ", rcvbuf=" + socket.getReceiveBufferSize());
            }

            byte[] data = new byte[65536];
            DatagramPacket packet = new DatagramPacket(data, data.length);
            AudioTrack track = null;
            int currentRate = 0;
            long packets = 0;
            float[] converted = new float[16384];
            int capacityFrames = 0;
            int minTargetFrames = 0, maxCapacityFrames = 0;
            long fillFrames = 0;
            long insertedFrames = 0;
            long startedNanos = System.nanoTime();
            long lastPacketNanos = 0;
            long lastUnderruns = 0;
            int stableWindows = 0, adaptUps = 0, adaptDowns = 0;
            while (true) {
                int len;
                if (tcpInput != null) {
                    byte[] frame = new byte[5 + 1152];
                    int got = 0;
                    while (got < frame.length) {
                        int n = tcpInput.read(frame, got, frame.length - got);
                        if (n < 0) throw new java.io.EOFException("TCP audio sender closed stream");
                        got += n;
                    }
                    System.arraycopy(frame, 0, data, 0, frame.length);
                    len = frame.length;
                } else {
                    socket.receive(packet);
                    len = packet.getLength();
                }
                if (len <= 5) continue;
                int code = data[0] & 0xff;
                int bits = data[1] & 0xff;
                int channels = data[2] & 0xff;
                int rate = (code >= 128 ? 44100 : 48000) * (code % 128);
                // 32 = S32_LE (legacy ALSA wire format); 33 = custom LAN Audio
                // Bridge extension carrying native IEEE-754 float32 samples.
                if ((bits != 32 && bits != 33) || channels != 2 || rate <= 0) {
                    if ((packets++ % 500) == 0)
                        log("LINK3_ALSA_ERROR unsupported Scream packet bits=" + bits +
                                " channels=" + channels + " code=" + code);
                    continue;
                }
                long packetNanos = System.nanoTime();
                // Never infer network idle from the interval between reads:
                // a blocking AudioTrack.write legitimately waits for the full
                // buffer to drain. Treating that wait as an idle gap recreated
                // the track while audio was playing and caused underruns.
                // The receiver process lifetime now equals the TCP stream
                // lifetime; adaptive only expands, and a fresh stream starts
                // again from the requested low-latency target.
                lastPacketNanos = packetNanos;
                if (track == null || currentRate != rate) {
                    if (track != null) { try { track.pause(); track.flush(); track.release(); } catch (Exception ignored) {} }
                    track = createTrack(rate, latencyMs);
                    currentRate = rate;
                    capacityFrames = track.getBufferSizeInFrames();
                    maxCapacityFrames = capacityFrames;
                    minTargetFrames = rate * Math.max(200, latencyMs) / 1000;
                    int resized = track.setBufferSizeInFrames(minTargetFrames);
                    if (resized > 0) capacityFrames = resized;
                    lastUnderruns = track.getUnderrunCount();
                    stableWindows = 0;
                    adaptUps = 0;
                    adaptDowns = 0;
                    // Pre-fill with silence before starting playback, leaving a
                    // safety margin for Wi-Fi scheduling jitter.
                    int prefill = capacityFrames * 85 / 100;
                    float[] zeros = new float[8192];
                    fillFrames = 0;
                    while (prefill > 0) {
                        int count = Math.min(prefill, zeros.length / 2) * 2;
                        int wrote = track.write(zeros, 0, count, AudioTrack.WRITE_BLOCKING);
                        if (wrote <= 0) throw new IllegalStateException("AudioTrack prefill failed: " + wrote);
                        fillFrames += wrote / 2;
                        prefill -= wrote / 2;
                    }
                    track.play();
                    log("Switched format to sample rate " + rate + ", sample size " + bits + " and 2 channels.");
                }
                // AudioFlinger's native mixer format is float32. With wire code
                // 33 the payload is already interleaved little-endian float32 and
                // needs no numeric conversion at all; code 32 remains compatible.
                int floatCount = (len - 5) / 4;
                for (int j = 0, pos = 5; j < floatCount; j++, pos += 4) {
                    int v = (data[pos] & 0xff) | ((data[pos + 1] & 0xff) << 8)
                            | ((data[pos + 2] & 0xff) << 16) | (data[pos + 3] << 24);
                    converted[j] = bits == 33 ? Float.intBitsToFloat(v) : (float)(v / 2147483648.0);
                }
                // The Windows capture clock and USB output clock are independent.
                // Slightly overfeed (0.1% = one duplicated stereo frame per 1000
                // input frames). Blocking writes then pace to the output clock,
                // keeping the buffer full instead of letting it slowly drain
                // into underruns/crackle after minutes of playback.
                fillFrames += floatCount / 2;
                long due = fillFrames / 1000;
                int extraFrames = (int)Math.min(due, (converted.length - floatCount) / 2);
                if (extraFrames > 0) {
                    float lastL = converted[floatCount - 2];
                    float lastR = converted[floatCount - 1];
                    for (int k = 0; k < extraFrames; k++) {
                        converted[floatCount + k * 2] = lastL;
                        converted[floatCount + k * 2 + 1] = lastR;
                    }
                    fillFrames -= due * 1000;
                    insertedFrames += extraFrames;
                }
                int off = 0, remain = floatCount + extraFrames * 2;
                while (remain > 0) {
                    int written = track.write(converted, off, remain, AudioTrack.WRITE_BLOCKING);
                    if (written < 0) {
                        log("LINK3_ALSA_ERROR AudioTrack.write=" + written + " rate=" + rate +
                                " remain=" + remain + " packets=" + packets);
                        break;
                    }
                    if (written == 0) { Thread.sleep(2); continue; }
                    off += written;
                    remain -= written;
                }
                packets++;
                if ((packets % 1200) == 0) {
                    long underruns = track.getUnderrunCount();
                    long newUnderruns = Math.max(0L, underruns - lastUnderruns);
                    if (newUnderruns > 0 && capacityFrames < maxCapacityFrames) {
                        // Quick asymmetric expansion: +100 ms per observed
                        // active underrun window, capped at the allocated
                        // ceiling. Idle gaps are excluded by the baseline above.
                        int step = Math.max(1, rate / 10);
                        int steps = (int)Math.min(3L, newUnderruns);
                        int requested = Math.min(maxCapacityFrames, capacityFrames + step * steps);
                        int actual = track.setBufferSizeInFrames(requested);
                        if (actual > 0) {
                            log("LANAUDIO_ADAPT direction=UP fromFrames=" + capacityFrames +
                                    " toFrames=" + actual + " underrunDelta=" + newUnderruns);
                            capacityFrames = actual;
                            adaptUps++;
                        }
                        stableWindows = 0;
                    } else if (newUnderruns == 0) {
                        // Slow decay is only requested after a long stable
                        // period. It is deliberately left as a separate,
                        // opt-in step: shrinking an active AudioTrack can
                        // discard already queued frames and cause the very
                        // audible pop this controller is meant to avoid.
                        stableWindows++;
                    }
                    lastUnderruns = underruns;
                    log("LANAUDIO_ANDROID packets=" + packets + " rate=" + currentRate +
                            " playbackHead=" + track.getPlaybackHeadPosition() +
                            " state=" + track.getPlayState() +
                            " underruns=" + underruns +
                            " bufferFrames=" + capacityFrames +
                            " insertedFrames=" + insertedFrames +
                            " elapsedMs=" + ((System.nanoTime() - startedNanos) / 1000000L) +
                            " adaptUps=" + adaptUps + " adaptDowns=" + adaptDowns +
                            " stableWindows=" + stableWindows +
                            " maxBufferFrames=" + maxCapacityFrames);
                }
            }
        } catch (Throwable t) {
            log("LINK3_ALSA_ERROR Android receiver fatal: " + t);
            t.printStackTrace(System.out);
            System.exit(1);
        }
    }
}

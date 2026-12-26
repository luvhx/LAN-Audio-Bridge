package com.lanaudio.bridge;

import android.content.Context;
import android.media.AudioAttributes;
import android.media.AudioDeviceInfo;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioMixerAttributes;
import android.media.AudioTrack;
import java.lang.reflect.Method;
import java.util.List;
import java.util.Locale;

/** Read-only Android audio HAL capability probe. */
public final class MixerProbe {
    private static Context systemContext() throws Exception {
        Class<?> at = Class.forName("android.app.ActivityThread");
        Method m = at.getDeclaredMethod("systemMain");
        Object thread = m.invoke(null);
        return (Context) at.getMethod("getSystemContext").invoke(thread);
    }

    private static String encName(int e) {
        switch (e) {
            case AudioFormat.ENCODING_PCM_16BIT: return "PCM16";
            case AudioFormat.ENCODING_PCM_24BIT_PACKED: return "PCM24_3";
            case AudioFormat.ENCODING_PCM_32BIT: return "PCM32";
            case AudioFormat.ENCODING_PCM_FLOAT: return "FLOAT32";
            default: return "enc" + e;
        }
    }

    public static void main(String[] args) {
        try {
            android.os.Looper.prepare();
            Context ctx = systemContext();
            AudioManager am = (AudioManager) ctx.getSystemService(Context.AUDIO_SERVICE);
            System.out.println("AudioManager=" + am);
            AudioAttributes attrs = new AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build();
            int[] encs = { AudioFormat.ENCODING_PCM_16BIT, AudioFormat.ENCODING_PCM_24BIT_PACKED,
                    AudioFormat.ENCODING_PCM_32BIT, AudioFormat.ENCODING_PCM_FLOAT };
            AudioDeviceInfo[] allDevices = am.getDevices(AudioManager.GET_DEVICES_OUTPUTS);
            System.out.println("outputDeviceCount=" + allDevices.length);
            for (AudioDeviceInfo dd : allDevices)
                System.out.println("  output id=" + dd.getId() + " type=" + dd.getType() + " name=" + dd.getProductName());
            for (AudioDeviceInfo d : allDevices) {
                String pn = String.valueOf(d.getProductName());
                if (d.getType() != AudioDeviceInfo.TYPE_USB_DEVICE
                        && d.getType() != AudioDeviceInfo.TYPE_USB_HEADSET
                        && d.getType() != AudioDeviceInfo.TYPE_USB_ACCESSORY) continue;
                System.out.println("USB device id=" + d.getId() + " type=" + d.getType() +
                        " name=" + pn + " addr=" + d.getAddress());
                System.out.println("  sampleRates=" + java.util.Arrays.toString(d.getSampleRates()));
                System.out.println("  encodings=" + java.util.Arrays.toString(d.getEncodings()));
                try {
                    List<AudioMixerAttributes> list = am.getSupportedMixerAttributes(d);
                    System.out.println("  supportedMixerAttributes count=" + list.size());
                    for (AudioMixerAttributes m : list) {
                        AudioFormat f = m.getFormat();
                        System.out.println("    behavior=" + m.getMixerBehavior() + " rate=" + f.getSampleRate() +
                                " enc=" + encName(f.getEncoding()) + " mask=0x" + Integer.toHexString(f.getChannelMask()));
                    }
                } catch (Throwable t) { System.out.println("  getSupportedMixerAttributes error=" + t); }
            }
            for (int rate : new int[] {44100, 48000, 96000, 192000}) {
                StringBuilder sb = new StringBuilder("directSupported rate=" + rate);
                for (int enc : encs) {
                    AudioFormat f = new AudioFormat.Builder().setEncoding(enc).setSampleRate(rate)
                            .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO).build();
                    try { sb.append(" ").append(encName(enc)).append("=").append(AudioTrack.isDirectPlaybackSupported(f, attrs)); }
                    catch (Throwable t) { sb.append(" ").append(encName(enc)).append("=ERR"); }
                }
                System.out.println(sb);
            }
        } catch (Throwable t) { t.printStackTrace(System.out); }
        System.out.flush();
        System.exit(0);
    }
}

package com.lanaudio.bridge;

import android.content.Context;
import android.media.*;
import java.lang.reflect.Method;
import java.util.*;

/** Tries Android 13+ preferred mixer attributes and low-latency AudioTrack on the USB DAC. */
public final class BitPerfectProbe {
    private static Context ctx() throws Exception {
        Class<?> at = Class.forName("android.app.ActivityThread");
        Object th = at.getDeclaredMethod("systemMain").invoke(null);
        return (Context) at.getMethod("getSystemContext").invoke(th);
    }
    public static void main(String[] args) {
        try {
            android.os.Looper.prepare();
            AudioManager am = (AudioManager)ctx().getSystemService(Context.AUDIO_SERVICE);
            AudioDeviceInfo usb = null;
            for (AudioDeviceInfo d : am.getDevices(AudioManager.GET_DEVICES_OUTPUTS))
                if (d.getType() == AudioDeviceInfo.TYPE_USB_HEADSET) usb = d;
            if (usb == null) { System.out.println("NO_USB_DEVICE"); System.exit(2); }
            AudioAttributes attrs = new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build();
            List<AudioMixerAttributes> list = am.getSupportedMixerAttributes(usb);
            AudioMixerAttributes chosen = null;
            for (AudioMixerAttributes m : list) {
                AudioFormat f=m.getFormat();
                System.out.println("supported behavior="+m.getMixerBehavior()+" rate="+f.getSampleRate()+" enc="+f.getEncoding()+" mask="+Integer.toHexString(f.getChannelMask()));
                if (f.getSampleRate()==192000 && f.getEncoding()==AudioFormat.ENCODING_PCM_32BIT) chosen=m;
            }
            if (chosen == null) chosen = list.get(list.size()-1);
            AudioFormat cf = chosen.getFormat();
            AudioMixerAttributes bitPerfect = new AudioMixerAttributes.Builder(cf)
                    .setMixerBehavior(AudioMixerAttributes.MIXER_BEHAVIOR_BIT_PERFECT).build();
            try {
                boolean ok = am.setPreferredMixerAttributes(attrs, usb, bitPerfect);
                System.out.println("setPreferred BIT_PERFECT returned="+ok);
                AudioMixerAttributes got=am.getPreferredMixerAttributes(attrs,usb);
                System.out.println("preferred now="+(got==null?"null":("behavior="+got.getMixerBehavior()+" rate="+got.getFormat().getSampleRate())));
            } catch(Throwable t) { System.out.println("setPreferred BIT_PERFECT error="+t); }
            try {
                boolean ok = am.setPreferredMixerAttributes(attrs, usb, chosen);
                System.out.println("setPreferred supported DEFAULT returned="+ok);
            } catch(Throwable t) { System.out.println("setPreferred supported error="+t); }
            for (int mode : new int[]{AudioTrack.PERFORMANCE_MODE_NONE, AudioTrack.PERFORMANCE_MODE_LOW_LATENCY}) {
                AudioTrack tr=null;
                try {
                    tr=new AudioTrack.Builder().setAudioAttributes(attrs).setAudioFormat(cf)
                            .setBufferSizeInBytes(Math.max(65536,cf.getSampleRate()*8/2))
                            .setTransferMode(AudioTrack.MODE_STREAM).setPerformanceMode(mode).build();
                    System.out.println("track mode="+mode+" state="+tr.getState()+" perf="+tr.getPerformanceMode()+" session="+tr.getAudioSessionId());
                    if(tr.getState()==AudioTrack.STATE_INITIALIZED){
                        tr.play(); Thread.sleep(500);
                        AudioDeviceInfo rd=tr.getRoutedDevice();
                        System.out.println("  routed="+(rd==null?"null":(rd.getType()+" id="+rd.getId()+" "+rd.getProductName())));
                        System.out.println("  playing state="+tr.getPlayState());
                    }
                } catch(Throwable t) { System.out.println("track mode="+mode+" error="+t); }
                finally { if(tr!=null){try{tr.stop();tr.release();}catch(Exception ignored){}} }
            }
            try { am.clearPreferredMixerAttributes(attrs,usb); } catch(Throwable ignored) {}
        } catch(Throwable t) { t.printStackTrace(System.out); }
        System.out.flush(); System.exit(0);
    }
}

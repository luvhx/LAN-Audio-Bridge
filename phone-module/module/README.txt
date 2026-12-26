LAN Audio Bridge (Root) 1.0.0
===============================

Install this ZIP in Magisk (or a compatible KernelSU/APatch module installer).
Reboot. A compatible phone needs:
  * arm64-v8a Android
  * root (Magisk/KernelSU)
  * kernel USB Audio host support (CONFIG_SND_USB_AUDIO)
  * a USB DAC exposing stereo S32_LE at 48000 Hz (xDuoo Link3 does)

Runtime data:
  /data/adb/link3-audio/config.conf
  /data/adb/link3-audio/agent.log
  /data/adb/link3-audio/receiver.log

HTTP API (TCP 4011):
  GET  /api/status
  GET  /api/config
  POST /api/config   body: latency_ms=500
  POST /api/restart

LAN discovery:
  UDP broadcast "LINK3_DISCOVER" to port 4012 -> JSON identity/control-port reply.

DAC adaptation:
  auto mode reads /proc/asound/cardN/stream0. A DAC advertising native
  S32_LE at 48000 Hz is opened as hw:<card>,0 (direct). Other DACs are opened
  as plughw:<card>,0 so ALSA converts format/rate to what that DAC supports.
  /api/status reports output_mode=direct|compat_plug|manual and output_device.

Default audio path:
  UDP 4010 raw PCM (Scream 5-byte header, 48 kHz / S32_LE / stereo)
    -> bundled scream receiver
    -> directly opens ALSA hw:CARD=<USB DAC id>,DEV=0, soft_resample=0

Controls are best-effort on vendor ROMs: wake lock sysfs, cmd wifi low-latency.
No kernel driver or custom kernel is bundled. Root and an existing USB Audio
driver are required.

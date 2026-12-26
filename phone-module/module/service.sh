#!/system/bin/sh
# Magisk / KernelSU late_start service. Everything needed at runtime is
# bundled in this module; only the kernel USB Audio driver is external.
MODDIR=${0%/*}
DATA=/data/adb/link3-audio
mkdir -p "$DATA"
chmod 0700 "$DATA"

# Stop an older instance (manual service.sh restart or module upgrade).
for f in "$DATA/agent.pid" "$DATA/supervisor.pid" "$DATA/receiver.pid" "$DATA/discovery.pid"; do
    if [ -f "$f" ]; then
        old=$(cat "$f" 2>/dev/null)
        case "$old" in ''|0|*[!0-9]*) ;; *) kill "$old" 2>/dev/null ;; esac
    fi
done
sleep 1

# Keep CPU awake with the display off. Best effort, since sysfs names vary.
echo link3_lan_audio > /sys/power/wake_lock 2>/dev/null || true

# Ask Android's Wi-Fi stack for low-latency traffic. Best effort across ROMs.
cmd wifi force-low-latency-mode enabled >/dev/null 2>&1 || true

# AudioTrack backend uses Android's native USB audio route. The legacy direct
# ALSA backend instead needs automatic routing disabled.
backend=$(sed -n 's/^backend=//p' "$DATA/config.conf" 2>/dev/null | tail -n 1)
if [ "$backend" = "alsa" ]; then
    settings put secure usb_audio_automatic_routing_disabled 1 >/dev/null 2>&1 || true
else
    settings put secure usb_audio_automatic_routing_disabled 0 >/dev/null 2>&1 || true
fi

# Xiaomi 14 / Linux 6.1 xHCI may runtime-suspend the USB Audio interface while
# ALSA is writing, producing "Event TRB ... no TDs queued" and resets. Keep
# runtime PM disabled for every interface bound to snd-usb-audio.
(
    while true; do
        for intf in /sys/bus/usb/drivers/snd-usb-audio/*; do
            [ -e "$intf" ] || continue
            dev=${intf##*/}
            dev=${dev%%:*}
            ctl=/sys/bus/usb/devices/$dev/power/control
            delay=/sys/bus/usb/devices/$dev/power/autosuspend_delay_ms
            [ -w "$ctl" ] && [ "$(cat "$ctl" 2>/dev/null)" = auto ] && echo on > "$ctl" 2>/dev/null || true
            [ -w "$delay" ] && echo -1 > "$delay" 2>/dev/null || true
        done
        sleep 2
    done
) &

nohup "$MODDIR/bin/link3-agent" >> "$DATA/agent.log" 2>&1 </dev/null &

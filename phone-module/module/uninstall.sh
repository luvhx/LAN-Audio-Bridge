#!/system/bin/sh
DATA=/data/adb/link3-audio
for f in "$DATA/agent.pid" "$DATA/supervisor.pid" "$DATA/receiver.pid" "$DATA/discovery.pid"; do
    if [ -f "$f" ]; then
        pid=$(cat "$f" 2>/dev/null)
        case "$pid" in ''|0|*[!0-9]*) ;; *) kill "$pid" 2>/dev/null ;; esac
    fi
done
echo link3_lan_audio > /sys/power/wake_unlock 2>/dev/null || true
rm -rf "$DATA"

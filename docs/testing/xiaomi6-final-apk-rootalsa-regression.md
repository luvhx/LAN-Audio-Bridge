# 最新版APK在Xiaomi6 + FiiO BTR5真机回归（root ALSA）

日期：2026-12-23 20:27–20:33，网络为Xiaomi14热点：
PC 10.56.218.114，Xiaomi14 10.56.218.121，Xiaomi6 10.56.218.9。

## 安装与接管

- Xiaomi6无线调试端口扫描为42445，ADB `10.56.218.9:42445`上线；安装最新自包含APK（包含手势保护Spinner、高级Opus与PCM16/FLOAT32参数）。
- 初次打开时旧独立root agent仍占4011，观察到旧API PID4540；因此为APK明确保存App路线`alsa`并重新启动，APK成功接管。
- APK设备UID10175；偏好XML按正确owner/权限写入，APK可读。
- 最终运行：
```text
version=1.0.0-apk-alsa
receiver_pid=11961
engine=root_alsa
status=root ALSA兼容 · BTR5 · UDP/S32
backend=alsa
DAC=FiiO BTR5
present=true
device=hw:1,0 (root ALSA helper)
state=RUNNING
log_errors=0
helper_restarts=0
```

## Windows自动发现->选择->真实音频

- `/api/discover/list`返回2台APK：
  - 10.56.218.121 未检测到USB DAC · android · auto；
  - 10.56.218.9 BTR5 · alsa · alsa。
- `/api/discover/select endpoint=10.56.218.9:4011`成功：Windows按手机route/后端默认协商`wire=s32`，sender启动。
- `.tools/play_drift_wav.ps1`真实音频约18秒，每6秒采样：
```text
6s : PID11961 RUNNING BTR5 hw:1,0 errors0 restarts0
12s: PID11961 RUNNING BTR5 hw:1,0 errors0 restarts0
18s: PID11961 RUNNING BTR5 hw:1,0 errors0 restarts0
```
- sender日志实测持续回调约1,468次、samples1,409,280、UDP packets4,893，`send_errors=0,dropped_callbacks=0,queue_drops=0,max_callback_gap_ms≈11.2–11.5`。
- 证明最新版APK作为唯一控制面，root ALSA兼容路线在新版UI/参数架构下仍可真实输出到BTR5；Opus/PCM16/FLOAT32/高级编码选项在root ALSA下被正确忽略并固定S32/UDP。
- 测试后sender已停止：Windows target=10.56.218.9, wire=s32, capture20, sender=false。Xiaomi6 APK保持rootALSA idle/RUNNING状态等待连接；Xiaomi14最新APK保持audiotrack、未检测到DAC等待。

## 边界

- 本轮是root ALSA最后验证，Xiaomi6的AudioTrack免root路线仍不适合（该机HAL问题）。
- 未在Xiaomi6逐项手动点击Spinner；手势保护APK已安装，App默认值/新参数解析已由Xiaomi14真实Activity注入验证。
- 18秒真实音频为回归，不是多小时耐久；旧测试曾120秒通过。

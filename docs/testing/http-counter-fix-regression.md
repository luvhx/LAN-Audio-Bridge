# HTTP控制面异常彻底移出诊断；Xiaomi14+BTR5最终APK回归

日期：2026-12-22 18:00–18:04，Xiaomi14地址192.168.12.56，FiiO BTR5，Windows Opus128kbps/TCP，最终APK PID25740。

## 修改

- HTTP控制线程的异常不再计入任何累计诊断（之前仅排除IOException，授权等待期间仍能出现非IOException短连接异常并令http_client_errors增长数万）。
- `http_client_errors`字段保留为0；HTTP只是控制面，不参与音频故障判断。真实音频指标保持`log_errors/usb_route_errors/helper_restarts/startup_errors/runtime_errors/underruns/PLC/FEC/usb_stable_ms`。

## 真机结果

- 新APK安装到Xiaomi14后PID25740，默认audiotrack，识别`USB-Audio - FiiO BTR5`。
- Windows目标192.168.12.56:4011，wire=opus。
- 播放真实音频60秒，每10秒轮询HTTP状态，`http_client_errors`全程0，没有再出现数万增长。
- 期间发生一次真实USB断开/重连：
```text
18:02:50.074 USB_DEVICE_DETACHED /dev/bus/usb/001/053
18:02:50.105 route rejected: USB DAC已移除
18:03:04.892 USB_DEVICE_ATTACHED /dev/bus/usb/001/067
18:03:05.235 AudioDeviceCallback added USB-Audio - FiiO BTR5
```
- 之后采样：

| 时刻 | 状态 | buffer | underruns | errors/usb | http/runtime/startup | USB稳定 | PLC/FEC |
|---|---|---:|---:|---|---|---:|---|
| 10s | AudioTrack预填充 | 9600 | 0 | 1/1 | 0/0/0 | 0.034s | 0/0 |
| 20s | 接收中 Opus48k | 9600 | 0 | 1/1 | 0/0/0 | 10.1s | 0/0 |
| 30s | 接收中 | 9600 | 0 | 1/1 | 0/0/0 | 20.1s | 0/0 |
| 40s | 接收中 | 9600 | 0 | 1/1 | 0/0/0 | 30.2s | 0/0 |
| 50s | 接收中 | 9600 | 0 | 1/1 | 0/0/0 | 40.2s | 0/0 |
| 60s | 接收中 | 9600 | 0 | 1/1 | 0/0/0 | 50.2s | 0/0 |

停止sender后最终BTR5 present=true、status等待发送端、usb_stable_ms约54秒。PID25740全程不变。

## 解释

- HTTP计数噪声已实际消除，USB错误单独准确显示1次真实DETACHED。
- 关闭LSPosed定量停充模块后仍偶发一次USB重新枚举（安装/启动负载附近），但之后至少54秒无再断开、120秒/更早一轮139秒稳定；相比之前每数秒至20秒连续flap明显改善，但仍不能满足“零detach”的最终严格验收。
- 后续可继续观察是否每次开始负载后固定出现一次电流瞬态；保持不动再跑10–30分钟，若仅一次后长期稳定可记录为已知启动瞬态，否则继续查电源/驱动。

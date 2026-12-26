# Xiaomi14复测：FiiO BTR5重新枚举后连续稳定超过2分钟

> **重要更正（用户确认）**：本轮没有更换线材、转接头或USB-C接口，也没有改动插法；唯一变化是关闭了一个基于LSPosed的“定量停充”模块。因此不能把稳定改善归因于换线/重新插稳。跨DAC都出现USB反复枚举，更可能是该停充模块干扰了充电/供电或USB控制器状态；LSPosed停充模块是当前首要怀疑项，但需要“重新启用→复现、关闭→稳定”的对照才能最终确认因果。

日期：2026-12-22 17:40–17:45，Xiaomi14新DHCP地址192.168.12.56，APK最终计数版1.0.0-apk，DAC FiiO BTR5，Windows Opus128kbps/TCP。

## 复测结果

- 唤醒后APK PID19424，默认`engine=audiotrack`，实际识别/路由`USB-Audio - FiiO BTR5`，初始errors0、usb_route_errors0、http_client_errors0。
- Windows目标更新192.168.12.56:4011、wire=opus。
- 启动播放时发生一次USB重新枚举：
```text
17:42:04.905 USB_DEVICE_DETACHED /dev/bus/usb/001/007
17:42:04.945 route rejected: USB DAC路由已移除
17:42:06.531 USB_DEVICE_ATTACHED /dev/bus/usb/001/009
17:42:06.663 AudioDeviceCallback added USB-Audio - FiiO BTR5
```
- 重新接上后未再发生任何USB DETACHED/ATTACHED。连续真实Opus音频120秒按每15秒采样：

| 时刻 | 状态 | DAC | buffer | underruns | errors/usb | http/runtime | USB稳定时长 |
|---|---|---|---:|---:|---|---|---:|
| 15s | 接收中 | BTR5 | 9600 | 0 | 1/1 | 0/0 | 25.6s |
| 30s | 接收中 | BTR5 | 9600 | 0 | 1/1 | 0/0 | 40.7s |
| 45s | 接收中 | BTR5 | 9600 | 0 | 1/1 | 0/0 | 55.8s |
| 60s | 接收中 | BTR5 | 9600 | 0 | 1/1 | 0/0 | 70.8s |
| 75s | 接收中 | BTR5 | 9600 | 0 | 1/1 | 0/0 | 85.8s |
| 90s | 接收中 | BTR5 | 9600 | 0 | 1/1 | 0/0 | 100.9s |
| 105s | 接收中 | BTR5 | 9600 | 0 | 1/1 | 0/0 | 115.9s |
| 120s | 接收中 | BTR5 | 9600 | 0 | 1/1 | 0/0 | 130.9s |

APK PID19424全程不变，wire=opus，PLC帧全程0；FEC/PLC故障注入不在此轮。Windows sender已停止，无queue_drops记录增长。停止后最终：

```text
status=等待Windows发送端
DAC=USB-Audio - FiiO BTR5，present=true
errors=1（仅17:42:04那次真实DETACHED）
usb_route_errors=1
http_client_errors=0
runtime_errors=0
usb_stable_ms=139776
```

## 判断

- 相比上一轮BTR5开始负载后DETACHED且30秒不回来、Link3每2–20秒反复断开，本次仅启动阶段一次重枚举，随后连续稳定>139秒且真实音频120秒零欠载/零PLC，是明显改善。
- 仍不能称完全通过：启动时仍有一次DETACHED，可能来自插头刚接好/启动瞬态；距离正式目标（30分钟无任何USB路由错误）仍不足。应检查当前线材是否已更换/插紧并继续保持不动，延长到10–30分钟复测。
- 本轮是新地址192.168.12.56；Windows后端目标已更新。APK默认免root AudioTrack可实际路由FiiO BTR5，BTR5不再仅是Xiaomi6 ALSA兼容DAC。

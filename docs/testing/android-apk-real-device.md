# 免 root Android APK 真机验证报告

日期：2026-12-21 22:15–22:35（Asia/Shanghai）

## 设备与构建

- Xiaomi14（houji，Android17），无root进程参与最终播放；APK uid10055，普通应用进程。
- Link3 card1，Media AudioTrack 实际路由 `USB-Audio - Link3`（AudioDeviceInfo.TYPE_USB_HEADSET=22）。
- APK `com.lanaudio.receiver` v1.0.0-apk，minSDK26 targetSDK34，约25 KB，v2/v3签名验证通过。
- Windows 控制台目标最后为 192.168.12.52:4011（手机重启后DHCP变化），wire=float32。
- APK 前台服务、通知权限、PARTIAL_WAKE_LOCK、媒体音频焦点、普通 AudioTrack（非ALSA）。

## 最终端到端结果

Windows 真实音频 → 已解耦FIFO发送器 → TCP4013 FLOAT32 → APK Service → AudioTrack → Android USB HAL → Link3。

连续真实音频30秒（Windows drift WAV）：

| 时间 | APK PID | bufferFrames | underruns | packets | insertedFrames | errors | 路由 |
|---|---|---|---|---|---|---|---|
| 5s | 17581 | 9600 | 0 | 4538 | 653 | 0 | USB-Audio - Link3 |
| 10s | 17581 | 9600 | 0 | 6283 | 904 | 0 | Link3 |
| 15s | 17581 | 9600 | 0 | 8041 | 1158 | 0 | Link3 |
| 20s | 17581 | 9600 | 0 | 9746 | 1403 | 0 | Link3 |
| 25s | 17581 | 9600 | 0 | 11425 | 1645 | 0 | Link3 |
| 30s | 17581 | 9600 | 0 | 13090 | 1885 | 0 | Link3 |

最终构建重装后再次确认活跃/空闲：

- 活跃：PID18670，`正在接收 · FLOAT32 / 48 kHz`，pcm_present=true，pcm_id=USB-Audio - Link3，preferred_route_accepted=true，buffer=9600，underruns=0，errors=0，packets持续增长。
- 停止Windows发送后：PID18670保持，`等待 Windows 发送端`，pcm_present=true，pcm_state=WAITING，DAC仍检测为Link3；没有崩溃或错误。
- 30秒真实音频期间 Windows sender：queue_drops=0、queued=0、max_callback_gap约11–14ms；最终发送器已停止，APK继续监听等待。

## 协议兼容与发现

- APK `/api/status` 可被 Windows 控制台 `/api/phone/status` 读取，`ok=true`、version=1.0.0-apk、receiver_running=true、route info、buffer stats均被保留。
- UDP4012 回答：`{"service":"link3-audio-bridge","version":"1.0.0-apk","control_port":4011,"receiver_port":4010,"name":"LAN Audio Receiver (APK, no root)","transport":"tcp-float32"}`。
- TCP数据采用原有5字节Scream头+1152字节FLOAT32 payload（288个float=144立体声帧）；APK补帧0.1%，不需要Windows端修改协议。

## 实机踩到并已处理的兼容问题

1. **旧root模块冲突**：root `link3-agent` 是多线程进程，只杀主PID时其他线程与子Java继续占着4012/4013/4011。已把所有相关TID终止；最终在手机模块目录放置 `disable` 标记避免下次开机自启，旧模块可逆恢复。
2. **旧模块留下的USB自动路由禁用**：`secure usb_audio_automatic_routing_disabled` 曾为1。恢复0并重启audioserver后当时App仍未看到USB；需要重启手机重新初始化音频策略。
3. **重启后DHCP地址变化**：小米14从192.168.12.54变为192.168.12.52，ADB端口也变；mDNS定位新端口，Windows后端已更新到新地址。
4. **首轮APK空指针**：未找到USB设备时构造状态调用了空对象；修复后明确按“未发现DAC/未路由USB”处理。另修复一版数组越界：把1152字节误当576个float，实为288个float；均为原型期问题，最终构建已真机验证。
5. **路由安全**：重启前系统把AudioTrack送到内置扬声器，APK用 `getRoutedDevice()` 发现非USB并在写真实PCM之前拒绝。重启后系统实际路由到Link3才置pcm_present并开始播放。不能只看 `setPreferredDevice` 返回值。
6. **检测与显示分离**：物理DAC存在（等待发送）与当前存在已校验的活跃USB路由分开处理；停止发送后仍显示DAC在插。

## 仍未完成

- APK当前只支持固定 FLOAT32/48k/200ms，无 Opus、自适应码率或丢包隐藏；TCP路径在Windows热点失败的兼容风险仍在。
- 只验证Xiaomi14+Link3一台组合；未验证其他厂商、Android版本、UAC1/2 DAC、拔插/来电/息屏长稳。
- 未实现正式发布签名、应用自动升级。当前APK为开发签名。
- 这些边界不应被marketing为“全Android兼容”；本轮完成的是把主路线做成可用的无root APK原型并实测跑通。

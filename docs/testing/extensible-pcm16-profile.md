# 扩展性增强：PCM16正式预设、能力元数据与扩展指南

日期：2026-12-22 21:55–22:05。

## App传输偏好现为4档

新增`pcm16` profile：
```text
preferred_wire_format=pcm16
preferred_capture_buffer_ms=20
preferred_receiver_latency_ms=500
```
原三档保持：stable→Opus20/500，low→Opus10/200，hifi→FLOAT32 20/500。Android UI四个按钮实测截图`logs/receiver-ui-settings.png`。

真机Xiaomi14点击PCM16后API确认：
```text
profile=pcm16, preferred_wire=pcm16, capture=20, supported当前rootALSA=[s32], profiles=[stable,low,pcm16,hifi]
```
当前rootALSA只支持s32，Windows会拒绝直接发送PCM16给该后端而安全回退；切免root后端后PCM16才在supported中。

## 能力元数据更完整

APK状态两种后端均新增：
```text
transport_profiles=[stable,low,pcm16,hifi]
supported_sample_rates=[48000]
supported_channels=[2]
```
保留`preferred_wire_format`（请求）与`wire_format`（实际）分离；Windows状态将profile显示为稳定推荐/低延迟/PCM16兼容/高保真。

Windows既有ResolveWire/PhoneCaptureBuffer机制不变，验证PCM16支持列表能保留pcm16；旧root或ALSA继续s32回退。

## 扩展指南

新增`docs/format-extension-guide.md`：
- 接收端能力声明/偏好/Windows协商职责；
- 当前profile-capability表；
- 新格式在发送器、APK、协商、测试的检查清单；
- 后续Opus码率档、24bit PCM、44.1/96k、FLAC评估优先级。

## 验证边界

- APK编译/安装，PCM16按钮真实点击、状态持久化/能力元数据已验证；
- Windows新版本编译，profile友好显示；此前PCM16已通过发送器实际启动日志，本轮未在无DAC状态下再次做PCM16真实出声/长稳；
- Xiaomi14测试时BTR5物理不在此机（rootALSA报告无DAC），因此不宣称新构建PCM16长稳通过；
- 扩展框架只是基础能力位与可选profile，不代表未实现格式（S24/FEC可调/FLAC等）已支持。

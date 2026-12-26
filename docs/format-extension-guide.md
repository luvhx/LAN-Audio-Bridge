# 传输格式扩展指南

> **当前版本状态**：App不再使用打包的传输预设，改为“传输参数”卡片直接选择编码、Opus码率/复杂度/VBR/FEC/丢包提示和接收缓冲。下文的profile表是历史示例；当前状态接口直接暴露`preferred_wire_format / preferred_opus_* / preferred_receiver_latency_ms`。Windows仍只自动应用编码参数，采集声卡/采集缓冲/高规格端点由Windows本地管理。

## 设计原则

1. **接收端声明硬件/解码能力**：`supported_wire_formats`只列当前后端真能解的格式。
2. **接收端App声明偏好**：`preferred_wire_format`、`preferred_capture_buffer_ms`、`transport_profile`，Windows不改手机配置。
3. **Windows只协商发送端**：优先遵守App偏好；偏好不在支持列表时回退后端默认；离线时保持最后已验证配置。
4. **格式与预设解耦**：新增码率/缓冲/功能档位不必新增线格式；新增线格式也不必改整套UI。

## 当前注册表

### APK AudioTrack后端

```text
supported_wire_formats=[opus,pcm16,float32]
transport_profiles=[save,stable,low,music,pcm16,hifi]
preferred_opus_bitrate_kbps=64|128|192|0
supported_sample_rates=[48000]
supported_channels=[2]
```

| profile | wire | Windows采集 | 接收缓冲目标 |
|---|---|---:|---:|
| save | opus64 | 20ms | 500ms |
| stable | opus128 | 20ms | 500ms |
| low | opus128 | 10ms | 200ms |
| music | opus192 | 20ms | 500ms |
| pcm16 | pcm16 | 20ms | 500ms |
| hifi | float32 | 20ms | 500ms |

APK AudioTrack状态`wire_format`报告当前实际接收的线格式。

### Root ALSA兼容后端

```text
supported_wire_formats=[s32]
输出固定S32_LE/48000Hz/2ch
```

App偏好仍可保存为PCM16/FLOAT32，Windows`ResolveWire`基于当前`supported_wire_formats`回退到S32；状态分别报告请求偏好和实际线格式，避免误报。

## 新增一个格式的检查清单

### 1. Windows发送器

- 定义格式名与Scream bits标记；
- 从Windows采集格式转换为线路格式；
- 明确payload帧数、每帧字节数、包频率、码率；
- 选择可靠TCP或实时UDP，定义seq/丢包/FEC/PLC；
- 日志输出实际codec、采样率、位深、声道、包字节与目标端口；
- 保留`--pcm-format`校验，不接受未实现值。

### 2. Android APK

- 在`ReceiverService`接收header识别新bits；
- 解码到AudioTrack支持的PCM或直接PCM；
- 明确AudioTrack encoding/位深、容量、缓冲与时间戳；
- 若后端不支持，不得加入该后端的`supported_wire_formats`；
- 若需预设，在`loadPreferences`增加profile映射并更新App按钮。

### 3. 能力协商

- Android状态返回真实`supported_wire_formats`；
- `preferred_wire_format`只是请求，不是能力声明；
- Windows`ResolveWire`验证支持后再采用；
- 自动发现/恢复/路线切换继续遵守同一协商函数，不硬编码回opus/s32；
- 用发送器实际日志确认格式，而不只看配置值。

### 4. 验证矩阵

- 格式启动：Windows日志codec与实际目标端口正确；
- 活动接收：手机实际`wire_format`、采样率、声道、buffer；
- 状态：请求偏好≠实际格式时能看懂回退；
- 长稳/网络抖动/丢包；
- Windows↔APK跨设备组合；
- 不支持的后端必须安全拒绝/回退。

## 后续扩展优先级

1. **Opus参数档位**：64/128/192kbps已接入`--opus-bitrate`与App profile；其余码率可按16–256kbps范围扩展；
2. **24bit PCM**：新增S24_3LE/S24_LE线格式，两端解码及DAC位深匹配；
3. **44.1k/96k原生PCM**：保留rate code，扩大已测试rates列表；
4. **FLAC/其他编码**：仅当能改善实际网络/音质/兼容性再引入，避免为“格式多”而牺牲稳定性。

# 功能拆分：手机App拥有接收端与传输偏好，Windows只负责发送

日期：2026-12-22 19:05–19:12。

## 手机App新设置页

重写Android `MainActivity` 为“接收端设置”：

- 状态卡：实际后端、DAC、是否正在接收/错误。
- 操作：启动接收 / 停止。
- ① 输出路线：自动 / 免root / root ALSA。
- ② 传输偏好：稳定推荐 / 低延迟 / 高保真。
- 说明精简为4步，技术诊断留状态/错误，不展示旧大段操作说明。

UI截图：`logs/receiver-ui-settings.png`（Xiaomi14+BTR5真实APP）。

## 配置所有权与持久化

SharedPreferences `receiver_preferences`：
```text
route=auto|audiotrack|alsa
transport_profile=stable|low|hifi
last_successful_backend=audiotrack|alsa
```

自动路线：优先使用上次实际成功的后端；首次默认免root AudioTrack。免root检测到USB路由成功或root ALSA helper成功会记录该后端。选择root ALSA/免root是明确选择，不会被自动覆盖。

传输偏好映射：
| 偏好 | preferred_wire_format | preferred_capture_buffer_ms | receiver_latency_ms |
|---|---|---:|---:|
| stable稳定推荐 | opus | 20 | 500 |
| low低延迟 | opus | 10 | 200 |
| hifi高保真 | float32 | 20 | 500 |

- AudioTrack目标延迟按偏好热重载（200–1000ms范围）。
- root ALSA helper仍固定200ms/S32，状态如实报告实际后端和格式，不能假装高保真生效。
- App状态API新增：
```text
preferred_route, active_backend, transport_profile,
preferred_wire_format, preferred_capture_buffer_ms, receiver_latency_ms
```

## Windows职责收敛

- 传输预设按钮从Windows发送端隐藏；改显示“传输偏好（由手机App设置）”。
- Windows读取手机`preferred_wire_format`并优先于桌面旧请求，再用`supported_wire_formats`验证。
- Windows读取`preferred_capture_buffer_ms`更新发送端采集缓冲。
- 手机在线偏好变化时健康轮询自动重协商并重启sender。
- 保存时来自桌面请求的冲突值（如FLOAT32/50ms）会被手机偏好覆盖（低延迟时实际OPUS/10ms）。
- 手机离线/未提供 prefers字段时保持已有配置/回退旧行为。

## 真机验证（Xiaomi14 + BTR5）

安装新APK PID24911后真实UI截图与点击：

1. 默认：
```text
route_pref=auto, profile=stable, wire_pref=opus,
capture_pref=20, rx_latency=500, supported=[opus,pcm16,float32]
```
2. 点击“高保真”：
```text
profile=hifi, preferred_wire=float32, capture=20, rx=500
```
3. 点击“低延迟”：
```text
profile=low, preferred_wire=opus, capture=10, rx=200
```
4. Windows在低延迟偏好下保存冲突请求FLOAT32/50ms，实际：
```text
wire=opus, captureBufferMs=10, sender启动
sender日志：OPUS128k, buffer=10ms
```
5. 点击“高保真”后，Windows健康线程自动由OPUS10切为：
```text
config wire=float32, captureBufferMs=20
sender日志：48000Hz 32-bit FLOAT stereo, buffer=20ms
```
真实drift WAV约12秒，手机状态：
```text
正在接收 · FLOAT32 / 48 kHz
buffer=24000, underruns=0, errors=1/usb_route_errors=1
DAC=USB-Audio - FiiO BTR5
```
USB错误是测试中一次真实重连，与配置协议无关；未做长稳结论。
6. 点回“稳定推荐”：
```text
profile=stable, wirePref=opus, capture=20, rx=500
```
Windows按手机偏好同步为wire=opus/capture20ms，最终sender已停止，手机等待发送端，BTR5仍present。

## 说明更新

README已改为：手机App选输出路线和传输偏好，Windows只选声音来源/目标负责发送并读取手机能力；记录能力回退和自动路线。

## 边界

- root ALSA按钮/自动选择未在本轮Xiaomi6离线状态下端到端点击验证；底层root ALSA上次已验证，应用层新增预持久化代码已编译/安装到Xiaomi14（默认audio track）；后续需Xiaomi6回网测试自动记忆、root切换和pref传递。
- 本次APK和后端均未正式签名，仍开发/自建分发。

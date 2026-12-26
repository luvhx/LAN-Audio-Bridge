# Windows空闲状态不再误显示FLOAT32/48000

日期：2026-12-26 18:27–18:31。

## 现象与根因

- Windows状态卡显示“当前编码OPUS、最高256kbps、端点192000Hz”，但接收端遥测行一直显示：
```text
格式 FLOAT32 / 48000 Hz / 2声道
```
- 实际手机API：
```text
route=audiotrack
state=NO_USB
status=等待 USB DAC 插入
wire_format=float32
preferred_wire_format=opus
preferred_codec=opus
supported_wire_formats=opus,float32
pcm_format=FLOAT32
pcm_rate=48000
present=false
```
- 根因有两层：
  1. Android AudioTrack状态在无活动流时仍输出静态默认的`pcm_format=FLOAT32/pcm_rate=48000/pcm_channels=2`，以及上次活动的`wireFormat`；这些不是当前实际流。即使App已选Opus，空闲时仍看起来像FLOAT32/48k。
  2. Windows可见状态卡只判断`phone.ok`，无条件打印`pcm_format/pcm_rate`，不看`pcm_state`；所以把空闲默认值当成正在输出的格式。

## 修复

### Android ReceiverService状态

- AudioTrack无活动流（`sampleRate<=0`）时：
  - `pcm_format=""`；
  - `pcm_rate=0`；
  - `pcm_channels=0`；
  - `wire_format/codec/transport`回退到`preferredWireFormat`，不再暴露上次流的格式。
- 有真实活动流（`sampleRate>0`）时才报告AudioTrack的`FLOAT32/实际采样率/2声道`与活动wireFormat。
- root ALSA状态分支保持原样，仍报告实际ALSA输出格式/采样率。

### Windows可见状态

- 只有`pcm_state == "RUNNING"`时才显示“实际输出 FLOAT32 / <实际Hz> / 声道数”。
- 非RUNNING显示配置的编码及等待状态，例如：
```text
当前编码 OPUS，固定48000Hz，等待音频流
```
- FLOAT32空闲时显示“当前编码 FLOAT32，等待音频流”，不再凭空带48000Hz；实际运行时才显示接收到的采样率。
- root ALSA后端空闲时显示S32编码等待，不套用AudioTrack默认值。

## 验证

- 新Android APK安装Xiaomi14后，等待USB DAC状态实际API：
```text
PID10672
route=audiotrack
state=NO_USB
wire_format=opus
preferred_wire_format=opus
pcm_format=""
pcm_rate=0
pcm_channels=0
transport=tcp-opus
supported_wire_formats=opus,float32
```
- Windows后端自动缓存相同值；截图`windows-idle-format-fixed.png`显示：
```text
已停止，OPUS 256kbps，采集20ms，端点192000Hz
接收端在线，未检测到USB DAC
PID10672，输出后端audiotrack，接收状态NO_USB
当前编码OPUS，固定48000Hz，等待音频流，欠载0，错误0
```
不再显示FLOAT32/48000作为当前格式。
- 当前Windows后端PID50876、端口17865，sender=false，手机PID10672，BTR5物理未连接。
- 本轮未改编码集合或网络协议；FLOAT32在真实RUNNING并收到192k流时显示FLOAT32/192000Hz是实际活动流信息，而非空闲默认值。

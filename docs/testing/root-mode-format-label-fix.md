# root ALSA模式仍显示OPUS的修复

日期：2026-12-26 18:32–18:37。

## 现象

- 手机切到root模式后，实际状态已经是：
```text
preferred_route=alsa
engine_mode=root_alsa
active_backend=root_alsa
wire_format=s32
transport=udp-s32
supported_wire_formats=[s32]
```
- Windows配置也已自动同步为`wireFormat=s32`，但Windows状态卡遥测仍显示“当前编码 OPUS，固定48000Hz，等待音频流”。

## 根因

- Windows可见状态使用`active_backend`判断root路线，但只比较`backend == "alsa"`；新APK/root helper实际上报`active_backend=root_alsa`。条件不匹配，于是回退读取`preferred_wire_format`。
- Android root状态分支虽然正确声明`wire_format=s32/codec=s32/supported=[s32]`，却仍输出隐藏的通用编码偏好`preferred_wire_format=opus/preferred_codec=opus`，导致Windows回退读到OPUS。
- 所以这是root模式的标签/状态字段错误，不是Windows协商真用了Opus；后端config实际已经s32。

## 修复

### Windows NativeDashboard

- root判定改为兼容`active_backend=alsa`、`active_backend=root_alsa`、`engine_mode=root_alsa`、`preferred_route=alsa`。
- root路线当前编码明确使用`s32`，不再读取AudioTrack的Opus/FLOAT偏好。
- 非root路线仍使用手机当前声明的Opus或FLOAT32。
- 空闲时root显示“当前编码 S32，等待音频流”；root helper活跃时显示实际文件格式/输出率，例如S32_LE/384000Hz，不再带Opus固定48k字样。

### Android ReceiverService root状态

- root状态分支将`preferred_wire_format`改为`s32`，`preferred_codec`也返回`s32`；顶层`wire_format/codec/transport/supported_wire_formats`原本已是S32/UDP不变。
- AudioTrack的Opus/FLOAT32偏好仍保存在共享偏好内，切回免root时继续生效；不会被root模式误报为当前编码。

## 验证

- 新APK安装Xiaomi14后处于用户选择的root模式：
```text
PID14405
version=1.0.0-apk-alsa
preferred_route=alsa
engine_mode=root_alsa
active_backend=root_alsa
status=等待 USB DAC 插入
wire_format=s32
preferred_wire_format=s32
preferred_codec=s32
transport=udp-s32
supported_wire_formats=s32
pcm_state=NO_USB
errors=0
```
- Windows自动缓存相同字段，config仍为`wireFormat=s32`；实际截图`windows-root-s32-fixed.png`：
```text
已停止，S32，采集20ms，端点192000Hz
接收端在线，未检测到USB DAC
PID14405，输出后端root_alsa，接收状态NO_USB
当前编码S32，等待音频流，错误0
输出路线：alsa
```
- 手机参数页截图`app-root-alsa-s32.png`也显示“当前root ALSA路线：S32_LE / 384000Hz / 2声道…网络S32采样率随Windows声卡”，只显示ALSA输出配置，无Opus面板。
- 当前BTR5物理未连接，所以状态是NO_USB等待DAC。当前Windows后端PID1052、端口17865，sender=false，wire=s32，endpoint=192000Hz。

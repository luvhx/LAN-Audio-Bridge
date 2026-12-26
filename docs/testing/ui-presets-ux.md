# 使用体验优化：传输预设、格式保留与说明精简

日期：2026-12-22 18:26–18:32。

## Windows控制台新增3个传输预设

在发送端“采集缓冲”下方可直接选择预设，再点“保存并应用”：

| 预设 | 编码 | 采集缓冲 | 接收缓冲 | 目标 |
|---|---|---:|---:|---|
| 稳定推荐 | Opus128k FEC | 20ms | 500ms | 默认、WiFi |
| 低延迟 | Opus128k FEC | 10ms | 200ms | 良好网络 |
| 高保真 | FLOAT32 | 20ms | 500ms | 稳定网络/音乐 |

- 预设同时设置wireFormat、captureBufferMs、receiverLatencyMs，减少多处分别调参。
- 按钮激活态、提示文字说明用途和网络要求。
- 手动延迟预设/缓冲仍保留作高级自定义。

## 用户选择不再被自动协商强行覆盖

修复旧逻辑：Windows保存时总是把所有APK强制改回opus，导致虽然APK支持PCM16/FLOAT32但用户不能选。

新逻辑：

- 根据接收端`supported_wire_formats`验证用户请求；
- APK免root模式支持`opus/pcm16/float32`，保留用户选择；
- root ALSA只支持`s32`，请求opus/pcm16/float32时安全回退到s32；
- 在线路线切换/自动恢复时保留仍受支持的偏好，而非每次重置为opus；
- Windows后端监听新端口17865（重启后分配），已运行新XAML界面无崩溃。

## 实际验证

对Xiaomi14 APK（`supported_wire_formats=[opus,pcm16,float32]`）通过`/api/windows/save`分别提交：

```text
request pcm16   -> config=pcm16, sender=true
request float32 -> config=float32, sender=true
request opus    -> config=opus, sender=true
```

sender日志实际启动格式：

```text
48000 Hz, 16 bit PCM, stereo; destination 192.168.12.52:4013; buffer=20ms
48000 Hz, 32 bit FLOAT, stereo; destination 192.168.12.52:4013; buffer=20ms
48000 Hz, OPUS 128 kbps stereo with in-band FEC; destination 192.168.12.52:4013; buffer=20ms
```

对Xiaomi6 root ALSA请求FLOAT32时，后端自动解析为`config=s32`，未发送不受支持的FLOAT32给ALSA。

说明：这轮验证的是预设选择、能力回退、配置保存和发送器实际编码；因Xiaomi14 BTR5刚再次物理DETACHED，没有把三种预设逐一做长时间实际出声对比。

## 使用说明精简

重写根README为用户向导，按“三步开始→三条路线→三个预设→状态怎么读→常见问题”组织，删除过时的长历史实验章节；旧测试细节仍在docs/testing报告。

README强调：

- 优先免root，root ALSA仅兼容；
- 默认用稳定推荐；
- 断音先看USB detach还是网络/队列；
- 手机不显示DAC时不伪造输出；
- 控制面HTTP错误不计入音频errors。

## 验证后状态

- Windows后端新构建运行于17865；最终配置target=192.168.12.52、wire=opus、captureBuf20、sender=false。
- Xiaomi14 PID25740/APK最终版，BTR5刚DETACHED，present=false；测试期间的USB重枚举是真实事件，不计入本软件UI优化结论。
- 新Windows便携包与Setup安装包均已重打；README、可执行文件、源码同步。

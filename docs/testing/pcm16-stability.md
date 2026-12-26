# PCM16 低带宽稳定档真机验证（第二里程碑）

日期：2026-12-21 22:39–22:45，Xiaomi14 Android17 + Link3 + CMCC-free-5G，普通无root APK。

## 做了什么

1. Windows FIFO发送线程增加 `--pcm-format pcm16`：从WASAPI FLOAT32采集，应用端音量/NaN/限幅处理后量化为有符号16-bit little-endian。每包仍144立体声帧/3ms，payload从1152变576字节。
2. APK同时接受wiresamplewidth16与33：按头字段取576或1152字节payload，PCM16整数按/32768转float交AudioTrack；保留旧FLOAT32完全兼容。
3. Windows控制端自动按能力选择：APK `/api/status` 返回 `output_mode=apk`，控制端将 `wire_format` 设pcm16并重启发送器；旧root Android仍是float32、旧ALSA仍是s32。`run-sender.ps1` 与设置读写允许pcm16，发送器走TCP4013。
4. 完成安装器、便携包、APK、源码与文档重新打包；当前APK SHA256 `078A1C142976FC02645DD3F519C0037E2099DC586C675E3DDA67746F30D22809`。

## 带宽纠正与准确数据

**此前把FLOAT32/S32实时原始码率高估了4倍。** 正确算法：48000 samples/s × 2声道 × 4字节 = 384000字节/s = **3.072 Mbps**（约2.93 MiB/s），不是12.288 Mbps。

- PCM16：48000×2×2=192000字节/s=**1.536 Mbps**，带宽与网络字节数减半。
- FLOAT32每包1152字节payload+5字节头；PCM16每包576字节payload+5字节头。
- 上一轮热点失败/新WiFi通过的实测现象有效，但“热点需要12Mbps/总吞吐不足12Mbps”的推论不成立；可靠结论仅是当前热点TCP路径不能稳定承载FLOAT32的3.072Mbps，ALSA/UDP同3.072Mbps可跑。历史报告中的12.288表述以本纠正为准。

## 自动协商与30秒真实音频

Windows安装版通过 `/api/phone/output backend=android` 查询APK，日志确认：

```text
Scream stream: 48000 Hz, 16 bit PCM, stereo; destination 192.168.12.52:4013; buffer=20 ms
TCP reliable payload: 144 frames / 576 bytes (3 ms per packet)
```

APK `/api/status` 显示 `supported_wire_formats=[pcm16,float32]`、`wire_format=pcm16`、`transport=tcp-pcm16`，界面显示“正在接收 · PCM16 / 48 kHz / USB-Audio - Link3”。

30秒真实音频采样：

| 时间 | APK PID | wire | bufferFrames | underruns | packets | inserted | errors | 实际路由 |
|---|---|---|---|---|---|---|---|---|
| 5s | 22198 | pcm16 | 9600 | 0 | 4565 | 657 | 0 | USB-Audio - Link3 |
| 10s | 22198 | pcm16 | 9600 | 0 | 6270 | 903 | 0 | Link3 |
| 15s | 22198 | pcm16 | 9600 | 0 | 7988 | 1150 | 0 | Link3 |
| 20s | 22198 | pcm16 | 9600 | 0 | 9653 | 1390 | 0 | Link3 |
| 25s | 22198 | pcm16 | 9600 | 0 | 11318 | 1629 | 0 | Link3 |
| 30s | 22198 | pcm16 | 9600 | 0 | 12997 | 1871 | 0 | Link3 |

同时段Windows sender：队列drops=0、queued=0，最大回调间隔约11–12ms。最终重装后的安装版再次实测：真实发送器日志576字节/包、APK PID23583活跃时underruns=0/errors=0/DAC Link3，停止后保留DAC present并回到WAITING，未改走扬声器。

## 仍需继续验证

- PCM16在上一轮失败Windows热点上的恢复情况**尚未实测**；不能声称已解决热点。
- 只有Xiaomi14+Link3一台真机、30秒短/中测；其他品牌DAC、Android版本、息屏长稳、来电拔插未做。
- PCM16是16-bit量化稳定档，技术上不是bit-perfect无损，也不是Opus。若需要弱网<1Mbps/自适应，需要下一阶段接入Opus或更换更适合的传输。
- 开发签名非正式发布签名。

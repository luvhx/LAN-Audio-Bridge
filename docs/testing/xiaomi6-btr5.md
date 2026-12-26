# 跨机型/跨DAC实测：Xiaomi6 Android13 + FiiO BTR5（旧root ALSA fallback）

日期：2026-12-22 16:02–16:05，手机Xiaomi6（MI 6，Android13，msm8998），DAC FiiO BTR5 USB VID:PID `2972:0047`，网络CMCC-free-5G，手机地址192.168.12.52。

## 结论

**重启Xiaomi6后，先前枚举失败的FiiO BTR5已成功创建USB ALSA声卡；旧root模块的ALSA direct/S32_LE路线通过真实音频120秒测试。** 因此先前 `clock -71` 等错误是启动阶段USB控制器/DAC未稳定枚举，而不是BTR5永久不兼容；但该DAC仍不能据此认为AudioTrack无root路线可用，本轮测试的是旧root ALSA fallback。

## 枚举恢复证据

重启前内核报UAC2 clock source -71、descriptor error -71，之后无声卡。

重启并稳定连接后，Xiaomi6 root读取：

```text
0 [BTR5           ]: USB-Audio - FiiO BTR5
                      FiiO FiiO BTR5 at usb-xhci-hcd.0.auto-1, high speed
1 [msm8998tashasnd]: msm8998-tasha-s - msm8998-tasha-snd-card
```

dmesg在约uptime686秒已重新成功识别：

```text
New USB device found, idVendor=2972, idProduct=0047
Product: FiiO BTR5
Manufacturer: FiiO
```

早期dmesg仍有boot/重启前error -71/disconnect记录；成功识别后连续播放期间未见新增xhci ERROR、disabled endpoint、no TDs queued、USB disconnect/reset。dmesg有q6asm payload warning（高通DSP内部），没有对应ALSA接收错误增长。

## 配置

Windows控制端调用 `/api/phone/output`：

```text
endpoint=192.168.12.52:4011 backend=alsa device=auto format=auto rate=auto channels=auto policy=source
```

自动结果：

```text
手机 backend=alsa
output_mode=direct
output_device=hw:0,0
pcm_id=BTR5
pcm_format=S32_LE
pcm_rate=48000
pcm_channels=2
dac_max_format=S32_LE
dac_max_rate=384000
dac_max_channels=2
latency_ms=200
buffer_frames=9600
Windows wire_format=s32
```

Windows sender日志确认：

```text
Scream stream: 48000 Hz, 32 bit PCM, stereo; destination 192.168.12.52:4010
UDP payload: 144 frames / 1152 bytes (3 ms per packet)
```

## 真实音频结果

先做30秒真实音频，然后连续另一段120秒真实音频，均使用真实drift WAV（不是仅发送静音），期间每15/5秒查询状态：

- receiver PID 9547全程不变。
- `state=RUNNING`、mode=direct、dev=hw:0,0、BTR5、S32_LE/48000不变。
- `log_errors`全程保持530，不增长（0错误增量）。
- API的underruns字段为0，但旧ALSA该字段可靠性有限，主要依据ALSA错误计数与RUNNING状态。
- buffer_frames显示9600（旧模块API值；不对应新的Opus AudioTrack缓冲）。
- Windows sender：queue_drops0、dropped_callbacks0、send_errors0，UDP包333/s量级，max_callback_gap约11–17ms（偶发正常抖动）。

停止发送时ALSA receiver进入XRUN空闲（无数据可播，正常欠载）；重新开始sender后自动恢复RUNNING。再次停止时log_errors从530到531，出现一次停止/重启边界XRUN计数；连续播放期间没有增长。空闲XRUN不应等同播放爆音。

## 兼容性评价

- Xiaomi6 + FiiO BTR5：**旧root ALSA direct可用**；恢复枚举需重启/稳定USB控制器，首次失败不应永久标记不兼容，应标“需稳定枚举后复测”。
- BTR5 DAC上限被报告为S32_LE/384000，但本轮仅验证常规48k立体声；MAX/高采样率、UAC1模式、拔插/息屏长稳和主观听感未测。
- Xiaomi6的Android AudioTrack此前不能枚举USB DAC走系统原生路线，所以本轮不能作为“无rootAPK已兼容Xiaomi6/BTR5”的证据；跨机型无rootAudioTrack和Opus仍需在其他Android机型验证。

## 当前状态

Windows目标192.168.12.52:4011、wire=s32、sender已停止。Xiaomi6旧root ALSA receiver PID9547，DAC BTR5，空闲XRUN、errors531累计边界计数。该地址仍是Xiaomi6，不要把Xiaomi14的APK配置误指向它。

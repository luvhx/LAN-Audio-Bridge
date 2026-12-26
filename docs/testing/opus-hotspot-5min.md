# Opus 128 kbps 免root主路线：可靠WiFi与弱热点5分钟实测

日期：2026-12-21 23:26–23:41（Asia/Shanghai），Xiaomi14 Android17 + Link3 + 普通APK uid10055，无旧root模块运行。

## 实现

- Windows发送端：Concentus 1.1.7纯C# Opus编码，48kHz立体声，20ms帧（960帧=1920 float样本），目标128kbps、CBR、复杂度6、In-band FEC启用、期望丢包10%。
- 编码器采集前先用静音frame预热，消除首次JIT造成约312ms回调停顿；最终安装版首轮max_callback_gap=11.5ms。
- TCP4013帧：`[rateCode=1, bits=34, channels=2, payloadLenLE16]` + payload `[sequenceLE16][Opus packet]`。Opus通常约320字节/20ms，加7字节协议开销，带宽约0.13Mbps数量级，比FLOAT32 3.072Mbps低约20倍。
- App：Concentus Java1.0.2纯Java解码到short PCM再转float AudioTrack；无native .so/ABI依赖。支持缺序1–8包时调用PLC并统计opus_plc_frames；仍支持PCM16/FLOAT32。
- Windows自动协商：APK `output_mode=apk` + `supported_wire_formats=[opus,pcm16,float32]` → wire_format=opus；旧root Android保持float32、旧ALSA保持s32。
- APK大小由约25KB增至217491字节（解码器），minSDK26/targetSDK34，v2/v3签名通过。最终APK SHA256 `DBA7382C57F58C16B9B91BD022E1946448DC539EC0B50E6ED35D77C3F7C3955C`。

## 可靠WiFi（CMCC-free-5G）

首次启动JIT前冒烟测得回调maxgap279ms，仍能播放但启动不够平顺；预热后重测maxgap恢复约11–13ms。APK真实音频30秒（PID8729，wire=opus）：

- underruns全程0、errors0、PLC0、buffer9600。
- packets5509→6792，insertedFrames5289→6521（0.1%时钟补帧）。
- sender packets约50包/秒，queue_drops0、queued0、send_errors0、dropped_callbacks0。

## 之前失败的同一Windows移动热点（Strix）

连续真实音频共 **5分钟**，中间仅每15/20秒查询状态，没有重新起流：

| 实际音频时间 | underruns | errors | PLC帧 | APK packets | 备注 |
|---|---:|---:|---:|---:|---|
| 15s | 0 | 0 | 0 | 8289 | 热身前已预热encoder |
| 30s | 0 | 0 | 0 | 9043 | |
| 45s | 0 | 0 | 0 | 9794 | |
| 60s | 0 | 0 | 0 | 10545 | |
| 75s | 0 | 0 | 0 | 11297 | |
| 90s | 0 | 0 | 0 | 12048 | |
| 105s | 0 | 0 | 0 | 12851 | PCM16此时已接近失败临界 |
| 120s | 0 | 0 | 0 | 13604 | PCM16/1000ms已严重丢弃；Opus仍正常 |
| 135s | 0 | 0 | 0 | 14360 | |
| 150s | 0 | 0 | 0 | 15111 | |
| 165s | 0 | 0 | 0 | 15864 | |
| 180s | 0 | 0 | 0 | 16617 | PCM16约2–3分钟已失败；Opus正常 |
| 200s | 0 | 0 | 0 | 17860 | |
| 220s | 0 | 0 | 0 | 18863 | |
| 240s | 0 | 0 | 0 | 19864 | |
| 260s | 0 | 0 | 0 | 20871 | |
| 280s | 0 | 0 | 0 | 21876 | |
| 300s | 0 | 0 | 0 | 22877 | 结束 |

APK PID8729全程不变、DAC实际路由USB-Audio - Link3。bufferFrames全程9600（200ms）、underruns0、errors0、opus_plc_frames0。insertedFrames从约1222正常增长到15227（时钟漂移0.1%重复真实样本），并非PLC。

同时段Windows sender：

```text
send_errors=0
dropped_callbacks=0
queue_drops=0
queued=0
max_callback_gap_ms≈11–24ms
```

sender约50 Opus包/秒；APK packets含此前WiFi测试的累计计数，因此表格是累计快照，15秒到300秒净增约14588包≈292秒实时帧，符合连续真实音频区间。

停止发送后APK PID8729保留、回到“等待Windows发送端”，errors0、DAC present、路由保留。随后重新连热点ADB读dmesg，xHCI ERROR/WARN、Transfer event disabled endpoint、no TDs queued、USB disconnect/bus reset、hc died匹配行数=0。

## 对比总结

| 编码档 | 码率 | 同热点实测 |
|---|---:|---|
| FLOAT32 | 3.072 Mbps | 很快欠载、FIFO大量丢弃 |
| PCM16 | 1.536 Mbps | 约2–3分钟后失败；1000ms缓冲仍丢弃 |
| **Opus128** | **约0.128 Mbps + 协议开销** | **连续5分钟 underruns=0/errors=0/PLC=0/queue_drops=0** |

这支持把Opus作为APK免root主路线默认；PCM16/FLOAT32保留作高质量/旧模块兼容。

## 边界与未完成

- Opus是感知有损编码，不是无损/bit-perfect；本次没有做主观听感/A-B/Bitrate准确统计，也未用音频分析仪验证输出。128kbps为编码器目标设定，实际每20ms包大小可变有少量协议开销。
- 5分钟测试 PLC=0，说明TCP已完整送达；FEC/PLC真实丢包含义未在本轮触发，需要故障注入后测试连续性与听感。TCP仍可能长时间极端中断时队头阻塞；sender FIFO仅512 Opus包≈10秒，本测未溢出。
- 只验证Xiaomi14+Link3、一个CMCC WiFi和一个Strix Windows热点。其他厂商USB路由、Android版本、息屏/来电/拔插/蓝牙等矩阵未做；开发签名不是正式发布签名。
- 当前已把手机切回可靠CMCC WiFi，IP192.168.12.54；Windows安装版目标192.168.12.54:4011、wire=opus、sender停止。APK最终PID19497，等待发送端，DAC Link3 present/errors0。旧root模块保持disable。

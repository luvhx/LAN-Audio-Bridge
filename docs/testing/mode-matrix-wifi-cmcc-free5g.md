# Xiaomi14 + Link3 新 WiFi（CMCC-free-5G）复测

## 环境

- 时间：2026-12-21 21:27–21:38。
- 电脑 SSID：CMCC-free-5G，WLAN 192.168.12.51，信道36，信号96%。
- 手机：Xiaomi14，192.168.12.54；ADB 192.168.12.54:45401。
- DAC：Link3 card1；模块为最新 agent/JAR（JAR含移除false-idle重置和自适应扩张）。
- 后端：已从旧热点192.168.137.91切到192.168.12.54；wire格式随手机后端自动切换。
- 工具：Windows原生WPF安装版；发送器为有界队列+独立网络线程版本；每项使用真实8秒440Hz WAV。

## 结论

**换WiFi后，Android原生 FLOAT32 所有界面缓冲档位全部通过短测；200ms档完成120秒连续真实音频测试，underruns始终0、PID不变、错误不增长，发送队列零积压/零丢弃。**

这与上一轮Windows移动热点的失败形成直接对照：代码与USB路径没变，差别是WiFi链路吞吐。高抖动ping（42–248ms）不再是决定因素，持续吞吐才是关键。

## Android AudioTrack（TCP4013，FLOAT32）

| 请求档位 | 短测结果 | underruns | PID/errors |
|---|---|---|---|
| 100ms（内部最低200ms） | PASS | 全程0，buffer=9600帧（200ms） | PID稳定、errors不增长、kernel新事件0 |
| 200ms | PASS | 全程0，buffer=9600帧 | 同上 |
| 300ms | PASS | 全程0，buffer=14400帧 | 同上 |
| 500ms | PASS | 全程0，buffer=24000帧 | 同上 |
| 1000ms | PASS | 全程0，buffer=48000帧 | 同上 |

所有档位格式均为FLOAT32、流请求48k，实际硬件速率以设备显示为准；adaptive未误扩张，保持所选档位。

### 200ms连续120秒真实音频

- receiver PID 9400 全程不变。
- underruns 全程 0。
- insertedFrames 从约699正常增长到6056（0.1%晶振补偿）。
- bufferFrames 全程9600（200ms），没有扩张或重建。
- errors 全程48726，不增长。
- 发送端：queue_drops=0、queued=0、dropped_callbacks=0、max_callback_gap约11–14ms；send_errors在启动/切换时累计3后不再增加。
- dmesg USB/xHCI匹配数：0。

## ALSA（UDP4010，S32_LE）

| 模式 | 结果 | 说明 |
|---|---|---|
| auto / direct hw:1,0 | PASS | 实际S32_LE auto选择hw:1,0，8秒真实音无错误、无新USB事件 |
| policy=max | PASS短测 | 选择S32_LE标称上限768000；短时无错误，长期未验证 |
| 手动hw:1,0 | PASS | 实际manual/hw:1,0 |
| 手动plughw:1,0 | PASS | 实际manual/plughw:1,0 |
| 强制S32_LE/48000 | PASS | lanforce正常 |
| 强制S32_LE/96000/2ch | PASS短测 | hw_params实际96000 |
| 强制S32_LE/192000/2ch | PASS短测 | hw_params实际192000 |
| 强制S16_LE | FAIL_START | lanforce将S16作为hw slave格式；Link3仅S32_LE，Invalid argument |
| 强制S24_LE | FAIL_START | 同上 |
| 强制S24_3LE | FAIL_START | 同上 |
| 强制S32_BE | FAIL_START | Link3不原生支持大端S32 |

ALSA不支持格式启动失败与WiFi无关，是lanforce生成配置的问题；未修。状态API在ALSA下pcm_rate仍可能显示源48k而非forced实际96/192/768k；ALSA underruns字段也可能沿用最后Android统计，不可靠。

## 当前恢复

手机已恢复 Android原生/FLOAT32/latency=200ms，backend=android；TCP流结束后进程自动重启等待下一条流，PID以实际为准，underruns=0。Windows后端目标192.168.12.54:4011，wire=float32，sender已停止。当前WiFi下推荐此模式；ALSA direct同样可用，仅作兼容备选。

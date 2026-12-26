# PCM16 在同一 Windows 移动热点上的复测

日期：2026-12-21 22:49–23:02，Xiaomi14免root APK + Link3，Windows移动热点SSID `Strix`（192.168.137.91）。

## 结论

**PCM16把之前FLOAT32原生的“很快就崩溃”改善为可稳定播放约2–3分钟，但在热点持续恶化时仍会欠载，不能算弱网稳定方案。**

热点中断时：ping 438–758 ms、ICMP丢包40%；Windows sender的2048包FIFO被填满并丢整包，手机AudioTrack欠载增长。APK进程与USB驱动没有出错。因此瓶颈仍是实时传输超过热点可用服务能力，下一步必须降低码率/加入Opus式编码与抗丢包，不能靠PCM16或增大缓冲解决。

## 环境与切换

- Windows仍连CMCC-free-5G，同时开启移动热点；手机临时从CMCC切回热点Strix，IP恢复192.168.137.91。
- Windows后端自动改为目标 `192.168.137.91:4011`，wire_format仍协商为pcm16。
- Windows sender日志确认 `16 bit PCM`、`144 frames / 576 bytes`，每包3ms。
- APK初态：PID23583，DAC=USB-Audio - Link3，wire=pcm16。测试期间普通APK服务未改名/未重装。

## 实验1：PCM16，目标200ms

启动后头10秒发送端与APK均正常：sender每5秒约1700包、queue_drops=0、queued=0、max_callback_gap约11–13ms。

真实音频第1段40秒：

| 实时采样 | underruns | bufferFrames | APK errors | routed |
|---|---:|---:|---:|---|
| 5s→40s（8次） | 全程0 | 9600 | 0 | USB-Audio - Link3 |

第1段后仍保持同一发送器，再播放第二段120秒真实音频：

| 第二段采样 | underruns | packets | errors | 备注 |
|---|---:|---:|---:|---|
| 15s | 0 | 33738 | 0 | 正常 |
| 30s | 0 | 38852 | 0 | 正常 |
| 45s | 0 | 43861 | 0 | 正常 |
| 60s | 0 | 48869 | 0 | 正常 |
| 75s | 0 | 53877 | 0 | 正常 |
| 90s | 0 | 58886 | 0 | 正常 |
| 105s | 0 | 63907 | 0 | 仍正常 |
| 120s | API超时 | — | — | 热点恶化开始 |

约22:53:01起sender日志：

```text
queued=274  queue_drops=0
queued=1393 queue_drops=0
queued=2046 queue_drops=0
queued=2041 queue_drops=1295
queued=2048 queue_drops=2929
```

APK恢复响应后：PID仍23583，under=50，errors=0，实际路由Link3；同时ping 438–758ms、丢包40%。停止发送后ping恢复0%丢失（平均约80ms），APK回到等待发送端，PID和路由保留。连续流从开始到恶化约3分钟，其中真实音频约40s+约105s；足以证明改善但不足以称为稳定弱网。

## 实验2：PCM16，目标1000ms

通过 APK `/api/config latency_ms=1000` 切换后确认 `buf=48000`（1秒）。**缓冲更大并没有修复热点**：

- 真实音频一开始15秒内APK API就超时。
- 30秒时under=340；45秒under=382；随后有恢复但sender已出现大量queue_drops。
- sender采样：`send_errors=2 dropped_callbacks=0 queue_drops=14904 queued≈1200–1600 max_callback_gap约12–18ms`。
- 后段APK under变为2、packets重置，说明网络中断导致重连/新AudioTrack统计重置；进程PID未变、errors=0。

增加到1秒只增加排队和延迟，无法创造热点丢失的吞吐。实验后已把APK latency恢复为200ms、sender停止。

## USB/驱动核对

测试结束后重新连上热点ADB，读取dmesg：

```text
xhci ERROR/WARN、Transfer event disabled endpoint、no TDs queued、
USB disconnect、bus reset、hc died 匹配行数 = 0
```

所以不是Link3掉线或xHCI驱动报错；故障层在WiFi/TCP到达率，APK errors=0也说明AudioTrack没有写失败，underruns是数据没来得及到。

## 恢复状态

- 手机已切回CMCC-free-5G，路由器分配 **192.168.12.54**，ADB mDNS `192.168.12.54:46805`。
- Windows目标已恢复 `192.168.12.54:4011`，wire=pcm16。
- 重连后做短时真实链路检查：PID23583，buffer9600，underruns=0、errors=0，DAC Link3。
- 最终停止发送：APK `等待 Windows 发送端`，DAC present，latency200，wire=pcm16，errors0。
- 旧root模块仍为disable；APK为主路线。

## 下一步优先级

1. 引入真正低码率的实时编码（Opus类，目标约128–256kbps）及抖动缓冲/丢包隐藏；PCM16只是把3.072Mbps降为1.536Mbps，仍远高于不稳定热点长期可用吞吐。
2. 发送端需要自适应策略：检测网络退化时降码率/增大抖动缓冲，而不是继续让FIFO溢出丢包；恢复后再回升。
3. 跨设备验证前保留PCM16作为高质量档；FLOAT32保留给旧root/局域网非常稳定的场景。不能把PCM16标为弱网已解决。

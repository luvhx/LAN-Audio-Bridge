# Xiaomi14 + Link3 模式矩阵测试（2026-12-21）

## 环境

- 电脑：Windows，WLAN 同时连接 CMCC 并开启 Windows 移动热点（192.168.137.1）。
- 手机：Xiaomi14（houji），PC 热点地址 192.168.137.91，root/KernelSU，ADB 43041。
- DAC：xDuoo Link3，card1，UAC2，硬件 S32_LE，标称 PCM 上限 768000 Hz。
- 模块：link3-agent 6494482a…（含遥测），lanaudio-android.jar 为移除 false-idle 重置后的最终构建 4612 bytes。
- 工具：Windows 原生 WPF 控制台、独立网络发送线程、真实 8 秒 440Hz PCM 测试音。
- 每次切换后等待新 PID；每个短测约采样 8–9 秒；每个测试核对 PID、错误计数、Android underrun、dmesg USB/xHCI。

## 结论

**当前 Windows 移动热点不足以保证 Android 原生 FLOAT32 PCM 的实时吞吐。所有原生缓冲档位均出现 AudioTrack 欠载，而 ALSA 直通/插件路径可用。当前测试环境下建议 Xiaomi14 使用 ALSA direct。**

### Android AudioTrack FLOAT32（后端 android，TCP4013）

| 请求缓冲 | 结果 | 证据 |
|---|---|---|
| 100 ms（内部下限200） | FAIL | underruns 12→92；自适应 200→600 ms 仍不足；内核无新错误 |
| 200 ms | FAIL | underruns 增长到 187；自适应扩到 600 ms 仍不足 |
| 300 ms | FAIL | 首个统计窗口 underruns 104；扩到 600 ms |
| 500 ms | FAIL | underruns 增长到 135；扩到 800 ms |
| 1000 ms | FAIL | underruns 45→182；范围固定1000 ms无法再扩 |

共同现象：Java 接收进程 PID 保持不变、log_errors 不增长、dmesg 无 xHCI Error/WARN/USB reset，证明问题不是 AudioTrack 写错误或 USB 驱动掉线，而是输入数据到达率低于实时。

发送端证据：解耦后 WASAPI 回调间隔稳定在约 11–37 ms，不再被 TCP 阻塞；但热点路径 FLOAT32 TCP 发送队列升到上限2048并出现 queue_drops（短时间内超过1000包）。电脑 ping 手机约35–191 ms。也就是说热点实际吞吐低于所需 48k×2ch×4byte=12.288 Mbps。

自适应控制器行为：能根据欠载增量快速扩大有效 AudioTrack 缓冲；但应对的是网络长期吞吐不足，无法用缓冲补足持续码率缺口。曾发现“读取间隔>800ms即长空闲并重建轨道”的逻辑会把正常阻塞写误判为空闲，已删除；之后纯欠载反馈仍因热点容量不足而失败。

### ALSA（后端 alsa，UDP4010，S32_LE）

| 模式 | 结果 | 说明 |
|---|---|---|
| auto / direct `hw:1,0` | PASS（推荐） | 短测8秒无错误、无新USB事件；另做32秒+120秒连续真实音频，PID24759不变，仅长测启动时出现1次 EPIPE/underrun 后恢复，之后120秒错误计数不再增长，dmesg无新USB/xHCI事件 |
| policy=max | PASS（短测，仅实验） | 自动选 DAC 上限 S32_LE/768000；8秒真实音频无错误；高规格长期热稳定性未证明 |
| 手动 `hw:1,0` | PASS | 修复设备名编码后确实以 manual/hw:1,0 运行8秒 |
| 手动 `plughw:1,0` | PASS | 修复后 manual/plughw:1,0 运行8秒，插件转换路径可用 |
| 强制 S32_LE（48k/2ch） | PASS | lanforce/plug 路径8秒无错误 |
| 强制 S32_LE / 96000 / 2ch | PASS（短测） | ALSA hw_params 确认硬件 rate=96000；无新USB事件 |
| 强制 S32_LE / 192000 / 2ch | PASS（短测） | ALSA hw_params 确认硬件 rate=192000；无新USB事件 |
| 强制 S16_LE | FAIL_START | lanforce配置把S16直接作为hw:1,0 slave format；Link3仅S32，报 Broken configuration / snd_pcm_set_params Invalid argument |
| 强制 S24_LE | FAIL_START | 同上，硬件不原生支持，生成的plug配置没有真正转换 |
| 强制 S24_3LE | FAIL_START | 同上 |
| 强制 S32_BE | FAIL_START | 同上；Link3为S32_LE，不支持大端原生格式 |

补充：

- 自动 compat_plug 在 Link3 上不会触发，因为 Link3 原生支持 S32_LE/48k，自动协商选择 direct。手动 plughw 已验证 ALSA 插件路径。
- ALSA 状态 API 的 pcm_format/pcm_rate 在 forced/max 时来自最后一条“Switched format”流信息，显示源48k，不等同于硬件实际96k/192k/768k；硬件实际值应从 hw_params 或 dmesg/接收日志核对。
- 本轮没有把 Windows UAC 高规格开关单独做开关矩阵；Android 原生在热点下已因带宽不足失败，再提高端点采样率只会增加需求。ALSA 的96k/192k/768k分别通过强制/上限路径验证了短时初始化与播放。
- ALSA 的 underruns 字段在切回 ALSA 后可能残留上一条 Android 日志统计；不能将该显示值当作 ALSA xrun 计数，ALSA 应看 LINK3_ALSA_ERROR / ALSA underrun 日志。

## 本轮发现并修复

1. Android 接收器长空闲重置误判：删除基于读包间隔的空闲重置，避免满缓冲阻塞写触发轨道重建。
2. Windows 发送器把TCP写入放在WASAPI回调中导致采集被阻塞秒级：改为有界队列+独立发送线程；新增 queue_drops/queued 日志。该修复让回调稳定，但也客观暴露热点吞吐不足。
3. 安装版测试音缺少 WAV 文件：PlayTone 现在按需生成8秒PCM WAV。
4. 高级设置手动 ALSA 设备名被URL编码后遭agent拒绝：后端改为原样发送 `hw:1,0` / `plughw:1,0`，已验证。

## 当前恢复状态

手机已恢复为当前热点下实测最佳的 ALSA direct：backend=alsa，device=auto→hw:1,0，S32_LE/48000，PID24759（重启后以实际为准）。Windows发送端停止，后端在线。原生后端仍保留为普通/家庭 WiFi 下默认的低延迟路线，但不应在这条 Windows 移动热点上使用。

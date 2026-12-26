# 最低缓冲重新评估（最终：Xiaomi6 + Link3）

日期：2026-12-25 23:12–23:56。先尝试Xiaomi14，因Link3反复物理USB断开无法完成；随后按用户要求转到Xiaomi6完成实机扫档。

## 最终结论

- **Xiaomi6 + Link3 + root ALSA direct，在Windows capture buffer保持20ms的测试条件下，已确认可下探并连续稳定在150ms。**
- 150ms实测ALSA：`S32_LE/48000/2ch`，`buffer_size=7200帧`，`period_size=1800帧`，`period_time=37500us`，start/stop threshold=7200。
- 150ms连续两轮各180秒，共360秒真实WAV：每轮helper日志的ALSA underrun计数均0；全程同一服务PID/helper、restarts0、send_errors0、dropped_callbacks0、queue_drops0。
- 再往下已实测到明确欠载：140ms单轮180秒出现1次，120ms长测180秒累计11次，110ms120秒出现1次，100ms累计210秒出现2次，80ms30秒出现2次。因此**150ms是本次扫描中已确认稳定的最低值；140ms及以下不能标为稳定档**。
- 这是“配置的ALSA硬件缓冲最低稳定值”，不是端到端实测听感延迟，也不保证所有WiFi/手机/负载组合。正式App当前仍为200ms默认及最低公开档，本次没有把临时基准参数写入生产代码。

## 实测明细（Xiaomi6）

测试对象：Xiaomi6 192.168.1.121:4011，root ALSA，Link3，S32_LE/48000，Windows wire=s32，capture_buffer_ms=20。每档用同一APK内置helper只改`-t`目标，让APK原监控进程继续接管；真实WAV播放，实际读取helper日志中的ALSA参数和欠载事件。

| helper `-t`目标 | 内核实际buffer | period | 测试窗口 | helper日志实际underrun | 判定 |
|---:|---:|---:|---:|---:|---|
|80ms|3840帧（80ms）|960帧（20ms）|30秒|2|不稳定|
|100ms|4800帧（100ms）|1200帧（25ms）|30秒+120秒+60秒，共210秒|2（首次30秒0；后两轮各1）|不稳定|
|110ms|5280帧（110ms）|1320帧（27.5ms）|120秒|1（90–100秒间出现）|不稳定|
|120ms|5760帧（120ms）|1440帧（30ms）|第一轮120秒0；第二轮180秒11|11|不稳定，短测会误判|
|140ms|6720帧（140ms）|1680帧（35ms）|180秒|1（90–105秒间出现）|不稳定|
|**150ms**|**7200帧（150ms）**|**1800帧（37.5ms）**|**两轮各180秒，共360秒**|**0**|**本次最低已确认稳定值**|
|200ms（生产默认）|9600帧（200ms）|2400帧（50ms）|180秒|0|稳定基线|

补充：

- 150ms第一轮最终sender callbacks115127/packets383805；第二轮最终callbacks154166/packets513959，两轮均send_errors0/dropped_callbacks0/queue_drops0，最大记录回调间隔29.3ms（其余常见11–13ms）。短调度间隔峰值本身没有造成欠载。
- 140ms失败发生在中途，不是开始/停止WAV边界；120ms第二轮在播放中逐步累积到11。说明低缓冲风险真实存在且具有间歇性，不能靠一轮短测宣称稳定。
- API的`underruns`在root模式下没有读取helper日志：所有失败档仍显示`underruns=0`、`log_errors=0`、`helper_restarts=0`，因为helper自行`snd_pcm_recover`恢复并继续写入，服务进程不退出。**本轮真实欠载以`grep -c underrun /data/adb/lanaudio-helper/helper.log`为准**；这是评估中发现的产品诊断计数问题，本轮评估未修改该计数器。

## 当前产品状态与建议

- root ALSA当前生产命令仍固定`-t 200`；App“接收缓冲目标”200/300/500/800/1000ms只作用AudioTrack，root helper忽略此UI值。因此150ms目前只是基准验证值，直接改UI数字不会改变root缓冲。
- 若后续产品化，建议保留200ms默认，另加明确标注“实验性”的root ALSA 150ms选项并做更多WiFi/负载回归；不要直接下放100/120ms，也不要在未修root欠载统计前宣称App显示的underruns能证明稳定。
- Windows capture buffer保持20ms（配置允许5–200ms，默认20）；此次未单独证明降到5/10ms的稳定性或整体收益，未修改。

## Xiaomi14尝试（因硬件中断作废）

- Xiaomi14 + Link3接受`-t 100`并实际建立`buffer_size=4800/period_size=1200/period_time25000us`，但多次真实播放期间内核dmesg记录`usb 1-1: USB disconnect`/`uaudio_disconnect`，helper `write_ret=-19 No such device`，随后只剩内置卡；手机有时整机重启、ADB端口变化。属于物理/硬件中断，无法完成稳定阈值判断，以上最终扫档结论全部取Xiaomi6的有效数据。

## 清理与恢复

- 已对Xiaomi6执行`am force-stop`并重新启动App，清除临时低延迟helper；确认新PID12513，helperPID12600，`-t 200`，route=alsa，Link3 root ALSA RUNNING，errors0/restarts0。
- 手机端临时基准脚本`/data/local/tmp/retune_root_latency.sh`已删除；系统临时stayon项恢复false（App自身偏好不动）。
- Windows sender已停止，target=192.168.1.121，captureBufferMs20。
- 工作区`.tools/retune_root_latency.sh`仅为基准工具，不进入APK/发布包。App/源码本次未改。

# Xiaomi14长测进展与Windows自动切换至Xiaomi6

日期：2026-12-22 18:05–18:11，最终APK PID25740，Xiaomi14 `.56` + BTR5，Windows后端17866。

## Xiaomi14播放结果

- 起始时USB已无事件稳定约224秒。
- 启动Windows Opus真实音频后，前20秒又发生一次真实USB重枚举，`errors/usb_route_errors`从1→2、`usb_stable_ms`重置；之后通过HTTP每20秒采样：

| 播放时间 | 状态 | PID | DAC | buffer | underruns | errors/usb | http/runtime/startup | USB稳定 |
|---|---|---|---|---:|---:|---|---|---:|
| 20s | 接收中Opus48k | 25740 | BTR5 | 9600 | 0 | 2/2 | 0/0/0 | 20.9s |
| 40s | 接收中 | 25740 | BTR5 | 9600 | 0 | 2/2 | 0/0/0 | 41.0s |
| 60s | 接收中 | 25740 | BTR5 | 9600 | 0 | 2/2 | 0/0/0 | 61.0s |
| 80s | 接收中 | 25740 | BTR5 | 9600 | 0 | 2/2 | 0/0/0 | 81.0s |
| 100s | 接收中 | 25740 | BTR5 | 9600 | 0 | 2/2 | 0/0/0 | 101.1s |

全程PLC/FEC0。约100秒后Xiaomi14整体网络不可达（ping丢包/ADB离线/API超时），不是APK返回USB错误；未能继续采样，不能区分是屏幕休眠WiFi策略、断电还是其他网络问题。本次仍观察到每次重新开始负载后会出现一次USB重枚举，之后至少连续稳定101秒无新USB错误。

## Windows自动故障转移实测

- Xiaomi14连续探测失败后，Windows健康线程自动重新发现并选择了另一个APK设备：Xiaomi6 `.137.18` 的自包含root ALSA模式。
- 实测状态被自动改写：
```text
target=192.168.137.18
wireFormat=s32
senderRunning=true
```
- 当时Xiaomi6 APK PID1111仍在root_alsa，Link3/RUNNING/errors0；Windows将发送从Xiaomi14 Opus切换到Xiaomi6 ALSA/S32，证明在线接收端失联后自动故障转移到另一台APK并切换编码路线生效。
- 随后已手动停止sender。当前target保留192.168.137.18、wire=s32、sender=false；Xiaomi14仍离线。

## 待继续

- Xiaomi14需重新唤醒/联网确认其整体掉线原因，并继续未完成的10–30分钟长测。当前证据为“启动负载一次USB重枚举后≥101秒稳定”，高于此前粗测但并非零detach。
- Xiaomi6尚未重装HTTP计数最终版（仍是安全加固版PID1111，http_client_errors旧累计27064仅历史诊断）；需再次授权Magisk后做最终版root ALSA长测/切换。

## 18:14–18:18 再次唤醒后的续测

- Xiaomi14唤醒后WiFi地址从`.56`变为`.52`，ADB mDNS最初仍报旧地址，查询手机自身wlan0确认`.52`；APK PID25740未重启。
- Android电池状态：AC powered=true、USB powered=false、level54%、temperature371（37.1°C）、health2、设备Awake且持有应用WakeLock。没有电量过低或明显过热的证据。
- Windows改目标192.168.12.52:4011/opus后开始真实音频。HTTP多次超时，约13秒后服务器日志记录：`自动恢复：目标连续无响应，开始重新发现`，随后再次自动选到Xiaomi6并改wire=s32重启sender。说明问题重点在Xiaomi14 WiFi/IP/网络可达性不稳定，不是USB音频统计或APK进程崩溃。
- 在这段约6分钟时间内Xiaomi14的USB反而保持连接：18:12:35.158设备086 ATTACHED；直到18:18:40.119才DETACHED device103。期间APK PID25740未变，errors/usb_route_errors保持2，没有任何新USB路由错误；仅因Windows已把目标切到Xiaomi6，后半段Xiaomi14处于等待发送端。
- 18:18:40最终查询时BTR5物理DETACHED，after idle等待状态下errors仍2（无播放路由故障不计），present=false、stable_ms=0。故USB稳定性显著好于最初每2–20秒flap，但6分钟后仍出现一次物理断开，不能宣称彻底零detach。
- 已手动停止sender：当前target=192.168.137.18、wire=s32、sender=false；Xiaomi14 present=false，Xiaomi6 rootALSA/Link3 RUNNING。

## 新优先级观察

1. Xiaomi14 WiFi地址/连通性现在比USB更干扰长测：同网段地址由.56→.52、HTTP短时连续超时触发Windows跳转到小米6。需要确认路由器DHCP租约、WiFi漫游/省电或热点干扰；长测期间可考虑固定IP或仅保留一台APK目标避免自动故障转移干扰。
2. USB在停充模块关闭后能保持连接约6分钟但仍在空闲阶段断开一次；若继续追求稳定，下一步应检查供电/OTG Hub并做模块A/B，不再归因于APK统计。

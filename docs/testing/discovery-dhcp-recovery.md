# APK优先发现与DHCP换址自动恢复实测

日期：2026-12-22 14:26–14:40，Windows CMCC-free-5G，Xiaomi14 APK（192.168.12.52）+ Link3；同时局域网还有Xiaomi6旧root模块（192.168.12.54）。

## 发现的问题

- 手机过夜/重新联网后IP从.54变为.52，Windows保存的旧目标未更新。
- 广播发现原先返回第一个回复；Xiaomi6旧root模块即使不是目标也抢先回复，Windows误把目标从APK切到旧root并选成S32/alsa。
- 杀发送器后立即重启可能看到正在退出的旧进程，误判“已在运行”，最终没有发送器。

## 修复

1. UDP4012发现改为3200ms窗口、多次重发，收集所有应答；APK应答评分1000、旧root100，同类型保存IP优先。APK通过版本1.0.0-apk/root_required=false识别。
2. ARP/HTTP回退也先检查全部候选，优先APK而非第一个可回应root模块。
3. 手动`/api/discover`若当前目标已经是可达APK，直接保留，不让另一台root的快速应答抢走目标。
4. 后台健康线程每6秒检查运行中发送器的手机控制API；连续2次无响应才局域网重发现。自动恢复只接受APK，找不到就保留原目标稍后重试，**绝不自动切到无关手机的旧root模块**。
5. 找到新APK后重写destination/controlEndpoint/wire_format=opus并停止旧发送器，等待旧进程实际退出后再启动新发送器。
6. 用户点“开始发送”时若旧目标离线，也先尝试快速重发现。

## 真机验证

### 多设备手动发现

保存目标为Xiaomi6旧root `.54`时，调用`/api/discover`得到：

```text
message=已通过局域网广播发现 免root APK（优先）。
phoneIp=192.168.12.52 controlEndpoint=192.168.12.52:4011 wire=opus senderRunning=true
```

再次发现：

```text
message=当前已连接免root APK（优先），无需切换。 senderRunning=true
```

APK确认实际在接收OPUS/48k，underruns0，路由Link3。

### 模拟DHCP旧地址

在发送器运行时将Windows配置强制保存为离线旧地址`192.168.12.99:4011`（真实旧租约/手机换网的等价场景），不再调用任何手动恢复API，只观察后台线程与server日志：

```text
14:38:37 配置已保存... target=192.168.12.99 sender true
14:38:38 发送端已启动（连旧地址失败，supervisor重试）
14:38:56 自动恢复：手机目标 192.168.12.99:4011 连续无响应，开始局域网重新发现。
14:38:56 自动恢复未找到可用的新APK地址，将继续保留原目标并重试。
14:39:10 自动恢复：...连续无响应，开始局域网重新发现。
14:39:15 自动发现选中 免root APK：192.168.12.52 / 192.168.12.52:4011 / opus
14:39:16 发送端已使用新的手机地址重启。
```

首次发现时APK处于省电状态未及时回UDP，程序没有误选root；约39秒后第二轮回退命中APK，目标自动变成 `.52`、wire=opus、sender=true。随后APK API确认`正在接收 · OPUS / 48 kHz`、underruns0、buffer9600、DAC Link3。

结论：核心目标“手机换DHCP地址后Windows无需编辑IP即可自动恢复”已在真机+多设备干扰下验证。约39秒是首次APK广播漏回的保守重试耗时；后续可优化发现重试/Android省电WiFi，但不影响最终自动恢复。

## 当前状态

最终正在清理发送器为停止状态，Windows配置保留APK地址192.168.12.52、wire=opus。源码、安装包、便携包与报告随后更新。

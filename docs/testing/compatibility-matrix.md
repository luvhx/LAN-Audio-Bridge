# LAN Audio Bridge 兼容性实测矩阵（截至 2026-12-22 15:40）

## 已实测组合

| Windows | 手机 | DAC | 网络 | 路线 | 结果 |
|---|---|---|---|---|---|
| 本机 Windows 11 x64 | Xiaomi14 Android17，普通APK uid10055 | xDuoo Link3 152a:8807 | CMCC-free-5G | APK AudioTrack，Opus128kbps | PASS：真实音频30秒，underruns0/errors0/PLC0；息屏Dozing90秒真实音频underruns0/errors0；FEC/PLC注入恢复另测通过 |
| 同上 | 同上 | Link3 | Windows移动热点Strix（此前FLOAT32很快失败） | APK AudioTrack，Opus128kbps | PASS：连续5分钟真实音频underruns0/errors0/PLC0/queue_drops0 |
| 同上 | 同上 | Link3 | 同上 | APK PCM16/200ms | 部分：真实音频第一段40秒0欠载、第二段105秒仍0；约2–3分钟后热点恶化，queue_drops>2900、underruns增长；1000ms缓冲仍失败 |
| 同上 | 同上 | Link3 | 同上 | 旧root Android接收器，FLOAT32+自适应 | FAIL：热点下很快持续欠载，FIFO大量丢弃；不能在低质热点上作为主路线 |
| 同上 | 同上 | Link3 | CMCC-free-5G | 旧root Android接收器，FLOAT32各档100/200/300/500/1000 | PASS短测；200ms长测120秒underruns0；当时root模块为测试状态 |
| 同上 | 同上 | Link3 | CMCC-free-5G | 旧root ALSA direct/max/manual/forced S32及96/192k | 支持的模式短测通过；强制S16/S24/S24_3/S32_BE启动失败（lanforce格式转换配置问题） |
| 同上 | Xiaomi6 Android13，旧root模块 | Link3 | CMCC-free-5G | ALSA UDP/S32 | 此前多轮测试过，包含长短真实音频；历史xHCI异常曾需重启，后续旧模块稳定测试通过 |
| 同上 | Xiaomi6 Android13，旧root模块 | **FiiO BTR5 2972:0047** | CMCC-free-5G | ALSA UDP/S32 direct hw:0,0 | **PASS（重启后）**：首次枚举报clock source -71；重启稳定后出现BTR5声卡，DAC上限S32_LE/384000；真实音频30秒+连续120秒，PID9547/RUNNING/errors530全程不增长，sender UDP S32 queue0/send_errors0。停止后空闲XRUN，下次恢复RUNNING边界errors+1。无root APK系统路由仍未在Xiaomi6验证 |

## 未完成验证

- Xiaomi6 + FiiO BTR5 重启稳定后ALSA direct已通过；首次枚举clock -71的阶段性问题仍需通过稳定重启/换线规避。 
- Xiaomi14 APK 的真实物理拔插Link3已通过（AudioDeviceCallback removed→停止输出→重插ATTACHED→自动恢复Opus）。见 `dac-live-replug-report.md`。
- 音频焦点代码已实现（duck/mute/gain），尚未用真实来电或另一播放App触发验证。
- 仅验证上述一机一DAC及少量网络；不代表所有Android厂商、Android版本、UAC1/UAC2 DAC兼容。
- Opus听感/延迟/功耗尚未仪器或人工评测；FEC/PLC通过应用层整帧丢弃注入触发，不等同所有真实无线丢包。

## 对FiiO新DAC的当前结论

厂商2972是FiiO Electronics；0047被多款FiiO USB DAC共用（K3/K7/BTR5等），仅凭VID/PID不能断言具体型号，需要用户看机身或Android/Windows产品名。

小米6（msm8998，Android13）上首次USB枚举能读到描述符，但UAC2 clock-source解析失败并立刻断开；`/proc/asound/cards`从未出现第二张声卡。因此不是ALSA格式选择、Opus编解码、或Windows发送端问题。应标为“枚举不兼容/待硬件排查”，不可宣称已支持。

建议后续：
1. 用已知数据线/直连OTG、确认供电，排除接触与Hub；
2. 换USB2端口/重启手机后再试，抓完整 `dmesg`；
3. 若手机系统始终无法为UAC2时钟建卡，用户态无法可靠绕过；需要升级内核/换支持该DAC的机型，或在DAC上切换UAC1兼容模式（若硬件支持）；
4. 在Xiaomi14或其他现代Android机型上交叉测试同一DAC，区分DAC故障、线材故障与小米6内核兼容性。

## 网络可访问性备注

测试期间PC曾连到Windows热点DESKTOP-4F38GJS 3363，IP 192.168.137.221。网关一度不可达，重新关联后网关恢复，但对用户提供的Xiaomi6地址192.168.137.192 ping/API仍超时；全热点子网TCP4011扫描无API，ADB/mDNS为空。故无法读取重启后的Xiaomi6 dmesg或声卡状态。该阻塞是设备网络不可达，不是音频链路测试失败。

- 2026-12-22后续：Xiaomi6 + FiiO BTR5重启稳定枚举成功，ALSA direct S32_LE/48k真实音频30s+120s通过，见 xiaomi6-btr5-test.md。

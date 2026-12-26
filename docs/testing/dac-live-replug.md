# 真实物理拔出/重插 Link3 与音频焦点改动记录

日期：2026-12-22 14:55–14:58，Xiaomi14无root APK PID19470（测试构建），Windows持续发送Opus到192.168.12.52。

## 真实物理拔插结果

测试前：`正在接收 · OPUS / 48 kHz`、DAC USB-Audio - Link3、buffer9600、underruns0、errors0。

用户物理拔掉Link3约5秒后：

- AudioDeviceCallback在14:56:48.162报告removed USB device。
- 接收线程下一包立即抛出“USB DAC 路由已移除，已停止输出”，停止AudioTrack并回到等待。
- 检查API：`status=等待 USB DAC 插入`、`present=false`、`state=NO_USB`、`buffer=0`、DAC显示“正在验证系统 USB 自动路由”；不再继续增加有效packets（维持约2824）。

用户物理重插：

- 14:56:53.962收到 `USB_DEVICE_ATTACHED /dev/bus/usb/001/006`。
- 14:56:54.612 AudioDeviceCallback added USB-Audio - Link3。
- APK自动重新创建AudioTrack、校验路由到Link3、接受等待中的Windows sender；无需重启APK/Windows，也没有切到手机扬声器。
- 恢复后 `正在接收 · OPUS / 48 kHz`、present=true、DAC Link3、buffer9600、underruns0、packets3029继续增长。Windows目标仍.52、wire=opus。

## 在真机发现并修复的后续问题

拔掉期间Windows sender持续连接，而第一版APK虽然拒绝输出，却仍然反复accept后立刻reject，缺DAC的5秒累计errors约604，日志出现大量重连。输出是静音/未写真实音频，但诊断噪声不可接受。

修复：engineLoop在DAC不存在时不accept连接，每300ms等待USB接入回调/设备重新出现；因此无DAC期间Windows sender只做其正常2秒重试，APK不再形成快速accept-reject风暴或错误洪水。

## 最终构建

重新构建安装并重插DAC的最终APK PID20771：`正在接收 · OPUS / 48 kHz`、buffer9600、underruns0、errors1（新进程安装边界一次路由移除计数）、DAC Link3 present，自动恢复活跃Opus。最终版是在第一版物理拔插验证之后加入退避的构建；退避本身尚未再次物理拔插计时复测，但代码路径仅是DAC不存在时sleep+continue，恢复路径与已测一致。

## 音频焦点（已实现，仍待真实来电/他媒体验证）

- CAN_DUCK：track.setVolume(0.2)。
- LOSS/LOSS_TRANSIENT：track.setVolume(0)，保持TCP消费但不抢音。
- GAIN：恢复正常音量。
- 未用真实来电/另一播放App触发验证，不能标为已通过。

## 结论与边界

- **真实物理拔插已实测通过**：事件驱动检测、停止输出、等待、重插自动恢复。
- `authorized=0`/driver unbind仅使内核卡消失但不通知Android框架，不适合当热拔插模拟，不能据此否定真实拔插结果。
- 仍需用户实际来电/媒体焦点切换测试，以及多品牌ROM真实拔插测试。

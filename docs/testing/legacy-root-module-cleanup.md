# 清理旧独立root模块专用兼容处理

日期：2026-12-25 22:55–23:03。

## 删除的内容

### Android ReceiverService

- 删除`stopLegacyRootAgent()`及root ALSA启动前调用；不再`pkill -9 -x link3-agent`，不再按旧模块精确路径`/data/adb/modules/link3_audio_bridge/...`杀旧muSL进程，不再为此固定sleep700ms。
- 保留的是APK自带root ALSA helper（`/data/adb/lanaudio-helper`）的启动/停止/恢复，和旧独立模块无关。
- 删除已无消费者的旧版自动路线记忆：`last_successful_backend`不再写入，`recordBackendSuccess()`、`recordedBackend`、`transportProfile`等死字段/调用已清理。显式root/免root路线不变。
- 控制端口绑定失败文案不再教用户“先停用旧root模块”，改为关闭其他占用4011控制端口的接收端。
- 启动页root项说明改为“使用内置root ALSA helper，需要授权”，不再暗示旧机外挂模块。
- 旧App参数键的迁移读取（例如只有legacy `wire_format`时推codec/位深）保留：这是旧版本本APK的偏好迁移，不是旧root模块兼容。

### Windows DeviceDiscovery / LanAudioBridge

- UDP广播发现只接受版本含`1.0.0-apk`或`root_required:false`的APK；旧root响应直接忽略，不再参与评分/排序/首选。
- ARP+TCP4011回退只接受`version`以`1.0.0-apk`开头的APK状态；旧root API不加入列表、不作为fallback。
- 删除旧root模块作为fallback/自动恢复目标的分支、旧kind/name文案；设备列表统一`LAN Audio Receiver APK`、kind=`LAN Audio Receiver APK`/isApk=true（保留isApk字段供现有调用方兼容，所有支持设备均为APK）。
- `PreferredWire(info)`中`backend=android`统一返回Opus，不再按旧root输出模式分支；缺失preferred时的android回退从旧float32改为Opus，alsa仍s32。
- 手机不在线时保持最后目标，不再因发现旧模块而自动切换。

## 编译/运行验证

- APK、backend均编译成功；新backend已部署到安装目录并重启。
- 新backend `/api/discover/list`当前返回2台在线APK（Xiaomi14 .236、Xiaomi6 .121）：两项kind均为`LAN Audio Receiver APK`、isApk=True，名称以`LAN Audio Receiver APK · 1.0.0-apk-alsa`，无旧root设备。
- 清理版APK安装Xiaomi14成功，root路线保留。安装期间Link3已经发生内核USB disconnect，当前Xiaomi14无DAC：新清理版显示等待USB DAC插入、errors0/restarts0/NO_USB，服务正常；因DAC物理不在线，未重新做清理版root真实出声，之前将DAC检测/启动修复验证保留（上一版180秒与真实断开测试）。
- 源码检索Android已无`link3-agent`、旧模块路径、`stopLegacyRootAgent`、`last_successful_backend`/`transportProfile`等；Windows仅剩“忽略obsolete standalone root modules”的说明注释/try-apk过滤。

## 边界

- 不删除APK内置root ALSA helper、不删除显式root路线、不删除新APK之间的发现/自动IP恢复；清理的是旧独立模块接管/控制/广告/回退专用代码。
- Windows其他旧字段名如ADB_ENDPOINT仍为脚本接口字段（实际TCP控制端点），不属于旧模块处理。

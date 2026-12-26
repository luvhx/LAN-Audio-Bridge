# 修复root模式无DAC时误报“helper已退出”

日期：2026-12-25 21:19–21:29。

## 现场

- 当前WiFi `CU_ypRu_5G`，PC192.168.1.153；Xiaomi14 IP192.168.1.236，Xiaomi6 IP192.168.1.121。
- Xiaomi6：Link3连接，route=alsa，engine=root_alsa，helper RUNNING/errors0。
- Xiaomi14：用户切换root模式，但Link3物理连接在Xiaomi6，Xiaomi14没有USB DAC（pcm_present=false、card=-1）。旧逻辑仍带无效卡号启动/探测helper，随后把“root ALSA helper已退出，请点击切回后重试”反复写入phase，让用户误以为root授权或helper损坏。

## 根因与修复

1. `launchRootAlsaHelper()`发现没有USB-Audio卡时返回false并设置“root可访问，但未发现ALSA USB DAC声卡”。
2. 旧`engineLoop` `started=false`后仍进入每1.2秒的alive探测；没有有效helper时走到else，把phase覆盖为“helper已退出…”。无DAC不是helper崩溃。
3. 修复状态机：
   - root模式无USB DAC时phase稳定为`等待 USB DAC 插入`，不启动无效helper，不计重启/错误。
   - 每2.5秒温和检查是否出现DAC，出现后自动调用原`launchRootAlsaHelper()`，启动成功恢复正常监控，无需切回或重开。
   - root未授权/解包失败保持各自错误信息，不误报“等待DAC”，也不循环弹授权。
   - 有DAC时helper实际退出仍只自动重启最多2次；用尽后用“helper启动失败，请检查DAC格式或切回免root”，不再误导点击即可。
   - 重新插入后卡号/id/格式能力仍由原探测流程取得；默认非root逻辑不受影响。
4. 修正过程中一度误覆盖engineLoop原有的控制端口绑定与HTTP线程初始化，导致Xiaomi14 API无响应；已从已发布源码恢复完整server bind/discovery bind/HTTP线程启动，再验证API可用。
5. 页面显示同步简化：等待DAC时显示`实际后端：root ALSA（等待 USB DAC）`；详情显示`输出设备：未连接 USB DAC`、`目标格式：S32_LE / 48000 Hz`，不再出现hw:-1的空设备或长错误串。

## 真机验证

- 最终APK编译成功，安装到Xiaomi14（原route=alsa保留，无需用户重新切换）。
- Xiaomi14 API连续检查：
```text
version=1.0.0-apk-alsa, PID16130, route=alsa, engine=root_alsa
status=等待 USB DAC 插入
DAC='', card=-1, present=False, state=NO_USB
errors=0, helper_restarts=0, underruns=0
```
等待期间两次复查状态一致，没有翻转成“helper已退出”。截图`x14-root-waiting-no-dac.png`：浅琥珀等待状态、简化后端/详情、免root/root单选项、新图标和“设置”标签。
- 因Xiaomi14没有插入DAC，无法在本机实际验证“DAC出现自动启动成功”；代码路径与有DAC的Xiaomi6回归共用launchRootAlsaHelper。
- Xiaomi6也安装最终APK回归（原route=alsa、Link3挂接）：PID8869，engine=root_alsa，status=`root ALSA兼容：Link3，UDP/S32`，DAC=Link3，card=0，pcm_format=S32_LE，rate=48000，state=RUNNING，errors=0/restarts=0/underruns=0；等待5秒后再次检查状态不变。证明新状态机未破坏有DAC root路线。
- Xiaomi14屏幕熄灭后系统进入Dozing并冻结后台，网络API timeout；点亮时最终已确认上述健康状态。这属于系统休眠，不是root循环异常。

## 边界

- 本次没有改音频格式/网络编码。
- 没有物理把DAC从Xiaomi6换到Xiaomi14，因此“无DAC→插入后自动启动”未作真实热插拔验证；已有DAC的root启动和真实持续运行回归通过。

## 21:43 Link3插入Xiaomi14后的继续排查

- Xiaomi14已枚举`card1 [Link3] USB-Audio`；首次helper启动出现ALSA `Protocol error`，当时设备节点尚未稳定。手动force-stop/重新打开后`/dev/snd/pcmC1D0p`出现，helper启动成功（日志ALSA参数成功/Starting unicast receiver），API RUNNING。
- 改进`engineLoop`：有DAC但首次helper启动失败现在会在首次阶段最多重试5次、间隔3秒，不计为helper崩溃/不报“已退出”，重试期间显示“正在准备root ALSA输出”；root未授权仍保留授权错误。已经启动过的helper退出仍沿用最多2次重启。
- 最终retry APK安装Xiaomi14后PID24200：route=alsa，root_alsa，Link3 card1，S32_LE/48000，RUNNING/errors0/underruns0/helper_restarts0。
- 第二问题：Link3从Xiaomi6拔走后，Xiaomi6旧APK仍 advertised Link3 RUNNING；实际`/proc/asound/cards`只有内置msm8998tashasnd，没有USB-Audio。Windows发现列表因此有两台都声称Link3，故障转移会错误选择幽灵Xiaomi6。
- 修复root监控：alive探测先验证`/proc/asound/cards`仍含`USB-Audio`；DAC消失即停止旧helper、清空id/card、重置启动/重启计数，显示等待DAC，不再向发现接口广告幽灵DAC；DAC再次出现沿用自动探测启动。
- 新APK安装Xiaomi6（实际无DAC、route=alsa）：PID28804，status=等待USB DAC插入，DAC空/card-1/presentFalse/stateNO_USB/errors0/restarts0/underruns0，确认幽灵广告清除。

## 真实传输测试结果（未通过完整耐久）

- Windows后端在192.168.1.153:17865重新启动，发现两台后手动选Xiaomi14 `192.168.1.236:4011`，实际sender wire=s32/rate48000。
- 第一次WAV播放前15秒sender callbacks=0（播放端启动延迟/未注入），手机PID24200一度RUNNING/errors0/restarts0；20秒时手机变为等待DAC/NO_USB/restarts1。随后自动恢复RUNNING，但helper_restarts累计3、usb_stable_ms约4秒后再次出现。
- 第二次唤醒后播WAV：t=5s手机RUNNING/errors0/underruns0/restarts3；sender实际callbacks1263/packets4221/send_errors0/drop0/qdrop0。t=10s起Xiaomi14的4011 API timeout并持续，ADB转offline，PC ping也丢失；约数十秒后ping恢复但App控制/API仍未起来，ADB调试连接不可用。此轮无法确认是USB音频负载导致重启、硬件供电/连接问题还是系统休眠，不能宣称通过真实音频稳定性。
- 因Xiaomi14断线，Windows故障转移改target到幽灵Xiaomi6；已停止sender，最终Windows sender=false、target=192.168.1.121。幽灵广告修复APK已装Xiaomi6；但**Xiaomi14掉线前安装的是retry版本，尚未安装最后的幽灵检测版本**，需设备恢复后补装。
- 当前需要用户解锁/重新打开Xiaomi14 App并重新启用无线调试（重启后ADB mDNS端口34699不可连接）；物理上检查Link3与Xiaomi14连接/供电。恢复后才能继续做完整WAV连续播放、helper重启恢复、DAC拔插自动等待/启动回归。

## 21:53 Xiaomi14恢复后的重测

- Xiaomi14重新上线，API显示PID14912、route=alsa、Link3 card1、S32_LE/48000、RUNNING、errors0/restarts0/underruns0、usb_stable_ms约37秒；此前自动化安装/启动到重启前PID24200已自然变为14912。ADB无线调试连接仍不可用（mDNS端口34699拒绝），因此本轮无法补装最后的幽灵检测版本；当前Xiaomi14运行带首次启动重试的前一构建。
- Windows后端discover/select再次手动选Xiaomi14 .236：wire=s32/rate48000/sender=true。
- 恢复后的首个连续真实WAV测试：30秒内每5秒采样6次，手机始终RUNNING、errors0、helper_restarts0、underruns0；usb_stable_ms从53734持续增长到79409；sender callbacks209→2712、packets700→9044持续增长，send_errors0/dropped_callbacks0/queue_drops0。
- 接着进行第二个60秒耐久，每10秒采样：t+10s仍RUNNING/restarts0/errors0/underruns0，usb_stable_ms=102379ms；sender callbacks3876/packets12931/errors0。t+20s起手机4011 API timeout，之后60秒采样均timeout。停止WAV后，PC ping192.168.1.236在后续约60秒持续丢失，mDNS中Xiaomi14消失，ADB不存在。Windows sender实际最后到callbacks4505/packets15016/send_errors0/dropouts0；随后因目标掉线停止/转回Xiaomi6，已发sender/stop，最终sender=false,target192.168.1.121。
- 结论：软件音频路径恢复后连续30秒真实播放通过且累计ALSA稳定102秒；但第二个耐久约10–20秒时整机网络完全消失，不能确认是自动重启、断电关机还是系统休眠/硬件供电问题。由于连ping/mDNS都消失，不是APK状态误报或helper单独崩溃；当前无法做更长时间/拔插回归。需要用户确认手机是否因低电量/USB供电关机、给Xiaomi14充电并保持亮屏/重新启用无线调试后再测。

## 22:04 再次恢复后的耐久

- Xiaomi14在用户处理后重新可达；仍为PID14912（说明上一轮掉线未丢失该进程），route=alsa，Link3 RUNNING/errors0/restarts0/underruns0，usb_stable_ms累计约680秒；无线ADB仍未授权，无法补装最新幽灵修复版。
- 重新选择Xiaomi14 .236并播WAV。每5秒采样共12次：
  - 5–55秒共11次采样全部为RUNNING、log_errors0、underruns0；helper_restarts从首样起为1（本轮开始时由0变1，说明真实音频期间发生过一次自动重启，随后恢复并继续运行）。
  - sender回调232→5237、包777→17460持续增长，send_errors0、dropped_callbacks0、queue_drops0；最大回调间隔11.2–11.7ms；手机usb_stable_ms由701947持续增长至753201。
  - 60秒采样时API再次timeout。停止WAV并停sender后，短暂ping丢包，随后ping恢复、API返回但PID变为13457（此前14912），restarts0、stable2679ms。说明手机重新联网时App/服务进程已重新创建，可能是整机重启或进程被系统重新拉起；无法据此断言具体电源/硬件原因。
- 最终Xiaomi14新进程PID13457，route=alsa，Link3 card1，status=root ALSA兼容：Link3，UDP/S32，state=RUNNING，errors0/restarts0/underruns0。Windows sender已停止，target=192.168.1.236。无线ADB仍拒绝。
- 最新验证价值：真实音频持续55秒稳定、helper中途一次自动恢复、sender零错误零丢包；仍不能通过“超过1分钟连续耐久+拔插+最终APK部署”，需要保持亮屏/无线调试或排查USB供电/重启原因后继续。

## 22:15 用户处理后：连续120秒真实音频通过

- 用户再次处理后，Xiaomi14稳定在线：PID16031，route=alsa，engine=root_alsa，Link3 card1，S32_LE/48000/direct，RUNNING/errors0/restarts0/underruns0，usb_stable_ms累计约147秒。
- Windows重新确认target192.168.1.236，wire=s32/rate48000，真实播放WAV，每10秒采样共12次（0→120秒）。全部12次：
  - 手机始终`root ALSA兼容：Link3，UDP/S32`，RUNNING；
  - log_errors=0，helper_restarts=0，underruns=0；
  - usb_stable_ms从216831持续增长到328780（增量约112秒，与测试窗口一致）；
  - sender callbacks：t10s669 → t60s5674 → t120s11683，逐次持续增长；
  - packets：2234→18917→38954；
  - 末次samples=11,218,944，按48k立体声计算约116.9秒持续采样；
  - send_errors=0，dropped_callbacks=0，queue_drops=0，queued=0；
  - max_callback_gap一般11.4–13.2ms，80秒采样一次28.4ms但无丢包/丢回调/欠载。
- 测试后立即复查手机仍同一PID16031/RUNNING/errors0/restarts0/underruns0，usb_stable_ms=336747；Windows sender已停止，target192.168.1.236/wire=s32/rate48000/sender=false。此次2分钟连续真实音频没有再出现掉线/重启。
- 说明：先前55–60秒后掉线在用户处理手机状态后未复现；无法仅凭结果确定先前是屏幕休眠冻结、供电还是其他系统行为。当前至少120秒连续真实播放通过，软件链路无错误/欠载/丢包。
- 仍未完成：ADB mDNS存在但连接36671/TLS被拒绝，无法在Xiaomi14补装最后的幽灵DAC检测版本；Xiaomi14当前运行带初始启动重试但未含热拔幽灵检测的上一构建。热拔自动等待与重新插入已在代码实现并在Xiaomi6无DAC验证等待状态，Xiaomi14现场热拔回归仍待ADB/设备操作。先前55秒轮真实音频期间一次helper自动重启恢复的记录保留；本轮120秒restarts0。

## 22:25 用户保持在线后：连续180秒真实音频通过

- Xiaomi14保持联网在线，API预检PID16031、Link3 RUNNING/errors0/restarts0/underruns0、usb_stable_ms约1085365（远超空闲11分钟，说明保持在线期间USB链路稳定）。Windows backend保持target192.168.1.236/wire=s32/rate48000。
- 实际打开WAV，连续播放180秒，每15秒采样共12次。全部12次：
  - pid始终16031，状态始终`root ALSA兼容：Link3，UDP/S32`/RUNNING；
  - log_errors=0、underruns=0；
  - helper_restarts始终为1：测试开始前为0，首个15秒样已为1，说明本轮真实音频期间helper自动恢复过一次，此后到180秒一直保持同一PID/RUNNING；
  - usb_stable_ms从1174137增长到1340675，增量约166.5秒（采样时间差）；
  - sender callbacks：1501→3003→4505→…→18522，最后samples=17,781,120（约185秒立体声），send_errors=0/dropped_callbacks=0/queue_drops=0/queued=0；多数maxgap11.3–11.8ms，最大13.3ms。
- 测试后立即复查：Xiaomi14仍PID16031/root_alsa/Link3/RUNNING/errors0/helper_restarts1/underruns0/usb_stable_ms1346512；Windows sender已停，target192.168.1.236/wire=s32/rate48000/sender=false。
- 这是持续3分钟真实音频通过，且包含一次真实helper自动重启并继续零错误/零欠载，验证软件恢复能力。先前短时掉线在保持手机在线后未复现。
- ADB mDNS曾报33013，TCP端口扫描显示开放，但`adb connect`仍失败、设备列表无Xiaomi14；因此最终含幽灵DAC检测的APK仍未能补装到Xiaomi14。当前Xiaomi14运行上一retry构建（already contains first-start retries），最终APK已发布并已在Xiaomi6验证无DAC等待；此部署差异如实保留。

## 22:45 配对成功：最终APK补装Xiaomi14 + 真实DAC拔出验证

- 用户提供一次性配对码后，扫描发现配对端口35955和连接端口37693；`adb pair 192.168.1.236:35955`成功，随后connect成功。配对码仅在本次使用，不写入文档/发布。
- 最终APK（包含初始启动重试+物理DAC监控/幽灵广告修复）成功安装Xiaomi14。启动后PID18294，route=alsa，root_alsa，Link3 card1，S32_LE/48000/RUNNING，errors0/restarts0/underruns0。最终APK现已部署到Xiaomi14与Xiaomi6。
- 为真实音频验证保持屏幕常亮，Windows选择Xiaomi14并真实推流。前5秒：
```text
PID18294 RUNNING
errors=0/restarts=0/underruns=0
usb_stable_ms=34369
sender callbacks500 packets1663 errors0 drops0
```
- 10秒采样时手机已正确变为：
```text
status=等待 USB DAC 插入
state=NO_USB
pcm_presentFalse
pcm_id='' pcm_card=-1
errors=0/helper_restarts=0/underruns=0
```
  同一PID18294未退出，之后多次复查仍等待DAC、无幽灵广告。
- Xiaomi14内核dmesg明确记录在uptime约442.255秒发生真实硬件事件：
```text
usb 1-1: USB disconnect, device number 2
snd_pcm_recover: No such device
LINK3_ALSA_ERROR ... write_ret=-19 errno No such device
```
  此前启动时dmesg有`Product: Link3, Manufacturer: xDuoo`枚举。之后至少数十秒未自动重枚举；`/proc/asound/cards`仅剩内置卡，Link3物理USB已消失。说明这次不是软件误报，最终APK的实际物理DAC检测成功阻止了幽灵RUNNING状态；硬件连接在真实播放后约5秒再次断开，软件无法在设备未连接时继续出声。
- 截图`x14-final-waiting-after-usb-disconnect.png`：Xiaomi14在真实USB disconnect后显示等待（非helper崩溃）。Windows sender已停止target192.168.1.236/wire=s32/rate48000。
- 当前需要重新插稳Link3（可换线/供电口）测试自动重连；最终APK会每2.5秒检查DAC出现并自动launch，无需重开。此前180秒连续真实音频通过是最终APK的前一构建；最终APK已完成部署、正常启动、5秒真实音频以及真实断连后的状态清理，完整180秒复测因物理断开待重插继续。

# 合并路线原型：APK统一控制面 + 可选root ALSA helper

日期：2026-12-22 16:22–16:32，Xiaomi14 Android17 + Link3 + CMCC-free-5G（原型验证机；Xiaomi6 ADB在线不稳定，尚未安装到小米6+BTR5复测）。

## 已实现

- APK新增路线按钮：默认“免root AudioTrack/Opus”；可切“root ALSA兼容模式（需root）”，并可切回。
- root ALSA模式下，APK仍独占/负责 HTTP4011、UDP4012发现与UI；停止旧root agent控制服务，仅复用其本地 `link3-receiver` + musl/libasound 作为UDP4010 S32数据面helper。
- APK通过`su -c`在本机检测`/proc/asound/cards`中USB-Audio卡，启动 `link3-receiver -u -p 4010 -o alsa -d hw:N,0 -t 200 -v`；状态回报`version=1.0.0-apk-alsa, engine_mode=root_alsa, backend=alsa, output_mode=direct, wire_format=s32, root_required=true`。
- 切回AudioTrack时停止helper、释放UDP/ALSA输出，重新绑定TCP4013并用Opus/FLOAT/PCM解码。
- Windows健康线程现不只处理离线：在线时也读取APK backend/output_mode，通过PreferredWire发现路线切换，自动重写wire_format并StopSender/StartSender。

## 实测1：APK控制root ALSA成功

在Xiaomi14授权APK root后，通过`am start-foreground-service ... START_ALSA`触发（正式入口为UI按钮）：

```text
version=1.0.0-apk-alsa
receiver_pid=24420
engine_mode=root_alsa
backend=alsa
output_mode=direct
output_device=hw:1,0 (root ALSA helper)
pcm_id=Link3
pcm_state=RUNNING
wire_format=s32
root_required=true
supported_wire_formats=[s32]
```

Windows `/api/phone/output backend=alsa`后自动wire=s32，sender日志确认 `32 bit PCM / 48kHz / UDP payload1152 bytes`，实际播放约12秒真实drift WAV；sender `send_errors0、queue_drops0、max_callback_gap约11–16ms`。APK控制API一直回答`1.0.0-apk-alsa`，不是旧agent的控制面。

## 实测2：在线切回AudioTrack，Windows自动切回Opus

从已运行的root ALSA模式切回：

```text
APK：version=1.0.0-apk, engine_mode=audiotrack, backend=android, status=正在接收 · OPUS/48kHz, DAC=Link3
Windows server.log：检测到接收端输出路线变化，自动重协商格式为 opus。
Windows sender：Scream stream 48000Hz OPUS128kbps，queue0，回调约11.5ms
```

再切到root ALSA时Windows也能自动把opus改为s32并重启sender；之后恢复AudioTrack模式再次自动回到opus。双向协商逻辑已验证。

## 当前未解决/边界

- 第一次root ALSA启动及真实音频通过；快速切回AudioTrack再第二次切root ALSA时，Windows已切s32，但APK状态为`1.0.0-apk-alsa / NO_USB`，root helper未保持运行。需给APK加helper启动重试/root授权状态可见/清旧pid回退；目前不能把多次来回切换标为稳定。
- 此原型只验证Xiaomi14+Link3。Xiaomi6+BTR5的ADB mDNS/直连不稳定，APK未能安装到小米6，故合并路线在真实旧机的ALSA切换尚未验证。
- root ALSA helper是旧UDP/S32路线，无Opus/FEC/PLC、无APK同等拔插/焦点处理；只应作为明确标注root依赖的兼容后端，不替代默认免root主路线。
- APK root授权需要用户明确同意；本机为测试已授权。生产需最小权限说明和退出root模式清理helper。
- 旧root模块的独立控制面应后续退役/禁用；当前APK root模式会pkill旧`link3-agent/link3-receiver`后接管，不应两台控制面并行。

## 后续修复：快速重复切换不再卡住（2026-12-22续测）

- 根因：AudioTrack引擎阻塞在无超时的`ServerSocket.accept()`，切换时旧线程不能及时退出；旧线程与新引擎共享`running/fields`，可能把新引擎状态覆盖或令主线程等待。
- 修复：TCP音频监听加入300ms `SoTimeout`，空闲时循环检查running，可及时退出；增加engineGeneration，旧线程finally不得清理新引擎字段；stopEngineOnly最多等待12秒并仅在旧线程确认退出后启动新模式。
- Xiaomi14+Link3连续快速切换（约3秒间隔）：
  `START_ALSA → RUNNING/hw1,0 → START → audiotrack WAITING → START_ALSA → RUNNING → START → WAITING → START_ALSA → RUNNING`，5次全部成功，不再出现切换后API超时或helper未启动。
- 反复切换压力期间错误计数出现异常增长（115299），说明切换边界仍有大量被统计的异常/重连噪声；这些不是稳定播放中欠载。最终force-stop重新冷启动APK后回归默认AudioTrack、errors=0、PID30777、DAC Link3、等待发送端。
- 因此“快速重复root/AT切换可成功恢复输出”已验证；错误计数清理/统计归类仍是待优化项。

## 真实旧机成功：Xiaomi6 + FiiO BTR5（2026-12-22 16:44–16:50）

- Xiaomi6地址192.168.137.18（当前DHCP），ADB 192.168.137.18:41468；新APK安装后默认AudioTrack因旧root控制面占端口无法启动（预期）。
- 通过APK UI滚动后点击“启用 root ALSA 兼容模式（需root）”，Magisk授权 `com.lanaudio.receiver` 超级用户。
- 首次启动失败根因：旧musl ALSA receiver在`ps`中comm显示为`ld-musl-aarch64.so.1`，仅`pkill link3-receiver`没有杀死它，旧进程仍占BTR5；新helper打开失败/退出。修复：`pkill -9 -f link3-receiver`并匹配`ld-musl-aarch64.so.1`，同时停止旧agent；重新构建安装后APK成功接管。
- Xiaomi6 APK实际状态：
```text
version=1.0.0-apk-alsa
engine_mode=root_alsa
backend=alsa
output_mode=direct
output_device=hw:0,0 (root ALSA helper)
pcm_id=BTR5
pcm_state=RUNNING
wire_format=s32
root_required=true
```
- Windows目标切到192.168.137.18:4011，wire=s32；sender日志 `48000Hz 32bit PCM stereo / UDP1152 bytes`，UDP packets333/s量级、send_errors0、queue_drops0、max_callback_gap约11.4ms。
- 真实音频12秒：APK PID17828、engine=root_alsa、state=RUNNING、DAC=BTR5、errors0；Windows sender仍运行稳定。随后停止sender，APK保留rootALSA模式和BTR5。
- 这验证了统一APK作为唯一控制面在真实root旧机Xiaomi6+BTR5上启动可选ALSA数据面；默认rootless AudioTrack在该机的限制、ALSA旧helper无Opus/事件能力等边界仍存在。重复来回切换仅Xiaomi14验证，Xiaomi6刚完成首次rootALSA启动，未做多轮切换。

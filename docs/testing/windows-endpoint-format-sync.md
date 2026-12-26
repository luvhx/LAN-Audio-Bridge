# Windows采集格式自动同步实际端点，移除高规格匹配

日期：2026-12-26 17:18–17:28。

## 移除“高规格匹配”

- 删除Windows统一页右侧“发送端高规格匹配 / 匹配采集规格”面板及按钮。
- 删除NativeDashboard中相关字段、事件、状态更新和`ToggleHighRate()`；旧隐藏卡片里的残留高规格按钮也一并移除，不再有UAC匹配入口。
- 后端删除`/api/windows/high-rate`路由、`WindowsHighRate()`与`SetEndpointElevated()`管理员权限修改端点逻辑；请求旧接口现在返回404。
- 删除已无意义的固定`transport_sample_rate`配置输出、保存、Phone协商更新与RawTuningDiff字段；旧INI中遗留键被忽略，不再影响发送。
- 清除旧高规格功能留下的`endpoint-original.txt`备份；没有自动修改当前系统端点格式。

## 自动同步声卡当前实际格式

- `run-sender.ps1`始终向发送器传`--sample-rate 0`，即非Opus模式采用所选声卡当前WASAPI MixFormat的实际采样率，不再按手机旧PCM/FLOAT采样率或固定48k强制转换。发送器仍保留手动`--sample-rate`诊断参数。
- 发送器启动时读取所选端点的实际MixFormat；例如实际192000Hz/32-bit float/2声道时，非Opus传输采样率直接为192000Hz，日志不出现`resample=192000->48000`。
- 后端`EndpointInfo`不再硬编码查询CABLE Input，而是查询当前`CaptureDevice`，实时返回`endpointRate/endpointBits/endpointChannels`；状态新增`transportFollowsEndpoint=true`。页面状态显示实际端点Hz。
- Opus协议仍固定48k。为兼容声卡实际为44.1/48标准倍数的其它速率，发送器现在可把WASAPI实际捕获流线性重采样到48k后编码，而不再直接因端点不是48k报错退出；非Opus默认不重采样。
- 仅为诊断保留显式CLI rate override；正常Windows UI/启动脚本不设置该值。

## 实测（本机）

1. 通过`LanAudioEndpoint.exe get`查询当前所选CABLE Input：
```text
device=CABLE Input (VB-Audio Virtual Cable)
rate=192000
mix_rate=192000
mix_bits=32
mix_channels=2
```
- 新后端`/api/state`：`endpointRate=192000, endpointBits=32, endpointChannels=2, transportFollowsEndpoint=true`，状态卡显示“端点 192000 Hz”。
- 通过`/api/sender/start`启动后，实际进程参数末尾为`--sample-rate 0`；日志：
```text
Capture device: CABLE Input (VB-Audio Virtual Cable)
Input format: 192000 Hz, 32 bit float, 2 ch
Scream stream: 192000 Hz, 32 bit PCM, stereo; ...
```
没有重采样，证明自动跟随实际192k，而不是旧的固定48k。测试后已停止sender。
2. 物理声卡Realtek直接启动测试（输出到本机回环测试端口，不发手机）：
```text
Capture device: 扬声器 (Realtek(R) Audio)
Input format: 192000 Hz, 32 bit float, 2 ch
Scream stream: 192000 Hz, 32 bit PCM, stereo; destination 127.0.0.1:49999; buffer=20 ms
Sender started (loopback capture).
```
同样直接同步实际192k，没有管理员授权或端点修改；测试进程已停止。

## 边界

- “同步实际格式”是启动时读取WASAPI共享MixFormat，不是独占驱动的Bit-perfect直通。当前发送器仍要求MixFormat为32-bit float、双声道、标准44.1/48整数倍速率；不支持的设备格式仍会报错。
- 如果Windows/声卡在运行中改变默认格式，需要“保存并应用”或停止再开始发送让采集器重启读取；目前不热切换活动采集流。
- 当前未改Android、缓冲挡位或网络协议；wire format/位深仍由手机偏好决定，变化的只是非Opus的采样率来源。
- 当前本机后端PID20464运行在17865；capture=CABLE Input，实际192000Hz，sender=false。物理Realtek和CABLE均实际192k（来自先前端点设置，本轮没有写入端点）。

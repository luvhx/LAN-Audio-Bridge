# App显式传输参数：编码、Opus码率/复杂度/VBR/FEC/丢包提示、接收缓冲

日期：2026-12-22 22:10–22:25。

## 去除预设后的显式参数UI

Android App“②传输参数”直接提供Spinners，不再有profile按钮：
- 发送编码：Opus / PCM16 / FLOAT32；
- Opus码率：16/24/32/48/64/80/96/112/128/160/192/224/256kbps；
- Opus复杂度：0..10逐档；
- Opus码率模式：CBR / VBR；
- Opus in-band FEC：关/开；
- Opus丢包提示：0/1/2/3/5/10/15/20/30/50%；
- 接收缓冲目标：200/300/500/800/1000ms。
每项更改立即写SharedPreferences、reload加载并重载当前接收后端。旧transport_profile字段完全忽略。

默认：Opus128/CBR/complexity6/FEC on/loss10%/rx200ms；固定48kHz/2声道。

## ReceiverService

`loadPreferences`直接解析：
```text
wire_format, opus_bitrate_kbps, opus_complexity, opus_vbr, opus_fec,
opus_loss_percent, receiver_latency_ms
```
带合法范围校验；目标latency clamp200..1000。APK状态新增：
```text
preferred_wire_format
preferred_opus_bitrate_kbps
preferred_opus_complexity
preferred_opus_vbr
preferred_opus_fec
preferred_opus_loss_percent
preferred_receiver_latency_ms
```
同时仍报告当前实际`wire_format`和后端`supported_wire_formats`。root ALSA只能s32，Windows ResolveWire回退。

## Sender

Sender新增CLI：
```text
--opus-complexity 0..10
--opus-vbr 0|1
--opus-fec 0|1
--opus-loss-percent 0..100
```
连同原--opus-bitrate16..256；Concentus对应Bitrate/Complexity/UseVBR/UseInbandFEC/PacketLossPercent。日志包含实际值。

run-sender读取config相应键并传参；Windows Settings/state保存读取：
```text
opusBitrateKbps, opusComplexity, opusVbr, opusFec, opusLossPercent
```

## Windows协商

Windows SaveWindows/健康轮询读取手机App声明的wire和所有Opus参数；合法才采用，在线变化自动保存并重启sender。Windows CaptureBufferMs仍不受手机影响（Windows本地手动设置）。

## 验证

直接运行新版sender：
```text
--opus-bitrate 96 --opus-complexity 9 --opus-vbr 1 --opus-fec 0 --opus-loss-percent 20

Input format: 48000 Hz, 32 bit float, 2 ch
Scream stream: 48000 Hz, OPUS 96 kbps stereo VBR, complexity=9, FEC=off, loss=20%; destination 127.0.0.1:5002; buffer=20 ms
TCP reliable Opus frames: 960 frames / 20 ms per encoded packet
```
真实编码器初始化通过；测试无接收TCP故随后正常连接失败，测试进程已结束。

新版APK编译/安装成功；后台启动ReceiverService后实际状态：
```text
wirePref=opus, rate=128, complexity=6, vbr=false, fec=true, loss=10, rxPref=200
```
证明新解析默认字段可用。因手机当前被用户其他前台活动占用，本轮未在UI中逐项点击所有Spinner；代码/资源编译通过，后续可在空闲时逐项真机回归。

## 边界

- 采样率当前固定48k、2ch；没有44.1/96/192k选择。
- Opus参数只对Opus编码生效；PCM16/FLOAT32忽略码率/复杂度/VBR/FEC/loss。
- 仅验证了全套非默认参数的实际发送器启动；未做完整听感/丢包/CPU/电量矩阵。

## 后续真机UI/端到端补充（22:36–22:42）

- 新版APK实际启动发现Spinner初始化回调会误写`wire_format=float32`（默认应Opus）。已加`initializingParameters` guard：UI创建/初始setSelection阶段忽略onItemSelected，800ms后允许用户操作。安装修复版、恢复偏好为Opus后从Activities启动，API确认`wirePref=opus`保持，不再被初始回调覆盖。
- 通过手机App私有SharedPreferences注入非默认测试值并重启动实际Activity：`wire=opus,bitrate96,complexity9,VBR=true,FEC=false,loss20%,receiverLatency500ms`。API实际读取完全一致，证明guard允许合法已保存值且UI解析路径正确。
- Windows `/api/windows/save`故意提交冲突值`FLOAT32/256kbps/complexity1/CBR/FEC on/loss5%/captureBuffer33ms`。手机App能力与显式参数胜过桌面编码请求，Windows实际保存：
```text
wire=opus, bitrate=96, complexity=9, VBR=true, FEC=false, loss=20%
captureBufferMs=33（Windows本地值，未被手机覆盖）
receiverLatencyMs发送端旧字段=200（不影响手机app接收500）
```
- 实际sender日志：
```text
Input format: 48000 Hz, 32 bit float, 2 ch
Scream stream: 48000 Hz, OPUS 96 kbps stereo VBR, complexity=9, FEC=off, loss=20%; destination 192.168.12.52:4013; buffer=33 ms
```
手机APK处于audiotrack等待无DAC状态，因此只验证编码器实际初始化/参数传递，无声卡真实音频长测。
- 测试后已恢复App原偏好：Opus128/CBR/complexity6/FEC on/loss10%/rx200/route alsa；Windows恢复capture20、bitrate128等默认并停止sender。APK当前未运行（测试结束force-stop）；Windows final wire=opus/cap20/bitrate128/sender=false。
- 本轮未保留/发布带用户其他前台窗口的截图；UI验证通过实际Activity、API和设置注入完成。

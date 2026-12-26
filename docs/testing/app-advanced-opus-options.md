# App参数自定义增强：Opus应用模式、信号类型、最大带宽、DTX、受限VBR

日期：2026-12-23 19:43–19:50。

## App新增高级选项

在“②传输参数”既有编码/码率/复杂度/VBR/FEC/loss/接收缓冲基础上新增：
- Opus应用模式：AUDIO（默认）/ VOIP / RESTRICTED_LOWDELAY；
- Opus信号类型：AUTO（默认）/ VOICE / MUSIC；
- Opus最大带宽：FULLBAND20k（默认）/ SUPERWIDEBAND12k / WIDEBAND8k / MEDIUMBAND6k / NARROWBAND4k / AUTO；
- Opus DTX静音节能：关闭默认/开启（需VBR）；
- 受限VBR（CVBR）：关闭默认/开启（需VBR）。

每项独立保存到SharedPreferences并实时reload；仍无打包预设。高级项是给用户的调音开关，界面说明并非越高越好，默认AUDIO/AUTO/FULLBAND兼容通用场景。

## Receiver状态

新增：
```text
preferred_opus_application
preferred_opus_signal
preferred_opus_bandwidth
preferred_opus_dtx
preferred_opus_constrained_vbr
```
与已有preferred wire/bitrate/complexity/vbr/fec/loss/latency一起报告；实际wire/backend/supported能力仍独立。root ALSA继续回退s32并忽略Opus选项。

## Sender

新增CLI：
```text
--opus-application audio|voip|lowdelay
--opus-signal auto|voice|music
--opus-bandwidth auto|narrowband|mediumband|wideband|superwideband|fullband
--opus-dtx 0|1
--opus-constrained-vbr 0|1
```
传入Concentus：
```text
new OpusEncoder(..., application)
SignalType, MaxBandwidth, UseDTX, UseConstrainedVBR
```
DTX/CVBR只有VBR开启才实际启用，否则强制关闭并在日志报告实际值，避免CBR矛盾组合。

run-sender.ps1读取Windows config并传入；Windows Settings保存/读取这些值，SaveWindows和健康线程按手机App状态更新并重启发送器。

## 验证

新版发送器CLI实测：
```text
--opus-bitrate 48 --opus-complexity 5 --opus-vbr 1 --opus-fec 1 --opus-loss-percent 15
--opus-application voip --opus-signal voice --opus-bandwidth wideband --opus-dtx 1 --opus-constrained-vbr 1
```
实际日志：
```text
Input format: 48000 Hz, 32 bit float, 2 ch
Scream stream: 48000 Hz, OPUS 48 kbps stereo VBR, complexity=5, FEC=on, loss=15%,
app=voip, signal=voice, maxBandwidth=wideband, DTX=on, constrainedVBR=on;
destination 127.0.0.1:5002; buffer=20 ms
```
证明进入Concentus初始化路径。无测试TCP接收，随后连接失败是预期；测试进程结束。

APK与Windows后端编译成功并已部署Windows；过夜后ADB/手机均离线，因此本轮未完成新版APK真机安装/点击/端到端参数读取；不能声称这些新高级项真机通过。已有显式参数端到端证据属于上一版。

## 边界

- 没有暴露ForceChannels（可能改变Opus输出声道与APK立体声解码假设）、PredictionDisabled/LSBDepth等低层编码器旋钮；这些是高风险管理/专业选项，不适合作为普通自定义项。
- 未支持帧长10/40/60ms、采样率切换、多声道。DTX的行为需长时间静音/恢复聆听测试。
- 新高级项音质/带宽/CPU影响未系统测；建议默认AUDIO/AUTO/FULLBAND/CBR/FEC。

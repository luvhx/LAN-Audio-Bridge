# 其它输出模式的150ms缓冲实测（Xiaomi6 + Link3）

日期：2026-12-25 23:55–2026-12-26 00:08。

## 范围

上一轮只扫了root ALSA默认direct模式。本轮先把Xiaomi6更新为当前最终APK，再尝试其它路线/输出模式：

1. 免root AudioTrack路线：在Xiaomi6上不可用，无法进入编码/缓冲测试。
2. root ALSA的插件输出模式：测试了支持的S32_LE高采样率/44.1k模式，以及其它ALSA输出格式的启动情况。

本轮没有修改产品代码或默认缓冲；所有结果仍是benchmark helper临时`-t`值。测试条件为Xiaomi6 192.168.1.121、Link3、Windows wire=s32/48k、capture_buffer_ms=20，欠载以helper日志真实ALSA事件为准。

## 1. 免root AudioTrack：Xiaomi6不可测

- 更新到最终APK（version=1.0.0-apk-alsa）并打开App，点击“免 root / AudioTrack”。
- API确认已切到`route=audiotrack`、`backend=android`、`engine=audiotrack`。
- Xiaomi6状态持续为：
```text
status=等待 USB DAC 插入
DAC=未检测到 USB DAC
present=false
pcm_state=NO_USB
```
- 即手机系统HAL没有向App枚举出USB DAC，AudioTrack轨道没有进入工作状态。因此Opus/PCM8/16/24/32/FLOAT16/32/64等免root编码模式在这台Xiaomi6上没有真实输出可测，不能给出这些模式的缓冲下探结论。
- 测试后已点击root路线恢复`route=alsa`。若要测非root编码模式的最低缓冲，需要把Link3接到能让Xiaomi14 AudioTrack枚举DAC的设备（如Xiaomi14）后另测。

## 2. root ALSA插件模式：150ms短耐久通过

从默认S32_LE/48000/direct切换到`lanforce` plug，Windows仍发S32/48k；只改变手机ALSA输出，不改变网络编码。均用150ms目标：

| 输出模式 | ALSA插件/真实输出参数 | 真实WAV时长 | helper日志underrun | Windows错误/丢包 | 结果 |
|---|---|---:|---:|---|---|
|S32_LE / 48000 direct（基线）|hw buffer7200帧=150ms，period1800帧=37.5ms|两轮各180秒，共360秒|0|send_errors0/drop0/qdrop0|通过|
|S32_LE / 44100 plug|Rate conversion PCM(44100,S32_LE)；slave hw buffer6616帧≈150ms|60秒|0|send_errors0/drop0/qdrop0|60秒短测通过|
|S32_LE / 96000 plug|Rate conversion PCM(96000,S32_LE)；slave hw buffer14402帧≈150ms，period3600帧=37.5ms|60秒|0|send_errors0/drop0/qdrop0|60秒短测通过|
|S32_LE / 192000 plug|Rate conversion PCM(192000,S32_LE)；slave hw buffer28804帧≈150ms，period7200帧=37.5ms|60秒|0|send_errors0/drop0/qdrop0|60秒短测通过|

- 三种插件模式均显示真实WAV发送callbacks递增；例如192k轮callbacks16516→21521、packets55060→71747，逐10秒采样持续递增，helper日志underun0，send_errors0/drop0。
- 插件模式下实际硬件速率分别为44.1/96/192k，但网络输入/插件入口仍是48k；属于软件plug重采样输出，不是bit-perfect直通。
- 三种插件轮的`helper_restarts`保持1不变：该1来自紧接其前故意探测不支持的S16_LE失败，不是这三轮发生退出。之后192k测试结束后探其它格式曾使监控达到重启上限；最后force-stop/重开恢复干净。
- 44.1/96/192k各只做了60秒短耐久，不能等同默认direct的360秒结论；目前证据是“150ms下短测通过”，未进一步求每种模式各自更低极限。

## 3. 其它ALSA输出格式：未能启动

在150ms下探测`S16_LE`、`S24_LE`、`FLOAT_LE`、`FLOAT64_LE`、`U8`的lanforce plug启动：

- S16_LE分别以150ms和200ms尝试，都在音频开始前helper退出，App监控重启回默认S32/hw，未进入稳定性测试。
- S24_LE、FLOAT_LE、FLOAT64_LE、U8的临时helper都在启动后3秒内退出，helper.pid对应进程不存在；最后U8保留的日志为：
```text
ALSA lib pcm_params.c:... Slave PCM not usable
ALSA lib pcm.c:... Broken configuration for PLAYBACK: no configurations available
snd_pcm_set_params: Invalid argument
```
- 因而本机上这些理论格式无法进入真实输出，未测其缓冲；不能把App理论下拉选项当作可用模式。可用输出仍为S32_LE及已验证的direct/plug采样率组合。

## 当前恢复状态

- Xiaomi6已安装最新清理版APK，删除手机端临时基准脚本及`alsa-selected.conf`。
- force-stop后重新打开App，恢复生产默认：PID22997，route=alsa，root_alsa，S32_LE/48000/direct，helper PID23073，参数`-t 200`，Link3 RUNNING，errors0/restarts0。
- Windows sender已停止，target192.168.1.121，wire=s32，captureBufferMs20。
- 系统临时stayon恢复false；应用设置中的保持亮屏属于用户偏好未改。
- 工作区`.tools/retune_root_latency.sh`扩展为可选format/rate的benchmark工具，不进入APK/发布包。

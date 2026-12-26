# 参数体系扩展：精简Opus UI，PCM/FLOAT位深与采样率，ALSA输出位深/采样率

日期：2026-12-25 13:40–13:55。

## 手机App界面

- Opus配置精简：App不再显示应用模式、信号类型、最大带宽、DTX、CVBR。基础保留码率、复杂度、CBR/VBR、FEC、丢包提示。隐藏高级项固定为安全默认AUDIO/AUTO/FULLBAND/CBR/FEC-on/loss10%。
- 编码按钮改为Opus / PCM / FLOAT；选择PCM只显示PCM配置，选择FLOAT只显示FLOAT配置。
- PCM新增“位深”：16/24/32-bit；新增“采样率”：44.1/48/96/192kHz。保留增益、TPDF（仅16-bit有效）。
- FLOAT新增“位深”：32/64-bit；新增采样率同样四档。保留增益、hard/soft/none超幅处理。
- 选择/实际处于root ALSA时隐藏编码按钮，显示“ALSA输出配置”：位深16(S16_LE)/24(S24_LE)/32(S32_LE)，采样率44.1/48/96/192kHz。默认仍是S32_LE/48k原来的直接hw路径，不改变已验证行为；只有非默认选择才生成ALSA plug配置并尝试软件转换。
- 摘要随当前配置变化：PCM32·44100Hz、FLOAT64·96000Hz等；ALSA路线摘要显示输出格式/采样率。底部接收缓冲目标仍通用。

## 新线格式

| 编码 | bits | payload字节 | 每包帧数 | 说明 |
|---|---:|---:|---:|---|
| PCM16 |16|576|144|原格式|
| PCM24（新增）|36|864|144|3字节小端有符号24-bit|
| PCM32（新增）|32|1152|144|4字节小端有符号32-bit，仅APK/TCP PCM32用此名；root ALSA仍用s32/UDP|
| FLOAT32 |33|1152|144|原格式|
| FLOAT64（新增）|35|1152|72|8字节IEEE754小端double，APK接收后转float给AudioTrack|

bits24未采用（预留给其他），PCM24自定义标记36，FLOAT64标记35；APK解码支持全部列出。

## 采样率转换

- Windows采集声卡/缓冲仍由Windows自己设置，手机不修改端点采样率。
- 发送器新增`--sample-rate`支持44.1/48/96/192k。PCM/FLOAT若目标率≠采集端点率，在发送器里做流式线性插值；Opus固定48k要求采集端点48k。
- 上采样不增加源细节；此线性算法下采样可能混叠，是实验/扩展能力，不应声称HiFi透明。默认48k保持原路径。
- Windows后端Settings/state新增`transportSampleRate`，`ApplyPhoneTransport`根据手机实际选定wire取preferred_pcm_sample_rate/preferred_float_sample_rate，其他wire固定48k。OPUS advanced defaults也由手机状态同步。
- Windows wire allowlist已扩展pcm24/pcm32/float64。

## 验证

1. 发送器CLI启动+实际TCP收包（本机127.0.0.1 Python sink +真实drift WAV播放）：
   - PCM24/44100：`24 bit PCM, rawGain=-1.5dB, resample=48000->44100Hz(linear)`；实际sink收到2238包，全部bits36/864字节，共1933632字节；sender callbacks318、packets1512、send_errors0、dropped_callbacks0、queue_drops0。
   - FLOAT64/44100：`64 bit FLOAT ... clipping=hard,resample...`；sink收到3878包，全部bits35/1152字节，共4467456字节；sender callbacks502、packets3082、send_errors0、dropped_callbacks0、queue_drops0。
   - PCM32/96000 CLI启动日志：`96000 Hz,32 bit PCM,rawGain=-1.5dB,resample=48000->96000Hz(linear)`，payload144帧/1152字节，1.5ms/包。
2. Windows后端保存`wire=pcm24,transportSampleRate=44100,rawGainTenths=-15`后，实际sender日志出现对应44100Hz/PCM24/864字节/包，证明后端allowlist、配置与run-sender参数生效。
3. 测试后Windows恢复wire=opus/transport48000/rawGain0/senderfalse。
4. APK/sender/backend均编译成功。

## 未完成真机验证/风险

- 本轮期间网络从CMCC切换为JiYunLai_2L（PC192.168.123.112），ADB无设备，仅旧root模块BTR5 API在线。最新APK未安装到手机；APK新增bits32/35/36解码、位深/采样率Spinner和ALSA plug配置均未真机回归。
- ALSA S16_LE/S24_LE及非48k通过plug软件转换路径未经DAC实际启动验证，可能受驱动/硬件限制；默认S32/48仍沿用原hw直连代码。
- Android AudioTrack对44.1/96/192k float输出取决于HAL/硬件，可能内部重采样；未实际测试。
- 线性重采样仅基础算法，不能保证高码率音质；FLOAT64和PCM24/32会增大网络流量。
- Opus高级后端字段保留，手机固定发默认，不再提供UI调整。

## 14:15之后：Xiaomi6重新上线后的真机安装/诊断

- 网络JiYunLai_2L，PC192.168.123.112；Xiaomi6 `192.168.123.113:4011`，无线ADB端口40217。最新APK(595a652构建)成功`install -r`并启动，新UI截图`mi6-latest-ui-alsa-panel.png`确认显示ALSA输出位深/采样率下拉。
- 当前BTR5的`/proc/asound/card1/stream0`报告原生仅S32_LE可用速率集（S16_LE altset列出但Rates空），状态Stop。
- 首次用默认S32/48启动后helper退出：`snd_pcm_set_params: I/O error`；之后Windows实际选Xiaomi6并持续发S32、播放drift WAV，多次重开APK仍同样退出。为排除新版回归，临时安装Git历史中上一版APK(595a652^)，在当前硬件状态也出现相同helper失败（但旧的偏好读取也显示44100，A/B结果仅说明当前BTR5状态异常，不能完全替代独立旧包复现）。已恢复最新APK并清除非默认alsa_bits/rate，route=alsa默认。
- 尝试新ALSA可选配置（真实触摸面板可见，私有偏好注入后重启）：
  - `S16_LE/44100`：生成lanforce plug配置被ALSA加载，但报`Slave PCM not usable / Broken configuration no configurations available`，helper退出。BTR5不支持硬件S16 slave，预期不可用。
  - `S32_LE/44100`：同样helper退出，`Unable to set hw params: I/O error`，未能验证非48k成功。当前连默认都失败，无法把失败归因于采样率转换本身。
- 结论：ALSA可选项代码/面板已存在，但**真机未通过，不应声称可用**。默认在当前BTR5出现硬件/驱动层失败，需要重新插拔DAC/恢复USB或重启后再试；本轮已停止Windows sender，保留最新APK、route=alsa、alsa_bits32/rate48000，helper状态退出。
- PCM24/32、FLOAT64与采样率的新APK解码仍未在这台root-only Xiaomi6上验证；Windows/发送器实际编码、收包已通过。

## 14:42重试：硬件恢复后ALSA可选格式/速率实测通过

- 重新启用调试后，重新启动最新APK并播放drift WAV，BTR5恢复：默认`S32_LE/48000` `root ALSA兼容 · BTR5 · UDP/S32`，PID18917，RUNNING。连续15秒采样均RUNNING、errors0、restarts0、underruns0。
- 由此前一晚的`I/O error`属于BTR5/USB异常状态，硬件恢复后消失；此前失败结论已被以下成功结果取代。
- 重测非默认ALSA插件：
  - `S32_LE / 44100Hz`：RUNNING，mode=compat_plug，errors0/restarts0/underruns0；helper日志`exact rate44100`、`Switched format to sample rate48000,sample size32,2 channels`（网络输入仍S3248k，插件重采样/格式转换）。
  - `S16_LE / 44100Hz`：RUNNING，mode=compat_plug，errors0。
  - `S24_LE / 96000Hz`：失败`Slave PCM not usable/no configurations available`，BTR5不支持S24。因此最终版App移除S24选项，只保留实测可用的S16_LE和S32_LE；旧保存的24自动回退S32。
  - `S16_LE / 96000Hz`：RUNNING，errors0。安装最终APK后再次验证仍RUNNING，PID21719，errors0/restarts0/underruns0。
- 最终APK为最新UI+ALSA16/32选项。实际流期间Windows sender持续回调（退出前共6673次、6,412,992 samples、22,267 packets），send_errors0、dropped_callbacks0、queue_drops0；手机状态持续RUNNING/errors0/underruns0。未做主观听感或测量软件重采样/转换后的失真，只确认可开流、持续运行且无报告错误。
- 测试后最终恢复默认S32/48000直连：PID22224，mode=direct，state=RUNNING，bits32/rate48000，errors0/underruns0。Windows sender已停，target仍Xiaomi6，wire=s32/rate48000。
- 注意：上述是ALSA **输出**插件的软件转换，Windows→helper网络仍S32/48k。PCM/FLOAT新位深/采样率APK解码仍需AudioTrack DAC设备验证，未由本次ALSA测试覆盖。

## 15:02 更换Link3 DAC后的重测

- 系统ALSA卡：`/proc/asound/Link3 -> card0`；能力 `xDuoo Link3` 仅提供S32_LE（多个altset），原生速率包含44.1/48/96/192k及以上。APK重启后正确显示`Link3 · S32_LE/48000/direct/RUNNING`。
- 默认S32_LE/48k直连：Windows持续发送真实drift WAV15秒，三次采样均RUNNING/errors0/restarts0/underruns0；sender回调持续增长、send_errors0/dropped_callbacks0/queue_drops0。
- S32_LE插件输出：
  - 44.1k：RUNNING/errors0/underruns0；
  - 96k：实际播放时PID10095持续RUNNING，sender callbacks113→1132→1643、packets380→3777→5480、send_errors0/dropouts0，手机underruns0；
  - 192k：实际播放时PID11135持续RUNNING，sender callbacks1908→2421、packets6364→8074、send_errors0/dropouts0，手机underruns0。
- S16_LE/48000：Link3不具备S16 altset，helper退出/无可用配置，属于DAC硬件不支持。
- 据实测改进：APK在启动root helper前读取该DAC的`/proc/asound/cardN/stream0`，记录`dac_supports_s16`。Link3只显示`32-bit（S32_LE，当前DAC原生支持）`，不再让用户误选S16；BTR5具备S16 altset时仍显示16/32。旧Link3若存16偏好会自动回退32；UI在能力探测变化后会刷新。
- 安装最终capability-aware APK到Xiaomi6：`dac_supports_s16=false`，S32192k插件仍RUNNING/errors0/underruns0；截图`mi6-link3-alsa-capabilities.png`确认只显示S32位深、采样率192k和插件转换摘要。
- 测试后恢复最终默认：PID12885，Link3，S32_LE/48000，direct，RUNNING，errors0/underruns0/restarts0；Windows sender已停止，wire=s32/rate48000。
- 新的APK运行结果：Link3上ALSA插件输出S32/44.1、96、192均可开流/运行；16/24不是Link3硬件支持格式。未做主观听感测量。PCM/FLOAT原始流新位深/采样率仍需AudioTrack DAC验证。

## 15:29–15:35 全组合矩阵验证（Xiaomi6 + Link3）

### ALSA：当前Link3实际可选的4个组合全部通过（手机→真实Link3）

Link3只原生支持S32_LE，最终App按能力只提供32-bit。每个采样率都重启APK/helper，Windows持续发送真实drift WAV，约8秒期间观察sender回调和手机状态：

| ALSA位深 | 采样率 | sender回调变化 | 手机状态 | errors | underruns | restarts |
|---|---:|---|---|---:|---:|---:|
| S32_LE | 48000 | 510→1534（三次连续增长） | RUNNING/direct |0|0|0|
| S32_LE | 44100 | 509→1020 | RUNNING/compat_plug |0|0|0|
| S32_LE | 96000 | 512→1025 | RUNNING/compat_plug |0|0|0|
| S32_LE | 192000 | 511→1020 | RUNNING/compat_plug |0|0|0|

sender末次状态均`send_errors=0,dropped_callbacks=0,queue_drops=0`（192k期间max callback gap达到21ms一次，其余约11.3–11.5ms，无丢回调）。默认48k最后一次发送器日志显示1534 callbacks/1,472,640 samples/5,113 packets。ALSA 16bit不是Link3可选格式（硬件不支持），因此最终UI不再提供。

### PCM/FLOAT：20个传输编码组合全部产生实际流（发送器→本机TCP抓包）

方法：每个组合单独启动真实发送器和Python TCP sink，打开drift WAV播放，核验收到的bits标记、包数、payload字节数；不是只调用`--help`或只看启动日志。

格式/包长：PCM16 bits16/576B，PCM24 bits36/864B，PCM32 bits32/1152B，FLOAT32 bits33/1152B，FLOAT64 bits35/1152B。以下所有包的bits与预期一致、总量=包数×包长。

| 模式/位深 | 44.1kHz | 48kHz | 96kHz | 192kHz |
|---|---|---|---|---|
| PCM16 |1871包 /1,077,696B|1050 /604,800|1959 /1,128,384|4122 /2,374,272|
| PCM24 |175 /151,200|1057 /913,248|2193 /1,894,752|4333 /3,743,712|
| PCM32 |976 /1,124,352|1063 /1,224,576|2153 /2,480,256|4293 /4,945,536|
| FLOAT32 |1071 /1,233,792|1150 /1,324,800|2253 /2,595,456|4653 /5,360,256|
| FLOAT64 |2088 /2,405,376|2326 /2,679,552|4559 /5,251,968|8959 /10,320,768|

PCM16/44.1k第一次冷启动窗口内未产生回调/包，重跑延长窗口后通过：1871包全部bits16，对应sender回调508/488832 samples/1559 packets。其他组合均首轮收到非零包。该矩阵验证发送器实际格式编码、重采样及TCP传输；未把本机抓包冒充APK实际出声。

### 未能完成的端到端部分

- 尝试把Xiaomi6切到`route=audiotrack, codec=pcm,pcm_bits=16,pcm_sample_rate=48000`时，系统API返回`engine=audiotrack, status=等待USB DAC插入, DAC=未检测到USB DAC`，虽然Linux ALSA可见Link3。Xiaomi6的Android AudioTrack HAL不枚举该DAC，无法对PCM16/24/32或FLOAT32/64做真实AudioTrack输出验证。
- 当前仅Xiaomi6一台在线/连接DAC，Xiaomi14不在线；因此APK的bits32/35/36解码、AudioTrack可变采样率实际出声尚未验证。需要支持USB AudioTrack的Xiaomi14（或其他Android机）接DAC后重跑这20个组合。
- 测试后恢复ALSA默认S32/48k：PID4414，RUNNING/direct/errors0/underruns0/restarts0。Windows sender已停止，wire=s32/rate48000。

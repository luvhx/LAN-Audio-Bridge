# 停止状态格式同步补修与编码收敛为Opus / FLOAT32

日期：2026-12-26 18:14–18:24。

## 一、停止发送时参数仍不同步

### 现场

- Android切回Opus，手机状态立即`preferred_codec=opus/preferred_wire_format=opus`。
- Windows手机状态缓存也更新为opus，但`/api/state.config.wireFormat`仍为float32，因为`PhoneHealthLoop`在写入缓存后又执行`if (!IsSenderRunning()) continue`，只有发送器运行时才做格式协商。
- 这使发送器停止时App改参数，Windows显示/保存仍保持旧格式；点开始后才在下一轮轮询异步重启切换，造成时序不一致。

### 修复

- PhoneHealthLoop在手机可达时无论sender状态都执行`ApplyPhoneTransport`与tuning diff；差异写回config并发日志。
- 只有`IsSenderRunning()`为真时才StopSender/StartSender；停止状态只保存新协商参数，不自行开始发送。
- `/api/sender/start`在启动前同步GET一次手机状态并应用最新编码/位深/Opus参数，避免用户刚切完参数立即点开始时使用旧的2秒缓存。
- 服务器通知/状态缓存刷新逻辑仍保持。

### 实测

- 新后端启动后sender=false，检测到手机pref=opus，自动写回`wire_format=opus`并记录“手机App传输参数变化，自动重协商：格式=opus…”，没有启动sender。
- App实际点FLOAT32：6秒后手机`preferred_codec=float, preferred_wire_format=float32, supported=opus,float32`；Windows仍sender=false，但config自动变`wireFormat=float32`且phonePref=float32。
- App实际点回Opus：手机pref=opus，Windows config自动回opus，sender仍false。
- 说明停止/运行两种状态都能同步，不再依赖先启动一次发送器。

## 二、编码收敛为Opus / FLOAT32（不保留PCM）

### Android

- 参数页“发送编码”从Opus/PCM/FLOAT改为只有`Opus`和`FLOAT32`。
- PCM整个面板删除；FLOAT面板缩减为“FLOAT32原始音频”标题和说明，不提供FLOAT16/FLOAT64/位深选择。
- 原始增益、TPDF抖动、超幅处理选项移除；内部固定安全值：增益0、TPDF关、硬限幅。
- FLOAT说明保留实际路径：32-bit IEEE-754小端浮点，2声道，采样率随Windows实际格式，解码后直接float供AudioTrack。
- 旧`codec=pcm`或其它无效值迁移为Opus；升级清理`pcm_bits`、`pcm_sample_rate`、`pcm16_dither`、`float_bits`、`float_sample_rate`、`raw_gain_tenths`、`float32_clipping`偏好。
- 状态只声明`supported_wire_formats=["opus","float32"]`，移除preferred_pcm_bits/preferred_float_bits字段；raw-tuning字段固定输出安全值0/关/hard，以便把Windows旧配置重置到安全默认。
- root ALSA路线与其输出格式/采样率设置不变；底层旧PCM/FLOAT16/FLOAT64接收符号保留仅避免历史流量崩溃，不向发送端声明或显示。

### Windows

- `ResolveWire`明确只接受`opus`或`float32`；即使旧手机声明PCM也回退Opus，不会重新选择PCM/FLOAT16/FLOAT64。
- PhoneHealthLoop拉取新状态后把旧raw gain/clipping/dither重置为手机声明的安全固定值。
- 实际配置已观察：`wire=opus, opus=256, rawGain=0, clipping=hard, pcm16Dither=False`。

## 当前状态

- 新APK已安装Xiaomi14：PID3601，route=audiotrack，preferred_codec=opus，supported=opus,float32，当前无USB DAC等待插入。
- Windows后端PID13060，端口17865，sender=false，wire=opus/256kbps，endpointRate=192000，手机状态缓存正常。

# App切换格式/采样率后的同步修复

日期：2026-12-26 18:03–18:09。

## 现场证据

- 手机APK声明`preferred_wire_format=opus`，Windows配置已切为`wireFormat=opus/opusBitrateKbps=256`，实际发送器进程参数也是`--pcm-format opus --opus-bitrate 256 --sample-rate 0`。
- 但手机状态仍一度显示`wire_format=float32 / WAITING / FLOAT32 48k / 正在创建 AudioTrack（FLOAT32）`，发送器日志出现大量每秒数十次`Reliable TCP audio stream connected`，手机有效packets几乎不增长。说明Opus连接建立后立即被接收端关闭，Windows和手机没有形成有效流。
- 同一时段App仍显示可手动选择的PCM/FLOAT采样率（例如preferred_float_sample_rate=96000），但Windows按新规则实际发送192000Hz；这些手机端旧偏好已不参与发送，却仍显示为可选配置，造成“切换采样率没同步”。

## 修复1：Opus固定48k的网络头

- 根因：上版允许192k WASAPI重采样到Opus48k时，设置了`requestedOutputRate=48000`，却忘记把网络Scream头中的`rateCode`从采集率192k的4改回48k的1。手机按头初始化192k Opus解码器，无法接收实际48k Opus帧，立即关闭连接并触发重连风暴。
- 修复：wireOpus分支明确设置`rateCode=RateCodeFor(48000)`且`extendedRateIndex=-1`；重采样仍按192k→48k进行。S32/PCM/FLOAT非Opus仍直接使用实际采集率，不重采样。
- 发送端TCP重连增加500ms节流，避免手机切换格式/DAC异常时每个排队packet都发起TCP连接；失败包仍按既有队列策略丢弃并计数，不阻塞音频线程。
- 重新编译部署后启动Opus256发送器：日志显示实际发送`48000 Hz OPUS 256 kbps`，手机立即接受并收到有效Opus packet（packets从0变1，wire=opus）。随后测试中BTR5物理USB detached（USB_DEVICE_DETACHED / AudioDeviceCallback removed），手机正确转“等待USB DAC插入”且errors=1为路由移除，不是协议异常；发送器不再连接风暴，send_errors保持1（仅掉线那一次），后续持续正常采集且只重连一次。DAC当前未重新连接，因此尚未再次取得Opus+BTR5长时间RUNNING计数；纯协议错误（rateCode）已修正。

## 修复2：去掉App中已不参与发送的PCM/FLOAT采样率挡位

- Android `MainActivity`删除PCM采样率、FLOAT采样率两行Spinner；保留位深、增益、TPDF抖动、超幅处理等仍实际生效的参数。
- PCM/FLOAT面板文案改为“采样率由Windows发送端自动跟随所选声卡当前实际格式”，不再声称发送器按手机选择线性转换。
- 参数页当前方案摘要改为：
  - `PCM16 / 2声道，采样率随Windows声卡`
  - `FLOAT32 / 2声道，采样率随Windows声卡`
  - root ALSA摘要说明网络S32采样率随Windows声卡，输出格式/采样率仍由plug独立转换。
- 升级时清除旧`pcm_sample_rate`、`float_sample_rate`偏好；`ReceiverService`删除对应静态字段和状态JSON的`preferred_pcm_sample_rate/preferred_float_sample_rate`输出，旧值不再被当作实时配置。
- 仍保留root ALSA输出采样率Spinner（那是手机DAC/插件输出率，不是网络输入率）及接收缓冲挡位。
- 新APK已安装到Xiaomi14；实际UI切换PCM可见只有位深/前置增益/TPDF，没有采样率选项，摘要明确随Windows声卡。测试后已点回原Opus编码，旧速率偏好键已从SharedPreferences消失。

## 同步验证

- 保持发送器运行时在App点选PCM：后端无需手工操作，自动日志`手机App传输参数变化，自动重协商：格式=pcm16`，配置切pcm16，发送器以192000Hz、16-bit PCM启动，无重采样；日志显示`Scream stream: 192000 Hz, 16 bit PCM`。
- 点回Opus：后端自动重协商回`wire=opus/opusBitrateKbps=256`，当前sender已停止，手机preferred字段为opus。
- Windows手机状态缓存自动刷新仍正常，当前手机因BTR5物理拔出显示等待USB DAC；这是硬件状态，不是状态缓存断联。

## 当前状态

- 新APK已安装Xiaomi14（PID26239，route=audiotrack，等待USB DAC，Opus256kbps偏好）。
- Windows后端PID15464，端口17865，sender已停止；配置wire=opus，采集端点192000Hz。
- 本轮只改Windows发送器重连/Opus头和Android参数界面/偏好清理，不改网络协议字段定义或DAC输出链路。

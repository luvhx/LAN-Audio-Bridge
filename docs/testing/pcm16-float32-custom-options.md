# PCM16/FLOAT32自定义参数：前置增益、TPDF抖动、FLOAT32超幅处理

日期：2026-12-23 19:43–20:00。

## App新增原始PCM专用参数

在“②传输参数”新增一节“PCM16 / FLOAT32 专用参数（Opus/root ALSA忽略）”：
- 原始PCM前置增益：-24/-18/-12/-9/-6/-3/0/+3/+6/+9/+12/+18/+24dB，默认0；仅PCM16/FLOAT32生效，在Windows端点音量之外额外施加。
- PCM16抖动：关闭默认 / TPDF三角抖动。开启时用确定性xorshift32生成两个均匀值之和，范围约[-1,+1) LSB，加在量化前，然后按PCM16范围裁剪并舍入。
- FLOAT32超幅处理：
  - hard默认：保持[-1,+1]；
  - soft：|x|<=0.5保持线性；0.5以上映射到`0.5+0.5*tanh((|x|-0.5)/0.5)`并保留符号，连续平滑趋近±1；
  - none：只清理NaN/Inf并施加音量/增益，不限制范围，可能被AudioTrack或DAC削波。
- NaN/Inf仍始终归零；前置增益对PCM16/FLOAT32均适用。
- Opus和root ALSA S32不使用这些原始PCM参数。

## 存储与状态

App SharedPreferences：
```text
raw_gain_tenths：-240..240，步长10对应0.1dB；UI给常用整dB
pcm16_dither：false/true
float32_clipping：hard/soft/none
```
状态新增：
```text
preferred_raw_gain_tenths
preferred_pcm16_dither
preferred_float32_clipping
```
ReceiverService载入校验范围；Spinner初始化guard已有，新字段采用同一机制。

## Sender

新增CLI：
```text
--raw-gain-db -24..24（invariant decimal；转成tenths）
--pcm16-dither 0|1
--float-clipping hard|soft|none
```
仅当PCM16/FLOAT32处理时应用rawGain；Opus和S32分支保持gain1。PCM16 dither只在该编码路径；Float clipping只在该编码路径。日志显示实际值。

## Windows后端

Settings/state新增：
```text
pcm16Dither, float32Clipping, rawGainTenths
```
run-sender读取并传CLI；SaveWindows和健康轮询从手机显式参数同步，检测RawTuningDiff重启sender。Windows采集buffer/设备仍不自动改。

## 验证

1. 直接发送器PCM16：
```text
--raw-gain-db -6 --pcm16-dither 1
Scream stream: 48000 Hz, 16 bit PCM, stereo, rawGain=-6.0dB, dither=TPDF
```
2. 直接发送器FLOAT32：
```text
--raw-gain-db -3 --float-clipping soft
Scream stream: 48000 Hz, 32 bit FLOAT, stereo, rawGain=-3.0dB, clipping=soft
```
3. Windows `/api/windows/save`端到端（手机当时离线，不涉及手机覆盖）：
```text
wire=pcm16, rawGainTenths=-60, pcm16Dither=true
→ sender日志 rawGain=-6.0dB, dither=TPDF

wire=float32, rawGainTenths=-30, float32Clipping=soft
→ sender日志 rawGain=-3.0dB, clipping=soft
```
参数真实进入发送器；因无TCP接收/手机离线没有有效音频输出，未主观听感/THD/噪声测量。
测试后已恢复Windows：wire=opus、rawGain0、dither off、clip hard、sender=false。

## 边界

- 手机过夜后离线，最新APK编译并打到发布包，但本轮尚未安装/在真机点击新增原始PCM参数；Windows后端/源码验证完成，手机端读取/状态结构与上一轮同样模式。
- 采样率、声道仍固定；未实现PCM16其他端序/位深或FLOAT64。
- 软限幅和dither是可选质量工具，默认关闭/硬限幅以保持既有可预测行为；不能挽救输入端已削波的音源。

## 真机复测：修复Spinner恢复态误写（12月23日）

- 手机重新上线后电脑改连Xiaomi14热点(`10.56.218.114/24`)，Xiaomi14网关`10.56.218.121`可ADB连接；旧root Xiaomi6在该热点客户端`10.56.218.9`、BTR5在线。
- 最新APK首次安装启动后竟出现`wire_format=float32/opus_bitrate=256/route=auto`。核对SharedPreferences确认被改写；800ms初始化计时器不够，因为Android Spinner程序化/恢复的onItemSelected会异步迟到。
- 修复：每个Spinner增加`userSelected`标志，仅触摸该Spinner产生`ACTION_DOWN`后才允许其onItemSelected写偏好；任何程序化/恢复/初始选择事件都只显示，不落盘。
- 重新构建APK、安装Xiaomi14后执行`pm clear com.lanaudio.receiver`清除测试污染值，再实际启动Activity等待7秒，API确认默认值全部正确且稳定：
```text
route=auto, wire=opus, bitrate=128, complexity=6, VBR=false, FEC=true, loss=10,
application=audio, signal=auto, bandwidth=fullband, DTX=false, CVBR=false,
rawGain=0, PCM16dither=false, FLOAT32clipping=hard
```
- Xiaomi14当前无USB DAC（BTR5在Xiaomi6旧root客户端），新版APK诚实显示等待USB DAC；尚未做所有Spinner手动触摸逐项真机测试，也未在Xiaomi6安装新版APK。数值真实编码路径已有sender日志验证。

## 12月23日20:27 真机在线后的端到端复测

- 电脑接入Xiaomi14热点：PC10.56.218.114，Xiaomi14网关/ADB `10.56.218.121:40123`，Xiaomi6旧root为客户端`10.56.218.9:4011`，BTR5在线。Windows `/api/discover/list`实际返回这2台；选择Xiaomi14 APK目标成功。
- 修复版APK(9f4d9c4)安装到Xiaomi14并`pm clear`后实际启动，空闲数分钟默认值保持全部正确，不再被Spinner恢复回调污染。
- 通过正确owner(10055)的App私有偏好XML注入非默认显式测试值（文件是本次为验证新建）：
```text
wire=pcm16, raw_gain_tenths=-60, pcm16_dither=true, float32_clipping=soft,
opus_bitrate=96, complexity=9, VBR=true, FEC=true, loss=15,
application=voip, signal=voice, bandwidth=superwideband, DTX=true, CVBR=true, rx=500ms
```
Activity启动后API确认所有值原样保留。
- Windows `/api/discover/select endpoint=10.56.218.121:4011`由手机状态同步并启动sender，实际config：
```text
wire=pcm16, captureBufferMs=20, rawGainTenths=-60, pcm16Dither=true, float32Clipping=soft
```
实际发送器日志：
```text
Input format:48000 Hz,32 bit float,2 ch
Scream stream:48000 Hz,16 bit PCM,stereo,rawGain=-6.0dB,dither=TPDF; destination10.56.218.121:4013;buffer20ms
```
完成从Android显式参数→状态API→Windows协商→run-sender→实际PCM16转换路径的端到端验证。Xiaomi14无DAC，未听到实际声音；Xiaomi6有BTR5但仍是旧root接收端，新版APK未安装到Xiaomi6（热点客户端未开ADB）。
- 测试后已停止Windows sender、清除Xiaomi14测试偏好并重新启动默认Activity：`wire=opus,bitrate128,rawGain0,ditherfalse,cliphard,applicationaudio,signalauto,bwfullband,DTXfalse,CVBRfalse,rx200`。Windows也恢复wire=opus/rawGain0/ditherfalse/cliphard/capture20/senderfalse。两手机保持在线，Xiaomi14等待DAC。
- 8个核心Spinner的手动触摸逐项回归仍未做（通过真实Activity+持久化+API验证）；本轮修复逻辑要求必须触摸才写，程序初始化/恢复不再写。

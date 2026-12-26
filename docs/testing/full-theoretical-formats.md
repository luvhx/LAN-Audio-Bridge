# 标准完整集：PCM8、FLOAT16与19档采样率（理论扩展）

日期：2026-12-25 15:42–15:55。用户选择“标准完整集（推荐）”。以下“理论存在”限定为数字音频行业常见标准集合，不包含无限采样率或所有实验ALSA格式。

## 最终选项

- PCM有符号整数：8-bit PCM8、16-bit PCM16、24-bit PCM24、32-bit PCM32。
- FLOAT IEEE-754：16-bit半精度 FLOAT16、32-bit单精度 FLOAT32、64-bit双精度 FLOAT64。
- 采样率19档：8000、11025、12000、16000、22050、24000、32000、44100、48000、64000、88200、96000、128000、176400、192000、352800、384000、705600、768000。
- ALSA理论线性格式：U8、S16_LE、S24_LE、S32_LE、FLOAT_LE、FLOAT64_LE；恢复显示S16/S24等，不再按当前DAC隐藏。仍是输出插件软件转换，不代表硬件支持。
- Opus仍精简且固定48kHz，不参与码率/位深采样率组合。

## 协议与实现

- 新原始格式：PCM8 `bits37`（1字节有符号，payload288B/144帧，负值补码）；FLOAT16 `bits38`（IEEE-754 binary16小端，payload576B/144帧）。现有PCM16/24/32、FLOAT32/64不变。
- 发送器增加IEEE float32→binary16含舍入/次正规/溢出处理的转换。接收APK增加binary16→float和signed8→float解码，均仍写float给AudioTrack。
- 原Scream rate code只能表示48k/44.1k的整数倍。标准集中不能被旧码表示的8、11.025、12、16、22.05、24、32、64、128k使用`code=0`转义：额外1字节rate表索引，后接原格式payload。原44.1/48系列整数倍仍使用旧rate code，保持兼容。
- APK接收读取转义rate索引；最大采样率检查从192k扩大到768k。完整19档会通过状态`supported_sample_rates`返回。
- Windows后端/run-sender支持新wire名pcm8/float16与完整速率列表；传输采样率仍受Windows采集端不同，由发送器流式线性插值上/下采样。
- PCM/FLOAT所有新深度和速率都是实验扩展。升采样不增加信息；低/高采样率、极低位深或half-float精度下降真实存在，不可当作提升音质。ALSA插件实际支持取决于DAC/驱动。

## 本轮验证

- Sender、Windows backend、Android APK均编译成功；部署新sender/backend，APK安装到Xiaomi6。
- 安装后默认保留S32_LE/48000/direct：PID18018，Link3，RUNNING，errors0，underruns0。
- 新APK实际UI截图`mi6-full-theoretical-options.png`：显示ALSA理论格式说明及默认S32/48，状态`supported_sample_rates`返回完整19档。
- 实际发送器—真实WAV—TCP抓包（不是只查启动日志）：
  - PCM8/8000Hz：227包，全部bits37，65,376B=227×288，转义表rate=8000；日志`8 bit PCM,resample=48000->8000Hz`。
  - FLOAT16/44100Hz：1255包，bits38，722,880B=1255×576。
  - FLOAT16/768000Hz：20,746包，bits38，11,949,696B；日志`768000 Hz,16 bit FLOAT,resample=48000->768000Hz`（旧rate码16可表示48k×16）。
  - PCM16/11025Hz转义：304包，bits16，175,104B=304×576，rate表=11025。
  - PCM32/128000Hz转义：3573包，bits32，4,116,096B=3573×1152，rate表=128000。
  - FLOAT64/384000Hz：20,106包，bits35，23,162,112B=20106×1152（旧rate码8可表示48k×8）。
- 上述确认新增编码/速率真实产生相应bits、payload与扩展头；未对每个新组合做主观听感或量化误差测量。

## 未完成的真机端到端

- 新APK的bits37/38解码和code0扩展rate解析仅编译/代码实现，未在AudioTrack DAC路线实际运行；Xiaomi6 HAL不枚举Link3为AudioTrack设备，本轮只能继续用root ALSA。FLOAT16解码、PCM8解码、极高频AudioTrack支持需Xiaomi14+USB DAC或其他能正常AudioTrack接DAC的手机验证。
- ALSA新U8/S24/FLOAT/FLOAT64及非已验证速率未逐一硬件测试；Link3原生仅S32，非S32理论选项预计不可用。已实测的S32/48直连、S32/44.1/96/192仍保留为当前稳定配置。
- 测试后Windows sender已停，Xiaomi6保持最新APK、默认S32_LE/48000/Link3 RUNNING/errors0/underruns0。

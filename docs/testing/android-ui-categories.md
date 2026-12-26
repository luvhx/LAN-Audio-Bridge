# Android接收端布局优化：参数分类标签、摘要与上下文提示

日期：2026-12-23 20:37–20:43。

## 改动

- 整体配色与Windows端Sunshine风格呼应：浅紫背景、白色圆角18px卡片、紫蓝色强调`#5B50E8`、胶囊按钮圆角12px。
- 保留顶部状态卡、启动/停止、①输出路线。将原先一张超长参数卡拆为“②传输参数”内的三个标签：
  1. **基础**：发送编码、Opus码率、Opus复杂度、CBR/VBR、FEC、丢包提示、接收缓冲目标。
  2. **Opus高级**：应用模式、信号类型、最大带宽、DTX、CVBR。
  3. **原始PCM**：PCM16/FLOAT32前置增益、PCM16 TPDF抖动、FLOAT32超幅处理。
- 一次只显示一组，避免15+个Spinner形成长表单；每组带简短上下文说明，解释适用范围/默认建议/风险。
- 参数卡顶部新增动态摘要，显示当前将向Windows声明的关键值和混合模式例：
  `Opus128kbps·CBR·复杂度6 / FEC开·loss10%·AUDIO/AUTO/FULLBAND`。
  root ALSA运行时摘要明确提示“已保存（root ALSA固定S32，不采用）”。
- 操作说明从5条压缩至4条，仍保留不切扬声器和Windows采集参数归属提示。
- 原手势保护onItemSelected仅在用户ACTION_DOWN后写入继续保留。

## 真机验证

- 新APK分别安装到Xiaomi14（10.56.218.121）和Xiaomi6（10.56.218.9）。
- Xiaomi14真实截图：
  - `receiver-ui-tabs.png` 基础页：状态、路线、动态摘要、三标签、编码Spinner均正常。
  - `receiver-ui-tabs-advanced.png`：实际触摸Opus高级标签，仅切到高级参数。
  - `receiver-ui-tabs-raw.png`：实际触摸原始PCM标签，仅显示增益/抖动/限幅。
- 实际触摸打开原始PCM前置增益下拉，选择“-6 dB”：
  - API显示`raw_gain_tenths=-60`；
  - SharedPreferences文件仅新增该值，wire=opus/bitrate128/applicationaudio等保持默认；
  - 证明布局和手势保护实际可用，不再误写其他参数。
- 之后pm clear并重启默认Activity：rawGain0、ditherfalse、cliphard、wireopus、bitrate128、appaudio、status等待USB DAC。
- Xiaomi6新APK安装启动成功：
```text
version=1.0.0-apk-alsa,pid18766,engine=root_alsa,
DAC=Link3,state=RUNNING,errors=0
```
  其root授权继续可用；当前物理DAC已变为Link3（之前是BTR5），Windows仍target Xiaomi6/s32/sender已停止。新UI版在Xiaomi6真实音频未重新长测，上一构建BTR5 18秒已通过。

## 边界

- 本轮未逐一点击全部Spinner；已实际验证分类标签切换、一个原始PCM手势修改及持久化/API，其他项沿用同一addSpinnerRow实现。
- 手机无太阳纹/壁纸动态取色/HDR，只是响应式浅色工具布局；不引入游戏相关功能。
- 采样率/声道仍固定48k/2ch。

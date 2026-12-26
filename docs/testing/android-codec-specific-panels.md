# Android参数布局：切换编码时只显示对应配置

日期：2026-12-23 21:46–21:53。

## 调整

- 移除上一版固定的“基础/Opus高级/原始PCM”三个标签；参数卡改为顶部三编码按钮：
  `Opus / PCM16 / FLOAT32`。
- 点击编码立即保存`wire_format`，通知ReceiverService重载，并切换下方面板：
  - Opus：码率、复杂度、CBR/VBR、FEC、loss提示；其下“Opus高级”分区含应用模式、信号、最大带宽、DTX、CVBR。
  - PCM16：前置增益、TPDF抖动；说明为16-bit signed LE、固定48k/2ch、不使用Opus参数。
  - FLOAT32：前置增益、FLOAT32超幅处理（hard/soft/none）；说明为IEEE-754 32-bit LE、固定48k/2ch、不使用Opus参数。
- “接收缓冲目标”放到底部独立“通用接收参数”，始终可见。
- 顶部动态摘要随所选编码更新，例如：
  - `Opus128kbps·CBR·复杂度6 / FEC开·loss10%·AUDIO/AUTO/FULLBAND`
  - `PCM16·48kHz/2ch·增益+0.0dB / 抖动关闭`
  - `FLOAT32·48kHz/2ch·增益+0.0dB·限幅HARD`
- 编码名称用短文本避免按钮折行；保留浅紫主题和Spinner手势写入保护。

## 真机验证

- 网络回到CMCC-free-5G，PC为192.168.12.52，Xiaomi14为192.168.12.51（mDNS ADB在线）；Xiaomi6本次未重新扫描到ADB/API，新APK只在Xiaomi14真机安装验证。
- FLOAT32旧有用户选择被安装保留，启动后实际显示FLOAT32按钮高亮、摘要为FLOAT32，下面只显示“FLOAT32编码配置”；截图`receiver-ui-codec-float32.png`。
- 实际触摸Opus：API变`wire=opus`、摘要/高亮/面板变Opus；截图`receiver-ui-codec-opus.png`。
- 实际触摸PCM16：API变`wire=pcm16`，其他编码参数保持，摘要为PCM16增益/抖动，下面只显示PCM16配置；截图`receiver-ui-codec-pcm16.png`。
- 再实际触摸Opus恢复推荐值：最终wire=opus/bitrate128/gain0/ditherfalse/cliphard，audiotrack等待无DAC。
- 三个编码按钮均可触摸切换，未出现所有配置混在一起；Spinners由同一手势保护实现。

## 边界

- 每个编码已保存的参数独立保留，切出去再回来仍可见；本轮只验证切换，不重新测量参数音质。
- Xiaomi6没有在当前CMCC网络地址在线，未安装本UI构建；上一版分类UI和更早数据面测试不受影响。
- uiautomator仍因500ms状态刷新无法等待idle，但不影响实际界面操作；通过截图与API验证。

# 扩展性增强第二轮：Opus码率成为可配置参数

日期：2026-12-22 21:55–22:05。

## 新增App偏好

App传输偏好从4档扩到6档（两行各3个）：
- save「省流」：Opus64k，采集20ms，接收500ms；
- stable「稳定推荐」：Opus128k，20/500；
- low「低延迟」：Opus128k，10/200；
- music「音乐192」：Opus192k，20/500；
- pcm16「PCM16」：raw16bit，20/500；
- hifi「高保真」：FLOAT32，20/500。

APK状态新增`preferred_opus_bitrate_kbps`，对Opus档返回64/128/192，非Opus返回0；transport_profiles更新为六档。已安装新APK到Xiaomi14并查询到六档列表（保留此前profile）。

## Windows发送器参数

- `LanAudioSender.exe`新增CLI `--opus-bitrate N`，允许16–256kbps；默认128。
- Concentus编码器使用`Bitrate=N*1000`，其余20ms/48k/FEC/PLC保持。
- 日志按实际参数输出`OPUS 64 kbps`/`OPUS 192 kbps`。
- run-sender.ps1读取`opus_bitrate_kbps`，无效/越界回落128，仅Opus模式传参。
- Windows Settings保存/读取`opus_bitrate_kbps`，state配置新增`opusBitrateKbps`。
- Windows读取APK `preferred_opus_bitrate_kbps`，在线偏好变化自动重启发送器重协商。
- 统一状态显示`OPUS 64kbps/128kbps/192kbps`等实际配置。

## 验证

直接启动发送器对127.0.0.1测试CLI（捕获48000Hz CABLE Input）：
```text
--opus-bitrate 64  -> Scream stream: 48000 Hz, OPUS 64 kbps stereo with in-band FEC
--opus-bitrate 192 -> Scream stream: 48000 Hz, OPUS 192 kbps stereo with in-band FEC
```
两者都实际进入TCP Opus发送启动路径，随后测试进程已结束。

## 发现的高规格约束

测试时Windows采集端点被历史配置切到192000Hz，发送器Opus入口正确报：
`Opus requires 48000 Hz capture and --tcp-port`。已通过发送端高规格恢复按钮对应API恢复CABLE Input到48000Hz（high=False），再验证64/192成功。

因此：高规格匹配（192k采集）与Opus(48k编码)不兼容；后续应在切到Opus时提示或自动恢复48k。目前高规格状态已恢复48k，本轮未加强行自动UAC逻辑。

## 边界

- 64/192 CLI实际编码器启动验证通过；未做新码率主观音质、丢包FEC、长时间对比。
- App六档元数据/安装已验证；本轮未在用户占用手机期间继续人工点击所有新按钮，未截屏新六档UI；界面代码编译/打包成功。
- 新的Opus码率是运行时参数，不新增线路格式；未来可在同一参数体系继续加码率。后端只接受16–256范围，UI档位选择固定64/128/192。

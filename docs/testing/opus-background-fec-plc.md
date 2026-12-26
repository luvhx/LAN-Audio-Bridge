# Opus：息屏后台、FEC与PLC故障注入测试

日期：2026-12-22 00:06–00:13，Xiaomi14 + Link3，CMCC-free-5G，无root APK。

## 1. 后台/息屏90秒真实音频

- APK安装后PID26657，打开应用自动前台服务；`adb input HOME`后熄屏，Android Power状态 `mWakefulness=Dozing`。
- 后台第一次真实音频90秒，每15秒读状态，全程：APK PID26657，wire=opus，buffer=9600，underruns=0，errors=0，opus_plc_frames=0，opus_fec_frames=0，路由USB-Audio - Link3。
- packets1306→5096；insertedFrames1253→4892，正常0.1%时钟补帧。
- sender `send_errors=0、dropped_callbacks=0、queue_drops=0、queued=0、opus_test_drops=0`，max_callback_gap约11–29ms。

这验证普通App在本次设备/系统上息屏Dozing后前台服务、AudioTrack USB路由和WiFi接收仍运行90秒。未测试厂商强杀、低电模式、来电打断或数小时Doze。

## 2. 单帧丢失：Opus in-band FEC

诊断开关 `--opus-test-drop-every 50`（仅发送端测试参数，不在Windows UI/正常后端启动参数中）：编码器正常产生连续序号，但每50个Opus整帧故意不送入TCP，真实丢失率约2%（每1秒1帧）。这是应用层整帧故障注入，不是链路随机丢包。

- APK为修复后的FEC解码路径：缺序1时先对当前下一包调用decode_fec=true恢复前一20ms帧，再正常解码当前帧；FEC不可用才回退PLC。
- 8秒时：packets352、FEC恢复帧7，PLC0，buffer9600，underruns0，errors0；sender opus_test_drops=5（测试计数含启动边界，后续到7对应）。
- 30秒真实音频采样：packets788→2046，FEC帧16→41，PLC全程0，buffer9600，underruns全程0，errors全程0，插入FEC恢复帧后fill正常。
- sender此时 `opus_test_drops`与恢复帧数匹配，队列drops0，send_errors0。

结论：Opus LBRR/FEC路径真实可解码恢复完全缺失的单个20ms帧；不是只统计了PLC。首次实现时FEC解码输出缓冲过小导致重连，已扩大解码缓冲并截取需要的前960帧，最终通过。

## 3. 两帧连续丢失：PLC

诊断参数 `--opus-test-drop-burst 2`，每50帧丢弃连续2帧（约4%帧，单次40ms空洞），超出本次单帧FEC恢复范围，进入PLC。

- 8秒时：packets333，PLC帧12，FEC0，buffer9600，underruns0，errors0。
- 20秒真实音频：packets694→1407，PLC帧28→58，FEC0，buffer9600，underruns全程0，errors0；sender opus_test_drops约每5秒10–11个，回调gap正常。
- 修复了一处仅统计问题：PLC解码原本执行但静态计数漏加；修正后计数与注入burst数量相符。最终包包含修复。

结论：连续40ms缺帧由Opus PLC以重复/外推隐藏，200ms缓冲下未欠载、未断连；主观听感是否有轻微啁啾/金属音尚未人工试听或仪器测量，不能仅凭计数宣称听不出。

## 当前状态

- 已恢复正常发送器（不带故障注入），短测packets约254/5秒，underruns0/errors0/PLC0/FEC0/sender测试drops0；随后停止。
- APK PID28505，等待Windows发送端，DAC USB-Audio - Link3 present，wire=opus，errors0。Windows目标192.168.12.54:4011、wire=opus、sender=false。
- 未验证物理拔插DAC、来电/音频焦点切换、厂商后台限制、数小时待机；FEC/PLC为应用层注入，不代表真实WiFi丢包/抖动全部情景。

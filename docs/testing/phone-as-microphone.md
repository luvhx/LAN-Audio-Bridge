# 手机当麦克风：实现与实测报告

日期：2026-12-26 20:01–20:13。

## 功能结果

- Windows主界面新增简洁的“手机麦克风”卡片：`未开启 / 等待手机连接 / 已连接，等待音频 / 正在接收 · 48 kHz · 单声道 / 停止麦克风`，并显示虚拟麦克风`CABLE Output (VB-Audio Virtual Cable)`。
- Android首页新增“手机麦克风”卡片和“开启/停止手机麦克风”按钮；状态为等待电脑、正在发送到电脑或权限/启动错误。
- Android使用`AudioRecord(MediaRecorder.AudioSource.MIC, 48000Hz, MONO, PCM16)`，20ms/1920字节一块，原始PCM16LE单声道48kHz。
- 传输为局域网TCP，手机在功能开启时监听4014，Windows后端主动出站连接手机，不需要Windows入站防火墙规则或管理员权限；手机只接受最近访问其HTTP控制API的Windows控制器IP。
- Windows用NAudio `WasapiOut`把流实时渲染到`CABLE Input (VB-Audio Virtual Cable)`；应用选择`CABLE Output (VB-Audio Virtual Cable)`即可当麦克风。实际该虚拟输入输出对已验证。
- 与Windows→手机发送互斥：开启麦克风时若sender在运行会先停止并记录；sender运行时请求开始发送会被拒绝并提示先停止手机麦克风。停止麦克风后普通发送可重新启动。
- 手机麦克风不依赖USB DAC或root ALSA路线；当前Xiaomi14没有连接BTR5、仍处于root ALSA等待DAC，仍成功作为Windows麦克风。

## Android实现

- 新文件`android-app/src/com/lanaudio/receiver/PhoneMic.java`。
- Manifest新增`RECORD_AUDIO`、`FOREGROUND_SERVICE_MICROPHONE`、microphone硬件可选声明；ReceiverService声明`foregroundServiceType="mediaPlayback|microphone"`。
- 用户点手机麦克风按钮时若无RECORD_AUDIO权限会请求授权；获准后通过`ACTION_MIC_START`启动。Windows `/api/mic/start`在无权限时返回`需要麦克风权限`，不会伪装成功。
- 开始前进入麦克风前台服务类型并保持唤醒；停止/异常释放AudioRecord、ServerSocket、Socket，恢复普通前台通知。
- HTTP新增`POST /api/mic/start`、`POST /api/mic/stop`；手机状态新增`mic_active/mic_state/mic_error/mic_target/mic_frames/mic_blocks/mic_port`。
- Windows出站连接时Android才启动AudioRecord；连接断开后停止本次AudioRecord、回到等待连接，不保留旧音频突发。
- 接收Socket地址与当前控制器IP不一致时直接关闭，不接受其他LAN主机读取麦克风。

## Windows实现

- 新文件`app/MicReceiver.cs`。设备枚举选择活跃的`CABLE Input (VB-Audio Virtual Cable)`为渲染端点，配对录制端点名显示为`CABLE Output (VB-Audio Virtual Cable)`。
- 接收流格式PCM16LE单声道48kHz；握手`LANMIC1\n`后为原始PCM。`BufferedWaveProvider`500ms缓冲、`WasapiOut`共享模式80ms内部延迟、`BufferedWaveProvider.ReadFully=true`在无数据时输出静音。
- 后端新增`POST /api/mic/start`、`POST /api/mic/stop`，`/api/state.mic`提供enabled/state/error/connected/receiving/frames/bytes/blocks/connections/dataAgeMs/sink/microphone。
- `/api/mic/start`先停止正在运行的Windows sender，再启动本地CABLE渲染并通知手机`/api/mic/start`；出站TCP1秒连接超时、失败250ms后重试。
- `/api/mic/stop`通知手机停止并释放本地渲染/AudioRecord；若手机暂时不可达，本地一定释放，同时提示用户可在手机停止。
- sender启动函数与`/api/sender/start`均加互斥保护；保存设置的自动重启也不会在手机麦克风开启时启动sender。
- Windows界面点击麦克风按钮通过新接口，不会修改已保存的编码、采样率、自启等配置；旧错误响应`ok=false`现在也会在Windows操作状态区显示错误，不再错误提示成功。

## 虚拟端点实测

- 使用现有`app/NAudio.dll`的临时测试程序：
  - 向AudioRelay Virtual Speakers播放1kHz，AudioRelay Virtual Mic录制peak=0，未确认闭环，因此没有使用该驱动对。
  - 向Steam Streaming Speakers播放，Steam Streaming Microphone peak=0，因此也没有使用。
  - 向`CABLE Input (VB-Audio Virtual Cable)`播放单声道PCM16，`CABLE Output (VB-Audio Virtual Cable)`录制peak16≈9990、RMS16≈5145，确认是可用虚拟麦克风通路。
- 因此本实现使用已确认的CABLE输入/输出对；不依赖或修改其他虚拟声卡默认设备。

## 端到端实测

1. APK安装到Xiaomi14并授予RECORD_AUDIO；当前provider为`1.0.0-apk-alsa`，root_alsa等待USB DAC，没有影响麦克风功能。
2. Windows调用`/api/mic/start`：
   - Android权限已授予后，手机`mic_active=true, mic_state=sending`。
   - Windows `mic.enabled=true, connected=true, receiving=true, state=receiving`，`sink=CABLE Input (VB-Audio Virtual Cable)`，`microphone=CABLE Output (VB-Audio Virtual Cable)`。
   - 手机主动连接Windows TCP4014成功；不需要开放Windows入站端口。
   - Windows与手机帧数/块数持续增长，例如Windows达到约136万帧/1419块、手机约33万帧/345块；随后多次复查均持续增长，`dataAgeMs`约2–14ms，错误为空。采样率48000、单声道。
3. 在Windows实际从`CABLE Output`用`WasapiCapture`录制3秒：
   - 手机麦克风传输期间：bytes=1047816、samples=261954、peak16≈1873–4915、RMS16≈75–116（环境声变化）；说明不只是计数增长，实际虚拟麦克风端点收到有幅度音频。
   - 停止后同一录制探测：peak16≈234、RMS16≈11.96，仅驱动底噪级别；说明停止后不再有手机音频。
4. 手机按钮独立启动：
   - 重新安装APK后Windows mic仍enabled=true、connected=false、state=waiting，旧counter保留。
   - 在Android实际点击“开启手机麦克风”，Windows自动变为receiving，connections从1增加2，frames继续增长；手机按钮显示“停止手机麦克风 / 正在发送到电脑”。
5. 互斥与恢复：
   - 手机麦克风接收中调用Windows `/api/sender/start`返回`ok=false`，错误为“请先停止手机麦克风，再开始发送Windows音频。”，sender保持false。
   - Windows调用`/api/mic/stop`后，Windows mic全为off/enabled=false，手机`mic_active=false,mic_state=off`，TCP4014连接消失。
   - 随后Windows `/api/sender/start`成功、sender=true；再次停止sender成功。
6. 测试结束最终保持隐私安全状态：手机麦克风off、Windows mic off、sender off。Windows后端PID38760监听17865；手机PID18515；TCP4014无监听/连接。

## 使用与边界

- 选择录音设备`CABLE Output (VB-Audio Virtual Cable)`；若会议软件跟随系统默认录制设备，请在Windows声音设置中设为默认。
- 不提供电话录音/降噪/回声消除，不保证与免提扬声器的声学回声隔离；它是直接把手机内置麦克风PCM送到Windows虚拟输入的路线。
- 原始PCM无加密，仅限可信LAN；手机只在功能开启时监听4014并限制控制器IP。Android前台通知显示麦克风正在发送；停止即释放麦克风。
- 打开麦克风会自动停止Windows音乐发送以避免CABLE回环；两者按设计互斥。
- 兼容性基于当前Xiaomi14+Windows实测；其他ROM可能需要用户确认麦克风权限/后台限制。

# LAN Audio Bridge

局域网双向音频工具：

- **Windows → Android**：把Windows声音无线送到手机连接的USB DAC。
- **Android → Windows**：把手机麦克风送回Windows，作为虚拟麦克风输入。

手机与电脑需在同一局域网。项目包含Android APK、Windows托盘服务与本地浏览器Web控制台、安装包及便携包。

## 功能

### Windows → Android

- Windows端使用本地浏览器Web控制台（`http://127.0.0.1:17865/`）：状态与发送、手机麦克风、日志二级窗口、自动发现、开机自启。
- Android接收端提供免root AudioTrack和root ALSA兼容两种输出路线。
- 两种网络编码：**Opus** 和原始 **FLOAT32**。
- Windows读取所选播放端点的当前WASAPI MixFormat采样率，不再固定按48kHz发送原始音频。
- 手机状态自动同步：编码、Opus参数、接收状态、DAC和缓冲。
- Android支持断开检测、等待DAC重连、root ALSA helper自动恢复。
- Windows支持手机自动发现、目标异常恢复、开机自启。

### 手机当麦克风

- Android采集内置麦克风，发送到Windows。
- Windows输出到虚拟音频设备，其他应用可选择对应的虚拟麦克风录音。
- 不依赖USB DAC或root，可与Windows音频发送分开使用。
- 与Windows → Android发送互斥，不能同时开启，避免虚拟声卡回环。

## 工作原理

### Windows音频发送到手机

1. Windows用WASAPI共享回环捕获所选播放端点。
2. 发送器支持两种模式：
   - **Opus**：固定48000Hz、双声道编码。若采集端点不是48kHz，先重采样到48kHz再编码。
   - **FLOAT32**：32-bit IEEE-754浮点、双声道，直接跟随采集端点的实际标准采样率，不重采样。
3. 手机接收并输出：
   - **免root AudioTrack**：接收Opus或FLOAT32，解码为float后交给Android AudioTrack/USB路由。
   - **root ALSA兼容**：内置helper接收UDP/S32流，通过ALSA `plug`转换到所选的输出格式和采样率，再送USB DAC。
4. 手机控制API响应Windows的状态探测；Windows发现编码或参数变化时，自动保存并重启发送器。

默认端口：UDP/TCP音频4010/4013（按模式），手机控制4011，发现4012。

### 手机麦克风到Windows

1. Android用`AudioRecord`采集内置麦克风：PCM16、单声道、48000Hz、20ms块。
2. 手机开启麦克风时监听TCP4014；Windows后端主动连接手机，因此不需要额外开放Windows入站防火墙端口。
3. 手机只接受最近访问其控制API的Windows控制器IP，其他来源会被关闭。
4. Windows把收到的PCM实时送到`CABLE Input (VB-Audio Virtual Cable)`。
5. 在会议或录音软件中选择录制设备`CABLE Output (VB-Audio Virtual Cable)`即可。它和CABLE Input是配对的虚拟音频通路。

原始麦克风PCM不加密，只应在可信局域网使用。关闭麦克风后Android释放麦克风，Windows释放虚拟输出。

### 核心互斥

Windows发送器与手机麦克风共用CABLE虚拟声卡路径：

- 开启手机麦克风会自动停止正在运行的Windows发送器。
- 手机麦克风开启期间不能启动发送器。
- 停止手机麦克风后可恢复发送。

## 使用

### Windows → Android

1. USB-C/OTG连接DAC到手机，手机和电脑连接同一WiFi。
2. 安装并打开Android APK。
3. 启动Windows端`app/LanAudioBridge.exe`，托盘服务会在默认浏览器打开本地Web控制台；关闭网页不会停止后台服务，点击托盘图标可重新打开。确认或填写手机IP，也可自动发现。
4. 选择捕获声卡，点击**保存并应用**或**开始发送**。
5. 手机状态显示USB DAC和运行状态后即有音频输出。

### 手机麦克风

1. Windows点击“手机麦克风”卡片的**开启麦克风**。首次使用时在手机允许麦克风权限；也可直接在手机底部“麦克风”页点**开启手机麦克风**。
2. 发送中Windows显示`正在接收 · 48 kHz · 单声道`。
3. 在录音/会议软件中选择`CABLE Output (VB-Audio Virtual Cable)`为麦克风。
4. 停止时点Windows**停止麦克风**，或在手机“麦克风”页点**停止手机麦克风**。

## 参数说明

### Android“接收”页

- 接收状态：实际后端、DAC、格式、网络及错误统计。
- 启动接收/停止。
- 运行方式：
  - 免root / AudioTrack。
  - root / ALSA兼容。

### Android“麦克风”页

- 显示未开启、等待电脑、正在发送或错误状态。
- 固定采集格式：PCM16、48000Hz、单声道。
- 显示手机→电脑的已发送时长。
- 开启/停止手机麦克风。

### Android“参数”页

**Opus**

- 码率：16–256kbps，默认128kbps。
- 复杂度：0–10，默认6。
- 码率模式：CBR（默认）或VBR。
- FEC：开启（默认）或关闭。
- 丢包提示：0–50%常用档，默认10%。
- 固定48000Hz/双声道。FEC丢包提示和码率是编码参考值，不是网络限速或强制丢包。
- 高级编码参数固定为安全默认，不在界面开放。

**FLOAT32**

- 固定32-bit IEEE-754浮点、双声道。
- 采样率不在手机选择；由Windows发送器按所选声卡当前实际WASAPI格式发送。
- 解码后转float供AudioTrack。

**root ALSA输出**

- 输出格式：U8、S16_LE、S24_LE、S32_LE（默认）、FLOAT_LE、FLOAT64_LE。
- 输出采样率：8、11.025、12、16、22.05、24、32、44.1、48、64、88.2、96、128、176.4、192、352.8、384、705.6、768kHz。
- 网络输入为S32并跟随Windows声卡实际采样率；helper用ALSA plug转换到所选输出格式/采样率。
- 理论格式是否可用取决于DAC和驱动；不支持时切回S32_LE/48kHz。

**通用接收参数**

- 接收缓冲目标：50、100、200、300、500、800、1000ms；默认200ms。
- 50/100ms为实验性低延迟档，可能出现欠载或爆音。
- 该目标同时用于免root AudioTrack与root ALSA。

### Android“设置”页

- 外观主题：跟随系统（默认）、浅色、深色。夜间模式使用深色背景/卡片、浅色文字、深蓝选中表面和加亮蓝色强调；四页、系统下拉框和系统栏图标同步适配。选择立即生效并持久化，重启App后保持；选“跟随系统”时随Android系统深浅模式自动切换，手动浅色/深色可覆盖系统模式。
- 打开界面时自动启动接收。
- 界面打开时保持亮屏。
- 重置全部设置：恢复手机端默认路线、编码参数和设置项，不修改Windows配置。

### Windows Web控制台

- 目标手机IP、UDP端口：手机接收端地址，UDP默认4010。
- 自动发现设备：发现局域网内运行接收端APK的设备。
- 捕获的声卡：Windows需捕获的播放端点；发送采样率跟随其当前WASAPI MixFormat。
- 采集缓冲：默认20ms；越大越能吸收调度抖动，越小延迟越低。
- 开机自启：立即写入当前用户启动项并保存；下次登录后自动启动程序和发送器。
- 默认输出：查看当前Windows默认播放设备，可切到虚拟声卡或恢复物理扬声器。
- 保存并应用：保存配置；手机麦克风未开启时按需重启发送器。
- 播放测试音：通过当前Windows默认输出播放测试音。
- 接收端缓冲：只读显示手机设置的目标和分配帧数。
- 手机麦克风：开启/停止，显示接收状态和虚拟麦克风名称。
- 查看运行日志：在独立浏览器二级窗口查看后端动作和最近发送器日志，自动刷新。

## 发布文件

- `LAN-Audio-Receiver-APK-v1.0.0.apk`：Android接收端与手机麦克风，APK内置可选root ALSA helper。
- `LAN-Audio-Bridge-Web-v1.0.0.zip`：精简Windows便携包，解压后运行`app/LanAudioBridge.exe`；包含Web控制台、托盘服务、音频发送器和原版VB-CABLE安装包。
- `LAN-Audio-Bridge-Setup-v1.0.0.exe`：Windows安装包，创建程序和“虚拟声卡驱动向导”快捷方式。

## 环境与限制

- Windows端没有原生WPF窗口；`LanAudioBridge.exe`只运行本地服务与托盘，浏览器访问回环地址`127.0.0.1:17865`。默认浏览器即可，不使用远程CDN或第三方前端库。
- Windows→Android回环和手机虚拟麦克风需要VB-Audio Virtual Cable。便携包和安装器携带原作者提供的未修改`VBCABLE_Driver_Pack43.zip`（来源`www.vb-cable.com`，donationware）。安装器/开始菜单的“虚拟声卡驱动向导”会检测CABLE端点，并在缺少驱动时启动原版`VBCABLE_Setup_x64.exe`；驱动安装由Windows请求管理员权限并由原版安装程序完成，本程序不静默安装或修改驱动。原包许可允许原样分发，集成到其他安装流程需作者许可，因此向导仅作独立引导。
- root ALSA路线需要用户在手机上明确授权。未root设备使用AudioTrack路线。
- WASAPI共享捕获不是独占/bit-perfect输出；高位深和理论参数不保证最终DAC/HAL原生支持。
- Android麦克风需要`RECORD_AUDIO`权限，并以前台服务保持采集。
- 本项目为自建开发签名，网络流未加密，仅用于可信家庭局域网，不应直接暴露到公网。

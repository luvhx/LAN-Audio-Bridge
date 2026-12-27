# LAN Audio Bridge

局域网双向音频工具：把 **Windows 声音** 经 Wi-Fi 送到 Android 手机连接的 USB DAC；也能把 **Android 麦克风** 送回 Windows，作为虚拟麦克风使用。手机与电脑需在同一局域网。

## 功能

- **Windows → Android**：WASAPI 共享回环捕获，支持 Opus（16–256 kbps，默认 128）和 FLOAT32；原始采样率跟随声卡实际格式。支持自动发现、状态同步、断开检测与 DAC 重连。
- **Android → Windows**：采集手机内置麦克风，经 VB-Audio CABLE 提供给会议或录音软件；与 Windows 发送互斥，避免虚拟声卡回环。
- **Android 端**：接收 / 麦克风 / 参数 / 设置四页；免 root AudioTrack 与 root ALSA 兼容两种输出路线；跟随系统或手动切换夜间模式。
- **Windows 端**：系统托盘 + 本地浏览器 Web 控制台；支持捕获声卡与缓冲设置、自动发现、手机麦克风、开机自启和独立日志窗口。

## 下载

| 文件 | 用途 |
|---|---|
| `LAN-Audio-Receiver-APK-v1.0.0.apk` | Android 接收端与手机麦克风，内置可选 root ALSA helper |
| `LAN-Audio-Bridge-Web-v1.0.0-x64.zip` | Windows x64 便携包，解压后运行 `app/LanAudioBridge.exe` |
| `LAN-Audio-Bridge-Web-v1.0.0-arm64.zip` | Windows ARM64 便携包，使用 AnyCPU 托管程序集，在 ARM64 上由 .NET 运行时执行 |
| `LAN-Audio-Bridge-Setup-v1.0.0-x64.msi` | Windows x64 主程序原生 MSI：按用户安装、创建开始菜单和桌面快捷方式，由 Windows Installer 管理升级与卸载 |
| `LAN-Audio-Bridge-Setup-v1.0.0-arm64.msi` | Windows ARM64 主程序原生 MSI：相同功能与安装生命周期，供 Windows 11 ARM64 使用 |
| `LAN-Audio-VBCable-Driver-v1.0.0-x64.msi` | x64 虚拟声卡驱动启动器 MSI：检测 CABLE 设备；缺失时调用未修改的原厂安装程序 |
| `LAN-Audio-VBCable-Driver-v1.0.0-arm64.msi` | ARM64 驱动启动器 MSI：原样携带支持 Arm64 的官方 VB-CABLE Pack46，由原厂安装程序选择驱动 |

最新文件见 [GitHub Releases](https://github.com/luvhx/LAN-Audio-Bridge/releases/tag/v1.0.0)。

## 快速上手

### Windows → Android

1. 手机与电脑连接同一 Wi-Fi，用 USB/OTG 将 DAC 接到手机。
2. 安装并打开 APK。未 root 设备使用 **免 root / AudioTrack**；需要 root 路线时选择 **root / ALSA 兼容** 并授权。
3. 启动 Windows 端。托盘服务会自动在默认浏览器打开 `http://127.0.0.1:17865/`；关闭网页不会停止后台服务，点击托盘图标可重新打开。
4. 在 Web 控制台填写手机 IP 或点击自动发现，选择捕获声卡，点击 **保存并应用** 或 **开始发送**。
5. 手机显示 USB DAC 和接收状态后即可输出声音。

### 手机当麦克风

1. 在 Windows 控制台“手机麦克风”卡片点击 **开启麦克风**，或在手机底部 **麦克风** 页点击 **开启手机麦克风**；首次使用请允许麦克风权限。
2. 在会议或录音软件中选择 `CABLE Output (VB-Audio Virtual Cable)` 作为麦克风。
3. 在 Windows 点击 **停止麦克风**，或在手机端点击 **停止手机麦克风**。

开启手机麦克风会自动停止 Windows 发送；手机麦克风开启期间不能启动发送，停止后可恢复。

## 关键说明

- **环境**：Windows x64、Android 8.0+、VB-Audio Virtual Cable；Android 麦克风需要 `RECORD_AUDIO` 权限。
- **参数**：接收缓冲默认 200 ms（50/100 ms 为实验性低延迟档）；root ALSA 默认 `S32_LE / 48000 Hz`，其他格式与采样率以 DAC 实际支持为准。编码、缓冲、主题等更多选项见应用内“参数 / 设置”页和 Windows Web 控制台。
- **默认端口**：音频 UDP/TCP `4010/4013`，手机控制 `4011`，发现 `4012`，手机麦克风 TCP `4014`。
- **虚拟声卡驱动**：便携包与驱动启动器 MSI 携带原作者未修改的官方 `VBCABLE_Driver_Pack46.zip`（来源 `www.vb-cable.com`，donationware；官方包支持 x86/x64/Arm64）。运行对应架构的驱动启动器 MSI 后可从开始菜单打开 **VB-Cable 驱动安装**；若未检测到 CABLE，会以管理员权限启动原版 `VBCABLE_Setup_x64.exe`，由原厂安装程序完成驱动安装，可能需要重启。驱动启动器的界面和安装管理使用原生 MSI，但驱动本身未被重打包或静默安装。
- **兼容性**：APK 与旧 root 模块接口和端口相同，不能同时运行；使用 APK 前请停用旧模块。WASAPI 共享捕获不是独占/bit-perfect 输出，高位深和理论采样率不保证最终 DAC/HAL 原生支持。
- **安全**：项目使用自建开发签名；网络流未加密，仅用于可信家庭局域网，不应直接暴露到公网。

第三方组件与许可见 `THIRD_PARTY_NOTICES.md`。

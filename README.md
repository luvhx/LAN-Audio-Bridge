# LAN Audio Bridge

局域网双向音频：**Windows 声音 → Android 手机 USB DAC**；**Android 麦克风 → Windows 虚拟麦克风**。

## 下载

最新版见 [GitHub Releases](https://github.com/luvhx/LAN-Audio-Bridge/releases/tag/v1.0.0)。

- **Android**：`LAN-Audio-Receiver-APK-v1.0.0.apk`
- **Windows x64**：`LAN-Audio-Bridge-Web-v1.0.0-x64.zip`（便携）或 `LAN-Audio-Bridge-Setup-v1.0.0-x64.msi`（安装）
- **Windows ARM64**：`LAN-Audio-Bridge-Web-v1.0.0-arm64.zip`（便携）或 `LAN-Audio-Bridge-Setup-v1.0.0-arm64.msi`（安装）
- **驱动启动器**：`LAN-Audio-VBCable-Driver-v1.0.0-x64.msi` 或 `LAN-Audio-VBCable-Driver-v1.0.0-arm64.msi`

## 使用

### Windows → Android

1. 手机与电脑连接同一 Wi-Fi，用 USB/OTG 将 DAC 接到手机。
2. 安装并打开 APK。普通设备选 **免 root / AudioTrack**；root 设备可选 **root / ALSA 兼容**。
3. 启动 Windows 端，默认浏览器会打开 `http://127.0.0.1:17865/`；填写手机 IP 或自动发现，选择捕获声卡，点击 **开始发送**。

### 手机麦克风

1. 在手机 **麦克风** 页或 Windows 控制台开启，首次使用请允许麦克风权限。
2. 在会议或录音软件中选择 `CABLE Output (VB-Audio Virtual Cable)`。
3. Windows 发送与手机麦克风互斥；开启麦克风会自动停止发送。

## 注意

- Windows 端是系统托盘 + 本地 Web 控制台；关闭网页不会停止后台服务，点击托盘图标可重新打开。
- 若没有 CABLE 设备，先运行对应架构的驱动启动器 MSI。它使用原生 MSI 界面和管理流程，实际驱动仍由未修改的 VB-Cable Pack46 原厂安装程序完成（来源 `www.vb-cable.com`，donationware，支持 x64/Arm64）。
- root ALSA 需要授权；旧 root 模块与 APK 不能同时运行。WASAPI 共享捕获不是 bit-perfect，高规格取决于 DAC 与驱动支持。
- ARM64 Windows 包使用 AnyCPU 托管程序集，尚未在 ARM64 真机验证。
- 网络流未加密，仅用于可信局域网；项目使用自建开发签名。第三方许可见 `THIRD_PARTY_NOTICES.md`。

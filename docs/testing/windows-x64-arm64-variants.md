# Windows Release增加x64与ARM64构建变体

> 后续仅再次精简README并重建了便携包与主MSI；驱动程序与二进制未变。新产物哈希见`readme-short.md`。

日期：2026-12-27 14:05–14:20。

## 构建策略

用户选择Windows **x64 + ARM64** 两个构建变体。

- **x64变体**：继续使用当前x64原生托管PE（四个自有EXE均为`machine=0x8664`）。
- **ARM64变体**：使用Windows自带.NET Framework C#编译器将四个自有EXE重新编译为`/platform:anycpu`托管程序集：
  - `app/LanAudioBridge.exe`
  - `sender/LanAudioSender.exe`
  - `sender/LanAudioEndpoint.exe`
  - `sender/SetDefaultAudio.exe`
  - 源码仅包含托管代码、OS P/Invoke与COM调用，没有需要单独编译的C/C++自有原生组件。
  - NAudio.dll与Concentus.dll原本就是AnyCPU MSIL，两个变体共用。
- 因本机Framework `csc.exe`不支持`/platform:arm64`，ARM64变体采用标准**AnyCPU IL**，PE头为ILONLY MSIL，由64位.NET Framework在目标CPU上JIT执行；在Windows 11 ARM64上由ARM64运行时执行，而不是伪装成ARM64原生机器码。
- Windows Installer包本身分别编译为 `Platform=x64` 与 `Platform=arm64`，不是只改文件名。

## 驱动依赖更新

- 原先捆绑的VB-Cable Pack43不含ARM64驱动。为保证ARM64变体不是只有外层App可运行，更新为VB-Audio官方 **Pack46** 原包。
- 官方原包SHA-256：`BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90`，未修改、未重打包；仍由原厂`VBCABLE_Setup_x64.exe`完成实际驱动安装。
- Pack46内含ARM64驱动`vbaudio_cable64arm_win10.sys`及对应的Win10 INF，官方说明支持Windows XP–Win11、x86/x64/Arm64。
- 驱动启动器脚本改为校验并解压`VBCABLE_Driver_Pack46.zip`；仍检测本机CABLE，已安装时不重复启动驱动安装器。

## 产物与命名

| 产物 | 字节数 | SHA-256 |
|---|---|---|
| `LAN-Audio-Bridge-Setup-v1.0.0-x64.msi` | 839,680 | `5B6BEF10791FE272443AE7B5211C3A9620D6C4E80BB1D20541E3EC5B26F9FBA8` |
| `LAN-Audio-Bridge-Setup-v1.0.0-arm64.msi` | 835,584 | `48338F16B452AC4955226942195073D9B3258A09E0DEE352E83B9395EB969BAC` |
| `LAN-Audio-VBCable-Driver-v1.0.0-x64.msi` | 1,654,784 | `1C7A06B9CBE2BFA4E0420906A0441B37F256596D72D110040288E434A347F4B8` |
| `LAN-Audio-VBCable-Driver-v1.0.0-arm64.msi` | 1,654,784 | `8AB517D8505A058B9CDDD78A64E5AB875B8ADD96514A09F867328E72652FDEAD` |
| `LAN-Audio-Bridge-Web-v1.0.0-x64.zip` | 3,453,029 | `524D59AE4B380170CD72DB3403329FC9C54E3C4F94115BA4B147B985D789BD26` |
| `LAN-Audio-Bridge-Web-v1.0.0-arm64.zip` | 3,450,986 | `70DB2BAE08C7E0647C5755EF78CBE41972D07175B53EFEAC410F967F9FC97B0E` |
| `LAN-Audio-Receiver-APK-v1.0.0.apk` | 1,523,092 | `20D281B31BFAAAC0769A0DBF597F458736CA9C960D2F6D28EEB4CFFFE6A2A763` |

- 两个便携包根目录分别为`LAN-Audio-Bridge-Web-v1.0.0-x64`和`LAN-Audio-Bridge-Web-v1.0.0-arm64`，解压不会互相覆盖；均含更新README、第三方声明及Pack46原包。
- 主MSI产品名区分为`LAN Audio Bridge (x64)`与`LAN Audio Bridge (ARM64)`；驱动启动器同样带架构后缀。两架构使用独立UpgradeCode，防止误升级跨架构。
- 旧的无架构后缀Windows压缩包/MSI已从`dist`和发布仓库移除，避免下载者无法判断架构。

## 构建与静态验证

- 新增`.tools/build_arm64_managed.ps1`：用Framework `csc.exe`和`/platform:anycpu`编译四个自有EXE，显式引用Concentus所需`System.Runtime`门面程序集，发送器启用`/unsafe`。
- ARM64便携包内四个自有EXE均为MSIL/AnyCPU；NAudio、Concentus也为MSIL；没有任何自有x64 EXE。x64便携包内四个自有EXE仍为`0x8664`。
- MSI摘要模板实测：
  - x64主MSI与驱动MSI：`x64;2052`
  - ARM64主MSI与驱动MSI：`Arm64;2052`
- Windows Installer在x64测试机拒绝两个ARM64 MSI，返回错误`1633`（此安装程序包不支持此处理器类型），证明包平台限制生效而非改文件名。
- 两个便携包ZIP CRC检查通过，各19个条目；包内README为4,812字节并列出两架构文件，第三方声明与驱动校验均为Pack46。

## 运行验证与限制

- ARM64变体的AnyCPU程序在本机x64 .NET运行时上实际执行：
  - `app/LanAudioBridge.exe`启动成功，回环`/api/state`返回正常，枚举7个音频设备；证明重编译后的后端、NAudio、托盘启动路径可运行。
  - `sender/LanAudioSender.exe --help`退出码0并输出用法。
  - `sender/SetDefaultAudio.exe show`退出码0，实际列出CABLE输入端点，验证NAudio CoreAudio COM调用可运行。
  - `sender/LanAudioEndpoint.exe`无参数时正常输出用法并返回预期的2，程序集可加载执行。
- 最终x64 MSI安装/升级成功：主程序README为4,812字节，发送器含Concentus；驱动启动器安装Pack46且哈希匹配，检测CABLE已安装，`-Auto`退出码0不重复装驱动。安装后的主程序PID34912，回环API正常，发送器/手机麦克风关闭。
- **未在真实ARM64 Windows设备上运行**：本机是x64，无法执行ARM64 OS/驱动安装与真实音频链路。已验证ARM64 MSI平台元数据、AnyCPU程序集可执行性和x64上的运行降级验证；ARM64原生JIT性能、Windows on ARM的音频端点/虚拟声卡实际安装需在ARM64设备上复测，不能标记为已真机通过。

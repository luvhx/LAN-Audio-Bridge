# Windows安装器迁移到原生MSI框架

日期：2026-12-27 13:45–14:10。

## 范围与驱动许可

- 主程序改为真正的Windows Installer原生MSI，不再使用自定义WinForms自解压安装器。
- VB-Cable原包`readme.txt`明确允许原样分发，但禁止未经作者同意把驱动包集成到其它软件安装流程。用户确认采用“**主程序MSI + 驱动MSI启动器**”方案。
- 因此驱动部分使用独立原生MSI负责界面、安装登记、快捷方式和卸载；实际驱动安装仍由未修改的原厂`VBCABLE_Setup_x64.exe`完成。没有把INF/SYS重打包为驱动程序组件，也没有静默安装驱动。
- 主MSI不包含VB-Cable驱动包；便携包和独立的驱动启动器MSI分别按原样携带`VBCABLE_Driver_Pack43.zip`。原包SHA-256保持`66FD0A4D9F4896FF41632B7E3D53892C085C4561F53E8AE8D0F0BC10EEDD1CDD`。

## 主程序MSI

文件：`dist/LAN-Audio-Bridge-Setup-v1.0.0.msi`。

### 实现

- 使用WiX Toolset v3.14.1的`candle.exe`与`light.exe`编译为MSI；工具放在本机`.tools/wix314`，不进入发布包。
- `installer/wix/Product.wxs`定义标准Windows Installer产品、组件、功能、文件表、快捷方式表和卸载登记；使用内置`WixUI_InstallDir`界面，中文`zh-cn`资源，数据库语言2052、代码页936。
- 使用固定`UpgradeCode`、`AllowSameVersionUpgrades="yes"`和固定组件GUID；每个载荷文件声明`DefaultVersion="1.0.0.0"`，避免旧版无版本文件因“已修改”而跳过覆盖。
- 按用户安装到`%LOCALAPPDATA%\Programs\LAN Audio Bridge`，无需管理员权限，与旧安装器路径一致。
- 安装以下17个文件：README、第三方声明2份、Web后端及NAudio/图标、Web控制台3个静态文件、发送器8个文件。包含发送器所需的`Concentus.dll`；旧自定义安装器的payload清单曾遗漏该DLL。
- 创建开始菜单`LAN Audio Bridge`文件夹及程序快捷方式、桌面快捷方式；开始菜单和桌面目标均为安装目录的`app\LanAudioBridge.exe`。
- 安装前使用`taskkill.exe /F /T`终止`LanAudioBridge.exe`和`LanAudioSender.exe`，保证运行中覆盖升级。
- 迁移清理：删除旧`driver-wizard.exe`、`uninstall.ps1`，删除旧开始菜单“LAN Audio Bridge”和“虚拟声卡驱动向导”快捷方式，删除旧`HKCU\...\Uninstall\LANAudioBridge`自定义卸载登记。新版本只保留标准MSI卸载入口。
- MSI卸载移除全部安装文件、快捷方式和ARP登记；配置、日志等运行数据保留。

### 实测

- 覆盖安装到已有旧版自定义安装且托盘程序运行中的环境，`msiexec /i ... /qn /norestart`最终退出码0。
- 安装后核对17个载荷文件，SHA-256全部与源文件一致；运行中的旧进程已停止，随后可从安装目录启动新程序。
- 旧`driver-wizard.exe`、`uninstall.ps1`、旧卸载注册表键和旧快捷方式均已清除；新开始菜单/桌面快捷方式存在且目标、工作目录正确。
- 启动MSI安装的后端：PID44832，`/api/state`正常返回，`app.js`为16,037字节，发送器和手机麦克风处于停止状态，设备枚举7项。
- 主程序同时出现在Windows“应用和功能”中，`WindowsInstaller=1`，卸载命令为标准`MsiExec.exe /X{...}`；当前产品代码`{9AF91D57-C138-40E1-922C-BB615FD2D8DC}`。
- `msiexec /x ... /qn /norestart`实测退出码0：进程停止，开始菜单/桌面快捷方式移除，ARP登记消失；配置、日志保留。随后重新安装最终MSI并启动。

## 驱动启动器MSI

文件：`dist/LAN-Audio-VBCable-Driver-v1.0.0.msi`。

### 实现

- 使用WiX原生MSI产品与内置`WixUI_Minimal`界面，按用户安装，独立`UpgradeCode`和MSI卸载登记。
- 安装以下内容到`%LOCALAPPDATA%\Programs\LAN Audio Driver`：
  - 未修改的`VBCABLE_Driver_Pack43.zip`。
  - `driver-launcher.ps1`（UTF-8 BOM，兼容Windows PowerShell 5.1）。
  - 更新后的第三方声明。
- 创建开始菜单“VB-Cable 驱动安装”快捷方式，目标为系统PowerShell，参数调用已安装的`driver-launcher.ps1`。
- 交互式首次安装通过标准MSI自定义动作在`UILevel>=4`时启动脚本；脚本检测本机MMDevices注册表中的`CABLE Input`/`VB-Audio Virtual Cable`：
  - 已存在：不重复安装，静默动作直接退出；从开始菜单运行时弹出提示。
  - 不存在：校验原包SHA-256，解压到临时目录，以`RunAs`启动原版`VBCABLE_Setup_x64.exe`，由原厂安装器请求权限、展示条款并完成驱动安装。
- 静默安装或`/qn`不自动弹原厂UI，只安装MSI启动器和快捷方式。

### 实测

- `msiexec /i ... /qn /norestart`退出码0；安装目录3个文件与源文件哈希一致，原厂ZIP哈希保持原值。
- `driver-launcher.ps1 -CheckOnly`实际返回`VBCableInstalled=True`（本机已安装CABLE）；`-Auto`退出码0且未重复启动或修改驱动。
- 开始菜单快捷方式存在，PowerShell路径、脚本参数和工作目录正确。
- `msiexec /x ... /qn /norestart`退出码0：安装目录和快捷方式移除，ARP登记消失。随后重新安装最终驱动启动器MSI，当前产品代码`{6B385132-2F7E-4DE9-ADEF-9716DE82F93C}`。
- 本机已安装VB-Cable，因此没有在此机执行真实驱动重装，也没有验证“缺失驱动时UAC弹窗后完成原厂安装”的完整交互链；已验证原包完整性、检测分支、静默/自动分支、快捷方式和MSI生命周期。原厂安装调用路径与之前已实测能打开的原版安装程序一致。

## 构建、清理与文档

- 新增`.tools/build_msi_installers.ps1`：一次编译主MSI和驱动MSI，自动清理`.wixpdb`调试文件。本次使用WiX 3.14.1；`-cultures:zh-cn`，仅抑制已知的ICE61（同版本升级）和ICE91（按用户固定路径）检查，其余包验证通过。
- 退役并删除自定义`InstallerForm.cs`、`DriverWizard.cs`、`uninstall.ps1`、`payload.zip`、`build_installer_payload.py`和旧`LAN-Audio-Bridge-Setup-v1.0.0.exe`；发布仓库中的旧源码与旧EXE同步移除。
- README下载表改为主程序MSI和驱动启动器MSI，更新快速说明与驱动许可边界；第三方声明同步说明MSI启动器角色，便携包内README和声明已更新。
- 便携包仍包含APK、运行文件和原版VB-Cable原包；主MSI与驱动启动器MSI分别独立分发。

## 最终产物

| 产物 | 字节数 | SHA-256 |
|---|---|---|
| `LAN-Audio-Bridge-Setup-v1.0.0.msi` | 839,680 | `69948E7140B9049C0F365D8DB50C8CFCE35B65A71031222BF937D869AF2E088C` |
| `LAN-Audio-VBCable-Driver-v1.0.0.msi` | 1,470,464 | `287092F1048937A63A3172892CC5C7EF96FDC61F2EF7F528E16967DD823FF7F1` |
| `LAN-Audio-Bridge-Web-v1.0.0.zip` | 3,267,782 | `AE3C797EC2E1BD6BBB3D9FBCEC90FB3209CE85986A8E0AE802D03F4F42DA9281` |
| `LAN-Audio-Receiver-APK-v1.0.0.apk` | 1,523,092 | `20D281B31BFAAAC0769A0DBF597F458736CA9C960D2F6D28EEB4CFFFE6A2A763` |

## 最终本机状态

- 主程序MSI与驱动启动器MSI均已正式安装并出现在Windows“应用和功能”中。
- 主程序PID44832运行中，Web后端回环API正常；发送器、手机麦克风未开启。
- 驱动启动器检测到已有VB-Cable，未改动现有驱动。

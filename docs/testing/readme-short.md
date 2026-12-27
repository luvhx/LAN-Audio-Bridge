# README再次精简

日期：2026-12-27 14:18–14:21。

- 根`README.md`从53行、4,812字节压缩为**34行、2,112字节**。
- 结构改为：一句话定位、下载列表、Windows→Android与手机麦克风最短步骤、注意。
- 删除独立“功能”长表和重复说明；保留双架构文件名、Web地址、免root/root选择、CABLE Output名称、互斥行为、驱动许可边界、root模块冲突、ARM64真机限制和局域网安全提示。
- 新README同步进入x64/ARM64便携包及两个主程序MSI。
- 仅README变化；未改代码，驱动启动器MSI、APK、VB-Cable Pack46均保持原哈希。

| 产物 | 字节数 | SHA-256 |
|---|---|---|
| `LAN-Audio-Bridge-Web-v1.0.0-x64.zip` | 3,451,795 | `BB8CA9433BEDBE95406B3631F10A2588936C91D90507863ACBA8072E2F2FB276` |
| `LAN-Audio-Bridge-Web-v1.0.0-arm64.zip` | 3,449,752 | `32888F8E14850DE505AC4F5AA228072D9BC5D4F24C00C5852546D31C8208C1E4` |
| `LAN-Audio-Bridge-Setup-v1.0.0-x64.msi` | 839,680 | `CD5C9D386F578C27AE43DE52E343FC4E3B6578F28C8502740E0B63F8DE09EF3A` |
| `LAN-Audio-Bridge-Setup-v1.0.0-arm64.msi` | 835,584 | `D1744D297CA95B9D50D7DEFB71424913FFD88E4EB54B0520BDBC42ED0561F397` |

最终x64主MSI已安装，安装目录README为2,112字节、34行；后端启动正常，PID49824，发送器和手机麦克风关闭。

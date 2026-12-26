# Windows端安全中心式UI重构与状态文案清理

日期：2026-12-26 16:22–16:28。

## 结构重构（不再是顶部横排标签页）

- 原生WPF窗口保持DWM Win11圆角；默认宽度由960/800 DIP量级扩大为适合左导航的宽度，本机当前1920×1020显示环境下实际窗口1800×1012物理像素、日志记录1440×760 DIP；最小宽度920 DIP。
- RootFrame改为两列：
  - 左侧232px浅灰导航栏，含绘制的蓝色盾牌+白色锁孔品牌标识、应用名/副标题、垂直导航和底部本机服务状态。
  - 右侧为独立滚动区域，大号页面标题（状态与发送/运行日志/高级设置动态切换）、副标题、右上有状态badge、下面才是白色卡片内容。
- 垂直导航项为Segoe Fluent Icons（主页/文档）+中文标签；选中项淡灰底、蓝字、左侧3px蓝色竖条，悬停/按压中性灰反馈；底部安全锁icon和“本机音频服务 / 连接状态显示在右侧”。
- 内容卡片维持中性浅色、8px圆角/细边，无紫色渐变大阴影；默认蓝、Segoe UI Variable与Fluent Icons。
- 左边栏与右侧内容在Responsive宽度计算中分开处理；保留原所有按钮、输入框、事件、快捷键、轮询和接口不变。
- 旧隐藏的ResponsiveGrid/PhoneCard死界面仍未被启用；新增可见的“接收端缓冲”只读卡片位于状态与发送页底部，仍由手机App持写权限。
- 实际运行新后端：进程PID38020、Responding=True、原生界面加载成功；截图`windows-security-style.png`显示左侧导航、盾牌标识、白色卡片、在线接收端和接收缓冲只读信息。当前网络已变更为JiYunLai_2L，Windows通过新发现更新target到192.168.123.108；sender已停止，Xiaomi14当前无DAC且待root授权，因此截图状态为在线/未检测到USB DAC，本轮未改音频引擎。

## 状态说明去掉中点“·”

- `NativeDashboard.cs`所有32处中点已消除，界面中剩余0处；按语意改成逗号、空格或换行。
- 顶层状态现在例如：`已停止，S32，采集 20ms`、`接收端在线，未检测到 USB DAC`、`输出后端 root_alsa，接收状态 NO_USB`；缓冲显示仍为`200ms`与`9600帧`独立字段，不再用中点串联。
- 隐藏的旧控件文本、运输预设、指标格式、发现结果和托盘tooltip也同步去掉中点：
  - `LanAudioBridge.cs`发现列表version用双空格，dac/backend/route用中文逗号，错误详情不再中点。
  - `DesktopTray.cs`三条tooltip改用中文冒号。
- 源码检索Windows UI相关`app/*.cs`、`ui/DeviceDiscovery.cs`已无`·`字符。

## 去掉外部相关说明/品牌

- Windows界面不再直接展示系统枚举到的DAC品牌/型号：顶层在线摘要只显示`USB DAC 已连接`或`未检测到 USB DAC`；隐藏详情指标统一`USB DAC，卡N`；route设备只显示`root ALSA helper`，不再拼接原始output_device/品牌名。
- 发现列表detail改为`USB DAC 已连接/未检测到 USB DAC + 后端 + route`，不再带pcm_id型号；版本号与名称用空格分开。
- 后端日志“Link3/虚拟声卡”改为“虚拟声卡”。Windows UI中不再含Sukisu/Link3等静态外部产品说明；命名空间/内部协议及OS实际采样的设备名属于功能标识，不是说明文字，未强行改名。
- 本轮未改Android，也未恢复Windows控制手机参数的旧路径；接收端缓冲仍只读。

## 发布验证

- Windows后端重新编译并部署到本机安装目录，当前运行新EXE；源码/截图/报告进入便携包、安装包及Git发布。
- 视觉最终截图：`windows-security-style.png`（显示UI不再含中点、没有DAC品牌，显示当前在线状态和200ms/9600帧只读缓冲）。

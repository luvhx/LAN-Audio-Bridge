# Windows UI重构：参考 Sunshine 基地版视觉语言

日期：2026-12-22 21:14–21:25。

参考来源：AlkaidLab/foundation-sunshine（Sunshine基地版）公开仓库截图与控制面板说明：
https://github.com/AlkaidLab/foundation-sunshine
参考图：`assets/readme/panel-library.webp`（本地仅参考，不随产品分发）。

## 借鉴的视觉语言

- 壁纸取色感的浅紫/淡薰衣草渐变画布；
- 清爽白色大圆角卡片、细紫灰描边、柔和投影；
- 紫蓝色主强调色，激活导航为紫底白字胶囊；未激活为淡紫胶囊；
- 圆角输入框/下拉框/按钮，较大内边距；
- 顶部品牌图标放紫色圆角方块、细白描边状态胶囊；
- 页签使用图标+中文短标签（控制台/日志），内容仍为单一统一布局。

未引入游戏库/磁贴等无关功能，仅迁移视觉体系，保留LAN音频桥的轻量工具定位。

## 实现范围

- 重写WPF资源配色：Label/Input/Combo/Primary/Secondary/Accent/Card/NavTab/Switch。
- RootFrame渐变；顶部Header宽900 DIP居中与主体对齐，状态胶囊完整显示。
- UnifiedPanel仍最大900 DIP，截图在本机1536×864、高DPI环境下完整显示主要操作；纵向可滚动。
- 手机App仍是输出路线/参数唯一配置者；Windows仅发送端配置和只读状态。

## 验证

- 编译成功；旧XAML阅读器绑定字段保持兼容；
- 实际启动新版WPF窗口并截图`logs/windows-sunshine-ui.png`：浅紫渐变、紫胶囊页签、白色圆角状态/设置卡、输入框、自动发现按钮等正确渲染；
- 后端工作正常，截图后sender已停止；视觉改动不涉及音频传输路径。

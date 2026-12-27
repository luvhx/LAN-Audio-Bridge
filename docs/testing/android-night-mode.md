# Android夜间模式与跟随系统

日期：2026-12-27 12:25–12:32。

## 实现

- MainActivity新增实际主题解析，不再固定浅色：
  - `appearance_mode=system`：读取Android `Configuration.UI_MODE_NIGHT_YES`，默认跟随系统。
  - `light`：强制浅色，即使系统为深色。
  - `dark`：强制深色，即使系统为浅色。
- 在`super.onCreate`前调用`setTheme(Theme_Material_NoActionBar / Theme_Material_Light_NoActionBar)`，保证Activity和系统原生控件（Spinner弹层/AlertDialog等）使用匹配的基底主题。
- 新增深色调色板并以字段驱动全部自绘界面，替换所有硬编码浅色表面：
  - 背景RGB(15,17,22)、卡片(27,30,38)、正文(235,237,242)、次级文字(167,173,186)。
  - 强调蓝(76,155,255)、亮蓝文字(145,196,255)，按钮/选中项用深色on-ACCENT文字保证对比。
  - 深色状态下hero：正常绿(23,58,44)、等待琥珀(57,43,23)、错误红(74,36,41)。
  - 深蓝选中表面(24,48,79)、边框(62,106,166)、深色开关轨道/滑块、深色底部导航选中胶囊。
  - 浅色调色板保持原有外观。
- 系统栏图标随主题：浅色使用LIGHT_STATUS_BAR/LIGHT_NAVIGATION_BAR，深色使用浅色图标；edge-to-edge透明栏背景仍继承页面背景。
- 设置页新增“外观”卡片，“主题”下提供三项分段按钮：跟随系统 / 浅色 / 深色。点击写入`receiver_app_prefs`的`appearance_mode`后`recreate()`；`onSaveInstanceState`保存当前页索引，重建后仍停留在设置页。
- 未改编码/音频/网络/Windows/Web/安装器逻辑。

## Xiaomi14真机验证

- 新APK安装成功；起始系统`cmd uimode night`为no，默认偏好不存在按跟随系统显示浅色，四页/导航图标正常。
- 保持默认跟随系统，执行`cmd uimode night yes`：系统切到Night mode: yes后Activity自动重建为深色，无需操作App；截图`app-night-follow-dark.png`。
- 深色逐页实测：
  - 设置页`app-night-settings.png`：外观/跟随系统选中、两个设置开关、关于、红色重置按钮、底部导航均清晰。
  - 麦克风页`app-night-mic.png`：深色背景、琥珀状态卡、亮蓝操作按钮、选中麦克风图标/文字。
  - 参数页`app-night-params.png`：深色卡片、Opus/FLOAT32分段、正文与下拉箭头可读。
  - Spinner弹层`app-night-dropdown.png`：展开接收缓冲下拉，弹层为深色背景、浅色选项，不再是原生白色弹层。
- 手动覆盖测试：
  - 系统仍为night yes时点击“浅色”：App立即变浅色且保持在设置页，浅色选项蓝底高亮；`app-theme-light-override.png`。`am force-stop`后重新启动仍为浅色（系统仍night yes），`app-theme-light-restart.png`。
  - 点击“深色”：变深色且深色选项高亮；`app-theme-dark-override.png`。随后把系统改回night no，App仍保持深色；`app-theme-dark-overrides-system-light.png`。
  - 点击“跟随系统”（系统night no）：立即恢复浅色并选中跟随系统；`app-theme-follow-restored.png`。
- 最后通过root读取`receiver_app_prefs.xml`确认`appearance_mode=system`；其它既有auto_start/keep_screen_on偏好未被清除。

## 最终状态

- Xiaomi14系统Night mode恢复为no（与测试前一致），App偏好为`system`，所以当前界面为浅色并会继续跟随系统。
- 新APK已安装Xiaomi14；ReceiverService PID21020，route=audiotrack，无USB DAC等待中，errors0。未改变手机原有编码/路由偏好。
- Xiaomi6本次ADB无线调试端口未在线，未同步安装此版；APK与之前的Android构建使用相同签名和包名，可在其ADB无线调试可用后直接覆盖升级。

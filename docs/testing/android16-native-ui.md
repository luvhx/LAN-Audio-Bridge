# Android16原生方向重构：Material You动态色、DayNight、Edge-to-edge

日期：2026-12-25 18:48–18:56。

## 目标与范围

按Android16原生Material You/Expressive方向重构当前原生View界面。项目编译环境为android-34-ext12、targetSdk34，没有Android16 SDK/真机；因此这是使用当前公开平台API的Android16原生方向实现，不宣称在Android16设备或官方Compose Material3库上逐像素验证。

## 改动

- Manifest Activity主题从旧的`Theme.Material.Light.NoActionBar`改为平台`Theme.DeviceDefault.DayNight`，onCreate `requestWindowFeature(NO_TITLE)`隐藏Title/ActionBar；OEM默认控件/对话框随系统DayNight。
- 新增`applyPlatformMaterial()`，无用户主题引擎、无主题选择UI、无自定义prefs。
- API31+读取公开平台动态色：
  `system_accent1/2/3_*`与`system_neutral1/2_*`；
  映射primary/onPrimary/primaryContainer/onPrimaryContainer、secondary/tertiary对应角色、surface/onSurface/onSurfaceVariant/outlineVariant、surfaceContainer导航等。
- 深色：primary=accent1_200、container=accent1_700、background=neutral1_1000、card=neutral1_900、nav=neutral1_800等；浅色用600/100/50/0等角色。状态绿/橙/错误容器同样按明暗可读性选择。
- API26–30没有system_accent资源时回退baseline M3紫色调色板。
- 系统UI_MODE_NIGHT变化由系统重建Activity并重新取色；不提供App内手动明暗/强调色选择。
- 清除Sukisu主题/液态玻璃字段和Switch；`receiver_app_prefs`不再生成theme/glass键。

## Android原生交互/窗口

- Edge-to-edge：透明状态栏/导航栏；API30+ `setDecorFitsSystemWindows(false)`，API29+关闭系统栏对比遮罩。
- `OnApplyWindowInsetsListener`读取系统栏/挖孔Insets，为根容器设置top/bottom padding；页面/底栏位于安全区域，不压入手势条。
- 状态栏/导航图标颜色随systemDark切浅/深。
- 按钮和选项背景改用Android `RippleDrawable`（主题明暗对应水波纹），保留原生View按压反馈。
- 保留Material浮动导航的弹性指示器/按压缩放及原三页功能；移除此前固定紫色调色板。

## 真机验证

- 最终APK编译并安装Xiaomi6（Android版本低于16，系统当前Night yes）。
- `android16-native-dark.png`：系统深色，平台动态色给出青蓝primary/浅紫tertiary，root选中卡淡紫、其他自动/免root为深青tonal块；黑背景、白文字、边缘状态栏图标白色；底栏深surface+青蓝胶囊，edge-to-edge顶部/底部无重叠。
- 临时`adb shell cmd uimode night no`切系统浅色：`android16-native-light.png`显示完全不同浅色OEM调色板（薄荷青/蓝灰），白底深字、深青primary胶囊和深色状态栏图标；随后已恢复原系统`night yes`。
- `android16-native-dark-app.png`：系统深色应用页，无主题/玻璃设置，Ripple控件为原生View，Switch选中为动态青蓝、未选灰；等待root授权临时Toast消失后重截。
- 最终App停在开始页；Xiaomi6 PID28972，Link3 root ALSA RUNNING/errors0/underruns0；Windows sender=false。系统Night恢复yes。
- 清除旧`receiver_app_prefs`后未产生主题/玻璃偏好；界面不再读取旧theme键。

## 边界

- 不是官方Compose Material3/Material3 Expressive库，也没有在Android16真机/ SDK36上验证；是当前平台公开API可达到的动态Material You原生外观、DayNight、Edge-to-edge和Ripple。
- 动态色由当前OEM/壁纸决定；不同Android厂商/壁纸会不同，API<31回退baseline M3。
- 仅界面/主题/窗口层改动，传输协议、编码参数与接收逻辑未改。

## 改用Xiaomi14复测（18:55）

- Xiaomi14已通过无线ADB上线：设备`houji / 23127PN0CC`，IP192.168.123.105，ADB TLS端口39005；系统实际为 **Android 17 / SDK 37**，分辨率1200×2670。比Android16更新，因此用真实新版系统检查原生动态色与窗口适配。
- 安装最终APK后清除旧测试数据，授权通知，平台主题（App已启动时状态栏/动态岛由HyperOS显示）。实测系统Night no（浅色）与临时Night yes再恢复no。
- `xiaomi14-android17-native-light.png`：Android17浅色，Material You从系统动态色得到绿色系：自动primary深绿、免root secondary浅绿、root tertiary黄绿，白卡片/深字、绿色导航指示胶囊。状态栏/动态岛与底部手势区不遮挡App内容。
- `xiaomi14-android17-native-dark.png`：Android17深色，黑背景白字，primary浅绿、容器深绿/橄榄色，选中导航浅绿底深字；窗口图标/手势条适配正常。
- `xiaomi14-android17-app.png`：Android17应用设置页实机截图，无旧主题/玻璃控制，紫色旧build已被动态绿替换；选中Switch动态primary。
- 测试后Xiaomi14已恢复Night no（原状态）。当前DAC仍物理连接Xiaomi6，Xiaomi14没有USB DAC：
```text
version=1.0.0-apk, PID18103, engine=audiotrack
status=等待USB DAC插入, state=NO_USB, errors0
supported_wire_formats=opus,pcm8,pcm16,pcm24,pcm32,float16,float32,float64
route=auto, codec=opus
```
  因此Xiaomi14验证的是最新系统上的UI/动态色/DayNight/Edge-to-edge/参数状态，未声称进行PCM/FLOAT实际出声；这需要把DAC接到Xiaomi14后再测。
- `xiaomi14-android16-ui-dark.png`为首次启动权限弹窗时误命名截图，实际浅色带弹窗；已保留但不要作为最终展示。最终展示使用上述`xiaomi14-android17-*`三张。

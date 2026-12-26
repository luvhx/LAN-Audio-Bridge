# Material 3 Expressive 界面替换主题系统

日期：2026-12-25 18:34–18:48（接在主题/玻璃构建之后）。

## 移除

- 删除MainActivity内Sukisu式动态主题引擎`applyThemeFromPrefs`及5套浅/深色强调色逻辑。
- 删除第三页“主题与外观”整张卡：显示模式、强调色按钮、当前主题摘要不再存在。
- 删除“液态玻璃底栏”设置及其Switch/光晕高光/流动动画；`theme_mode`、`theme_accent`、`liquid_glass`不再读取或展示，旧测试app偏好已从手机清除。
- 状态栏恢复固定浅色主题的深色文字/图标。

## 最新Material风格（M3 Expressive方向）

依赖限制：项目为纯Android javac/aapt2无Gradle依赖，未引入androidx.compose.material3/Google Material Components库；用原生View/ColorStateList实现M3 Expressive视觉与运动语言，不宣称官方组件库逐像素复刻。

- M3 baseline浅色surface：背景#FEF7FF、近白#FFFBFE卡片、近黑onSurface#1D1B20；紫色primary#6550A4、onPrimary白、深紫secondary文字#4A3278、薰衣草#E8DEF8 surfaceVariant、outlineVariant#CAC4D0。
- 圆角卡片、完全圆角胶囊按钮/Spinner选择、大标题和留白。
- 第一页运行路线使用Expressive tonal色块区分：
  - 自动选择：浅紫primaryContainer，选中为紫primary；
  - 免root AudioTrack：灰紫secondaryContainer，选中为柔紫褐secondary；
  - root ALSA：粉色tertiaryContainer，选中为玫棕tertiary。
  未选和选中都使用对应onContainer/onActive高对比文字。
- 状态成功/警告/重置错误采用紫调主题下清晰可读的绿/橙/红tonal文字与错误容器。
- Switch改用ColorStateList：选中紫色thumb在浅紫track上；未选灰thumb；前次系统默认青绿色不再混用。
- Spinner保持动态主题文字（其实固定Material onSurface）与浅色下拉背景。
- 底部导航：浅紫surfaceContainer胶囊、选中项实心紫primary胶囊白字、未选中onSurface字；不再有玻璃/光晕/高光。
- 保留原生spring感交互：指示胶囊560ms Overshoot滑动、标签按压缩放0.90/460ms回弹、触感反馈。

## 真机验证

- 最终APK编译、安装Xiaomi6成功，清除上一版`receiver_app_prefs`；验证该文件不复存在（无theme keys/glass开关）。
- `material3e-page1.png`：浅色M3首页；根路线三组tonal色块，root当前选中玫棕，底部紫指示胶囊与浅紫M3导航容器。临时root授权Toast在首次截图出现，已等待消失后重截，最终图中无Toast。
- `material3e-page3.png`：应用设置不再存在“主题与外观”/液态玻璃条目；紫色Switch thumb选中可辨，未选保持亮屏为灰thumb。卡片/标题/导航统一Material调色。
- 实际切到应用页再返回开始页，Link3 root ALSA仍运行，界面切换未停服务。
- 三页结构和全部已有参数/路线/应用功能保持；只改表现层，不改传输协议。

## 最终状态与发布

- 新APK已安装，旧主题偏好清除；shared_prefs目录仅剩ReceiverService的receiver_preferences.xml，无旧receiver_app_prefs主题/玻璃键。默认APP行为（自动启动、诊断、触感true；亮屏false）保持。
- 最终设备：Xiaomi6 PID25982，engine=root_alsa，DAC=Link3，state=RUNNING，errors0/restarts0/underruns0；Windows target192.168.123.113，wire=s32，sender=false。最终停留在“开始”页。
- 原Miuix/主题测试截图与报告保留作历史，不是当前UI。

## 边界

- 材质视觉为原生View的Material3 Expressive方向实现，不是Compose/Material Components官方库集成。
- 固定浅色Material配色，不提供暗色/强调色/主题选择，按“去掉当前主题系统”执行。
- 未改网络/参数逻辑或重新验证AudioTrack理论格式。

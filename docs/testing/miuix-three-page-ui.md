# Android界面重构：Miuix风格、三页布局、液态玻璃底栏

日期：2026-12-25 18:21–18:30。

## 视觉与导航

- 全部仍在`MainActivity.java`中用原生View实现，不新增第三方库/主题依赖。
- Miuix/澎湃风格：近白暖灰底、白色26dp圆角卡片、大标题、蓝#2C7BFF强调色、胶囊按钮、宽松留白、设置Switch。
- 三页独立ScrollView，通过浮动底栏切换，各页保留各自滚动位置：
  1. **开始**：顶部“声音，自由连接”；“运行方式”三张大卡片（自动 / 免root AudioTrack / root ALSA）在第一屏即可见，选中项蓝底白字；下方实时状态卡、诊断、启动/停止。
  2. **参数**：当前方案摘要、编码/路线面板（沿用全部已有参数逻辑）、Spinner手势防误写保护。
  3. **应用**：外观与交互、接收行为、关于、重置。

## 液态玻璃底栏

- 底部浮动70dp胶囊，三标签“开始/参数/应用”，选中项有单独高光玻璃胶囊；淡蓝白渐变、白色描边、lift阴影。
- `glassSheen`为移动的柔和高光：ValueAnimator 5.2秒往返，位置/透明度渐变；API31+对高光层用RenderEffect模糊，旧版本渐变仍工作。
- 为保证覆盖可滚动文字时可读，采用接近/完全遮底的乳白磨砂渐变，而非让正文穿透；高光层半透明并有折射感。没有真实抓取背后像素做高斯模糊（Android应用内View无通用backdrop blur），所以是原生视觉模拟的液态玻璃，不是系统级实时背景模糊。
- “应用→外观与交互→液态玻璃底栏”可关：关闭后变纯白实体胶囊，蓝软选中底，高光动画取消。真机实际点击验证开关持久化：`liquid_glass=false`为实体底栏截图`miuix-page3-solid-nav.png`，再次开启恢复true。

## 第三页真实功能设置

偏好保存在独立`receiver_app_prefs`：

- `liquid_glass`默认true：控制底栏玻璃效果与动画。
- `haptic_feedback`默认true：导航/路线/编码/按钮轻触反馈。
- `show_diagnostics`默认true：首页详细诊断显隐（关闭仍保留主状态与route）。
- `app_auto_start`默认true：打开界面时自动启动接收；关闭需手工开始。
- `keep_screen_on`默认false：仅Activity可见时加FLAG_KEEP_SCREEN_ON，离开释放。
- 重置全部设置：带确认对话框，清App路由/接收参数与App偏好，重载+重载服务+Activity重建。
- 关于：显示版本1.0.0、Android8+、局域网/不采集麦克风/不上传隐私说明。

## 真机验证

- 最终APK编译成功，安装到Xiaomi6（ADB端口43042）。
- 实际触摸底栏三个标签切换，截图：
  - `miuix-page1.png`：第一页Miuix大标题、root/非root三选、底栏玻璃。
  - `miuix-page2.png`：第二页参数摘要与ALSA参数/Spinner，底栏“参数”高亮。
  - `miuix-page3.png`：第三页开关/应用设置，底栏“应用”高亮。
  - `miuix-page3-solid-nav.png`：关闭液态玻璃后的纯白底栏。
- 实际点击液态玻璃Switch两次，私有偏好最终恢复`liquid_glass=true`；截图/Switch状态与代码行为一致。
- 切换期间Link3 root ALSA接收保持：最终PID10225，engine=root_alsa，RUNNING，errors0，underruns0；Windows sender=false。界面重构未破坏现有数据面/参数处理。

## 边界

- 本轮未逐一点击第三页所有Switch（仅液态玻璃真机切换）；触感、自动启动、常亮、诊断开关均为直接Android API/偏好实现，编译通过。
- 液态玻璃不是系统级背景高斯模糊；API31以下的RenderEffect模糊不可用，仅保留渐变/动画。
- 此构建保持此前完整位深/采样率选项，未新增/改变传输协议；新APK的PCM8/FLOAT16等实际AudioTrack出声仍未验证，原因同前（Xiaomi6 HAL不枚举DAC）。

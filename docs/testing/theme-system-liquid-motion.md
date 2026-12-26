# 主题系统与苹果式液态玻璃动效

日期：2026-12-25 18:34–18:40。

## 主题系统（类似 Sukisu：模式与强调色独立）

第三页顶部“主题与外观”卡：

- 显示模式：跟随系统 / 浅色 / 深色。跟随系统读取`Configuration.UI_MODE_NIGHT_MASK`；深色同时切换状态栏/导航栏图标为浅色。
- 强调色主题5个：晴空·蓝（默认）、曜白·黑白、樱雾·粉、薄荷·青、暮紫·紫。
- 每个强调色在浅色/深色各有对应调色板：accent/accentDark/onAccent/idle/状态绿橙/警告/停止中性按钮、卡片、背景、文字、线、底栏玻璃和内部光晕。
- 所有主要控件改用动态调色板：Miuix大标题、卡片、路线选项、参数摘要、启动按钮、状态颜色、警告、重置按钮、Spinner文本/下拉背景、Switch所在页面、底栏标签等。修复深色主题下Spinner默认黑字不可读。
- `theme_mode`、`theme_accent`保存在`receiver_app_prefs`，选择后`recreate()`即时应用；接收Service保持运行。重置全部设置恢复跟随系统/晴空/液态玻璃开。

## 苹果式液态玻璃动效（原生View实现）

- 底栏保留三标签和乳白/淡蓝乳白磨砂渐变。选中项改为独立`navIndicator`高光胶囊，不再把背景画在每个Button。
- 点击标签时选中胶囊使用`OvershootInterpolator(0.82)`、560ms弹性滑动到新位置；标签文字颜色/字重同步切换，过渡中间截图显示胶囊在参数位置。
- 按下标签缩至0.90（110ms），抬起使用`OvershootInterpolator(1.6)`、460ms弹回；触感反馈可选。
- 底栏内部两团径向强调色光晕`glassBlobA/B`，6200ms往返的AccelerateDecelerate Liquid动画：沿底栏横移、上下弧线漂浮并同步缩放（1.0→约1.18/1.24）。
- 可移动高光`glassSheen`横移并改变透明度；API31+仅对高光View应用RenderEffect模糊，光晕采用径向渐变软边避免矩形裁剪。API<31不使用RenderEffect。
- 关闭液态玻璃后：实体白/深色胶囊、无标签按压缩放/高光动画，指示胶囊仍静态显示当前页；开启后恢复。
- 动效为原生视觉模拟，不抓取背后窗口内容做Apple系统级实时折射/backdrop blur。这里的“苹果式”指弹性、流动高光、半透明胶囊的交互观感，不宣称系统级液态玻璃API。

## 真机实测

最终APK编译、安装Xiaomi6成功；以下截图为实际界面：

- `theme-system-dark.png`：系统当前深色，默认跟随系统→晴空深色首页；白色大标题、蓝色卡片/光晕。
- `theme-system-dark-app.png`：深色“应用设置”页，显示当前“晴空·跟随系统→深色模式”、模式/强调色按钮、底栏蓝色光晕。
- `theme-sky-light.png`：实际点击“浅色”后重建为晴空浅色首页，偏好`theme_mode=light`。
- `theme-light-app.png`：浅色应用设置页。
- `theme-rose-light.png`：实际点击“樱雾·粉”后重建，粉色强调、标题、路线IDLE、底栏光晕全部切换，偏好`theme_accent=rose`。
- `theme-violet-dark.png`：通过持久化偏好设置`dark+violet`后重启，验证深紫主题首页。
- `theme-violet-dark-params.png`：最终APK深色参数页，Spinner选中值已可读；截图时有root授权toast临时遮挡底栏，不是UI元素。
- `theme-glass-transition.png`：实际点击参数标签后截取，参数页已显示且选中胶囊/文字在参数位置。
- 多次主题recreate与底栏切换后Link3 root ALSA仍RUNNING：最终PID21011,stats RUNNING/errors0/restarts0/underruns0；Windows sender=false。

## 边界

- 实测了system暗/明、sky浅色、rose浅色、violet深色；mono/mint与其余组合由同一调色板代码生成，未逐一截图或主观评审。
- 动画为真实ValueAnimator/View animator，已真机页面切换稳定；没有屏幕录像或逐帧fps测量，不能量化动画帧率。
- Theme static palette在同一进程重建Activity前更新；系统深色切换时Activity默认重建会重新读取mode。接收服务独立进程组件不受主题影响。
- 不改传输协议/参数默认；理论PCM/FLOAT真机解码边界同前。

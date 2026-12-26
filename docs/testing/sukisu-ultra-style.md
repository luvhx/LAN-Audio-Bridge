# 在Xiaomi14对比Sukisu Ultra并改为其风格

日期：2026-12-25 18:57–19:05。

## 实际参照

- Xiaomi14已安装`com.sukisu.ultra`，启动后只查看其首页与设置页的视觉语言；没有采集/修改其root、模块、授权数据。误截到的一张超级用户页面截图已立即删除，不进入报告或发布包。
- Sukisu首页：无英文eyebrow，大号普通字重“SukiSU”标题；浅灰背景；绿色圆角状态hero（工作状态/版本等）；下面白色大圆角信息卡，黑标题+灰说明/数值行。
- Sukisu设置：大号“设置”；白色大圆角分组卡；每行左侧黑图标、黑标题、灰说明、右侧蓝色开关/灰色值/chevron；底部浮动白色胶囊导航，未选黑色标签，选中灰色椭圆内蓝色图标与蓝字。
- 仅模仿公开可见布局/配色/层次，不复制其名称、图标资产、代码或徽标。

## 本App重构

- 固定浅色Sukisu-like palette，移除上一版Material You壁纸动态绿/深色自动配色：
  `BG #F6F6F8 / CARD白 / TEXT#141418 / MUTED#777982 / ACCENT#1976FF / LINE#ECEDF1`等；不再调用system_accent取色。
- 所有页面移除英文全大写eyebrow；`heroHeader`改单行大号34sp普通字重标题+灰色副标题。首页标题“LAN Audio”，参数“传输参数”，应用“应用设置”。
- 首页顺序改为Sukisu式：
  1. 大标题+灰说明；
  2. 状态hero，运行正常绿色/等待琥珀色。工作正常显示“工作中”，否则显示真实`ReceiverService.phase`；实际后端写在hero下；
  3. 启动/停止圆角按钮（蓝/灰）；
  4. “运行方式”白卡内三行单选列表：`○/●`标记、选中浅蓝底+蓝色边/文字，未选白底黑字；去掉彩色tonal块；
  5. “连接详情”白卡，灰说明/诊断（可按偏好隐藏详情）。
- 应用页维持白分组卡、标题/灰说明和右侧Switch；选中Switch变成Sukisu亮蓝，未选灰；应用说明更新为参考Sukisu Ultra简洁卡片列表。
- 底部导航：白色浮动圆角胶囊；指示胶囊改为浅灰（非实心主题色），选中标签亮蓝、未选黑；按压弹性/560ms滑动保留。去掉任何玻璃光晕。
- 保留Edge-to-edge透明系统栏/手势区避让和原生Ripple（只是原生触感，不是Sukisu代码）。

## Xiaomi14实际验证

- 新APK编译、安装到Xiaomi14；设备Android17/SDK37 1200×2670，系统浅色。
- `sukisu-style-x14-home.png`：浅灰底、大号LAN Audio普通标题、等待DAC浅琥珀hero、蓝启动/灰停止、白色“运行方式”卡三行radio、白色“连接详情”、白色浮动底栏灰选中+蓝字。与Sukisu Ultra参考首页/设置层次明显一致。
- `sukisu-style-x14-app.png`：白分组卡+蓝Switch（未选灰）+底部白胶囊。
- `sukisu-style-x14-params.png`：参数页同样风格。
- 测试后最终Xiaomi14状态：PID21600, engine=audiotrack, route=auto, status=等待USB DAC插入, state=NO_USB, errors0。当前Link3仍接在Xiaomi6，未在Xiaomi14测试真实音频；待DAC接入后绿色“工作中”条件为`ReceiverService.active && usbReady`。
- 无外部Material/Compose库，全部仍是原生View。

## 边界

- 视觉参照基于Sukisu当前浅色界面，未复制其主题设置/全部自定义选项，也没有复制品牌图标；本App使用自有的三标签与符号。
- Sukisu截图仅作本地参照，不随发布包分发；不使用其中任何私有内容。
- 不改编码/网络/接收逻辑；固定浅色Sukisu-like，不再跟随系统深色。

## 19:04 状态说明标点调整

- 用户要求状态说明不要用中点`·`连接。MainActivity和ReceiverService中所有用户可见的`·`已清除（源码检索无结果）。
- 标题副文案/路线/关于改用`/`或中文逗号；状态hero改为括号或换行：`实际后端：AudioTrack（免root）`下一行`未检测到 USB DAC`。
- 输出详情/方案摘要用冒号、斜杠和换行；多项计数改为中文标签+全角空格：`欠载：0　　PLC：0　　错误：0`，不再靠标点分隔。
- ReceiverService的root ALSA/正在接收/音频焦点文案也同步去掉中点，通知文案改中文逗号。
- 最终APK重新安装Xiaomi14并刷新`sukisu-style-x14-home.png`、`sukisu-style-x14-params.png`、`sukisu-style-x14-app.png`。截图中实际可见无中点分隔，Xiaomi14 PID23749、等待USB DAC、errors0。发布构建与截图同版本。

## 19:07 运行方式、底栏图标和第三栏名称

- 移除“自动选择”及自动回退逻辑。ReceiverService默认route从`auto`改为`audiotrack`；旧保存`auto`/无效值归一为`audiotrack`；`ACTION_RELOAD`只使用显式免root/root选择，不再读last_successful_backend来自动切换。root和免root为同等级互斥单选项，不再互相回退。
- 开始页运行方式只保留两张白卡单选行：默认`● 免 root / AudioTrack`与`○ root / ALSA 兼容`；`chooseRoute`只会写audiotrack/alsa。ReceiverService旧ACTION_START_AUTO常量仅为兼容保留，实际读取显式route或默认非root。
- 第三栏底栏文字、页面标题、内容描述、段尾说明从“应用”改为“设置”；控件/主题逻辑仍未引入。
- 底栏图标换成语义更贴合的Unicode文本符号：开始=房子`⌂`，参数=滑杆/列表`☰`，设置=齿轮`⚙`；用Spannable RelativeSizeSpan放大到约22sp（约标签1.95倍），标签12.5sp。选中灰色椭圆/蓝字与弹性动画保持。
- 重新构建并安装Xiaomi14；API确认cleartext route=audiotrack，state=NO_USB，errors0（无DAC物理连接）。最终UI截图因Xiaomi14随后进入安全锁屏无法重新捕获，不能用黑屏/旧版截图冒充最终；最终发布以源码和构建为准。

# 去掉触感反馈、隐藏诊断开关和外部相关说明

日期：2026-12-25 23:06–23:10。

## UI/功能调整

- 删除“触感反馈”Switch及`haptic_feedback`读取逻辑；删除`tapFeedback()`、`HapticFeedbackConstants`导入和所有点击调用（启动/停止、route、codec、Switch、重置）。
- 删除“显示详细诊断”Switch；`metrics`（连接详情）始终显示，不再读取`show_diagnostics`。接收结束/停止等状态仍保留诊断信息，这不是关闭入口。
- 升级时主动从`receiver_app_prefs`移除已废弃键`haptic_feedback`、`show_diagnostics`及旧主题/玻璃键`theme_mode`、`theme_accent`、`liquid_glass`；只保留真正仍生效的设置。
- 应用页现在从“接收行为”卡开始，只保留打开界面自动启动、界面打开保持亮屏、关于、重置。

## 去掉外部相关说明/品牌展示

- 删除ALSA说明中特定DAC型号的实测/建议文案，改为通用“实际支持取决于DAC和驱动，不支持的组合可能使helper退出，请切回默认S32_LE/48k”。
- 删除关于页中外部UI风格参考、第三方库/Android版本/原生框架宣传，改为“LAN Audio Receiver 1.0.0 / 局域网音频接收端 / 只接收局域网内Windows发送的音频。不采集麦克风，不上传云端。”
- 设置页副标题从“触感、诊断和接收行为”改为“接收行为与关于”。
- Android界面显示连接设备时统一称`USB DAC`，不再直接展示系统枚举到的具体硬件品牌型号（root hero/详情和AudioTrack路由均如此）；内部仍使用真实DAC id/card/format完成路由，API诊断仍保留真实系统名称，不影响功能。
- 应用用户可见文案中不再含Link3或Sukisu等外部名称；内部helper二进制路径/发现协议中的历史`link3`标识是运行协议必需，不是界面说明，不改名以免破坏兼容。
- 历史测试报告保留当时真实硬件/测试背景；README当前功能说明不再以外部产品命名。

## 真机验证

- 最终APK编译成功并安装到Xiaomi14。
- Link3连接root ALSA启动成功：PID29085，route=alsa，engine=root_alsa，RUNNING，errors0/restarts0/underruns0，格式S32_LE/48000；界面hero显示“工作中 / root ALSA（USB DAC）”，详情显示“USB DAC（hw:1,0）”，不再出现具体品牌。
- `app-clean-settings-home.png`：首页运行正常，无外部品牌/说明。
- `app-clean-settings-page.png`：设置页只有“接收行为与关于”；触感、显示详细诊断、主题/玻璃等旧Switch均无，诊断详情始终可见。
- 真机私有偏好查询仅剩`app_auto_start=true`、`keep_screen_on=true`，旧haptic/show_diag/theme/liquid键已被清理。
- 改动仅Android界面与偏好清理，不改音频编码/接收/诊断数据。

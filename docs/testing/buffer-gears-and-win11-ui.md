# 缓冲50/100ms挡位与Windows 11原生风格界面

日期：2026-12-26 03:12–03:24。

## Android缓冲挡位

- “接收缓冲目标”增加两项，顺序为：`50 ms（实验）`、`100 ms（实验）`、`200 ms`、`300 ms`、`500 ms`、`800 ms`、`1000 ms`；默认仍200ms。
- 参数页说明明确：接收缓冲目标同时用于免root AudioTrack和root ALSA；50/100ms为实验性低延迟，可能出现欠载/爆音。
- `ReceiverService`范围从200..1000放宽到50..1000（读取偏好、AudioTrack目标、HTTP `/api/config`、root helper命令行统一）；root ALSA启动不再固定`-t 200`，改用当前目标值。
- 通过HTTP配置修改目标时同步写入SharedPreferences与`preferredReceiverLatencyMs`；root路线设置变更由监控线程安全重启helper使用新`-t`，不需要用户重开App或切路线。AudioTrack路线仍关闭当前连接让新目标生效。
- root状态API现在返回真实目标`latency_ms`/`receiver_latency_ms`与按目标/采样率计算的`buffer_frames`，不再固定200ms/9600。

### 真机验证（Xiaomi6 + Link3 root）

- 最终APK安装到Xiaomi6、Xiaomi14；Xiaomi6默认仍`route=alsa`、root ALSA、S32_LE/48000、PID15452、errors0/restarts0，latency200ms/buffer9600帧。
- App下拉框截图`app-buffer-dropdown-xiaomi6.png`可见新增的50ms（实验）与100ms（实验），其余原档位保留；截图为真实Xiaomi6界面。
- 通过手机`/api/config latency_ms=50`后4秒：目标与preferred均50、buffer_frames=2400、状态RUNNING；实际helper命令含`-t 50`。随后恢复200，helper自动换回`-t 200`。
- 最终构建再次验证`latency_ms=100`后API latency100/buffer4800/preferred100，恢复200后latency200/buffer9600/preferred200。
- 50ms真实WAV短烟测约9秒：helper ALSA实际建立`S32_LE/48000/2ch, buffer_size=2400帧, period_size=600帧, period_time=12500us, start_threshold=2400`；三次采样状态RUNNING、helper日志实际underrun0、helper_restarts0。仅证明新档位能用，不代表长时稳定；上一轮实测100/110/120/140ms均有间歇性欠载，默认仍200ms且原评估结论不变。
- Xiaomi6 AudioTrack路线仍不枚举USB DAC，因此50/100ms的免root AudioTrack真实输出未在该机验证；代码已取消200ms人工地板并把同一目标传给AudioTrack，实际硬件HAL可能抬高最低buffer，API会报告实际buffer_frames。

## Windows端：Win11 Fluent/WinUI设置页式原生风格

仍是原生WPF桌面窗口（无WebView/无第三方UI库），重做视觉与控件：

- DWMWin11原生窗口圆角（DWMWA_WINDOW_CORNER_PREFERENCE=ROUND）和浅色caption主题；中性浅灰#F3F3F3背景，去掉原紫色渐变、半透明玻璃大圆角、卡片大阴影。
- 字体改为Segoe UI Variable Text/Display + Segoe Fluent Icons；正文与标题字重、大小、间距按Win11设置页层级整理。
- 默认系统强调蓝#0067C0；主要按钮蓝底白字、次要按钮浅灰底细边框、输入框白底细灰边、焦点蓝；危险/成功/警告采用Windows可读色。
- 卡片圆角8px、细#E5E5E5边框、#FCFCFC底；按钮/输入框/预设/下拉菜单圆角4px、WinUI式紧凑高度32/36；分隔线1px；导航改为透明底、选中淡蓝nav pill+蓝字；开关改为40×20轨道/12px滑块。
- 清除紫彩标题卡片；标题/图标/状态badge改为简洁设置页头部（蓝底波形icon40px、标题Segoe UI Variable Display 24、灰色副标题、右侧状态badge）。
- 保留原功能/控件名称和事件：控制台/日志、目标IP/UDP端口、自动发现、捕获声卡、采集Buffer/WASAPI格式匹配、默认输出切换、保存/启停/测试音、日志等。
- 发现旧“发送端/接收端”双卡仍留在XAML但整块被Collapsed且新统一页已替代；未恢复那套死界面。新增一个可见的“接收端缓冲”只读卡片在统一页底部，显示手机当前目标（如200 ms）与目标分配约9600帧，并说明可选50/100（实验）/200/300/500/800/1000与默认200。修改仍只在手机App，Windows只读，保持产品“接收端参数由手机拥有”的边界（后台旧 `/api/phone/latency` 写入路径仍按原设计拒绝）。
- 默认960×760 DIP在150%缩放的1440×1140物理窗口实测：截图`windows-win11-native.png`、`windows-win11-native-buffer.png`。滚动条原生可用，接收端缓冲卡片可滚到完整显示，预设说明换行正常。

## 当前恢复状态

- 最终APK已在Xiaomi6/Xiaomi14；Xiaomi6恢复默认200ms、root ALSA S32/48k RUNNING、Link3，PID15452、errors0/restarts0。
- Windows新后端已部署到安装目录并运行；手机缓存已刷新为在线，显示接收端在线、root_alsa、RUNNING、200ms/9600帧。
- Windows sender已停止，capture_buffer_ms=20，target192.168.1.121。
- 手机系统临时stayon恢复false；App自身“保持亮屏”偏好未改。

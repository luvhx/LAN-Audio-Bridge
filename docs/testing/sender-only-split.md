# Windows收敛为发送端：移除接收配置入口，高规格匹配合入发送端

日期：2026-12-22 19:20–19:26。

## 界面职责

- Windows控制台隐藏“高级设置”页签；手机接收端卡改为“手机接收端（只读）”。
- 手机输出路线、ALSA格式/采样率/策略、手机接收缓冲应用等配置控件在Windows界面隐藏/折叠。
- Windows保留：声音来源、目标设备IP/端口、Windows采集缓冲、登录自启、默认输出切换、保存/开始/停止、测试音、只读手机状态、发现/刷新。
- “发送端高规格匹配”从旧高级设置移入发送端卡片，直接显示当前Windows采集端点Hz和匹配按钮。

## 后端强制边界

- `/api/phone/latency` 与 `/api/phone/output` 的POST不再修改手机，统一返回：
  `输出路线与接收参数仅由手机接收端App配置；Windows只保留发送端配置和只读状态。`
- Windows保存配置、在线健康轮询仍读取手机`preferred_wire_format/preferred_capture_buffer_ms/supported_wire_formats`，并自动匹配发送格式/缓冲；这是读取能力，不是修改手机配置。
- Windows高规格匹配只读取手机汇报的DAC最高能力，然后切换Windows CABLE Input端点采样率；已删除以前对手机`/api/config latency_ms=1000`的POST。它不再更改手机接收缓冲/路线/格式。

## 测试

- 新Windows后端编译并在17865启动；`/api/state`可读取target=192.168.12.52/wire=opus/cap20/endpointRate48000/high=false。
- POST `/api/phone/latency`、`/api/phone/output`均返回`ok=false`及app-only错误，确认旧入口不会再改手机。
- 最后直接查询手机超时（WiFi休眠/漂移），不强称手机字段未变；手机端配置由手机App SharedPreferences独立拥有。
- 本轮未实际点击发送端“匹配采集规格”触发UAC/192k端点切换；此操作仍是之前已实现的Windows高规格机制，仅移动入口并移除改手机的副作用。

## 结果

控制权清晰：
```text
手机App → 输出路线 / root ALSA / 传输偏好 / 接收缓冲
Windows → 捕获声音 / 采集规格与缓冲 / 目标连接 / 发送启停 / 只读状态
```

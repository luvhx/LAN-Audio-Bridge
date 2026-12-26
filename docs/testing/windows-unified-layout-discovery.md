# Windows统一布局与多设备手动发现

日期：2026-12-22 20:28–20:40。

## 布局

- 不再显示“发送端/手机接收端”分栏或切换；旧双卡Grid隐藏，改为单一纵向界面：
  1. 当前状态：发送运行状态/实际编码/Windows采集缓冲；手机在线、DAC、后端、PCM状态、格式、欠载/错误、App偏好、USB稳定时长。
  2. 连接与发送设置：目标IP、UDP端口、自动发现、捕获的声卡、采集缓冲、开机自启、发送端高规格匹配、Windows默认输出切换、保存并应用/开始停止/播放测试音。
- “高级设置”页签仍隐藏，旧的手机参数控制不再可见。
- 新布局为ScrollViewer可纵向滚动；WPF实测在高DPI/1536×864屏幕需限制内容宽度。最终UnifiedPanel最大900 DIP，界面完整居中不横向裁切；截图`logs/windows-unified-ui.png`。

## 自动发现列表

- `DeviceDiscovery`现在收集UDP所有不同endpoint应答（IP+控制端口去重，保留APK优先与已保存IP加分排序）；ARP/HTTP fallback也记录发现的设备。
- 新Windows后端：
  - `POST /api/discover/list`：不自动保存/切换，只返回设备列表；每台补充只读状态（名称/版本、DAC、backend、app偏好、是否当前目标）。
  - `POST /api/discover/select`：手动选中endpoint后校验身份，保存目标/控制端点并用原发送参数应用；不改手机配置。
- Windows界面点击“自动发现设备”在按钮下展开列表，每台设备一个按钮；当前目标蓝色突出，多台时可手动点击指定。选择后收起列表并切换。

## 实测

- 新后端编译/正常启动；界面截图确认已无发送端/接收端分栏，所有目标元素可见/可滚动。
- 初测 `/api/discover/list` 返回1台；随后唤醒Xiaomi14并确认其APK在线（192.168.12.52，APK root_alsa状态），再次请求返回**2台**：
  - 192.168.12.52:4011，LAN Audio Receiver APK 1.0.0-apk-alsa，alsa/hifi；
  - 192.168.137.18:4011，LAN Audio Bridge root 1.0.0，BTR5/alsa。
  在 Windows 界面实际点击“自动发现设备”，展开列表并出现蓝色当前目标按钮（该次界面发现1台；点击后整体仍较慢，截图见`logs/windows-discovery-list.png`）。后端两次独立`/api/discover/select`实测：
  - 选192.168.12.52 -> target/control切换为该APK，wire=s32（其当前root ALSA后端能力），sender启动；
  - 再选192.168.137.18 -> target/control切回旧root接收端，wire=s32，sender启动；
  - 最终sender停止，target=192.168.137.18。
- 因此多设备列表API与两种目标的真实手动切换已通过；GUI截图只记录到1台时的展开行，未稳定抓到2个按钮同时渲染的画面，但同一`PopulateDiscovery`循环渲染后端返回的devices数组。
- `/api/discover/select endpoint=192.168.137.18:4011` 返回ok、target/control更新为该设备，wire=s32/capture20，sender启动；手机旧root状态维持PREPARED未改手机配置。
- 最后sender已停止。新控制台当前输出只读状态为空是手机暂时无响应；不影响已完成的发现/选择接口验证。

## 边界

- 高规格匹配仍是发送端操作，需UAC时由Windows授权；本轮未再次点击。
- 多设备同时在线时后端返回2台且逐个手动选择通过；UI展开列表实际有1台时渲染/点击链路正常，两条按钮同时渲染的截图尚未稳定复现，可下次双机均唤醒后点自动发现补验收。

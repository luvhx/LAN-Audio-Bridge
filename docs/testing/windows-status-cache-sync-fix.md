# Windows状态显示“接收端未连接”但连接实际正常的修复

日期：2026-12-26 17:32–17:37。

## 现场

- Windows界面显示“正在发送”，但同时“接收端未连接 / 等待读取手机接收端状态”，接收端缓冲显示“— / 接收端未连接”。
- 同一时刻直接访问手机 `http://192.168.123.108:4011/api/status` 成功：
```text
PID16857
route=alsa
status=root ALSA兼容：BTR5，UDP/S32
pcm_state=RUNNING
pcm_format=S32_LE / 384000 Hz / 2声道
latency_ms=100
errors=0
helper_restarts=0
```
- Windows后端 `/api/state` 的`phone`为null，说明不是手机或网络断开，而是Windows显示缓存没有刷新。

## 根因

- WPF只轮询`/api/state`；后端`State()`直接返回`PhoneCache`。
- `PhoneCache`此前只由显式`/api/phone/status`请求赋值；当前统一界面没有旧“刷新手机状态”按钮，正常轮询没有触发它。
- `PhoneHealthLoop()`原本在发送端停止时直接跳过；发送端运行时虽然每6秒GET了手机状态，但只用于格式协商，没有把结果写入`PhoneCache`。
- 因此后端重启后缓存一直为空，UI永久显示未连接；手动调用一次状态接口会暂时恢复，造成“连接正常但未同步”的假象。

## 修复

- `PhoneHealthLoop`现在每2秒探测当前配置的手机控制端点，且**不依赖Windows sender是否运行**。
- 成功时将解析后的完整状态写入`PhoneCache`，`/api/state.phone`随后自动提供给WPF；WPF原有2.2秒轮询即能刷新接收端摘要、格式、错误、稳定时间和缓冲卡。
- 探测失败时清除`PhoneCache`，界面回落为未连接；仅当sender运行时才累计失败并触发原有的发现/自动恢复逻辑，停止状态不会误触发。
- 格式协商仍在成功取得liveInfo后执行，逻辑不变。
- 修复后端已编译部署到安装目录；没有修改Android端。

## 自动刷新验证

- 重启修复后的后端后，**没有手动调用** `/api/phone/status`；仅等后台循环后查询`/api/state`，已自动包含手机状态。
- sender停止时：`cachePresent=True`，仍能读取上述BTR5/PID16857/RUNNING状态。
- 重新启动sender后4秒及再次等待4秒：`sender=True`、`phoneCached=True`、手机状态保持`root ALSA兼容：BTR5，UDP/S32`、`RUNNING`；WPF实际截图`windows-status-sync-fixed.png`显示：
  - 正在发送；
  - 接收端在线，USB DAC 已连接；
  - PID16857，root_alsa，RUNNING；
  - S32_LE / 384000 Hz / 2声道，错误0；
  - USB连续稳定264.4s（当时值），接收缓冲100ms；
  - 底部接收端缓冲100ms，目标分配约38400帧。
- 当前后端PID15464监听17865；sender PID13404，正在运行；采集端点仍为CABLE Input，实际192000Hz，非Opus按实际192k发送。

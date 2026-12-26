# Xiaomi14换插FiiO BTR5：确认USB不稳定更像手机口/线材/供电问题

> **后续更正**：当时“更像手机口/线材/供电问题”的判断过早。用户随后说明，下一轮改善前没有更换任何线材/接口，只关闭了一个LSPosed定量停充模块。因此应优先怀疑该模块对充电/供电/USB控制器的干扰，而不是直接归因于硬件老化。需做模块开关A/B复现后定论。

日期：2026-12-22 17:30–17:32。

Xiaomi14上此时物理DAC已从Link3换成FiiO BTR5。APK最终计数版PID20870直接识别：

```text
DAC=USB-Audio - FiiO BTR5
engine_mode=audiotrack
status=等待 Windows 发送端
errors=0, http_client_errors=0, usb_route_errors=0
usb_stable_ms=6039（不断增长）
```

说明免root APK/Android AudioManager当前可以识别并路由BTR5，非只支持Link3；这是Xiaomi14+BTR5无root主路线的首次路由识别证据。

随后开始Windows Opus发送/真实音频，5秒内发生：

```text
17:31:37.069 USB_DEVICE_DETACHED /dev/bus/usb/001/002
17:31:37.099 route rejected: USB DAC已移除
17:31:37.717 AudioDeviceCallback removed USB device
```

之后30余秒BTR5未重新枚举，APK正确保持：

```text
等待 USB DAC 插入，present=false，buf=0
errors=1, usb_route_errors=1, http_client_errors=0, runtime_errors=0
```

APK没有改走扬声器，新过滤后HTTP轮询噪声保持0，只有真实USB故障计数+1。

## 交叉结论

- Xiaomi14在Link3上反复USB断开；换成FiiO BTR5后也在开始负载后约18秒物理DETACHED且未重连。
- 因此问题不是Link3独有，也不能归为APK协议/Opus/ALSA；更像Xiaomi14当前USB-C口、所用线/转接或供电问题。仍需更换确认数据线/换口验证；BTR5在Xiaomi6已通过ALSA，Link3此前在稳定连接时也通过。
- Xiaomi14+BTR5无root主路线当前只验证到系统实际路由识别与APK选择USB；实际持续播放因物理断开未通过。

# 简化：移除传输预设与Windows采集自动调整

日期：2026-12-22 22:10–22:20。

## 手机App

- 删除“②传输偏好”卡片、六档按钮、profile文本/持久化读取/点击处理。
- 手机App只剩：当前状态、启动/停止、①输出路线（自动/免root/root ALSA）、简要使用说明。
- 旧`transport_profile`保存在SharedPreferences里的值不再读取、不迁移、不影响运行。
- `loadPreferences`固定内部默认：transportProfile=fixed、Opus、接收目标200ms、Opus128kbps；无用户预设。
- 状态不再暴露`transport_profile / transport_profiles / preferred_wire_format / preferred_opus_bitrate_kbps / preferred_capture_buffer_ms`；只保留输出路线、实际能力`supported_wire_formats`、采样率/声道与实际接收格式。

## Windows

- `SaveWindows`不再从手机读取并覆盖`CaptureBufferMs`、`OpusBitrateKbps`。
- 在线健康协商只处理路线/后端默认编码切换：APK AudioTrack→Opus，root ALSA→S32；不因手机偏好改变Windows采集缓冲、码率或高规格。
- `ResolveWire`不再采用手机`preferred_wire_format`，也不再保留自定义请求；固定按当前后端测试默认。
- Windows采集声卡、缓冲、码率/高规格均只由Windows本地用户设置。App不再有调整它们的入口或状态字段。
- UI状态移除“手机App偏好/请求编码”，只显示路线。
- 底层发送器Opus64/192 CLI与Settings字段暂保留作开发扩展，不属于UI/手机功能。

## 验证

- APK与Windows后端编译成功。
- Windows后端手工保存测试：对当前ALSA目标请求pcm16/cap33ms/bitrate64，因无手机偏好覆盖，发送缓冲33和bitrate64保持为Windows本地值；wire仍按ALSA默认=s32。证明Windows采集参数不再被手机自动调整。
- 测试后恢复Windows本地captureBuffer=20、opusBitrate=128；当前目标为旧root ALSA，默认wire=s32，sender已停止。
- 新APK已构建；本轮未在用户占用手机时重装/截图UI，App路由代码未改，只删预设界面与偏好读取，需后续空闲时安装回归一次。

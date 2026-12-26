# Windows开机自启开关自动弹回的修复

日期：2026-12-26 19:50–19:53。

## 现象与根因

- 初始状态：`config.autoStart=false`、`runtime.autoStartEnabled=false`，启动文件夹没有LAN Audio Bridge快捷方式，日志也没有保存记录。
- 统一界面中的`UniAutoStartCheck`（开机自启）没有任何Click/Checked事件处理；它只在点击“保存并应用”时被`SaveUnified`一起提交。
- 用户直接拨动这个开关时，WPF先把它显示为开，但2.2秒后的状态轮询根据后端仍是`autoStart=false`把它重置为关，因此看起来“开了又自己关上”。
- 旧方案即使通过保存开启，也会调用`/api/windows/save`并重启/启动sender，不适合作为单纯的开机自启开关。

## 修复

- Windows界面给`UniAutoStartCheck.Click`绑定`SaveAutoStart()`；拨动后立即提交，不再依赖再点保存。
- 操作期间禁用该开关直到请求结束，避免连续点击造成竞态；完成后用后端返回的状态更新界面。
- 界面勾选状态改读运行时的`runtime.autoStartEnabled`（实际快捷方式是否存在），与`config.autoStart`一致后再显示为开。
- 新增专用后端接口`POST /api/windows/autostart`，表单`enabled=1/0`：
  - 只调用`Ensure-StartupShortcut.ps1`启用或` -Disable`关闭；
  - 校验进程返回码以及快捷方式实际存在状态；
  - 成功后保存ini的`autostart=1/0`并记录日志；
  - 不重启、不自动启动sender，不改变其他设置。
- 快捷方式仍然是当前用户启动文件夹中的`LAN Audio Bridge Sender.lnk`，目标程序带`--autostart`。

## 端到端验证

1. 新后端启动，初始`autoStart=False, autoStartEnabled=False, sender=False`。
2. POST启用：
```text
ok=True, autoStart=True, autoStartEnabled=True, sender=False
```
   - 4秒后再查仍为True/True，没有被轮询关闭。
   - ini：`autostart=1`。
   - 实际快捷方式存在：
```text
target=C:\Users\Ym\AppData\Local\Programs\LAN Audio Bridge\app\LanAudioBridge.exe
args=--autostart
workingDir=C:\Users\Ym\AppData\Local\Programs\LAN Audio Bridge\app
```
   - 日志：`[19:51:11] 开机自启已开启。`
3. POST关闭：
```text
ok=True, autoStart=False, autoStartEnabled=False, linkExists=False, sender=False
```
   - 3秒后仍为False/False；日志：`[19:51:22] 开机自启已关闭。`
4. 再次POST启用，最终：
```text
ok=True, autoStart=True, autoStartEnabled=True, linkExists=True, sender=False
autostart=1
```
   - 3秒后和截图前再查均保持开启；日志：`[19:51:28] 开机自启已开启。`
   - 截图`windows-autostart-enabled.png`中开关为蓝色开启。

## 当前状态

- 开机自启已保持开启，快捷方式已写入当前用户启动目录。
- Windows后端PID34484，端口17865；sender=false，wire=s32，endpoint=192000Hz。
- 没有改动手机App或编码/网络逻辑。

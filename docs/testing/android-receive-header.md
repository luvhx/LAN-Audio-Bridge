# Android首页移除App内Logo并将顶部标题改为“接收”

日期：2026-12-27 13:48–13:57。

## 调整

- 首页`buildHomePage()`不再调用`brandHeader()`，改用与其它页面相同的`heroHeader(page, "", "接收", "")`：
  - 顶部仅显示34sp标题“接收”，不再显示LOGO图片。
  - 标题与底栏“接收”选中项一致；其余页面“麦克风”“传输参数”“设置”标题保持原样。
  - 状态卡片、按钮、底栏、主题配色和点击交互未改动。
- 删除已无用的`brandHeader()`方法、`ImageView`导入和App内Logo资源：
  - 删除`android-app/res/drawable-nodpi/brand_logo.png`及空目录。
  - `.tools/generate_android_brand_assets.py`不再生成App内`brand_logo.png`，仅生成启动图标位图。
- **保留启动图标**：`AndroidManifest.xml`的`android:icon`和`android:roundIcon`未改动；自适应图标、圆形图标、渐变背景、白色声波前景及多密度位图继续保留。
- `.tools/build_android_apk.ps1`的资源编译流程保持不变；精简后的APK中已无`brand_logo`资源条目。
- README本轮无需改动，仍为精简版49行、3,963字节，随新APK重新打包。

## 真机验证

同一个新APK分别覆盖安装到小米6和小米14：

| 设备 | 系统模式 | 首页顶部 | App PID | 实际安装APK与发布APK一致 |
|---|---|---|---|---|
| 小米6（Android 13） | 深色 | 仅“接收”，无Logo | 1040 | 是 |
| 小米14（Android 17） | 浅色 | 仅“接收”，无Logo | 19581 | 是 |

- 新APK：1,523,092字节，SHA-256 `20D281B31BFAAAC0769A0DBF597F458736CA9C960D2F6D28EEB4CFFFE6A2A763`。
- 两台设备均从实际安装路径拉回`base.apk`，SHA-256与发布APK完全相同。
- 小米14浅色截图`app-receive-title-xiaomi14.png`、小米6深色截图`app-receive-title-xiaomi6.png`均显示顶部标题“接收”；标题左侧和上方不存在Logo，原首页内容正常。
- `aapt2 dump badging`确认`application-icon-480`仍解析到`res/mipmap-anydpi-v26/ic_launcher.xml`；APK内仍包含`ic_launcher_background.xml`、`ic_launcher_foreground.xml`和各密度`ic_launcher`/`ic_launcher_round`资源，没有`brand_logo`条目。
- 两台设备原主题不变：小米6为Night mode: yes，小米14为Night mode: no。两者均保持`route=alsa`、`pcm_state=NO_USB`、麦克风关闭、错误数0；无USB DAC，本轮未做音频出声测试。

上一轮`android-logo-and-readme.md`中“首页显示品牌Logo”的描述已加注由本次调整取代；其启动图标实现仍保留。

## 构建产物

便携包与安装器已同步新APK并重新构建；ZIP CRC、payload完整性和包内APK哈希核对通过。

| 产物 | 字节数 | SHA-256 |
|---|---|---|
| `LAN-Audio-Receiver-APK-v1.0.0.apk` | 1,523,092 | `20D281B31BFAAAC0769A0DBF597F458736CA9C960D2F6D28EEB4CFFFE6A2A763` |
| `LAN-Audio-Bridge-Web-v1.0.0.zip` | 3,267,601 | `DADD02A816BFB7EFEADDE8844AE1F7AA51269659C3A178D46D3C304D07829BBB` |
| `LAN-Audio-Bridge-Setup-v1.0.0.exe` | 1,761,792 | `1D960CF0817A297407D5408102D5F58F9494A1CBCB1E4048CBFBDC50CC81A5E3` |

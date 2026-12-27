# Android品牌Logo与README精简

> 后续调整：按用户要求，首页标题左侧的App内Logo已移除，顶部文字改为“接收”；声音波形自适应启动图标继续保留。最终状态见`android-receive-header.md`。

日期：2026-12-27 13:26–13:40。

## 品牌Logo

沿用Windows程序现有的`app/app.ico`品牌图形：深蓝到青色的渐变圆角方块，中央是一条白色音频波形。Android不再使用系统默认图标，并与Windows端保持同一视觉标识。

### 启动图标

- `AndroidManifest.xml`的`<application>`新增`android:icon="@mipmap/ic_launcher"`和`android:roundIcon="@mipmap/ic_launcher_round"`。
- 新增自适应图标：
  - `res/drawable/ic_launcher_background.xml`：从`#113E67`到`#1998B5`的对角渐变。
  - `res/drawable/ic_launcher_foreground.xml`：108dp画布上的白色圆头声波前景，`6.6dp`描边，位于自适应图标安全区域内。
  - `res/mipmap-anydpi-v26/ic_launcher.xml`及`ic_launcher_round.xml`：组合上述背景和前景。
- 另生成mdpi、hdpi、xhdpi、xxhdpi、xxxhdpi五档旧版回退位图；圆角方形和圆形变体均来自现有Windows图标。`minSdkVersion=26`，正常设备优先使用自适应图标。
- `.tools/build_android_apk.ps1`新增将`res`目录复制到ASCII构建暂存区、`aapt2 compile --dir`、`aapt2 link -R compiled-res.zip`的步骤；仍不依赖Gradle，也未新增第三方库。
- APK内`aapt2 dump badging`确认`application-icon-160/240/320/480/640`均解析到`res/mipmap-anydpi-v26/ic_launcher.xml`，应用标签仍为`LAN Audio Receiver`。

### App内Logo

- `res/drawable-nodpi/brand_logo.png`由Windows图标转换为256×256 RGBA PNG。
- `MainActivity.buildHomePage()`改用`brandHeader()`：在“LAN Audio”标题左侧放置46dp Logo，间距12dp，图标与标题垂直居中；仅首页品牌标题使用，其它三页标题保持原布局。
- `ImageView`通过资源名`brand_logo`加载，作为装饰图片对辅助功能隐藏；标题“LAN Audio”本身仍可读。
- 浅色和深色主题下都使用同一彩色品牌图标，不使用主题着色，不改变原有文字颜色、底栏、状态卡片和交互。

### Logo验证

- 小米14（Android 17，浅色）首页：`app-logo-xiaomi14.png`，Logo声波、渐变和标题清晰。
- 小米6（Android 13，深色）首页：`app-logo-xiaomi6.png`，Logo在深色背景上清晰。
- 打开系统“应用信息”页，由系统实际渲染安装后的启动图标：
  - 小米14显示圆角方形自适应图标，见`app-logo-launcher-xiaomi14.png`。
  - 小米6显示圆形图标，见`app-logo-launcher-xiaomi6.png`。
- 两台均覆盖安装成功，实际拉回的`base.apk` SHA-256与最终发布APK一致。

## README精简

- 根`README.md`从**161行、9,194字节**压缩为**49行、3,963字节**，信息密度更高。
- 保留：
  - 双向音频的产品定位与主要能力。
  - Android APK、Windows便携包、Windows安装包三个下载文件及用途。
  - Windows→Android和手机麦克风两条快速上手步骤。
  - 手机麦克风与Windows发送互斥、CABLE录制设备名称。
  - 环境、缓冲和输出默认值、端口、VB-Cable许可与驱动向导、旧root模块冲突、WASAPI与DAC兼容边界、未加密局域网安全提示、第三方声明入口。
- 删除重复的“工作原理”长流程、逐项Android参数表和Web控制台说明；这些操作细节在应用界面内直接可见。构建方法仍在`android-app/README.md`，完整历史验证记录保留在`logs`及发布仓库的`docs/testing`。
- 便携包和安装器内的README同步为精简版；ZIP内README为3,963字节，安装器payload内README同为3,963字节。

## 设备与运行状态

- 两台手机均保留原系统主题：小米6为Night mode: yes，小米14为Night mode: no。
- 小米6：PID23274，`route=alsa`、`pcm_state=NO_USB`、麦克风关闭、错误数0。
- 小米14：PID3225，`route=alsa`、`pcm_state=NO_USB`、麦克风关闭、错误数0。
- 本轮验证的是Logo资源、首页显示、启动图标、安装与主题兼容；两台均无USB DAC，未做音频实际出声或长时间回归。

## 构建产物

便携包和安装器已重新构建；ZIP CRC、payload完整性、包内APK哈希和README内容均核对通过。

| 产物 | 字节数 | SHA-256 |
|---|---|---|
| `LAN-Audio-Receiver-APK-v1.0.0.apk` | 1,543,654 | `ACA9871E5E7174FBAFF3041DA87B45D135F9E4B04C272E7D1D0FFD213574E90A` |
| `LAN-Audio-Bridge-Web-v1.0.0.zip` | 3,286,631 | `381F0D02001C626BC680A2C84DCFA2EDD7E9A1226B86C14EA117F20DF9AC1C75` |
| `LAN-Audio-Bridge-Setup-v1.0.0.exe` | 1,761,792 | `816137E5A9CB07C6D3F47CA1AC4B34636D9181B90CB1FC6478056450FF82C632` |

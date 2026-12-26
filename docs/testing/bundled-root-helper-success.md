# APK内置root ALSA helper独立运行成功

日期：2026-12-22 17:05–17:15，Xiaomi6 Android13 + FiiO BTR5，APK版本1.0.0-apk-alsa。

## 结果

APK现在把可选root ALSA helper完整打包为assets（约1.4MB APK），首次启用root兼容模式时解包到独立目录：

```text
/data/adb/lanaudio-helper/bin/link3-receiver
/data/adb/lanaudio-helper/lib/ld-musl-aarch64.so.1
/data/adb/lanaudio-helper/lib/libasound.so.2
/data/adb/lanaudio-helper/share/alsa/...
```

不再需要旧 `/data/adb/modules/link3_audio_bridge` 的helper文件。root进程cmdline实测：

```text
/data/adb/lanaudio-helper/lib/ld-musl-aarch64.so.1
--library-path /data/adb/lanaudio-helper/lib
/data/adb/lanaudio-helper/bin/link3-receiver -u -p 4010 -o alsa -d hw:0,0 -t200 -v
```

## 解包失败原因与修复

1. assets实际根路径是`bin/`、`lib/`、`share/`，旧代码按`helper/`读取得到空目录 → 改为从assets根递归读取。
2. 新解包loader权限不够/文件为600，无法执行 → chmod755目录、receiver、loader。
3. Xiaomi6 Magisk su上下文为`u:r:magisk:s0`；新解包文件context为`u:object_r:adb_data_file:s0`，执行报Permission denied；旧模块路径是`u:object_r:system_file:s0` → 解包脚本执行`chcon -R u:object_r:system_file:s0 /data/adb/lanaudio-helper`。
4. 修复后APK解包并自动启动helper成功，完全不调用旧模块路径。

## 真机状态

Xiaomi6 + FiiO BTR5：

```text
version=1.0.0-apk-alsa
receiver_pid=22062
engine_mode=root_alsa
backend=alsa
output_mode=direct
output_device=hw:0,0 (root ALSA helper)
pcm_id=BTR5
pcm_state=RUNNING
wire_format=s32
errors=0
```

Windows目标192.168.137.18:4011，wire=s32，sender已启动、状态在线。helper实际进程PID22174，cmdline全部指向`/data/adb/lanaudio-helper`，旧模块无运行中的helper/agent。

健康监控也写入：约1.2秒PID存活探测、退出自动最多重启2次、失败后明确状态。

## 当前边界

- 这是自包含helper APK的首次成功真机验证；尚未对Xiaomi6做多轮切换/拔插/120秒新构建耐久，先前120秒是旧模块路径版本。
- Xiaomi14、Windows与旧模块路径兼容版结果仍是回归依据；本次打包修改了APK本体，应在Xiaomi14+Link3再做一次回归后正式替换发布默认包。
- Root helper仍依赖用户显式授权root；普通免root用户不需要它。旧root模块可后续卸载，但当前先保留以方便回退/对比。

## 最终自包含APK回归（17:15–17:16）

- Xiaomi6+BTR5：Windows sender启动并真实音频约18秒，APK仍`1.0.0-apk-alsa / root_alsa / RUNNING / BTR5 / errors0`；之后sender已停止。
- 实测健康监控：杀掉自包含helper PID22174（旧进程）；约2秒后APK状态变`NO_USB`、errors从0→1；再约2秒（总计约4秒）状态恢复`RUNNING`、errors保持1不再增长，helper由监控自动重启成功。
- Xiaomi14已安装最终自包含APK，版本1.0.0-apk、默认audiotrack engine正常启动；但其当前物理没有USB DAC（/proc/asound/cards只剩内置声卡），因此无法完成Link3最终回归。APK诚实显示`等待USB DAC插入/present=false`，没有改走扬声器。
- GitHub提交2f371d7已成功推送。

## Xiaomi14最终自包含APK默认主路线回归（17:17–17:18）

- Link3重新插回Xiaomi14后，APK PID13544成功识别并路由`USB-Audio - Link3`。
- Windows自动协商返回`wire=opus, target=192.168.12.52:4011`，sender启动，Opus真实音频30秒：状态每次均`正在接收 · OPUS/48kHz`，buffer9600，underruns全程0，PLC0、FEC0，DAC Link3。
- 但仍发现错误统计问题：APK `log_errors`从起始1在播放前20秒增到4、停止后5；同期sender `send_errors=4`（初始化/重连），而underruns始终0、无PLC/FEC、无断流。说明当前`errors/log_errors`混合了HTTP客户端关闭/发送端连接边界等非播放故障，不能当作可听错误数；需按计划拆分计数并排除正常关闭，才适合正式仪表盘。
- 最终停止sender：Xiaomi14默认audiotrack engine空闲等待、Link3 present、wire=opus。小米6保持自包含rootALSA/BTR5 RUNNING/errors1。

## 17:20 错误计数拆分后的重要更正

- 已把计数拆为`usb_route_errors / helper_restarts / startup_errors / runtime_errors / http_client_errors`，`log_errors`只保留实际USB路由故障等音频故障；HTTP正常关闭/helper重启不再混入音频错误。
- 拆分后Xiaomi14+Link3播放时`http_client_errors=0、runtime=0、startup=0`，但`usb_route_errors`不断增加。APK USB事件历史显示是真实热拔插事件，不是统计噪声：
  - 17:20:46 USB_DEVICE_ATTACHED device012
  - 17:20:49 USB_DEVICE_DETACHED device011（前后事件交错）
  - 17:20:50 ATTACHED device012 → 17:20:52 DETACHED → 17:20:53 ATTACHED device013
  - 继续 device014、015反复，每约2–4秒重新枚举。
- 因此此前“errors 115299是切换噪声”判断不完整；Xiaomi14当前Link3连接存在真实USB反复断开/重连（设备号不断递增）。APK每次检测移除即停止输出、重插自动恢复，`underruns=0`因每段新track统计重置，不代表物理链路稳定。应先检查/更换USB线、OTG转接头或供电，并比较不同插口。
- 错误计数分离本身已验证有效：HTTP轮询/helper计数不再污染音频errors；真实USB路由错误能被准确归因。

## 17:25–17:26 故障复现与最终版计数验证

- Xiaomi14+Link3在Windows sender停推后曾静置约41秒无新增USB事件，但重新启动Opus并播放真实音频120秒后，`usb_route_errors`从6增到17（+11次），每约20秒左右就发生一次`USB_DEVICE_DETACHED`→`ATTACHED`，设备号从011递增到013；`http_client_errors=0/runtime_errors=0/startup_errors=0`，APK每次正确停止输出并重新枚举恢复。轻载静置稳定不能代表负载下稳定，线材/供电/接触问题仍需硬件排查。最终sender停止时Xiaomi14为等待状态、DAC最后为Link3。
- Xiaomi6重装最终计数版APK后需重新授权Magisk；授权后重启服务成功：`version=1.0.0-apk-alsa, pid5813, status=root ALSA兼容·BTR5·UDP/S32, state=RUNNING, errors=0, helper_restarts=0, startup_errors=0, runtime_errors=0`。证明自包含helper最终计数版可启动。
- 但`http_client_errors`在授权等待/轮询期间异常增长到26907；该计数已完全独立于音频`log_errors`，不影响音频误差判断，但说明HTTP accept/write异常统计仍需过滤正常短连接/缺授权期间重试，后续要修；不应展示为音频错误。

# Root helper安全加固与小米6+Link3回归

日期：2026-12-22 17:52–18:00，APK 1.0.0-apk-alsa，Xiaomi6当前物理DAC确认是Link3。

## 本轮改动

- 旧root模块迁移清理不再泛杀musl：仅`pkill -x link3-agent`及严格锚定旧模块loader完整路径`^/data/adb/modules/link3_audio_bridge/lib/ld-musl-aarch64.so.1`，不会误杀无关musl进程。
- helper存活探测/停止前验证`/proc/<pid>/cmdline`确实包含`/data/adb/lanaudio-helper/`，减少PID复用导致误杀。
- 构建时计算receiver/loader/libasound SHA-256并写入APK内置`helper-version.txt`：
```text
v1 receiver=592fc761...1b71c loader=44647d7c...fe870 asound=709b408b...745b
```
- APK首次启用时比较目标目录manifest与内置manifest；缺失或版本/哈希不一致会自动重新解包、设置权限和SELinux标签，之后才启动helper。

## Xiaomi6+Link3实测

- 安全加固APK重装后需Magisk再次授权，授权后服务启动。
- APK自解包manifest与内置完全一致，状态：
```text
version=1.0.0-apk-alsa
receiver_pid=1111
backend=alsa
output_mode=direct
output_device=hw:0,0 (root ALSA helper)
DAC=Link3
state=RUNNING
log_errors=0
helper_restarts=0
runtime_errors=0
```
- Windows改目标192.168.137.18:4011、wire=s32，真实音频约15秒，APK PID1111/RUNNING/Link3/errors0；随后sender已停止，APK保持rootALSA空闲等待。
- 说明收窄清理范围后旧Link3 receiver可被替换，自包含helper成功启动真实输出；之前无差别`pkill -f ld-musl`已移除。

## 仍待处理

- `http_client_errors`在该版本授权等待/轮询期间仍异常增长到约2.7万；该字段完全独立于`log_errors`，音频错误仍0，但说明了只过滤IOException不够（存在非IOException被计数）。下一步应直接忽略HTTP serving所有连接级异常或删除该累计字段，只保留debug级日志，不使其成为用户诊断数字。
- Xiaomi6+Link3此轮只做15秒真实音频回归；旧模块长期120秒/切换/拔插测试是之前独立旧路径的结果，安全加强版仍需完整120秒、多轮切换、物理拔插/重启验收。
- Xiaomi14本轮休眠未在线，未重新安装安全加固版；之前Xiaomi14+BTR5 Opus120秒数据属于上一版，仍需最终版复测。

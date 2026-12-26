const $ = id => document.getElementById(id);
const ui = {
  dest: $('dest'), port: $('port'), device: $('device'), captureBuffer: $('captureBuffer'),
  autoStart: $('autoStart'), endpoint: $('endpoint'), latency: $('latency'),
  forceDevice: $('forceDevice'), forceFormat: $('forceFormat'), forceRate: $('forceRate'), forceChannels: $('forceChannels'), policyMax: $('policyMax')
};
let state = null;
let phoneOnline = false;
let dirtyWin = false;
let dirtyLatency = false;
let dirtyForce = false;
let busy = false;
let toastTimer = null;
let toneTimer = null;
let phoneRate = 48000;

async function api(path, options = {}) {
  const res = await fetch(path, { method: options.method || 'GET', headers: { 'Content-Type': 'application/x-www-form-urlencoded; charset=utf-8' }, body: options.body || undefined, cache: 'no-store' });
  let data;
  try { data = await res.json(); } catch { throw new Error('服务返回了无效数据'); }
  if (!res.ok || data.ok === false) throw new Error(data.error || '请求失败');
  return data;
}

function toast(message, kind = '') {
  const t = $('toast'); t.textContent = message; t.className = 'toast show ' + kind;
  clearTimeout(toastTimer); toastTimer = setTimeout(() => { t.className = 'toast'; }, 3600);
}

function setAction(text) { $('actionStatus').textContent = text; }

function setBadge(el, text, cls) { el.innerHTML = '<i></i>' + text; el.className = 'pill ' + cls; }

function setValue(el, value) { el.textContent = value == null || value === '' ? '—' : String(value); }

function markClass(el, cls) { el.classList.remove('good', 'bad'); if (cls) el.classList.add(cls); }

function updateFrames() {
  const ms = Number(ui.latency.value || 0);
  $('latencyFrames').textContent = ms > 0 ? `≈ ${ms * phoneRate / 1000} 帧` : '—';
  document.querySelectorAll('.preset').forEach(b => b.classList.toggle('active', Number(b.dataset.ms) === ms));
}

function populateWindows(cfg, devices) {
  ui.dest.value = cfg.destination;
  ui.port.value = cfg.port;
  ui.captureBuffer.value = cfg.captureBufferMs;
  ui.autoStart.checked = !!cfg.autoStart;
  const names = Array.from(new Set([...(devices || []), cfg.captureDevice].filter(Boolean)));
  ui.device.innerHTML = '';
  names.forEach(name => { const o = document.createElement('option'); o.value = name; o.textContent = name; ui.device.appendChild(o); });
  ui.device.value = cfg.captureDevice;
  dirtyWin = false;
}

function renderState(st, forceFill = false) {
  state = st;
  const rt = st.runtime, cfg = st.config;
  setBadge($('senderBadge'), rt.senderRunning ? '正在发送' : '已停止', rt.senderRunning ? 'ok' : 'bad');
  $('btnToggle').textContent = rt.senderRunning ? '停止发送' : '开始发送';
  const out = $('defaultOutput'); out.textContent = rt.defaultOutput || '未检测到默认播放设备';
  out.classList.toggle('local', !rt.defaultIsVirtual);
  if (forceFill || !dirtyWin) populateWindows(cfg, st.devices);
  const wr = rt.endpointRate || 48000;
  $('winHighText').textContent = rt.windowsHighRate ? `Windows 输出 ${wr} Hz · 高规格匹配已启用（实际以输出后端和硬件为准）` : `Windows 输出 ${wr} Hz · 可按设备能力尝试更高规格`;
  $('btnWinHigh').textContent = rt.windowsHighRate ? '恢复 48 kHz' : '启用高规格';
  if (forceFill && !dirtyLatency) { ui.latency.value = cfg.receiverLatencyMs; updateFrames(); }
  const sender = (st.logs && st.logs.sender) || [];
  const actions = (st.logs && st.logs.actions) || [];
  const logs = [...actions.slice(-8), ...(sender.length ? ['──── 发送端日志 ────'] : []), ...sender.slice(-8)];
  const view = $('logView');
  const stick = view.scrollTop + view.clientHeight >= view.scrollHeight - 22;
  view.textContent = logs.join('\n') || '暂无日志';
  if (stick) view.scrollTop = view.scrollHeight;
  if (phoneOnline && st.phone) renderPhone(st.phone, false);
}

async function refreshState(forceFill = false) {
  if (busy) return;
  try { renderState(await api('/api/state'), forceFill); }
  catch (e) { setAction('后台服务连接中断：' + e.message); }
}

function renderOffline(message) {
  phoneOnline = false;
  const panel = $('phonePanel'); panel.className = 'status-panel warn';
  $('phoneHead').textContent = '设备未响应';
  ['phPid', 'phUsb', 'phFormat', 'phMode', 'phState', 'phLatency', 'phWake', 'phErrors', 'phDelay', 'phUnderruns', 'phInserted', 'phStatsAge'].forEach(id => { setValue($(id), '—'); markClass($(id), ''); });
  $('phoneHint').textContent = message || '请确认手机模块正在运行，并与电脑处于同一局域网。';
  $('btnApplyLatency').disabled = true;
  $('btnApplyLatency').title = '手机未连接';
}

const modeText = m => m === 'android' ? '系统原生' : m === 'direct' ? 'ALSA 直通' : m === 'compat_plug' ? 'ALSA 兼容' : m === 'manual' ? '手动设备' : m === 'forced' ? '强制参数' : m === 'max' ? '上限模式' : (m || '—');
const stateText = s => s === 'RUNNING' ? 'RUNNING · 正在播放' : s === 'PREPARED' ? '就绪，等待音频' : s === 'XRUN' ? '空闲 / 已排空' : (s || '—');

function renderPhone(s, syncInput = true) {
  phoneOnline = true;
  const panel = $('phonePanel'); panel.className = 'status-panel';
  const run = !!s.receiver_running;
  $('phoneHead').textContent = run ? `接收端运行中 · PID ${s.receiver_pid}` : '设备在线 · 接收端未运行';
  setValue($('phPid'), run ? `PID ${s.receiver_pid}` : '未运行'); markClass($('phPid'), run ? 'good' : 'bad');
  setValue($('phUsb'), s.pcm_present ? `${s.pcm_id || 'USB 音频设备'} · 卡 ${s.pcm_card}` : '未检测到'); markClass($('phUsb'), s.pcm_present ? 'good' : 'bad');
  setValue($('phFormat'), s.pcm_format ? `${s.pcm_format} · ${s.pcm_rate} Hz · ${s.pcm_channels} 声道` : '等待音频数据'); markClass($('phFormat'), s.pcm_format ? '' : '');
  setValue($('phMode'), `${modeText(s.output_mode)}${s.output_mode === 'android' ? '' : (s.output_device ? ' · ' + s.output_device : '')}`);
  markClass($('phMode'), (s.output_mode === 'direct' || s.output_mode === 'android') ? 'good' : (s.output_mode === 'compat_plug' || s.output_mode === 'forced' || s.output_mode === 'max') ? 'bad' : '');
  setValue($('phState'), stateText(s.pcm_state)); markClass($('phState'), s.pcm_state === 'RUNNING' ? 'good' : '');
  setValue($('phLatency'), `${s.latency_ms} ms · ${s.buffer_frames} 帧`);
  setValue($('phWake'), s.wakelock ? '已持有' : '未持有'); markClass($('phWake'), s.wakelock ? 'good' : 'bad');
  setValue($('phErrors'), s.log_errors == null ? '—' : `${s.log_errors} 行`);
  setValue($('phDelay'), s.delay_frames > 0 ? `${(s.delay_frames / 48).toFixed(0)} ms` : '—');
  const hasStats = s.has_android_stats === true;
  setValue($('phUnderruns'), hasStats ? `${s.underruns} 次` : '—');
  markClass($('phUnderruns'), hasStats ? (s.underruns > 0 ? 'bad' : 'good') : '');
  setValue($('phInserted'), hasStats ? `${s.inserted_frames} 帧` : '—');
  setValue($('phStatsAge'), hasStats ? `${Math.round(s.receiver_elapsed_ms / 1000)} 秒` : '—');
  phoneRate = s.pcm_rate > 0 ? s.pcm_rate : 48000;
  const modeHint = s.output_mode === 'android' ? '由手机系统路由到 USB 音频，优先保证稳定。' : s.output_mode === 'direct' ? 'ALSA 原生输出，不经过格式转换。' : s.output_mode === 'compat_plug' ? '由 ALSA 自动适配设备支持的格式。' : s.output_mode === 'max' ? '按设备标称上限输出；升采样不会增加音质。' : s.output_mode === 'forced' ? '使用自定义的 ALSA 输出参数。' : '使用手动指定的输出设备。';
  $('btnBackendAndroid').classList.toggle('primary', s.backend === 'android');
  $('btnBackendAlsa').classList.toggle('primary', s.backend === 'alsa');
  $('phoneHint').textContent = (run ? '' : '接收端尚未运行，正在自动重试。') + modeHint + (s.pcm_present ? '' : ' 请检查 USB 连接。');
  if (syncInput && !dirtyLatency) { ui.latency.value = s.latency_ms; updateFrames(); }
  if (syncInput && !dirtyForce) {
    ui.forceDevice.value = s.output_mode === 'forced' ? (s.force_device || 'auto') : 'auto';
    ui.forceFormat.value = s.force_format || 'auto';
    ui.forceRate.value = s.force_rate > 0 ? s.force_rate : '';
    ui.forceChannels.value = s.force_channels > 0 ? s.force_channels : '';
    ui.policyMax.checked = s.policy === 'max';
    dirtyForce = false;
  }
  $('btnApplyLatency').disabled = busy || !phoneOnline;
  $('btnApplyLatency').title = '';
}

async function refreshPhone(silent = false) {
  try {
    const r = await api('/api/phone/status?endpoint=' + encodeURIComponent(ui.endpoint.value.trim()));
    renderPhone(r.status, true);
    if (!silent) setAction('状态已刷新');
    return true;
  } catch (e) {
    if (!silent) toast(e.message, 'error');
    renderOffline(e.message);
    return false;
  }
}

async function withBusy(label, fn) {
  if (busy) return;
  busy = true; setAction(label);
  document.querySelectorAll('.btn').forEach(b => b.disabled = true);
  try { await fn(); }
  catch (e) { setAction('操作失败'); toast(e.message, 'error'); }
  finally {
    busy = false; document.querySelectorAll('.btn').forEach(b => b.disabled = false);
    $('btnApplyLatency').disabled = !phoneOnline;
    if (state) renderState(state, false);
  }
}

async function saveWindows(showToast = true) {
  await withBusy('正在保存并应用…', async () => {
    const body = new URLSearchParams({ destination: ui.dest.value.trim(), port: ui.port.value, captureDevice: ui.device.value, captureBufferMs: ui.captureBuffer.value, receiverLatencyMs: ui.latency.value, controlEndpoint: ui.endpoint.value.trim(), autoStart: ui.autoStart.checked ? '1' : '0' }).toString();
    const st = await api('/api/windows/save', { method: 'POST', body });
    dirtyWin = false; renderState(st, true);
    setAction('已保存并应用'); if (showToast) toast('设置已应用', 'ok');
  });
}

async function discover(showToast = true) {
  await withBusy('正在发送局域网发现广播…', async () => {
    const r = await api('/api/discover', { method: 'POST' });
    if (!r.discovered) { renderOffline(r.message); if (showToast) toast(r.message, 'error'); return; }
    ui.dest.value = r.phoneIp; ui.endpoint.value = r.controlEndpoint; dirtyWin = true;
    await refreshState(true);
    const ok = await refreshPhone(true);
    setAction('发现 ' + r.controlEndpoint);
    if (showToast) toast(ok ? '已发现设备：' + r.phoneIp : r.message, ok ? 'ok' : '');
  });
}

async function applyLatency() {
  const ms = Number(ui.latency.value);
  if (!Number.isFinite(ms) || ms < 100 || ms > 3000) { toast('请输入 100–3000 ms', 'error'); return; }
  await withBusy('正在应用缓冲设置…', async () => {
    const r = await api('/api/phone/latency', { method: 'POST', body: new URLSearchParams({ endpoint: ui.endpoint.value.trim(), latencyMs: ms }).toString() });
    dirtyLatency = false; renderPhone(r.status, true);
    setAction('接收缓冲已设为 ' + ms + ' ms'); toast('已应用：' + ms + ' ms', 'ok');
  });
}

async function toggleWindowsHigh() {
  const enable = !(state && state.runtime && state.runtime.windowsHighRate);
  await withBusy(enable ? '正在请求管理员权限并匹配输出格式…' : '正在请求管理员权限并恢复 48 kHz…', async () => {
    const st = await api('/api/windows/high-rate', { method: 'POST', body: new URLSearchParams({ endpoint: ui.endpoint.value.trim(), enabled: enable ? '1' : '0' }).toString() });
    state = st; renderState(st, false); if (st.phone) renderPhone(st.phone, true);
    setAction(st.message || (enable ? '高规格匹配已启用' : '已恢复 48 kHz'));
    toast(st.message || '操作完成', 'ok');
  });
}

async function selectBackend(backend) {
  await withBusy(backend === 'android' ? '正在切换到系统原生输出…' : '正在切换到 ALSA 直通…', async () => {
    const body = new URLSearchParams({ endpoint: ui.endpoint.value.trim(), device: ui.forceDevice.value.trim() || 'auto', format: ui.forceFormat.value, rate: ui.forceRate.value.trim() || 'auto', channels: ui.forceChannels.value.trim() || 'auto', policy: ui.policyMax.checked ? 'max' : 'source', backend }).toString();
    const r = await api('/api/phone/output', { method: 'POST', body });
    dirtyForce = false; renderPhone(r.status, true); setAction('输出后端：' + modeText(r.status.output_mode)); toast('已切换：' + modeText(r.status.output_mode), 'ok');
  });
}

async function applyOutput(resetAuto = false) {
  if (resetAuto) { ui.forceDevice.value = 'auto'; ui.forceFormat.value = 'auto'; ui.forceRate.value = ''; ui.forceChannels.value = ''; ui.policyMax.checked = false; }
  const rate = ui.forceRate.value.trim() || 'auto', channels = ui.forceChannels.value.trim() || 'auto';
  await withBusy('正在写入强制输出参数并重启接收端…', async () => {
    const body = new URLSearchParams({ endpoint: ui.endpoint.value.trim(), device: ui.forceDevice.value.trim() || 'auto', format: ui.forceFormat.value, rate, channels, policy: ui.policyMax.checked ? 'max' : 'source' }).toString();
    const r = await api('/api/phone/output', { method: 'POST', body });
    dirtyForce = false; renderPhone(r.status, true);
    setAction('输出参数已应用：' + modeText(r.status.output_mode));
    toast('输出参数已应用：' + modeText(r.status.output_mode), 'ok');
  });
}

async function switchOutput(mode) {
  await withBusy(mode === 'cable' ? '正在切换到虚拟声卡并开始发送…' : '正在恢复本机扬声器…', async () => {
    const st = await api('/api/output/switch', { method: 'POST', body: 'mode=' + mode });
    renderState(st, false); setAction(mode === 'cable' ? '默认输出已切到虚拟声卡' : '已恢复本机扬声器'); toast(mode === 'cable' ? '已切到虚拟声卡' : '已恢复本机扬声器', 'ok');
  });
}

function playTone() {
  withBusy('正在播放 8 秒测试音…', async () => {
    await api('/api/test-tone', { method: 'POST', body: '' });
    toast('正在通过 Windows 默认输出播放测试音', 'ok');
    clearTimeout(toneTimer); let left = 8; $('toneLabel').textContent = `播放中 ${left}…`;
    toneTimer = setInterval(() => { left--; if (left <= 0) { clearInterval(toneTimer); $('toneTimer'); $('toneLabel').textContent = '播放测试音'; } else $('toneLabel').textContent = `播放中 ${left}…`; }, 1000);
  });
}

document.querySelectorAll('#winForm input, #winForm select').forEach(el => {
  el.addEventListener('input', () => { dirtyWin = true; });
  el.addEventListener('change', () => { dirtyWin = true; });
});
ui.endpoint.addEventListener('input', () => { dirtyWin = true; });
ui.latency.addEventListener('input', () => { dirtyLatency = true; updateFrames(); });
[ui.forceDevice, ui.forceRate, ui.forceChannels].forEach(el => el.addEventListener('input', () => { dirtyForce = true; }));
ui.forceFormat.addEventListener('change', () => { dirtyForce = true; });
ui.policyMax.addEventListener('change', () => { dirtyForce = true; });
document.querySelectorAll('.preset').forEach(b => b.addEventListener('click', () => { ui.latency.value = b.dataset.ms; dirtyLatency = true; updateFrames(); }));
$('btnSave').addEventListener('click', () => saveWindows(true));
$('btnToggle').addEventListener('click', async () => {
  if (!state) return;
  if (state.runtime.senderRunning) await withBusy('正在停止发送端…', async () => { const st = await api('/api/sender/stop', { method: 'POST', body: '' }); renderState(st, false); setAction('发送端已停止'); toast('发送端已停止', 'ok'); });
  else await saveWindows(true);
});
$('btnTone').addEventListener('click', playTone);
$('btnCable').addEventListener('click', () => switchOutput('cable'));
$('btnLocal').addEventListener('click', () => switchOutput('realtek'));
$('btnDiscover').addEventListener('click', () => discover(true));
$('btnRefresh').addEventListener('click', () => withBusy('正在读取设备状态…', async () => { const ok = await refreshPhone(false); if (ok) { toast('状态已刷新', 'ok'); setAction('状态已刷新'); } else throw new Error('无法连接设备'); }));
$('btnApplyLatency').addEventListener('click', applyLatency);
$('btnApplyForce').addEventListener('click', () => applyOutput(false));
$('btnAutoForce').addEventListener('click', () => applyOutput(true));
$('btnWinHigh').addEventListener('click', toggleWindowsHigh);
$('btnBackendAndroid').addEventListener('click', () => selectBackend('android'));
$('btnBackendAlsa').addEventListener('click', () => selectBackend('alsa'));
$('btnApplyLatency').disabled = true;

(async function init() {
  await refreshState(true);
  if (state && state.phone) renderPhone(state.phone, true);
  const ok = await refreshPhone(true);
  if (!ok) await discover(false);
  setInterval(() => refreshState(false), 4000);
  setInterval(async () => { if (!busy && phoneOnline) { try { const r = await api('/api/phone/status?endpoint=' + encodeURIComponent(ui.endpoint.value.trim())); renderPhone(r.status, !dirtyLatency); } catch (e) { renderOffline(e.message); } } }, 2200);
  setInterval(() => refreshState(false), 1000);
})();

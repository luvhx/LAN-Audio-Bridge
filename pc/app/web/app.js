(() => {
  'use strict';
  const $ = id => document.getElementById(id);
  const logMode = new URLSearchParams(location.search).get('view') === 'logs';
  let state = null;
  let busy = false;
  let dirty = false;
  let toastTimer = 0;
  let deviceKey = '';
  let logWindow = null;
  let lastLogText = '';
  let logPaintPending = false;

  async function api(path, options = {}) {
    const response = await fetch(path, { cache: 'no-store', ...options });
    let data = null;
    try { data = await response.json(); } catch (_) { }
    if (!response.ok || !data || data.ok === false) {
      throw new Error((data && data.error) || ('请求失败 (' + response.status + ')'));
    }
    return data;
  }

  function post(path, body = '') {
    return api(path, {
      method: 'POST',
      headers: { 'Content-Type': 'application/x-www-form-urlencoded;charset=UTF-8' },
      body
    });
  }

  function toast(message, bad = false) {
    const el = $('toast');
    if (!el) return;
    el.textContent = message || '';
    el.className = 'toast show' + (bad ? ' bad' : '');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => { el.className = 'toast'; }, bad ? 5200 : 2600);
  }

  function numberOr(value, fallback) {
    const n = Number(value);
    return Number.isFinite(n) ? n : fallback;
  }

  // ---------- Log secondary window ----------
  if (logMode) {
    document.body.classList.add('log-mode');
    $('appShell').hidden = true;
    $('logShell').hidden = false;
    document.title = '运行日志 - LAN Audio Bridge';

    const refreshLogs = async () => {
      try {
        const data = await api('/api/logs');
        const lines = [];
        (data.actions || []).forEach(line => lines.push(String(line)));
        const sender = data.sender || [];
        if (sender.length) {
          lines.push('──── 发送端日志 ────');
          sender.forEach(line => lines.push(String(line)));
        }
        const text = lines.length ? lines.join('\n') : '暂无日志';
        const el = $('logView');
        const nearBottom = el.scrollHeight - el.scrollTop - el.clientHeight < 80;
        if (text !== lastLogText) {
          lastLogText = text;
          el.textContent = text;
          if (nearBottom || !logPaintPending) el.scrollTop = el.scrollHeight;
        }
        logPaintPending = true;
        $('logAction').textContent = '自动更新';
        $('logAction').style.color = '';
      } catch (_) {
        $('logAction').textContent = '服务未响应';
        $('logAction').style.color = '#c42b1c';
      }
    };
    refreshLogs();
    setInterval(refreshLogs, 1500);
    return;
  }

  // ---------- Main Web console ----------
  const ui = {
    badge: $('senderBadge'), title: $('statusTitle'), summary: $('linkSummary'), telemetry: $('telemetry'),
    micStatus: $('micStatus'), micDevice: $('micDevice'), btnMic: $('btnMic'),
    form: $('settingsForm'), destination: $('destination'), port: $('port'), device: $('captureDevice'),
    buffer: $('captureBuffer'), autoStart: $('autoStart'), discoverPanel: $('discoverPanel'),
    defaultOutput: $('defaultOutput'), btnDiscover: $('btnDiscover'), btnCable: $('btnCable'), btnLocal: $('btnLocal'),
    btnSave: $('btnSave'), btnToggle: $('btnToggle'), btnTone: $('btnTone'), btnLogs: $('btnLogs'),
    latencyValue: $('latencyValue'), latencyFrames: $('latencyFrames')
  };
  const actionButtons = [ui.btnMic, ui.btnDiscover, ui.btnCable, ui.btnLocal, ui.btnSave, ui.btnToggle, ui.btnTone];

  function syncButtons() {
    actionButtons.forEach(button => { if (button) button.disabled = busy; });
    ui.autoStart.disabled = busy;
  }

  async function withBusy(work) {
    if (busy) return null;
    busy = true;
    syncButtons();
    try { return await work(); }
    catch (error) { toast(error.message || String(error), true); return null; }
    finally { busy = false; syncButtons(); }
  }

  function badge(text, cls) {
    ui.badge.className = 'badge ' + cls;
    ui.badge.querySelector('span').textContent = text;
  }

  function populateDevices(cfg, devices) {
    const list = Array.isArray(devices) ? devices : [];
    const wanted = dirty ? ui.device.value : String(cfg.captureDevice || '');
    const key = list.join('\u0000') + '\u0001' + (dirty ? '' : wanted);
    if (key === deviceKey) return;
    deviceKey = key;
    ui.device.textContent = '';
    list.forEach(name => {
      const option = document.createElement('option');
      option.value = name;
      option.textContent = name;
      ui.device.appendChild(option);
    });
    let selected = Array.from(ui.device.options).find(option => option.value === wanted);
    if (!selected && wanted) {
      selected = Array.from(ui.device.options).find(option => option.value.indexOf(wanted + ' (') === 0);
    }
    if (selected) ui.device.value = selected.value;
  }

  function renderSpeaker(phone, cfg, rt) {
    const wire = String(cfg.wireFormat || '');
    let title = rt.senderRunning ? '正在发送' : '已停止';
    if (wire) title += '，' + wire.toUpperCase();
    if (wire === 'opus' && cfg.opusBitrateKbps) title += ' ' + cfg.opusBitrateKbps + 'kbps';
    if (cfg.captureBufferMs) title += '，采集 ' + cfg.captureBufferMs + 'ms';
    if (numberOr(rt.endpointRate, 0) > 0) title += '，端点 ' + rt.endpointRate + ' Hz';
    ui.title.textContent = title;
    ui.defaultOutput.textContent = rt.defaultOutput || '未检测到默认输出';
    ui.btnToggle.textContent = rt.senderRunning ? '停止发送' : '开始发送';
    badge(rt.senderRunning ? '正在发送' : '已停止', rt.senderRunning ? 'running' : 'neutral');

    if (!phone || !phone.ok) {
      ui.summary.textContent = '接收端未连接';
      ui.summary.className = 'summary warn';
      ui.telemetry.textContent = phone ? (phone.error || '等待读取手机接收端状态。') : '等待读取手机接收端状态。';
      ui.latencyValue.textContent = '—';
      ui.latencyFrames.textContent = '';
      return;
    }
    const backend = String(phone.active_backend || phone.backend || '');
    const route = String(phone.preferred_route || '');
    const rootMode = backend === 'alsa' || backend === 'root_alsa' || phone.engine_mode === 'root_alsa' || route === 'alsa';
    const activeWire = String(phone.wire_format || '');
    const preferredWire = String(phone.preferred_wire_format || '');
    const expected = rootMode ? 's32' : (preferredWire || activeWire);
    const active = phone.pcm_state === 'RUNNING';
    const running = !!phone.receiver_running;
    const present = !!phone.pcm_present;
    const summary = running ? (present ? 'USB DAC 已连接' : '未检测到 USB DAC') : '接收端未运行';
    ui.summary.textContent = summary;
    ui.summary.className = 'summary ' + (running && present ? 'good' : 'warn');
    const formatText = active
      ? '编码 ' + expected.toUpperCase() + (expected === 'opus' ? ' 48 kHz' : '') + ' · 输出 ' + (phone.pcm_format || '—') + ' / ' + (phone.pcm_rate == null ? '—' : phone.pcm_rate) + ' Hz / ' + (phone.pcm_channels == null ? '—' : phone.pcm_channels) + '声道'
      : '编码 ' + (expected ? expected.toUpperCase() : '—') + (expected === 'opus' ? ' 48 kHz' : '') + ' · 等待音频流';
    let detail = 'PID ' + (phone.receiver_pid == null ? '—' : phone.receiver_pid) + ' · ' + (backend || '—') + ' · ' + (phone.pcm_state || '—') + '\n' + formatText;
    const underruns = numberOr(phone.underruns, 0);
    const errors = numberOr(phone.log_errors, 0);
    if (underruns > 0) detail += ' · 欠载 ' + underruns;
    if (errors > 0) detail += ' · 错误 ' + errors;
    ui.telemetry.textContent = detail;
    const latency = numberOr(phone.latency_ms, numberOr(phone.preferred_receiver_latency_ms, 0));
    if (latency > 0) {
      ui.latencyValue.textContent = latency + ' ms';
      const frames = numberOr(phone.buffer_frames, 0);
      ui.latencyFrames.textContent = frames > 0 ? '目标分配约 ' + frames + ' 帧' : '';
    } else {
      ui.latencyValue.textContent = '—';
      ui.latencyFrames.textContent = '';
    }
  }

  function renderMic(mic) {
    const enabled = !!mic.enabled;
    const stateName = String(mic.state || 'off');
    const error = String(mic.error || '');
    let text = '未开启';
    let cls = '';
    if (!enabled) {
      text = '未开启';
    } else if (error) {
      text = error;
      cls = 'bad';
    } else if (stateName === 'receiving') {
      text = '正在接收 · 48 kHz · 单声道';
      cls = 'good';
    } else if (stateName === 'connected') {
      text = '已连接，等待音频';
      cls = 'warn';
    } else {
      text = '等待手机连接';
      cls = 'warn';
    }
    ui.micStatus.textContent = text;
    ui.micStatus.className = 'mic-status ' + cls;
    ui.btnMic.textContent = enabled ? '停止麦克风' : '开启麦克风';
    ui.micDevice.textContent = '虚拟麦克风：' + (mic.microphone || '—');
  }

  function renderState(st, forceFill = false) {
    state = st || {};
    const cfg = state.config || {};
    const rt = state.runtime || {};
    renderSpeaker(state.phone, cfg, rt);
    renderMic(state.mic || {});
    populateDevices(cfg, state.devices);
    if (forceFill || !dirty) {
      ui.destination.value = cfg.destination || '';
      ui.port.value = cfg.port || 4010;
      ui.buffer.value = cfg.captureBufferMs || 20;
      dirty = false;
    }
    ui.autoStart.checked = !!rt.autoStartEnabled;
    syncButtons();
  }

  async function refreshState() {
    if (busy) return;
    try { renderState(await api('/api/state')); }
    catch (error) {
      badge('服务未响应', 'neutral');
      if (!state) ui.telemetry.textContent = '无法连接本地服务：' + error.message;
    }
  }

  function formBody() {
    const ip = ui.destination.value.trim();
    if (!ip) throw new Error('请输入手机接收端IP');
    const udpPort = Number(ui.port.value.trim());
    if (!Number.isInteger(udpPort) || udpPort < 1 || udpPort > 65535) throw new Error('UDP端口必须是1–65535');
    const cfg = (state && state.config) || {};
    return new URLSearchParams({
      destination: ip,
      port: String(udpPort),
      captureDevice: ui.device.value || '',
      captureBufferMs: ui.buffer.value.trim(),
      receiverLatencyMs: String(cfg.receiverLatencyMs == null ? 500 : cfg.receiverLatencyMs),
      controlEndpoint: ip + ':4011',
      autoStart: ui.autoStart.checked ? '1' : '0',
      wireFormat: cfg.wireFormat || 'opus'
    }).toString();
  }

  async function saveAndApply(successText) {
    const result = await post('/api/windows/save', formBody());
    dirty = false;
    deviceKey = '';
    if (result && result.runtime) renderState(result, true);
    else renderState(await api('/api/state'), false);
    toast(successText || '配置已应用');
  }

  function showDiscover(items, message) {
    const panel = ui.discoverPanel;
    panel.textContent = '';
    panel.hidden = false;
    if (!items.length) {
      const p = document.createElement('p');
      p.className = 'discover-empty';
      p.textContent = message || '未发现接收端';
      panel.appendChild(p);
      return;
    }
    items.forEach(item => {
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'discover-item';
      const title = document.createElement('b');
      title.textContent = item.name + (item.ip ? ' · ' + item.ip : '');
      const detail = document.createElement('span');
      detail.textContent = item.detail || item.endpoint || '';
      button.appendChild(title);
      button.appendChild(detail);
      button.addEventListener('click', () => {
        withBusy(async () => {
          const result = await post('/api/discover/select', new URLSearchParams({ endpoint: item.endpoint || item.ip }).toString());
          dirty = false;
          deviceKey = '';
          renderState(result, true);
          panel.hidden = true;
          toast('已切换到 ' + item.endpoint);
        });
      });
      panel.appendChild(button);
    });
  }

  ui.form.addEventListener('input', event => {
    if (event.target !== ui.autoStart) dirty = true;
  });
  ui.form.addEventListener('submit', event => event.preventDefault());

  ui.autoStart.addEventListener('change', () => {
    if (busy) return;
    const wanted = ui.autoStart.checked;
    withBusy(async () => {
      const result = await post('/api/windows/autostart', 'enabled=' + (wanted ? '1' : '0'));
      renderState(result, false);
      toast(wanted ? '开机自启已开启' : '开机自启已关闭');
    }).then(() => {
      if (!busy && state && state.runtime) ui.autoStart.checked = !!state.runtime.autoStartEnabled;
    });
  });

  ui.btnMic.addEventListener('click', () => {
    withBusy(async () => {
      const enabled = !!(state && state.mic && state.mic.enabled);
      const result = await post(enabled ? '/api/mic/stop' : '/api/mic/start');
      renderState(result, false);
      if (!enabled && result.mic && result.mic.error) toast(result.mic.error, true);
      else toast(enabled ? '手机麦克风已停止' : '手机麦克风已开启');
    });
  });

  ui.btnSave.addEventListener('click', () => {
    withBusy(async () => {
      try { await saveAndApply('配置已应用'); }
      catch (error) { toast(error.message, true); }
    });
  });

  ui.btnToggle.addEventListener('click', () => {
    withBusy(async () => {
      try {
        const running = !!(state && state.runtime && state.runtime.senderRunning);
        if (running) {
          await post('/api/sender/stop');
          renderState(await api('/api/state'), false);
          toast('已停止发送');
        } else if (state && state.mic && state.mic.enabled) {
          toast('请先停止手机麦克风，再开始发送Windows音频。', true);
        } else {
          await saveAndApply('已开始发送');
        }
      } catch (error) { toast(error.message, true); }
    });
  });

  ui.btnTone.addEventListener('click', () => {
    withBusy(async () => {
      try {
        await post('/api/test-tone');
        toast('正在通过 Windows 默认输出播放测试音');
        ui.btnTone.textContent = '播放中…';
        setTimeout(() => { ui.btnTone.textContent = '播放测试音'; }, 8000);
      } catch (error) { toast(error.message, true); }
    });
  });

  ui.btnCable.addEventListener('click', () => {
    withBusy(async () => {
      try {
        const result = await post('/api/output/switch', new URLSearchParams({ mode: 'cable' }).toString());
        renderState(result, false);
        toast('Windows 默认输出已切到虚拟声卡');
      } catch (error) { toast(error.message, true); }
    });
  });

  ui.btnLocal.addEventListener('click', () => {
    withBusy(async () => {
      try {
        const result = await post('/api/output/switch', new URLSearchParams({ mode: 'realtek' }).toString());
        renderState(result, false);
        toast('已停止发送并恢复本机扬声器');
      } catch (error) { toast(error.message, true); }
    });
  });

  ui.btnDiscover.addEventListener('click', () => {
    withBusy(async () => {
      try {
        ui.discoverPanel.hidden = false;
        ui.discoverPanel.textContent = '正在搜索局域网接收端…';
        const result = await post('/api/discover/list');
        showDiscover(Array.isArray(result.devices) ? result.devices : [], result.message);
      } catch (error) { toast(error.message, true); }
    });
  });

  ui.btnLogs.addEventListener('click', () => {
    if (logWindow && !logWindow.closed) {
      logWindow.focus();
      return;
    }
    logWindow = window.open('?view=logs', 'lan-audio-logs', 'popup=yes,width=880,height=650,resizable=yes,scrollbars=yes');
    if (!logWindow) toast('浏览器阻止了日志窗口，请允许此站点的弹出窗口。', true);
  });

  renderState({ config: {}, runtime: {}, mic: {} }, true);
  refreshState();
  setInterval(refreshState, 1800);
})();

(() => {
  'use strict';

  const $ = (selector, root = document) => root.querySelector(selector);
  const $$ = (selector, root = document) => Array.from(root.querySelectorAll(selector));

  const VIEW_META = {
    overview: ['概览', '设备在线状态、检测良率与最新告警'],
    devices: ['设备管理', '维护设备分组、阈值与启停状态'],
    telemetry: ['遥测数据', '查询设备上报的采集数据'],
    alarms: ['告警中心', '处理阈值告警：确认与解决'],
    commands: ['指令中心', '向设备下发指令并跟踪执行结果'],
    inspections: ['检测记录', '视觉检测结果、良率与缺陷分布'],
    audit: ['审计日志', '关键操作留痕（仅管理员）']
  };

  const state = {
    token: sessionStorage.getItem('dv_token') || '',
    user: null,
    view: 'overview',
    groups: [],
    devices: [],
    devicesResult: null,
    deviceState: { page: 1, pageSize: 10, groupId: '', status: '', keyword: '' },
    telemetryState: { page: 1, pageSize: 20, deviceId: '', from: '', to: '' },
    alarmState: { page: 1, pageSize: 15, status: '', severity: '' },
    commandState: { page: 1, pageSize: 15 },
    inspectionState: { page: 1, pageSize: 15, result: '', station: '' },
    auditState: { page: 1, pageSize: 20, action: '' }
  };

  try {
    state.user = JSON.parse(sessionStorage.getItem('dv_user') || 'null');
  } catch {
    state.user = null;
  }

  function esc(value) {
    return String(value ?? '').replace(/[&<>"']/g, ch => ({
      '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
    }[ch]));
  }

  function fmtTime(iso) {
    if (!iso) return '-';
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return '-';
    return d.toLocaleString('zh-CN', { hour12: false });
  }

  function fmtNum(value, digits = 2) {
    if (value === null || value === undefined || value === '') return '-';
    const n = Number(value);
    if (!Number.isFinite(n)) return '-';
    return n.toLocaleString('zh-CN', { maximumFractionDigits: digits });
  }

  function roleLabel(role) {
    return { Admin: '管理员', Operator: '操作员', Viewer: '只读访客', Collector: '采集端' }[role] || role || '-';
  }

  function canOperate() {
    return !!state.user && (state.user.role === 'Admin' || state.user.role === 'Operator');
  }

  function isAdmin() {
    return !!state.user && state.user.role === 'Admin';
  }

  const content = $('#content');
  const modalRoot = $('#modal-root');
  const toastRoot = $('#toast-root');

  function loadingHtml(text = '加载中…') {
    return `<div class="loading">${esc(text)}</div>`;
  }

  function toast(message, type = 'info') {
    const el = document.createElement('div');
    el.className = `toast ${type}`;
    el.textContent = message;
    toastRoot.appendChild(el);
    window.setTimeout(() => el.remove(), 3200);
  }

  async function api(path, options = {}) {
    const opts = { method: options.method || 'GET', headers: { ...(options.headers || {}) } };
    if (state.token) opts.headers.Authorization = `Bearer ${state.token}`;
    if (options.body !== undefined) {
      opts.headers['Content-Type'] = 'application/json';
      opts.body = JSON.stringify(options.body);
    }

    const res = await fetch(path, opts);
    if (res.status === 401 && state.token) {
      logout(true);
      throw new Error('登录已过期，请重新登录');
    }

    if (!res.ok) {
      let message = `请求失败（HTTP ${res.status}）`;
      try {
        const data = await res.json();
        message = data.detail || data.title || message;
        if (data.errors) {
          const details = Object.values(data.errors).flat().join('；');
          if (details) message = details;
        }
      } catch {
        // keep default message
      }
      throw new Error(message);
    }

    if (res.status === 204) return null;
    const contentType = res.headers.get('content-type') || '';
    return contentType.includes('json') ? res.json() : res.text();
  }

  function badge(text, cls = '') {
    return `<span class="badge ${cls}">${esc(text)}</span>`;
  }

  function deviceStatusBadge(status) {
    if (status === 'Online') return badge('在线', 'ok');
    if (status === 'Offline') return badge('离线', 'warn');
    if (status === 'Disabled') return badge('停用', '');
    return badge(status || '-', '');
  }

  function alarmSeverityBadge(severity) {
    return severity === 'Critical' ? badge('严重', 'danger') : badge('预警', 'warn');
  }

  function alarmStatusBadge(status) {
    if (status === 'Open') return badge('未处理', 'danger');
    if (status === 'Acknowledged') return badge('已确认', 'warn');
    if (status === 'Resolved') return badge('已解决', 'ok');
    return badge(status || '-', '');
  }

  function commandStatusBadge(status) {
    if (status === 'Pending') return badge('待下发', 'info');
    if (status === 'Sent') return badge('已下发', 'warn');
    if (status === 'Completed') return badge('已完成', 'ok');
    if (status === 'Failed') return badge('失败', 'danger');
    return badge(status || '-', '');
  }

  function resultBadge(result) {
    return result === 'OK' ? badge('OK', 'ok') : badge('NG', 'danger');
  }

  function pagerHtml(result) {
    const totalPages = Math.max(1, Math.ceil(result.total / result.pageSize));
    return `<div class="pager">
      <span>共 ${result.total} 条 · 第 ${result.page} / ${totalPages} 页</span>
      <button type="button" class="btn btn-sm" data-page="prev" ${result.page <= 1 ? 'disabled' : ''}>上一页</button>
      <button type="button" class="btn btn-sm" data-page="next" ${result.page >= totalPages ? 'disabled' : ''}>下一页</button>
    </div>`;
  }

  function bindPager(container, result, onPage) {
    const prev = container.querySelector('[data-page="prev"]');
    const next = container.querySelector('[data-page="next"]');
    if (prev) prev.addEventListener('click', () => { if (result.page > 1) onPage(result.page - 1); });
    if (next) next.addEventListener('click', () => {
      const totalPages = Math.max(1, Math.ceil(result.total / result.pageSize));
      if (result.page < totalPages) onPage(result.page + 1);
    });
  }

  function closeModal() {
    modalRoot.classList.add('hidden');
    modalRoot.innerHTML = '';
  }

  function openModal(title, bodyHtml, onSubmit, onOpened) {
    modalRoot.innerHTML = `
      <div class="modal-backdrop"></div>
      <div class="modal" role="dialog" aria-modal="true" aria-label="${esc(title)}">
        <div class="modal-head">
          <h3>${esc(title)}</h3>
          <button type="button" class="icon-btn" data-modal-close aria-label="关闭">&times;</button>
        </div>
        <form class="modal-body" id="modal-form">
          ${bodyHtml}
          <div class="modal-foot">
            <button type="button" class="btn" data-modal-close>取消</button>
            <button type="submit" class="btn btn-primary" id="modal-submit">保存</button>
          </div>
        </form>
      </div>`;
    modalRoot.classList.remove('hidden');

    const close = () => closeModal();
    $$('[data-modal-close]', modalRoot).forEach(btn => btn.addEventListener('click', close));
    $('.modal-backdrop', modalRoot).addEventListener('click', close);

    const form = $('#modal-form', modalRoot);
    form.addEventListener('submit', async event => {
      event.preventDefault();
      const submit = $('#modal-submit', modalRoot);
      submit.disabled = true;
      try {
        await onSubmit(new FormData(form), close);
      } catch (err) {
        toast(err.message || '操作失败', 'error');
      } finally {
        submit.disabled = false;
      }
    });

    if (typeof onOpened === 'function') onOpened(modalRoot, close);
    const firstInput = modalRoot.querySelector('input:not([type="checkbox"]), select, textarea');
    if (firstInput) firstInput.focus();
  }

  function showLogin() {
    $('#app-shell').classList.add('hidden');
    $('#login-view').classList.remove('hidden');
    const errorBox = $('#login-error');
    errorBox.classList.add('hidden');
    errorBox.textContent = '';
    $('#login-password').value = '';
  }

  function showApp() {
    $('#login-view').classList.add('hidden');
    $('#app-shell').classList.remove('hidden');
    $('#user-name').textContent = state.user ? state.user.displayName : '-';
    $('#user-role').textContent = state.user ? roleLabel(state.user.role) : '-';
    $$('#nav button[data-admin="true"]').forEach(btn => btn.classList.toggle('hidden', !isAdmin()));
  }

  function logout(expired = false) {
    state.token = '';
    state.user = null;
    sessionStorage.removeItem('dv_token');
    sessionStorage.removeItem('dv_user');
    closeModal();
    showLogin();
    if (expired) toast('登录已过期，请重新登录', 'error');
  }

  async function handleLogin(event) {
    event.preventDefault();
    const errorBox = $('#login-error');
    errorBox.classList.add('hidden');
    const button = $('#login-btn');
    button.disabled = true;
    button.textContent = '登录中…';
    try {
      const res = await api('/api/auth/login', {
        method: 'POST',
        body: {
          userName: $('#login-username').value.trim(),
          password: $('#login-password').value
        }
      });
      state.token = res.token;
      state.user = res.user;
      sessionStorage.setItem('dv_token', res.token);
      sessionStorage.setItem('dv_user', JSON.stringify(res.user));
      showApp();
      navigate(state.view || 'overview');
    } catch (err) {
      errorBox.textContent = err.message || '登录失败';
      errorBox.classList.remove('hidden');
    } finally {
      button.disabled = false;
      button.textContent = '登录';
    }
  }

  function navigate(view) {
    const allowed = Object.keys(VIEW_META);
    if (!allowed.includes(view)) view = 'overview';
    if (view === 'audit' && !isAdmin()) view = 'overview';
    state.view = view;
    if (location.hash !== `#${view}`) history.replaceState(null, '', `#${view}`);
    $$('#nav button').forEach(btn => btn.classList.toggle('active', btn.dataset.view === view));
    renderView();
  }

  function renderError(err) {
    content.innerHTML = `<div class="error-box">加载失败：${esc(err && err.message ? err.message : '未知错误')}</div>`;
  }

  async function renderView() {
    const meta = VIEW_META[state.view] || VIEW_META.overview;
    $('#page-title').textContent = meta[0];
    $('#page-subtitle').textContent = meta[1];
    content.innerHTML = loadingHtml();
    try {
      switch (state.view) {
        case 'overview': await renderOverview(); break;
        case 'devices': await renderDevices(); break;
        case 'telemetry': await renderTelemetry(); break;
        case 'alarms': await renderAlarms(); break;
        case 'commands': await renderCommands(); break;
        case 'inspections': await renderInspections(); break;
        case 'audit': await renderAudit(); break;
        default: await renderOverview();
      }
    } catch (err) {
      renderError(err);
    }
  }

  /* ---------------- Shared loaders ---------------- */

  async function loadGroups() {
    state.groups = await api('/api/device-groups');
    return state.groups;
  }

  async function loadDeviceOptions() {
    const res = await api('/api/devices?page=1&pageSize=200');
    state.devices = res.items || [];
    return state.devices;
  }

  /* ---------------- Overview ---------------- */

  async function renderOverview() {
    const s = await api('/api/dashboard/summary');

    const statCards = `
      <div class="stat-grid">
        <div class="stat-card">
          <div class="stat-label">在线设备</div>
          <div class="stat-value">${s.deviceOnline}<span class="stat-sub">/ ${s.deviceTotal}</span></div>
          <div class="stat-foot">离线 ${s.deviceOffline} · 停用 ${s.deviceDisabled} · 分组 ${s.groupCount}</div>
        </div>
        <div class="stat-card">
          <div class="stat-label">今日检测</div>
          <div class="stat-value">${s.inspectionsTodayTotal}</div>
          <div class="stat-foot">OK ${s.inspectionsTodayOk} · NG ${s.inspectionsTodayNg}</div>
        </div>
        <div class="stat-card">
          <div class="stat-label">今日良率</div>
          <div class="stat-value ${s.inspectionsTodayYieldRate >= 95 ? 'ok' : (s.inspectionsTodayYieldRate >= 85 ? 'warn' : 'danger')}">${fmtNum(s.inspectionsTodayYieldRate, 1)}<span class="stat-sub">%</span></div>
          <div class="stat-foot">按当日检测记录计算</div>
        </div>
        <div class="stat-card">
          <div class="stat-label">未处理告警</div>
          <div class="stat-value ${s.alarmsOpen + s.alarmsAcknowledged > 0 ? 'danger' : 'ok'}">${s.alarmsOpen + s.alarmsAcknowledged}</div>
          <div class="stat-foot">未处理 ${s.alarmsOpen} · 已确认 ${s.alarmsAcknowledged} · 严重未关闭 ${s.alarmsCriticalOpen}</div>
        </div>
        <div class="stat-card">
          <div class="stat-label">近 24 小时遥测</div>
          <div class="stat-value">${s.telemetryLast24h}</div>
          <div class="stat-foot">近 24 小时告警 ${s.alarmsLast24h} 条</div>
        </div>
      </div>`;

    const trendRows = (s.dailyTrend || []).map(d => `
      <tr>
        <td class="nowrap">${esc(d.date)}</td>
        <td>${d.inspections}</td>
        <td>${d.ok}</td>
        <td>${d.ng}</td>
        <td>
          <div style="display:flex;align-items:center;gap:8px">
            <div class="bar ok" style="flex:1"><span style="width:${Math.max(0, Math.min(100, Number(d.yieldRate) || 0))}%"></span></div>
            <span class="small nowrap">${fmtNum(d.yieldRate, 1)}%</span>
          </div>
        </td>
        <td>${d.alarms}</td>
      </tr>`).join('');

    const trendPanel = `
      <section class="panel">
        <h2>近 7 天检测与告警</h2>
        <div class="table-wrap">
          <table>
            <thead><tr><th>日期</th><th>检测数</th><th>OK</th><th>NG</th><th>良率</th><th>告警数</th></tr></thead>
            <tbody>${trendRows || '<tr><td colspan="6" class="empty">暂无数据</td></tr>'}</tbody>
          </table>
        </div>
      </section>`;

    const alarmItems = (s.recentAlarms || []).map(a => `
      <div class="list-item">
        <div class="grow">
          <div class="title">${esc(a.deviceName)} ${alarmSeverityBadge(a.severity)}</div>
          <div class="meta">${esc(a.message)}</div>
          <div class="meta">${fmtTime(a.createdAtUtc)}</div>
        </div>
        ${alarmStatusBadge(a.status)}
      </div>`).join('') || '<div class="empty">暂无告警</div>';

    const inspectionRows = (s.recentInspections || []).map(i => `
      <tr>
        <td class="nowrap">${fmtTime(i.inspectedAtUtc)}</td>
        <td>${esc(i.station)}</td>
        <td>${esc(i.productCode || '-')}</td>
        <td>${resultBadge(i.result)}</td>
        <td>${esc(i.defectType || '-')}</td>
        <td>${fmtNum(i.measuredWidthMm, 3)}</td>
      </tr>`).join('');

    content.innerHTML = `
      ${statCards}
      <div class="grid-2">
        ${trendPanel}
        <section class="panel">
          <h2>最新告警</h2>
          <div class="list">${alarmItems}</div>
        </section>
      </div>
      <section class="panel">
        <div class="panel-head">
          <h2>最新检测记录</h2>
          <button type="button" class="btn btn-sm" id="overview-goto-inspections">查看全部</button>
        </div>
        <div class="table-wrap">
          <table>
            <thead><tr><th>检测时间</th><th>工位</th><th>产品</th><th>结果</th><th>缺陷类型</th><th>宽度(mm)</th></tr></thead>
            <tbody>${inspectionRows || '<tr><td colspan="6" class="empty">暂无检测记录</td></tr>'}</tbody>
          </table>
        </div>
      </section>`;

    const gotoBtn = $('#overview-goto-inspections', content);
    if (gotoBtn) gotoBtn.addEventListener('click', () => navigate('inspections'));
  }

  /* ---------------- Devices ---------------- */

  async function fetchDevices() {
    const s = state.deviceState;
    const params = new URLSearchParams({ page: s.page, pageSize: s.pageSize });
    if (s.groupId) params.set('groupId', s.groupId);
    if (s.status) params.set('status', s.status);
    if (s.keyword) params.set('keyword', s.keyword);
    return api(`/api/devices?${params.toString()}`);
  }

  async function reloadDevices() {
    try {
      state.devicesResult = await fetchDevices();
      drawDevices();
    } catch (err) {
      toast(err.message, 'error');
    }
  }

  async function renderDevices() {
    await loadGroups();
    state.devicesResult = await fetchDevices();
    drawDevices();
  }

  function drawDevices() {
    const s = state.deviceState;
    const result = state.devicesResult;
    const groupOptions = state.groups.map(g =>
      `<option value="${g.id}" ${String(s.groupId) === String(g.id) ? 'selected' : ''}>${esc(g.name)}</option>`).join('');

    const rows = (result.items || []).map(d => `
      <tr>
        <td>
          <strong>${esc(d.name)}</strong>
          <div class="small muted">${esc(d.code)}</div>
        </td>
        <td>${esc(d.groupName)}</td>
        <td>
          ${d.latestValue === null || d.latestValue === undefined
            ? '<span class="muted">-</span>'
            : `<strong>${fmtNum(d.latestValue, 3)}</strong> <span class="small muted">${esc(d.unit)}</span>`}
          ${d.latestCollectedAtUtc ? `<div class="small muted">${fmtTime(d.latestCollectedAtUtc)}</div>` : ''}
        </td>
        <td class="small nowrap">${d.warningThreshold ?? '-'} / ${d.criticalThreshold ?? '-'}</td>
        <td>${deviceStatusBadge(d.status)}</td>
        <td class="small muted nowrap">${fmtTime(d.lastSeenAtUtc)}</td>
        <td class="actions">
          ${canOperate()
            ? `<button type="button" class="btn btn-sm" data-action="edit" data-id="${d.id}">编辑</button>
               <button type="button" class="btn btn-sm btn-danger" data-action="delete" data-id="${d.id}">删除</button>`
            : '<span class="small muted">只读</span>'}
        </td>
      </tr>`).join('');

    content.innerHTML = `
      <section class="panel">
        <div class="toolbar">
          <label class="field">分组
            <select id="dev-group"><option value="">全部分组</option>${groupOptions}</select>
          </label>
          <label class="field">状态
            <select id="dev-status">
              <option value="">全部状态</option>
              <option value="online" ${s.status === 'online' ? 'selected' : ''}>在线</option>
              <option value="offline" ${s.status === 'offline' ? 'selected' : ''}>离线</option>
              <option value="disabled" ${s.status === 'disabled' ? 'selected' : ''}>停用</option>
            </select>
          </label>
          <label class="field">关键字
            <input id="dev-keyword" value="${esc(s.keyword)}" placeholder="名称或编码" maxlength="64" />
          </label>
          <button type="button" class="btn" id="dev-search">查询</button>
          <button type="button" class="btn" id="dev-reset">重置</button>
          <div class="spacer"></div>
          ${canOperate() ? `
            <button type="button" class="btn" id="dev-groups">分组管理</button>
            <button type="button" class="btn btn-primary" id="dev-add">新增设备</button>` : ''}
        </div>
        <div class="table-wrap">
          <table>
            <thead>
              <tr><th>设备</th><th>分组</th><th>最新值</th><th>预警 / 严重阈值</th><th>状态</th><th>最近上报</th><th>操作</th></tr>
            </thead>
            <tbody>${rows || '<tr><td colspan="7" class="empty">没有符合条件的设备</td></tr>'}</tbody>
          </table>
        </div>
        ${pagerHtml(result)}
      </section>`;

    const search = () => {
      s.groupId = $('#dev-group', content).value;
      s.status = $('#dev-status', content).value;
      s.keyword = $('#dev-keyword', content).value.trim();
      s.page = 1;
      reloadDevices();
    };
    $('#dev-search', content).addEventListener('click', search);
    $('#dev-keyword', content).addEventListener('keydown', e => { if (e.key === 'Enter') search(); });
    $('#dev-reset', content).addEventListener('click', () => {
      s.groupId = '';
      s.status = '';
      s.keyword = '';
      s.page = 1;
      reloadDevices();
    });
    bindPager(content, result, page => { s.page = page; reloadDevices(); });

    const addBtn = $('#dev-add', content);
    if (addBtn) addBtn.addEventListener('click', () => openDeviceModal(null));
    const groupsBtn = $('#dev-groups', content);
    if (groupsBtn) groupsBtn.addEventListener('click', openGroupsModal);

    $$('[data-action="edit"]', content).forEach(btn => btn.addEventListener('click', () => {
      const device = (result.items || []).find(d => String(d.id) === btn.dataset.id);
      if (device) openDeviceModal(device);
    }));

    $$('[data-action="delete"]', content).forEach(btn => btn.addEventListener('click', async () => {
      const device = (result.items || []).find(d => String(d.id) === btn.dataset.id);
      if (!device) return;
      if (!confirm(`确定删除设备「${device.name}」吗？已有遥测/告警/指令历史的设备只能停用，不能删除。`)) return;
      try {
        await api(`/api/devices/${device.id}`, { method: 'DELETE' });
        toast('设备已删除', 'success');
        await loadGroups();
        await reloadDevices();
      } catch (err) {
        toast(err.message, 'error');
      }
    }));
  }

  function openDeviceModal(device) {
    const isEdit = !!device;
    const groupOptions = state.groups.map(g =>
      `<option value="${g.id}" ${device && device.groupId === g.id ? 'selected' : ''}>${esc(g.name)}</option>`).join('');

    const body = `
      <div class="form-grid">
        <label>设备编码
          <input name="code" required maxlength="64" value="${esc(device ? device.code : '')}" placeholder="如 IM-03-TEMP" />
        </label>
        <label>设备名称
          <input name="name" required maxlength="100" value="${esc(device ? device.name : '')}" placeholder="如 注塑机 3# 温度" />
        </label>
        <label>所属分组
          <select name="groupId" required>${groupOptions}</select>
        </label>
        <label>单位
          <input name="unit" required maxlength="16" value="${esc(device ? device.unit : '')}" placeholder="℃ / MPa / mm" />
        </label>
        <label>型号
          <input name="model" maxlength="100" value="${esc(device && device.model ? device.model : '')}" />
        </label>
        <label>安装位置
          <input name="location" maxlength="200" value="${esc(device && device.location ? device.location : '')}" />
        </label>
        <label>预警阈值（≥ 触发预警）
          <input name="warningThreshold" type="number" step="any" value="${device && device.warningThreshold !== null ? device.warningThreshold : ''}" />
        </label>
        <label>严重阈值（≥ 触发严重告警）
          <input name="criticalThreshold" type="number" step="any" value="${device && device.criticalThreshold !== null ? device.criticalThreshold : ''}" />
        </label>
        <label class="checkbox-row full">
          <input type="checkbox" name="isEnabled" ${!device || device.isEnabled ? 'checked' : ''} /> 启用设备
        </label>
      </div>`;

    openModal(isEdit ? '编辑设备' : '新增设备', body, async (fd, close) => {
      const toNumberOrNull = value => {
        if (value === null || String(value).trim() === '') return null;
        const n = Number(value);
        return Number.isFinite(n) ? n : null;
      };
      const payload = {
        code: String(fd.get('code') || '').trim(),
        name: String(fd.get('name') || '').trim(),
        groupId: Number(fd.get('groupId')),
        model: String(fd.get('model') || '').trim() || null,
        location: String(fd.get('location') || '').trim() || null,
        unit: String(fd.get('unit') || '').trim(),
        warningThreshold: toNumberOrNull(fd.get('warningThreshold')),
        criticalThreshold: toNumberOrNull(fd.get('criticalThreshold')),
        isEnabled: fd.get('isEnabled') === 'on'
      };

      if (!payload.code || !payload.name || !payload.unit) throw new Error('请填写设备编码、名称和单位');

      if (isEdit) {
        await api(`/api/devices/${device.id}`, { method: 'PUT', body: payload });
      } else {
        await api('/api/devices', { method: 'POST', body: payload });
      }
      close();
      toast(isEdit ? '设备已更新' : '设备已创建', 'success');
      state.deviceState.page = 1;
      await loadGroups();
      await reloadDevices();
    });
  }

  function openGroupsModal() {
    const items = state.groups.map(g => `
      <div class="list-item">
        <div class="grow">
          <div class="title">${esc(g.name)}</div>
          <div class="meta">${esc(g.description || '无描述')} · ${g.deviceCount} 台设备</div>
        </div>
        <button type="button" class="btn btn-sm btn-danger" data-del-group="${g.id}">删除</button>
      </div>`).join('') || '<div class="empty">暂无分组</div>';

    const body = `
      <div class="list">${items}</div>
      <hr style="border:0;border-top:1px solid var(--border);margin:16px 0" />
      <div class="form-grid">
        <label>新分组名称
          <input name="groupName" maxlength="100" placeholder="如 装配车间" />
        </label>
        <label>描述
          <input name="groupDesc" maxlength="300" placeholder="可选" />
        </label>
      </div>`;

    openModal('设备分组管理', body, async (fd, close) => {
      const name = String(fd.get('groupName') || '').trim();
      if (!name) throw new Error('请输入新分组名称');
      await api('/api/device-groups', {
        method: 'POST',
        body: { name, description: String(fd.get('groupDesc') || '').trim() || null }
      });
      close();
      toast('分组已创建', 'success');
      await loadGroups();
      await reloadDevices();
    }, (root, close) => {
      $$('[data-del-group]', root).forEach(btn => btn.addEventListener('click', async () => {
        if (!confirm('确定删除该分组吗？分组下存在设备时无法删除。')) return;
        try {
          await api(`/api/device-groups/${btn.dataset.delGroup}`, { method: 'DELETE' });
          toast('分组已删除', 'success');
          close();
          await loadGroups();
          await reloadDevices();
        } catch (err) {
          toast(err.message, 'error');
        }
      }));
    });
  }

  /* ---------------- Telemetry ---------------- */

  async function fetchTelemetry() {
    const s = state.telemetryState;
    const params = new URLSearchParams({ page: s.page, pageSize: s.pageSize });
    if (s.deviceId) params.set('deviceId', s.deviceId);
    if (s.from) {
      const d = new Date(s.from);
      if (!Number.isNaN(d.getTime())) params.set('fromUtc', d.toISOString());
    }
    if (s.to) {
      const d = new Date(s.to);
      if (!Number.isNaN(d.getTime())) params.set('toUtc', d.toISOString());
    }
    return api(`/api/telemetry?${params.toString()}`);
  }

  async function reloadTelemetry() {
    try {
      drawTelemetry(await fetchTelemetry());
    } catch (err) {
      toast(err.message, 'error');
    }
  }

  async function renderTelemetry() {
    await loadDeviceOptions();
    drawTelemetry(await fetchTelemetry());
  }

  function drawTelemetry(result) {
    const s = state.telemetryState;
    const deviceOptions = state.devices.map(d =>
      `<option value="${d.id}" ${String(s.deviceId) === String(d.id) ? 'selected' : ''}>${esc(d.name)}（${esc(d.code)}）</option>`).join('');

    const rows = (result.items || []).map(t => `
      <tr>
        <td class="nowrap">${fmtTime(t.collectedAtUtc)}</td>
        <td>${esc(t.deviceName)} <span class="small muted">${esc(t.deviceCode)}</span></td>
        <td><strong>${fmtNum(t.value, 3)}</strong> <span class="small muted">${esc(t.unit)}</span></td>
        <td>${esc(t.quality || '-')}</td>
        <td class="small muted nowrap">${fmtTime(t.receivedAtUtc)}</td>
      </tr>`).join('');

    content.innerHTML = `
      <section class="panel">
        <div class="toolbar">
          <label class="field">设备
            <select id="tel-device"><option value="">全部设备</option>${deviceOptions}</select>
          </label>
          <label class="field">开始时间
            <input id="tel-from" type="datetime-local" value="${esc(s.from)}" />
          </label>
          <label class="field">结束时间
            <input id="tel-to" type="datetime-local" value="${esc(s.to)}" />
          </label>
          <button type="button" class="btn" id="tel-search">查询</button>
          <button type="button" class="btn" id="tel-reset">重置</button>
        </div>
        <div class="table-wrap">
          <table>
            <thead><tr><th>采集时间</th><th>设备</th><th>数值</th><th>质量</th><th>接收时间</th></tr></thead>
            <tbody>${rows || '<tr><td colspan="5" class="empty">暂无遥测数据</td></tr>'}</tbody>
          </table>
        </div>
        ${pagerHtml(result)}
      </section>`;

    $('#tel-search', content).addEventListener('click', () => {
      s.deviceId = $('#tel-device', content).value;
      s.from = $('#tel-from', content).value;
      s.to = $('#tel-to', content).value;
      s.page = 1;
      reloadTelemetry();
    });
    $('#tel-reset', content).addEventListener('click', () => {
      s.deviceId = '';
      s.from = '';
      s.to = '';
      s.page = 1;
      reloadTelemetry();
    });
    bindPager(content, result, page => { s.page = page; reloadTelemetry(); });
  }

  /* ---------------- Alarms ---------------- */

  async function fetchAlarms() {
    const s = state.alarmState;
    const params = new URLSearchParams({ page: s.page, pageSize: s.pageSize });
    if (s.status) params.set('status', s.status);
    if (s.severity) params.set('severity', s.severity);
    return api(`/api/alarms?${params.toString()}`);
  }

  async function reloadAlarms() {
    try {
      drawAlarms(await fetchAlarms());
    } catch (err) {
      toast(err.message, 'error');
    }
  }

  async function renderAlarms() {
    drawAlarms(await fetchAlarms());
  }

  function drawAlarms(result) {
    const s = state.alarmState;
    const rows = (result.items || []).map(a => {
      const actions = [];
      if (canOperate()) {
        if (a.status === 'Open') actions.push(`<button type="button" class="btn btn-sm" data-alarm-action="ack" data-id="${a.id}">确认</button>`);
        if (a.status !== 'Resolved') actions.push(`<button type="button" class="btn btn-sm btn-primary" data-alarm-action="resolve" data-id="${a.id}">解决</button>`);
      }
      return `
        <tr>
          <td class="small nowrap">${fmtTime(a.createdAtUtc)}</td>
          <td>${esc(a.deviceName)}<div class="small muted">${esc(a.deviceCode)}</div></td>
          <td>${alarmSeverityBadge(a.severity)}</td>
          <td>${esc(a.message)}</td>
          <td class="nowrap">${fmtNum(a.triggerValue, 3)}</td>
          <td>${alarmStatusBadge(a.status)}</td>
          <td class="small muted">${esc(a.acknowledgedBy || '-')} / ${esc(a.resolvedBy || '-')}</td>
          <td class="actions">${actions.join('') || '<span class="small muted">-</span>'}</td>
        </tr>`;
    }).join('');

    content.innerHTML = `
      <section class="panel">
        <div class="toolbar">
          <label class="field">状态
            <select id="alarm-status">
              <option value="">全部状态</option>
              <option value="Open" ${s.status === 'Open' ? 'selected' : ''}>未处理</option>
              <option value="Acknowledged" ${s.status === 'Acknowledged' ? 'selected' : ''}>已确认</option>
              <option value="Resolved" ${s.status === 'Resolved' ? 'selected' : ''}>已解决</option>
            </select>
          </label>
          <label class="field">级别
            <select id="alarm-severity">
              <option value="">全部级别</option>
              <option value="Warning" ${s.severity === 'Warning' ? 'selected' : ''}>预警</option>
              <option value="Critical" ${s.severity === 'Critical' ? 'selected' : ''}>严重</option>
            </select>
          </label>
          <button type="button" class="btn" id="alarm-search">查询</button>
        </div>
        <div class="table-wrap">
          <table>
            <thead><tr><th>触发时间</th><th>设备</th><th>级别</th><th>内容</th><th>触发值</th><th>状态</th><th>确认 / 解决人</th><th>操作</th></tr></thead>
            <tbody>${rows || '<tr><td colspan="8" class="empty">暂无告警</td></tr>'}</tbody>
          </table>
        </div>
        ${pagerHtml(result)}
      </section>`;

    $('#alarm-search', content).addEventListener('click', () => {
      s.status = $('#alarm-status', content).value;
      s.severity = $('#alarm-severity', content).value;
      s.page = 1;
      reloadAlarms();
    });
    bindPager(content, result, page => { s.page = page; reloadAlarms(); });

    $$('[data-alarm-action]', content).forEach(btn => btn.addEventListener('click', async () => {
      const id = btn.dataset.id;
      const action = btn.dataset.alarmAction;
      try {
        await api(`/api/alarms/${id}/${action}`, { method: 'POST' });
        toast(action === 'ack' ? '告警已确认' : '告警已解决', 'success');
        await reloadAlarms();
      } catch (err) {
        toast(err.message, 'error');
      }
    }));
  }

  /* ---------------- Commands ---------------- */

  async function fetchCommands() {
    const s = state.commandState;
    const params = new URLSearchParams({ page: s.page, pageSize: s.pageSize });
    return api(`/api/commands?${params.toString()}`);
  }

  async function reloadCommands() {
    try {
      drawCommands(await fetchCommands());
    } catch (err) {
      toast(err.message, 'error');
    }
  }

  async function renderCommands() {
    await loadDeviceOptions();
    drawCommands(await fetchCommands());
  }

  function drawCommands(result) {
    const s = state.commandState;
    const deviceOptions = state.devices.map(d =>
      `<option value="${d.id}">${esc(d.name)}（${esc(d.code)}）</option>`).join('');

    const formPanel = canOperate()
      ? `<section class="panel">
          <h2>下发指令</h2>
          <form id="command-form" class="toolbar">
            <label class="field">设备
              <select id="cmd-device" required>${deviceOptions || '<option value="">暂无可用设备</option>'}</select>
            </label>
            <label class="field">指令类型
              <select id="cmd-type">
                <option value="set_interval">set_interval · 设置采集间隔</option>
                <option value="calibrate">calibrate · 校准</option>
                <option value="reboot">reboot · 重启</option>
              </select>
            </label>
            <label class="field" id="cmd-interval-field">采集间隔（秒，1–3600）
              <input id="cmd-interval" type="number" min="1" max="3600" step="1" value="5" />
            </label>
            <label class="field hidden" id="cmd-payload-field" style="flex:1;min-width:220px">参数 JSON（可选，必须是对象）
              <input id="cmd-payload" placeholder='{"note":"manual calibrate"}' />
            </label>
            <button type="submit" class="btn btn-primary">下发指令</button>
          </form>
          <p class="small muted" style="margin:0">采集端轮询到 Pending 指令后执行并回报结果；set_interval 会改变模拟采集周期。</p>
        </section>`
      : `<section class="panel"><p class="small muted" style="margin:0">当前账号为${state.user ? roleLabel(state.user.role) : '只读角色'}，只能查看指令记录，不能下发指令。</p></section>`;

    const rows = (result.items || []).map(c => `
      <tr>
        <td class="mono">#${c.id}</td>
        <td>${esc(c.deviceName)}<div class="small muted">${esc(c.deviceCode)}</div></td>
        <td class="mono">${esc(c.type)}</td>
        <td class="mono small">${esc(c.payloadJson || '-')}</td>
        <td>${commandStatusBadge(c.status)}</td>
        <td>${esc(c.createdBy)}</td>
        <td class="small nowrap">${fmtTime(c.createdAtUtc)}</td>
        <td class="small nowrap">${fmtTime(c.completedAtUtc)}</td>
        <td class="small">${esc(c.resultMessage || '-')}</td>
      </tr>`).join('');

    content.innerHTML = `
      ${formPanel}
      <section class="panel">
        <h2>指令记录</h2>
        <div class="table-wrap">
          <table>
            <thead><tr><th>ID</th><th>设备</th><th>类型</th><th>参数</th><th>状态</th><th>创建人</th><th>创建时间</th><th>完成时间</th><th>执行结果</th></tr></thead>
            <tbody>${rows || '<tr><td colspan="9" class="empty">暂无指令记录</td></tr>'}</tbody>
          </table>
        </div>
        ${pagerHtml(result)}
      </section>`;

    bindPager(content, result, page => { s.page = page; reloadCommands(); });

    const form = $('#command-form', content);
    if (!form) return;

    const typeSelect = $('#cmd-type', content);
    const intervalField = $('#cmd-interval-field', content);
    const payloadField = $('#cmd-payload-field', content);
    const togglePayload = () => {
      const isInterval = typeSelect.value === 'set_interval';
      intervalField.classList.toggle('hidden', !isInterval);
      payloadField.classList.toggle('hidden', isInterval);
    };
    typeSelect.addEventListener('change', togglePayload);
    togglePayload();

    form.addEventListener('submit', async event => {
      event.preventDefault();
      const deviceId = $('#cmd-device', content).value;
      if (!deviceId) { toast('请先选择设备', 'error'); return; }
      const type = typeSelect.value;
      let payload = null;

      if (type === 'set_interval') {
        const interval = Number($('#cmd-interval', content).value);
        if (!Number.isInteger(interval) || interval < 1 || interval > 3600) {
          toast('采集间隔必须是 1–3600 的整数', 'error');
          return;
        }
        payload = { intervalSeconds: interval };
      } else {
        const raw = $('#cmd-payload', content).value.trim();
        if (raw) {
          try {
            payload = JSON.parse(raw);
          } catch {
            toast('参数不是合法的 JSON', 'error');
            return;
          }
          if (payload === null || typeof payload !== 'object' || Array.isArray(payload)) {
            toast('参数 JSON 必须是一个对象', 'error');
            return;
          }
        }
      }

      const button = form.querySelector('button[type="submit"]');
      button.disabled = true;
      try {
        await api(`/api/devices/${deviceId}/commands`, { method: 'POST', body: { type, payload } });
        toast('指令已创建，等待采集端执行', 'success');
        s.page = 1;
        await reloadCommands();
      } catch (err) {
        toast(err.message, 'error');
      } finally {
        button.disabled = false;
      }
    });
  }

  /* ---------------- Inspections ---------------- */

  async function fetchInspections() {
    const s = state.inspectionState;
    const params = new URLSearchParams({ page: s.page, pageSize: s.pageSize });
    if (s.result) params.set('result', s.result);
    if (s.station) params.set('station', s.station);
    return api(`/api/inspections?${params.toString()}`);
  }

  async function reloadInspections() {
    try {
      const [stats, res] = await Promise.all([api('/api/inspections/stats?days=7'), fetchInspections()]);
      drawInspections(stats, res);
    } catch (err) {
      toast(err.message, 'error');
    }
  }

  async function renderInspections() {
    const [stats, res] = await Promise.all([api('/api/inspections/stats?days=7'), fetchInspections()]);
    drawInspections(stats, res);
  }

  function drawInspections(stats, result) {
    const s = state.inspectionState;

    const dailyRows = (stats.daily || []).map(d => `
      <tr>
        <td class="nowrap">${esc(d.date)}</td>
        <td>${d.total}</td>
        <td>${d.ok}</td>
        <td>${d.ng}</td>
        <td>
          <div style="display:flex;align-items:center;gap:8px">
            <div class="bar ok" style="flex:1"><span style="width:${Math.max(0, Math.min(100, Number(d.yieldRate) || 0))}%"></span></div>
            <span class="small nowrap">${fmtNum(d.yieldRate, 1)}%</span>
          </div>
        </td>
      </tr>`).join('');

    const defectItems = (stats.defects || []).map(d => `
      <div class="list-item">
        <div class="grow"><div class="title">${esc(d.defectType)}</div></div>
        <span class="badge danger">${d.count} 次</span>
      </div>`).join('') || '<div class="empty">近 7 天无 NG 缺陷记录</div>';

    const rows = (result.items || []).map(i => `
      <tr>
        <td class="small nowrap">${fmtTime(i.inspectedAtUtc)}</td>
        <td>${esc(i.station)}</td>
        <td>${esc(i.productCode || '-')}<div class="small muted">${esc(i.batchNo || '')}</div></td>
        <td>${resultBadge(i.result)}</td>
        <td>${esc(i.defectType || '-')}</td>
        <td>${fmtNum(i.measuredWidthMm, 3)}</td>
        <td>${fmtNum(i.confidence, 3)}</td>
        <td>${i.durationMs} ms</td>
        <td class="small muted">${esc(i.source || '-')} / ${esc(i.operatorName || '-')}</td>
      </tr>`).join('');

    content.innerHTML = `
      <div class="stat-grid">
        <div class="stat-card"><div class="stat-label">近 7 天检测总数</div><div class="stat-value">${stats.total}</div><div class="stat-foot">OK ${stats.ok} · NG ${stats.ng}</div></div>
        <div class="stat-card"><div class="stat-label">近 7 天良率</div><div class="stat-value ${stats.yieldRate >= 95 ? 'ok' : (stats.yieldRate >= 85 ? 'warn' : 'danger')}">${fmtNum(stats.yieldRate, 1)}<span class="stat-sub">%</span></div><div class="stat-foot">按检测记录统计</div></div>
        <div class="stat-card"><div class="stat-label">平均检测耗时</div><div class="stat-value">${fmtNum(stats.averageDurationMs, 1)}<span class="stat-sub">ms</span></div><div class="stat-foot">视觉检测单件耗时</div></div>
        <div class="stat-card"><div class="stat-label">NG 缺陷种类</div><div class="stat-value">${(stats.defects || []).length}</div><div class="stat-foot">近 7 天 Top 缺陷</div></div>
      </div>
      <div class="grid-2">
        <section class="panel">
          <h2>每日检测趋势（近 7 天）</h2>
          <div class="table-wrap">
            <table>
              <thead><tr><th>日期</th><th>检测数</th><th>OK</th><th>NG</th><th>良率</th></tr></thead>
              <tbody>${dailyRows || '<tr><td colspan="5" class="empty">暂无数据</td></tr>'}</tbody>
            </table>
          </div>
        </section>
        <section class="panel">
          <h2>缺陷分布（近 7 天）</h2>
          <div class="list">${defectItems}</div>
        </section>
      </div>
      <section class="panel">
        <div class="toolbar">
          <label class="field">结果
            <select id="ins-result">
              <option value="">全部</option>
              <option value="OK" ${s.result === 'OK' ? 'selected' : ''}>OK</option>
              <option value="NG" ${s.result === 'NG' ? 'selected' : ''}>NG</option>
            </select>
          </label>
          <label class="field">工位
            <input id="ins-station" value="${esc(s.station)}" placeholder="如 视觉工位-A" maxlength="64" />
          </label>
          <button type="button" class="btn" id="ins-search">查询</button>
          <button type="button" class="btn" id="ins-reset">重置</button>
        </div>
        <div class="table-wrap">
          <table>
            <thead><tr><th>检测时间</th><th>工位</th><th>产品 / 批次</th><th>结果</th><th>缺陷</th><th>宽度(mm)</th><th>置信度</th><th>耗时</th><th>来源 / 操作人</th></tr></thead>
            <tbody>${rows || '<tr><td colspan="9" class="empty">暂无检测记录</td></tr>'}</tbody>
          </table>
        </div>
        ${pagerHtml(result)}
      </section>`;

    const search = () => {
      s.result = $('#ins-result', content).value;
      s.station = $('#ins-station', content).value.trim();
      s.page = 1;
      reloadInspections();
    };
    $('#ins-search', content).addEventListener('click', search);
    $('#ins-station', content).addEventListener('keydown', e => { if (e.key === 'Enter') search(); });
    $('#ins-reset', content).addEventListener('click', () => {
      s.result = '';
      s.station = '';
      s.page = 1;
      reloadInspections();
    });
    bindPager(content, result, page => { s.page = page; reloadInspections(); });
  }

  /* ---------------- Audit ---------------- */

  async function fetchAudit() {
    const s = state.auditState;
    const params = new URLSearchParams({ page: s.page, pageSize: s.pageSize });
    if (s.action) params.set('action', s.action);
    return api(`/api/audit-logs?${params.toString()}`);
  }

  async function reloadAudit() {
    try {
      drawAudit(await fetchAudit());
    } catch (err) {
      toast(err.message, 'error');
    }
  }

  async function renderAudit() {
    if (!isAdmin()) {
      content.innerHTML = '<div class="error-box">仅管理员可以查看审计日志。</div>';
      return;
    }
    drawAudit(await fetchAudit());
  }

  function drawAudit(result) {
    const s = state.auditState;
    const rows = (result.items || []).map(l => `
      <tr>
        <td class="small nowrap">${fmtTime(l.createdAtUtc)}</td>
        <td>${esc(l.userName)}</td>
        <td class="mono small">${esc(l.action)}</td>
        <td class="small">${esc(l.entityType || '-')} ${l.entityId ? `#${esc(l.entityId)}` : ''}</td>
        <td class="small">${esc(l.detail || '-')}</td>
        <td class="small muted">${esc(l.ipAddress || '-')}</td>
      </tr>`).join('');

    content.innerHTML = `
      <section class="panel">
        <div class="toolbar">
          <label class="field">动作关键字
            <input id="audit-action" value="${esc(s.action)}" placeholder="如 device. 或 auth.login" maxlength="64" />
          </label>
          <button type="button" class="btn" id="audit-search">查询</button>
          <button type="button" class="btn" id="audit-reset">重置</button>
        </div>
        <div class="table-wrap">
          <table>
            <thead><tr><th>时间</th><th>用户</th><th>动作</th><th>对象</th><th>详情</th><th>IP</th></tr></thead>
            <tbody>${rows || '<tr><td colspan="6" class="empty">暂无审计日志</td></tr>'}</tbody>
          </table>
        </div>
        ${pagerHtml(result)}
      </section>`;

    const search = () => {
      s.action = $('#audit-action', content).value.trim();
      s.page = 1;
      reloadAudit();
    };
    $('#audit-search', content).addEventListener('click', search);
    $('#audit-action', content).addEventListener('keydown', e => { if (e.key === 'Enter') search(); });
    $('#audit-reset', content).addEventListener('click', () => {
      s.action = '';
      s.page = 1;
      reloadAudit();
    });
    bindPager(content, result, page => { s.page = page; reloadAudit(); });
  }

  /* ---------------- Init ---------------- */

  function init() {
    $('#login-form').addEventListener('submit', handleLogin);
    $('#logout-btn').addEventListener('click', () => logout(false));
    $('#refresh-btn').addEventListener('click', () => renderView());
    $('#nav').addEventListener('click', event => {
      const button = event.target.closest('button[data-view]');
      if (button) navigate(button.dataset.view);
    });
    document.addEventListener('keydown', event => {
      if (event.key === 'Escape' && !modalRoot.classList.contains('hidden')) closeModal();
    });
    window.addEventListener('hashchange', () => {
      const view = location.hash.replace('#', '') || 'overview';
      if (view !== state.view) navigate(view);
    });

    const initialView = location.hash.replace('#', '') || 'overview';
    state.view = initialView;
    if (state.token && state.user) {
      showApp();
      navigate(state.view);
    } else {
      showLogin();
    }
  }

  document.addEventListener('DOMContentLoaded', init);
})();

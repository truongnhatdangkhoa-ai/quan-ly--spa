'use strict';
// ===== tiện ích =====
const $ = s => document.querySelector(s);
const esc = v => String(v ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const money = n => Number(n || 0).toLocaleString('vi-VN') + 'đ';
const hm = iso => iso.slice(11, 16);
const ymd = d => { const z = new Date(d.getTime() - d.getTimezoneOffset() * 6e4); return z.toISOString().slice(0, 10); };
const STAT = { Moi: ['Chờ KTV xác nhận', 'warn'], XacNhan: ['Đã xác nhận', 'info'], TuChoi: ['KTV từ chối', 'bad'], KhachDen: ['Khách đã đến', 'info'], DangLam: ['Đang làm', 'info'], HoanTat: ['Hoàn tất', 'ok'], Huy: ['Đã hủy', 'bad'], KhongDen: ['Không đến', 'bad'] };
const pill = s => { const [t, c] = STAT[s] || [s, 'info']; return `<span class="pill ${c}">${esc(t)}</span>`; };
function toast(t) { const e = $('#toast'); e.textContent = t; e.style.display = 'block'; clearTimeout(toast.t); toast.t = setTimeout(() => e.style.display = 'none', 2600); }

const S = { token: localStorage.getItem('token'), me: null, tab: 'lich', date: ymd(new Date()), pending: 0, modal: false };
const QUEUEABLE = /\/(confirm|reject|status)$/;
const getQ = () => JSON.parse(localStorage.getItem('q') || '[]');
const setQ = q => localStorage.setItem('q', JSON.stringify(q));

async function api(path, method = 'GET', body) {
  let r;
  try {
    r = await fetch(path, { method, headers: { 'Content-Type': 'application/json', ...(S.token ? { Authorization: 'Bearer ' + S.token } : {}) }, body: body === undefined ? undefined : JSON.stringify(body) });
  } catch (e) {
    if (method === 'POST' && QUEUEABLE.test(path)) { setQ([...getQ(), { path, body }]); toast('Mất mạng — đã lưu, sẽ tự gửi khi có mạng'); return { queued: true }; }
    throw new Error('Không kết nối được máy chủ');
  }
  const j = await r.json().catch(() => ({}));
  if (r.status === 401 && S.token) { logout(true); throw new Error('Phiên đăng nhập đã hết'); }
  if (!r.ok) throw new Error(j.error || 'Lỗi ' + r.status);
  return j;
}
async function flush() {
  const q = getQ(); if (!q.length || !navigator.onLine) return;
  const left = [];
  for (const it of q) { try { await api(it.path, 'POST', it.body); } catch (e) { if (e.message === 'Không kết nối được máy chủ') left.push(it); } } // lỗi nghiệp vụ → bỏ
  setQ(left); if (left.length < q.length) { toast('Đã gửi ' + (q.length - left.length) + ' thao tác chờ'); refresh(); }
}
window.addEventListener('online', flush);

function logout(silent) { if (S.token && !silent) api('/api/logout', 'POST').catch(() => { }); localStorage.removeItem('token'); S.token = null; S.me = null; render(); }
const isDesk = () => ['QuanLy', 'LeTan', 'ThuNgan'].includes(S.me.role);
const isBoss = () => S.me.role === 'QuanLy';

// ===== màn hình chính =====
async function boot() {
  if ('serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').catch(() => { });
  if (S.token) { try { const m = await api('/api/me'); S.me = m.staff; S.pending = m.pending; S.tab = isDesk() ? 'tq' : 'lich'; } catch { S.token = null; } }
  render(); flush(); setInterval(poll, 20000);
}
async function poll() {
  if (!S.me || document.hidden) return;
  flush();
  try {
    const m = await api('/api/me');
    if (m.pending > S.pending && 'Notification' in window && Notification.permission === 'granted') new Notification('Spa', { body: 'Bạn có lịch mới chờ xác nhận', icon: '/icon.svg' });
    const changed = m.pending !== S.pending; S.pending = m.pending;
    if (!S.modal && ['lich', 'tq'].includes(S.tab)) await refresh(); else if (changed) renderNav();
  } catch { }
}
function render() {
  if (!S.me) { $('#app').innerHTML = `<div class="login"><h1>🌸 Spa Manager</h1><label>Tài khoản</label><input id="u" autocomplete="username" autocapitalize="none"><label>Mật khẩu</label><input id="p" type="password" autocomplete="current-password"><button class="b p" style="width:100%" data-act="login">Đăng nhập</button><p class="mut" id="lerr" style="color:var(--bad)"></p></div>`; return; }
  $('#app').innerHTML = `<header><div><b>${esc(S.me.name)}</b><small>${esc({ QuanLy: 'Quản lý', LeTan: 'Lễ tân', ThuNgan: 'Thu ngân', KTV: 'Kỹ thuật viên' }[S.me.role] || S.me.role)}</small></div><span id="qn" class="mut" style="color:#fff"></span></header><main id="main"></main><nav id="nav"></nav>`;
  renderNav(); refresh();
}
function tabs() {
  if (!isDesk()) return [['lich', '📅', 'Lịch'], ['hh', '💰', 'Hoa hồng'], ['tui', '⚙', 'Tôi']];
  return [['tq', '🏠', 'Tổng quan'], ['lich', '📅', 'Lịch'], ['kh', '👥', 'Khách'], ...(isBoss() ? [['bc', '📊', 'Báo cáo'], ['qt', '🛠', 'Quản lý']] : []), ['tui', '⚙', 'Tôi']];
}
function renderNav() {
  const n = $('#nav'); if (!n) return;
  n.innerHTML = tabs().map(([k, i, t]) => `<button class="${S.tab === k ? 'on' : ''}" data-act="tab" data-k="${k}">${i}<br>${t}${k === 'lich' && S.pending && !isDesk() ? `<span class="bd">${S.pending}</span>` : ''}</button>`).join('');
  const q = getQ().length; const e = $('#qn'); if (e) e.textContent = q ? `⏳ ${q} chờ gửi` : '';
}
async function refresh() {
  const m = $('#main'); if (!m || !S.me) return;
  try { m.innerHTML = await VIEWS[S.tab](); } catch (e) { m.innerHTML = `<div class="card bad">${esc(e.message)}</div>`; }
  renderNav();
}
const dateBar = () => `<div class="row" style="margin-bottom:8px"><button class="b" data-act="day" data-d="-1">‹</button><input type="date" id="dt" value="${S.date}" style="margin:0;max-width:170px"><button class="b" data-act="day" data-d="1">›</button></div>`;

const VIEWS = {
  async lich() { return isDesk() ? deskLich() : ktvLich(); },
  async tq() {
    const d = await api('/api/dashboard');
    return `<div class="stats"><div class="card"><b>${d.appointments}</b><span class="mut">Lịch hôm nay</span></div><div class="card"><b>${d.waitingConfirm}</b><span class="mut">Chờ KTV xác nhận</span></div>
      <div class="card"><b>${money(d.revenue)}</b><span class="mut">Doanh thu hôm nay</span></div><div class="card"><b>${d.birthdaysToday.length}</b><span class="mut">Sinh nhật chưa chúc</span></div></div>
      ${d.birthdaysToday.length ? `<h2>🎂 Hôm nay</h2><div class="card">${d.birthdaysToday.map(esc).join(', ')}</div>` : ''}
      ${d.lowStock.length ? `<h2>Sắp hết hàng</h2><div class="card">${d.lowStock.map(p => `${esc(p.name)} <span class="pill warn">còn ${p.stock}</span>`).join('<br>')}</div>` : ''}
      ${d.expiring.length ? `<h2>Sắp hết hạn (30 ngày)</h2><div class="card">${d.expiring.map(p => `${esc(p.name)} — ${esc(p.expiry.slice(0, 10))} (${p.qty})`).join('<br>')}</div>` : ''}`;
  },
  async sn() { return birthdays(); },
  async kh() { return khach(); },
  async bc() { return baocao(); },
  async qt() { return quanly(); },
  async _sn() {
    const l = await api('/api/birthdays?days=14');
    return `<h2>🎂 Sinh nhật 14 ngày tới</h2>` + (l.map(b => `<div class="card"><div class="row"><b>${esc(b.name)}</b><span class="pill ${b.contacted ? 'ok' : b.daysLeft === 0 ? 'warn' : 'info'}">${b.contacted ? 'Đã liên hệ' : b.daysLeft === 0 ? 'Hôm nay' : 'Còn ' + b.daysLeft + ' ngày'}</span></div>
      <div class="mut">${esc(b.phone || 'Chưa có SĐT')} ${b.tier ? '· ' + esc(b.tier) : ''}</div>
      <div class="acts">${b.phone ? `<a class="b" href="tel:${esc(b.phone)}">📞 Gọi</a><button class="b" data-act="zalo" data-p="${esc(b.phone)}" data-n="${esc(b.name)}">💬 Zalo</button>` : ''}${b.contacted ? '' : `<button class="b p" data-act="bdone" data-id="${b.id}">✔ Đã liên hệ</button>`}</div></div>`).join('') || '<div class="card mut">Không có sinh nhật</div>');
  },
  async hh() {
    const per = S.date.slice(0, 7);
    if (isBoss()) { const r = await api('/api/commission?period=' + per); return `<h2>Hoa hồng ${per}</h2>` + (r.map(x => `<div class="card"><div class="row"><b>${esc(x.staffName)}</b><b>${money(x.total)}</b></div><div class="mut">DV ${money(x.worker)} · Bán SP ${money(x.seller)} · Thưởng ${money(x.bonus)} · Tip ${money(x.tip)}</div></div>`).join('') || '<div class="card mut">Chưa có</div>'); }
    const x = await api('/api/me/commission?period=' + per);
    return `<h2>Hoa hồng của tôi — ${per}</h2><div class="card"><b style="font-size:24px">${money(x.total)}</b><div class="mut">Dịch vụ ${money(x.worker)} · Bán SP ${money(x.seller)} · Thưởng ${money(x.bonus)} · Tip ${money(x.tip)}</div></div>`;
  },
  async tui() {
    return `<div class="card"><b>${esc(S.me.name)}</b><div class="mut">Tài khoản đang đăng nhập</div></div>
      <div class="card"><div class="row"><span>Thông báo đẩy (nhận cả khi đóng app)</span><button class="b" data-act="push">${S.pushOn ? 'Đã bật' : 'Bật'}</button></div><div class="mut" id="pushhint">${/iPhone|iPad/.test(navigator.userAgent) && !navigator.standalone ? 'iPhone: bấm Chia sẻ → «Thêm vào MH chính», mở app từ màn hình chính rồi bật.' : ''}</div></div>
      <button class="b d" style="width:100%" data-act="logout">Đăng xuất</button>`;
  },
};

async function ktvLich() {
  const l = await api('/api/my/appointments?date=' + S.date);
  return dateBar() + (l.map(a => {
    const mine = a.items.filter(i => i.staffId === S.me.id), pend = mine.filter(i => i.status === 'Moi');
    let acts = '';
    if (a.status === 'Moi') acts = pend.map(i => `<button class="b p" data-act="confirm" data-id="${i.id}">✔ Xác nhận</button><button class="b d" data-act="reject" data-id="${i.id}">Từ chối</button>`).join('');
    else if (a.status === 'XacNhan') acts = `<button class="b p" data-act="st" data-id="${a.id}" data-to="KhachDen">Khách đến</button>`;
    else if (a.status === 'KhachDen') acts = `<button class="b p" data-act="st" data-id="${a.id}" data-to="DangLam">▶ Bắt đầu</button>`;
    else if (a.status === 'DangLam') acts = `<button class="b p" data-act="st" data-id="${a.id}" data-to="HoanTat">✔ Hoàn tất</button>`;
    else if (a.status === 'HoanTat') acts = `<button class="b" data-act="sell" data-id="${a.id}">🛍 Bán thêm SP</button>`;
    return `<div class="card"><div class="row"><b>${hm(a.start)}–${hm(a.end)}</b>${pill(a.status)}</div>
      <div><a href="#" data-act="cust" data-id="${a.customerId}"><b>${esc(a.customerName)}</b></a>${a.roomId ? ' · phòng ' + a.roomId : ''}</div>
      <div class="mut">${mine.map(i => esc(i.serviceName) + ' (' + hm(i.start) + ')').join(', ')}</div><div class="acts">${acts}</div></div>`;
  }).join('') || '<div class="card mut">Không có lịch</div>');
}
async function deskLich() {
  const l = await api('/api/appointments?date=' + S.date);
  return dateBar() + `<button class="b p" style="width:100%;margin-bottom:10px" data-act="newappt">+ Tạo lịch</button>` + (l.map(a => {
    let acts = '';
    if (a.status === 'XacNhan') acts += `<button class="b p" data-act="st" data-id="${a.id}" data-to="KhachDen">Khách đến</button>`;
    if (a.status === 'KhachDen') acts += `<button class="b p" data-act="st" data-id="${a.id}" data-to="DangLam">Bắt đầu</button>`;
    if (a.status === 'DangLam') acts += `<button class="b p" data-act="st" data-id="${a.id}" data-to="HoanTat">Hoàn tất</button>`;
    if (a.status === 'HoanTat') acts += `<button class="b p" data-act="pay" data-id="${a.id}">💳 Thanh toán</button>`;
    for (const i of a.items.filter(i => i.status === 'TuChoi')) acts += `<button class="b" data-act="reassign" data-id="${i.id}" data-svc="${i.serviceId}">Đổi KTV (${esc(i.staffName)} từ chối)</button>`;
    if (['Moi', 'XacNhan', 'TuChoi'].includes(a.status)) acts += `<button class="b d" data-act="st" data-id="${a.id}" data-to="Huy">Hủy</button><button class="b d" data-act="st" data-id="${a.id}" data-to="KhongDen">Không đến</button>`;
    return `<div class="card"><div class="row"><b>${hm(a.start)}–${hm(a.end)}</b>${pill(a.status)}</div>
      <div><a href="#" data-act="cust" data-id="${a.customerId}"><b>${esc(a.customerName)}</b></a></div>
      <div class="mut">${a.items.map(i => `${esc(i.serviceName)} — ${esc(i.staffName)} ${i.status === 'Moi' ? '⏳' : i.status === 'XacNhan' ? '✔' : '✖'}${i.rejectReason ? ' (' + esc(i.rejectReason) + ')' : ''}`).join('<br>')}</div><div class="acts">${acts}</div></div>`;
  }).join('') || '<div class="card mut">Không có lịch</div>');
}

// ===== hộp thoại =====
function modal(html) { S.modal = true; const d = document.createElement('div'); d.className = 'modal'; d.innerHTML = `<div>${html}</div>`; d.addEventListener('click', e => { if (e.target === d) closeModal(); }); document.body.appendChild(d); }
function closeModal() { document.querySelectorAll('.modal').forEach(m => m.remove()); S.modal = false; }
const opts = (arr, v = x => x.id, t = x => x.name) => arr.map(x => `<option value="${esc(v(x))}">${esc(t(x))}</option>`).join('');

async function custModal(id) {
  const c = await api('/api/customers/' + id);
  modal(`<div class="row"><h2 style="margin:0">${esc(c.name)}</h2><button class="b" data-act="close">✕</button></div>
    ${c.birthdayToday ? '<p><span class="pill ok">🎂 Hôm nay sinh nhật!</span></p>' : ''}
    ${c.tier ? `<span class="pill warn">🏅 ${esc(c.tier)} · ${c.points} điểm</span>` : ''}
    ${c.allergy ? `<p><span class="pill bad">⚠ Dị ứng: ${esc(c.allergy)}</span></p>` : ''}
    <p class="mut">Da: ${esc(c.skinNote || '—')}<br>Ghi chú: ${esc(c.note || '—')}${c.phone ? '<br>SĐT: ' + esc(c.phone) : ''}</p>
    <h2>Lần gần đây</h2>${c.history.map(h => `<div class="card">${esc(h.at.slice(0, 10))} · ${esc(h.services)}<div class="mut">${esc(h.staff)}</div></div>`).join('') || '<div class="mut">Chưa có</div>'}`);
}
async function newApptModal() {
  const [svcs, rooms] = await Promise.all([api('/api/services'), api('/api/rooms')]);
  const now = new Date(Date.now() + 36e5); now.setMinutes(0, 0, 0);
  modal(`<div class="row"><h2 style="margin:0">Tạo lịch</h2><button class="b" data-act="close">✕</button></div>
    <label>Khách (tìm theo tên / SĐT)</label><div class="row"><input id="cq" style="margin:0"><button class="b" data-act="csearch">Tìm</button></div><div id="cres" class="mut" style="margin:6px 0"></div>
    <input type="hidden" id="cid"><div id="csel" class="pill ok" style="display:none"></div>
    <details><summary class="mut">+ Khách mới</summary><input id="nn" placeholder="Họ tên"><input id="np" placeholder="SĐT" inputmode="tel"><label>Ngày sinh</label><input id="nb" type="date"><button class="b" data-act="cnew">Tạo khách</button></details>
    <label>Giờ bắt đầu</label><input id="when" type="datetime-local" value="${ymd(now)}T${String(now.getHours()).padStart(2, '0')}:00">
    <label>Phòng</label><select id="room"><option value="">— Không chọn —</option>${opts(rooms)}</select>
    <div id="rows"></div><button class="b" data-act="addrow">+ Thêm dịch vụ</button>
    <label>Ghi chú</label><input id="note"><button class="b p" style="width:100%" data-act="saveappt">Lưu lịch</button>`);
  window._svcs = svcs; await addRow();
}
async function addRow() {
  const id = 'r' + Date.now(); const d = document.createElement('div'); d.className = 'card'; d.dataset.row = id;
  d.innerHTML = `<label>Dịch vụ</label><select data-f="svc">${opts(window._svcs, x => x.id, x => `${x.name} (${x.minutes}', ${money(x.price)})`)}</select><label>Kỹ thuật viên</label><select data-f="staff"></select>`;
  $('#rows').appendChild(d);
  const load = async () => { const st = await api('/api/staff/can-do/' + d.querySelector('[data-f=svc]').value); d.querySelector('[data-f=staff]').innerHTML = opts(st) || '<option value="">(chưa ai được gán dịch vụ này)</option>'; };
  d.querySelector('[data-f=svc]').onchange = load; await load();
}
async function payModal(apptId) {
  const [o, prods, staff, pk] = await Promise.all([api(`/api/appointments/${apptId}/order`, 'POST', {}), api('/api/products'), api('/api/staff'), api('/api/packages')]);
  window._pay = { oid: o.id, prods, staff, pk, cpk: [] };
  if (o.customerId) window._pay.cpk = await api(`/api/customers/${o.customerId}/packages`);
  drawPay(o);
}
function drawPay(o) {
  closeModal(); const { prods, staff } = window._pay;
  const done = o.status === 'Paid';
  modal(`<div class="row"><h2 style="margin:0">Đơn #${o.id}</h2><button class="b" data-act="close">✕</button></div>
    ${o.lines.map(l => { const use = l.packageUseId; const usable = !done && !use && l.kind === 'Service' ? (window._pay.cpk || []).filter(x => x.usable && x.serviceId === l.refId) : []; return `<div style="padding:4px 0"><div class="row"><span>${esc(l.name)}${l.qty !== 1 ? ' ×' + l.qty : ''}${use ? ' <span class="pill ok">dùng gói</span>' : ''}</span><span>${money(use ? 0 : done ? l.amount : l.qty * l.unitPrice)}</span></div>${usable.map(x => `<button class="b" data-act="usepkg" data-line="${l.id}" data-cp="${x.id}">Dùng «${esc(x.name)}» (còn ${x.remaining})</button>`).join('')}</div>`; }).join('')}
    <hr><div class="row"><b>Tổng${done ? '' : ' (chưa trừ ưu đãi thẻ)'}</b><b>${money(done ? o.total : o.lines.reduce((s, l) => s + (l.packageUseId ? 0 : l.qty * l.unitPrice), 0))}</b></div>
    ${done ? '<p><span class="pill ok">Đã thanh toán</span></p>' : `
    <h2>Bán thêm sản phẩm</h2><div class="row"><select id="pp" style="margin:0">${opts(prods, x => x.id, x => `${x.name} — ${money(x.price)} (còn ${x.stock})`)}</select><input id="pq" type="number" min="1" value="1" style="margin:0;width:70px"></div>
    <label>Người bán</label><select id="ps"><option value="">— Không —</option>${opts(staff)}</select><button class="b" data-act="addprod">+ Thêm</button>
    ${o.customerId && window._pay.pk.length ? `<h2>Bán liệu trình / thẻ</h2><div class="row"><select id="pkid" style="margin:0">${opts(window._pay.pk, x => x.id, x => `${x.name} — ${money(x.price)}`)}</select><button class="b" data-act="sellpkg">+ Thêm</button></div>` : ''}
    <h2>Thanh toán</h2><select id="pm"><option value="TienMat">Tiền mặt</option><option value="ChuyenKhoan">Chuyển khoản</option><option value="QR">QR</option><option value="The">Thẻ</option></select>
    <label>Tip (nếu có)</label><div class="row"><input id="tip" type="number" min="0" value="0" style="margin:0"><select id="tips" style="margin:0"><option value="">Cho ai</option>${opts(staff)}</select></div>
    <button class="b p" style="width:100%;margin-top:10px" data-act="dopay">Thanh toán</button>`}`);
}
async function sellModal(apptId) {
  const [o, prods] = await Promise.all([api(`/api/appointments/${apptId}/order`, 'POST', {}), api('/api/products')]);
  window._pay = { oid: o.id, prods, staff: [], ktv: true };
  modal(`<div class="row"><h2 style="margin:0">Bán thêm sản phẩm</h2><button class="b" data-act="close">✕</button></div><select id="pp">${opts(prods, x => x.id, x => `${x.name} — ${money(x.price)} (còn ${x.stock})`)}</select><input id="pq" type="number" min="1" value="1"><button class="b p" style="width:100%" data-act="addprod">Thêm vào đơn (hoa hồng ghi cho bạn)</button><div id="sold" class="mut"></div>`);
}

// ===== xử lý bấm =====
const A = {
  async login() {
    try { const r = await api('/api/login', 'POST', { username: $('#u').value, password: $('#p').value }); S.token = r.token; localStorage.setItem('token', r.token); S.me = r.staff; S.tab = isDesk() ? 'tq' : 'lich'; render(); poll(); }
    catch (e) { $('#lerr').textContent = e.message; }
  },
  logout() { logout(); },
  tab(el) { S.tab = el.dataset.k; renderNav(); refresh(); },
  day(el) { const d = new Date(S.date); d.setDate(d.getDate() + Number(el.dataset.d)); S.date = ymd(d); refresh(); },
  async confirm(el) { await api(`/api/items/${el.dataset.id}/confirm`, 'POST', {}); await after('Đã xác nhận'); },
  async reject(el) { const r = prompt('Lý do từ chối (không bắt buộc):'); if (r === null) return; await api(`/api/items/${el.dataset.id}/reject`, 'POST', { reason: r }); await after('Đã từ chối'); },
  async st(el) { if (['Huy', 'KhongDen'].includes(el.dataset.to) && !confirm('Chắc chắn?')) return; await api(`/api/appointments/${el.dataset.id}/status`, 'POST', { to: el.dataset.to }); await after('Đã cập nhật'); },
  async cust(el, e) { e.preventDefault(); await custModal(el.dataset.id); },
  close() { closeModal(); refresh(); },
  async zalo(el) { const t = `Chúc mừng sinh nhật ${el.dataset.n}! Spa kính chúc chị luôn xinh đẹp, khỏe mạnh. Mời chị ghé spa nhận quà sinh nhật ạ 🌸`; try { await navigator.clipboard.writeText(t); toast('Đã sao chép lời chúc — dán vào Zalo'); } catch { prompt('Sao chép lời chúc:', t); } window.open('https://zalo.me/' + el.dataset.p.replace(/\D/g, ''), '_blank'); },
  async bdone(el) { await api(`/api/birthdays/${el.dataset.id}/contacted`, 'POST', {}); await after('Đã ghi nhận'); },
  async newappt() { await newApptModal(); },
  async csearch() { const l = await api('/api/customers?q=' + encodeURIComponent($('#cq').value)); $('#cres').innerHTML = l.map(c => `<button class="b" style="margin:2px" data-act="cpick" data-id="${c.id}" data-n="${esc(c.name)}">${esc(c.name)} ${esc(c.phone)}</button>`).join('') || 'Không thấy — tạo khách mới bên dưới'; },
  cpick(el) { $('#cid').value = el.dataset.id; const s = $('#csel'); s.textContent = '✔ ' + el.dataset.n; s.style.display = 'inline-block'; },
  async cnew() { const r = await api('/api/customers', 'POST', { name: $('#nn').value, phone: $('#np').value, birthday: $('#nb').value || null }); A.cpick({ dataset: { id: r.id, n: $('#nn').value } }); toast('Đã tạo khách'); },
  addrow() { return addRow(); },
  async saveappt() {
    if (!$('#cid').value) return toast('Chọn khách trước');
    const items = [...document.querySelectorAll('[data-row]')].map(r => ({ serviceId: +r.querySelector('[data-f=svc]').value, staffId: +r.querySelector('[data-f=staff]').value }));
    await api('/api/appointments', 'POST', { customerId: +$('#cid').value, start: $('#when').value, roomId: $('#room').value ? +$('#room').value : null, items, note: $('#note').value });
    closeModal(); await after('Đã tạo lịch — KTV sẽ nhận thông báo');
  },
  async reassign(el) {
    const st = await api('/api/staff/can-do/' + el.dataset.svc);
    modal(`<h2>Đổi kỹ thuật viên</h2><select id="rs">${opts(st)}</select><button class="b p" style="width:100%" data-act="doreassign" data-id="${el.dataset.id}">Đổi</button>`);
  },
  async doreassign(el) { await api(`/api/items/${el.dataset.id}/reassign`, 'POST', { staffId: +$('#rs').value }); closeModal(); await after('Đã đổi KTV'); },
  async pay(el) { await payModal(el.dataset.id); },
  async sell(el) { await sellModal(el.dataset.id); },
  async usepkg(el) { await api(`/api/order-lines/${el.dataset.line}/use-package`, 'POST', { customerPackageId: +el.dataset.cp }); drawPay(await api('/api/orders/' + window._pay.oid)); toast('Đã áp dụng gói'); },
  async sellpkg() { const o = await api(`/api/orders/${window._pay.oid}/packages`, 'POST', { packageId: +$('#pkid').value, sellerId: $('#ps')?.value ? +$('#ps').value : null }); drawPay(o); },
  async push() { await enablePush(); refresh(); },
  async addprod() {
    const body = { productId: +$('#pp').value, qty: +$('#pq').value || 1, sellerId: $('#ps')?.value ? +$('#ps').value : null };
    const o = await api(`/api/orders/${window._pay.oid}/products`, 'POST', body);
    if (window._pay.ktv) { $('#sold').textContent = '✔ Đã thêm. Quầy sẽ thanh toán. Tổng dòng: ' + o.lines.length; } else drawPay(o);
  },
  async dopay() {
    const r = await api(`/api/orders/${window._pay.oid}/pay`, 'POST', { method: $('#pm').value, tip: +$('#tip').value || 0, tipStaffId: $('#tips').value ? +$('#tips').value : null });
    const o = await api('/api/orders/' + window._pay.oid); drawPay(o);
    toast(`Đã thu ${money(r.total)}${r.pointsEarned ? ' · +' + r.pointsEarned + ' điểm' : ''}${r.warnings.length ? ' · ⚠ ' + r.warnings[0] : ''}`);
  },
};
async function after(msg) { toast(msg); await refresh(); if (S.me) { try { S.pending = (await api('/api/me')).pending; renderNav(); } catch { } } }

document.addEventListener('click', async e => {
  const el = e.target.closest('[data-act]'); if (!el || !A[el.dataset.act]) return;
  el.disabled = true;
  try { await A[el.dataset.act](el, e); } catch (err) { toast(err.message); }
  el.disabled = false;
});
document.addEventListener('change', e => { if (e.target.id === 'dt') { S.date = e.target.value || S.date; refresh(); } });
document.addEventListener('keydown', e => { if (e.key === 'Enter' && e.target.id === 'p') A.login(); });
boot();

// ===== thông báo đẩy =====
const b64u = b => Uint8Array.from(atob(b.replace(/-/g, '+').replace(/_/g, '/').padEnd(Math.ceil(b.length / 4) * 4, '=')), c => c.charCodeAt(0));
async function enablePush() {
  if (!('serviceWorker' in navigator) || !('PushManager' in window)) throw new Error('Trình duyệt này không hỗ trợ thông báo đẩy (iPhone cần thêm app vào màn hình chính, iOS 16.4+)');
  if (await Notification.requestPermission() !== 'granted') throw new Error('Bạn chưa cho phép thông báo');
  const reg = await navigator.serviceWorker.ready, key = await api('/api/push/key');
  const sub = await reg.pushManager.getSubscription() || await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: b64u(key.key) });
  await api('/api/push/subscribe', 'POST', sub.toJSON()); S.pushOn = true; toast('Đã bật thông báo đẩy');
}

// ===== form chung =====
function form(title, fields, onSave, extra = '') {
  window._form = { fields, onSave };
  const inp = f => {
    const v = f.v ?? '', id = 'f_' + f.k;
    if (f.t === 'select') return `<select id="${id}">${f.opts.map(([a, b]) => `<option value="${esc(a)}"${String(a) === String(v) ? ' selected' : ''}>${esc(b)}</option>`).join('')}</select>`;
    if (f.t === 'check') return `<input id="${id}" type="checkbox" style="width:auto"${v ? ' checked' : ''}>`;
    if (f.t === 'multi') return `<div id="${id}">${f.opts.map(([a, b]) => `<label style="display:block;color:var(--ink)"><input type="checkbox" style="width:auto" value="${esc(a)}"${(v || []).includes(a) ? ' checked' : ''}> ${esc(b)}</label>`).join('')}</div>`;
    return `<input id="${id}" type="${f.t || 'text'}" value="${esc(v)}"${f.t === 'number' ? ' step="any"' : ''}${f.t === 'password' ? ' autocomplete="new-password"' : ''}>`;
  };
  modal(`<div class="row"><h2 style="margin:0">${esc(title)}</h2><button class="b" data-act="close">✕</button></div>${fields.map(f => `<label>${esc(f.l)}</label>${inp(f)}`).join('')}${extra}<button class="b p" style="width:100%" data-act="formsave">Lưu</button>`);
}
function formVals() {
  const o = {};
  for (const f of window._form.fields) {
    const el = $('#f_' + f.k);
    o[f.k] = f.t === 'check' ? el.checked : f.t === 'multi' ? [...el.querySelectorAll('input:checked')].map(x => +x.value) : f.t === 'number' ? (el.value === '' ? 0 : +el.value) : f.t === 'select' ? el.value : el.value;
  }
  return o;
}
A.formsave = async () => { const v = formVals(); await window._form.onSave(v); closeModal(); await refresh(); };
A.close = () => { closeModal(); refresh(); };

// ===== Khách =====
async function birthdays() {
  const l = await api('/api/birthdays?days=14');
  return l.map(b => `<div class="card"><div class="row"><b>${esc(b.name)}</b><span class="pill ${b.contacted ? 'ok' : b.daysLeft === 0 ? 'warn' : 'info'}">${b.contacted ? 'Đã liên hệ' : b.daysLeft === 0 ? 'Hôm nay' : 'Còn ' + b.daysLeft + ' ngày'}</span></div>
    <div class="mut">${esc(b.phone || 'Chưa có SĐT')} ${b.tier ? '· ' + esc(b.tier) : ''}</div>
    <div class="acts">${b.phone ? `<a class="b" href="tel:${esc(b.phone)}">📞 Gọi</a><button class="b" data-act="zalo" data-p="${esc(b.phone)}" data-n="${esc(b.name)}">💬 Zalo</button>` : ''}${b.contacted ? '' : `<button class="b p" data-act="bdone" data-id="${b.id}">✔ Đã liên hệ</button>`}</div></div>`).join('') || '<div class="card mut">Không có sinh nhật trong 14 ngày tới</div>';
}
async function khach() {
  return `<div class="row"><input id="kq" placeholder="Tìm khách theo tên / SĐT / số thẻ" style="margin:0"><button class="b" data-act="ksearch">Tìm</button></div><div class="acts"><button class="b p" data-act="knew">+ Khách mới</button></div><div id="kres" style="margin-top:8px"></div><h2>🎂 Sinh nhật 14 ngày tới</h2>${await birthdays()}`;
}
async function profileModal(id) {
  const c = await api(`/api/customers/${id}/profile`);
  modal(`<div class="row"><h2 style="margin:0">${esc(c.name)}</h2><button class="b" data-act="close">✕</button></div>
    <p>${c.cardNo ? `<span class="pill warn">🏅 ${esc(c.tier)} · ${c.points} điểm · ${esc(c.cardNo)}</span>` : '<span class="pill info">Chưa có thẻ thành viên</span>'}</p>
    <p class="mut">SĐT: ${esc(c.phone || '—')} · Sinh nhật: ${c.birthday ? esc(c.birthday.slice(0, 10)) : '—'}<br>Chi tiêu 12 tháng: ${money(c.spend12m)}${c.nextTier ? ' · lên hạng tiếp: ' + esc(c.nextTier) : ''}</p>
    ${c.allergy ? `<p><span class="pill bad">⚠ Dị ứng: ${esc(c.allergy)}</span></p>` : ''}<p class="mut">Da: ${esc(c.skinNote || '—')}<br>Ghi chú: ${esc(c.note || '—')}</p>
    <h2>Liệu trình / thẻ trả trước</h2>${c.packages.map(p => `<div class="card"><div class="row"><b>${esc(p.name)}</b><span class="pill ${p.usable ? 'ok' : 'bad'}">${p.usable ? 'còn ' + p.remaining + ' buổi' : p.remaining <= 0 ? 'hết buổi' : 'hết hạn'}</span></div><div class="mut">Hạn ${esc(p.expiresAt.slice(0, 10))}</div></div>`).join('') || '<div class="mut">Chưa có</div>'}
    <div class="acts">${c.cardNo ? '' : `<button class="b p" data-act="issuecard" data-id="${c.id}">Phát hành thẻ thành viên</button>`}<button class="b" data-act="sellfor" data-id="${c.id}">+ Bán liệu trình</button></div>`);
}
Object.assign(A, {
  async ksearch() { const l = await api('/api/customers?q=' + encodeURIComponent($('#kq').value)); $('#kres').innerHTML = l.map(c => `<div class="card"><a href="#" data-act="prof" data-id="${c.id}"><b>${esc(c.name)}</b></a> <span class="mut">${esc(c.phone)}</span> ${c.tierName ? `<span class="pill warn">${esc(c.tierName)}</span>` : ''}</div>`).join('') || '<div class="mut">Không thấy</div>'; },
  async prof(el, e) { e.preventDefault(); await profileModal(el.dataset.id); },
  knew() { form('Khách mới', [{ k: 'name', l: 'Họ tên' }, { k: 'phone', l: 'SĐT', t: 'tel' }, { k: 'birthday', l: 'Ngày sinh', t: 'date' }, { k: 'allergy', l: 'Dị ứng' }, { k: 'skinNote', l: 'Tình trạng da' }], async v => { await api('/api/customers', 'POST', { ...v, birthday: v.birthday || null }); toast('Đã thêm khách'); }); },
  async issuecard(el) { const r = await api(`/api/customers/${el.dataset.id}/card`, 'POST', {}); toast('Đã phát hành thẻ ' + r.cardNo); closeModal(); await profileModal(el.dataset.id); },
  async sellfor(el) { const o = await api('/api/orders', 'POST', { customerId: +el.dataset.id }); const [prods, staff, pk] = await Promise.all([api('/api/products'), api('/api/staff'), api('/api/packages')]); window._pay = { oid: o.id, prods, staff, pk, cpk: [] }; drawPay(o); },
});

// ===== Báo cáo =====
async function baocao() {
  const to = S.rto || ymd(new Date()), from = S.rfrom || ymd(new Date(Date.now() - 29 * 864e5));
  const r = await api(`/api/reports?from=${from}&to=${to}`), sm = r.summary, com = await api('/api/commission?period=' + to.slice(0, 7));
  const max = Math.max(1, ...r.daily.map(d => d.amount)), bw = 100 / r.daily.length;
  const chart = `<svg viewBox="0 0 100 40" preserveAspectRatio="none" style="width:100%;height:120px;background:#fff;border:1px solid var(--ln);border-radius:12px">${r.daily.map((d, i) => `<rect x="${i * bw + bw * .1}" y="${40 - d.amount / max * 36}" width="${bw * .8}" height="${d.amount / max * 36}" fill="#b0457a"><title>${esc(d.name)}: ${money(d.amount)}</title></rect>`).join('')}</svg>`;
  const tbl = (t, rows) => `<h2>${t}</h2><div class="card">${rows.map(x => `<div class="row"><span>${esc(x.name)} <span class="mut">×${x.count}</span></span><b>${money(x.amount)}</b></div>`).join('') || '<span class="mut">Chưa có</span>'}</div>`;
  return `<div class="row"><input type="date" id="rf" value="${from}" style="margin:0"><input type="date" id="rt" value="${to}" style="margin:0"><button class="b" data-act="rrange">Xem</button></div>
   <div class="stats" style="margin-top:10px"><div class="card"><b>${money(sm.revenue)}</b><span class="mut">Doanh thu (${sm.orders} đơn, TB ${money(sm.avgOrder)})</span></div><div class="card"><b>${money(sm.profit)}</b><span class="mut">Lãi tạm tính (trừ giá vốn SP ${money(sm.productCost)} & hoa hồng ${money(sm.commission)})</span></div>
   <div class="card"><b>${sm.done}/${sm.appointments}</b><span class="mut">Lịch hoàn tất · hủy ${sm.cancelled} · không đến ${sm.noShow}</span></div><div class="card"><b>${sm.newCustomers}</b><span class="mut">Khách mới · quay lại ${sm.returningCustomers}</span></div></div>
   <h2>Doanh thu theo ngày</h2>${chart}${tbl('Theo dịch vụ', r.byService)}${tbl('Theo sản phẩm', r.byProduct)}${tbl('Theo nhân viên (DV làm + SP bán)', r.byStaff)}${tbl('Khách chi tiêu nhiều', r.topCustomers)}
   <h2>Hoa hồng tháng ${to.slice(0, 7)}</h2>${com.map(x => `<div class="card"><div class="row"><b>${esc(x.staffName)}</b><b>${money(x.total)}</b></div><div class="mut">DV ${money(x.worker)} · Bán ${money(x.seller)} · Thưởng ${money(x.bonus)} · Tip ${money(x.tip)}</div></div>`).join('') || '<div class="card mut">Chưa có</div>'}`;
}
A.rrange = () => { S.rfrom = $('#rf').value; S.rto = $('#rt').value; refresh(); };

// ===== Quản lý danh mục =====
const SUBS = [['dv', 'Dịch vụ'], ['sp', 'Sản phẩm'], ['nv', 'Nhân viên'], ['hhq', 'Hoa hồng'], ['gt', 'Gói'], ['tv', 'Thẻ TV'], ['ht', 'Hệ thống']];
async function quanly() {
  S.sub = S.sub || 'dv';
  const bar = `<div class="acts" style="margin-bottom:10px">${SUBS.map(([k, t]) => `<button class="b${S.sub === k ? ' p' : ''}" data-act="sub" data-k="${k}">${t}</button>`).join('')}</div>`;
  return bar + await ADM[S.sub]();
}
A.sub = el => { S.sub = el.dataset.k; refresh(); };
const lvl = { Default: 'Mặc định', Item: 'Theo dịch vụ/SP', Staff: 'Theo nhân viên' }, kindName = { Percent: '% trên giá', Fixed: 'Cố định / đơn vị', ProfitPercent: '% trên lợi nhuận', Tiered: 'Theo bậc doanh số', TourBonus: 'Thưởng đủ tour' };
const ADM = {
  async dv() {
    const [l, prods] = await Promise.all([api('/api/admin/services'), api('/api/admin/products')]); window._svc = l; window._prods = prods;
    return `<button class="b p" style="width:100%;margin-bottom:8px" data-act="svcform" data-id="0">+ Thêm dịch vụ</button>` + l.map(x => `<div class="card"><div class="row"><b>${esc(x.name)}${x.active ? '' : ' (ngừng)'}</b><button class="b" data-act="svcform" data-id="${x.id}">Sửa</button></div><div class="mut">${money(x.price)} · ${x.minutes}' + dọn ${x.bufferMinutes}' · định mức: ${x.recipe.map(r => esc(prods.find(p => p.id === r.productId)?.name || r.productId) + ' ' + r.qty).join(', ') || '—'}</div></div>`).join('');
  },
  async sp() {
    const l = await api('/api/admin/products'); window._prods = l;
    return `<button class="b p" style="width:100%;margin-bottom:8px" data-act="prodform" data-id="0">+ Thêm sản phẩm</button>` + l.map(x => `<div class="card"><div class="row"><b>${esc(x.name)}</b><span class="pill ${x.stock <= x.minStock ? 'warn' : 'ok'}">tồn ${x.stock} ${esc(x.unit)}</span></div><div class="mut">${esc(x.code)} · ${x.kind === 'BanLe' ? 'Bán lẻ ' + money(x.price) : 'Vật tư'} · vốn ${money(x.cost)}</div><div class="acts"><button class="b" data-act="prodform" data-id="${x.id}">Sửa</button><button class="b" data-act="recv" data-id="${x.id}">+ Nhập kho</button></div></div>`).join('');
  },
  async nv() {
    const [l, sv] = await Promise.all([api('/api/admin/staff'), api('/api/admin/services')]); window._staff = l; window._svc = sv;
    return `<button class="b p" style="width:100%;margin-bottom:8px" data-act="staffform" data-id="0">+ Thêm nhân viên</button>` + l.map(x => `<div class="card"><div class="row"><b>${esc(x.name)}${x.active ? '' : ' (nghỉ)'}</b><button class="b" data-act="staffform" data-id="${x.id}">Sửa</button></div><div class="mut">${esc(x.role)} · ${esc(x.phone)} · tài khoản: ${esc(x.username || 'chưa có')}<br>Làm được: ${x.serviceIds.map(i => esc(sv.find(s => s.id === i)?.name || i)).join(', ') || '—'}</div></div>`).join('');
  },
  async hhq() {
    const [l, st, sv, pr] = await Promise.all([api('/api/admin/rules'), api('/api/admin/staff'), api('/api/admin/services'), api('/api/admin/products')]); window._ref = { st, sv, pr };
    const name = r => r.scope === 'Staff' ? 'NV ' + (st.find(x => x.id === r.scopeId)?.name || r.scopeId) : r.scope === 'Item' ? (r.lineKind === 'Product' ? 'SP ' : 'DV ') + ((r.lineKind === 'Product' ? pr : sv).find(x => x.id === r.scopeId)?.name || r.scopeId) : 'Mặc định';
    return `<button class="b p" style="width:100%;margin-bottom:8px" data-act="ruleform">+ Thêm quy tắc</button><p class="mut">Ưu tiên: quy tắc riêng nhân viên › riêng dịch vụ/SP › mặc định. «Thưởng đủ tour» cộng thêm.</p>` +
      l.map(r => `<div class="card"><div class="row"><b>${esc(kindName[r.kind])}</b><span class="pill ${r.active ? 'ok' : 'bad'}">${r.active ? 'đang dùng' : 'tắt'}</span></div><div class="mut">${esc(name(r))} · ${r.lineKind === 'Service' ? 'Dịch vụ' : r.lineKind === 'Product' ? 'Sản phẩm' : 'Gói'} · ${r.role === 'Worker' ? 'người làm' : 'người bán'}<br>${esc(r.params)}</div><div class="acts"><button class="b" data-act="ruletoggle" data-id="${r.id}" data-a="${r.active ? 0 : 1}">${r.active ? 'Tắt' : 'Bật'}</button></div></div>`).join('');
  },
  async gt() {
    const [l, sv] = await Promise.all([api('/api/admin/packages'), api('/api/admin/services')]); window._svc = sv;
    return `<button class="b p" style="width:100%;margin-bottom:8px" data-act="pkgform">+ Thêm gói</button>` + l.map(p => `<div class="card"><div class="row"><b>${esc(p.name)}</b><span class="pill ${p.active ? 'ok' : 'bad'}">${p.active ? 'đang bán' : 'ngừng'}</span></div><div class="mut">${esc(p.serviceName)} × ${p.sessions} buổi · ${money(p.price)} · hạn ${p.validDays} ngày</div><div class="acts"><button class="b" data-act="pkgtoggle" data-id="${p.id}" data-a="${p.active ? 0 : 1}">${p.active ? 'Ngừng bán' : 'Bán lại'}</button></div></div>`).join('');
  },
  async tv() {
    const l = await api('/api/admin/tiers'); window._tiers = l;
    return l.map(t => `<div class="card" style="border-left:5px solid ${esc(t.color)}"><div class="row"><b>${esc(t.name)}</b><button class="b" data-act="tierform" data-id="${t.id}">Sửa</button></div><div class="mut">Từ ${money(t.minSpend)} (12 tháng) · giảm DV ${t.serviceDiscountPct}% · SP ${t.productDiscountPct}% · tích điểm ${t.pointRatePct}%<br>${esc(t.perks)}</div></div>`).join('');
  },
  async ht() {
    const [au, rooms] = await Promise.all([api('/api/admin/audit'), api('/api/rooms')]);
    return `<div class="card"><b>Phòng:</b> ${rooms.map(r => esc(r.name)).join(', ') || '—'}<div class="acts"><button class="b" data-act="roomform">+ Thêm phòng</button></div></div>
      <div class="card"><b>Sao lưu</b><div class="mut">Tự động mỗi đêm, giữ 14 bản gần nhất.</div><div class="acts"><button class="b" data-act="backup">Sao lưu ngay</button></div></div>
      <h2>Nhật ký thao tác</h2>${au.map(a => `<div class="mut">${esc(a.at.slice(5, 16).replace('T', ' '))} · ${esc(a.staff)} · ${esc(a.action)} ${esc(a.detail)}</div>`).join('')}`;
  },
};
Object.assign(A, {
  svcform(el) {
    const x = window._svc.find(s => s.id === +el.dataset.id) || { name: '', price: 0, minutes: 60, bufferMinutes: 10, active: true, recipe: [] }, mats = window._prods.filter(p => p.kind === 'TieuHao');
    form(x.id ? 'Sửa dịch vụ' : 'Thêm dịch vụ', [{ k: 'name', l: 'Tên', v: x.name }, { k: 'price', l: 'Giá', t: 'number', v: x.price }, { k: 'minutes', l: 'Thời lượng (phút)', t: 'number', v: x.minutes }, { k: 'buffer', l: 'Dọn phòng sau (phút)', t: 'number', v: x.bufferMinutes }, { k: 'active', l: 'Đang cung cấp', t: 'check', v: x.active },
      ...mats.map(m => ({ k: 'm' + m.id, l: `Định mức: ${m.name} (${m.unit})`, t: 'number', v: x.recipe.find(r => r.productId === m.id)?.qty || 0 }))],
      async v => { await api('/api/admin/services', 'POST', { id: x.id || null, name: v.name, price: v.price, minutes: v.minutes, bufferMinutes: v.buffer, active: v.active, recipe: mats.filter(m => v['m' + m.id] > 0).map(m => ({ productId: m.id, qty: v['m' + m.id] })) }); toast('Đã lưu'); });
  },
  prodform(el) {
    const x = window._prods.find(p => p.id === +el.dataset.id) || { code: '', name: '', kind: 'BanLe', price: 0, cost: 0, unit: 'cái', minStock: 0, active: true };
    form(x.id ? 'Sửa sản phẩm' : 'Thêm sản phẩm', [...(x.id ? [] : [{ k: 'code', l: 'Mã' }, { k: 'kind', l: 'Loại', t: 'select', opts: [['BanLe', 'Bán lẻ'], ['TieuHao', 'Vật tư tiêu hao']] }, { k: 'unit', l: 'Đơn vị', v: 'cái' }]), { k: 'name', l: 'Tên', v: x.name }, { k: 'price', l: 'Giá bán', t: 'number', v: x.price }, { k: 'cost', l: 'Giá vốn', t: 'number', v: x.cost }, { k: 'minStock', l: 'Cảnh báo khi tồn ≤', t: 'number', v: x.minStock }, ...(x.id ? [{ k: 'active', l: 'Đang dùng', t: 'check', v: x.active }] : [])],
      async v => { await api('/api/admin/products', 'POST', { id: x.id || null, code: v.code, name: v.name, kind: v.kind, unit: v.unit, price: v.price, cost: v.cost, minStock: v.minStock, active: v.active ?? true }); toast('Đã lưu'); });
  },
  recv(el) { form('Nhập kho', [{ k: 'qty', l: 'Số lượng', t: 'number', v: 1 }, { k: 'lot', l: 'Số lô' }, { k: 'expiry', l: 'Hạn dùng', t: 'date' }], async v => { await api(`/api/admin/products/${el.dataset.id}/receive`, 'POST', { qty: v.qty, lot: v.lot, expiry: v.expiry || null }); toast('Đã nhập kho'); }); },
  staffform(el) {
    const x = window._staff.find(s => s.id === +el.dataset.id) || { name: '', role: 'KTV', phone: '', baseSalary: 0, active: true, serviceIds: [] };
    form(x.id ? 'Sửa nhân viên' : 'Thêm nhân viên', [{ k: 'name', l: 'Họ tên', v: x.name }, { k: 'role', l: 'Vai trò', t: 'select', v: x.role, opts: [['KTV', 'Kỹ thuật viên'], ['LeTan', 'Lễ tân'], ['ThuNgan', 'Thu ngân'], ['QuanLy', 'Quản lý']] }, { k: 'phone', l: 'SĐT', v: x.phone }, { k: 'baseSalary', l: 'Lương cơ bản', t: 'number', v: x.baseSalary }, ...(x.id ? [{ k: 'active', l: 'Đang làm việc', t: 'check', v: x.active }] : []),
      { k: 'svc', l: 'Dịch vụ làm được', t: 'multi', v: x.serviceIds, opts: window._svc.map(s => [s.id, s.name]) }, { k: 'username', l: 'Tên đăng nhập', v: x.username || '' }, { k: 'password', l: x.username ? 'Mật khẩu mới (bỏ trống = giữ nguyên)' : 'Mật khẩu (≥ 6 ký tự)', t: 'password' }],
      async v => { await api('/api/admin/staff', 'POST', { id: x.id || null, name: v.name, role: v.role, phone: v.phone, baseSalary: v.baseSalary, active: v.active ?? true, serviceIds: v.svc, username: v.username, password: v.password }); toast('Đã lưu'); });
  },
  ruleform() {
    const { st, sv, pr } = window._ref;
    form('Thêm quy tắc hoa hồng', [{ k: 'kind', l: 'Kiểu tính', t: 'select', opts: Object.entries(kindName) }, { k: 'lineKind', l: 'Áp dụng cho', t: 'select', opts: [['Service', 'Dịch vụ'], ['Product', 'Sản phẩm'], ['Package', 'Bán gói']] }, { k: 'role', l: 'Người nhận', t: 'select', opts: [['Worker', 'Người làm'], ['Seller', 'Người bán / tư vấn']] },
      { k: 'scope', l: 'Phạm vi', t: 'select', opts: [['Default', 'Mặc định (tất cả)'], ['Staff', 'Riêng một nhân viên'], ['Item', 'Riêng một dịch vụ / sản phẩm']] }, { k: 'staff', l: 'Nhân viên (nếu phạm vi = nhân viên)', t: 'select', opts: st.map(x => [x.id, x.name]) }, { k: 'svc', l: 'Dịch vụ (nếu phạm vi = dịch vụ)', t: 'select', opts: sv.map(x => [x.id, x.name]) }, { k: 'prod', l: 'Sản phẩm (nếu phạm vi = sản phẩm)', t: 'select', opts: pr.map(x => [x.id, x.name]) },
      { k: 'pct', l: '% (cho kiểu %, % lợi nhuận)', t: 'number', v: 10 }, { k: 'amount', l: 'Số tiền (kiểu cố định)', t: 'number' }, { k: 'tiers', l: 'Bậc doanh số tháng: «từ:%» cách nhau dấu phẩy, vd 0:8, 10000000:10' }, { k: 'tours', l: 'Số tour (thưởng đủ tour)', t: 'number' }, { k: 'bonus', l: 'Tiền thưởng', t: 'number' }, { k: 'name', l: 'Ghi chú' }],
      async v => {
        const params = { Percent: { pct: v.pct }, ProfitPercent: { pct: v.pct }, Fixed: { amount: v.amount }, TourBonus: { tours: v.tours, bonus: v.bonus }, Tiered: { tiers: (v.tiers || '').split(',').map(x => x.trim()).filter(Boolean).map(x => { const [f, p] = x.split(':'); return { from: +f, pct: +p }; }) } }[v.kind];
        await api('/api/admin/rules', 'POST', { kind: v.kind, params: JSON.stringify(params), lineKind: v.lineKind, role: v.role, scope: v.scope, scopeId: v.scope === 'Staff' ? +v.staff : v.scope === 'Item' ? +(v.lineKind === 'Product' ? v.prod : v.svc) : null, name: v.name }); toast('Đã thêm quy tắc');
      });
  },
  async ruletoggle(el) { await api(`/api/admin/rules/${el.dataset.id}/active`, 'POST', { active: el.dataset.a === '1' }); refresh(); },
  pkgform() { form('Thêm gói', [{ k: 'name', l: 'Tên gói' }, { k: 'svc', l: 'Dịch vụ', t: 'select', opts: window._svc.map(s => [s.id, s.name]) }, { k: 'sessions', l: 'Số buổi', t: 'number', v: 10 }, { k: 'price', l: 'Giá cả gói', t: 'number' }, { k: 'days', l: 'Hạn dùng (ngày)', t: 'number', v: 365 }], async v => { await api('/api/admin/packages', 'POST', { name: v.name, serviceId: +v.svc, sessions: v.sessions, price: v.price, validDays: v.days }); toast('Đã thêm gói'); }); },
  async pkgtoggle(el) { await api(`/api/admin/packages/${el.dataset.id}/active`, 'POST', { active: el.dataset.a === '1' }); refresh(); },
  tierform(el) { const t = window._tiers.find(x => x.id === +el.dataset.id); form('Sửa cấp ' + t.name, [{ k: 'min', l: 'Chi tiêu 12 tháng từ', t: 'number', v: t.minSpend }, { k: 'sd', l: 'Giảm dịch vụ (%)', t: 'number', v: t.serviceDiscountPct }, { k: 'pd', l: 'Giảm sản phẩm (%)', t: 'number', v: t.productDiscountPct }, { k: 'pr', l: 'Tích điểm (% giá trị, 1 điểm = 1.000đ)', t: 'number', v: t.pointRatePct }, { k: 'perks', l: 'Quyền lợi', v: t.perks }], async v => { await api('/api/admin/tiers/' + t.id, 'POST', { minSpend: v.min, serviceDiscountPct: v.sd, productDiscountPct: v.pd, pointRatePct: v.pr, perks: v.perks }); toast('Đã lưu'); }); },
  roomform() { form('Thêm phòng', [{ k: 'name', l: 'Tên phòng' }], async v => { await api('/api/admin/rooms', 'POST', { name: v.name }); toast('Đã thêm'); }); },
  async backup() { const r = await api('/api/admin/backup', 'POST', {}); toast('Đã sao lưu: ' + r.file); },
});

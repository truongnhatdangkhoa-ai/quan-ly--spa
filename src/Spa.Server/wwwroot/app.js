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
  return [['tq', '🏠', 'Tổng quan'], ['lich', '📅', 'Lịch'], ['sn', '🎂', 'Sinh nhật'], ...(isBoss() ? [['hh', '💰', 'Hoa hồng']] : []), ['tui', '⚙', 'Tôi']];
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
  async sn() {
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
      ${'Notification' in window ? `<div class="card"><div class="row"><span>Thông báo lịch mới (khi mở app)</span><button class="b" data-act="notif">${Notification.permission === 'granted' ? 'Đã bật' : 'Bật'}</button></div></div>` : ''}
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
  const [o, prods, staff] = await Promise.all([api(`/api/appointments/${apptId}/order`, 'POST', {}), api('/api/products'), api('/api/staff')]);
  window._pay = { oid: o.id, prods, staff };
  drawPay(o);
}
function drawPay(o) {
  closeModal(); const { prods, staff } = window._pay;
  const done = o.status === 'Paid';
  modal(`<div class="row"><h2 style="margin:0">Đơn #${o.id}</h2><button class="b" data-act="close">✕</button></div>
    ${o.lines.map(l => `<div class="row" style="padding:4px 0"><span>${esc(l.name)}${l.qty !== 1 ? ' ×' + l.qty : ''}</span><span>${money(done ? l.amount : l.qty * l.unitPrice)}</span></div>`).join('')}
    <hr><div class="row"><b>Tổng${done ? '' : ' (chưa trừ ưu đãi thẻ)'}</b><b>${money(done ? o.total : o.lines.reduce((s, l) => s + l.qty * l.unitPrice, 0))}</b></div>
    ${done ? '<p><span class="pill ok">Đã thanh toán</span></p>' : `
    <h2>Bán thêm sản phẩm</h2><div class="row"><select id="pp" style="margin:0">${opts(prods, x => x.id, x => `${x.name} — ${money(x.price)} (còn ${x.stock})`)}</select><input id="pq" type="number" min="1" value="1" style="margin:0;width:70px"></div>
    <label>Người bán</label><select id="ps"><option value="">— Không —</option>${opts(staff)}</select><button class="b" data-act="addprod">+ Thêm</button>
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
  async notif() { await Notification.requestPermission(); refresh(); },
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

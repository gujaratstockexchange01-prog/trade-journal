const $ = s => document.querySelector(s);
const S = { me: null, chats: new Map(), msgs: new Map(), cur: null, reply: null, typing: new Map(), drafts: new Map(), ws: null, live: false, q: '', hits: [] };
let ui = {};

// ---------- chhote helpers ----------
// Text hamesha text node banta hai, HTML kabhi nahi.
function h(tag, p = {}, ...kids) {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(p)) {
    if (v == null || v === false) continue;
    if (k.startsWith('on')) e.addEventListener(k.slice(2), v);
    else if (k === 'class') e.className = v;
    else if (k === 'style') Object.assign(e.style, v);
    else if (k in e && k !== 'list') e[k] = v;
    else e.setAttribute(k, v === true ? '' : v);
  }
  e.append(...kids.flat().filter(x => x != null && x !== false));
  return e;
}
const PATHS = {
  back: 'M15 5l-7 7 7 7', more: 'M12 5v.01M12 12v.01M12 19v.01', chev: 'M6 9l6 6 6-6', close: 'M6 6l12 12M18 6L6 18',
  chat: 'M12 5v14M5 12h14', clip: 'M20 11l-8.5 8.500a5 5 0 01-7-7L13 4a3.4 3.4 0 015 5l-8.5 8.500a1.7 1.7 0 01-2.5-2.500L14 8',
  send: 'M4 12l16-8-6 16-3-6.500z', mic: 'M12 3a3 3 0 013 3v5a3 3 0 01-6 0V6a3 3 0 013-3zM6 11a6 6 0 0012 0M12 17v4', smile: 'M12 3a9 9 0 100 18 9 9 0 000-18zM8.5 14.500a4.5 4.5 0 007 0M9 9.500v.01M15 9.500v.01',
  play: 'M8 5l11 7-11 7z', pause: 'M8 5v14M16 5v14', file: 'M7 3h7l4 4v14H7zM14 3v4h4', trash: 'M5 7h14M10 7V4h4v3M7 7l1 13h8l1-13', reply: 'M10 6l-6 5 6 5v-3c5 0 8 1 10 5 0-6-4-9-10-9z',
  fwd: 'M14 6l6 5-6 5v-3c-5 0-8 1-10 5 0-6 4-9 10-9z', copy: 'M9 9h10v11H9zM5 15V4h10', info: 'M12 3a9 9 0 100 18 9 9 0 000-18zM12 11v5M12 8v.01', user: 'M12 4a4 4 0 100 8 4 4 0 000-8zM4 21c1-5 4-7 8-7s7 2 8 7',
};
function svg(d, cls, box) {
  const s = document.createElementNS('http://www.w3.org/2000/svg', 'svg'), p = document.createElementNS(s.namespaceURI, 'path');
  s.setAttribute('viewBox', box); s.setAttribute('class', cls); s.setAttribute('aria-hidden', 'true'); p.setAttribute('d', d); s.append(p); return s;
}
const icon = n => svg(PATHS[n], 'i', '0 0 24 24');
const ib = (n, label, onclick, cls = '') => h('button', { type: 'button', class: 'ib ' + cls, title: label, 'aria-label': label, onclick }, icon(n));

async function api(method, url, body, type) {
  const raw = body instanceof Blob;
  const headers = { 'X-Nandi': '1' };
  if (body) headers['Content-Type'] = raw ? type || body.type || 'application/octet-stream' : 'application/json';
  let r;
  try { r = await fetch('/api' + url, { method, headers, body: raw ? body : body && JSON.stringify(body) }); }
  catch { throw Object.assign(new Error('Internet nahi chal raha. Dobara try karein.'), { net: true }); }
  const d = await r.json().catch(() => null);
  if (r.ok) return d;
  const msg = typeof d?.detail === 'string' ? d.detail : r.status === 422 ? 'Jaankari sahi nahi hai. Dobara dekhein.' : 'Kuch gadbad hui. Dobara try karein.';
  if (r.status === 401 && S.me) { S.me = null; location.reload(); }
  throw Object.assign(new Error(msg), { status: r.status, net: r.status >= 500 || r.status === 429 });
}
let toastT;
function toast(t) { const e = $('#toast'); (document.querySelector('dialog[open]:last-of-type') || document.body).append(e); e.textContent = t; e.classList.add('on'); clearTimeout(toastT); toastT = setTimeout(() => e.classList.remove('on'), 3200); }
const tryDo = f => async (...a) => { try { return await f(...a); } catch (e) { toast(e.message); } };

const LOC = 'en-IN';
const clock = d => new Date(d).toLocaleTimeString(LOC, { hour: 'numeric', minute: '2-digit' });
function day(d) {
  d = new Date(d); const a = new Date(d).setHours(0, 0, 0, 0), n = Math.round((new Date().setHours(0, 0, 0, 0) - a) / 864e5);
  return n <= 0 ? 'Aaj' : n === 1 ? 'Kal' : d.toLocaleDateString(LOC, { day: 'numeric', month: 'short', year: n > 300 ? 'numeric' : undefined });
}
const dur = s => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, '0')}`;
const size = n => n > 1e6 ? (n / 1048576).toFixed(1) + ' MB' : Math.max(1, Math.round(n / 1024)) + ' KB';
const TONES = ['#8a3ffc', '#0f7b6c', '#b8480b', '#1f5fbf', '#a3157f', '#4d6b12', '#9b2c2c', '#36638c'];
const tone = id => TONES[Number(id || 0) % TONES.length];
function avatar(x, cls = '') {
  if (x.avatar) return h('img', { class: 'av ' + cls, src: '/api/media/' + x.avatar, alt: '' });
  return h('span', { class: 'av ' + cls, style: { background: tone(x.id) }, 'aria-hidden': 'true' }, [...(x.name || '?')][0].toUpperCase());
}
const other = c => c.members.find(m => m.id === c.peer);
const face = c => c.kind === 'group' ? { id: c.id, name: c.title, avatar: c.avatar } : other(c) || { id: 0, name: 'Deleted account' };
const KIND = { image: 'Photo', audio: 'Voice message', file: 'File' };
const gist = m => m.deleted ? 'Message delete ho gaya' : m.kind === 'text' || m.kind === 'system' ? m.body : m.body || (m.kind === 'file' && m.file_name) || KIND[m.kind];
const uuid = () => crypto.randomUUID?.() || '10000000-1000-4000-8000-100000000000'.replace(/[018]/g, c => (+c ^ crypto.getRandomValues(new Uint8Array(1))[0] & 15 >> +c / 4).toString(16));

function sheet(title, ...body) {
  const d = h('dialog', { 'aria-label': title }, h('header', {}, h('h2', {}, title), ib('close', 'Band karein', () => d.close())), h('div', { class: 'in' }, ...body));
  d.addEventListener('close', () => { if (d.contains($('#toast'))) document.body.append($('#toast')); d.remove(); });
  d.addEventListener('click', e => { if (e.target === d) d.close(); });
  document.body.append(d); d.showModal(); return d;
}
function ask(title, text, yes, fn) {
  const d = sheet(title, h('p', {}, text), h('div', { class: 'pair' }, h('button', { class: 'btn', onclick: tryDo(async () => { await fn(); d.close(); }) }, yes), h('button', { class: 'btn plain', onclick: () => d.close() }, 'Rehne dein')));
}
const field = (label, id, p = {}) => h('label', { class: 'field' }, label, h('input', { id, name: id, ...p }));

// ---------- login ----------
async function auth(signup = location.pathname.startsWith('/u/')) {
  const cfg = await api('GET', '/config').catch(() => ({}));
  const err = h('p', { class: 'err', role: 'alert' });
  const btn = h('button', { class: 'btn' }, signup ? 'Account banayein' : 'Login karein');
  const form = h('form', {
    onsubmit: async e => {
      e.preventDefault(); err.textContent = ''; btn.disabled = true;
      const v = Object.fromEntries(new FormData(form));
      try { await api('POST', signup ? '/signup' : '/login', v); await boot(); }
      catch (x) { err.textContent = x.message; btn.disabled = false; }
    },
  }, h('h2', {}, signup ? 'Naya account' : 'Wapas swagat hai'),
    signup && field('Aapka naam', 'name', { required: true, maxLength: 50, autocomplete: 'name' }),
    field('Username', 'username', { required: true, pattern: '@?[A-Za-z0-9_.]{3,24}', title: '3 se 24 akshar: a-z, 0-9, _ aur .', autocomplete: 'username', autocapitalize: 'none', spellcheck: false }),
    field(signup ? 'Password (kam se kam 8 akshar)' : 'Password', 'password', { type: 'password', required: true, minLength: signup ? 8 : 1, autocomplete: signup ? 'new-password' : 'current-password' }),
    signup && cfg.invite && field('Invite code', 'invite', { required: true, autocomplete: 'off' }),
    err, btn, h('button', { type: 'button', class: 'swap', onclick: () => auth(!signup) }, signup ? 'Pehle se account hai? Login karein' : 'Naye hain? Account banayein'));
  $('#app').replaceChildren(h('div', { class: 'auth' }, h('div', { class: 'art' }, h('img', { src: '/logo.svg', alt: '' }), h('h1', {}, 'Nandi'), h('p', {}, 'Apno se baat, seedhi aur saral')), form));
}

// ---------- chat list ----------
function shell() {
  ui.net = h('div', { class: 'net', role: 'status', hidden: true }, 'Connect ho raha hai…');
  ui.ask = h('div', { class: 'ask', hidden: true }, h('button', { class: 'cut', onclick: () => pushOn() }, 'Notification chalu karein'), ib('close', 'Abhi nahi', () => { S.noAsk = true; drawAsk(); }));
  ui.list = h('div', { class: 'list' });
  let t;
  const find = h('input', {
    type: 'search', id: 'find', placeholder: 'Chat ya message dhoondein', 'aria-label': 'Chat ya message dhoondein',
    oninput: () => {
      S.q = find.value.trim(); S.hits = []; drawList(); clearTimeout(t);
      const q = S.q;
      if (q.length > 1) t = setTimeout(tryDo(async () => { const r = await api('GET', '/search?q=' + encodeURIComponent(q)); if (q === S.q) { S.hits = r; drawList(); } }), 300);
    },
  });
  ui.main = h('section', { class: 'main' });
  ui.shell = h('div', { class: 'shell' }, h('aside', { class: 'side' },
    h('div', { class: 'bar' }, h('img', { class: 'mark', src: '/logo.svg', alt: '' }), h('h1', {}, 'Nandi'), ib('user', 'Profile aur settings', profile)),
    ui.net, ui.ask, h('div', { class: 'find' }, find), ui.list, h('button', { class: 'fab', title: 'Nayi chat', 'aria-label': 'Nayi chat', onclick: () => newChat() }, icon('chat'))), ui.main);
  $('#app').replaceChildren(ui.shell);
  drawList(); blank(); drawAsk();
}
function blank() { ui.main.replaceChildren(h('div', { class: 'blank' }, h('img', { src: '/logo.svg', alt: '' }), h('h2', {}, 'Kisse baat karni hai?'), h('p', {}, 'Left side se chat chunein, ya nayi chat shuru karein.'))); }

const typers = c => [...S.typing.values()].filter(t => t.chat === c.id);
function tickState(m, c) {
  if (m.fail) return 'fail'; if (m.pending) return 'wait';
  const o = c.members.filter(x => x.id !== S.me.id);
  return !o.length ? 'sent' : o.every(x => x.read_id >= m.id) ? 'read' : o.every(x => x.delivered_id >= m.id) ? 'got' : 'sent';
}
const TICK = { wait: ['Bhej rahe hain', 'M8 1a5 5 0 100 10A5 5 0 008 1zM8 3.500V6l2 1'], sent: ['Bheja', 'M3 6l3.5 4L13 2'], got: ['Pahunch gaya', 'M1 6l3.5 4L11 2M8.5 9.500l.5.5L15.5 2'], read: ['Padh liya', 'M1 6l3.5 4L11 2M8.5 9.500l.5.5L15.5 2'] };
function tick(st) {
  if (st === 'fail') return h('b', { class: 'danger' }, 'Nahi gaya');
  const s = svg(TICK[st][1], 'tick' + (st === 'read' ? ' r' : ''), '0 0 17 12'); s.removeAttribute('aria-hidden'); s.setAttribute('role', 'img'); s.setAttribute('aria-label', TICK[st][0]); return s;
}
function drawList() {
  if (!ui.list) return;
  const q = S.q.toLowerCase(), f = c => face(c).name + ' ' + (c.kind === 'direct' ? other(c)?.username || '' : '');
  const chats = [...S.chats.values()].filter(c => !q ? c.last || c.kind === 'group' : f(c).toLowerCase().includes(q)).sort((a, b) => stamp(b) - stamp(a));
  const rows = chats.map(c => {
    const m = c.last, t = typers(c);
    const sub = t.length ? h('span', { class: 'cut typing' }, (c.kind === 'group' ? t[0].name + ' ' : '') + 'type kar rahe hain…')
      : h('span', { class: 'cut' }, !m ? '' : (c.kind === 'group' && m.sender_id && m.sender_id !== S.me.id ? m.sender_name + ': ' : '') + gist(m));
    return h('button', { class: 'row' + (c.id === S.cur ? ' on' : ''), onclick: () => go(c.id) }, avatar(face(c)), h('span', { class: 't' },
      h('span', { class: 'l' }, h('b', { class: 'cut' }, face(c).name), m && h('time', {}, day(m.created_at) === 'Aaj' ? clock(m.created_at) : day(m.created_at))),
      h('span', { class: 'l sub' }, m && !t.length && m.sender_id === S.me.id && !m.deleted && tick(tickState(m, c)), sub, c.unread > 0 && h('span', { class: 'n', 'aria-label': c.unread + ' naye message' }, c.unread > 99 ? '99+' : c.unread))));
  });
  if (S.hits.length) rows.push(h('div', { class: 'cap' }, 'Messages'), ...S.hits.filter(m => S.chats.has(m.chat_id)).map(m => h('button', { class: 'row', onclick: () => go(m.chat_id, m.id) }, avatar(face(S.chats.get(m.chat_id))),
    h('span', { class: 't' }, h('span', { class: 'l' }, h('b', { class: 'cut' }, face(S.chats.get(m.chat_id)).name), h('time', {}, day(m.created_at))), h('span', { class: 'l sub' }, h('span', { class: 'cut' }, gist(m)))))));
  if (!rows.length) rows.push(q ? h('div', { class: 'empty' }, h('p', {}, 'Is naam se kuch nahi mila.'))
    : h('div', { class: 'empty' }, h('h2', {}, 'Abhi koi chat nahi'), h('p', {}, 'Dost ka username daal kar baat shuru karein, ya unhe apna link bhejein.'), h('button', { class: 'btn', onclick: () => share() }, 'Mera link bhejein')));
  ui.list.replaceChildren(...rows);
  const n = [...S.chats.values()].reduce((a, c) => a + (c.unread > 0), 0);
  document.title = n ? `(${n}) Nandi` : 'Nandi';
}
const stamp = c => new Date(c.last?.created_at || c.created_at).getTime();
const go = (id, at) => { S.jump = at; if (location.hash === '#c' + id) route(); else location.hash = 'c' + id; };

// ---------- chat kholna ----------
async function route() {
  const id = Number(/^#c(\d+)$/.exec(location.hash)?.[1]) || null;
  if (S.cur && ui.ta) S.drafts.set(S.cur, ui.ta.value);
  if (rec) stopRec(false);
  if (id !== S.cur) S.reply = null;
  S.cur = id && S.chats.has(id) ? id : null;
  ui.shell.classList.toggle('open', !!S.cur);
  drawList();
  if (!S.cur) { ui.ta = ui.box = null; if (id) history.replaceState(null, '', '/'); return blank(); }
  openChat();
  const jump = S.jump; S.jump = null;
  if (!S.msgs.has(id)) await tryDo(loadLatest)(id);
  if (S.cur !== id) return;
  drawMsgs(true); markRead();
  if (jump) await jumpTo(jump);
}
async function loadLatest(id) {
  const rows = await api('GET', `/chats/${id}/messages`), old = S.msgs.get(id);
  const wait = (old?.list || []).filter(m => m.pending || m.fail).filter(m => !rows.some(r => r.client_id === m.client_id));
  // Beech me gap ho to purani list chhod do, warna jod do
  const keep = old && rows.length && old.list.some(m => m.id === rows[0].id) ? old.list.filter(m => m.id < rows[0].id && !m.pending && !m.fail) : [];
  S.msgs.set(id, { list: [...keep, ...rows, ...wait], done: keep.length ? old.done : rows.length < 50 });
}
async function loadOlder() {
  const id = S.cur, x = S.msgs.get(id);
  if (!x || x.done || x.busy || !x.list.length) return false;
  x.busy = true;
  try {
    const rows = await api('GET', `/chats/${id}/messages?before=${x.list[0].id}`), hgt = ui.box?.scrollHeight, top = ui.box?.scrollTop;
    x.list.unshift(...rows); x.done = rows.length < 50;
    if (S.cur === id) { drawMsgs(); ui.box.scrollTop = top + ui.box.scrollHeight - hgt; }
    return rows.length > 0;
  } finally { x.busy = false; }
}
async function jumpTo(mid) {
  const x = S.msgs.get(S.cur), id = S.cur;
  try { while (S.cur === id && x && !x.list.some(m => m.id === mid) && x.list[0]?.id > mid && await loadOlder()); } catch (e) { return toast(e.message); }
  const el = ui.box?.querySelector(`[data-id="${mid}"]`);
  if (!el) return toast('Ye message ab nahi mil raha');
  el.scrollIntoView({ block: 'center' }); el.classList.remove('flash'); void el.offsetWidth; el.classList.add('flash');
}
const EMOJI = [...new Intl.Segmenter().segment('😀😂🤣😊😍🥰😘😎🤔😅😢😭😡😱🥳😴🙄😇🤗🤩😋😜🤭🤫😐😔😷🤒🙏👍👎👌👏🙌💪🤝✌️🤞👋🫶❤️🧡💛💚💙💜🖤💔💯🔥✨🎉🎂🎁🌹🌸🪔🕉️🔱🐂🐄☕🍛🍕🏏⚽🚗✈️🏠📚💼💰📈📉📞⏰✅❌❓')].map(x => x.segment);

function openChat() {
  const c = S.chats.get(S.cur); nodes.clear();
  ui.who = h('button', { class: 'who', onclick: () => chatInfo(S.cur) });
  ui.box = h('div', { class: 'msgs', tabIndex: 0, 'aria-label': 'Messages' });
  ui.down = ib('chev', 'Naye message par jaayein', () => { ui.box.scrollTop = ui.box.scrollHeight; }, 'down'); ui.down.hidden = true;
  ui.box.addEventListener('scroll', () => { ui.down.hidden = nearEnd(300); if (ui.box.scrollTop < 120) loadOlder().catch(() => {}); }, { passive: true });
  ui.comp = h('div'); ui.ta = null;
  ui.main.replaceChildren(h('div', { class: 'bar' }, ib('back', 'Wapas', () => { location.hash = ''; }, 'back'), ui.who), ui.box, ui.down, ui.comp);
  drawHead(); composer(c);
}
function drawHead() {
  const c = S.chats.get(S.cur); if (!c || !ui.who) return;
  const t = typers(c);
  const sub = !S.live ? 'Connect ho raha hai…' : t.length ? (c.kind === 'group' ? t.map(x => x.name).join(', ') + ' ' : '') + 'type kar rahe hain…'
    : c.kind === 'group' ? c.members.map(m => m.id === S.me.id ? 'Aap' : m.name).join(', ')
    : c.online ? 'Online' : c.last_seen ? `Last seen ${day(c.last_seen)}, ${clock(c.last_seen)}` : '';
  ui.who.replaceChildren(avatar(face(c), 's'), h('span', { class: 't' }, h('b', { class: 'cut' }, face(c).name), h('small', { class: 'cut' }, sub)));
}

// ---------- messages dikhana ----------
const nodes = new Map();       // jo message nahi badla uska purana element hi rehta hai
const nearEnd = (px = 120) => ui.box.scrollHeight - ui.box.scrollTop - ui.box.clientHeight < px;
function drawMsgs(end) {
  const c = S.chats.get(S.cur), x = S.msgs.get(S.cur); if (!ui.box || !x || !c) return;
  end ||= nearEnd();
  const out = [], seen = new Set(); let prev;
  if (!x.done) out.push(h('button', { class: 'older', onclick: tryDo(loadOlder) }, 'Purane messages dekhein'));
  for (const m of x.list) {
    if (!prev || day(prev.created_at) !== day(m.created_at)) { out.push(h('div', { class: 'day' }, day(m.created_at))); prev = null; }
    const key = m.client_id || m.id, first = !prev || prev.sender_id !== m.sender_id || prev.kind === 'system';
    const st = m.sender_id === S.me.id && !m.deleted ? tickState(m, c) : '', sig = JSON.stringify([m, st, first]);
    let n = nodes.get(key);
    if (n?.sig !== sig) nodes.set(key, n = { sig, el: bubble(m, c, st, first) });
    seen.add(key); out.push(n.el); prev = m;
  }
  for (const k of nodes.keys()) if (!seen.has(k)) nodes.delete(k);
  if (!x.list.length) out.push(h('div', { class: 'sys' }, 'Pehla message bhejein'));
  const top = ui.box.scrollTop;
  ui.box.replaceChildren(...out);
  ui.box.scrollTop = end ? ui.box.scrollHeight : top;
}
function rich(text) {
  const out = []; let i = 0;
  for (const m of text.matchAll(/https?:\/\/[^\s<>"]+[^\s<>".,;:!?)\]}']/g)) {
    out.push(text.slice(i, m.index), h('a', { href: m[0], target: '_blank', rel: 'noopener noreferrer nofollow' }, m[0])); i = m.index + m[0].length;
  }
  return [...out, text.slice(i)];
}
const quote = (r, onclick) => h(onclick ? 'button' : 'div', { class: 'quote', type: onclick && 'button', onclick }, h('b', {}, r.sender_id === S.me.id ? 'Aap' : r.name || 'Deleted account'), h('span', { class: 'cut', style: { display: 'block' } }, gist(r)));
function bubble(m, c, st, first) {
  if (m.kind === 'system') return h('div', { class: 'sys', 'data-id': m.id }, m.body);
  const mine = m.sender_id === S.me.id, pic = m.kind === 'image' && !m.deleted;
  const onlyEmoji = m.kind === 'text' && m.body.length < 24 && /^(?:\p{Extended_Pictographic}|\p{Emoji_Modifier}|\u200d|\ufe0f|\s)+$/u.test(m.body);
  const counts = {}; (m.reactions || []).forEach(r => { counts[r.e] = (counts[r.e] || 0) + 1; });
  const foot = h('span', { class: 'foot' }, clock(m.created_at), st && tick(st));
  let body;
  if (m.deleted) body = h('span', { class: 'gone' }, mine ? 'Aapne ye message delete kiya' : 'Ye message delete ho gaya');
  else if (pic) body = photo(m);
  else if (m.kind === 'audio') body = voice(m);
  else if (m.kind === 'file') body = h('a', { class: 'doc', href: m.media_id ? '/api/media/' + m.media_id : null, download: m.file_name || 'file' }, icon('file'), h('span', {}, h('b', {}, m.file_name || 'File'), h('small', {}, size(m.size || 0))));
  const menu = () => m.fail ? resend(m) : m.pending || actions(m, c);
  if (!m.pending && !m.deleted) foot.append(h('button', { class: 'more', 'aria-label': 'Message ke options', onclick: menu }, icon('chev')));
  return h('div', {
    class: `m${mine ? ' me' : ''}${pic ? ' pic' : ''}${first ? ' first' : ' cont'}${m.reactions ? ' react' : ''}`, 'data-id': m.id,
    oncontextmenu: e => { if (!e.target.closest('a')) { e.preventDefault(); menu(); } },
  }, c.kind === 'group' && !mine && first && h('span', { class: 'name', style: { color: `color-mix(in oklab, ${tone(m.sender_id)}, var(--ink) 25%)` } }, m.sender_name || 'Deleted account'),
    m.forwarded && !m.deleted && h('div', { class: 'fwd' }, 'Forward kiya hua'),
    m.reply && quote(m.reply, () => jumpTo(m.reply.id)), body,
    !m.deleted && m.body && h('span', { class: 'txt' + (onlyEmoji ? ' big' : '') }, ...rich(m.body)), foot,
    m.reactions && h('button', { class: 'rx', 'aria-label': 'Reactions', onclick: () => sheet('Reactions', ...m.reactions.map(r => h('div', { class: 'act' }, r.e, h('span', {}, r.u === S.me.id ? 'Aap' : r.n)))) },
      Object.keys(counts).slice(0, 4).join('') + (m.reactions.length > 1 ? ' ' + m.reactions.length : '')));
}
const src = m => m.local || '/api/media/' + m.media_id;
function photo(m) {
  const w = m.meta.w || 4, t = m.meta.h || 3, k = Math.min(300 / w, 340 / t);
  return h('button', { class: 'ph', 'aria-label': 'Photo badi karein', style: { width: Math.max(130, Math.round(w * k)) + 'px', aspectRatio: `${Math.max(130, w * k)} / ${Math.max(90, t * k)}` }, onclick: () => viewer(src(m)) }, h('img', { src: src(m), alt: m.body || 'Photo', loading: 'lazy' }));
}
function viewer(url) { const d = sheet('Photo'); d.className = 'view'; d.replaceChildren(h('header', {}, ib('close', 'Band karein', () => d.close())), h('img', { src: url, alt: 'Photo' })); }
let playing;
function voice(m) {
  let a; const total = m.meta.dur || 0, bar = h('input', { type: 'range', min: 0, max: Math.max(1, total), step: 0.1, value: 0, 'aria-label': 'Voice message me aage peeche', oninput: () => { if (a) a.currentTime = +bar.value; } });
  const time = h('span', {}, dur(total));
  const set = n => { btn.replaceChildren(icon(n)); btn.setAttribute('aria-label', n === 'play' ? 'Sunein' : 'Rokein'); };
  const btn = ib('play', 'Sunein', tryDo(async () => {
    if (a && !a.paused) return a.pause();
    if (!a) {      // poori file pehle: Safari ko warna range requests chahiye
      const r = await fetch(src(m)).catch(() => null); if (!r?.ok) throw new Error('Voice message load nahi hua');
      a = new Audio(URL.createObjectURL(await r.blob()));
      a.ontimeupdate = () => { bar.value = a.currentTime; time.textContent = dur(a.currentTime); };
      a.onpause = () => set('play'); a.onplay = () => { if (playing && playing !== a) playing.pause(); playing = a; set('pause'); };
      a.onended = () => { bar.value = 0; time.textContent = dur(total); a.currentTime = 0; set('play'); };
      if (+bar.value) a.currentTime = +bar.value;
    }
    await a.play().catch(() => { throw new Error('Ye phone is voice message ko nahi chala sakta'); });
  }));
  return h('div', { class: 'voice' }, btn, bar, time);
}

// ---------- message ke options ----------
const act = (n, text, fn, cls = '') => h('button', { class: 'act ' + cls, onclick: fn }, icon(n), text);
function actions(m, c) {
  if (m.deleted) return;
  const mine = m.sender_id === S.me.id, my = m.reactions?.find(r => r.u === S.me.id)?.e;
  const then = f => () => { d.close(); return f(); };
  const d = sheet('Message', h('div', { class: 'quick' }, ['👍', '❤️', '😂', '😮', '😢', '🙏'].map(e => h('button', { class: e === my ? 'on' : '', 'aria-label': 'React ' + e, onclick: then(tryDo(async () => update(await api('PUT', `/messages/${m.id}/reaction`, { emoji: e === my ? '' : e })))) }, e))),
    act('reply', 'Reply karein', then(() => { S.reply = m; drawCtx(); ui.ta?.focus(); })),
    act('fwd', 'Forward karein', then(() => forward(m))),
    m.body && act('copy', 'Text copy karein', then(tryDo(async () => { await navigator.clipboard.writeText(m.body); toast('Copy ho gaya'); }))),
    mine && act('info', 'Kisne padha', then(() => receipts(m, c.id))),
    mine && act('trash', 'Sabke liye delete karein', then(() => ask('Message delete karein?', 'Ye sabki chat se hat jayega.', 'Delete karein', async () => update(await api('DELETE', `/messages/${m.id}`)))), 'danger'));
}
function receipts(m, cid) {
  const o = S.chats.get(cid).members.filter(x => x.id !== S.me.id);
  sheet('Kisne padha', ...o.map(p => h('div', { class: 'row' }, avatar(p, 's'), h('b', { class: 'cut' }, p.name), h('span', { class: 'tag' }, p.read_id >= m.id ? 'Padh liya' : p.delivered_id >= m.id ? 'Pahunch gaya' : 'Nahi pahuncha'))));
}
function forward(m) {
  const d = sheet('Kisko bhejein?', ...[...S.chats.values()].filter(c => c.last || c.kind === 'group').sort((a, b) => stamp(b) - stamp(a)).map(c => h('button', {
    class: 'row', onclick: tryDo(async () => { const r = await api('POST', `/chats/${c.id}/messages`, { client_id: uuid(), forward_of: m.id }); incoming(r); d.close(); go(c.id); }),
  }, avatar(face(c), 's'), h('b', { class: 'cut' }, face(c).name))));
}

// ---------- likhna aur bhejna ----------
let typed = 0;
function composer(c) {
  const gone = c.kind === 'direct' && !c.peer;
  if (gone || c.blocked) {
    ui.ta = null;
    return ui.comp.replaceChildren(h('div', { class: 'note' }, gone ? 'Is user ne account delete kar diya hai.' : ['Aapne inhe block kiya hai. ', h('button', { onclick: tryDo(() => api('DELETE', '/blocks/' + c.peer)) }, 'Unblock karein')]));
  }
  ui.ctx = h('div'); ui.emo = h('div', { class: 'emo', hidden: true }, EMOJI.map(e => h('button', { type: 'button', onclick: () => { ui.ta.setRangeText(e, ui.ta.selectionStart, ui.ta.selectionEnd, 'end'); size1(); } }, e)));
  const file = h('input', { type: 'file', hidden: true, multiple: true, id: 'file', onchange: () => { sendFiles([...file.files]); file.value = ''; } });
  const send = ib('mic', 'Voice message', () => ui.ta.value.trim() ? sendText() : startRec(), 'send');
  const size1 = () => {
    ui.ta.style.height = '44px'; ui.ta.style.height = Math.min(130, ui.ta.scrollHeight) + 'px';
    const t = !!ui.ta.value.trim(); send.replaceChildren(icon(t ? 'send' : 'mic')); send.title = t ? 'Bhejein' : 'Voice message'; send.setAttribute('aria-label', send.title);
  };
  const sendText = () => { const body = ui.ta.value.trim(); ui.ta.value = ''; typed = 0; size1(); ui.emo.hidden = true; queue({ kind: 'text', body }); ui.ta.focus(); };
  ui.ta = h('textarea', {
    id: 'text', rows: 1, maxLength: 8000, placeholder: 'Message likhein', 'aria-label': 'Message likhein',
    oninput: () => { size1(); if (Date.now() - typed > 2500 && ui.ta.value) { typed = Date.now(); ws({ t: 'typing', chat: S.cur }); } },
    onkeydown: e => { if (e.key === 'Enter' && !e.shiftKey && !e.isComposing && matchMedia('(hover:hover)').matches) { e.preventDefault(); if (ui.ta.value.trim()) sendText(); } if (e.key === 'Escape' && S.reply) { S.reply = null; drawCtx(); } },
    onpaste: e => { const f = [...e.clipboardData.files]; if (f.length) { e.preventDefault(); sendFiles(f); } },
  });
  ui.ta.value = S.drafts.get(c.id) || '';
  ui.in = h('div', { class: 'in' }, ib('smile', 'Emoji', () => { ui.emo.hidden = !ui.emo.hidden; }), ib('clip', 'Photo ya file bhejein', () => file.click()), file, ui.ta, send);
  ui.comp.replaceChildren(h('div', { class: 'comp' }, ui.ctx, ui.emo, ui.in));
  size1(); drawCtx();
  if (matchMedia('(hover:hover)').matches) ui.ta.focus();
}
function drawCtx() {
  const r = S.reply; ui.ctx?.replaceChildren(...r ? [h('div', { class: 'ctx' }, quote({ ...r, name: r.sender_name }), ib('close', 'Reply hatayein', () => { S.reply = null; drawCtx(); }))] : []);
}
// Message turant dikhta hai, phir ek ek karke jaata hai. client_id ki wajah se retry par double nahi hota.
const outbox = []; let draining = false;
function queue(p) {
  const cid = S.cur, r = S.reply, id = uuid();
  const m = { ...p, id: 'x' + id, client_id: id, chat_id: cid, sender_id: S.me.id, created_at: new Date().toISOString(), meta: p.meta || {}, body: p.body || '', pending: true, reply: r && { id: r.id, sender_id: r.sender_id, name: r.sender_name, kind: r.kind, body: r.body } };
  delete m.blob; S.reply = null; drawCtx();
  if (!S.msgs.has(cid)) S.msgs.set(cid, { list: [], done: false });
  S.msgs.get(cid).list.push(m); drawMsgs(true);
  outbox.push({ m, blob: p.blob }); drain();
}
async function drain() {
  if (draining) return; draining = true;
  while (outbox.length) {
    const j = outbox[0], { m } = j;
    try {
      if (j.blob && !j.media) j.media = (await api('POST', '/media?name=' + encodeURIComponent(m.file_name || ''), j.blob)).id;
      const r = await api('POST', `/chats/${m.chat_id}/messages`, { client_id: m.client_id, kind: m.kind, body: m.body, meta: m.meta, media_id: j.media, reply_to: m.reply?.id });
      outbox.shift(); incoming(r);
    } catch (e) {
      if (e.net) { setTimeout(drain, 4000); break; }
      outbox.shift(); m.pending = false; m.fail = true; failed.set(m.client_id, j); toast(e.message); if (S.cur === m.chat_id) drawMsgs();
    }
  }
  draining = false;
}
const failed = new Map();
function resend(m) {
  const j = failed.get(m.client_id), x = S.msgs.get(m.chat_id); if (!j) return;
  const d = sheet('Message nahi gaya', act('send', 'Dobara bhejein', () => { d.close(); failed.delete(m.client_id); m.fail = false; m.pending = true; outbox.push(j); drawMsgs(); drain(); }),
    act('trash', 'Hatayein', () => { d.close(); failed.delete(m.client_id); x.list = x.list.filter(y => y !== m); drawMsgs(); }, 'danger'));
}
addEventListener('beforeunload', e => { if (outbox.length) e.preventDefault(); });

async function shrink(file, max, square) {
  const img = await createImageBitmap(file, { imageOrientation: 'from-image' });
  const s = square ? Math.min(img.width, img.height) : 0, k = Math.min(1, max / Math.max(square ? s : img.width, square ? s : img.height));
  const w = Math.max(1, Math.round((s || img.width) * k)), t = Math.max(1, Math.round((s || img.height) * k)), cv = h('canvas', { width: w, height: t }), g = cv.getContext('2d');
  g.fillStyle = '#fff'; g.fillRect(0, 0, w, t);
  g.drawImage(img, s ? (img.width - s) / 2 : 0, s ? (img.height - s) / 2 : 0, s || img.width, s || img.height, 0, 0, w, t);
  const blob = await new Promise(r => cv.toBlob(r, 'image/jpeg', 0.82));
  if (!blob) throw new Error('Photo nahi khuli');
  return { blob, w, h: t };
}
async function sendFiles(files) {
  const cid = S.cur;
  for (const f of files.slice(0, 10)) {
    let p;
    if (/^image\/(jpeg|png|webp|heic|heif)$/.test(f.type)) {
      // Resize se photo ki location jaisi EXIF jaankari bhi hat jaati hai
      const x = await shrink(f, 1600).catch(() => null);
      if (x) p = { kind: 'image', blob: x.blob, meta: { w: x.w, h: x.h }, local: URL.createObjectURL(x.blob), file_name: 'photo.jpg' };
    }
    p ||= { kind: 'file', blob: f.type === 'image/gif' ? f : new Blob([f], { type: 'application/octet-stream' }), file_name: f.name, size: f.size };
    if (p.blob.size > 10485760) { toast(`${f.name} 10 MB se badi hai`); continue; }
    if (!p.blob.size) { toast(`${f.name} khaali hai`); continue; }
    if (S.cur !== cid) return toast('Chat badal gayi, baaki files nahi bheji');
    queue(p);
  }
}
let rec;
async function startRec() {
  if (!navigator.mediaDevices?.getUserMedia || !window.MediaRecorder) return toast('Is browser me recording nahi hoti');
  const cid = S.cur; let stream;
  try { stream = await navigator.mediaDevices.getUserMedia({ audio: true }); } catch { return toast('Mic ki permission dein, phir try karein'); }
  if (S.cur !== cid || rec) return stream.getTracks().forEach(t => t.stop());
  const type = ['audio/mp4;codecs=mp4a.40.2', 'audio/webm;codecs=opus', 'audio/mp4'].find(t => MediaRecorder.isTypeSupported(t));
  const r = new MediaRecorder(stream, { mimeType: type, audioBitsPerSecond: 32000 }), parts = [], t0 = Date.now(), old = [...ui.in.childNodes], time = h('span', {}, '0:00');
  r.ondataavailable = e => parts.push(e.data);
  const x = rec = { r, stream, keep: false, bar: ui.in, old, timer: setInterval(() => { const s = (Date.now() - t0) / 1000; time.textContent = dur(s); if (s >= 600) stopRec(true); }, 250) };
  r.onstop = () => {
    clearInterval(x.timer); stream.getTracks().forEach(t => t.stop()); x.bar.replaceChildren(...old); rec = null;
    const s = Math.round((Date.now() - t0) / 1000), blob = new Blob(parts, { type: r.mimeType.split(';')[0] });
    if (x.keep && s < 1) return toast('Recording bahut chhoti thi');
    if (x.keep) queue({ kind: 'audio', blob, meta: { dur: s }, local: URL.createObjectURL(blob), file_name: 'voice' });
  };
  ui.in.replaceChildren(ib('trash', 'Recording hatayein', () => stopRec(false)), h('div', { class: 'rec' }, h('i'), time, 'Recording…'), ib('send', 'Voice message bhejein', () => stopRec(true), 'send'));
  r.start();
}
function stopRec(keep) { if (rec?.r.state === 'recording') { rec.keep = keep; rec.r.stop(); } }

// ---------- live ----------
let backoff = 1000, alive;
const seen = () => { if (S.ws?.readyState === 1) S.ws.send(document.hidden ? 'hidden' : 'visible'); };
const ws = o => { if (S.ws?.readyState === 1) S.ws.send(JSON.stringify(o)); };
function connect() {
  if (!S.me || S.ws && S.ws.readyState < 2) return;
  const w = S.ws = new WebSocket(`${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/ws`);
  let heard = Date.now();
  w.onopen = async () => {
    backoff = 1000; clearInterval(alive); seen();
    alive = setInterval(() => { if (Date.now() - heard > 60000) w.close(); else w.send('ping'); }, 25000);
    try { await sync(); online(true); } catch { w.close(); }
    drain();
  };
  w.onmessage = e => { heard = Date.now(); handle(JSON.parse(e.data)); };
  w.onclose = e => {
    clearInterval(alive); if (S.ws === w) S.ws = null;
    if (e.code === 4401) { S.me = null; return location.reload(); }
    if (S.me) { online(false); setTimeout(connect, backoff); backoff = Math.min(backoff * 2, 20000); }
  };
}
function online(v) { S.live = v; ui.net.hidden = v; drawHead(); }
async function sync() {
  const rows = await api('GET', '/chats'), extra = S.chats.get(S.cur);
  S.chats = new Map(rows.map(c => [c.id, c]));
  if (extra && !S.chats.has(extra.id)) await refresh(extra.id).catch(e => { if (e.net) throw e; });
  for (const id of S.msgs.keys()) if (id !== S.cur && !S.msgs.get(id).list.some(m => m.pending || m.fail)) S.msgs.delete(id);
  if (S.cur && !S.chats.has(S.cur)) { location.hash = ''; return; }
  if (S.cur && S.msgs.has(S.cur)) { await loadLatest(S.cur); drawMsgs(); drawHead(); markRead(); }
  drawList();
}
async function refresh(id) { const c = await api('GET', '/chats/' + id); S.chats.set(id, c); return c; }
let syncT;
function softSync() {      // naam, member ya block badla
  clearTimeout(syncT);
  syncT = setTimeout(async () => {
    const before = S.chats.get(S.cur);
    try { await sync(); } catch { return; }
    const now = S.chats.get(S.cur);
    if (now && before && (now.blocked !== before.blocked || now.peer !== before.peer)) { S.drafts.set(S.cur, ui.ta?.value || ''); composer(now); }
  }, 150);
}
function handle(e) {
  const c = S.chats.get(e.chat);
  if (e.t === 'message') incoming(e.m);
  else if (e.t === 'update') update(e.m);
  else if (e.t === 'chat') softSync();
  else if (e.t === 'gone' || e.t === 'cleared') { S.chats.delete(e.chat); S.msgs.delete(e.chat); if (S.cur === e.chat) location.hash = ''; drawList(); if (e.t === 'cleared') softSync(); }
  else if (e.t === 'receipt' && c) {
    const p = c.members.find(m => m.id === e.user); if (!p) return;
    p.delivered_id = Math.max(p.delivered_id, e.delivered); p.read_id = Math.max(p.read_id, e.read);
    if (e.user === S.me.id && e.read >= (c.last?.id || 0)) c.unread = 0;
    if (S.cur === c.id) drawMsgs(); drawList();
  } else if (e.t === 'presence') {
    for (const x of S.chats.values()) if (x.peer === e.user) { x.online = e.online; x.last_seen = e.last_seen; }
    drawHead();
  } else if (e.t === 'typing' && c) {
    const k = c.id + ':' + e.user, stop = () => { clearTimeout(S.typing.get(k)?.timer); S.typing.delete(k); drawHead(); drawList(); };
    clearTimeout(S.typing.get(k)?.timer); S.typing.set(k, { chat: c.id, user: e.user, name: e.name, stop, timer: setTimeout(stop, 4500) }); drawHead(); drawList();
  }
}
async function incoming(m) {
  let c = S.chats.get(m.chat_id);
  const x = S.msgs.get(m.chat_id), known = x?.list.find(y => y.id === m.id);
  if (!known && x) {
    const i = m.client_id ? x.list.findIndex(y => y.client_id === m.client_id) : -1;
    if (i >= 0) { m.local = x.list[i].local; x.list.splice(i, 1); }
    let at = x.list.length; while (at && (x.list[at - 1].pending || x.list[at - 1].fail || x.list[at - 1].id > m.id)) at--;
    x.list.splice(at, 0, m);
  }
  const mine = m.sender_id === S.me.id;
  if (!mine) { S.typing.get(m.chat_id + ':' + m.sender_id)?.stop(); ws({ t: 'delivered', chat: m.chat_id, id: m.id }); }
  if (!c) { try { c = await refresh(m.chat_id); } catch { return; } }
  else if (!c.last || m.id > c.last.id) { c.last = m; if (!mine && m.kind !== 'system') c.unread++; }
  if (S.cur === c.id) { drawMsgs(mine); markRead(); }
  drawList();
  if (!mine && m.kind !== 'system' && !known && (document.hidden || S.cur !== c.id)) notify(m, c);
}
function update(m) {
  const x = S.msgs.get(m.chat_id), i = x ? x.list.findIndex(y => y.id === m.id) : -1, c = S.chats.get(m.chat_id);
  if (i >= 0) { m.local = m.deleted ? undefined : x.list[i].local; x.list[i] = m; }
  if (m.deleted && x) x.list.forEach((y, k) => { if (y.reply?.id === m.id) x.list[k] = { ...y, reply: { ...y.reply, deleted: true, body: '' } }; });
  if (c?.last?.id === m.id) c.last = m;
  if (S.cur === m.chat_id) drawMsgs(); drawList();
}
function markRead() {
  const c = S.chats.get(S.cur); if (!c || document.hidden || !c.last || !S.msgs.has(S.cur)) return;
  const me = c.members.find(m => m.id === S.me.id); if (!me || me.read_id >= c.last.id && !c.unread) return;
  if (S.ws?.readyState !== 1) return;
  ws({ t: 'read', chat: c.id, id: c.last.id }); me.read_id = c.last.id; c.unread = 0; drawList();
  navigator.serviceWorker?.getRegistration().then(r => r?.getNotifications?.({ tag: 'c' + c.id })).then(l => l?.forEach(n => n.close())).catch(() => {});
}
async function notify(m, c) {
  if (S.push || window.Notification?.permission !== 'granted' || !document.hidden) return;
  const r = await navigator.serviceWorker?.getRegistration(), f = face(c);
  r?.showNotification(f.name, { body: (c.kind === 'group' ? m.sender_name + ': ' : '') + gist(m), icon: '/icon-192.png', tag: 'c' + c.id, renotify: true, data: c.id });
}

// ---------- app band hone par notification ----------
const ios = /iPhone|iPad|iPod/.test(navigator.userAgent) || navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1;
const installed = navigator.standalone || matchMedia('(display-mode: standalone)').matches;
const canPush = 'PushManager' in window && 'Notification' in window;
const askable = () => ios && !installed && !canPush || canPush && Notification.permission === 'default';
async function subscribe() {
  const reg = await navigator.serviceWorker.ready, { key } = await api('GET', '/push');
  const raw = Uint8Array.from(atob(key.replace(/-/g, '+').replace(/_/g, '/')), x => x.charCodeAt(0));
  let s = await reg.pushManager.getSubscription();
  const old = s?.options.applicationServerKey;
  if (old && String(new Uint8Array(old)) !== String(raw)) { await s.unsubscribe(); s = null; }
  s ||= await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: raw });
  const { endpoint, keys } = s.toJSON();
  await api('PUT', '/push', { endpoint, p256dh: keys.p256dh.replace(/=+$/, ''), auth: keys.auth.replace(/=+$/, '') });
  S.push = true;
}
async function pushOn() {
  if (ios && !installed && !canPush) return sheet('iPhone par notification', h('p', {}, 'Pehle Nandi ko Home Screen par lagayein: Safari me Share dabayein, phir Add to Home Screen. Uske baad Nandi ko us icon se kholein aur notification chalu karein.'), h('p', { class: 'hint' }, 'iOS 16.4 ya usse naya chahiye.'));
  if (!canPush) return toast('Is browser me notification nahi chalte');
  const p = await Notification.requestPermission(); drawAsk();
  if (p !== 'granted') return toast('Permission nahi mili. Phone ya browser ki settings me Nandi ke notification allow karein.');
  try { await subscribe(); toast('Notification chalu. Ab app band hone par bhi aayenge.'); }
  catch (e) { toast(e.status || e.net ? e.message : 'Notification chalu nahi hue. Chrome ya Safari me try karein.'); }
}
function drawAsk() { ui.ask.hidden = !askable() || S.noAsk; }

// ---------- nayi chat, group, profile ----------
async function startWith(username) { const c = await api('POST', '/chats/direct', { username }); S.chats.set(c.id, c); go(c.id); }
function newChat() {
  const form = h('form', { onsubmit: tryDo(async e => { e.preventDefault(); await startWith(form.username.value.trim()); d.close(); }) },
    h('div', { class: 'pair' }, field('Dost ka poora username', 'username', { required: true, placeholder: '@ravi', autocapitalize: 'none', autocomplete: 'off', spellcheck: false }), h('button', { class: 'btn' }, 'Chat')));
  const d = sheet('Nayi chat', form, act('chat', 'Naya group banayein', () => { d.close(); newGroup(); }), act('fwd', 'Dost ko apna link bhejein', () => share()));
}
const contacts = () => [...S.chats.values()].filter(c => c.kind === 'direct' && c.peer && !c.blocked).map(other);
function newGroup() {
  const pick = new Map(), chips = h('div', { class: 'chips' }), people = h('div');
  const draw = () => {
    chips.replaceChildren(...[...pick.values()].map(p => h('button', { type: 'button', 'aria-label': p.name + ' ko hatayein', onclick: () => { pick.delete(p.username); draw(); } }, p.name + '  ✕')));
    people.replaceChildren(...contacts().filter(p => !pick.has(p.username)).map(p => h('button', { type: 'button', class: 'row', onclick: () => { pick.set(p.username, p); draw(); } }, avatar(p, 's'), h('b', { class: 'cut' }, p.name), h('span', { class: 'tag' }, 'Jodein'))));
  };
  const add = tryDo(async () => { const v = u.value.trim().replace(/^@/, '').toLowerCase(); if (!v) return; const p = await api('GET', '/users/' + encodeURIComponent(v)); if (p.id !== S.me.id) pick.set(p.username, p); u.value = ''; draw(); });
  const f = field('Username se jodein', 'guser', { autocapitalize: 'none', autocomplete: 'off', onkeydown: e => { if (e.key === 'Enter') { e.preventDefault(); add(); } } }), u = f.querySelector('input');
  const form = h('form', {
    onsubmit: tryDo(async e => { e.preventDefault(); if (u.value.trim()) await add(); if (!pick.size) return toast('Kam se kam ek dost jodein'); const c = await api('POST', '/groups', { title: form.title1.value, members: [...pick.keys()] }); S.chats.set(c.id, c); d.close(); go(c.id); }),
  }, field('Group ka naam', 'title1', { required: true, maxLength: 50 }), h('div', { class: 'pair' }, f, h('button', { type: 'button', class: 'btn plain', onclick: add }, 'Jodein')), chips, h('button', { class: 'btn' }, 'Group banayein'), people);
  const d = sheet('Naya group', form); draw();
}
async function share() {
  const url = `${location.origin}/u/${S.me.username}`, text = `Nandi par mujhse baat karein. Mera username: @${S.me.username}`;
  try { if (navigator.share) return await navigator.share({ title: 'Nandi', text, url }); await navigator.clipboard.writeText(text + '\n' + url); toast('Link copy ho gaya'); }
  catch (e) { if (e.name !== 'AbortError') sheet('Mera link', h('p', { style: { overflowWrap: 'anywhere' } }, url)); }
}
function photoBtn(label, save) {
  const f = h('input', { type: 'file', accept: 'image/*', hidden: true, onchange: tryDo(async () => { if (!f.files[0]) return; const x = await shrink(f.files[0], 400, true).catch(() => { throw new Error('Ye photo nahi khuli'); }); await save((await api('POST', '/media', x.blob)).id); }) });
  return [f, act('user', label, () => f.click())];
}
function profile() {
  const top = h('div', { class: 'center' }), draw = () => top.replaceChildren(avatar(S.me, 'xl'), h('p', { class: 'hint' }, '@' + S.me.username)); draw();
  const form = h('form', { onsubmit: tryDo(async e => { e.preventDefault(); S.me = await api('PATCH', '/me', { name: form.pname.value, about: form.about.value }); toast('Save ho gaya'); }) },
    field('Naam', 'pname', { value: S.me.name, required: true, maxLength: 50 }), field('About', 'about', { value: S.me.about, maxLength: 140 }), h('button', { class: 'btn' }, 'Save karein'));
  const d = sheet('Profile', top, form, h('div', { style: { height: '10px' } }), ...photoBtn('Photo badlein', async avatar => { S.me = await api('PATCH', '/me', { avatar }); draw(); }),
    act('fwd', 'Mera link bhejein', () => share()),
    !S.push && act('info', 'Notification chalu karein', () => { d.close(); pushOn(); }),
    act('back', 'Logout', tryDo(async () => { await api('POST', '/logout'); S.me = null; location.href = '/'; })),
    act('trash', 'Account delete karein', () => { d.close(); deleteMe(); }, 'danger'));
}
function deleteMe() {
  const form = h('form', { onsubmit: tryDo(async e => { e.preventDefault(); await api('DELETE', '/me', { password: form.dpw.value }); S.me = null; location.href = '/'; }) },
    h('p', {}, 'Aapka profile hamesha ke liye mit jayega. Bheje hue messages doston ki chat me “Deleted account” naam se rahenge.'), field('Password', 'dpw', { type: 'password', required: true, autocomplete: 'current-password' }), h('button', { class: 'btn' }, 'Hamesha ke liye delete karein'));
  sheet('Account delete karein', form);
}
function chatInfo(id) {
  const c = S.chats.get(id), f = face(c), g = c.kind === 'group', p = other(c);
  const close = fn => () => { d.close(); fn(); };
  const manage = m => { const x = sheet(m.name, h('p', { class: 'hint' }, '@' + m.username), act('chat', 'Message karein', tryDo(async () => { await startWith(m.username); x.close(); d.close(); })),
    c.is_admin && !m.is_admin && act('user', 'Admin banayein', tryDo(async () => { await api('PUT', `/chats/${id}/members/${m.id}/admin`); x.close(); d.close(); })),
    c.is_admin && act('trash', 'Group se hatayein', tryDo(async () => { await api('DELETE', `/chats/${id}/members/${m.id}`); x.close(); d.close(); }), 'danger')); };
  const edit = () => { const fm = h('form', { onsubmit: tryDo(async e => { e.preventDefault(); await api('PATCH', '/chats/' + id, { title: fm.gname.value }); x.close(); }) }, field('Group ka naam', 'gname', { value: c.title, required: true, maxLength: 50 }), h('button', { class: 'btn' }, 'Save karein')), x = sheet('Naam badlein', fm); };
  const addM = () => { const fm = h('form', { onsubmit: tryDo(async e => { e.preventDefault(); await api('POST', `/chats/${id}/members`, { username: fm.muser.value }); x.close(); }) }, field('Username', 'muser', { required: true, autocapitalize: 'none', autocomplete: 'off' }), h('button', { class: 'btn' }, 'Jodein')), x = sheet('Member jodein', fm); };
  const d = sheet(g ? 'Group' : 'Contact', h('div', { class: 'center' }, avatar(f, 'xl'), h('h3', {}, f.name), h('p', { class: 'hint' }, g ? `${c.members.length} members` : p ? '@' + p.username : ''), p?.about && h('p', {}, p.about)),
    g && c.is_admin && [act('copy', 'Naam badlein', close(edit)), ...photoBtn('Group photo badlein', async a => { await api('PATCH', '/chats/' + id, { avatar: a }); d.close(); }), act('chat', 'Member jodein', close(addM))].flat(),
    g && c.members.map(m => h('button', { class: 'row', disabled: m.id === S.me.id, onclick: () => manage(m) }, avatar(m, 's'), h('span', { class: 't' }, h('b', { class: 'cut' }, m.id === S.me.id ? 'Aap' : m.name)), m.is_admin && h('span', { class: 'tag' }, 'Admin'))),
    act('trash', 'Chat khaali karein', close(() => ask('Chat khaali karein?', 'Sirf aapki taraf se messages hatenge.', 'Khaali karein', () => api('DELETE', `/chats/${id}/messages`)))),
    p && act('close', c.blocked ? 'Unblock karein' : 'Block karein', tryDo(async () => { await api(c.blocked ? 'DELETE' : 'PUT', '/blocks/' + p.id); d.close(); }), 'danger'),
    g && act('back', 'Group chhodein', close(() => ask('Group chhodein?', 'Is group ke messages aapko nahi dikhenge.', 'Chhodein', () => api('DELETE', `/chats/${id}/members/${S.me.id}`))), 'danger'));
}

// ---------- shuruaat ----------
async function boot() {
  try { S.me = await api('GET', '/me'); }
  catch (e) {
    if (!e.net) return auth();
    return $('#app').replaceChildren(h('div', { class: 'splash' }, h('img', { src: '/logo.svg', alt: '' }), h('p', {}, 'Server tak nahi pahunch paaye.'), h('button', { class: 'btn', onclick: boot }, 'Dobara try karein')));
  }
  shell();
  const to = /^\/u\/([a-z0-9_.]{3,24})$/i.exec(location.pathname)?.[1];
  if (to) history.replaceState(null, '', '/');
  await tryDo(sync)();
  if (to && to.toLowerCase() !== S.me.username) await tryDo(startWith)(to);
  await route(); connect();
  if (canPush && Notification.permission === 'granted') subscribe().catch(() => {});
}
addEventListener('hashchange', () => { if (S.me) route(); });
document.addEventListener('visibilitychange', () => { seen(); if (S.me && !document.hidden) { connect(); markRead(); } });
addEventListener('online', () => { connect(); drain(); });
navigator.serviceWorker?.register('/sw.js').catch(() => {});
navigator.serviceWorker?.addEventListener('message', e => { if (e.data?.open) go(e.data.open); });
boot();

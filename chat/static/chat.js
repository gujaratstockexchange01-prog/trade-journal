const $ = id => document.getElementById(id);
const app = document.querySelector(".app"), box = $("text"), log = $("log"), err = $("ask").querySelector(".error");
let chatId = null, busy = false, view = 0;      // view: kaunsi chat khuli hai, taaki der se aaya jawab galat chat me na dikhe

async function api(path, method = "GET", body) {
  const r = await fetch(path, {method, body: body && JSON.stringify(body),
    headers: {"Content-Type": "application/json", "X-Chat": "1"}});
  if (r.status === 401) { location.assign("/login"); throw new Error("Login karein"); }
  if (!r.ok) {
    const d = (await r.json().catch(() => ({}))).detail;
    throw new Error(typeof d === "string" ? d : "Kuch gadbad ho gayi. Phir try karein.");
  }
  return r;
}
const say = e => e instanceof TypeError ? "Internet connection check karein." : e.message;

// ---------- markdown: sirf DOM nodes, kabhi innerHTML nahi. AI ka text HTML ban kar nahi chal sakta. ----------
const el = (tag, ...kids) => { const n = document.createElement(tag); n.append(...kids); return n; };

function inline(s) {
  const out = [], re = /`([^`]+)`|\*\*(.+?)\*\*|\[([^\]]+)\]\((https?:\/\/[^\s)]+)\)/g;
  let at = 0, m;
  while ((m = re.exec(s))) {
    out.push(s.slice(at, m.index)); at = re.lastIndex;
    if (m[1]) out.push(el("code", m[1]));
    else if (m[2]) out.push(el("strong", ...inline(m[2])));
    else { const a = el("a", m[3]); a.href = m[4]; a.target = "_blank"; a.rel = "noopener noreferrer"; out.push(a); }
  }
  return [...out, s.slice(at)];
}

function codeBlock(text) {
  const b = el("button", "Copy"); b.type = "button"; b.className = "link";
  b.onclick = async () => {
    try { await navigator.clipboard.writeText(text); b.textContent = "Copy ho gaya"; }
    catch { b.textContent = "Copy nahi hua"; }
    setTimeout(() => b.textContent = "Copy", 1500);
  };
  const d = el("div", b, el("pre", el("code", text))); d.className = "code";
  return d;
}

function markdown(src) {
  const out = document.createDocumentFragment(), lines = src.split("\n");
  let para = [], lists = [];                     // lists: [{indent, node}], andar wali list ke liye
  const flush = () => {
    if (para.length) out.append(el("p", ...para.flatMap((l, i) => i ? [el("br"), ...inline(l)] : inline(l))));
    para = [];
  };
  for (let i = 0; i < lines.length; i++) {
    const l = lines[i]; let m;
    if ((m = l.match(/^\s*(`{3,})/))) {
      flush(); lists = [];
      const code = [], pad = l.match(/^\s*/)[0].length;
      while (++i < lines.length && !lines[i].trim().startsWith(m[1]))
        code.push(lines[i].slice(Math.min(pad, lines[i].match(/^\s*/)[0].length)));
      out.append(codeBlock(code.join("\n")));
    } else if ((m = l.match(/^(#{1,6})\s+(.*)/))) {
      flush(); lists = []; out.append(el(m[1].length < 3 ? "h2" : "h3", ...inline(m[2])));
    } else if ((m = l.match(/^(\s*)([-*+]|\d+[.)])\s+(.*)/))) {
      flush();
      const indent = m[1].length;
      while (lists.length && lists.at(-1).indent > indent) lists.pop();
      if (!lists.length || lists.at(-1).indent < indent) {
        const node = el(/\d/.test(m[2]) ? "ol" : "ul");
        if (node.tagName === "OL") node.start = parseInt(m[2]);
        (lists.length ? lists.at(-1).node.lastChild : out).append(node);
        lists.push({indent, node});
      }
      lists.at(-1).node.append(el("li", ...inline(m[3])));
    } else if (/^\s*([-*_])(\s*\1){2,}\s*$/.test(l)) {
      flush(); lists = []; out.append(el("hr"));
    } else if (!l.trim()) flush();
    else if (lists.length && /^\s/.test(l)) lists.at(-1).node.lastChild.append(el("br"), ...inline(l.trim()));
    else { lists = []; para.push(l); }
  }
  flush();
  return out;
}

// ---------- chat ----------
function bubble(role, text) {
  const d = el("div"); d.className = "msg " + role;
  if (role === "user") d.textContent = text; else d.append(markdown(text));
  $("msgs").append(d);
  return d;
}
const atEnd = () => log.scrollHeight - log.scrollTop - log.clientHeight < 80;
const toEnd = () => log.scrollTop = log.scrollHeight;

function empty() {
  const d = el("div", el("h1", "Aaj kya karna hai?")); d.className = "empty";
  for (const t of ["Boss ko chhutti ke liye email likhna hai", "GST kya hota hai? Aasan bhasha me samjhao", "Mere 10 saal ke bachche ko fractions kaise sikhaun?"]) {
    const b = el("button", t); b.type = "button"; b.onclick = () => { box.value = t; grow(); box.focus(); }; d.append(b);
  }
  $("msgs").replaceChildren(d);
}

async function refresh() {
  const d = await (await api("/api/chats")).json();
  $("used").value = d.used; $("pct").textContent = d.used + "%";
  $("chats").replaceChildren(...d.chats.map(c => {
    const a = el("a", c.title); a.href = "/c/" + c.id;
    if (c.id === chatId) { a.setAttribute("aria-current", "page"); $("title").textContent = c.title; }
    a.onclick = e => { if (e.metaKey || e.ctrlKey) return; e.preventDefault(); go("/c/" + c.id); };
    const x = el("button", "×"); x.type = "button"; x.setAttribute("aria-label", "Delete: " + c.title);
    x.onclick = async () => {
      if (!confirm(`"${c.title}" delete karein? Ye wapas nahi aayegi.`)) return;
      try { await api("/api/chats/" + c.id, "DELETE"); if (c.id === chatId) go("/"); else await refresh(); }
      catch (e) { err.textContent = say(e); }
    };
    return el("div", a, x);
  }));
}

async function open_() {
  const mine = ++view;
  chatId = location.pathname.match(/^\/c\/([\w-]+)$/)?.[1] ?? null;
  err.textContent = ""; $("title").textContent = ""; side(false);
  try {
    if (!chatId) empty();
    else {
      $("msgs").replaceChildren();
      const ms = await (await api("/api/chats/" + chatId)).json();
      if (mine !== view) return;
      ms.forEach(m => bubble(m.role, m.content)); toEnd();
    }
    await refresh();
  } catch (e) { if (mine === view) err.textContent = say(e); }
}
function go(path) { history.pushState(null, "", path); open_(); }

function grow() { box.style.height = "auto"; box.style.height = Math.min(box.scrollHeight, 200) + "px"; }

async function send() {
  const text = box.value.trim();
  if (!text || busy) return;
  const mine = view;
  busy = true; $("send").disabled = true; err.textContent = "";
  $("msgs").querySelector(".empty")?.remove();
  const q = bubble("user", text), a = bubble("assistant", "");
  a.classList.add("wait"); a.textContent = "Soch raha hai…";
  box.value = ""; grow(); toEnd();
  let answer = "", end = null, frame = 0;
  const draw = () => { frame = 0; const stick = atEnd(); a.classList.remove("wait"); a.replaceChildren(markdown(answer)); if (stick) toEnd(); };
  try {
    const r = await api("/api/ask", "POST", {chat_id: chatId, text});
    const rd = r.body.pipeThrough(new TextDecoderStream()).getReader();
    let buf = "";
    for (;;) {
      const {value, done} = await rd.read();
      if (done) break;
      const parts = (buf + value).split("\n"); buf = parts.pop();
      for (const p of parts) {
        const m = JSON.parse(p);
        if (m.text) { answer += m.text; frame ||= requestAnimationFrame(draw); }
        if ("done" in m) end = m;
        if (m.error) throw new Error(m.error);
      }
    }
    if (!end) throw new Error("Connection toot gaya. Thodi der me page refresh karein, jawab wahan mil sakta hai.");
    cancelAnimationFrame(frame); draw();
    if (end.cut) { const n = el("p", "Jawab lamba tha, yahin ruk gaya. \"Aage likho\" bhejein."); n.className = "note"; a.append(n); }
    if (mine === view && end.done && !chatId) { chatId = end.done; history.replaceState(null, "", "/c/" + chatId); }
  } catch (e) {
    cancelAnimationFrame(frame);
    if (mine === view) { q.remove(); a.remove(); if (!box.value) { box.value = text; grow(); } err.textContent = say(e); if (!$("msgs").children.length) empty(); }
  }
  busy = false; $("send").disabled = false;
  refresh().catch(() => {});
}

function side(open) { app.classList.toggle("open", open); $("menu").setAttribute("aria-expanded", open); }
$("menu").onclick = () => side(!app.classList.contains("open"));
$("shade").onclick = () => side(false);
$("new").onclick = e => { if (e.metaKey || e.ctrlKey) return; e.preventDefault(); go("/"); box.focus(); };
$("ask").onsubmit = e => { e.preventDefault(); send(); };
box.oninput = grow;
// Phone par Enter nayi line deta hai, computer par bhejta hai. isComposing: Hindi keyboard ka shabd poora hone do.
box.onkeydown = e => {
  if (e.key === "Enter" && !e.shiftKey && !e.isComposing && matchMedia("(pointer: fine)").matches) { e.preventDefault(); send(); }
};
$("logout").onclick = async () => { try { await api("/logout", "POST"); location.assign("/login"); } catch (e) { err.textContent = say(e); } };
$("remove").onsubmit = async e => {
  e.preventDefault();
  try { await api("/me/delete", "POST", {password: e.target.password.value}); location.assign("/signup"); }
  catch (x) { e.target.querySelector(".error").textContent = say(x); }
};
addEventListener("popstate", open_);
open_();

const $ = (s, r = document) => r.querySelector(s), $$ = (s, r = document) => [...r.querySelectorAll(s)];

async function send(method, url, body, type = "application/json") {
  let r;
  try {
    r = await fetch(url, { method, headers: { "X-Journal": "1", "Content-Type": type }, body: type === "application/json" ? JSON.stringify(body ?? {}) : body });
  } catch { throw new Error("Server tak nahi pahunch paaye. Dobara try karein."); }
  const d = await r.json().catch(() => ({}));
  if (!r.ok) throw new Error(typeof d.detail === "string" ? d.detail : r.status === 422 ? "Kuch jaankari galat ya adhoori hai. Check karein." : "Kuch galat ho gaya. Dobara try karein.");
  return d;
}
async function busy(btn, errEl, fn) {
  if (errEl) errEl.textContent = "";
  if (btn) btn.disabled = true;
  try { await fn(); } catch (e) { if (errEl) errEl.textContent = e.message; else alert(e.message); }
  finally { if (btn) btn.disabled = false; }
}

$$("form[data-post]").forEach(f => f.addEventListener("submit", ev => {
  ev.preventDefault();
  const b = Object.fromEntries($$("input", f).map(i => [i.name, i.type === "checkbox" ? i.checked : i.value]));
  busy($("button", f), $(".error", f), async () => { await send(f.dataset.method || "POST", f.dataset.post, b); location.href = f.dataset.next; });
}));
$$("form[data-patch]").forEach(f => f.addEventListener("submit", ev => {
  ev.preventDefault();
  const fp = f.elements.final_price, was = fp && fp.defaultValue, ex = f.elements.excluded;
  const b = { tags: $$("[name=tags]:checked", f).map(i => i.value), note: f.elements.note.value, excluded: ex.checked, final_price: fp && fp.value.trim() ? fp.value.trim() : null };
  $(".saved", f).textContent = "";
  busy($("button", f), $(".error", f), async () => {
    await send("PATCH", f.dataset.patch, b);
    if (ex.checked !== ex.defaultChecked || (fp && fp.value !== was)) location.reload(); else $(".saved", f).textContent = "Save ho gaya";
  });
}));
$$("[data-delete]").forEach(b => b.addEventListener("click", () => {
  if (confirm(b.dataset.confirm)) busy(b, null, async () => { await send("DELETE", b.dataset.delete); location.reload(); });
}));
$$("[data-consent]").forEach(b => b.addEventListener("click", () => busy(b, null, async () => { await send("POST", "/me/consent", { granted: b.dataset.consent === "true" }); location.reload(); })));
$$("[data-logout]").forEach(b => b.addEventListener("click", () => busy(b, null, async () => { await send("POST", "/logout"); location.href = "/"; })));

const file = $("#file");
if (file) {
  const err = $("#import .error"), box = $("#preview");
  let bytes = null;                                   // filename server ko kabhi nahi jaata
  file.addEventListener("change", () => busy(file, err, async () => {
    box.hidden = true; bytes = null;
    if (!file.files[0]) return;
    const data = await file.files[0].arrayBuffer(), p = await send("POST", "/imports/preview", data, "text/csv");
    bytes = data;
    const day = d => d ? new Date(d + "T00:00").toLocaleDateString("en-IN", { day: "numeric", month: "short", year: "numeric" }) : "–";
    $("#counts").replaceChildren(...[["Date range", `${day(p.first)} se ${day(p.last)}`], ["Naye trades", p.added], ["Pehle se maujood", p.duplicate], ["Reject", p.rejected]]
      .flatMap(([k, v]) => { const a = document.createElement("dt"), b = document.createElement("dd"); a.textContent = k; b.textContent = v; return [a, b]; }));
    const ul = document.createElement("ul");
    p.rejects.forEach(r => { const li = document.createElement("li"); li.textContent = `Line ${r.line}: ${r.reason}`; ul.append(li); });
    $("#rejects").replaceChildren(...(p.rejects.length ? [ul] : []));
    $("#commit").disabled = !p.added; box.hidden = false;
  }));
  $("#commit").addEventListener("click", async () => {
    const b = $("#commit"); b.textContent = "Import ho raha hai…";
    await busy(b, err, async () => { await send("POST", "/imports", bytes, "text/csv"); location.href = "/"; });
    b.textContent = "Import karein";
  });
  const form = $("#openform"), body = $("tbody", form);
  const fill = (tr, d = {}) => {
    const input = (n, v, label) => { const i = document.createElement("input"); i.name = n; i.value = v || ""; i.required = true; i.setAttribute("aria-label", label); return i; };
    const select = (n, o, v, label) => { const s = document.createElement("select"); s.name = n; s.setAttribute("aria-label", label); o.forEach(x => s.add(new Option(x, x, false, x === v))); return s; };
    const x = document.createElement("button"); x.type = "button"; x.className = "link"; x.textContent = "Hatayein"; x.onclick = () => tr.remove();
    tr.replaceChildren(...[input("symbol", d.symbol, "Symbol"), select("exchange", ["NSE", "BSE", "NFO", "BFO", "MCX", "CDS"], d.exchange, "Exchange"), select("segment", ["EQ", "FO", "CDS", "COM"], d.segment, "Segment"), input("signed_qty", d.qty, "Quantity"), input("avg_price", d.price, "Average price"), x]
      .map(el => { const td = document.createElement("td"); td.append(el); return td; }));
  };
  $$("[data-row]", body).forEach(tr => fill(tr, tr.dataset));
  $("#addrow").onclick = () => { const tr = document.createElement("tr"); fill(tr); body.append(tr); $("input", tr).focus(); };
  form.addEventListener("submit", ev => {
    ev.preventDefault();
    const rows = $$("tr", body).map(tr => Object.fromEntries($$("input,select", tr).map(i => [i.name, i.value.trim()])));
    busy(ev.submitter, $(".error", form), async () => { await send("PUT", `/accounts/${form.dataset.account}/opening-positions`, rows); location.href = "/"; });
  });
}

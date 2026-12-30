document.querySelector("form").addEventListener("submit", async e => {
  e.preventDefault();
  const f = e.target, err = f.querySelector(".error"), btn = f.querySelector("button");
  const body = Object.fromEntries(new FormData(f));
  if (f.adult) body.adult = f.adult.checked;
  err.textContent = ""; btn.disabled = true;
  try {
    const r = await fetch(f.dataset.post, {method: "POST", body: JSON.stringify(body),
      headers: {"Content-Type": "application/json", "X-Chat": "1"}});
    if (r.ok) return location.assign("/");
    const d = (await r.json().catch(() => ({}))).detail;
    err.textContent = typeof d === "string" ? d : "Bhari hui jaankari check karein.";
  } catch { err.textContent = "Internet connection check karein."; }
  btn.disabled = false;
});

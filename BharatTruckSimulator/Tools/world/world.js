'use strict';
/**
 * The open world around the valley: road network, land, places, route finding. No drawing here.
 * BharatRoads is built first, because the valley opens its rim where these roads leave it; BharatWorld joins both.
 * Axes and offsets are those of terrain.js. The land is cut into the same 124 m squares as the valley.
 */
const WorldMath = (() => {
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v)), lerp = (a, b, t) => a + (b - a) * t, smooth = (a, b, x) => { const t = clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); };
  const hash = (i, j) => { const v = Math.sin(i * 127.1 + j * 311.7) * 43758.5453; return v - Math.floor(v); };
  const noise = (x, z) => { const i = Math.floor(x), j = Math.floor(z), a = x - i, b = z - j, u = a * a * (3 - 2 * a), v = b * b * (3 - 2 * b); return lerp(lerp(hash(i, j), hash(i + 1, j), u), lerp(hash(i, j + 1), hash(i + 1, j + 1), u), v); };
  return { clamp, lerp, smooth, hash, noise };
})();
const BharatRoads = (T, valley) => {
const { clamp, lerp, smooth, noise } = WorldMath, HALF = 2480, VALLEY = 620, STEP = 4;
// Where the new roads leave the valley's main road, as shares of its length.
const EXITS = { S: 0, E: .16, N: .615, W: .84 }, exit = k => { const p = valley.onRoad(EXITS[k] * valley.RL); return [p.x, p.y, p.z, k]; };
/** half: paved half width; w: how much a road decides the level where two meet; v: usual speed, m/s; lanes: offsets to the left. */
const CLASS = {
  nh: { half: 9.4, w: 60, v: 21, lanes: [3, 6.6], surf: 'road', n: 'NH-48' }, sh: { half: 5.2, w: 8, v: 14, lanes: [2.6], surf: 'road', n: 'State Highway' },
  gaon: { half: 4.4, w: 3, v: 11, lanes: [2.2], surf: 'road', n: 'Gaon ki sadak' }, kachcha: { half: 4.6, w: 1, v: 7, lanes: [2.2], surf: 'gravel', n: 'Khadan raasta' }
};
// Control points x, y, z; a fourth value names a junction.
const PLAN = [
  { id: 'nh48', cls: 'nh', n: 'NH-48', pts: [[-1560,5,-740,'J1'], [-1250,5,-960], [-800,5,-1080], [-350,4,-1090], [60,4,-1060,'J2'], [500,5,-1080], [950,7,-1000], [1400,9,-840], [1750,12,-500], [1900,14,-150], [1920,15,180,'J4']] },
  { id: 'ring', cls: 'sh', n: 'Sahyadri Ghat Road', pts: [[1920,15,180,'J4'], [1900,17,480], [1760,22,820], [1500,30,1150,'J5'], [1330,50,1380], [1050,74,1520], [800,92,1400], [640,108,1180], [420,126,1150], [330,140,1370], [480,149,1600], [300,152,1800], [40,138,1770], [10,129,1630], [-70,119,1520], [-200,109,1545], [-350,98,1500,'J6'], [-650,74,1620], [-950,52,1480], [-1200,34,1250], [-1500,20,980], [-1780,12,600], [-1840,8,250], [-1800,6,-60,'J8'], [-1760,5,-400], [-1560,5,-740,'J1']] },
  { id: 'dakshin', cls: 'sh', n: 'Dakshin Marg', pts: [exit('S'), [-20,1,-520], [40,2,-760], [60,4,-1060,'J2']] },
  { id: 'purab', cls: 'sh', n: 'Devgarh Road', pts: [exit('E'), [520,5,-300], [760,8,-250], [1040,11,-120,'K'], [1350,13,20], [1650,15,120], [1920,15,180,'J4']] },
  { id: 'uttar', cls: 'gaon', n: 'Pahadgaon Road', pts: [exit('N'), [-330,10,480], [-200,26,700], [-420,46,900], [-230,70,1130], [-350,98,1500,'J6']] },
  { id: 'paschim', cls: 'gaon', n: 'Sonpur Road', pts: [exit('W'), [-560,1,-240], [-850,2,-160], [-1200,4,-60], [-1500,5,-90], [-1800,6,-60,'J8']] },
  { id: 'khadan', cls: 'kachcha', n: 'Marble Khadan Road', pts: [[1040,11,-120,'K'], [1060,14,120], [980,20,380], [1090,26,620], [1250,29,860], [1500,30,1150,'J5']] }
];
const ROADS = PLAN.map(({ id, cls, n, pts }, k) => {
  const c = new T.CatmullRomCurve3(pts.map(p => new T.Vector3(p[0], p[1], p[2])), false, 'centripetal'); c.arcLengthDivisions = 3000;
  const len = c.getLength(), m = Math.round(len / STEP), st = len / m, p = c.getSpacedPoints(m), r = { id, cls, n, k, len, st, p, half: CLASS[cls].half };
  p.forEach((q, i) => { const a = p[Math.max(0, i - 1)], b = p[Math.min(m, i + 1)], l = Math.hypot(b.x - a.x, b.z - a.z); q.tx = (b.x - a.x) / l; q.tz = (b.z - a.z) / l; });
  /** Point at distance s; side > 0 is to the left of the direction of travel. */
  r.on = (s, side = 0) => { const f = clamp(s / st, 0, m - 1e-6), i = Math.floor(f), t = f - i, a = p[i], b = p[i + 1], tx = lerp(a.tx, b.tx, t), tz = lerp(a.tz, b.tz, t); return { x: lerp(a.x, b.x, t) + tz * side, y: lerp(a.y, b.y, t), z: lerp(a.z, b.z, t) - tx * side, tx, tz }; };
  r.find = (x, z) => { let best = 1e9, bi = 0; p.forEach((q, i) => { const d = (q.x - x) ** 2 + (q.z - z) ** 2; if (d < best) { best = d; bi = i; } }); return bi * st; };
  /** Half width at s: the highway narrows to two lanes at its ends. */
  r.width = s => cls === 'nh' ? lerp(CLASS.sh.half, r.half, smooth(8, 70, Math.min(s, len - s))) : r.half;
  r.stops = pts.filter(q => q[3]).map(q => ({ node: q[3], s: q === pts[0] ? 0 : q === pts[pts.length - 1] ? len : r.find(q[0], q[2]) })); return r;
});
const NODES = {}; for (const { pts } of PLAN) for (const q of pts) if (q[3]) NODES[q[3]] = { x: q[0], y: q[1], z: q[2] };
const road = Object.fromEntries(ROADS.map(r => [r.id, r]));

// Samples by 64 m cell
const CELL = 64, cells = new Map(), key = (x, z) => Math.floor(x / CELL) * 1024 + Math.floor(z / CELL);
for (const r of ROADS) r.p.forEach((q, i) => { const k = key(q.x, q.z); (cells.get(k) || cells.set(k, []).get(k)).push(r.k, i); });
/** Closest point of every road within `reach` (64 m at most): {r, s, d, y, side, w}. */
function near(x, z, reach = 60) {
  const out = []; for (let a = -1; a <= 1; a++) for (let b = -1; b <= 1; b++) { const l = cells.get(key(x + a * CELL, z + b * CELL)); if (l) for (let n = 0; n < l.length; n += 2) { const q = ROADS[l[n]].p[l[n + 1]], d = (q.x - x) ** 2 + (q.z - z) ** 2; let h = null; for (const o of out) if (o.k === l[n]) h = o; if (!h) out.push(h = { k: l[n], i: 0, q: 1e9 }); if (d < h.q) { h.q = d; h.i = l[n + 1]; } } }
  const hits = []; for (const h of out) {
    if (h.q > (reach + 4) ** 2) continue; const r = ROADS[h.k], q = r.p[h.i], past = h.i * r.st + (x - q.x) * q.tx + (z - q.z) * q.tz; let s = clamp(past, 0, r.len), c = r.on(s); for (let n = 0; n < 2; n++) { s = clamp(s + (x - c.x) * c.tx + (z - c.z) * c.tz, Math.max(0, (h.i - 1) * r.st), Math.min(r.len, (h.i + 1) * r.st)); c = r.on(s); } const dx = x - c.x, dz = z - c.z, d = Math.hypot(dx, dz);
    if (d <= reach) hits.push({ r, s, d, y: c.y, side: Math.sign(dx * c.tz - dz * c.tx) || 1, half: r.width(s), past: past < -.01 || past > r.len + .01 });
  } return hits;
}
/** Level of the paved surface at a point near one or more roads: on the bigger road its own level, the smaller one eases into it. */
function level(hits, valleyRoad) {
  let y = 0, w = 0, main = null; for (const h of hits) { const c = CLASS[h.r.cls], k = c.w * (h.past ? .01 : 1) / (Math.max(0, h.d - h.half) + .6) ** 2; y += h.y * k; w += k; if (!main || c.w > CLASS[main.r.cls].w) main = h; }
  y /= w; if (hits.length > 1) y = lerp(main.y, y, smooth(main.half, main.half + 22, main.d)); return valleyRoad && valleyRoad.d < 27 ? lerp(valleyRoad.y, y, smooth(5.2, 27, valleyRoad.d)) : y;
}
const closest = hits => { let b = null; for (const h of hits) if (!b || h.d - h.half < b.d - b.half) b = h; return b; };

// Distance to the closest road and the level of the roads around, tabulated: both change slowly.
const RC = 40, RN = HALF * 2 / RC, far = new Float32Array((RN + 1) ** 2), region = new Float32Array((RN + 1) ** 2);
{
  const l = []; for (const r of ROADS) for (let i = 0; i < r.p.length; i += 5) l.push(r.p[i].x, r.p[i].y, r.p[i].z); for (let i = 0; i < 40; i++) { const p = valley.onRoad(i / 40 * valley.RL); l.push(p.x, p.y, p.z); }
  for (let k = 0, o = 0; k <= RN; k++) for (let j = 0; j <= RN; j++, o++) { const x = -HALF + j * RC, z = -HALF + k * RC; let a = 0, w = 0, m = 1e9; for (let i = 0; i < l.length; i += 3) { const d = (l[i] - x) ** 2 + (l[i + 2] - z) ** 2, q = 1 / ((d + 900) * (d + 900)); if (d < m) m = d; a += l[i + 1] * q; w += q; } far[o] = Math.sqrt(m); region[o] = a / w; }
}
const table = (t, x, z) => { const u = clamp((x + HALF) / RC, 0, RN - 1e-6), v = clamp((z + HALF) / RC, 0, RN - 1e-6), j = Math.floor(u), k = Math.floor(v), a = smooth(0, 1, u - j), b = smooth(0, 1, v - k), i = k * (RN + 1) + j; return lerp(lerp(t[i], t[i + 1], a), lerp(t[i + RN + 1], t[i + RN + 2], a), b); };
/** 0 on the plains, 1 in the Sahyadri range in the north. */
const range = (x, z) => smooth(700, 1350, z + 140 * Math.sin(x * .0021)) * smooth(-1750, -1050, x) * (1 - smooth(1500, 2100, x));
/** Dry country in the east. */
const dry = (x, z) => smooth(500, 1500, x + 200 * Math.sin(z * .003));
const FLATS = []; // {r, s, len, w}: stretches of level ground beside a road for villages and yards
/** Settlements: name, road, distance along it, half length, town? */
const SETTLE = [['Sonpur', 'paschim', -1200, -60, 170, 0], ['Sonpur Chowk', 'ring', -1800, -60, 100, 0], ['Kheda', 'purab', 760, -250, 150, 0], ['Pahadgaon', 'ring', -480, 1560, 170, 0], ['Rampur', 'ring', -1500, 980, 120, 0], ['Devgarh', 'purab', 1700, 134, 190, 1], ['Devgarh', 'ring', 1910, 380, 190, 1], ['Devgarh', 'nh48', 1905, -90, 120, 1], ['Ghatpur', 'ring', 1500, 1150, 110, 0], ['Nayagaon', 'dakshin', 30, -860, 90, 0]].map(([n, r, x, z, len, town]) => [n, r, road[r].find(x, z), len, town]);
/** Service places: kind, name, road, distance along it, side. */
const STATIONS = [['fuel', 'Bharat Fuel, NH-48', 'nh48', -350, -1090, 1], ['fuel', 'Devgarh Petrol Pump', 'ring', 1815, 715, 1], ['fuel', 'Kisan Diesel, Sonpur', 'ring', -1842, 230, 1], ['fuel', 'Dakshin Fuel', 'dakshin', -20, -560, 1], ['shop', 'Ustad Workshop, NH-48', 'nh48', 500, -1080, -1], ['shop', 'Pahadgaon Workshop', 'ring', -640, 1618, 1], ['shop', 'Sonpur Workshop', 'paschim', -1090, -88, -1], ['garage', 'Bharat Garage, Dakshin', 'dakshin', 20, -700, -1], ['garage', 'Devgarh Garage', 'purab', 1520, 86, 1]].map(([k, n, r, x, z, side]) => [k, n, r, road[r].find(x, z), side]);
for (const [, r, s, len] of SETTLE) FLATS.push({ r: road[r], s, len: len + 10, w: road[r].half + 36 }); for (const [, , r, s] of STATIONS) FLATS.push({ r: road[r], s, len: 24, w: road[r].half + 34 });
/** Land of the open world, without the valley. */
const outer = (x, z) => { const hits = near(x, z); return shape(x, z, bare(x, z), hits); };
function bare(x, z) {
  const d = table(far, x, z), m = range(x, z), edge = smooth(2080, 2440, Math.max(Math.abs(x), Math.abs(z)));
  const hill = (noise(x * .0065, z * .0065) - .32) * lerp(16, 120, m) + (noise(x * .021 + 7, z * .021) - .5) * lerp(4, 26, m);
  return table(region, x, z) + hill * smooth(20, lerp(240, 170, m), d) + edge * (70 + 50 * noise(x * .01, z * .01));
}
/** Levels the ground beside the roads. */
function shape(x, z, y, hits, main) {
  if (!hits.length) return y; const n = closest(hits); let flat = n.half + 8, wide = 34; for (const f of FLATS) for (const h of hits) if (h.r === f.r) { const k = 1 - smooth(f.len, f.len + 45, Math.abs(h.s - f.s)); flat = Math.max(flat, lerp(flat, f.w, k)); }
  const k = 1 - smooth(flat, Math.max(flat + 12, Math.min(60, flat + wide)), n.d); if (k <= 0) return y;
  return lerp(y, level(hits, main) - .3 * (1 - smooth(n.half, n.half + 5, n.d)), k); // a little lower under the paving itself
}
/** The valley's own land, opened where a road leaves and passing into the open world at its rim. */
function join(x, z, y, main) {
  const e = Math.max(Math.abs(x), Math.abs(z)), hits = near(x, z), k = smooth(440, 606, e); if (k > 0) y = lerp(y, bare(x, z), k); if (!hits.length) return y;
  return lerp(y, shape(x, z, y, hits, main), smooth(7, 18, main.d));
}
return { HALF, VALLEY, CLASS, ROADS, SETTLE, STATIONS, NODES, EXITS, road, near, level, closest, outer, join, FLATS, range, dry, far: (x, z) => table(far, x, z) };
};

const BharatWorld = (T, P, LAND) => {
const { clamp, lerp, smooth, hash, noise } = WorldMath, NET = LAND.net, { HALF, VALLEY, CLASS, ROADS, NODES, near, level, closest } = NET, C = LAND.grid.C, DROP = LAND.grid.DROP, CS = 15, TILE = C * CS, TILES = 40;
const inside = (x, z) => Math.abs(x) < VALLEY && Math.abs(z) < VALLEY, tileOf = v => clamp(Math.floor((v + HALF) / TILE), 0, TILES - 1);
const height = (x, z) => inside(x, z) ? LAND.height(x, z) : NET.outer(x, z);

// ---------- land squares: made when needed, forgotten when far away ----------
const heights = new Map(), W = CS + 1, KEEP = 220;
/** Corner heights of one square (16 x 16). */
function square(tx, tz) {
  const k = tz * TILES + tx; let h = heights.get(k); if (h) return h;
  h = new Float32Array(W * W); const x0 = -HALF + tx * TILE, z0 = -HALF + tz * TILE; for (let b = 0, i = 0; b < W; b++) for (let a = 0; a < W; a++) h[i++] = NET.outer(x0 + a * C, z0 + b * C) - DROP;
  if (heights.size >= KEEP) heights.delete(heights.keys().next().value); heights.set(k, h); return h;
}
/** Height of the drawn ground, without paving. */
function land(x, z, out) {
  if (inside(x, z)) return LAND.land(x, z, out); if (out) out.surf = 'dirt'; const u = clamp((x + HALF) / C, 0, TILES * CS - 1e-4), v = clamp((z + HALF) / C, 0, TILES * CS - 1e-4), tx = Math.floor(u / CS), tz = Math.floor(v / CS), h = square(tx, tz), a0 = u - tx * CS, b0 = v - tz * CS, j = Math.floor(a0), k = Math.floor(b0), a = a0 - j, b = b0 - k, i = k * W + j;
  return a + b < 1 ? h[i] + a * (h[i + 1] - h[i]) + b * (h[i + W] - h[i]) : h[i + W + 1] + (1 - a) * (h[i + W] - h[i + W + 1]) + (1 - b) * (h[i + 1] - h[i + W + 1]);
}
const SHOULDER = 5;
/** Lays the paving and its shoulders over ground height y. Sets out.surf name through `set`. */
function pave(x, z, y, hits, set, main) {
  const n = closest(hits), e = n.d - n.half; if (e >= SHOULDER) return y; const top = level(hits, main) + .05 * (1 - smooth(0, 1.4, e));
  if (e < .4 && set) set(n.r.cls === 'nh' && n.d < median(n.r, n.s) ? 'dirt' : CLASS[n.r.cls].surf); return lerp(top, y, smooth(1.4, SHOULDER, e));
}
/** Half width of the planted strip in the middle of the highway; open at junctions. */
function median(r, s) { if (r.cls !== 'nh') return 0; let g = Math.min(s, r.len - s) - 60; for (const q of r.stops) g = Math.min(g, Math.abs(s - q.s) - 26); return .9 * smooth(0, 14, g); }
/** Height of ground and paving without small bumps, for drawing and for building on. */
function surface(x, z) { const main = inside(x, z), hits = near(x, z, 34), y = land(x, z); if (!hits.length) return y; const m = main ? LAND.roadAt(x, z) : null, top = pave(x, z, y, hits, null, m); return m && m.d < 6.8 ? lerp(m.y + .05, top, smooth(5.2, 6.8, m.d)) : top; }
/** Height and surface under a tyre, anywhere. */
function groundY(x, z, out) {
  const main = inside(x, z), y = main ? LAND.groundY(x, z, out) : land(x, z), hits = near(x, z, 34); let id = main ? null : 'dirt', o = y;
  if (hits.length) { const m = main ? LAND.roadAt(x, z) : null, q = m ? m.d : 99; if (q > 5.2) o = lerp(y, pave(x, z, y, hits, s => id = s, m), smooth(5.2, 6.8, q)); }
  if (!main && P.SURFACES[id].rough) o += P.roughness(x, z) * P.SURFACES[id].rough; if (out) { if (id) { out.surf = P.SURFACES[id]; out.wet = 0; } } return o;
}
function field(x, z) {
  const out = { y: 0, n: null, surf: null, wet: 0 }, e = .12; out.y = groundY(x, z, out); const a = (groundY(x + e, z) - groundY(x - e, z)) / (2 * e), b = (groundY(x, z + e) - groundY(x, z - e)) / (2 * e), l = Math.hypot(a, 1, b); out.n = [-a / l, 1 / l, -b / l]; return out;
}

// ---------- route finding ----------
const loop = { id: 'valley', cls: 'sh', n: 'Ghaati ki sadak', len: LAND.RL, half: 5.2, on: LAND.onRoad, closed: true }, track = { id: 'trail', cls: 'trail', n: 'Kachcha raasta', len: LAND.TL, half: 4.4, on: LAND.onTrail };
const LINES = [...ROADS, loop, track], line = Object.fromEntries(LINES.map(r => [r.id, r])), EDGES = [], LINKS = {};
const speed = r => r.cls === 'trail' ? 4.5 : CLASS[r.cls].v;
{
  const add = (r, a, b, s0, s1) => { const e = { i: EDGES.length, r, a, b, s0, s1, len: s1 - s0, time: (s1 - s0) / speed(r) }; EDGES.push(e); (LINKS[a] ??= []).push(e); (LINKS[b] ??= []).push(e); };
  for (const r of ROADS) for (let i = 1; i < r.stops.length; i++) add(r, r.stops[i - 1].node, r.stops[i].node, r.stops[i - 1].s, r.stops[i].s);
  const on = [...Object.entries(NET.EXITS).map(([k, t]) => [k, t * LAND.RL]), ['A', LAND.joinA], ['B', LAND.joinB]].sort((a, b) => a[1] - b[1]); on.forEach(([k, s], i) => { const n = on[(i + 1) % on.length]; add(loop, k, n[0], s, i + 1 < on.length ? n[1] : s + LAND.RL - s + n[1]); });
  add(track, 'A', 'B', 0, LAND.TL); for (const k of ['A', 'B']) { const p = LAND.onRoad(k === 'A' ? LAND.joinA : LAND.joinB); NODES[k] = { x: p.x, y: p.y, z: p.z }; }
}
/** The road a point belongs to: {e: edge, s: along its line, d}. */
function locate(x, z) {
  let best = null; const take = (r, s, d) => { if (!best || d < best.d) best = { r, s, d }; };
  if (Math.abs(x) < 700 && Math.abs(z) < 700) { const n = LAND.nearest(x, z), t = LAND.nearTrail(x, z); take(loop, n.s, n.d); if (t.d < best.d) take(track, t.s, t.d); }
  const hits = near(x, z, 60); for (const h of hits) take(h.r, h.s, h.d); if (!best || (!hits.length && best.d > 60)) for (const r of ROADS) { const s = r.find(x, z), p = r.on(s); take(r, s, Math.hypot(p.x - x, p.z - z)); }
  for (const e of EDGES) if (e.r === best.r) { const s = e.r.closed && best.s < e.s0 ? best.s + e.r.len : best.s; if (s >= e.s0 - .01 && s <= e.s1 + .01) return { e, s, d: best.d }; }
  return null;
}
/** Quickest way between two located points: {legs: [{e, from, to}], len, time}. */
function route(a, b) {
  const best = {}, done = new Set(), v = e => speed(e.r); let direct = null; if (a.e === b.e) direct = { legs: [{ e: a.e, from: a.s, to: b.s }], len: Math.abs(a.s - b.s), time: Math.abs(a.s - b.s) / v(a.e) };
  const reach = (n, t, from, leg) => { if (!best[n] || t < best[n].t) best[n] = { t, from, leg }; }; reach(a.e.a, (a.s - a.e.s0) / v(a.e), null, { e: a.e, from: a.s, to: a.e.s0 }); reach(a.e.b, (a.e.s1 - a.s) / v(a.e), null, { e: a.e, from: a.s, to: a.e.s1 });
  for (;;) { let n = null; for (const k in best) if (!done.has(k) && (n === null || best[k].t < best[n].t)) n = k; if (n === null) break; done.add(n); for (const e of LINKS[n]) { if (e === a.e) continue; const fwd = e.a === n; reach(fwd ? e.b : e.a, best[n].t + e.time, n, { e, from: fwd ? e.s0 : e.s1, to: fwd ? e.s1 : e.s0 }); } }
  const ends = [[b.e.a, b.e.s0], [b.e.b, b.e.s1]].filter(([n]) => best[n]).map(([n, s]) => ({ n, s, t: best[n].t + Math.abs(b.s - s) / v(b.e) })).sort((p, q) => p.t - q.t)[0]; if (direct && (!ends || direct.time <= ends.t)) return direct;
  const legs = [{ e: b.e, from: ends.s, to: b.s }]; for (let n = ends.n; n; n = best[n].from) legs.unshift(best[n].leg); return { legs, len: legs.reduce((s, l) => s + Math.abs(l.to - l.from), 0), time: ends.t };
}
/** The route as points every `step` metres, `side` metres to the left of the direction of travel. */
function trace(r, side = 0, step = 6) { const o = []; for (const l of r.legs) { const d = Math.sign(l.to - l.from) || 1, n = Math.abs(l.to - l.from); for (let q = 0; q < n; q += step) { const p = l.e.r.on(l.from + d * q, side * d); o.push({ x: p.x, y: p.y, z: p.z, tx: p.tx * d, tz: p.tz * d, r: l.e.r, s: l.from + d * q }); } } return o; }
/** Turns along a route: [{at: metres from its start, turn: 'left' | 'right' | 'ahead', r: road ahead}]. */
function turns(r) {
  const o = []; let at = 0; r.legs.forEach((l, i) => { const n = Math.abs(l.to - l.from); if (i) { const k = r.legs[i - 1], d0 = Math.sign(k.to - k.from) || 1, d1 = Math.sign(l.to - l.from) || 1, p = k.e.r.on(k.to - d0 * Math.min(18, Math.abs(k.to - k.from))), q = l.e.r.on(l.from + d1 * Math.min(18, n)), cross = p.tz * d0 * q.tx * d1 - p.tx * d0 * q.tz * d1, dot = p.tx * q.tx * d0 * d1 + p.tz * q.tz * d0 * d1, ang = Math.atan2(cross, dot); if (l.e.r !== k.e.r || Math.abs(ang) > .6) o.push({ at, turn: ang > .5 ? 'left' : ang < -.5 ? 'right' : 'ahead', r: l.e.r }); } at += n; }); return o;
}

// ---------- places ----------
/** Everything built beside the roads: t type, position, heading, v variant, r radius of the obstacle. Sorted into squares. */
const PROPS = new Map(), PLACES = [], placed = [];
const put = (t, x, z, h, v = 0, r = 0) => { const k = tileOf(z) * TILES + tileOf(x), o = { t, x, z, h, v, r }; (PROPS.get(k) || PROPS.set(k, []).get(k)).push(o); return o; };
const clear = (x, z, r, own) => { for (const h of near(x, z, 60)) if (h.d < h.half + r + 1.5) return false; if (inside(x, z) && (LAND.nearest(x, z).d < r + 9 || LAND.offTrail(x, z) < r + 9 || LAND.testGap(x, z) < r + 6)) return false; for (const p of placed) if (Math.hypot(p.x - x, p.z - z) < p.r + r) return false; for (const s of Object.values(LAND.SITES)) if (s !== own && Math.hypot(s.x - x, s.z - z) < 28 + r) return false; return true; };
/** Puts a thing beside a road, facing it. */
function beside(r, s, side, off, t, v, rad, turn = 0) { const p = r.on(s, side * (r.width(s) + off)); if (!clear(p.x, p.z, rad)) return null; placed.push({ x: p.x, z: p.z, r: rad }); return put(t, p.x, p.z, Math.atan2(p.tx, p.tz) - side * Math.PI / 2 + turn, v, rad); }
const place = (kind, n, r, s, side, off) => { const p = r.on(s, side * (r.width(s) + off)), q = { kind, n, r, s, side, x: p.x, z: p.z, y: r.on(s).y, stop: r.on(s, side * (r.width(s) + off)) }; PLACES.push(q); return q; };
for (const [id, s] of Object.entries(LAND.SITES)) PLACES.push({ kind: s.load ? 'load' : 'site', n: s.n, id, x: s.x, z: s.z, y: s.y });
{
  let q = 3; const rnd = () => (q = (q * 16807) % 2147483647) / 2147483647, pick = l => l[Math.floor(rnd() * l.length)], R = NET.road, at = (r, x, z) => R[r].find(x, z);
  // Service places first, so that houses are laid around them. The truck stops at the place itself.
  const TYPE = { fuel: ['pump', 14, 6], shop: ['workshop', 14, 6], garage: ['garage', 16, 7.5] };
  for (const [kind, n, id, s, side] of NET.STATIONS) { const [t, off, rad] = TYPE[kind], p = place(kind, n, R[id], s, side, off - 7); placed.push({ x: p.x, z: p.z, r: 6 }); if (!beside(R[id], s, side, off + 7, t, 0, rad)) throw new Error('no room for ' + n); }
  for (const [r, x, z, side, v] of [['nh48', -900, -1066, -1, 0], ['nh48', 720, -1052, 1, 1], ['ring', 1330, 1385, 1, 2], ['ring', -1300, 1160, -1, 3], ['purab', 560, -296, -1, 0]]) { const s = at(r, x, z); if (beside(R[r], s, side, 15, 'dhaba', v, 6)) for (const d of [-9, 9]) beside(R[r], s + d, side, 7, 'cot', 0, 1.4); }
  beside(R.ring, at('ring', 300, 1800), 1, 9, 'view', 0, 3); { const s = at('nh48', 1120, -950), p = R.nh48.on(s); put('toll', p.x, p.z, Math.atan2(p.tx, p.tz), 0, 0); PLACES.push({ kind: 'view', n: 'Toll Naka', r: R.nh48, s, x: p.x, z: p.z, y: p.y }); for (const u of [-10.6, 0, 10.6]) { const c = R.nh48.on(s, u); put('none', c.x, c.z, 0, 0, .9); } }
  PLACES.push({ kind: 'view', n: 'Sahyadri Point', r: R.ring, s: at('ring', 300, 1800), x: 300, z: 1800, y: 156 });
  // Villages and the town: rows along the road, denser and taller in town.
  const seen = {}; for (const [n, r, c, len, town] of NET.SETTLE) {
    const w = R[r]; if (!seen[n]) { seen[n] = 1; PLACES.push({ kind: town ? 'town' : 'village', n, quiet: n === 'Sonpur Chowk', r: w, s: c, x: w.on(c).x, z: w.on(c).z, y: w.on(c).y }); }
    if (!town) { beside(w, c + 30, 1, 14, 'temple', 0, 5); beside(w, c - 46, -1, 18, 'tank', 0, 3); beside(w, c + 62, -1, 16, 'school', 0, 7.5); } else { beside(w, c + 40, 1, 14, 'temple', 1, 5); beside(w, c - 60, 1, 24, 'tank', 0, 3); }
    beside(w, c - 14, 1, 3.4, 'busstop', 0, 2);
    for (const side of [-1, 1]) for (let s = c - len; s < c + len;) {
      const k = rnd(), big = town && k < .45; let g = 10.5; if (big) g = 14; if (k < .9) beside(w, s, side, (big ? 11 : 7.5) + rnd() * 3, big ? 'flat' : k < (town ? .85 : .3) ? 'shops' : 'house', Math.floor(rnd() * 20), big ? 6.4 : 4.6, (rnd() - .5) * .06); s += g + rnd() * 4;
    }
    for (const side of [-1, 1]) for (let s = c - len; s < c + len; s += 17 + rnd() * 6) if (rnd() < .75) beside(w, s, side, 24 + rnd() * 9, town && rnd() < .5 ? 'flat' : rnd() < .4 ? 'hut' : 'house', Math.floor(rnd() * 20), 5.6, rnd() * 6);
    for (let s = c - len; s < c + len; s += 11) { const side = rnd() < .5 ? -1 : 1, k = rnd(); if (k < .3) beside(w, s, side, 2.4 + rnd() * 2, 'people', Math.floor(rnd() * 20), .5, rnd() * 6); else if (k < .42) beside(w, s, side, 3 + rnd() * 2, 'cow', Math.floor(rnd() * 4), 1.1, rnd() * 6); else if (k < .55) beside(w, s, side, 3.2, 'tapri', Math.floor(rnd() * 5), 1.6); else if (k < .66) beside(w, s, side, 3, 'parked', Math.floor(rnd() * 4), 1.1, Math.PI / 2); }
    for (const [d, side] of [[-len - 26, 1], [len + 26, -1]]) sign(w, c + d, side, 'name', n);
  }
  function sign(r, s, side, t, v) { if (s < 12 || s > r.len - 12) return; const p = r.on(s, side * (r.width(s) + 2.6)); if (!clear(p.x, p.z, .4) || PLACES.some(q => q.stop && Math.hypot(q.x - p.x, q.z - p.z) < 24)) return; placed.push({ x: p.x, z: p.z, r: 1 }); put(t, p.x, p.z, Math.atan2(p.tx * side, p.tz * side) + Math.PI, v, .4); } // faces drivers on that side
  // Works beside the yards
  for (const [id, s] of Object.entries(LAND.SITES)) if (s.net) { const r = R[s.net], out = Math.atan2(s.tz * s.side, -s.tx * s.side), far = (d, off) => [s.x + Math.sin(out) * d + Math.cos(out) * off, s.z + Math.cos(out) * d - Math.sin(out) * off]; if (id === 'flyover') { for (let i = -2; i <= 2; i++) { const [x, z] = far(27, i * 16); put('pier', x, z, out + Math.PI / 2, i === 2 ? 1 : 0, 1.6); } } if (id === 'tower') { const [x, z] = far(30, -6), [u, w] = far(27, 12); put('frame', x, z, out, 0, 8); put('crane', u, w, out, 0, 1.6); } if (id === 'bhatta') { const [x, z] = far(30, 4); put('kiln', x, z, out, 0, 7); } if (id === 'school') { const [x, z] = far(30, 2); put('frame', x, z, out, 1, 8); } if (id === 'marble') for (let i = 0; i < 9; i++) { const [x, z] = far(25 + (i % 3) * 5, (i - 4) * 5.5); put('block', x, z, i * .7, i, 1.9); } }
  // Direction boards before junctions, warning and speed signs, milestones, poles and roadside trees
  const TO = { J1: ['SONPUR', 'NH-48'], J2: ['GHAATI', 'NH-48'], J4: ['DEVGARH', 'GHAT'], J5: ['KHADAN', 'GHAT'], J6: ['PAHADGAON', 'GHAATI'], J8: ['SONPUR', 'GHAATI'], K: ['KHADAN', 'DEVGARH'] };
  for (const r of ROADS) {
    for (const { node, s } of r.stops) for (const d of [-1, 1]) if (TO[node]) sign(r, s + d * 70, -d, 'board', TO[node]);
    for (let s = 90; s < r.len - 60; s += 40) { const a = r.on(s - 26), b = r.on(s + 26), bend = Math.atan2(a.tz * b.tx - a.tx * b.tz, a.tx * b.tx + a.tz * b.tz), g = (b.y - a.y) / 52; if (Math.abs(bend) > .62) { sign(r, s - 34, 1, 'warn', bend > 0 ? 'left' : 'right'); sign(r, s + 34, -1, 'warn', bend > 0 ? 'right' : 'left'); s += 60; } else if (Math.abs(g) > .062 && hash(s, r.k) < .25) { sign(r, s, 1, 'warn', 'steep'); s += 60; } }
    for (let s = 140; s < r.len; s += 520) { sign(r, s, 1, 'speed', r.cls === 'nh' ? 80 : r.cls === 'sh' ? 50 : 40); sign(r, s + 260, -1, 'speed', r.cls === 'nh' ? 80 : r.cls === 'sh' ? 50 : 40); }
    for (let s = 60; s < r.len; s += 200) sign(r, s, -1, 'stone', 0);
    if (r.cls !== 'kachcha') for (let s = 20; s < r.len - 10; s += 46) { const p = r.on(s, -(r.width(s) + 5.4)); if (clear(p.x, p.z, .4) && !PLACES.some(q => q.stop && Math.hypot(q.x - p.x, q.z - p.z) < 27)) put('pole', p.x, p.z, Math.atan2(p.tx, p.tz), 0, .35); }
    if (r.cls === 'nh') for (const t of [.12, .42, .63, .86]) { const s = t * r.len; beside(r, s, 1, 15, 'hoarding', Math.round(t * 100), 2); }
  }
}
const nearPlace = (x, z, kind, d) => { let b = null; for (const p of PLACES) if (p.kind === kind) { const q = Math.hypot(p.x - x, p.z - z); if (q < d) { d = q; b = p; } } return b; };
/** Trees, bushes and stones of one square: [kind, x, z, size]. Always the same for the same square. */
const PLANTS = ['neem', 'palm', 'bush', 'babul', 'pine', 'stone', 'hay'];
function plants(tx, tz) {
  const o = [], x0 = -HALF + tx * TILE, z0 = -HALF + tz * TILE, near3 = []; if (inside(x0 + 1, z0 + 1)) return o; for (let a = -1; a <= 1; a++) for (let b = -1; b <= 1; b++) near3.push(...(PROPS.get((tz + a) * TILES + tx + b) || []));
  for (let i = 0; i < 40; i++) {
    const x = x0 + (i % 6 + hash(i + tx * 57, tz)) * TILE / 6, z = z0 + (Math.floor(i / 6) + hash(i, tx + tz * 91)) * TILE / 7, m = NET.range(x, z), dr = NET.dry(x, z), k = hash(x, z), g = NET.far(x, z), lush = m > .3 ? .8 : g < 40 ? .8 : lerp(.36, .3, dr); if (hash(z, x) > lush) continue;
    if (near(x, z, 24).some(h => h.d < h.half + 5.5) || near3.some(p => Math.hypot(p.x - x, p.z - z) < p.r + 4) || Object.values(LAND.SITES).some(s => Math.hypot(s.x - x, s.z - z) < 27) || PLACES.some(p => p.stop && Math.hypot(p.x - x, p.z - z) < 14)) continue;
    o.push([m > .45 ? (k < .5 ? 4 : k < .72 ? 0 : k < .88 ? 2 : 5) : dr > .55 ? (k < .5 ? 3 : k < .8 ? 2 : k < .92 ? 5 : 1) : (k < .4 ? 0 : k < .62 ? 1 : k < .9 ? 2 : 6), x, z, .75 + hash(x * 3, z) * .7]);
  } return o;
}
return { HALF, VALLEY, C, CS, TILE, TILES, inside, tileOf, height, square, land, surface, groundY, field, pave, median, LINES, line, EDGES, LINKS, NODES, locate, route, trace, turns, PROPS, PLACES, PLANTS, plants, nearPlace, speed, heights };
};
if (typeof module !== 'undefined') module.exports = { BharatRoads, BharatWorld, WorldMath };

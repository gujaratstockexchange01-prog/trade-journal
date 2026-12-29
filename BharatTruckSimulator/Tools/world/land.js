'use strict';
/**
 * The land and roads as Unity uses them, worked out once for both exports (../terrain/export.js and export.js).
 * The valley's off-road map is a square hole in the ground lattice of the open world: both have the same heights along its edge.
 */
const T = require(process.env.THREE_PATH || 'three'), { BharatRoads, BharatWorld } = require('./world.js');
const L = require('../terrain/terrain.js')(T, { SURFACES: {} }, BharatRoads), W = BharatWorld(T, { SURFACES: {} }, L);
const { C, F, ORG } = L.grid, HALF = W.HALF, N = Math.round(HALF * 2 / C), clamp = (v, a, b) => Math.min(b, Math.max(a, v));
const MAP = { cells: 64, x0: ORG + 48 * C, z0: ORG + 50 * C, size: 64 * C }; // the off-road map
const rim = (x, z) => Math.min(x - MAP.x0, z - MAP.z0, MAP.x0 + MAP.size - x, MAP.z0 + MAP.size - z); // depth inside it, negative outside

const heights = new Float32Array((N + 1) ** 2), I = (a, b) => b * (N + 1) + a;
for (let b = 0; b <= N; b++) for (let a = 0; a <= N; a++) heights[I(a, b)] = W.land(clamp(-HALF + a * C, -HALF, HALF - 1e-6), clamp(-HALF + b * C, -HALF, HALF - 1e-6));
/** The triangle under a point: its corners with their weights. Cells are cut along a + b = 1, which the mirror turns into Unity's own diagonal. */
function corners(x, z) {
  const u = clamp((x + HALF) / C, 0, N - 1e-6), v = clamp((z + HALF) / C, 0, N - 1e-6), j = Math.floor(u), k = Math.floor(v), a = u - j, b = v - k;
  return a + b < 1 ? [[I(j, k), 1 - a - b], [I(j + 1, k), a], [I(j, k + 1), b]] : [[I(j + 1, k + 1), a + b - 1], [I(j, k + 1), 1 - a], [I(j + 1, k), 1 - b]];
}
const ground = (x, z) => corners(x, z).reduce((s, [i, w]) => s + heights[i] * w, 0);

// ---------- roads as strips: shoulder, two halves of the paving, shoulder ----------
const SHOULDER = 5, RANK = { nh: 4, sh: 3, gaon: 2, kachcha: 1, trail: 0 };
const inMap = (x, z) => rim(x, z) > C + 3; // here the off-road map draws the trail itself
/** Height of the paving at a point of line r. */
function paved(r, x, z) {
  if (r.cls === 'trail') return L.land(x, z) + .04; const m = W.inside(x, z) ? L.roadAt(x, z) : null, hits = L.net.near(x, z, 34); if (hits.length) return W.surface(x, z); return m && m.d < 9 ? m.y + .05 : W.land(x, z) + .05;
}
const roads = W.LINES.map(r => {
  const closed = !!r.closed, n = Math.round(r.len / 4), step = r.len / n, count = n + 1, p = [];
  for (let i = 0; i < count; i++) {
    const s = closed && i === n ? 0 : i * step, w = r.width ? r.width(s) : r.half, q = r.on(s), y = [-w, 0, w].map(o => { const e = r.on(s, o); return paved(r, e.x, e.z); }); p.push({ s, x: q.x, z: q.z, w, y: [0, ...y, 0], mask: 0, median: r.cls === 'nh' && W.median(r, s) > .45 ? 1 : 0 });
  } return { r, id: r.id, n: r.n, cls: r.cls, closed, step, p };
});
// Where a road ends its paving goes on for 8 m, so that no corner of a junction is left open.
for (const r of roads.slice()) if (!r.closed && r.cls !== 'trail') for (const end of [0, r.r.len]) {
  const e = r.r.on(end), d = end ? 1 : -1, w = r.p[end ? r.p.length - 1 : 0].w, on = (s, o = 0) => { const v = d * s; return { x: e.x + e.tx * v + e.tz * o, z: e.z + e.tz * v - e.tx * o }; };
  // drawn in the direction of the road
  const list = (end ? [0, 4, 8] : [-8, -4, 0]), p = list.map(v => { const s = Math.abs(v), q = on(s); return { s: v, x: q.x, z: q.z, w, y: [0, ...[-w, 0, w].map(o => { const k = on(s, o); return W.surface(k.x, k.z); }), 0], mask: 0, median: 0 }; });
  roads.push({ r: { on: (v, o) => on(Math.abs(v), o) }, id: '', n: '', cls: r.cls, closed: false, step: 4, p, cap: 1 });
}
const at = (r, i, o) => r.r.on(r.p[i].s, o), edge = (q, k) => [-q.w - SHOULDER, -q.w, 0, q.w, q.w + SHOULDER][k];
// The ground stays under the paving.
for (let round = 0; round < 6; round++) for (const r of roads) for (let i = 0; i + 1 < r.p.length; i++) for (const t of [0, .25, .5, .75]) for (const o of [-1, -.5, 0, .5, 1]) {
  const a = r.p[i], b = r.p[i + 1], A = at(r, i, o * a.w), B = at(r, i + 1, o * b.w), x = A.x + (B.x - A.x) * t, z = A.z + (B.z - A.z) * t; if (rim(x, z) > 0) continue;
  const h = q => o < 0 ? q.y[2] + (q.y[1] - q.y[2]) * -o : q.y[2] + (q.y[3] - q.y[2]) * o, over = ground(x, z) - (h(a) + (h(b) - h(a)) * t - .07); if (over > 0) for (const [k] of corners(x, z)) heights[k] -= over;
}
const paving = (r, x, z, out) => { if (r.cls === 'trail' || r.cap) return false; if (r.id === 'valley') return W.inside(x, z) && L.roadAt(x, z).d < 5.2 - out; const h = L.net.near(x, z, 20).find(q => q.r === r.r); return !!h && !h.past && h.d < h.half - out; };
for (const r of roads) r.p.forEach((q, i) => {
  for (const k of [0, 4]) { const e = at(r, i, edge(q, k)), other = roads.some(o => o !== r && paving(o, e.x, e.z, -.6)); q.y[k] = other ? W.surface(e.x, e.z) - .06 : Math.min(ground(e.x, e.z), q.y[k ? 3 : 1] + 3); if (rim(e.x, e.z) > 0) q.y[k] = L.land(e.x, e.z); }
  if (i + 1 === r.p.length) return; const b = r.p[i + 1];
  for (let k = 0; k < 4; k++) { // which strips of the piece to the next point are left out
    const c = [at(r, i, edge(q, k)), at(r, i, edge(q, k + 1)), at(r, i + 1, edge(b, k)), at(r, i + 1, edge(b, k + 1))], mid = { x: (c[0].x + c[3].x) / 2, z: (c[0].z + c[3].z) / 2 }, side = k === 0 || k === 3;
    if ((r.cls === 'trail' && inMap(q.x, q.z) && inMap(b.x, b.z)) || roads.some(o => o !== r && (side ? paving(o, mid.x, mid.z, 0) : RANK[o.cls] > RANK[r.cls] || (o.cls === r.cls && roads.indexOf(o) < roads.indexOf(r)) ? c.every(e => paving(o, e.x, e.z, .3)) : false))) q.mask |= 1 << k;
  }
});
for (const r of roads) r.p[r.p.length - 1].mask = 15;

// Heights of the off-road map at its fine corners; its outermost row lies on the lattice of the world.
const fine = (x, z) => { const k = clamp(rim(x, z) / C, 0, 1); return k >= 1 ? L.land(x, z) : L.land(x, z) * k + ground(x, z) * (1 - k); };
let low = 1e9; for (let k = 0; k <= 64 * F; k++) for (let j = 0; j <= 64 * F; j++) low = Math.min(low, fine(MAP.x0 + j * C / F, MAP.z0 + k * C / F));
const CX = MAP.x0 + MAP.size / 2, CZ = MAP.z0 + MAP.size / 2;
module.exports = { T, L, W, C, F, N, HALF, MAP, rim, heights, I, ground, fine, roads, low, CX, CZ, X: x => CX - x, Z: z => z - CZ, Y: y => y - low };

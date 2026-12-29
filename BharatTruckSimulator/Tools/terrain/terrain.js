'use strict';
/**
 * The ground: main road, off-road trail, quarry, test strips, stones and puddles. No drawing here; the phone game,
 * the tests and the Unity export all read this one description. Call with three.js and TruckPhysics.
 * Axes: +y up. Along a path, a positive offset is to the left of the direction of travel (+x when heading +z).
 */
const BharatLand = (T, P, Roads) => {
const clamp = (v, a, b) => Math.min(b, Math.max(a, v)), lerp = (a, b, t) => a + (b - a) * t;
const smooth = (a, b, x) => { const t = clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); };
let seed = 11; const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
const hash = (i, j) => { const v = Math.sin(i * 127.1 + j * 311.7) * 43758.5453; return v - Math.floor(v); };
/** Smooth value noise, 0 to 1. */
function noise(x, z) { const i = Math.floor(x), j = Math.floor(z), a = x - i, b = z - j, u = a * a * (3 - 2 * a), v = b * b * (3 - 2 * b); return lerp(lerp(hash(i, j), hash(i + 1, j), u), lerp(hash(i, j + 1), hash(i + 1, j + 1), u), v); }

const SITES = {
  brick: { n: 'Construction Depot', t: .06, side: 1, load: 1 }, yard: { n: 'NH-48 Roadwork Yard', t: .2, side: 1 },
  rock: { n: 'Sahyadri Rock Quarry', t: .36, side: 1, load: 1 }, village: { n: 'Gram Panchayat Site', t: .45, side: -1 },
  dam: { n: 'Ghat Retaining Wall', t: .56, side: 1 }, soil: { n: 'Red Soil Pit', t: .65, side: -1, load: 1 },
  gravel: { n: 'Kankar Gravel Crusher', t: .77, side: 1, load: 1 }, sand: { n: 'Thar Sand Quarry', t: .92, side: 1, load: 1 },
  // On the off-road trail: `at` is the distance along it as a share of its section.
  farm: { n: 'Kisan Mandi, Kachcha Raasta', trail: 'mud', at: .93, side: -1 }, hill: { n: 'Pahadi Patthar Khadan', trail: 'hill', at: .43, side: 1, load: 1 },
  pit: { n: 'Khuli Ret Khadan', trail: 'sand', at: .2, side: -1, load: 1 }
};
// Yards of the open world: `net` is the road they stand on, `near` a point of it.
if (Roads) Object.assign(SITES, {
  marble: { n: 'Makrana Marble Khadan', net: 'khadan', near: [1000, 480], side: -1, load: 1 }, bhatta: { n: 'Sonpur Eent Bhatta', net: 'paschim', near: [-900, -150], side: 1, load: 1 },
  flyover: { n: 'NH-48 Flyover Nirman', net: 'nh48', near: [1500, -760], side: 1 }, tower: { n: 'Devgarh Tower Site', net: 'purab', near: [1400, 40], side: -1 }, school: { n: 'Pahadgaon School Nirman', net: 'ring', near: [-820, 1560], side: 1 }
});

// ---------- main road ----------
const CP = [[0,0,-330],[170,0,-340],[330,2,-250],[380,6,-90],[330,14,60],[380,22,190],[270,26,330],[110,20,290],[20,10,360],[-140,3,350],[-300,0,270],[-250,0,110],[-350,0,-20],[-330,0,-200],[-170,0,-270]];
const curve = new T.CatmullRomCurve3(CP.map(p => new T.Vector3(...p)), true, 'centripetal'); curve.arcLengthDivisions = 1500;
const N = 800, RL = curve.getLength(), STEP = RL / N, road = curve.getSpacedPoints(N).slice(0, N);
road.forEach((p, i) => { const a = road[(i + N - 1) % N], b = road[(i + 1) % N], l = Math.hypot(b.x - a.x, b.z - a.z); p.tx = (b.x - a.x) / l; p.tz = (b.z - a.z) / l; });
const between = (a, b, k, side) => { const tx = lerp(a.tx, b.tx, k), tz = lerp(a.tz, b.tz, k); return { x: lerp(a.x, b.x, k) + tz * side, y: lerp(a.y, b.y, k), z: lerp(a.z, b.z, k) - tx * side, tx, tz }; };
/** Point at distance s; side>0 is left of the direction of travel. */
function onRoad(s, side = 0) { const f = ((s / STEP) % N + N) % N, i = Math.floor(f); return between(road[i], road[(i + 1) % N], f - i, side); }
function nearest(x, z) {
  let best = 1e9, bi = 0; for (let i = 0; i < N; i++) { const p = road[i], d = (p.x - x) ** 2 + (p.z - z) ** 2; if (d < best) { best = d; bi = i; } }
  return refine(road[bi], bi * STEP, x, z, onRoad, RL);
}
function refine(p, at, x, z, on, wrap) { const s = at + (x - p.x) * p.tx + (z - p.z) * p.tz, q = on(s), dx = x - q.x, dz = z - q.z; return { s: wrap ? (s + wrap) % wrap : s, d: Math.hypot(dx, dz), y: q.y, side: Math.sign(dx * q.tz - dz * q.tx) }; }

// ---------- off-road trail: leaves the main road, crosses the valley and rejoins it ----------
const A = nearest(330, 60), B = nearest(380, 190), start = onRoad(A.s), stop = onRoad(B.s);
const TP = [[start.x, start.y, start.z], [290,13.2,52], [235,11,70], [175,8.5,48], [120,6.5,20], [60,5,12], [0,3.6,30], [-55,2.7,15], [-120,2.3,-5], [-175,2.3,35], [-185,3.4,95], [-150,6.5,145], [-95,10,150], [-50,13,125], [-5,20.3,110], [40,28,125], [85,33.5,150], [125,27,180], [150,18.5,215], [185,10.5,240], [225,9,240], [275,11.5,225], [320,17,205], [350,20.6,196], [stop.x, stop.y, stop.z]];
const SECTIONS = [ // id, name, last control point, surface, half width of the driven part
  { id: 'rural', n: 'Gaon ki tooti sadak', to: 3, surf: 'broken', w: 3.3 }, { id: 'gravel', n: 'Gitti ka raasta', to: 6, surf: 'gravel', w: 4.2 },
  { id: 'mud', n: 'Kichad', to: 9, surf: 'mud', w: 4.8 }, { id: 'rock', n: 'Pathreela raasta', to: 13, surf: 'rock', w: 4.4 },
  { id: 'hill', n: 'Khadi pahadi', to: 19, surf: 'dirt', w: 4.4 }, { id: 'sand', n: 'Ret ki khadan', to: 24, surf: 'sand', w: 6 }
];
const tc = new T.CatmullRomCurve3(TP.map(p => new T.Vector3(...p)), false, 'centripetal'); tc.arcLengthDivisions = 1500;
const TL = tc.getLength(), TN = Math.round(TL), TS = TL / TN, trail = tc.getSpacedPoints(TN);
trail.forEach((p, i) => { const a = trail[Math.max(0, i - 1)], b = trail[Math.min(TN, i + 1)], l = Math.hypot(b.x - a.x, b.z - a.z); p.tx = (b.x - a.x) / l; p.tz = (b.z - a.z) / l; });
function onTrail(s, side = 0) { const f = clamp(s / TS, 0, TN - 1e-6), i = Math.floor(f); return between(trail[i], trail[i + 1], f - i, side); }
function nearTrail(x, z) { let best = 1e9, bi = 0; for (let i = 0; i <= TN; i++) { const p = trail[i], d = (p.x - x) ** 2 + (p.z - z) ** 2; if (d < best) { best = d; bi = i; } } return refine(trail[bi], bi * TS, x, z, onTrail); }
{ let from = 0; for (const c of SECTIONS) { const [x, , z] = TP[c.to]; c.from = from; c.end = from = c.to === TP.length - 1 ? TL : nearTrail(x, z).s; } }
const section = s => SECTIONS.find(c => s < c.end) || SECTIONS[5];

const net = Roads ? Roads(T, { onRoad, RL }) : null;
for (const s of Object.values(SITES)) {
  if (s.net) { const r = net.road[s.net]; s.rs = r.find(...s.near); Object.assign(s, r.on(s.rs, s.side * (r.half + 20))); s.s = nearest(s.x, s.z).s; s.on = (ds, off) => r.on(s.rs + ds, off); net.FLATS.push({ r, s: s.rs, len: 40, w: r.half + 46 }); }
  else if (s.trail) { const c = SECTIONS.find(q => q.id === s.trail); s.ts = lerp(c.from, c.end, s.at); Object.assign(s, onTrail(s.ts, s.side * 22)); s.s = nearest(s.x, s.z).s; s.on = (ds, off) => onTrail(s.ts + ds, off); }
  else { Object.assign(s, onRoad(s.t * RL, s.side * 25), { s: s.t * RL }); s.on = (ds, off) => onRoad(s.s + ds, off); }
}
const SITE_LIST = Object.values(SITES).filter(s => !s.net), PIT = { x: 226, z: 232, floor: 9, depth: 11 };

// ---------- test strips ----------
const TEST = { x: 30, z: -150, hx: 50, hz: 90, y: 1.5 }, STRIPS = [['Sapaat sadak', 'road', 0x57565a], ['Chadhai 12% aur 18%', 'road', 0x6d675f], ['Ret', 'sand', 0xe0bf78], ['Khadde', 'dirt', 0x94643c]];
const testGap = (x, z) => Math.hypot(Math.max(0, Math.abs(x - TEST.x) - TEST.hx), Math.max(0, Math.abs(z - TEST.z) - TEST.hz));
const testStrip = x => clamp(Math.floor((x - TEST.x + TEST.hx) / 25), 0, 3);
function testShape(x, z) {
  const i = testStrip(x), u = x - TEST.x + TEST.hx - i * 25 - 12.5, w = z - TEST.z + TEST.hz, side = 1 - smooth(7, 11, Math.abs(u)), end = smooth(18, 24, w) * (1 - smooth(160, 170, w));
  const ramp = (a, run, g) => g * clamp(Math.min(w - a, a + run * 2 + 14 - w), 0, run);
  if (i === 1) return side * Math.max(ramp(26, 16, .12), ramp(92, 16, .18));
  if (i === 2) return side * end * .05 * (1 + Math.sin(w * .35 + u * .2) * Math.cos(u * .3));
  return i === 3 ? side * end * .05 * (1 - Math.cos(w * .8)) * (1 + Math.sin(u * 1.2 + w * .3)) : 0;
}

// ---------- land ----------
// 150 x 150 coarse cells. Cells near the trail, the quarry and the yards are split 8 x 8. Drawing and wheels use the same corners.
const CN = 150, SIZE = 1240, C = SIZE / CN, ORG = -SIZE / 2, F = 8, DROP = .14;
const cellRoad = new Uint16Array(CN * CN), cellTrail = new Uint16Array(CN * CN), farRoad = new Float32Array(CN * CN), farTrail = new Float32Array(CN * CN);
{
  const find = (l, n, x, z, k) => { let best = 1e9, bi = 0; for (let i = 0; i < n; i += k) { const d = (l[i].x - x) ** 2 + (l[i].z - z) ** 2; if (d < best) { best = d; bi = i; } } const a = Math.max(0, bi - k), b = Math.min(n - 1, bi + k); for (let i = a; i <= b; i++) { const d = (l[i].x - x) ** 2 + (l[i].z - z) ** 2; if (d < best) { best = d; bi = i; } } return [bi, Math.sqrt(best)]; };
  for (let k = 0, i = 0; k < CN; k++) for (let j = 0; j < CN; j++, i++) { const x = ORG + (j + .5) * C, z = ORG + (k + .5) * C; [cellRoad[i], farRoad[i]] = find(road, N, x, z, 6); [cellTrail[i], farTrail[i]] = find(trail, TN + 1, x, z, 12); }
}
const cellAt = (x, z) => clamp(Math.floor((z - ORG) / C), 0, CN - 1) * CN + clamp(Math.floor((x - ORG) / C), 0, CN - 1);
/** Closest road or trail point, searched around the answer already known for the cell. */
function roadNear(x, z, c) { const h = cellRoad[c]; let best = 1e9, bi = 0; for (let k = -5; k <= 5; k++) { const i = (h + k + N) % N, d = (road[i].x - x) ** 2 + (road[i].z - z) ** 2; if (d < best) { best = d; bi = i; } } return refine(road[bi], bi * STEP, x, z, onRoad, RL); }
function trailNear(x, z, c) { const h = cellTrail[c]; let best = 1e9, bi = 0; for (let i = Math.max(0, h - 9); i <= Math.min(TN, h + 9); i++) { const d = (trail[i].x - x) ** 2 + (trail[i].z - z) ** 2; if (d < best) { best = d; bi = i; } } return refine(trail[bi], bi * TS, x, z, onTrail); }
// Regional height: the road's level, averaged over distance. Slow to compute and very smooth, so it is tabulated.
const RN = 50, RC = SIZE / RN, region = new Float32Array((RN + 1) ** 2);
for (let k = 0, o = 0; k <= RN; k++) for (let j = 0; j <= RN; j++) { const x = ORG + j * RC, z = ORG + k * RC; let a = 0, w = 0; for (let i = 0; i < N; i += 5) { const p = road[i], q = 1 / (((p.x - x) ** 2 + (p.z - z) ** 2 + 400) ** 2); a += p.y * q; w += q; } region[o++] = a / w; }
const regional = (x, z) => { const u = clamp((x - ORG) / RC, 0, RN - 1e-6), v = clamp((z - ORG) / RC, 0, RN - 1e-6), j = Math.floor(u), k = Math.floor(v), a = smooth(0, 1, u - j), b = smooth(0, 1, v - k), i = k * (RN + 1) + j; return lerp(lerp(region[i], region[i + 1], a), lerp(region[i + RN + 1], region[i + RN + 2], a), b); };
/** Quarry wall: three benches between floor and rim. */
const bench = e => { const f = clamp((e - 34) / 24, 0, 1) * 3, i = Math.floor(f); return (i + smooth(.45, 1, f - i)) / 3; };

/** Shape of the land without wheel-scale detail. */
function height(x, z) { const y = valley(x, z); return net ? net.join(x, z, y, roadNear(x, z, cellAt(x, z))) : y; }
function valley(x, z) {
  const c = cellAt(x, z), n = roadNear(x, z, c), t = trailNear(x, z, c); let y = lerp(n.y, regional(x, z), smooth(12, 45, n.d)), d = Math.min(n.d, t.d);
  y = lerp(y, t.y, (1 - smooth(9, 52, t.d)) * smooth(7, 18, n.d));
  for (const s of SITE_LIST) d = Math.min(d, Math.hypot(x - s.x, z - s.z) - 20);
  const g = testGap(x, z); if (g < 60) y = lerp(TEST.y, y, smooth(4, 60, g)); d = Math.min(d, g);
  const hill = 9 + 8 * Math.sin(x * .017 + 1) * Math.cos(z * .021) + 5 * Math.sin((x - z) * .031) + smooth(380, 520, Math.hypot(x, z)) * 55;
  y += Math.max(0, hill) * smooth(12, 100, d);
  const e = Math.hypot(x - PIT.x, z - PIT.z); if (e < 74) y = lerp(lerp(PIT.floor + PIT.depth * bench(e), y, smooth(58, 74, e)), t.y, (1 - smooth(6.5, 13, t.d)) * smooth(7, 18, n.d));
  for (const s of SITE_LIST) { const q = Math.hypot(x - s.x, z - s.z); if (q < 40) { const w = t.d < n.d ? t : n; y = lerp(s.y, y, Math.max(smooth(17, 40, q), 1 - smooth(6, 11 + 7 * Math.abs(s.y - w.y), w.d))); } } // a level yard with a gentle way in, without moving the road or trail beside it
  return y;
}
const PAD = 20, padSurface = { sand: 'sand', pit: 'sand', gravel: 'gravel', rock: 'gravel', hill: 'gravel' };
/** 1 on a work yard or its entry, fading to 0 at the rim. */
function padWeight(s, x, z) { const dx = x - s.x, dz = z - s.z; if (Math.abs(dx) > 27 || Math.abs(dz) > 27) return 0; return Math.max(1 - smooth(PAD - 3, PAD, Math.hypot(dx, dz)), (1 - smooth(9, 12, Math.abs(dx * s.tx + dz * s.tz))) * (1 - smooth(20, 23, Math.abs(dx * s.tz - dz * s.tx)))); }

const PUDDLES = [];
{ const c = SECTIONS[2]; for (let s = c.from + 14, i = 0; s < c.end - 22; s += 13 + rnd() * 7, i++) { const u = (i % 2 ? 1 : -1) * (.5 + rnd() * 1.6), p = onTrail(s, u); PUDDLES.push({ x: p.x, z: p.z, r: 2.3 + rnd() * 1.3, y: 0 }); } }
const HOLES = [];
{ const c = SECTIONS[0]; for (let s = 22; s < c.end - 6; s += 4.5 + rnd() * 6) { const p = onTrail(s, (rnd() - .5) * 5); HOLES.push({ x: p.x, z: p.z, r: 1.3 + rnd() * .8, d: .07 + rnd() * .06 }); } }
const bowl = (o, x, z) => { const q = ((x - o.x) ** 2 + (z - o.z) ** 2) / (o.r * o.r); return q < 1 ? (1 - q) ** 2 : 0; };
/** Bumps, ruts, holes and dunes of each kind of track; u is the offset from its middle. */
function detail(x, z, t, n) {
  const u = t.d * t.side, c = section(t.s), ends = smooth(8, 20, n.d) * smooth(0, 14, t.s) * smooth(0, 14, TL - t.s), across = 1 - smooth(c.w, c.w + 3.5, t.d), pit = Math.hypot(x - PIT.x, z - PIT.z) < 58;
  if (across <= 0 && !pit) return 0; const join = smooth(c.from, c.from + 8, t.s) * (1 - smooth(c.end - 8, c.end, t.s)); let y = 0;
  if (c.id === 'rural') for (const h of HOLES) { if (Math.abs(h.x - x) < 3 && Math.abs(h.z - z) < 3) y -= h.d * bowl(h, x, z); }
  if (c.id === 'gravel') y = .05 * (1 - (u / c.w) ** 2) + .035 * Math.sin(t.s * .9 + Math.sin(u) * .8);
  if (c.id === 'mud') { y = .11 * (noise(x * .42, z * .42) - .5) + .04 * Math.sin(t.s * 1.1 + u); for (const p of PUDDLES) y -= .27 * bowl({ x: p.x, z: p.z, r: p.r * 1.35 }, x, z); }
  if (c.id === 'rock') y = .24 * (noise(x * .33 + 9, z * .33) - .5) + .09 * (noise(x * .7, z * .7 + 5) - .5);
  if (c.id === 'hill') y = .16 * (noise(x * .3, z * .3 + 40) - .5) - .07 * bowl({ x: 0, z: 0, r: 1.6 }, u - 2.2 * Math.sin(t.s * .06), 0);
  if (c.id === 'sand') return (.16 * (Math.sin(x * .55 + Math.sin(z * .3) * 1.4) * .5 + noise(x * .25, z * .25) - .5)) * ends * (pit ? 1 : join * across);
  return y * ends * join * across;
}
// Which coarse cells are split
const dense = new Uint8Array(CN * CN), fine = new Array(CN * CN), SURF = ['dirt', 'broken', 'gravel', 'mud', 'rock', 'sand'];
for (let i = 0; i < CN * CN; i++) { const x = ORG + (i % CN + .5) * C, z = ORG + (Math.floor(i / CN) + .5) * C; if (farTrail[i] < 15.5 || Math.hypot(x - PIT.x, z - PIT.z) < 66 || SITE_LIST.some(s => Math.hypot(x - s.x, z - s.z) < 32)) if (testGap(x, z) > 8) dense[i] = 1; }
const coarse = new Float32Array((CN + 1) ** 2);
for (let k = 0, i = 0; k <= CN; k++) for (let j = 0; j <= CN; j++) coarse[i++] = height(ORG + j * C, ORG + k * C) - DROP;
const isDense = (j, k) => j >= 0 && k >= 0 && j < CN && k < CN && dense[k * CN + j];
function surfaceIn(x, z, c) {
  for (const id in SITES) if (padWeight(SITES[id], x, z) > .5) return SURF.indexOf(padSurface[id] || 'dirt');
  const t = trailNear(x, z, c), edge = (noise(x * .6, z * .6) - .5) * 1.8, q = section(t.s + edge * 3);
  if (t.d + edge < q.w) return q.id === 'rural' && noise(x * .33 + 3, z * .33) > .72 ? 0 : SURF.indexOf(q.surf);
  return Math.hypot(x - PIT.x, z - PIT.z) + edge * 2 < 60 ? 5 : 0;
}
for (let k = 0; k < CN; k++) for (let j = 0; j < CN; j++) {
  if (!isDense(j, k)) continue; const c = k * CN + j, h = new Float32Array((F + 1) ** 2), s = new Uint8Array(F * F), o = k * (CN + 1) + j; fine[c] = { h, s };
  for (let b = 0; b <= F; b++) for (let a = 0; a <= F; a++) {
    // On an edge shared with an unsplit cell, follow that cell's straight edge so no gap opens.
    const l = a === 0 ? j - 1 : a === F ? j + 1 : j, m = b === 0 ? k - 1 : b === F ? k + 1 : k, x = ORG + (j * F + a) * (C / F), z = ORG + (k * F + b) * (C / F), q = cellAt(x, z); // same numbers from either side of an edge
    if (!isDense(l, k) || !isDense(j, m) || !isDense(l, m)) { const v = a / F, w = b / F; h[b * (F + 1) + a] = lerp(lerp(coarse[o], coarse[o + 1], v), lerp(coarse[o + CN + 1], coarse[o + CN + 2], v), w); continue; }
    h[b * (F + 1) + a] = height(x, z) - DROP + detail(x, z, trailNear(x, z, q), roadNear(x, z, q));
  }
  for (let b = 0; b < F; b++) for (let a = 0; a < F; a++) s[b * F + a] = surfaceIn(ORG + (j + (a + .5) / F) * C, ORG + (k + (b + .5) / F) * C, c);
}
/** For drawing: which track covers a point, and how far inside its ragged edge the point lies (m). */
function cover(x, z) { const t = trailNear(x, z, cellAt(x, z)), edge = (noise(x * .6, z * .6) - .5) * 1.8, q = section(t.s + edge * 3), pit = 60 - Math.hypot(x - PIT.x, z - PIT.z) - edge * 2; return pit > q.w - t.d - edge ? { id: 'sand', in: pit } : { id: q.surf, in: q.w - t.d - edge }; }
const tri = (h, i, w, a, b) => a + b < 1 ? h[i] + a * (h[i + 1] - h[i]) + b * (h[i + w] - h[i]) : h[i + w + 1] + (1 - a) * (h[i + w] - h[i + w + 1]) + (1 - b) * (h[i + 1] - h[i + w + 1]);
/** Height of the drawn land mesh (without road strips and stones). `out.surf` receives the surface name. */
function land(x, z, out) {
  const u = clamp((x - ORG) / C, 0, CN - 1e-4), v = clamp((z - ORG) / C, 0, CN - 1e-4), j = Math.floor(u), k = Math.floor(v), f = fine[k * CN + j]; if (out) out.surf = 'dirt';
  if (!f) return tri(coarse, k * (CN + 1) + j, CN + 1, u - j, v - k);
  const a = (u - j) * F, b = (v - k) * F, p = Math.min(F - 1, Math.floor(a)), q = Math.min(F - 1, Math.floor(b)); if (out) out.surf = SURF[f.s[q * F + p]];
  return tri(f.h, q * (F + 1) + p, F + 1, a - p, b - q);
}
for (const p of PUDDLES) p.y = height(p.x, p.z) - DROP - .1;

// ---------- embedded stones ----------
const ROCKS = [], rockCells = new Map(), key = (x, z) => Math.floor(x / 3) * 4096 + Math.floor(z / 3);
{
  const c = SECTIONS[3], add = (s, u, r, h) => { const p = onTrail(s, u), o = { x: p.x, z: p.z, r, l: r * (1 + rnd() * .5), h, a: rnd() * 3.14 }; o.c = Math.cos(o.a); o.n = Math.sin(o.a); o.y = land(o.x, o.z); if (SITE_LIST.some(q => padWeight(q, o.x, o.z) > .2)) return; ROCKS.push(o); for (const i of [-1, 0, 1]) for (const k of [-1, 0, 1]) { const q = key(o.x + i * 3, o.z + k * 3); (rockCells.get(q) || rockCells.set(q, []).get(q)).push(o); } };
  for (let i = 0; i < 560; i++) { const big = rnd() < .22; add(lerp(c.from + 4, c.end - 4, rnd()), (rnd() - .5) * 9.4, big ? .75 + rnd() * .4 : .4 + rnd() * .3, big ? .13 + rnd() * .08 : .05 + rnd() * .06); }
  for (let i = 0; i < 90; i++) add(lerp(SECTIONS[4].from, SECTIONS[4].end - 20, rnd()), (rnd() - .5) * 9, .35 + rnd() * .35, .04 + rnd() * .05);
}
const dome = q => q < 1 ? (1 - q) * (1 + q * .6) * (1 - q * q * .6) : 0; // height of a stone at squared radius q
function stone(x, z) { const l = rockCells.get(key(x, z)); let y = 0; if (l) for (const o of l) { const dx = x - o.x, dz = z - o.z, a = (dx * o.c + dz * o.n) / o.r, b = (dz * o.c - dx * o.n) / o.l; y = Math.max(y, o.h * dome(a * a + b * b)); } return y; }
/** Boulders beside the track: solid, not driven over. */
const BOULDERS = [];
for (let i = 0; i < 90; i++) { const c = SECTIONS[i % 3 ? 3 : 4], p = onTrail(lerp(c.from + 8, c.end - 8, rnd()), (rnd() < .5 ? -1 : 1) * (8 + rnd() * 9)), r = .7 + rnd() * 1.1; if (trailNear(p.x, p.z, cellAt(p.x, p.z)).d > 7 + r && SITE_LIST.every(s => Math.hypot(s.x - p.x, s.z - p.z) > 26)) BOULDERS.push({ x: p.x, z: p.z, r }); }

/** Height and surface under a tyre. */
function groundY(x, z, out) {
  if (testGap(x, z) === 0) { if (out) { out.surf = P.SURFACES[STRIPS[testStrip(x)][1]]; out.wet = 0; } return TEST.y + testGrid.at(x, z); }
  const c = cellAt(x, z), o = out || scratch; let y = land(x, z, o), id = o.surf;
  if (rockCells.size && farTrail[c] < 16) { const r = stone(x, z); if (r > .01) { y += r; id = 'rock'; } }
  if (farRoad[c] < 17) { const n = roadNear(x, z, c); if (n.d < 10) { y = lerp(n.y + .05 * (1 - smooth(5.2, 6.4, n.d)), y, smooth(6.6, 10, n.d)); if (n.d < 5.6) id = 'road'; } }
  const s = P.SURFACES[id]; if (s.rough) y += P.roughness(x, z) * s.rough;
  if (out) { out.surf = s; out.wet = 0; if (id === 'mud') for (const p of PUDDLES) if ((p.x - x) ** 2 + (p.z - z) ** 2 < p.r * p.r * 1.8) out.wet = Math.max(out.wet, p.y - y); }
  return y;
}
const scratch = {};
function field(x, z) {
  const out = { y: 0, n: null, surf: null, wet: 0 }, e = .12; out.y = groundY(x, z, out);
  const a = (groundY(x + e, z) - groundY(x - e, z)) / (2 * e), b = (groundY(x, z + e) - groundY(x, z - e)) / (2 * e), l = Math.hypot(a, 1, b); out.n = [-a / l, 1 / l, -b / l]; return out;
}
/** Regular height grid, used for the test strips. */
class Grid {
  constructor(x0, z0, w, d, cell, f) { this.x0 = x0; this.z0 = z0; this.nx = Math.round(w / cell); this.nz = Math.round(d / cell); this.c = cell; this.h = new Float32Array((this.nx + 1) * (this.nz + 1)); for (let k = 0, i = 0; k <= this.nz; k++) for (let j = 0; j <= this.nx; j++) this.h[i++] = f(x0 + j * cell, z0 + k * cell); }
  at(x, z) { const u = clamp((x - this.x0) / this.c, 0, this.nx - 1e-4), v = clamp((z - this.z0) / this.c, 0, this.nz - 1e-4), j = Math.floor(u), k = Math.floor(v); return tri(this.h, k * (this.nx + 1) + j, this.nx + 1, u - j, v - k); }
}
const testGrid = new Grid(TEST.x - TEST.hx, TEST.z - TEST.hz, TEST.hx * 2, TEST.hz * 2, 1.25, testShape);
const offTrail = (x, z) => nearTrail(x, z).d;
return { net, SITES, PIT, SECTIONS, SURF, TEST, STRIPS, testGap, testStrip, testGrid, N, RL, STEP, road, onRoad, nearest, TL, TS, trail, onTrail, nearTrail, joinA: A.s, joinB: B.s, roadAt: (x, z) => roadNear(x, z, cellAt(x, z)), trailAt: (x, z) => trailNear(x, z, cellAt(x, z)), offTrail, section, cover, height, land, groundY, field, padWeight, noise, PUDDLES, ROCKS, BOULDERS, dome, grid: { CN, C, ORG, F, dense, fine, coarse, DROP } };
};
if (typeof module !== 'undefined') module.exports = BharatLand;

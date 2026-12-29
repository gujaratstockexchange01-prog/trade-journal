#!/usr/bin/env node
/**
 * Bakes the open world described in world.js into Assets/_Project/Models/World/world.bytes: land, roads, junctions, places,
 * everything built beside the roads, and plants. WorldMap.cs reads the format. art.js makes the shapes and pictures.
 * Usage: npm install three@0.160 && node export.js (or set THREE_PATH to an existing three.min.js).
 */
'use strict';
const fs = require('fs'), path = require('path');
const G = require('./land.js'), { L, W, C, N, HALF, rim, heights, roads, X, Y, Z } = G, { hash } = require('./world.js').WorldMath;
const OUT = path.join(__dirname, '../../Assets/_Project/Models/World/world.bytes'), CLASSES = ['nh', 'sh', 'gaon', 'kachcha', 'trail'], KINDS = ['fuel', 'shop', 'garage', 'village', 'town', 'view', 'load', 'site'];
const parts = [], raw = q => parts.push(q), u8 = v => raw(Buffer.from([v])), i32 = v => { const q = Buffer.alloc(4); q.writeInt32LE(v); raw(q); }, f32 = (...l) => { const q = Buffer.alloc(4 * l.length); l.forEach((v, i) => q.writeFloatLE(v, i * 4)); raw(q); }, str = s => { const q = Buffer.from(s, 'utf8'); u8(q.length); raw(q); };
let least = 1e9, most = -1e9; for (const h of heights) { least = Math.min(least, h); most = Math.max(most, h); }
raw(Buffer.from('BTW1')); i32(N); i32(W.CS); f32(C, X(HALF), Z(-HALF), Y(least), most - least); // x is mirrored: the source is right-handed, Unity is left-handed
{ const q = Buffer.alloc((N + 1) ** 2 * 2); let o = 0; for (let b = 0; b <= N; b++) for (let a = N; a >= 0; a--, o += 2) q.writeUInt16LE(Math.round((heights[G.I(a, b)] - least) / (most - least) * 65535), o); raw(q); }

i32(roads.length); for (const r of roads) { str(r.id); str(r.n); u8(CLASSES.indexOf(r.cls)); u8(r.closed ? 1 : 0); f32(r.step); i32(r.p.length); for (const q of r.p) { f32(X(q.x), Z(q.z), q.w, ...q.y.map(Y)); u8(q.mask | q.median << 4); } }
const nodes = Object.keys(W.NODES); i32(nodes.length); for (const n of nodes) str(n);
i32(W.EDGES.length); for (const e of W.EDGES) { u8(roads.findIndex(r => r.r === e.r)); u8(nodes.indexOf(e.a)); u8(nodes.indexOf(e.b)); f32(e.s0, e.s1); }

// Places. The yards of the phone game that are not on this map are left out.
const yard = s => s.net || (s.trail && rim(s.x, s.z) > 39), places = W.PLACES.filter(p => !p.id || yard(L.SITES[p.id])); i32(places.length);
for (const p of places) { u8(KINDS.indexOf(p.kind)); str(p.n); str(p.id || ''); u8(p.quiet ? 1 : 0); f32(X(p.x), Y(p.y), Z(p.z)); }

// Built things: the shape is a name from the art file.
const VARIANTS = { house: 12, shops: 12, flat: 9, hut: 3, people: 18, cow: 4, tapri: 10, parked: 4, block: 6 }, shape = o => o.t + (VARIANTS[o.t] ? o.v % VARIANTS[o.t] : o.v);
const props = [...W.PROPS.values()].flat(), names = [...new Set(props.map(shape))]; i32(names.length); names.forEach(str); i32(props.length);
for (const o of props) { const q = Buffer.alloc(2); q.writeUInt16LE(names.indexOf(shape(o))); raw(q); f32(X(o.x), Z(o.z), -o.h, o.t === 'people' ? 0 : o.r); } // the mirror turns headings around

const plants = [], CX = v => Math.floor((v + HALF) / W.TILE);
for (let tz = 0; tz < W.TILES; tz++) for (let tx = 0; tx < W.TILES; tx++) plants.push(...W.plants(tx, tz));
for (let i = -620; i < 620; i += 21) for (let k = -620; k < 620; k += 21) { // the valley itself: the same mix as around it
  const x = i + hash(i, k) * 21, z = k + hash(k, i + 5) * 21, d = hash(x, z), s = Object.values(L.SITES).some(s => Math.hypot(s.x - x, s.z - z) < 32) || Math.hypot(x - L.PIT.x, z - L.PIT.z) < 82;
  if (Math.abs(x) > 619 || Math.abs(z) > 619 || hash(z, x) > .5 || s || L.nearest(x, z).d < 12 || L.offTrail(x, z) < 15 || L.net.near(x, z, 24).some(h => h.d < h.half + 5.5) || props.some(p => Math.hypot(p.x - x, p.z - z) < p.r + 4)) continue;
  plants.push([d < .42 ? 0 : d < .6 ? 1 : d < .88 ? 2 : 5, x, z, .75 + hash(x * 3, z) * .7]);
}
i32(plants.length); for (const [k, x, z, s] of plants) { u8(k); f32(X(x), Z(z), s); }
fs.mkdirSync(path.dirname(OUT), { recursive: true }); const file = Buffer.concat(parts); fs.writeFileSync(OUT, file);
console.log(`${(file.length / 1024).toFixed(0)} KB, ${N} x ${N} cells, ${roads.filter(r => !r.cap).length} roads ${(roads.reduce((s, r) => s + r.step * (r.p.length - 1), 0) / 1000).toFixed(1)} km, ${places.length} places, ${props.length} things of ${names.length} shapes, ${plants.length} plants`);

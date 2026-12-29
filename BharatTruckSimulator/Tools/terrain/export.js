#!/usr/bin/env node
/**
 * Bakes the off-road valley described in terrain.js into Assets/_Project/Models/Terrain/offroad.bytes.
 * OffroadMap.cs reads the format. Its edge fits the open world around it, so run ../world/export.js after any change to the land.
 * Usage: npm install three@0.160 && node export.js (or set THREE_PATH to an existing three.min.js).
 */
'use strict';
const fs = require('fs'), path = require('path');
const G = require('../world/land.js'), { L, C, F, MAP, rim, low, CX, CZ } = G;
const OUT = path.join(__dirname, '../../Assets/_Project/Models/Terrain/offroad.bytes');
const CELLS = 64 * F, SIZE = MAP.size, STEP = C / F, X0 = MAP.x0, Z0 = MAP.z0, EDGE = 24; // the trail and what lies on it keep this far from the edge
const KINDS = ['grass', 'dirt', 'broken', 'gravel', 'mud', 'rock', 'sand'];

// Heights at the same corners the phone game uses.
const heights = []; let high = -1e9;
for (let k = 0; k <= CELLS; k++) for (let j = CELLS; j >= 0; j--) { // x is mirrored: the source is right-handed, Unity is left-handed
  const x = X0 + j * STEP, z = Z0 + k * STEP, y = G.fine(x, z); heights.push(y); high = Math.max(high, y);
}
const kinds = Buffer.alloc(CELLS * CELLS), out = {}; let o = 0;
for (let k = 0; k < CELLS; k++) for (let j = CELLS - 1; j >= 0; j--) {
  const x = X0 + (j + .5) * STEP, z = Z0 + (k + .5) * STEP; L.land(x, z, out); let id = out.surf;
  if (id === 'dirt' && L.cover(x, z).in < 0 && !Object.values(L.SITES).some(s => L.padWeight(s, x, z) > .5)) id = 'grass';
  kinds[o++] = KINDS.indexOf(id);
}

// The part of the trail that lies inside the ridge.
let a = 0, b = L.TL; const inside = s => { const p = L.onTrail(s); return rim(p.x, p.z) > EDGE + 4; };
while (!inside(a)) a++; while (!inside(b)) b--; for (let s = a; s < b; s++) if (!inside(s)) throw Error('trail leaves the map at ' + s);

const parts = [], raw = q => parts.push(q), i32 = v => { const q = Buffer.alloc(4); q.writeInt32LE(v); raw(q); }, f32 = v => { const q = Buffer.alloc(4); q.writeFloatLE(v); raw(q); };
const str = s => { const q = Buffer.from(s, 'utf8'); raw(Buffer.from([q.length])); raw(q); }, X = x => CX - x, Z = z => z - CZ, Y = y => y - low;
const list = (l, f) => { i32(l.length); for (const q of l) for (const v of f(q)) f32(v); };
raw(Buffer.from('BTL2')); i32(CELLS + 1); f32(SIZE); f32(high - low);
{ const q = Buffer.alloc(heights.length * 2); heights.forEach((y, i) => q.writeUInt16LE(Math.round((y - low) / (high - low) * 65535), i * 2)); raw(q); } raw(kinds);
const SPACING = 2, trail = []; for (let s = a; s <= b; s += SPACING) trail.push(L.onTrail(s)); f32(SPACING); list(trail, p => [X(p.x), Z(p.z)]);
const sections = L.SECTIONS.map(c => ({ ...c, from: Math.max(a, c.from) - a, end: Math.min(b, c.end) - a }));
i32(sections.length); for (const c of sections) { str(c.id); raw(Buffer.from([KINDS.indexOf(c.surf)])); f32(c.from); f32(c.end); f32(c.w); }
const keep = l => l.filter(q => rim(q.x, q.z) > EDGE);
list(keep(L.PUDDLES), p => [X(p.x), Y(p.y), Z(p.z), p.r]);
list(keep(L.ROCKS), r => [X(r.x), Z(r.z), r.r, r.l, r.h, Math.PI - r.a]); // the mirror turns the angle around
list(keep(L.BOULDERS), r => [X(r.x), Z(r.z), r.r]);
// Work yards on the trail. `along` is the direction of travel; the digger stands on the side away from the trail.
const yards = Object.entries(L.SITES).filter(([, s]) => s.net || (s.trail && rim(s.x, s.z) > EDGE + 15)); // `net`: beside a road of the open world
i32(yards.length); for (const [id, s] of yards) { str(id); for (const v of [X(s.x), Y(rim(s.x, s.z) > 0 ? L.land(s.x, s.z) : G.ground(s.x, s.z)), Z(s.z), -s.tx, s.tz, X(s.x + s.tz * s.side) - X(s.x), Z(s.z - s.tx * s.side) - Z(s.z)]) f32(v); }
fs.mkdirSync(path.dirname(OUT), { recursive: true }); const file = Buffer.concat(parts); fs.writeFileSync(OUT, file);
console.log(`${(file.length / 1024).toFixed(0)} KB, ${SIZE.toFixed(1)} m square, ${(high - low).toFixed(1)} m high, trail ${(b - a).toFixed(0)} m`);
console.log(sections.map(c => `${c.id} ${c.from.toFixed(0)}-${c.end.toFixed(0)}`).join(', '));
for (const T of [2, 4]) { const n = CELLS / T, m = []; for (let k = 0; k < T; k++) for (let j = 0; j < T; j++) { const s = new Set(); for (let v = 0; v < n; v++) for (let u = 0; u < n; u++) s.add(kinds[(k * n + v) * CELLS + j * n + u]); m.push(s.size); } console.log(`ground kinds per tile, ${T} x ${T}: ${m.join(' ')}`); }

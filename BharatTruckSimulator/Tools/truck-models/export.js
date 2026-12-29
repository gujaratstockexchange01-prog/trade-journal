#!/usr/bin/env node
/**
 * Writes the six trucks (data and geometry) from trucks.js to Assets/_Project/Models/Trucks/*.bytes.
 * TruckModelFile.cs reads the format. Usage: npm install three@0.160 && node export.js
 * (or set THREE_PATH to an existing three.min.js).
 */
'use strict';
const fs = require('fs'), path = require('path');
const M = require('./trucks.js')(require(process.env.THREE_PATH || 'three'));
const OUT = path.join(__dirname, '../../Assets/_Project/Models/Trucks');
const NOTES = {
  dm: 'Light and quick. The easiest truck to learn on.', vc: 'Balanced on tarmac and dirt.',
  sh: 'Short gears pull a full load up steep slopes.', kt: 'Fast highway hauler with nine close gears.',
  sa: 'Built for ghats: strong torque and brakes.', ih: 'The heaviest. Slow to start, carries the most.'
};

class Writer {
  constructor() { this.b = []; }
  raw(b) { this.b.push(b); }
  i32(v) { const b = Buffer.alloc(4); b.writeInt32LE(v); this.raw(b); }
  f32(v) { const b = Buffer.alloc(4); b.writeFloatLE(v); this.raw(b); }
  str(s) { const b = Buffer.from(s, 'utf8'); if (b.length > 127) throw Error('string too long: ' + s); this.raw(Buffer.from([b.length])); this.raw(b); }
  floats(l) { this.i32(l.length); for (const v of l) this.f32(v); }
}

/** Welds equal corners. x is negated and triangles are flipped: the source is right-handed, Unity is left-handed. */
function weld(o, keys) {
  const seen = new Map(), p = [], n = [], c = [], tri = [], corner = [];
  for (let i = 0; i < o.k.length; i++) {
    const v = [0, 1, 2].map(j => Math.round(o.p[i * 3 + j] * 4000) * (j ? 1 : -1) + 0), l = Math.hypot(o.n[i * 3], o.n[i * 3 + 1], o.n[i * 3 + 2]) || 1;
    const m = [0, 1, 2].map(j => Math.round(o.n[i * 3 + j] / l * 127) * (j ? 1 : -1) + 0), key = [...v, ...m, o.k[i]].join();
    if (v.some(q => Math.abs(q) > 32767)) throw Error('vertex out of range');
    let id = seen.get(key); if (id === undefined) { id = seen.size; seen.set(key, id); p.push(...v); n.push(...m); c.push(keys.indexOf(o.k[i])); } corner.push(id);
  }
  for (let i = 0; i < corner.length; i += 3) { const [a, b, d] = corner.slice(i, i + 3); if (a !== b && b !== d && a !== d) tri.push(a, d, b); }
  if (seen.size > 65535) throw Error('too many vertices'); return { p, n, c, tri };
}

fs.mkdirSync(OUT, { recursive: true });
M.TRUCKS.forEach((d, order) => {
  const w = new Writer(), s = M.physics(d), model = M.build(d), a = model.anchors, keys = Object.keys(model.body.c), g = s.ratios;
  w.raw(Buffer.from('BTM1')); w.i32(order); for (const t of [d.id, d.name, d.type, NOTES[d.id]]) w.str(t); w.i32(d.wheels);
  // Zero means "keep the default" in HeavyTruckSpec.
  for (const v of [d.tare, d.load, d.nm, d.top, s.radius, s.halfTrack, s.final, s.reverse, s.maxRpm, s.upRpm, s.peakFrom, s.peakTo, s.engineInertia, s.shiftTime, s.dragArea, s.brakeG, s.bodyCom[1], s.bodyCom[2], s.cargoCom[1], s.cargoCom[2]]) w.f32(v || 0);
  w.floats(d.axles); w.floats(g || []);
  w.i32(keys.length); for (const k of keys) { w.str(k); w.i32(model.body.c[k]); }
  const at = { eye: [-a.eye.x, a.eye.y, a.eye.z], steering: [-a.steering.x, a.steering.y, a.steering.z, a.steering.tilt], heap: [a.heap.y, a.heap.z, a.heap.w, a.heap.l, a.heap.h], bay: [a.bay.y, a.bay.z, a.bay.w, a.bay.l, a.bay.h, a.bay.hinge.y, a.bay.hinge.z] };
  a.dials.forEach((q, i) => at['dial' + i] = [-q.x, q.y, q.z, q.r, q.tilt]); a.mirrors.forEach((q, i) => at['mirror' + i] = [-q.x, q.y, q.z, q.w, q.h]); a.lamps.forEach((q, i) => at['lamp' + i] = [-q.x, q.y, q.z]);
  if (a.hinge) at.hinge = [a.hinge.y, a.hinge.z]; if (a.gate) at.gate = [a.gate.y, a.gate.z]; if (a.ram) at.ram = [a.ram.bottom.y, a.ram.bottom.z, a.ram.top.y, a.ram.top.z];
  w.i32(Object.keys(at).length); for (const k in at) { w.str(k); w.floats(at[k]); }
  const parts = []; for (const [name, solid] of Object.entries(model)) if (solid.parts) for (const [fin, o] of Object.entries(solid.parts)) parts.push([name, fin, weld(o, keys)]);
  w.i32(parts.length);
  for (const [name, fin, q] of parts) { w.str(name); w.str(fin); w.i32(q.c.length); w.i32(q.tri.length); w.raw(Buffer.from(new Int16Array(q.p).buffer)); w.raw(Buffer.from(new Int8Array(q.n).buffer)); w.raw(Buffer.from(q.c)); w.raw(Buffer.from(new Uint16Array(q.tri).buffer)); }
  const file = d.name.toLowerCase().replace(/ /g, '-') + '.bytes', data = Buffer.concat(w.b); fs.writeFileSync(path.join(OUT, file), data);
  console.log(file, data.length, 'bytes');
});

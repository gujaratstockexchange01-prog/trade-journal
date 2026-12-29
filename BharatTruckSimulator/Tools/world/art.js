#!/usr/bin/env node
/**
 * Takes the shapes, sign lettering, ground colours and map picture of the open world from the running phone game and writes them to
 * Assets/_Project/Models/World (art.bytes, signs.png, ground.png, map.png). WorldArt.cs reads the format. All of it is drawn by the game's own code.
 * Usage: node art.js path/to/phone_game/web   (needs Playwright with Chromium)
 */
'use strict';
const fs = require('fs'), path = require('path'), { chromium } = require('playwright');
const OUT = path.join(__dirname, '../../Assets/_Project/Models/World');
(async () => {
  const b = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--allow-file-access-from-files'] }), p = await b.newPage({ viewport: { width: 800, height: 400 } });
  await p.goto('file://' + path.resolve(process.argv[2], 'index.html')); await p.waitForFunction(() => window.__bts && document.fonts.status === 'loaded' && !/Load/.test(document.getElementById('play').textContent)); await p.evaluate(() => document.fonts.load('800 60px Baloo'));
  const r = await p.evaluate(() => {
    const g = __bts, { proto, KINDS, canvas, paint } = g.SCENE.art, W = g.WORLD, T = THREE, shapes = [], palette = new Map(), col = new T.Color(); g.SCENE.letter();
    const add = (name, p, c, scale, signs = []) => { const pos = [], ink = []; for (let i = 0; i < p.length; i += 9) { col.setRGB(c[i] * scale, c[i + 1] * scale, c[i + 2] * scale); const h = col.getHex(); if (!palette.has(h)) palette.set(h, palette.size); ink.push(palette.get(h)); for (const v of [0, 2, 1]) pos.push(-p[i + v * 3], p[i + v * 3 + 1], p[i + v * 3 + 2]); } shapes.push({ name, pos, ink, signs }); }; // mirrored, so corners change order
    const seen = new Set(), N = { house: 12, shops: 12, flat: 9, hut: 3, people: 18, cow: 4, tapri: 10, parked: 4, block: 6 };
    for (const o of [...W.PROPS.values()].flat()) { const name = o.t + (N[o.t] ? o.v % N[o.t] : o.v); if (seen.has(name)) continue; seen.add(name); const q = proto(o.t, o.v); add(name, q.p, q.c, 1 / 255, q.s); }
    KINDS.forEach((k, i) => k.forEach((m, far) => add('plant' + i + (far ? 'far' : 'near'), m.geometry.attributes.position.array, m.geometry.attributes.color.array, 1)));
    g.cars.forEach((c, i) => add('vehicle' + i, c.m.geometry.attributes.position.array, c.m.geometry.attributes.color.array, 1));
    const n = 1024, k = document.createElement('canvas'); k.width = k.height = n; const x = k.getContext('2d'), d = x.createImageData(n, n), size = W.HALF * 2; // ground: north up, east to the right
    for (let j = 0, o = 0; j < n; j++) for (let i = 0; i < n; i++, o += 4) { const X = W.HALF - (i + .5) / n * size, Z = W.HALF - (j + .5) / n * size, h = (a, b) => W.land(Math.max(-W.HALF, Math.min(W.HALF - .01, a)), Math.max(-W.HALF, Math.min(W.HALF - .01, b))), t = paint(X, Z, h(X, Z), Math.hypot(h(X + 4, Z) - h(X - 4, Z), h(X, Z + 4) - h(X, Z - 4)) / 8), c = t.getHex(); d.data[o] = c >> 16; d.data[o + 1] = c >> 8 & 255; d.data[o + 2] = c & 255; d.data[o + 3] = 255; }
    x.putImageData(d, 0, 0);
    const keep = new Set(['pit', 'farm', 'hill', 'marble', 'bhatta', 'flyover', 'tower', 'school']); W.PLACES.splice(0, W.PLACES.length, ...W.PLACES.filter(p => !p.id || keep.has(p.id))); g.openAtlas();
    return { shapes, palette: [...palette.keys()], signs: canvas.toDataURL(), ground: k.toDataURL(), map: g.paper.toDataURL() };
  }); await b.close();
  const parts = [], raw = q => parts.push(q), i32 = v => { const q = Buffer.alloc(4); q.writeInt32LE(v); raw(q); }, f32 = (...l) => { const q = Buffer.alloc(4 * l.length); l.forEach((v, i) => q.writeFloatLE(v, i * 4)); raw(q); };
  raw(Buffer.from('BTA1')); i32(r.palette.length); for (const c of r.palette) raw(Buffer.from([c >> 16, c >> 8 & 255, c & 255])); i32(r.shapes.length); let tris = 0;
  for (const s of r.shapes) {
    const n = Buffer.from(s.name, 'utf8'); raw(Buffer.from([n.length])); raw(n); i32(s.ink.length); tris += s.ink.length; const q = Buffer.alloc(s.pos.length * 2); s.pos.forEach((v, i) => q.writeInt16LE(Math.round(v * 1000), i * 2)); raw(q); const k = Buffer.alloc(s.ink.length * 2); s.ink.forEach((v, i) => k.writeUInt16LE(v, i * 2)); raw(k);
    i32(s.signs.length); for (const [uv, w, h, x, y, z, ry] of s.signs) f32(...uv, w, h, -x, y, z, -ry);
  }
  fs.mkdirSync(OUT, { recursive: true }); fs.writeFileSync(path.join(OUT, 'art.bytes'), Buffer.concat(parts)); for (const n of ['signs', 'ground', 'map']) fs.writeFileSync(path.join(OUT, n + '.png'), Buffer.from(r[n].split(',')[1], 'base64'));
  console.log(`${r.shapes.length} shapes, ${tris} triangles, ${r.palette.length} colours`); for (const f of fs.readdirSync(OUT)) console.log(f, (fs.statSync(path.join(OUT, f)).size / 1024).toFixed(0) + ' KB');
})();

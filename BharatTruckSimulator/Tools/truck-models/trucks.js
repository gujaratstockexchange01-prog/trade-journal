'use strict';
/**
 * The truck collection: data and 3D models for six fictional Indian heavy trucks.
 * Every shape is generated here from simple solids; no scanned, bought or manufacturer artwork is used.
 * Model axes: +z forward, +y up, +x is the truck's LEFT side (the driver sits on the right, x < 0).
 * Export to Unity: Tools/truck-models/export.js.
 */
const TruckModels = T => {
  // ---------- data ----------
  /** Even gear steps from the first to the last total ratio, split off the final drive. */
  const gears = (n, first, last, final) => Array.from({ length: n }, (_, i) => +(first * (last / first) ** (i / (n - 1)) / final).toFixed(3));
  const TRUCKS = [
    { id: 'dm', name: 'Deccan Hauler 1615', type: 'Cargo', wheels: 6, note: 'Halka aur phurteela, seekhne ke liye sabse aasaan', price: 0, tare: 6800, load: 9400, nm: 850, top: 80, axles: [2.7, -2.4],
      cab: 'classic', bed: 'cargo', main: 0xf07a1a, trim: 0x14566f, phys: { radius: .5 } },
    { id: 'vc', name: 'Vindhya Titan 2520', type: 'Tipper', wheels: 10, note: 'Sadak aur kachche raaste dono par santulit', price: 145000, tare: 10400, load: 15600, nm: 1180, top: 68, axles: [2.7, -1.7, -3],
      cab: 'modern', bed: 'tipper', main: 0xe0a50c, trim: 0x2b3238, phys: { radius: .52, ratios: gears(6, 38, 5.6, 6.1), final: 6.1, reverse: 6, halfTrack: 1 } },
    { id: 'sh', name: 'Surya Quarry 2825', type: 'Dumper', wheels: 10, note: 'Chhote gear: bhari maal lekar bhi khadi chadhai par uthta hai', price: 215000, tare: 11800, load: 18200, nm: 1320, top: 62, axles: [2.7, -1.7, -3],
      cab: 'mining', bed: 'dumper', main: 0xc7332a, trim: 0xe6b422, phys: { radius: .56, ratios: gears(8, 48, 6.2, 6.7), final: 6.7, reverse: 7, halfTrack: 1.03, maxRpm: 2400, upRpm: 1950, engineInertia: 3.8, shiftTime: .55, cargoCom: [0, 1.95, -1.2], dragArea: 6.4 } },
    { id: 'kt', name: 'Kaveri Samrat 3528', type: 'Cargo', wheels: 12, note: 'Lambe highway ka raja: tez, aaram se gear badalta hai', price: 285000, tare: 12600, load: 22400, nm: 1420, top: 82, axles: [2.9, 1.5, -1.8, -3.1],
      cab: 'sleeper', bed: 'cargo', main: 0x1f64b0, trim: 0xf2ede0, phys: { radius: .52, ratios: gears(9, 40, 4.15, 4.6), final: 4.6, reverse: 7.6, maxRpm: 2300, upRpm: 1900, engineInertia: 4.2, shiftTime: .36, cargoCom: [0, 1.95, -1], dragArea: 7.2 } },
    { id: 'sa', name: 'Sahyadri Ghat 3723', type: 'Tipper', wheels: 12, note: 'Ghat ke liye: zyada torque, pakki brake', price: 360000, tare: 13400, load: 24600, nm: 1540, top: 65, axles: [2.9, 1.5, -1.8, -3.1],
      cab: 'modern', bed: 'tipper', main: 0x2a8650, trim: 0xf0b429, phys: { radius: .52, ratios: gears(8, 46, 5.6, 6.2), final: 6.2, reverse: 6.6, maxRpm: 2400, upRpm: 1950, engineInertia: 4.4, brakeG: 6.8, dragArea: 6.2 } },
    { id: 'ih', name: 'Indus Colossal 4230', type: 'Dumper', wheels: 12, note: 'Sabse bhaari: dheere uthta hai, lekin kuch bhi dhota hai', price: 450000, tare: 15200, load: 26800, nm: 1720, top: 58, axles: [2.9, 1.5, -1.8, -3.1],
      cab: 'mining', bed: 'dumper', main: 0x6d2f86, trim: 0xf07a1a, phys: { radius: .56, ratios: gears(8, 56, 6.4, 7), final: 7, reverse: 7.4, halfTrack: 1.03, maxRpm: 2300, upRpm: 1880, peakFrom: 1050, peakTo: 1550, engineInertia: 5.6, shiftTime: .65, cargoCom: [0, 1.95, -1.2], dragArea: 6.8 } }
  ];
  const PAINTS = [0xf07a1a, 0xc7332a, 0xe0a50c, 0x2a8650, 0x1f64b0, 0x6d2f86, 0xf2ede0, 0x23303a];
  /** The physics description of a truck, for TruckPhysics.Truck. */
  function physics(d) {
    const rear = d.axles.filter(z => z < 1), front = d.axles.filter(z => z > 1), mean = l => l.reduce((a, b) => a + b) / l.length, zr = mean(rear), p = d.phys;
    const s = { axles: d.axles.map(z => ({ z, steer: z > 1, drive: z < 1 })), tare: d.tare, maxLoad: d.load, nm: d.nm, topKmh: d.top, bodyCom: [0, 1.02, zr + .52 * (mean(front) - zr)], cargoCom: [0, 1.8, -1.15], engineInertia: 2.6 * d.nm / 850, ...p };
    if (p.brakeG) s.brakeNm = (d.tare + d.load) * p.brakeG * s.radius; return s;
  }

  // ---------- solids ----------
  // Finishes, each drawn as one mesh: paint, matte, metal, glass, head, tail, signal.
  const COL = { dark: 0x1b1d20, black: 0x0c0d0e, rubber: 0x191818, frame: 0x2a2c30, steel: 0x8e9396, chrome: 0xd6dadb, white: 0xf3efe4, cream: 0xe9ddc0, red: 0xb3221c, yellow: 0xffc21f, green: 0x2f7d3b, seat: 0x6b2f22, dash: 0x33363a, floor: 0x24262a, wood: 0x8a5a33, glass: 0x86a9b5, lamp: 0xfff3cf, tail: 0xc01512, amber: 0xff9a1f, lime: 0x9dbb2a, blue: 0x2b5fa3, marigold: 0xffa51f, grey: 0x5a5e63 };
  class Solid {
    constructor(colours) { this.c = { ...COL, ...colours }; this.parts = {}; }
    add(g, key, fin, x = 0, y = 0, z = 0, rx = 0, ry = 0, rz = 0) {
      g = g.index ? g.toNonIndexed() : g;
      g.applyMatrix4(new T.Matrix4().compose(new T.Vector3(x, y, z), new T.Quaternion().setFromEuler(new T.Euler(rx, ry, rz)), new T.Vector3(1, 1, 1)));
      const o = this.parts[fin] ||= { p: [], n: [], k: [] }, p = g.attributes.position.array, n = g.attributes.normal.array;
      for (let i = 0; i < p.length; i++) { o.p.push(p[i]); o.n.push(n[i]); } for (let i = 0; i < p.length; i += 3) o.k.push(key); return this;
    }
    /** Box with rounded-looking edges: bevel faces share the normals of the big faces. */
    box(w, h, d, key, fin, x, y, z, rx, ry, rz, b = .025) {
      b = Math.min(b, w / 3, h / 3, d / 3); if (b < .006) return this.add(new T.BoxGeometry(w, h, d), key, fin, x, y, z, rx, ry, rz);
      const X = [w / 2, h / 2, d / 2], pt = (s, f) => { const v = s.map((q, i) => q * (i === f ? X[i] : X[i] - b)); return { v, n: s.map((q, i) => i === f ? q : 0) }; }, tri = [], S = [-1, 1];
      const quad = (a, b2, c, e) => tri.push([a, b2, c], [a, c, e]);
      for (let f = 0; f < 3; f++) { const u = (f + 1) % 3, v = (f + 2) % 3; for (const s of S) { const q = (i, j) => { const t = [0, 0, 0]; t[f] = s; t[u] = i; t[v] = j; return pt(t, f); }; quad(q(-1, -1), q(1, -1), q(1, 1), q(-1, 1)); } for (const i of S) for (const j of S) { const q = (k, face) => { const t = [0, 0, 0]; t[f] = k; t[u] = i; t[v] = j; return pt(t, face); }; quad(q(-1, u), q(1, u), q(1, v), q(-1, v)); } }
      for (const i of S) for (const j of S) for (const k of S) tri.push([0, 1, 2].map(f => pt([i, j, k], f)));
      const p = [], n = []; for (const t of tri) { const [a, c, e] = t.map(q => q.v), u = c.map((q, i) => q - a[i]), v = e.map((q, i) => q - a[i]), m = [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]], o = m[0] * (a[0] + c[0] + e[0]) + m[1] * (a[1] + c[1] + e[1]) + m[2] * (a[2] + c[2] + e[2]) < 0 ? [t[0], t[2], t[1]] : t; for (const q of o) { p.push(...q.v); n.push(...q.n); } }
      const g = new T.BufferGeometry(); g.setAttribute('position', new T.Float32BufferAttribute(p, 3)); g.setAttribute('normal', new T.Float32BufferAttribute(n, 3)); return this.add(g, key, fin, x, y, z, rx, ry, rz);
    }
    cyl(r1, r2, h, seg, key, fin, x, y, z, rx, ry, rz) { return this.add(new T.CylinderGeometry(r1, r2, h, seg), key, fin, x, y, z, rx, ry, rz); }
    /** Rod along x. */
    rod(r, len, seg, key, fin, x, y, z) { return this.cyl(r, r, len, seg, key, fin, x, y, z, 0, 0, Math.PI / 2); }
    /** Rod between two points. */
    bar(a, b, r, key, fin, seg = 6) { const A = new T.Vector3(...a), B = new T.Vector3(...b), d = B.clone().sub(A), q = new T.Quaternion().setFromUnitVectors(new T.Vector3(0, 1, 0), d.clone().normalize()), e = new T.Euler().setFromQuaternion(q), m = A.add(B).multiplyScalar(.5); return this.cyl(r, r, d.length(), seg, key, fin, m.x, m.y, m.z, e.x, e.y, e.z); }
    /** Flat plate drawn in (z, y), with optional holes, standing at x and `t` thick towards the middle. */
    side(pts, holes, t, key, fin, x) { const s = shape(pts, holes), g = new T.ExtrudeGeometry(s, { depth: t, bevelEnabled: false, curveSegments: 6 }).rotateY(-Math.PI / 2); return this.add(g, key, fin, x > 0 ? x : x + t); }
    /** Plate drawn in (x, y) facing +z; rx leans it back when negative. */
    front(pts, holes, t, key, fin, x, y, z, rx) { return this.add(new T.ExtrudeGeometry(shape(pts, holes), { depth: t, bevelEnabled: false, curveSegments: 6 }), key, fin, x, y, z, rx); }
    /** Solid of revolution around x. profile: [radius, x] pairs. */
    lathe(profile, seg, key, fin, x = 0, y = 0, z = 0) { return this.add(new T.LatheGeometry(profile.map(([r, h]) => new T.Vector2(r, h)), seg).rotateZ(-Math.PI / 2), key, fin, x, y, z); }
    torus(r, t, seg, key, fin, x, y, z, rx, ry, rz, arc) { return this.add(new T.TorusGeometry(r, t, 6, seg, arc), key, fin, x, y, z, rx, ry, rz); }
    /** [{finish, geometry}] with vertex colours. */
    meshes() { return Object.entries(this.parts).map(([finish, o]) => { const g = new T.BufferGeometry(), c = [], q = new T.Color(); for (const k of o.k) { q.set(this.c[k]); c.push(q.r, q.g, q.b); } g.setAttribute('position', new T.Float32BufferAttribute(o.p, 3)); g.setAttribute('normal', new T.Float32BufferAttribute(o.n, 3)); g.setAttribute('color', new T.Float32BufferAttribute(c, 3)); return { finish, geometry: g }; }); }
    get triangles() { return Object.values(this.parts).reduce((a, o) => a + o.k.length / 3, 0); }
  }
  function shape(pts, holes = []) { const v = l => l.map(p => new T.Vector2(p[0], p[1])), s = new T.Shape(v(pts)); for (const h of holes || []) s.holes.push(new T.Path(v(h))); return s; }
  const rect = (x0, y0, x1, y1) => [[x0, y0], [x1, y0], [x1, y1], [x0, y1]], BOTH = [-1, 1];

  // ---------- wheels ----------
  function tyre(k, r, x, face) { // face: +1/-1 = which way the dished rim looks
    const w = .14, rim = r * .56;
    k.lathe([[rim, -w * .85], [r * .82, -w], [r * .95, -w * .95], [r * .985, -w * .7], [r * .985, w * .7], [r * .95, w * .95], [r * .82, w], [rim, w * .85]], 26, 'rubber', 'matte', x);
    for (let i = 0; i < 26; i++) { const a = i / 26 * Math.PI * 2; for (const s of BOTH) k.add(new T.BoxGeometry(w * .72, .022, r * .13), 'black', 'matte', x + s * w * .48, Math.cos(a) * r * .99, Math.sin(a) * r * .99, a, s * .22, 0); }
    k.lathe(face > 0 ? [[rim, -w * .8], [rim * 1.02, w * .8], [rim * .93, w * .82], [rim * .86, w * .1], [rim * .5, w * .02], [rim * .45, w * .4], [0, w * .4]] : [[0, -w * .4], [rim * .45, -w * .4], [rim * .5, -w * .02], [rim * .86, -w * .1], [rim * .93, -w * .82], [rim * 1.02, -w * .8], [rim, w * .8]], 20, 'rim', 'metal', x);
    for (let i = 0; i < 8; i++) { const a = i / 8 * Math.PI * 2; k.rod(rim * .1, .012, 7, 'black', 'matte', x + face * w * .1, Math.cos(a) * rim * .7, Math.sin(a) * rim * .7); }
  }
  /** Wheels are modelled for the left side (+x is outwards) and spun half a turn for the right side. */
  function wheel(d, dual, colours) {
    const k = new Solid(colours), r = d.phys.radius, x = dual ? .17 : 0, rim = r * .56;
    tyre(k, r, x, dual ? -1 : 1); if (dual) tyre(k, r, -x, 1);
    const hub = dual ? .13 : .1; k.rod(rim * .34, hub, 12, 'trim', 'paint', x + hub / 2, 0, 0).rod(rim * .2, .05, 10, 'chrome', 'metal', x + hub + .02, 0, 0);
    for (let i = 0; i < 10; i++) { const a = i / 10 * Math.PI * 2; k.rod(.017, .05, 5, 'chrome', 'metal', x + (dual ? .02 : .06), Math.cos(a) * rim * .46, Math.sin(a) * rim * .46); }
    return k;
  }
  function axle(d, front, colours) {
    const k = new Solid(colours), h = d.phys.halfTrack || 1;
    k.rod(.06, h * 2 - .1, 8, 'frame', 'matte', 0, 0, 0); if (!front) k.add(new T.SphereGeometry(.21, 10, 8), 'frame', 'matte', 0, 0, 0).cyl(.07, .1, .3, 8, 'frame', 'matte', 0, .02, .25, Math.PI / 2);
    for (const s of BOTH) { k.rod(.2, .16, 12, 'grey', 'matte', s * (h - .28), 0, 0); k.box(.09, .1, .2, 'steel', 'metal', s * .48, .1, 0); } return k;
  }

  // ---------- cab ----------
  const CABS = {
    classic: { back: 2.02, sill: 2.1, top: 3.1, rake: .06, bumper: 'plain', lamps: 'round', grille: 7 },
    modern: { back: 2.02, sill: 2.02, top: 3.12, rake: .26, bumper: 'smooth', lamps: 'slim', grille: 4 },
    mining: { back: 2.02, sill: 2.08, top: 3.12, rake: .14, bumper: 'steel', lamps: 'guard', grille: 5 },
    sleeper: { back: 1.98, sill: 2.04, top: 3.2, rake: .3, bumper: 'smooth', lamps: 'slim', grille: 6 }
  };
  const ZF = 3.95, HW = 1.2, EYE_X = -.56;
  function buildCab(k, d, S, a) {
    const { back: B, sill: Y, top: H, rake: R } = S, ax = d.axles[0], r = d.phys.radius, arch = r + .16, y0 = 1.26, lo = .82, mid = Math.max(B + .42, B + .3), lean = Math.atan2(R, H - Y);
    // Side walls: wheel arch below, window opening above.
    const cut = []; for (let i = 0; i <= 8; i++) { const t = Math.PI * i / 8; cut.push([ax - Math.cos(t) * arch, Math.max(lo, r + Math.sin(t) * arch + .05)]); }
    const outline = [[B, y0 - .1], ...cut.filter(p => p[0] > B + .02), [ZF - .04, lo], [ZF, lo + .06], [ZF, Y], [ZF - R, H], [B, H]];
    const win = [[mid - .2, Y + .04], [ZF - .24, Y + .04], [ZF - R * .8 - .2, H - .2], [mid - .2, H - .2]];
    for (const s of BOTH) {
      k.side(outline, [win], .05, 'main', 'paint', s * HW);
      k.side([win[0], win[1], win[2], win[3]], null, .012, 'glass', 'glass', s * (HW - .02));
      const X = s * (HW + .006);
      for (const [z, y, h] of [[mid - .27, (y0 + H) / 2 + .05, H - y0 - .3], [ax + arch + .1, (Y + 1.35) / 2, Y - 1.35]]) k.box(.014, h, .014, 'black', 'matte', X, y, z);
      k.box(.05, .04, .2, 'chrome', 'metal', X + s * .02, Y - .14, mid - .05); // handle
      k.box(.02, .035, 1.5, 'black', 'matte', X, Y + .02, (win[0][0] + win[1][0]) / 2); // window rubber
      const twin = d.axles[1] > 1; // no room for steps between twin steering axles
      if (!twin) for (let i = 0; i < 2; i++) k.box(.24, .035, .4, 'steel', 'metal', s * (HW - .12), .55 + i * .32, ax - arch - .22 > B - .3 ? ax - arch - .16 : B - .1);
      if (!twin) k.box(.05, .5, .05, 'dark', 'matte', s * (HW - .02), .72, ax - arch - .32);
      k.bar([s * (HW + .04), Y + .1, mid - .32], [s * (HW + .04), H - .3, mid - .32], .016, 'chrome', 'metal'); // grab rail
      k.side([...cut.map(p => p), ...cut.slice().reverse().map(p => [ax + (p[0] - ax) * 1.09, r + (p[1] - r) * 1.09])].filter(p => p[1] > lo - .01), null, .1, S === CABS.classic ? 'trim' : 'dark', S === CABS.classic ? 'paint' : 'matte', s * (HW + .045)); // arch lip
      // mirrors: main glass faces backwards, small wide-angle glass above
      const mx = s * (HW + .27), mz = ZF - R * .3 - .02; k.bar([s * HW, H - .28, mz - .05], [mx, H - .3, mz], .015, 'dark', 'matte').bar([s * HW, Y + .02, mz - .05], [mx, Y + .1, mz], .015, 'dark', 'matte').bar([mx, Y + .05, mz], [mx, H - .26, mz], .015, 'dark', 'matte');
      k.box(.22, .44, .09, S === CABS.classic ? 'trim' : 'dark', 'paint', mx, Y + .36, mz, 0, 0, 0, .03).box(.2, .18, .08, 'dark', 'matte', mx, Y + .7, mz, 0, 0, 0, .03); k.add(new T.PlaneGeometry(.17, .14), 'chrome', 'metal', mx, Y + .7, mz - .043, 0, Math.PI);
      a.mirrors.push({ x: mx, y: Y + .36, z: mz - .047, w: .19, h: .4 });
    }
    // Front: lower panel, leaning windscreen frame, glass
    k.box(HW * 2 - .1, Y - lo - .1, .06, 'main', 'paint', 0, (Y + lo) / 2 + .05, ZF - .03, 0, 0, 0, .02);
    const wh = (H - Y) / Math.cos(lean), hole = rect(-HW + .1, .06, HW - .1, wh - .16);
    k.front(rect(-HW, 0, HW, wh), [hole], .05, 'main', 'paint', 0, Y, ZF - .05, -lean); k.front(hole, null, .01, 'glass', 'glass', 0, Y, ZF - .03, -lean);
    const onGlass = (y, out = .03) => [Y + y * Math.cos(lean) + out * Math.sin(lean), ZF - y * Math.sin(lean) + out * Math.cos(lean)];
    if (S === CABS.classic) { const [y, z] = onGlass(wh / 2 - .05, .01); k.box(.06, wh - .22, .05, 'main', 'paint', 0, y, z, -lean); }
    for (const x of S === CABS.classic ? [-.75, .3] : [-.8, .05]) { const p = onGlass(.03, .025), q = onGlass(.14, .035), m = Math.cos(.2) * .62; k.bar([x, p[0], p[1]], [x + m, q[0], q[1]], .01, 'black', 'matte', 4); } // wipers
    k.box(HW * 2 - .04, H - y0 - .06, .05, 'main', 'paint', 0, (H + y0) / 2, B + .025); // rear wall
    k.box(HW * 2, .1, ZF - R - B + .04, 'main', 'paint', 0, H + .03, (ZF - R + B) / 2, 0, 0, 0, .045); // roof
    k.box(HW * 2 - .08, .06, ZF - B - .1, 'floor', 'matte', 0, y0 + .02, (ZF + B) / 2);
    // Grille and badge bar
    const gy = 1.62, gh = .62; k.box(1.5, gh, .03, 'black', 'matte', 0, gy, ZF + .012);
    for (let i = 0; i < S.grille; i++) { const y = gy - gh / 2 + (i + .5) * gh / S.grille, wide = S.lamps === 'slim' ? 1.5 - i * .05 : 1.42; k.box(wide, gh / S.grille * .42, .035, S.lamps === 'guard' ? 'grey' : 'chrome', S.lamps === 'guard' ? 'matte' : 'metal', 0, y, ZF + .035, .3); }
    if (S.lamps === 'slim') k.box(1.62, .05, .05, 'trim', 'paint', 0, gy + gh / 2 + .02, ZF + .03).box(.34, .09, .03, 'chrome', 'metal', 0, gy + .2, ZF + .065);
    // Headlamps
    for (const s of BOTH) {
      if (S.lamps === 'round') for (const [x, q] of [[.93, .125], [.93, .125]].slice(0, 1)) { k.cyl(q + .035, q + .05, .06, 16, 'chrome', 'metal', s * x, 1.36, ZF + .03, Math.PI / 2).cyl(q, q, .03, 16, 'lamp', 'head', s * x, 1.36, ZF + .06, Math.PI / 2); k.box(.2, .1, .05, 'amber', 'signal', s * .95, 1.62, ZF + .02); }
      else if (S.lamps === 'slim') { k.box(.36, .24, .07, 'black', 'matte', s * .94, 1.32, ZF + .01, 0, s * .12, 0, .03); for (const x of [.85, 1.0]) k.cyl(.065, .065, .03, 14, 'lamp', 'head', s * x, 1.35, ZF + .05, Math.PI / 2); k.box(.32, .03, .03, 'lamp', 'head', s * .94, 1.24, ZF + .045, 0, s * .12); k.box(.06, .2, .1, 'amber', 'signal', s * (HW - .02), 1.32, ZF - .03); }
      else { k.box(.38, .28, .08, 'dark', 'matte', s * .92, 1.32, ZF + .02); k.box(.17, .2, .03, 'lamp', 'head', s * .99, 1.32, ZF + .065).box(.13, .16, .03, 'lamp', 'head', s * .82, 1.32, ZF + .065); for (let i = 0; i < 4; i++) k.bar([s * (.76 + i * .105), 1.17, ZF + .11], [s * (.76 + i * .105), 1.47, ZF + .11], .009, 'steel', 'metal', 4); k.box(.14, .08, .04, 'amber', 'signal', s * .92, 1.55, ZF + .02); }
      k.cyl(.055, .055, .04, 12, 'lamp', 'head', s * .72, .8, ZF + .17, Math.PI / 2); // fog lamp
      a.lamps.push({ x: s * .93, y: 1.35, z: ZF + .1 });
    }
    // Bumper
    if (S.bumper === 'plain') k.box(2.5, .32, .2, 'trim', 'paint', 0, .82, ZF + .06, 0, 0, 0, .04).box(2.52, .06, .22, 'yellow', 'paint', 0, .72, ZF + .06);
    else if (S.bumper === 'smooth') { k.box(2.44, .42, .24, 'main', 'paint', 0, .84, ZF + .03, 0, 0, 0, .09).box(1.3, .16, .06, 'black', 'matte', 0, .88, ZF + .14).box(2.2, .06, .1, 'dark', 'matte', 0, .62, ZF + .08); }
    else { k.box(2.5, .42, .2, 'yellow', 'paint', 0, .86, ZF + .09, 0, 0, 0, .03); for (let i = 0; i < 6; i++) k.box(.13, .43, .012, 'black', 'matte', -1.02 + i * .41, .86, ZF + .192, 0, 0, -.45); for (const s of BOTH) k.torus(.07, .022, 10, 'steel', 'metal', s * .45, .7, ZF + .2); }
    k.box(.52, .13, .02, 'white', 'matte', 0, .82, ZF + (S.bumper === 'steel' ? .21 : .175)); // number plate
    // Roof furniture
    if (S === CABS.classic) { // painted crown, garland and marker lamps in the lorry-artist tradition
      k.box(2.3, .4, .7, 'trim', 'paint', 0, H + .26, ZF - .5, 0, 0, 0, .06).box(2.34, .06, .74, 'yellow', 'paint', 0, H + .48, ZF - .5).box(2.34, .05, .74, 'yellow', 'paint', 0, H + .08, ZF - .5);
      for (let i = 0; i < 5; i++) k.cyl(.045, .05, .05, 10, i % 2 ? 'amber' : 'lamp', i % 2 ? 'signal' : 'head', -.9 + i * .45, H + .53, ZF - .22);
      for (let i = 0; i < 17; i++) { const t = i / 16 * 2 - 1; k.add(new T.IcosahedronGeometry(.045, 0), i % 3 ? 'marigold' : 'red', 'matte', t * 1.05, Y - .02 - .09 * (1 - (t * 2 % 1) ** 2), ZF + .05); }
      for (const s of BOTH) for (let i = 0; i < 4; i++) k.box(.012, .13, .13, i % 2 ? 'yellow' : 'red', 'paint', s * (HW + .006), 1.76, ax - arch - .1 + .0 + i * .0 + (i - 1.5) * .0 + B * 0 + .5 * i + -.05, Math.PI / 4);
    } else {
      const [vy, vz] = onGlass(wh - .02, .16); k.box(2.3, .03, .34, 'dark', S.lamps === 'guard' ? 'matte' : 'glassdark', 0, vy, vz, .42 - lean); // sun visor
      for (let i = 0; i < 5; i++) k.box(.1, .035, .06, 'amber', 'signal', -.8 + i * .4, H + .1, ZF - R - .06);
    }
    if (S === CABS.sleeper) { k.side([[B, H + .05], [ZF - R - .25, H + .05], [ZF - R - .75, H + .42], [B, H + .62]], null, HW * 2 - .2, 'main', 'paint', HW - .1); k.box(2.02, .05, .5, 'trim', 'paint', 0, H + .3, ZF - R - .5, .66); }
    if (S === CABS.mining) { k.cyl(.05, .05, .9, 8, 'dark', 'matte', HW - .06, H - .2, B - .08).cyl(.11, .11, .16, 12, 'dark', 'matte', HW - .06, H + .3, B - .08); k.cyl(.07, .07, .09, 10, 'amber', 'signal', -.7, H + .13, B + .35); for (const x of [-.45, .45]) k.box(.24, .13, .08, 'lamp', 'head', x, H + .16, ZF - R - .18); }
    if (S !== CABS.mining) for (const x of [-.18, .18]) k.cyl(.02, .05, .4, 8, 'chrome', 'metal', x + .4, H + (S === CABS.classic ? .56 : S === CABS.sleeper ? .55 : .12), ZF - R - 1.0, Math.PI / 2); // air horns
    if (S === CABS.sleeper) for (const s of BOTH) k.box(.012, .22, 1.5, 'trim', 'paint', s * (HW + .006), 1.72, ax - .02);
    if (S === CABS.modern) for (const s of BOTH) k.box(.012, .1, 1.6, 'trim', 'paint', s * (HW + .006), 1.86, 2.9);

    // ---------- interior ----------
    const dz = ZF - .3, dy = Y - .1;
    k.box(2.24, .26, .42, 'dash', 'matte', 0, dy - .08, dz, 0, 0, 0, .06).box(2.2, .5, .2, 'dash', 'matte', 0, dy - .42, dz + .06).box(2.2, .035, .03, 'trim', 'paint', 0, dy - .1, dz - .215);
    k.box(.66, .24, .1, 'dash', 'matte', EYE_X, dy + .08, dz - .12, .42, 0, 0, .04); // instrument binnacle
    a.dials = [-.15, .15].map(x => ({ x: EYE_X + x, y: dy + .104, z: dz - .173, r: .088, tilt: .42 }));
    for (const q of a.dials) k.cyl(.1, .1, .012, 20, 'chrome', 'metal', q.x, q.y - .003, q.z + .008, .42 - Math.PI / 2);
    k.box(.3, .18, .03, 'black', 'matte', .0, dy + .0, dz - .22, .2); for (let i = 0; i < 8; i++) k.box(.045, .025, .02, ['red', 'amber', 'white', 'green'][i % 4], 'matte', -.1 + (i % 4) * .066, dy - .13 - (i > 3 ? .05 : 0), dz - .225);
    for (const x of [-1.0, .35, .95]) k.box(.17, .09, .02, 'black', 'matte', x, dy - .01, dz - .215); // vents
    k.box(.42, .1, .02, 'dark', 'matte', .65, dy - .18, dz - .215);
    a.steering = { x: EYE_X, y: dy + .1, z: dz - .42, tilt: .55 }; k.bar([EYE_X, dy + .08, dz - .4], [EYE_X, dy - .35, dz + .0], .035, 'black', 'matte', 8).bar([EYE_X, dy + .04, dz - .36], [EYE_X + .2, dy + .08, dz - .38], .009, 'black', 'matte', 5);
    const seat = (x, z) => { k.box(.5, .16, .5, 'seat', 'matte', x, y0 + .44, z, 0, 0, 0, .05).box(.5, .66, .13, 'seat', 'matte', x, y0 + .82, z - .27, -.12, 0, 0, .05).box(.26, .17, .1, 'seat', 'matte', x, y0 + 1.22, z - .33, -.12, 0, 0, .04).box(.3, .3, .34, 'black', 'matte', x, y0 + .2, z); for (const s of BOTH) k.box(.07, .13, .46, 'cream', 'matte', x + s * .2, y0 + .47, z + .015); };
    const sz = Math.max(B + .42, 2.42); seat(EYE_X, sz); seat(.56, sz);
    k.box(.42, .3, 1.1, 'floor', 'matte', 0, y0 + .16, B + .95, 0, 0, 0, .05).bar([-.12, y0 + .3, dz - .62], [-.16, y0 + .72, dz - .72], .014, 'chrome', 'metal').add(new T.SphereGeometry(.036, 8, 6), 'red', 'matte', -.16, y0 + .74, dz - .72); // gear lever
    for (const x of [-.72, -.56, -.42]) k.box(.07, .11, .02, 'steel', 'metal', x, y0 + .14, dz - .06, -.5);
    if (S === CABS.sleeper) k.box(2.2, .14, .34, 'blue', 'matte', 0, y0 + .95, B + .2, 0, 0, 0, .05);
    for (let i = 0; i < 14; i++) { const [y, z] = onGlass(wh - .2, -.09); k.add(new T.ConeGeometry(.075, .1, 4, 1), i % 2 ? 'red' : 'yellow', 'matte', -1.02 + i * .157, y, z, Math.PI); } // fringe
    const [cy, cz] = onGlass(wh - .3, -.12); k.bar([.1, cy + .1, cz], [.1, cy - .1, cz], .004, 'black', 'matte', 3).add(new T.SphereGeometry(.028, 8, 6), 'yellow', 'matte', .1, cy - .1, cz); for (let i = 0; i < 4; i++) k.cyl(.008, .003, .09, 5, 'green', 'matte', .1 + (i % 2 ? .02 : -.02), cy - .15 - i * .012, cz, 0, 0, i % 2 ? .4 : -.4); // lemon and chillies
    a.eye = { x: EYE_X, y: Math.max(y0 + 1.36, Y + .56), z: sz + .12 };
  }

  // ---------- chassis ----------
  function buildChassis(k, d, S, a) {
    const r = d.phys.radius, end = -4.25, rear = d.axles.filter(z => z < 1), h = d.phys.halfTrack || 1, y = .98;
    for (const s of BOTH) { k.box(.07, .24, ZF - end - .1, 'frame', 'matte', s * .43, y, (ZF + end) / 2, 0, 0, 0, .01); for (const o of [.11, -.11]) k.box(.13, .02, ZF - end - .1, 'frame', 'matte', s * .4, y + o, (ZF + end) / 2, 0, 0, 0, 0); }
    for (let z = end + .2; z < 3; z += 1.15) k.box(.8, .12, .1, 'frame', 'matte', 0, y, z, 0, 0, 0, .01);
    for (const z of d.axles) for (const s of BOTH) for (let i = 0; i < 4; i++) k.box(.08, .022, 1.15 - i * .22, 'grey', 'matte', s * .48, .82 - i * .026, z, 0, 0, 0, 0); // leaf springs
    k.box(.7, .6, .9, 'grey', 'matte', 0, .95, 3.1, 0, 0, 0, .06).bar([0, .82, 2.4], [0, .62, rear[0]], .055, 'steel', 'metal', 8); // engine block, propeller shaft
    const gap = d.axles.filter(z => z > 1).pop() - r - .1, free = gap - (rear[0] + r + .1), mid = (gap + rear[0] + r + .1) / 2, L = Math.min(1.1, free - .5);
    k.cyl(.27, .27, L, 16, 'steel', 'metal', -.86, .72, mid + .15, Math.PI / 2); for (const o of [-.3, .3]) k.cyl(.278, .278, .05, 16, 'dark', 'matte', -.86, .72, mid + .15 + o * L, Math.PI / 2); // fuel tank
    k.box(.42, .42, .5, 'dark', 'matte', .88, .74, mid + .3); for (const o of [0, .26]) k.cyl(.11, .11, .55, 12, 'dark', 'matte', .84, .66 + o, mid - .3, Math.PI / 2); // battery box, air tanks
    if (S !== CABS.mining) k.cyl(.1, .1, .6, 12, 'steel', 'metal', .5, .62, mid + .9 > 2.2 ? 1.9 : mid + .7, Math.PI / 2);
    for (const s of BOTH) { // side guards
      for (const o of [0, .2]) k.box(.03, .07, free - .1, 'white', 'matte', s * 1.18, .62 + o, mid); for (const q of [-.4, .4]) k.box(.05, .42, .05, 'dark', 'matte', s * 1.14, .8, mid + q * free);
      for (const z of rear) { const p = []; for (let i = 0; i <= 8; i++) { const t = Math.PI * (.08 + .84 * i / 8); p.push([z - Math.cos(t) * (r + .11), r + .1 + Math.sin(t) * (r - .02)]); } k.side([...p, ...p.slice().reverse().map(q => [q[0], q[1] + .025])], null, .56, 'dark', 'matte', s > 0 ? h + .24 : -h - .24); }
      k.box(.5, .42, .02, 'black', 'matte', s * h, .62, rear[rear.length - 1] - r - .16).box(.3, .1, .022, 'white', 'matte', s * h, .56, rear[rear.length - 1] - r - .172);
      k.box(.42, .15, .06, 'dark', 'matte', s * .88, .92, end - .03).box(.2, .1, .03, 'tail', 'tail', s * .98, .92, end - .07).box(.08, .1, .03, 'amber', 'signal', s * .82, .92, end - .07).box(.07, .1, .03, 'white', 'reverse', s * .73, .92, end - .07);
    }
    k.box(2.4, .12, .08, 'red', 'matte', 0, .62, end + .02); for (let i = 0; i < 6; i++) k.box(.2, .122, .082, 'white', 'matte', -1 + i * .4, .62, end + .019, 0, 0, 0, 0); k.box(.52, .13, .02, 'yellow', 'matte', 0, .92, end - .03);
  }

  // ---------- load bodies; modelled in truck space, tipped about `hinge` ----------
  function buildBed(k, d, a, gate) {
    const z0 = d.cab === 'sleeper' ? 1.86 : 1.9, z1 = -4.3, L = z0 - z1, m = (z0 + z1) / 2, W = 1.25, fl = d.bed === 'dumper' ? 1.31 : 1.2;
    if (d.bed === 'cargo') {
      const tall = d.wheels > 6 ? 2.95 : 2.7, n = d.wheels > 6 ? 9 : 7, slats = 4; a.heap = { y: fl + .06, z: m, w: 1.1, l: L * .44, h: tall - fl - .1 };
      k.box(W * 2, .12, L, 'wood', 'matte', 0, fl, m); for (let i = 0; i < 6; i++) k.box(.1, .1, L - .1, 'frame', 'matte', -.9 + i * .36, fl - .09, m, 0, 0, 0, 0);
      for (const s of BOTH) {
        k.box(.045, tall - fl, L, 'main', 'paint', s * (W - .03), (tall + fl) / 2, m); k.box(.1, .09, L + .06, 'yellow', 'paint', s * W, tall, m).box(.09, .12, L + .04, 'trim', 'paint', s * W, fl + .04, m);
        for (let i = 0; i <= n; i++) k.box(.09, tall - fl, .09, 'trim', 'paint', s * (W + .02), (tall + fl) / 2, z0 - .05 - i * (L - .1) / n);
        for (let j = 1; j < slats; j++) k.box(.03, .05, L, j === 2 ? 'yellow' : 'cream', 'paint', s * (W + .012), fl + j * (tall - fl) / slats, m);
        for (let i = 0; i < n; i++) { const z = z0 - .05 - (i + .5) * (L - .1) / n; k.box(.02, .19, .19, i % 2 ? 'red' : 'white', 'paint', s * (W + .012), fl + (tall - fl) * .62, z, Math.PI / 4).box(.03, .1, .1, 'yellow', 'paint', s * (W + .012), fl + (tall - fl) * .62, z, Math.PI / 4); }
      }
      k.box(W * 2, tall - fl + .25, .08, 'trim', 'paint', 0, (tall + fl) / 2 + .12, z0 - .04).box(W * 2, tall - fl, .07, 'main', 'paint', 0, (tall + fl) / 2, z1 + .035); for (const x of [-1.1, -.4, .4, 1.1]) k.box(.09, tall - fl, .05, 'trim', 'paint', x, (tall + fl) / 2, z1 - .01); k.box(W * 2 + .08, .09, .1, 'yellow', 'paint', 0, tall, z1 + .02);
      if (d.wheels > 6) { for (let i = 0; i < 5; i++) k.add(new T.TorusGeometry(W - .02, .024, 5, 14, Math.PI).scale(1, .42, 1), 'steel', 'metal', 0, tall, z0 - .4 - i * (L - .8) / 4); k.box(.3, .2, L - .5, 'green', 'matte', .0, tall + W * .42 + .08, m, 0, 0, 0, .08); } // hoops and rolled tarpaulin
      else k.cyl(.17, .17, W * 1.8, 10, 'green', 'matte', 0, tall + .3, z0 - .1, 0, 0, Math.PI / 2);
      a.board = { y: fl + (tall - fl) * .5, z: z1 - .045 }; a.bay = { y: fl + .06, z: m, w: 1.18, l: L * .48, h: tall - fl - .06, hinge: { y: 0, z: 0 } };
      return;
    }
    a.tips = true;
    if (d.bed === 'tipper') {
      const tall = d.wheels > 10 ? 2.85 : 2.65, n = d.wheels > 10 ? 9 : 7, out = .06; a.hinge = { y: fl - .06, z: z1 + .35 }; a.heap = { y: fl + .06, z: m, w: 1.06, l: L * .43, h: tall - fl - .15 };
      k.box(W * 2 - .1, .1, L, 'steel', 'matte', 0, fl, m); for (const x of [-.42, .42]) k.box(.12, .1, L - .3, 'frame', 'matte', x, fl - .08, m); for (let i = 0; i < 9; i++) k.box(W * 2 - .2, .07, .07, 'frame', 'matte', 0, fl - .06, z0 - .3 - i * (L - .6) / 8, 0, 0, 0, 0);
      const lean = Math.atan2(out, tall - fl);
      for (const s of BOTH) { k.box(.05, tall - fl + .02, L, 'main', 'paint', s * (W - .02), (tall + fl) / 2, m, 0, 0, -s * lean).box(.13, .13, L + .04, 'main', 'paint', s * (W + .02), tall, m, 0, 0, 0, .03).box(.1, .12, L, 'trim', 'paint', s * (W - .02), fl + .04, m); for (let i = 0; i <= n; i++) k.box(.09, tall - fl - .08, .1, 'main', 'paint', s * (W + .03), (tall + fl) / 2, z0 - .06 - i * (L - .14) / n, 0, 0, -s * lean, .02); k.box(.02, .1, L - .3, 'white', 'paint', s * (W + .075), fl + .28, m, 0, 0, 0, 0); for (let i = 0; i < 8; i++) k.box(.022, .1, .32, 'red', 'paint', s * (W + .076), fl + .28, z0 - .5 - i * .72, 0, 0, 0, 0); }
      k.box(W * 2, tall - fl + .3, .07, 'main', 'paint', 0, (tall + fl) / 2 + .15, z0 - .04).box(W * 2, .06, .6, 'main', 'paint', 0, tall + .3, z0 + .2, .06); for (const x of [-.8, 0, .8]) k.box(.1, tall - fl, .07, 'trim', 'paint', x, (tall + fl) / 2, z0 + .02);
      a.gate = { y: tall + .02, z: z1 + .02 }; gate.box(W * 2 - .06, tall - fl - .05, .07, 'main', 'paint', 0, (tall + fl) / 2 + .02, z1 + .04); for (const y of [.3, .75]) gate.box(W * 2 - .1, .1, .06, 'trim', 'paint', 0, fl + (tall - fl) * y + .08, z1 - .01); for (const s of BOTH) gate.rod(.05, .16, 8, 'steel', 'metal', s * (W - .05), tall + .02, z1 + .02);
      a.board = { y: fl + (tall - fl) * .58, z: z1 - .05 }; a.bay = { y: fl + .06, z: m, w: 1.18, l: L * .48, h: tall - fl - .06, hinge: a.hinge };
    } else {
      // Rock body: tapered floor, no tailgate, canopy over the cab.
      const tall = d.wheels > 10 ? 2.95 : 2.8, tail = -4.35, lip = fl + .75; a.hinge = { y: fl - .06, z: -3.75 }; a.heap = { y: fl + .1, z: -.9, w: 1.08, l: 2.35, h: tall - fl - .1 }; a.bay = { y: fl + .06, z: -.95, w: 1.18, l: 2.75, h: tall - fl - .06, hinge: a.hinge };
      const prof = [[z0, fl], [-3.3, fl], [tail, lip], [tail + .12, lip + .75], [-2.9, tall], [z0, tall]];
      for (const s of BOTH) { k.side(prof, null, .07, 'main', 'paint', s * W); k.box(.17, .15, z0 + 2.9, 'trim', 'paint', s * W, tall, (z0 - 2.9) / 2, 0, 0, 0, .03).bar([s * W, tall, -2.9], [s * W, lip + .75, tail + .12], .075, 'trim', 'paint', 6);
        for (let i = 0; i < 6; i++) k.box(.13, tall - fl - .1, .13, 'main', 'paint', s * (W + .05), (tall + fl) / 2, z0 - .12 - i * .92, 0, 0, 0, .03); k.box(.11, .13, z0 + 3.2, 'main', 'paint', s * (W + .04), fl + .45 * (tall - fl), (z0 - 3.2) / 2, 0, 0, 0, .03); k.box(.1, .14, z0 + 3.3, 'frame', 'matte', s * (W - .06), fl - .04, (z0 - 3.3) / 2); }
      k.box(W * 2 - .06, .09, z0 + 3.3, 'steel', 'matte', 0, fl, (z0 - 3.3) / 2).box(W * 2 - .06, .09, Math.hypot(tail + 3.3, lip - fl) + .06, 'steel', 'matte', 0, (fl + lip) / 2, (tail - 3.3) / 2, Math.atan2(lip - fl, -3.3 - tail));
      for (let i = 0; i < 8; i++) k.box(W * 2 - .3, .1, .1, 'frame', 'matte', 0, fl - .08, z0 - .3 - i * .68, 0, 0, 0, 0);
      const top = CABS[d.cab].top + .52; k.box(W * 2, top - fl, .09, 'main', 'paint', 0, (top + fl) / 2, z0 - .04).box(W * 2 + .04, .08, 1.5, 'main', 'paint', 0, top, z0 + .7, -.03); for (const x of [-1, -.35, .35, 1]) k.box(.1, .09, 1.45, 'trim', 'paint', x, top + .07, z0 + .7, -.03).box(.1, top - fl, .08, 'trim', 'paint', x, (top + fl) / 2, z0 + .03);
    }
    a.ram = { bottom: { y: .95, z: .9 }, top: { y: fl - .05, z: 1.55 } };
  }

  function steeringWheel(d, colours) { const k = new Solid(colours); k.torus(.235, .017, 28, 'black', 'matte', 0, 0, 0).cyl(.06, .075, .05, 14, 'dark', 'matte', 0, 0, 0, Math.PI / 2).cyl(.03, .03, .012, 12, 'trim', 'paint', 0, 0, -.032, Math.PI / 2); for (const a of [.35, Math.PI - .35, -Math.PI / 2 + .3, -Math.PI / 2 - .3]) k.bar([0, 0, 0], [Math.cos(a) * .23, Math.sin(a) * .23, 0], .011, 'dark', 'matte', 6); k.box(.05, .02, .036, 'yellow', 'matte', 0, .235, 0); return k; }

  /**
   * Builds every part of one truck. Returns Solids {body, bed, gate (empty unless a tipper), front, rear, frontAxle, rearAxle, steering} and
   * anchors {eye, steering, dials, mirrors, lamps, heap, bay (inside of the bed, for cargo.js), hinge, ram, board, tips}, in truck space.
   */
  function build(d, paint) {
    const colours = { main: paint ?? d.main, trim: paint === d.trim ? d.main : d.trim, rim: d.type === 'Cargo' ? 0xc8ccce : 0xb9a46a }, S = CABS[d.cab], a = { mirrors: [], lamps: [], halfTrack: d.phys.halfTrack || 1 };
    const body = new Solid(colours), bed = new Solid(colours), gate = new Solid(colours); buildChassis(body, d, S, a); buildCab(body, d, S, a); buildBed(bed, d, a, gate); if (d.cab === 'classic') a.crown = { y: S.top + .28, z: ZF - .14 };
    return { body, bed, gate, front: wheel(d, false, colours), rear: wheel(d, true, colours), frontAxle: axle(d, true, colours), rearAxle: axle(d, false, colours), steering: steeringWheel(d, colours), anchors: a };
  }
  return { TRUCKS, PAINTS, COL, Solid, build, physics };
};
if (typeof module !== 'undefined') module.exports = TruckModels;

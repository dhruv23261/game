// Bakes ONE skinned character out of a glTF pack into an animated, low-poly, VERTEX-COLOURED crowd model (ARB3):
//   • picks the meshes bound to one skin (a pack can hold several characters side by side)
//   • samples the loop at N frames, removes root drift, height 1 / feet 0 / centred on the hips, faces +Z
//   • vertex clustering decided ONCE on frame 0 (same topology every frame → no shimmering), per material
//   • colour per vertex sampled from the base-colour texture at its UV (cluster average)
// ARB3 = ARB1 + one RGBA byte colour per vertex (drawn by ArmyRun/VertexColorLit, GPU-instanced).
//
// usage: node bake_crowd.js <in.glb> <out.bytes> <skinIndex> <gridCells> <frames> [anim index]
const fs = require('fs'), zlib = require('zlib');
const [inFile, outFile, skinArg, gridArg, framesArg, animArg] = process.argv.slice(2);
const SKIN = +skinArg, GRID = +gridArg, FRAMES = +framesArg, ANIM = +(animArg || 0);

const b = fs.readFileSync(inFile);
const jl = b.readUInt32LE(12);
const j = JSON.parse(b.slice(20, 20 + jl).toString());
const BIN = 20 + jl + 8;
function acc(i) {
  const a = j.accessors[i], bv = j.bufferViews[a.bufferView];
  const n = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4, MAT4: 16 }[a.type];
  const cs = { 5126: 4, 5125: 4, 5123: 2, 5121: 1 }[a.componentType];
  const stride = bv.byteStride || n * cs, base = BIN + (bv.byteOffset || 0) + (a.byteOffset || 0);
  const out = new Float64Array(a.count * n);
  for (let k = 0; k < a.count; k++) for (let c = 0; c < n; c++) {
    const o = base + k * stride + c * cs; let v;
    switch (a.componentType) {
      case 5126: v = b.readFloatLE(o); break; case 5125: v = b.readUInt32LE(o); break;
      case 5123: v = b.readUInt16LE(o); if (a.normalized) v /= 65535; break;
      case 5121: v = b.readUInt8(o); if (a.normalized) v /= 255; break;
    }
    out[k * n + c] = v;
  }
  return { d: out, n, count: a.count };
}
const mul = (a, c) => { const r = new Array(16); for (let i = 0; i < 4; i++) for (let k = 0; k < 4; k++) { let s = 0; for (let m = 0; m < 4; m++) s += a[m * 4 + k] * c[i * 4 + m]; r[i * 4 + k] = s; } return r; };
function trs(t, q, s) {
  const [x, y, z, w] = q, [sx, sy, sz] = s;
  return [(1 - 2 * (y * y + z * z)) * sx, 2 * (x * y + z * w) * sx, 2 * (x * z - y * w) * sx, 0,
          2 * (x * y - z * w) * sy, (1 - 2 * (x * x + z * z)) * sy, 2 * (y * z + x * w) * sy, 0,
          2 * (x * z + y * w) * sz, 2 * (y * z - x * w) * sz, (1 - 2 * (x * x + y * y)) * sz, 0, t[0], t[1], t[2], 1];
}
const xf = (m, p) => [m[0] * p[0] + m[4] * p[1] + m[8] * p[2] + m[12], m[1] * p[0] + m[5] * p[1] + m[9] * p[2] + m[13], m[2] * p[0] + m[6] * p[1] + m[10] * p[2] + m[14]];
const parent = new Array(j.nodes.length).fill(-1);
j.nodes.forEach((n, i) => (n.children || []).forEach(c => parent[c] = i));
function worlds(over) {
  const W = new Array(j.nodes.length);
  const get = i => {
    if (W[i]) return W[i];
    const n = j.nodes[i], o = over[i] || {};
    const L = n.matrix && !over[i] ? n.matrix : trs(o.t || n.translation || [0, 0, 0], o.r || n.rotation || [0, 0, 0, 1], o.s || n.scale || [1, 1, 1]);
    return W[i] = parent[i] >= 0 ? mul(get(parent[i]), L) : L;
  };
  for (let i = 0; i < j.nodes.length; i++) get(i);
  return W;
}
function slerp(a, c, t) {
  let d = a[0] * c[0] + a[1] * c[1] + a[2] * c[2] + a[3] * c[3], cc = c;
  if (d < 0) { d = -d; cc = c.map(v => -v); }
  if (d > 0.9995) { const r = a.map((v, i) => v + (cc[i] - v) * t); const l = Math.hypot(...r); return r.map(v => v / l); }
  const th = Math.acos(d), s = Math.sin(th);
  return a.map((v, i) => v * Math.sin((1 - t) * th) / s + cc[i] * Math.sin(t * th) / s);
}
const an = j.animations[ANIM];
const chans = an.channels.map(c => { const s = an.samplers[c.sampler]; return { node: c.target.node, path: c.target.path, inp: acc(s.input).d, out: acc(s.output) }; });
let DUR = 0; chans.forEach(c => DUR = Math.max(DUR, c.inp[c.inp.length - 1]));
function sample(t) {
  const over = {};
  for (const c of chans) {
    const n = c.out.n, inp = c.inp, val = k => Array.from(c.out.d.slice(k * n, k * n + n));
    let v;
    if (t <= inp[0]) v = val(0); else if (t >= inp[inp.length - 1]) v = val(inp.length - 1);
    else { let k = 0; while (inp[k + 1] < t) k++; const f = (t - inp[k]) / (inp[k + 1] - inp[k]); const a = val(k), d = val(k + 1); v = c.path === 'rotation' ? slerp(a, d, f) : a.map((x, i) => x + (d[i] - x) * f); }
    (over[c.node] = over[c.node] || {})[c.path === 'translation' ? 't' : c.path === 'rotation' ? 'r' : 's'] = v;
  }
  return over;
}

// ── PNG decode (8-bit RGB / RGBA, non-interlaced) for colour sampling ──
function decodePng(buf) {
  let o = 8, w = 0, h = 0, ct = 0; const idat = [];
  while (o < buf.length) {
    const len = buf.readUInt32BE(o), type = buf.toString('ascii', o + 4, o + 8), data = buf.slice(o + 8, o + 8 + len);
    if (type === 'IHDR') { w = data.readUInt32BE(0); h = data.readUInt32BE(4); ct = data[9]; if (data[8] !== 8 || data[12]) throw new Error('png: only 8-bit non-interlaced'); }
    else if (type === 'IDAT') idat.push(data); else if (type === 'IEND') break;
    o += 12 + len;
  }
  const bpp = ct === 6 ? 4 : ct === 2 ? 3 : ct === 4 ? 2 : 1;
  const raw = zlib.inflateSync(Buffer.concat(idat)), stride = w * bpp, px = Buffer.alloc(h * stride);
  for (let y = 0; y < h; y++) {
    const f = raw[y * (stride + 1)], src = y * (stride + 1) + 1, dst = y * stride;
    for (let x = 0; x < stride; x++) {
      const a = x >= bpp ? px[dst + x - bpp] : 0, up = y > 0 ? px[dst - stride + x] : 0, ul = y > 0 && x >= bpp ? px[dst - stride + x - bpp] : 0;
      let v = raw[src + x];
      if (f === 1) v += a; else if (f === 2) v += up; else if (f === 3) v += (a + up) >> 1;
      else if (f === 4) { const p = a + up - ul, pa = Math.abs(p - a), pb = Math.abs(p - up), pc = Math.abs(p - ul); v += pa <= pb && pa <= pc ? a : pb <= pc ? up : ul; }
      px[dst + x] = v & 255;
    }
  }
  return { w, h, bpp, px };
}
const texCache = {};
function texOf(mat) {
  const m = j.materials[mat], ti = m && m.pbrMetallicRoughness && m.pbrMetallicRoughness.baseColorTexture ? m.pbrMetallicRoughness.baseColorTexture.index : null;
  if (ti == null) return null;
  const img = j.textures[ti].source;
  if (texCache[img] !== undefined) return texCache[img];
  const im = j.images[img], bv = j.bufferViews[im.bufferView];
  try { texCache[img] = im.mimeType === 'image/png' ? decodePng(b.slice(BIN + (bv.byteOffset || 0), BIN + (bv.byteOffset || 0) + bv.byteLength)) : null; }
  catch (e) { console.log('  texture', img, 'not decoded:', e.message); texCache[img] = null; }
  return texCache[img];
}
function colorAt(mat, u, v) {
  const t = texOf(mat), f = (j.materials[mat].pbrMetallicRoughness.baseColorFactor || [1, 1, 1, 1]);
  if (!t) return [f[0], f[1], f[2]];
  const x = Math.min(t.w - 1, Math.max(0, Math.floor((u - Math.floor(u)) * t.w))), y = Math.min(t.h - 1, Math.max(0, Math.floor((v - Math.floor(v)) * t.h)));
  const o = y * t.w * t.bpp + x * t.bpp;
  return t.bpp >= 3 ? [t.px[o] / 255, t.px[o + 1] / 255, t.px[o + 2] / 255] : [t.px[o] / 255, t.px[o] / 255, t.px[o] / 255];
}

// ── geometry of the chosen skin ──
const skin = j.skins[SKIN];
const ibm = (() => { const d = acc(skin.inverseBindMatrices).d; return skin.joints.map((_, k) => Array.from(d.slice(k * 16, k * 16 + 16))); })();
const V = []; const T = [];
j.nodes.forEach(n => {
  if (n.mesh == null || n.skin !== SKIN) return;
  for (const pr of j.meshes[n.mesh].primitives) {
    const A = pr.attributes, pos = acc(A.POSITION), uv = acc(A.TEXCOORD_0), jo = acc(A.JOINTS_0), we = acc(A.WEIGHTS_0);
    const ind = acc(pr.indices).d, base = V.length;
    for (let k = 0; k < pos.count; k++) V.push({ p: [pos.d[k * 3], pos.d[k * 3 + 1], pos.d[k * 3 + 2]], j: Array.from(jo.d.slice(k * 4, k * 4 + 4)), w: Array.from(we.d.slice(k * 4, k * 4 + 4)), c: colorAt(pr.material, uv.d[k * 2], uv.d[k * 2 + 1]), m: pr.material });
    for (let t = 0; t < ind.length; t += 3) T.push([base + ind[t], base + ind[t + 1], base + ind[t + 2]]);
  }
});
const hips = skin.joints.find(i => /hips|pelvis/i.test(j.nodes[i].name || '')) ?? skin.joints[0];
function pose(t) {
  const W = worlds(sample(t));
  const jm = skin.joints.map((jn, k) => mul(W[jn], ibm[k]));
  const P = V.map(v => { const p = [0, 0, 0]; for (let k = 0; k < 4; k++) { const w = v.w[k]; if (w <= 0) continue; const q = xf(jm[v.j[k]], v.p); p[0] += q[0] * w; p[1] += q[1] * w; p[2] += q[2] * w; } return [-p[0], p[1], p[2]]; });   // Unity: mirror x
  return { P, hip: [-W[hips][12], W[hips][14]] };
}
const frames = []; for (let f = 0; f < FRAMES; f++) frames.push(pose(DUR * f / FRAMES));
// normalise on frame 0, pin the hips (no drift), centre on the hips
const P0 = frames[0].P; let mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9];
P0.forEach(p => { for (let a = 0; a < 3; a++) { mn[a] = Math.min(mn[a], p[a]); mx[a] = Math.max(mx[a], p[a]); } });
const H = mx[1] - mn[1];
frames.forEach(fr => fr.P.forEach(p => { p[0] = (p[0] - fr.hip[0]) / H; p[1] = (p[1] - mn[1]) / H; p[2] = (p[2] - fr.hip[1]) / H; }));

// ── clustering decided on frame 0 ──
const cell = 1 / GRID, key = new Map(), clusterOf = new Int32Array(V.length), members = [];
V.forEach((v, i) => {
  const p = frames[0].P[i];
  const k = v.m + ':' + Math.floor(p[0] / cell) + ',' + Math.floor(p[1] / cell) + ',' + Math.floor(p[2] / cell);
  let c = key.get(k); if (c == null) { c = members.length; key.set(k, c); members.push([]); }
  clusterOf[i] = c; members[c].push(i);
});
const tris = []; const seen = new Set();
for (const t of T) {
  const a = clusterOf[t[0]], c1 = clusterOf[t[2]], c2 = clusterOf[t[1]];   // glTF CCW → Unity: swap 1/2
  if (a === c1 || c1 === c2 || a === c2) continue;
  const k = [a, c1, c2].sort((x, y) => x - y).join(',');
  if (seen.has(k)) continue; seen.add(k); tris.push([a, c1, c2]);
}
const NC = members.length;
const colors = members.map(ms => { const c = [0, 0, 0]; ms.forEach(i => { c[0] += V[i].c[0]; c[1] += V[i].c[1]; c[2] += V[i].c[2]; }); return c.map(x => Math.min(255, Math.round(x / ms.length * 255))); });
const framePos = frames.map(fr => members.map(ms => { const q = [0, 0, 0]; ms.forEach(i => { q[0] += fr.P[i][0]; q[1] += fr.P[i][1]; q[2] += fr.P[i][2]; }); return q.map(x => x / ms.length); }));
const frameNor = framePos.map(P => {
  const N = P.map(() => [0, 0, 0]);
  for (const [a, c, d] of tris) {
    const u = [P[c][0] - P[a][0], P[c][1] - P[a][1], P[c][2] - P[a][2]], w = [P[d][0] - P[a][0], P[d][1] - P[a][1], P[d][2] - P[a][2]];
    const n = [u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0]];
    for (const i of [a, c, d]) { N[i][0] += n[0]; N[i][1] += n[1]; N[i][2] += n[2]; }
  }
  return N.map(n => { const l = Math.hypot(...n) || 1; return n.map(x => x / l); });
});
let lim = 0; framePos.forEach(P => P.forEach(p => p.forEach(x => lim = Math.max(lim, Math.abs(x)))));
console.log(`skin ${SKIN}: ${T.length} → ${tris.length} tris, ${NC} verts, ${FRAMES} frames over ${DUR.toFixed(2)} s, max extent ${lim.toFixed(2)}`);

// ── write ARB3 ──
const parts = [], i32 = v => { const x = Buffer.alloc(4); x.writeInt32LE(v); parts.push(x); }, f32 = v => { const x = Buffer.alloc(4); x.writeFloatLE(v); parts.push(x); };
parts.push(Buffer.from('ARB3'));
i32(1); f32(1); f32(1); f32(1); f32(1);           // one material (white): colour lives in the vertices
i32(NC);
{ const x = Buffer.alloc(NC * 4); colors.forEach((c, i) => { x[i * 4] = c[0]; x[i * 4 + 1] = c[1]; x[i * 4 + 2] = c[2]; x[i * 4 + 3] = 255; }); parts.push(x); }
{ const idx = tris.flat(); i32(idx.length); const x = Buffer.alloc(idx.length * 4); idx.forEach((v, k) => x.writeInt32LE(v, k * 4)); parts.push(x); }
i32(1);
{ const nm = Buffer.from('Walk'); i32(nm.length); parts.push(nm); f32(DUR); parts.push(Buffer.from([1])); i32(FRAMES); }
const q16 = v => Math.max(-32767, Math.min(32767, Math.round(v * 16000))), q8 = v => Math.max(-127, Math.min(127, Math.round(v * 127)));
for (let f = 0; f < FRAMES; f++) {
  const x = Buffer.alloc(NC * 9);
  framePos[f].forEach((p, i) => { x.writeInt16LE(q16(p[0]), i * 6); x.writeInt16LE(q16(p[1]), i * 6 + 2); x.writeInt16LE(q16(p[2]), i * 6 + 4); });
  frameNor[f].forEach((n, i) => { x.writeInt8(q8(n[0]), NC * 6 + i * 3); x.writeInt8(q8(n[1]), NC * 6 + i * 3 + 1); x.writeInt8(q8(n[2]), NC * 6 + i * 3 + 2); });
  parts.push(x);
}
const out = Buffer.concat(parts); fs.writeFileSync(outFile, out);
console.log(`  wrote ${outFile} ${(out.length / 1024).toFixed(0)} KB`);

// ── preview: frames 0 and FRAMES/2, front + side, vertex colours ──
if (process.env.PREVIEW) {
  const S = 160, picks = [0, FRAMES >> 1], Wd = S * 2 * picks.length, img = Buffer.alloc(Wd * S * 3, 40), zb = new Float32Array(Wd * S).fill(-1e9);
  picks.forEach((fi, pi) => [0, 1].forEach(view => {
    const P = framePos[fi], N = frameNor[fi], ox = (pi * 2 + view) * S;
    for (const t of tris) {
      const q = t.map(i => { const p = P[i]; return view ? [(p[2] * 0.9 + 0.5) * S + ox, (1 - p[1] * 0.9 - 0.05) * S, -p[0]] : [(-p[0] * 0.9 + 0.5) * S + ox, (1 - p[1] * 0.9 - 0.05) * S, p[2]]; });
      const n = N[t[0]], sh = Math.max(0.3, view ? -n[0] * 0.7 + 0.3 : n[2] * 0.7 + 0.3), col = colors[t[0]];
      const ar = (q[1][0] - q[0][0]) * (q[2][1] - q[0][1]) - (q[2][0] - q[0][0]) * (q[1][1] - q[0][1]); if (Math.abs(ar) < 1e-6) continue;
      for (let y = Math.max(0, Math.floor(Math.min(q[0][1], q[1][1], q[2][1]))); y <= Math.min(S - 1, Math.ceil(Math.max(q[0][1], q[1][1], q[2][1]))); y++)
        for (let x = Math.max(ox, Math.floor(Math.min(q[0][0], q[1][0], q[2][0]))); x <= Math.min(ox + S - 1, Math.ceil(Math.max(q[0][0], q[1][0], q[2][0]))); x++) {
          const a = ((q[1][0] - x) * (q[2][1] - y) - (q[2][0] - x) * (q[1][1] - y)) / ar, c = ((q[2][0] - x) * (q[0][1] - y) - (q[0][0] - x) * (q[2][1] - y)) / ar, d = 1 - a - c;
          if (a < 0 || c < 0 || d < 0) continue; const z = a * q[0][2] + c * q[1][2] + d * q[2][2]; if (z <= zb[y * Wd + x]) continue; zb[y * Wd + x] = z;
          const o = ((S - 1 - y) * Wd + x) * 3; img[o] = col[2] * sh; img[o + 1] = col[1] * sh; img[o + 2] = col[0] * sh;
        }
    }
  }));
  const hd = Buffer.alloc(54); hd.write('BM'); hd.writeUInt32LE(54 + img.length, 2); hd.writeUInt32LE(54, 10); hd.writeUInt32LE(40, 14); hd.writeInt32LE(Wd, 18); hd.writeInt32LE(S, 22); hd.writeUInt16LE(1, 26); hd.writeUInt16LE(24, 28); hd.writeUInt32LE(img.length, 34);
  fs.writeFileSync(process.env.PREVIEW, Buffer.concat([hd, img]));
}

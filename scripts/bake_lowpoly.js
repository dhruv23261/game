// Bakes a STATIC glTF .glb into a low-poly, vertex-coloured ARB1 model for big crowds (GPU instancing, one
// material): every material becomes one flat colour (texture average × baseColorFactor), and the mesh is
// simplified by vertex clustering on a grid (per material, so colours never bleed). Height 1, feet 0, +Z front.
//
// usage: node bake_lowpoly.js <in.glb> <out.bytes> <gridCells> '<{"imageIndex":[r,g,b] sRGB 0..1}>' ['<{"materialIndex":[r,g,b]}>']
const fs = require('fs');
const [inFile, outFile, gridArg, imgJson, overrideJson] = process.argv.slice(2);
const OVR = JSON.parse(overrideJson || '{}');   // {materialIndex: [r,g,b] sRGB} — punchier colours for tiny crowd models
const GRID = +(gridArg || 24);
const IMG = JSON.parse(imgJson || '{}');

const b = fs.readFileSync(inFile);
const jl = b.readUInt32LE(12);
const j = JSON.parse(b.slice(20, 20 + jl).toString());
const BIN = 20 + jl + 8;
function acc(i) {
  const a = j.accessors[i], bv = j.bufferViews[a.bufferView];
  const n = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4 }[a.type];
  const cs = { 5126: 4, 5125: 4, 5123: 2, 5121: 1 }[a.componentType];
  const stride = bv.byteStride || n * cs, base = BIN + (bv.byteOffset || 0) + (a.byteOffset || 0);
  const out = new Float64Array(a.count * n);
  for (let k = 0; k < a.count; k++) for (let c = 0; c < n; c++) {
    const o = base + k * stride + c * cs;
    out[k * n + c] = a.componentType === 5126 ? b.readFloatLE(o) : a.componentType === 5125 ? b.readUInt32LE(o) : a.componentType === 5123 ? b.readUInt16LE(o) : b.readUInt8(o);
  }
  return { d: out, n, count: a.count };
}
function mul(a, c) { const r = new Array(16); for (let i = 0; i < 4; i++) for (let k = 0; k < 4; k++) { let s = 0; for (let m = 0; m < 4; m++) s += a[m * 4 + k] * c[i * 4 + m]; r[i * 4 + k] = s; } return r; }
function trs(t, q, s) {
  const [x, y, z, w] = q, [sx, sy, sz] = s;
  return [(1 - 2 * (y * y + z * z)) * sx, 2 * (x * y + z * w) * sx, 2 * (x * z - y * w) * sx, 0,
          2 * (x * y - z * w) * sy, (1 - 2 * (x * x + z * z)) * sy, 2 * (y * z + x * w) * sy, 0,
          2 * (x * z + y * w) * sz, 2 * (y * z - x * w) * sz, (1 - 2 * (x * x + y * y)) * sz, 0, t[0], t[1], t[2], 1];
}
const xf = (m, p) => [m[0] * p[0] + m[4] * p[1] + m[8] * p[2] + m[12], m[1] * p[0] + m[5] * p[1] + m[9] * p[2] + m[13], m[2] * p[0] + m[6] * p[1] + m[10] * p[2] + m[14]];
const parent = new Array(j.nodes.length).fill(-1);
j.nodes.forEach((n, i) => (n.children || []).forEach(c => parent[c] = i));
const W = [];
const world = i => W[i] || (W[i] = (() => { const n = j.nodes[i]; const L = n.matrix ? n.matrix : trs(n.translation || [0, 0, 0], n.rotation || [0, 0, 0, 1], n.scale || [1, 1, 1]); return parent[i] >= 0 ? mul(world(parent[i]), L) : L; })());
const toSrgb = v => v <= 0.0031308 ? v * 12.92 : 1.055 * Math.pow(v, 1 / 2.4) - 0.055;

// material colours
const matCol = j.materials.map((m, i) => {
  const p = m.pbrMetallicRoughness || {};
  const f = (p.baseColorFactor || [1, 1, 1, 1]).slice(0, 3).map(toSrgb);
  if (p.baseColorTexture) {
    const img = j.textures[p.baseColorTexture.index].source;
    const t = IMG[img] || [0.8, 0.8, 0.8];
    return t.map((v, k) => v * f[k]);
  }
  return f;
});
Object.keys(OVR).forEach(k => matCol[+k] = OVR[k]);
console.log('material colours', matCol.map(c => c.map(v => v.toFixed(2)).join(',')).join(' | '));

// world-space triangles (Unity coords: x mirrored, winding swapped)
const tris = [];   // {p:[3][3], m}
j.nodes.forEach((n, ni) => {
  if (n.mesh == null) return;
  const M = world(ni);
  for (const pr of j.meshes[n.mesh].primitives) {
    const pos = acc(pr.attributes.POSITION);
    const ind = pr.indices != null ? acc(pr.indices).d : Float64Array.from({ length: pos.count }, (_, k) => k);
    const P = k => { const q = xf(M, [pos.d[k * 3], pos.d[k * 3 + 1], pos.d[k * 3 + 2]]); return [-q[0], q[1], q[2]]; };
    for (let t = 0; t < ind.length; t += 3) tris.push({ p: [P(ind[t]), P(ind[t + 2]), P(ind[t + 1])], m: pr.material || 0 });
  }
});
let mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9];
tris.forEach(t => t.p.forEach(p => { for (let a = 0; a < 3; a++) { mn[a] = Math.min(mn[a], p[a]); mx[a] = Math.max(mx[a], p[a]); } }));
const H = mx[1] - mn[1], cx = (mn[0] + mx[0]) / 2, cz = (mn[2] + mx[2]) / 2;
tris.forEach(t => t.p.forEach(p => { p[0] = (p[0] - cx) / H; p[1] = (p[1] - mn[1]) / H; p[2] = (p[2] - cz) / H; }));
console.log('source tris', tris.length, 'size (h=1) w', ((mx[0] - mn[0]) / H).toFixed(2), 'd', ((mx[2] - mn[2]) / H).toFixed(2));

// vertex clustering (per material)
const cell = 1 / GRID;
const clusters = new Map();   // key -> {sum, n, idx}
const key = (p, m) => m + ':' + Math.floor(p[0] / cell) + ',' + Math.floor(p[1] / cell) + ',' + Math.floor(p[2] / cell);
const outTris = new Map();    // dedupe
for (const t of tris) {
  const ks = t.p.map(p => key(p, t.m));
  if (ks[0] === ks[1] || ks[1] === ks[2] || ks[0] === ks[2]) continue;
  ks.forEach((k, i) => { let c = clusters.get(k); if (!c) clusters.set(k, c = { s: [0, 0, 0], n: 0 }); c.s[0] += t.p[i][0]; c.s[1] += t.p[i][1]; c.s[2] += t.p[i][2]; c.n++; });
  const sorted = [...ks].sort().join('|');
  if (!outTris.has(sorted)) outTris.set(sorted, { k: ks, m: t.m });
}
// vertices
const vIndex = new Map(); const V = [];
for (const [k, c] of clusters) { vIndex.set(k, V.length); V.push([c.s[0] / c.n, c.s[1] / c.n, c.s[2] / c.n]); }
const N = V.map(() => [0, 0, 0]);
const T = [...outTris.values()].map(t => ({ v: t.k.map(k => vIndex.get(k)), m: t.m }));
for (const t of T) {
  const [a, c, d] = t.v.map(i => V[i]);
  const u = [c[0] - a[0], c[1] - a[1], c[2] - a[2]], w = [d[0] - a[0], d[1] - a[1], d[2] - a[2]];
  // Unity front faces are clockwise: for (a,b,c) the outward normal is cross(b-a, c-a)
  const n = [u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0]];
  t.v.forEach(i => { N[i][0] += n[0]; N[i][1] += n[1]; N[i][2] += n[2]; });
}
N.forEach(n => { const l = Math.hypot(...n) || 1; n[0] /= l; n[1] /= l; n[2] /= l; });
const mats = [...new Set(T.map(t => t.m))].sort((a, c) => a - c);
console.log('low-poly verts', V.length, 'tris', T.length, 'materials', mats.length);

// write ARB1
const parts = [];
const i32 = v => { const x = Buffer.alloc(4); x.writeInt32LE(v); parts.push(x); };
const f32 = v => { const x = Buffer.alloc(4); x.writeFloatLE(v); parts.push(x); };
parts.push(Buffer.from('ARB1'));
i32(mats.length);
mats.forEach(m => { matCol[m].forEach(f32); f32(1); });
i32(V.length);
mats.forEach(m => { const idx = []; T.filter(t => t.m === m).forEach(t => idx.push(...t.v)); i32(idx.length); const x = Buffer.alloc(idx.length * 4); idx.forEach((v, k) => x.writeInt32LE(v, k * 4)); parts.push(x); });
i32(1);
{ const nm = Buffer.from('Idle'); i32(nm.length); parts.push(nm); f32(0); parts.push(Buffer.from([1])); i32(1); }
const fb = Buffer.alloc(V.length * 9);
const q16 = v => Math.max(-32767, Math.min(32767, Math.round(v * 16000)));
const q8 = v => Math.max(-127, Math.min(127, Math.round(v * 127)));
V.forEach((p, i) => { fb.writeInt16LE(q16(p[0]), i * 6); fb.writeInt16LE(q16(p[1]), i * 6 + 2); fb.writeInt16LE(q16(p[2]), i * 6 + 4); });
N.forEach((n, i) => { fb.writeInt8(q8(n[0]), V.length * 6 + i * 3); fb.writeInt8(q8(n[1]), V.length * 6 + i * 3 + 1); fb.writeInt8(q8(n[2]), V.length * 6 + i * 3 + 2); });
parts.push(fb);
const out = Buffer.concat(parts);
fs.writeFileSync(outFile, out);
console.log('wrote', outFile, (out.length / 1024).toFixed(1), 'KB');

// preview (front + side) → BMP
if (process.env.PREVIEW) {
  const S = 200, Wd = S * 2, img = Buffer.alloc(Wd * S * 3, 40), zb = new Float32Array(Wd * S).fill(-1e9);
  [0, 1].forEach(view => T.forEach(t => {
    const pts = t.v.map(i => V[i]);
    const q = pts.map(p => view === 0 ? [(-p[0] * 0.9 + 0.5) * S + view * S, (1 - p[1] * 0.9 - 0.05) * S, p[2]] : [(p[2] * 0.9 + 0.5) * S + S, (1 - p[1] * 0.9 - 0.05) * S, -p[0]]);
    const nn = N[t.v[0]], col = matCol[t.m], sh = Math.max(0.25, view === 0 ? nn[2] : -nn[0]);
    const area = (q[1][0] - q[0][0]) * (q[2][1] - q[0][1]) - (q[2][0] - q[0][0]) * (q[1][1] - q[0][1]);
    if (Math.abs(area) < 1e-6) return;
    for (let y = Math.max(0, Math.floor(Math.min(q[0][1], q[1][1], q[2][1]))); y <= Math.min(S - 1, Math.ceil(Math.max(q[0][1], q[1][1], q[2][1]))); y++)
      for (let x = Math.max(0, Math.floor(Math.min(q[0][0], q[1][0], q[2][0]))); x <= Math.min(Wd - 1, Math.ceil(Math.max(q[0][0], q[1][0], q[2][0]))); x++) {
        const w0 = ((q[1][0] - x) * (q[2][1] - y) - (q[2][0] - x) * (q[1][1] - y)) / area, w1 = ((q[2][0] - x) * (q[0][1] - y) - (q[0][0] - x) * (q[2][1] - y)) / area, w2 = 1 - w0 - w1;
        if (w0 < 0 || w1 < 0 || w2 < 0) continue;
        const z = w0 * q[0][2] + w1 * q[1][2] + w2 * q[2][2];
        if (z <= zb[y * Wd + x]) continue; zb[y * Wd + x] = z;
        const o = ((S - 1 - y) * Wd + x) * 3;
        img[o] = Math.round(255 * col[2] * sh); img[o + 1] = Math.round(255 * col[1] * sh); img[o + 2] = Math.round(255 * col[0] * sh);
      }
  }));
  const hdr = Buffer.alloc(54); hdr.write('BM'); hdr.writeUInt32LE(54 + img.length, 2); hdr.writeUInt32LE(54, 10); hdr.writeUInt32LE(40, 14);
  hdr.writeInt32LE(Wd, 18); hdr.writeInt32LE(S, 22); hdr.writeUInt16LE(1, 26); hdr.writeUInt16LE(24, 28); hdr.writeUInt32LE(img.length, 34);
  fs.writeFileSync(process.env.PREVIEW, Buffer.concat([hdr, img]));
}

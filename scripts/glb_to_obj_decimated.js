// glTF .glb → OBJ (+MTL +texture) for Mixamo, with UV-preserving vertex-clustering decimation per mesh.
// Vertices merge only when they share a position cell AND a UV cell, so texture seams survive.
// Output: 180 units tall (human scale), feet on 0, centred, Y up, facing +Z (glTF and OBJ share handedness).
//
// usage: node glb_to_obj_decimated.js <in.glb> <outDir> <Name> '<{"meshIndex": gridCells, ...}>'
//   gridCells per mesh: cells across the model height (0 = keep that mesh as is)
const fs = require('fs'), path = require('path');
const [inFile, outDir, NAME, gridJson] = process.argv.slice(2);
const GRID = JSON.parse(gridJson || '{}');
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
const xv = (m, p) => [m[0] * p[0] + m[4] * p[1] + m[8] * p[2], m[1] * p[0] + m[5] * p[1] + m[9] * p[2], m[2] * p[0] + m[6] * p[1] + m[10] * p[2]];
const parent = new Array(j.nodes.length).fill(-1);
j.nodes.forEach((n, i) => (n.children || []).forEach(c => parent[c] = i));
const W = [];
const world = i => W[i] || (W[i] = (() => { const n = j.nodes[i]; const L = n.matrix ? n.matrix : trs(n.translation || [0, 0, 0], n.rotation || [0, 0, 0, 1], n.scale || [1, 1, 1]); return parent[i] >= 0 ? mul(world(parent[i]), L) : L; })());

// gather triangles per mesh in world space
const meshes = [];
j.nodes.forEach((n, ni) => {
  if (n.mesh == null) return;
  const M = world(ni);
  for (const pr of j.meshes[n.mesh].primitives) {
    const pos = acc(pr.attributes.POSITION), nor = acc(pr.attributes.NORMAL), uv = acc(pr.attributes.TEXCOORD_0);
    const ind = pr.indices != null ? acc(pr.indices).d : Float64Array.from({ length: pos.count }, (_, k) => k);
    const V = []; for (let k = 0; k < pos.count; k++) V.push({ p: xf(M, [pos.d[k * 3], pos.d[k * 3 + 1], pos.d[k * 3 + 2]]), n: xv(M, [nor.d[k * 3], nor.d[k * 3 + 1], nor.d[k * 3 + 2]]), t: [uv.d[k * 2], uv.d[k * 2 + 1]] });
    meshes.push({ mesh: n.mesh, mat: pr.material, V, I: Array.from(ind) });
  }
});
let mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9];
meshes.forEach(m => m.V.forEach(v => { for (let a = 0; a < 3; a++) { mn[a] = Math.min(mn[a], v.p[a]); mx[a] = Math.max(mx[a], v.p[a]); } }));
const H = mx[1] - mn[1], cx = (mn[0] + mx[0]) / 2, cz = (mn[2] + mx[2]) / 2, S = 180 / H;
const norm = p => [(p[0] - cx) / H, (p[1] - mn[1]) / H, (p[2] - cz) / H];

const outV = [], outT = [], outN = [], faces = [];   // faces: [mat, a, b, c] (1-based)
let srcTris = 0;
for (const m of meshes) {
  srcTris += m.I.length / 3;
  const g = GRID[m.mesh] || 0;
  const base = outV.length;
  if (!g) {
    m.V.forEach(v => { outV.push(norm(v.p)); outT.push(v.t); outN.push(v.n); });
    for (let t = 0; t < m.I.length; t += 3) faces.push([m.mat, base + m.I[t] + 1, base + m.I[t + 1] + 1, base + m.I[t + 2] + 1]);
    continue;
  }
  const cell = 1 / g, uvCell = 1 / 64;
  const map = new Map(), clusters = [];
  const keyOf = v => { const p = norm(v.p); return Math.floor(p[0] / cell) + ',' + Math.floor(p[1] / cell) + ',' + Math.floor(p[2] / cell) + '|' + Math.floor(v.t[0] / uvCell) + ',' + Math.floor(v.t[1] / uvCell); };
  const vid = m.V.map(v => {
    const k = keyOf(v); let c = map.get(k);
    if (c == null) { c = clusters.length; map.set(k, c); clusters.push({ p: [0, 0, 0], t: [0, 0], n: [0, 0, 0], k: 0 }); }
    const C = clusters[c], p = norm(v.p);
    C.p[0] += p[0]; C.p[1] += p[1]; C.p[2] += p[2]; C.t[0] += v.t[0]; C.t[1] += v.t[1]; C.n[0] += v.n[0]; C.n[1] += v.n[1]; C.n[2] += v.n[2]; C.k++;
    return c;
  });
  clusters.forEach(C => { outV.push(C.p.map(x => x / C.k)); outT.push(C.t.map(x => x / C.k)); const l = Math.hypot(...C.n) || 1; outN.push(C.n.map(x => x / l)); });
  const seen = new Set();
  for (let t = 0; t < m.I.length; t += 3) {
    const a = vid[m.I[t]], c = vid[m.I[t + 1]], d = vid[m.I[t + 2]];
    if (a === c || c === d || a === d) continue;
    const key = [a, c, d].sort((x, y) => x - y).join(',');
    if (seen.has(key)) continue; seen.add(key);
    faces.push([m.mat, base + a + 1, base + c + 1, base + d + 1]);
  }
}
// textures
fs.mkdirSync(outDir, { recursive: true });
const mtl = [], matNames = {};
for (const m of meshes) {
  if (matNames[m.mat] != null) continue;
  const mat = j.materials[m.mat] || {};
  const name = `${NAME}_m${m.mat}`; matNames[m.mat] = name;
  mtl.push(`newmtl ${name}`, 'Kd 1 1 1', 'Ka 0 0 0', 'Ks 0 0 0');
  let ti = mat.pbrMetallicRoughness && mat.pbrMetallicRoughness.baseColorTexture ? mat.pbrMetallicRoughness.baseColorTexture.index : null;
  const sg = mat.extensions && mat.extensions.KHR_materials_pbrSpecularGlossiness;
  if (ti == null && sg && sg.diffuseTexture) ti = sg.diffuseTexture.index;
  if (ti != null) {
    const im = j.images[j.textures[ti].source], bv = j.bufferViews[im.bufferView];
    const file = `${name}${im.mimeType === 'image/png' ? '.png' : '.jpg'}`;
    fs.writeFileSync(path.join(outDir, file), b.slice(BIN + (bv.byteOffset || 0), BIN + (bv.byteOffset || 0) + bv.byteLength));
    mtl.push(`map_Kd ${file}`);
  }
  mtl.push('');
}
const L = [`# ${NAME} for Mixamo (decimated, 180 units tall, faces +Z)`, `mtllib ${NAME}.mtl`, `o ${NAME}`];
outV.forEach(p => L.push(`v ${(p[0] * 180).toFixed(4)} ${(p[1] * 180).toFixed(4)} ${(p[2] * 180).toFixed(4)}`));
outT.forEach(t => L.push(`vt ${t[0].toFixed(5)} ${(1 - t[1]).toFixed(5)}`));
outN.forEach(n => L.push(`vn ${n[0].toFixed(4)} ${n[1].toFixed(4)} ${n[2].toFixed(4)}`));
let cur = null;
for (const f of faces) {
  if (f[0] !== cur) { cur = f[0]; L.push(`usemtl ${matNames[cur]}`); }
  L.push(`f ${f[1]}/${f[1]}/${f[1]} ${f[2]}/${f[2]}/${f[2]} ${f[3]}/${f[3]}/${f[3]}`);
}
fs.writeFileSync(path.join(outDir, NAME + '.obj'), L.join('\n') + '\n');
fs.writeFileSync(path.join(outDir, NAME + '.mtl'), mtl.join('\n'));
console.log(`${NAME}: ${srcTris} → ${faces.length} triangles, ${outV.length} verts`);

// Sketchfab GLB -> light OBJ part(s) + resized textures for Unity (no glTF package in the project).
//
// usage: node glb_to_lite_obj.js <in.glb> <outDir> <Name> <ratio 0..1> <texSize> [part=meshNameRegex ...] [--split-pieces] [--scale s]
//   * world transforms are baked; units are scaled by --scale (Sketchfab cm models: 0.01)
//   * every mesh whose name matches a part regex goes to <Name>_<part>.obj (first match wins), the rest to <Name>.obj
//   * one "o <material>" object per material (Unity: one child per material, named after it)
//   * each material's baseColor (and normal) texture -> <Name>_<material>.jpg / _N.jpg at <texSize> (png if alpha blend)
//   * --parts-only: keep only meshes matching a part regex
//   * --split-pieces: instead of one object per material, one "o Piece_<i>" per spatial cluster (kit sheets)
//   * triangles are simplified with meshoptimizer to <ratio> of the original (UV seams kept)
// Needs: npm install meshoptimizer@0.22.0 pngjs jpeg-js   (NODE_PATH may point at the folder that has them)
const fs = require('fs'), path = require('path');
const { MeshoptSimplifier } = require('meshoptimizer');
const { PNG } = require('pngjs');
const jpeg = require('jpeg-js');

const args = process.argv.slice(2);
const [inF, outDir, NAME, RATIO, TEX] = args;
const parts = args.slice(5).filter(a => a.includes('=') && !a.startsWith('--')).map(a => { const [n, r] = a.split('='); return { n, re: new RegExp(r) }; });
const SPLIT = args.includes('--split-pieces');
const PARTS_ONLY = args.includes('--parts-only');   // drop every mesh that matches no part (e.g. the car in a bridge scene)
const SCALE = args.includes('--scale') ? +args[args.indexOf('--scale') + 1] : 1;

const b = fs.readFileSync(inF);
const jl = b.readUInt32LE(12);
const j = JSON.parse(b.slice(20, 20 + jl).toString('utf8'));
const BIN = 20 + jl + 8;
const CT = { 5120: Int8Array, 5121: Uint8Array, 5122: Int16Array, 5123: Uint16Array, 5125: Uint32Array, 5126: Float32Array };
const NC = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4, MAT4: 16 };
function acc(i) {
  const a = j.accessors[i], bv = j.bufferViews[a.bufferView], T = CT[a.componentType], n = NC[a.type];
  const stride = bv.byteStride || T.BYTES_PER_ELEMENT * n, off = BIN + (bv.byteOffset || 0) + (a.byteOffset || 0);
  const out = new Float64Array(a.count * n);
  for (let k = 0; k < a.count; k++) for (let c = 0; c < n; c++) {
    const p = off + k * stride + c * T.BYTES_PER_ELEMENT;
    let v;
    switch (a.componentType) {
      case 5126: v = b.readFloatLE(p); break; case 5125: v = b.readUInt32LE(p); break;
      case 5123: v = b.readUInt16LE(p); if (a.normalized) v /= 65535; break; case 5121: v = b.readUInt8(p); if (a.normalized) v /= 255; break;
      case 5122: v = b.readInt16LE(p); if (a.normalized) v = Math.max(v / 32767, -1); break; default: v = b.readInt8(p);
    }
    out[k * n + c] = v;
  }
  return out;
}
// ── matrices (column-major like glTF) ──
const I4 = () => [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
function mul(a, c) { const o = new Array(16).fill(0); for (let r = 0; r < 4; r++) for (let k = 0; k < 4; k++) for (let x = 0; x < 4; x++) o[k * 4 + r] += a[x * 4 + r] * c[k * 4 + x]; return o; }
function trs(n) {
  if (n.matrix) return n.matrix.slice();
  const [x, y, z, w] = n.rotation || [0, 0, 0, 1], [sx, sy, sz] = n.scale || [1, 1, 1], [tx, ty, tz] = n.translation || [0, 0, 0];
  return [(1 - 2 * (y * y + z * z)) * sx, (2 * (x * y + z * w)) * sx, (2 * (x * z - y * w)) * sx, 0,
          (2 * (x * y - z * w)) * sy, (1 - 2 * (x * x + z * z)) * sy, (2 * (y * z + x * w)) * sy, 0,
          (2 * (x * z + y * w)) * sz, (2 * (y * z - x * w)) * sz, (1 - 2 * (x * x + y * y)) * sz, 0, tx, ty, tz, 1];
}
const xf = (m, x, y, z) => [m[0] * x + m[4] * y + m[8] * z + m[12], m[1] * x + m[5] * y + m[9] * z + m[13], m[2] * x + m[6] * y + m[10] * z + m[14]];

// ── gather triangles per (part, material) ──
const groups = new Map();   // key part|mat -> {P:[], U:[], I:[]}
function walk(ni, parent) {
  const n = j.nodes[ni], m = mul(parent, trs(n));
  if (n.mesh !== undefined) {
    const mesh = j.meshes[n.mesh];
    const hit = parts.find(p => p.re.test(mesh.name || ''));
    const part = hit ? hit.n : '';
    if (PARTS_ONLY && !hit) { for (const c of n.children || []) walk(c, m); return; }
    for (const pr of mesh.primitives) {
      if ((pr.mode === undefined ? 4 : pr.mode) !== 4) continue;
      const mat = pr.material !== undefined ? (j.materials[pr.material].name || 'Mat' + pr.material) : 'Default';
      const key = part + '|' + mat;
      if (!groups.has(key)) groups.set(key, { part, mat, mi: pr.material, P: [], U: [], I: [] });
      const g = groups.get(key), base = g.P.length / 3;
      const P = acc(pr.attributes.POSITION), U = pr.attributes.TEXCOORD_0 !== undefined ? acc(pr.attributes.TEXCOORD_0) : null;
      for (let k = 0; k < P.length / 3; k++) {
        const w = xf(m, P[k * 3], P[k * 3 + 1], P[k * 3 + 2]);
        g.P.push(w[0] * SCALE, w[1] * SCALE, w[2] * SCALE);
        g.U.push(U ? U[k * 2] : 0, U ? 1 - U[k * 2 + 1] : 0);
      }
      const idx = pr.indices !== undefined ? acc(pr.indices) : Array.from({ length: P.length / 3 }, (_, k) => k);
      // mirrored transforms flip the winding
      const det = m[0] * (m[5] * m[10] - m[9] * m[6]) - m[4] * (m[1] * m[10] - m[9] * m[2]) + m[8] * (m[1] * m[6] - m[5] * m[2]);
      for (let k = 0; k < idx.length; k += 3) det < 0 ? g.I.push(base + idx[k], base + idx[k + 2], base + idx[k + 1]) : g.I.push(base + idx[k], base + idx[k + 1], base + idx[k + 2]);
    }
  }
  for (const c of n.children || []) walk(c, m);
}
for (const r of j.scenes[j.scene || 0].nodes) walk(r, I4());

// ── textures ──
function imageBytes(ti) {
  const im = j.images[j.textures[ti].source], bv = j.bufferViews[im.bufferView];
  return { data: b.slice(BIN + (bv.byteOffset || 0), BIN + (bv.byteOffset || 0) + bv.byteLength), mime: im.mimeType };
}
function decode(d, mime) {
  if (mime === 'image/png') { const p = PNG.sync.read(d); return { w: p.width, h: p.height, px: p.data }; }
  const r = jpeg.decode(d, { useTArray: true, formatAsRGBA: true }); return { w: r.width, h: r.height, px: r.data };
}
function resize(img, S) {   // box filter down to S×S (or keep if smaller)
  const W = Math.min(S, img.w), H = Math.min(S, img.h), out = Buffer.alloc(W * H * 4);
  const fx = img.w / W, fy = img.h / H;
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
    const s = [0, 0, 0, 0]; let n = 0;
    for (let yy = Math.floor(y * fy); yy < Math.floor((y + 1) * fy); yy++) for (let xx = Math.floor(x * fx); xx < Math.floor((x + 1) * fx); xx++) {
      const o = (yy * img.w + xx) * 4; s[0] += img.px[o]; s[1] += img.px[o + 1]; s[2] += img.px[o + 2]; s[3] += img.px[o + 3]; n++;
    }
    const o = (y * W + x) * 4; for (let c = 0; c < 4; c++) out[o + c] = Math.round(s[c] / Math.max(1, n));
  }
  return { w: W, h: H, px: out };
}
function writeTex(ti, file, keepAlpha, mulColor) {
  const src = imageBytes(ti), img = resize(decode(src.data, src.mime), +TEX);
  if (mulColor) for (let k = 0; k < img.px.length; k += 4) for (let c = 0; c < 3; c++) img.px[k + c] = Math.min(255, Math.round(img.px[k + c] * mulColor[c]));
  if (keepAlpha) { const p = new PNG({ width: img.w, height: img.h }); img.px.copy(p.data); fs.writeFileSync(file + '.png', PNG.sync.write(p)); return path.basename(file) + '.png'; }
  fs.writeFileSync(file + '.jpg', jpeg.encode({ data: img.px, width: img.w, height: img.h }, 88).data); return path.basename(file) + '.jpg';
}

(async () => {
  await MeshoptSimplifier.ready;
  fs.mkdirSync(outDir, { recursive: true });
  const files = new Map();   // part -> lines
  const report = [];
  const doneMat = new Set();
  for (const g of groups.values()) {
    // weld identical position+uv so the simplifier sees connected surfaces
    const map = new Map(), V = [], U = [], remap = [];
    for (let k = 0; k < g.P.length / 3; k++) {
      const key = g.P[k * 3].toFixed(5) + ',' + g.P[k * 3 + 1].toFixed(5) + ',' + g.P[k * 3 + 2].toFixed(5) + '/' + g.U[k * 2].toFixed(5) + ',' + g.U[k * 2 + 1].toFixed(5);
      let id = map.get(key); if (id === undefined) { id = V.length / 3; map.set(key, id); V.push(g.P[k * 3], g.P[k * 3 + 1], g.P[k * 3 + 2]); U.push(g.U[k * 2], g.U[k * 2 + 1]); }
      remap.push(id);
    }
    const idx = new Uint32Array(g.I.map(i => remap[i]));
    const target = Math.max(3, Math.floor(idx.length / 3 * +RATIO) * 3);
    const [out, err] = +RATIO >= 1 ? [idx, 0] : MeshoptSimplifier.simplify(idx, new Float32Array(V), 3, target, 0.02, []);
    report.push(`${g.part || 'main'} / ${g.mat}: ${idx.length / 3} -> ${out.length / 3} tris (err ${(+err).toFixed(4)})`);

    // material textures
    const safe = g.mat.replace(/[^A-Za-z0-9]+/g, '_');
    if (!doneMat.has(g.mat) && g.mi !== undefined) {
      doneMat.add(g.mat);
      const M = j.materials[g.mi], pbr = M.pbrMetallicRoughness || {};
      const blend = M.alphaMode === 'BLEND';
      const fac = pbr.baseColorFactor;
      if (pbr.baseColorTexture) report.push('  tex ' + writeTex(pbr.baseColorTexture.index, path.join(outDir, `${NAME}_${safe}`), blend, fac));
      else if (fac) report.push(`  color ${fac.map(x => x.toFixed(3)).join(',')}`);
      if (M.normalTexture && process.env.NORMALS) report.push('  tex ' + writeTex(M.normalTexture.index, path.join(outDir, `${NAME}_${safe}_N`), false));
      if (blend) report.push('  ALPHA BLEND');
    }

    const fileKey = g.part;
    if (!files.has(fileKey)) files.set(fileKey, { L: [], vOff: 0, objs: [] });
    const F = files.get(fileKey);
    // used vertices only
    const used = new Map(), OV = [], OU = [];
    for (const i of out) if (!used.has(i)) { used.set(i, OV.length / 3); OV.push(V[i * 3], V[i * 3 + 1], V[i * 3 + 2]); OU.push(U[i * 2], U[i * 2 + 1]); }
    // pieces: connected components (shared vertex positions), clustered by bbox proximity
    let objectsTris = [[safe, Array.from(out, i => used.get(i))]];
    if (SPLIT) objectsTris = splitPieces(OV, Array.from(out, i => used.get(i)));
    for (let k = 0; k < OV.length; k += 3) F.L.push(`v ${OV[k].toFixed(5)} ${OV[k + 1].toFixed(5)} ${OV[k + 2].toFixed(5)}`);
    for (let k = 0; k < OU.length; k += 2) F.L.push(`vt ${OU[k].toFixed(5)} ${OU[k + 1].toFixed(5)}`);
    for (const [oname, tris] of objectsTris) {
      F.L.push(`o ${oname}`, `usemtl ${safe}`, 's 1');
      for (let k = 0; k < tris.length; k += 3) { const a = tris[k] + 1 + F.vOff, c = tris[k + 1] + 1 + F.vOff, d = tris[k + 2] + 1 + F.vOff; F.L.push(`f ${a}/${a} ${c}/${c} ${d}/${d}`); }
      if (SPLIT) { let mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9]; for (const t of tris) for (let a = 0; a < 3; a++) { mn[a] = Math.min(mn[a], OV[t * 3 + a]); mx[a] = Math.max(mx[a], OV[t * 3 + a]); } report.push(`  ${oname}: ${tris.length / 3} tris, min ${mn.map(x => x.toFixed(2))} max ${mx.map(x => x.toFixed(2))}`); }
    }
    F.vOff += OV.length / 3;
  }
  for (const [part, F] of files) {
    const fn = path.join(outDir, part ? `${NAME}_${part}.obj` : `${NAME}.obj`);
    fs.writeFileSync(fn, '# ' + path.basename(inF) + ' (glb_to_lite_obj.js)\n' + F.L.join('\n') + '\n');
    report.push('wrote ' + fn);
  }
  console.log(report.join('\n'));
})();

function splitPieces(V, T) {
  const n = V.length / 3, par = Array.from({ length: n }, (_, i) => i);
  const find = x => { while (par[x] !== x) { par[x] = par[par[x]]; x = par[x]; } return x; };
  const uni = (a, c) => { a = find(a); c = find(c); if (a !== c) par[a] = c; };
  const pos = new Map();
  for (let i = 0; i < n; i++) { const k = V[i * 3].toFixed(4) + ',' + V[i * 3 + 1].toFixed(4) + ',' + V[i * 3 + 2].toFixed(4); if (pos.has(k)) uni(i, pos.get(k)); else pos.set(k, i); }
  for (let k = 0; k < T.length; k += 3) { uni(T[k], T[k + 1]); uni(T[k], T[k + 2]); }
  // component boxes, then merge boxes closer than GAP
  const comp = new Map();
  for (let k = 0; k < T.length; k += 3) {
    const r = find(T[k]); if (!comp.has(r)) comp.set(r, { mn: [1e9, 1e9, 1e9], mx: [-1e9, -1e9, -1e9], t: [] });
    const c = comp.get(r); c.t.push(T[k], T[k + 1], T[k + 2]);
    for (const v of [T[k], T[k + 1], T[k + 2]]) for (let a = 0; a < 3; a++) { c.mn[a] = Math.min(c.mn[a], V[v * 3 + a]); c.mx[a] = Math.max(c.mx[a], V[v * 3 + a]); }
  }
  let cl = [...comp.values()];
  const GAP = +(process.env.GAP || 0.15);
  let merged = true;
  while (merged) {
    merged = false;
    outer: for (let a = 0; a < cl.length; a++) for (let c = a + 1; c < cl.length; c++) {
      const A = cl[a], C = cl[c];
      if ([0, 1, 2].every(k => A.mn[k] - GAP <= C.mx[k] && C.mn[k] - GAP <= A.mx[k])) {
        for (let k = 0; k < 3; k++) { A.mn[k] = Math.min(A.mn[k], C.mn[k]); A.mx[k] = Math.max(A.mx[k], C.mx[k]); }
        A.t.push(...C.t); cl.splice(c, 1); merged = true; break outer;
      }
    }
  }
  cl.sort((a, c) => (c.mx[0] - c.mn[0]) * (c.mx[2] - c.mn[2]) - (a.mx[0] - a.mn[0]) * (a.mx[2] - a.mn[2]));
  return cl.map((c, i) => ['Piece_' + i, c.t]);
}

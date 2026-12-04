// Meshy road FBX (road along the model's X) -> game road tile OBJ:
//   road along +Z, width along X, Y up, metres; ends clipped flat so mirrored copies meet without a gap;
//   simplified (UV seams kept). usage: node road_fbx_to_tile.js <in.fbx> <out.obj> <metresPerUnit> <keepLenFrac> <targetTris>
const fs = require('fs');
const { parse, child } = require('./fbxlib');
const { MeshoptSimplifier } = require('meshoptimizer');
const [inF, outF, MPU, KEEP, TARGET] = process.argv.slice(2);
(async () => {
  await MeshoptSimplifier.ready;
  const f = parse(inF);
  const geo = f.top.find(n => n.name === 'Objects').children.find(n => n.name === 'Geometry');
  const P = child(geo, 'Vertices').props[0], PI = child(geo, 'PolygonVertexIndex').props[0];
  const uvL = child(geo, 'LayerElementUV'), UV = child(uvL, 'UV').props[0], UVI = child(uvL, 'UVIndex').props[0];
  const S = Number(MPU);
  // geometry (x = length, y = width, z = up) -> out (X = width, Y = up, Z = length): cyclic, keeps handedness
  const pos = k => [P[k * 3 + 1] * S, P[k * 3 + 2] * S, P[k * 3] * S];
  let zmin = 1e9, zmax = -1e9, ymin = 1e9;
  for (let k = 0; k < P.length / 3; k++) { const p = pos(k); zmin = Math.min(zmin, p[2]); zmax = Math.max(zmax, p[2]); ymin = Math.min(ymin, p[1]); }
  const zc = (zmin + zmax) / 2, half = (zmax - zmin) / 2 * Number(KEEP);
  // road surface height: put the asphalt at y = 0 (median of vertex heights near the centre line)
  const hs = []; for (let k = 0; k < P.length / 3; k++) { const p = pos(k); if (Math.abs(p[0]) < 1.2) hs.push(p[1]); }
  hs.sort((a, b) => a - b); const y0 = hs[hs.length >> 1];
  const V = [], T = [], map = new Map(), IDX = [];
  const vert = q => { const key = q.map(x => x.toFixed(5)).join(','); let id = map.get(key); if (id !== undefined) return id; id = V.length / 3; map.set(key, id); V.push(q[0], q[1], q[2]); T.push(q[3], q[4]); return id; };
  let poly = [];
  for (let k = 0; k < PI.length; k++) {
    const vi = PI[k] < 0 ? ~PI[k] : PI[k], ti = UVI[k], p = pos(vi);
    poly.push([p[0], p[1] - y0, p[2] - zc, UV[ti * 2], UV[ti * 2 + 1]]);
    if (PI[k] >= 0) continue;
    for (const sg of [1, -1]) {           // clip at z = ±half
      const out = [];
      for (let i = 0; i < poly.length; i++) {
        const A = poly[i], B = poly[(i + 1) % poly.length];
        const da = A[2] * sg - half, db = B[2] * sg - half;
        if (da <= 0) out.push(A);
        if ((da <= 0) !== (db <= 0)) { const t = da / (da - db); out.push(A.map((x, j) => x + (B[j] - x) * t)); }
      }
      poly = out; if (poly.length < 3) break;
    }
    if (poly.length >= 3) { const ids = poly.map(vert); for (let i = 1; i + 1 < ids.length; i++) IDX.push(ids[0], ids[i], ids[i + 1]); }
    poly = [];
  }
  const [out, err] = MeshoptSimplifier.simplify(new Uint32Array(IDX), new Float32Array(V), 3, Number(TARGET) * 3, 0.01, []);
  const remap = new Map(), OV = [], OT = [];
  for (const i of out) if (!remap.has(i)) { remap.set(i, OV.length / 3); OV.push(V[i * 3], V[i * 3 + 1], V[i * 3 + 2]); OT.push(T[i * 2], T[i * 2 + 1]); }
  // FBX geometry and OBJ are both right-handed and Unity converts both the same way, so write as is
  const L = ['# 3-lane road tile (Meshy Runway Segment), metres, road along +Z, asphalt at y = 0', 'o Road3Lane'];
  for (let i = 0; i < OV.length; i += 3) L.push(`v ${OV[i].toFixed(4)} ${OV[i + 1].toFixed(4)} ${OV[i + 2].toFixed(4)}`);
  for (let i = 0; i < OT.length; i += 2) L.push(`vt ${OT[i].toFixed(5)} ${OT[i + 1].toFixed(5)}`);
  L.push('s 1');
  for (let i = 0; i < out.length; i += 3) { const a = remap.get(out[i]) + 1, b = remap.get(out[i + 1]) + 1, c = remap.get(out[i + 2]) + 1; L.push(`f ${a}/${a} ${b}/${b} ${c}/${c}`); }
  fs.writeFileSync(outF, L.join('\n') + '\n');
  let mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9];
  for (let i = 0; i < OV.length; i += 3) for (let a = 0; a < 3; a++) { mn[a] = Math.min(mn[a], OV[i + a]); mx[a] = Math.max(mx[a], OV[i + a]); }
  console.log(`${PI.filter(x => x < 0).length} -> ${out.length / 3} tris (err ${err.toFixed(4)}), bbox`, mn.map(x => x.toFixed(2)), mx.map(x => x.toFixed(2)), 'asphalt y0 was', y0.toFixed(3));
})();

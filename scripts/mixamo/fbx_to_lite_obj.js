// Meshy FBX (single triangle mesh, Lcl Rotation -90 X) -> decimated OBJ for Mixamo, 180 units tall, feet on 0.
// usage: node fbx_to_lite_obj.js <in.fbx> <outDir> <Name> <targetTris> <textureFileName>
const fs = require('fs'), path = require('path');
const { parse, child } = require('./fbxlib');
const { MeshoptSimplifier } = require('meshoptimizer');
const [inFile, outDir, NAME, TARGET, TEX] = process.argv.slice(2);
(async () => {
  await MeshoptSimplifier.ready;
  const f = parse(inFile);
  const geo = f.top.find(n => n.name === 'Objects').children.find(n => n.name === 'Geometry');
  const P = child(geo, 'Vertices').props[0], PI = child(geo, 'PolygonVertexIndex').props[0];
  const uvL = child(geo, 'LayerElementUV'), UV = child(uvL, 'UV').props[0], UVI = child(uvL, 'UVIndex').props[0];
  // unique (pos, uv) pairs -> vertices
  const map = new Map(), pos = [], tex = [], idx = new Uint32Array(PI.length);
  for (let k = 0; k < PI.length; k++) {
    const p = PI[k] < 0 ? ~PI[k] : PI[k], t = UVI[k], key = p * 1048576 + t;
    let v = map.get(key);
    if (v === undefined) {
      v = pos.length / 3; map.set(key, v);
      // Lcl Rotation -90 about X: (x, y, z) -> (x, z, -y)
      pos.push(P[p * 3], P[p * 3 + 2], -P[p * 3 + 1]); tex.push(UV[t * 2], UV[t * 2 + 1]);
    }
    idx[k] = v;
  }
  const n = pos.length / 3;
  const mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9];
  for (let i = 0; i < n; i++) for (let a = 0; a < 3; a++) { mn[a] = Math.min(mn[a], pos[i * 3 + a]); mx[a] = Math.max(mx[a], pos[i * 3 + a]); }
  const H = mx[1] - mn[1], cx = (mn[0] + mx[0]) / 2, cz = (mn[2] + mx[2]) / 2, S = 180 / H;
  const fp = new Float32Array(n * 3);
  for (let i = 0; i < n; i++) { fp[i * 3] = (pos[i * 3] - cx) * S; fp[i * 3 + 1] = (pos[i * 3 + 1] - mn[1]) * S; fp[i * 3 + 2] = (pos[i * 3 + 2] - cz) * S; }
  const [out, err] = MeshoptSimplifier.simplify(idx, fp, 3, Number(TARGET) * 3, 1, []);
  // compact
  const remap = new Int32Array(n).fill(-1), V = [], T = [];
  for (const i of out) if (remap[i] < 0) { remap[i] = V.length / 3; V.push(fp[i * 3], fp[i * 3 + 1], fp[i * 3 + 2]); T.push(tex[i * 2], tex[i * 2 + 1]); }
  fs.mkdirSync(outDir, { recursive: true });
  const L = [`# ${NAME} for Mixamo (decimated from Meshy, 180 units tall, Y up)`, `mtllib ${NAME}.mtl`, `o ${NAME}`];
  for (let i = 0; i < V.length; i += 3) L.push(`v ${V[i].toFixed(4)} ${V[i + 1].toFixed(4)} ${V[i + 2].toFixed(4)}`);
  for (let i = 0; i < T.length; i += 2) L.push(`vt ${T[i].toFixed(5)} ${T[i + 1].toFixed(5)}`);
  L.push(`usemtl ${NAME}_mat`, 's 1');
  for (let i = 0; i < out.length; i += 3) { const a = remap[out[i]] + 1, b = remap[out[i + 1]] + 1, c = remap[out[i + 2]] + 1; L.push(`f ${a}/${a} ${b}/${b} ${c}/${c}`); }
  fs.writeFileSync(path.join(outDir, NAME + '.obj'), L.join('\n') + '\n');
  fs.writeFileSync(path.join(outDir, NAME + '.mtl'), [`newmtl ${NAME}_mat`, 'Kd 1 1 1', 'Ka 0 0 0', 'Ks 0 0 0', `map_Kd ${TEX}`, ''].join('\n'));
  console.log(`${NAME}: ${PI.length / 3} -> ${out.length / 3} tris, ${V.length / 3} verts, rel error ${err.toFixed(5)}, bbox W ${((mx[0]-mn[0])*S).toFixed(1)} H 180 D ${((mx[2]-mn[2])*S).toFixed(1)}`);
})();

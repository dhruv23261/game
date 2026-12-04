// Meshy desert road tile -> game-ready tile for an endless road.
//  * keeps only the top surface (drops slab sides + bottom)
//  * clips exactly at x = Â±XC, z = Â±ZC (inside the flat area) so mirrored copies meet edge-to-edge without gaps
//  * simplifies with locked borders (clip edges stay exact), scales to metres (asphalt â‰ˆ 7.2 m wide)
// usage: node road_tile.js <in.obj> <out.obj> <targetTris>
const fs = require('fs');
const { MeshoptSimplifier } = require('meshoptimizer');
const [inFile, outFile, TARGET] = process.argv.slice(2);
const XC = 0.88, ZC = 0.90, S = 6.0;

(async () => {
  await MeshoptSimplifier.ready;
  const P = [], T = [], F = [];
  for (const line of fs.readFileSync(inFile, 'latin1').split('\n')) {
    if (line.startsWith('v ')) { const p = line.split(' '); P.push(+p[1], +p[2], +p[3]); }
    else if (line.startsWith('vt ')) { const p = line.split(' '); T.push(+p[1], +p[2]); }
    else if (line.startsWith('f ')) {
      const p = line.trim().split(' ').slice(1).map(s => s.split('/').map(Number));
      for (let k = 1; k + 1 < p.length; k++) F.push(p[0], p[k], p[k + 1]);
    }
  }
  console.log('src verts', P.length / 3, 'tris', F.length / 3);
  // output vertex store (pos + uv), dedup by key
  const OV = [], OT = [], map = new Map();
  const vert = (x, y, z, u, v) => {
    const key = `${x.toFixed(4)},${y.toFixed(4)},${z.toFixed(4)},${u.toFixed(4)},${v.toFixed(4)}`;
    let id = map.get(key); if (id !== undefined) return id;
    id = OV.length / 3; map.set(key, id); OV.push(x, y, z); OT.push(u, v); return id;
  };
  const planes = [[0, 1, XC], [0, -1, XC], [2, 1, ZC], [2, -1, ZC]];   // keep axis*sign <= c
  const IDX = [];
  for (let f = 0; f < F.length; f += 3) {
    let poly = [F[f], F[f + 1], F[f + 2]].map(([vi, ti]) => { vi--; ti--; return [P[vi * 3], P[vi * 3 + 1], P[vi * 3 + 2], T[ti * 2], T[ti * 2 + 1]]; });
    // face normal y: drop bottom / steep sides
    const a = poly[0], b = poly[1], c = poly[2];
    const ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
    const nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx, nl = Math.hypot(nx, ny, nz) || 1;
    if (ny / nl < 0.15 && a[1] < 0.0 && b[1] < 0.0 && c[1] < 0.0) continue;   // bottom / slab walls (rocks keep their sides)
    if (ny / nl < -0.5) continue;
    for (const [ax, sg, cc] of planes) {
      const out = [];
      for (let k = 0; k < poly.length; k++) {
        const A = poly[k], B = poly[(k + 1) % poly.length];
        const da = A[ax] * sg - cc, db = B[ax] * sg - cc;
        if (da <= 0) out.push(A);
        if ((da <= 0) !== (db <= 0)) { const t = da / (da - db); out.push(A.map((x, i) => x + (B[i] - x) * t)); }
      }
      poly = out; if (poly.length < 3) break;
    }
    if (poly.length < 3) continue;
    const ids = poly.map(q => vert(q[0], q[1], q[2], q[3], q[4]));
    for (let k = 1; k + 1 < ids.length; k++) if (ids[0] !== ids[k] && ids[k] !== ids[k + 1] && ids[0] !== ids[k + 1]) IDX.push(ids[0], ids[k], ids[k + 1]);
  }
  console.log('clipped verts', OV.length / 3, 'tris', IDX.length / 3);
  const pos = new Float32Array(OV), idx = new Uint32Array(IDX);
  // lock only the clip edges (seams with the neighbour tile); Meshy's many tiny islands may collapse freely
  MeshoptSimplifier.useExperimentalFeatures = true;
  const nv = OV.length / 3, lock = new Uint8Array(nv), attr = new Float32Array(nv * 2);
  for (let i = 0; i < nv; i++) {
    const x = OV[i * 3], z = OV[i * 3 + 2];
    // no locks: border verts only collapse along the border, so the clip edge stays on its plane, and a tile's
    // edge always meets the SAME edge of its mirrored neighbour â€” identical vertices, no gap
    void x; void z;
    attr[i * 2] = OT[i * 2]; attr[i * 2 + 1] = OT[i * 2 + 1];
  }
  const [out, err] = MeshoptSimplifier.simplify(idx, pos, 3, Number(TARGET) * 3, Number(process.argv[5] || 0.05), (process.argv[6] || '').split(',').filter(Boolean));
  const remap = new Map(), V = [], U = [];
  for (const i of out) if (!remap.has(i)) { remap.set(i, V.length / 3); V.push(OV[i * 3] * S, OV[i * 3 + 1] * S, OV[i * 3 + 2] * S); U.push(OT[i * 2], OT[i * 2 + 1]); }
  const L = ['# Desert road tile (from Meshy), metres, road along +Z, asphalt top at y=0', 'mtllib DesertRoad.mtl', 'o DesertRoad'];
  for (let i = 0; i < V.length; i += 3) L.push(`v ${V[i].toFixed(4)} ${V[i + 1].toFixed(4)} ${V[i + 2].toFixed(4)}`);
  for (let i = 0; i < U.length; i += 2) L.push(`vt ${U[i].toFixed(5)} ${U[i + 1].toFixed(5)}`);
  L.push('usemtl DesertRoad_mat', 's 1');
  for (let i = 0; i < out.length; i += 3) { const a = remap.get(out[i]) + 1, b = remap.get(out[i + 1]) + 1, c = remap.get(out[i + 2]) + 1; L.push(`f ${a}/${a} ${b}/${b} ${c}/${c}`); }
  fs.writeFileSync(outFile, L.join('\n') + '\n');
  let mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9];
  for (let i = 0; i < V.length; i += 3) for (let a = 0; a < 3; a++) { mn[a] = Math.min(mn[a], V[i + a]); mx[a] = Math.max(mx[a], V[i + a]); }
  console.log(`out tris ${out.length / 3} verts ${V.length / 3} err ${err.toFixed(5)} bbox`, mn.map(x => x.toFixed(2)), mx.map(x => x.toFixed(2)));
})();


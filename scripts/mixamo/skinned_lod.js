// Mixamo skinned FBX -> same FBX with fewer triangles (quality simplifier, UV seams kept).
// Control points (vertices), skin clusters, bones and animation stay untouched, so it skins and animates
// exactly like the original; only the polygon list (+ its per-corner UV indices) is rebuilt.
// usage: node skinned_lod.js <in.fbx> <out.fbx> <targetTris>
const { read, write, child, arr, setArr } = require('./fbxio');
const { MeshoptSimplifier } = require('meshoptimizer');
const [inF, outF, TARGET] = process.argv.slice(2);
(async () => {
  await MeshoptSimplifier.ready;
  const f = read(inF);
  const objs = f.top.find(n => n.name === 'Objects');
  const geo = objs.children.find(n => n.name === 'Geometry' && child(n, 'Vertices'));
  const P = arr(child(geo, 'Vertices').props[0]);            // doubles
  const PIp = child(geo, 'PolygonVertexIndex').props[0], PI = arr(PIp);
  const uvL = child(geo, 'LayerElementUV');
  if (!uvL || child(uvL, 'MappingInformationType').props[0].v.toString() !== 'ByPolygonVertex') throw new Error('expected ByPolygonVertex UVs');
  const UVIp = child(uvL, 'UVIndex').props[0], UVI = arr(UVIp);
  for (const l of geo.children) if (l.name.startsWith('LayerElement') && l.name !== 'LayerElementUV' && l.name !== 'LayerElementMaterial')
    throw new Error('unexpected per-corner layer ' + l.name);
  const mat = child(geo, 'LayerElementMaterial');
  let matArr = null;                       // ByPolygon with one material everywhere → rebuilt for the new polygon count
  if (mat && child(mat, 'MappingInformationType').props[0].v.toString() !== 'AllSame') {
    matArr = child(mat, 'Materials').props[0];
    const m = arr(matArr); if (m.some(x => x !== m[0])) throw new Error('several materials per mesh not supported');
  }

  // unique corners (control point, uv) -> vertex for the simplifier
  const key = new Map(), cp = [], uvi = [], pos = [], I = [];
  let poly = [];
  for (let k = 0; k < PI.length; k++) {
    const c = PI[k] < 0 ? ~PI[k] : PI[k], kk = c * 4194304 + UVI[k];
    let id = key.get(kk);
    if (id === undefined) { id = cp.length; key.set(kk, id); cp.push(c); uvi.push(UVI[k]); pos.push(P[c * 3], P[c * 3 + 1], P[c * 3 + 2]); }
    poly.push(id);
    if (PI[k] < 0) { for (let i = 1; i + 1 < poly.length; i++) I.push(poly[0], poly[i], poly[i + 1]); poly = []; }
  }
  const [out, err] = MeshoptSimplifier.simplify(new Uint32Array(I), new Float32Array(pos), 3, Number(TARGET) * 3, 0.02, []);
  const npi = new Int32Array(out.length), nuv = new Int32Array(out.length);
  for (let i = 0; i < out.length; i++) { const v = out[i]; npi[i] = (i % 3 === 2) ? ~cp[v] : cp[v]; nuv[i] = uvi[v]; }
  setArr(PIp, npi); setArr(UVIp, nuv);
  if (matArr) setArr(matArr, new Int32Array(out.length / 3).fill(arr(matArr)[0]));
  geo.children = geo.children.filter(n => n.name !== 'Edges');        // optional in FBX; Unity rebuilds what it needs
  write(f, outF);
  console.log(`${I.length / 3} -> ${out.length / 3} triangles, relative error ${err.toFixed(5)}`);
})();

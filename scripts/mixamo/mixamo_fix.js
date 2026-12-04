// Mixamo FBX clean-up for the game:
//   --inplace detrend|const : remove forward (Z) travel of mixamorig:Hips so the clip plays in place
//   --strip-mesh            : animation-only file (drops mesh, skin, materials, textures, bind pose)
//   --strip-tex             : drops embedded textures/videos (the game loads its own texture)
// usage: node mixamo_fix.js <in.fbx> <out.fbx> [--inplace detrend|const] [--strip-mesh] [--strip-tex]
const { read, write, str, child, arr, setArr } = require('./fbxio');
const [inF, outF, ...opts] = process.argv.slice(2);
const opt = k => { const i = opts.indexOf(k); return i < 0 ? null : (opts[i + 1] && !opts[i + 1].startsWith('--') ? opts[i + 1] : true); };
const f = read(inF);
const objs = f.top.find(n => n.name === 'Objects'), con = f.top.find(n => n.name === 'Connections');
const id = n => n.props[0].v;   // BigInt
const byId = new Map(objs.children.map(o => [id(o), o]));
const links = con.children.map(c => ({ c, a: c.props[1].v, b: c.props[2].v, p: c.props[3] ? str(c.props[3]) : '' }));

// ---- in-place hips ----
const mode = opt('--inplace');
if (mode) {
  const hips = objs.children.find(o => o.name === 'Model' && str(o.props[1]).endsWith('Hips'));
  const tNode = links.find(l => l.b === id(hips) && l.p === 'Lcl Translation' && byId.get(l.a)?.name === 'AnimationCurveNode');
  const zCurve = tNode && links.find(l => l.b === tNode.a && l.p === 'd|Z');
  const curve = zCurve && byId.get(zCurve.a);
  if (!curve) console.log('  no hips Z curve');
  else {
    const kv = child(curve, 'KeyValueFloat').props[0], kt = child(curve, 'KeyTime').props[0];
    const vals = Float32Array.from(arr(kv)), times = arr(kt);
    const t0 = Number(times[0]), t1 = Number(times[times.length - 1]);
    const v0 = vals[0], v1 = vals[vals.length - 1];
    for (let i = 0; i < vals.length; i++) {
      const k = t1 > t0 ? (Number(times[i]) - t0) / (t1 - t0) : 0;
      vals[i] = mode === 'const' ? v0 : vals[i] - (v1 - v0) * k;
    }
    setArr(kv, vals);
    // the curve node's default value too
    const p70 = child(byId.get(tNode.a), 'Properties70');
    console.log(`  hips Z ${mode}: ${v0.toFixed(1)} → ${v1.toFixed(1)} removed, now ${Math.min(...vals).toFixed(1)}..${Math.max(...vals).toFixed(1)}`, p70 ? '' : '');
  }
}

// ---- strip objects ----
const drop = new Set();
const types = [];
if (opt('--strip-mesh')) types.push('Geometry', 'Deformer', 'Material', 'Texture', 'Video', 'Pose', 'MeshModel');
if (opt('--strip-tex')) types.push('Texture', 'Video');
for (const o of objs.children) {
  const isMeshModel = o.name === 'Model' && str(o.props[2]) === 'Mesh';
  if (types.includes(o.name) && o.name !== 'Model') drop.add(id(o));
  if (isMeshModel && types.includes('MeshModel')) drop.add(id(o));
}
if (drop.size) {
  objs.children = objs.children.filter(o => !drop.has(id(o)));
  con.children = con.children.filter(c => !drop.has(c.props[1].v) && !drop.has(c.props[2].v));
  // fix Definitions counts
  const defs = f.top.find(n => n.name === 'Definitions');
  const count = {}; for (const o of objs.children) count[o.name] = (count[o.name] || 0) + 1;
  let total = 0;
  defs.children = defs.children.filter(d => d.name !== 'ObjectType' || count[str(d.props[0])] || str(d.props[0]) === 'GlobalSettings');
  for (const d of defs.children) {
    if (d.name !== 'ObjectType') continue;
    const n = str(d.props[0]) === 'GlobalSettings' ? 1 : count[str(d.props[0])];
    const c = child(d, 'Count'); if (c) c.props[0].v = n; total += n;
  }
  const tc = child(defs, 'Count'); if (tc) tc.props[0].v = total;
  console.log(`  dropped ${drop.size} objects`);
}
write(f, outF);
// verify by reading back
const g = read(outF);
console.log('  wrote', outF.split(/[\\/]/).pop(), 'objects', g.top.find(n => n.name === 'Objects').children.length);

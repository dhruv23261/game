// Prints an FBX's unit scale, its model nodes (type, Lcl T/R/S) and each geometry's vertex/triangle count + extents.
// Usage: node probe_fbx.js a.fbx [b.fbx ...]
const { parse, child, p70 } = require('./fbxlib');
for (const file of process.argv.slice(2)) {
  const f = parse(file);
  const gs = f.top.find(n => n.name === 'GlobalSettings');
  const g = gs ? p70(gs) : {};
  console.log('== ' + file.split(/[\\/]/).pop(), 'UnitScale', g.UnitScaleFactor, 'UpAxis', g.UpAxis, 'FrontAxis', g.FrontAxis, 'version', f.version);
  const objs = f.top.find(n => n.name === 'Objects');
  let bones = 0;
  for (const o of objs.children) {
    if (o.name === 'Model') {
      const type = o.props[2];
      if (type === 'LimbNode') { bones++; continue; }
      const p = p70(o);
      console.log('  Model', String(o.props[1]).split('\u0000')[0], type, 'T', p['Lcl Translation'], 'R', p['Lcl Rotation'], 'S', p['Lcl Scaling'], 'PreRot', p['PreRotation']);
    } else if (o.name === 'Geometry') {
      const v = child(o, 'Vertices'); const idx = child(o, 'PolygonVertexIndex');
      if (!v) continue;
      const a = v.props[0]; const mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9];
      for (let i = 0; i < a.length; i += 3) for (let k = 0; k < 3; k++) { mn[k] = Math.min(mn[k], a[i + k]); mx[k] = Math.max(mx[k], a[i + k]); }
      const polys = idx ? idx.props[0].filter(x => x < 0).length : 0;
      console.log('  Geometry verts', a.length / 3, 'polys', polys, 'min', mn.map(x => x.toFixed(2)), 'max', mx.map(x => x.toFixed(2)));
    }
  }
  console.log('  bones', bones);
}

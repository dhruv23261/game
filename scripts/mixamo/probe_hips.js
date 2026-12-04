// Prints the range of mixamorig:Hips translation + rotation curves (start / end / min / max) of FBX clips.
const { parse, child } = require('./fbxlib');
for (const file of process.argv.slice(2)) {
  const f = parse(file); const objs = f.top.find(n => n.name === 'Objects'); const con = f.top.find(n => n.name === 'Connections');
  const byId = new Map(); for (const o of objs.children) byId.set(o.props[0], o);
  const up = new Map(); for (const c of con.children) { const [, a, b, p] = c.props; if (!up.has(a)) up.set(a, []); up.get(a).push([b, p]); }
  const out = [];
  for (const o of objs.children) {
    if (o.name !== 'AnimationCurve') continue;
    const v = child(o, 'KeyValueFloat').props[0];
    for (const [cn, axis] of up.get(o.props[0]) || []) for (const [m, prop] of up.get(cn) || []) {
      const mo = byId.get(m); if (!mo || !String(mo.props[1]).split('\u0000')[0].endsWith('Hips')) continue;
      let mn = 1e9, mx = -1e9; for (const x of v) { mn = Math.min(mn, x); mx = Math.max(mx, x); }
      out.push(`${prop === 'Lcl Translation' ? 'T' : 'R'}${axis.slice(-1)} start ${v[0].toFixed(0)} end ${v[v.length - 1].toFixed(0)} [${mn.toFixed(0)}..${mx.toFixed(0)}]`);
    }
  }
  console.log(file.split(/[\\/]/).pop() + '\n  ' + out.sort().join('\n  '));
}

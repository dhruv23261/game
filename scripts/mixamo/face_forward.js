// Turns a Mixamo attack clip so the character faces +Z (the camera / the player) at the moment of the hit,
// and keeps it in place (no sideways slide). Rotates the Hips rotation keys (FBX Euler XYZ = Rz·Ry·Rx) by a
// constant yaw and pins Hips X/Z translation.
// usage: node face_forward.js <in.fbx> <out.fbx> <hitFraction 0..1>
const { read, write, str, child, arr, setArr } = require('./fbxio');
const THREE = require('three');
const [inF, outF, HIT] = process.argv.slice(2);
const f = read(inF);
const objs = f.top.find(n => n.name === 'Objects'), con = f.top.find(n => n.name === 'Connections');
const id = n => n.props[0].v;
const byId = new Map(objs.children.map(o => [id(o), o]));
const links = con.children.map(c => ({ a: c.props[1].v, b: c.props[2].v, p: c.props[3] ? str(c.props[3]) : '' }));
const hips = objs.children.find(o => o.name === 'Model' && str(o.props[1]).endsWith('Hips'));
const curves = prop => {
  const node = links.find(l => l.b === id(hips) && l.p === prop && byId.get(l.a)?.name === 'AnimationCurveNode');
  const get = ax => { const l = links.find(l => l.b === node.a && l.p === 'd|' + ax); const c = byId.get(l.a); return { kv: child(c, 'KeyValueFloat').props[0], kt: child(c, 'KeyTime').props[0] }; };
  return { X: get('X'), Y: get('Y'), Z: get('Z') };
};
const R = curves('Lcl Rotation'), T = curves('Lcl Translation');
const rx = Float32Array.from(arr(R.X.kv)), ry = Float32Array.from(arr(R.Y.kv)), rz = Float32Array.from(arr(R.Z.kv));
if (rx.length !== ry.length || ry.length !== rz.length) throw new Error('rotation curves have different key counts');
const D = THREE.MathUtils.DEG2RAD;
const quat = i => new THREE.Quaternion().setFromEuler(new THREE.Euler(rx[i] * D, ry[i] * D, rz[i] * D, 'ZYX'));
// facing at the hit: hips forward (+Z) projected on the ground
const hi = Math.min(rx.length - 1, Math.round(Number(HIT) * (rx.length - 1)));
const fwd = new THREE.Vector3(0, 0, 1).applyQuaternion(quat(hi));
const yaw = Math.atan2(fwd.x, fwd.z);
const fix = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 1, 0), -yaw);
const e = new THREE.Euler();
for (let i = 0; i < rx.length; i++) {
  const q = fix.clone().multiply(quat(i));
  e.setFromQuaternion(q, 'ZYX');
  rx[i] = e.x / D; ry[i] = e.y / D; rz[i] = e.z / D;
}
setArr(R.X.kv, rx); setArr(R.Y.kv, ry); setArr(R.Z.kv, rz);
// in place: hips X/Z pinned to the walk's rest values
for (const [ax, val] of [['X', 0], ['Z', -2]]) { const v = Float32Array.from(arr(T[ax].kv)); v.fill(val); setArr(T[ax].kv, v); }
write(f, outF);
console.log(`${inF.split(/[\\/]/).pop()}: facing at hit was ${(yaw / D).toFixed(0)}°, turned to 0°, slide removed`);

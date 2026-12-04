// Exports a STATIC baked ARB2 model (Resources/ArmyRun/Baked/<Name>.bytes + Tex/<Name>.*) as an OBJ + MTL +
// texture folder for Mixamo's auto-rigger: upright, facing +Z (front), feet on 0, 180 units tall (cm, human scale).
// usage: node export_obj_for_mixamo.js <bakedDir> <Name> <outDir>
const fs = require('fs'), path = require('path');
const [bakedDir, NAME, outDir] = process.argv.slice(2);
const b = fs.readFileSync(path.join(bakedDir, NAME + '.bytes'));
if (b.slice(0, 4).toString() !== 'ARB2') throw new Error('expects ARB2');
let o = 4; const sc = b.readFloatLE(o) / 16000; o += 4;
const mc = b.readInt32LE(o); o += 4; const tex = [];
for (let i = 0; i < mc; i++) { o += 16; const l = b.readInt32LE(o); o += 4; tex.push(b.slice(o, o + l).toString()); o += l; }
const vc = b.readInt32LE(o); o += 4;
const UV = []; for (let v = 0; v < vc; v++) UV.push([b.readFloatLE(o + v * 8), b.readFloatLE(o + v * 8 + 4)]); o += vc * 8;
const subs = []; for (let s = 0; s < mc; s++) { const k = b.readInt32LE(o); o += 4; const a = []; for (let q = 0; q < k; q++) a.push(b.readInt32LE(o + q * 4)); subs.push(a); o += k * 4; }
o += 4; const nl = b.readInt32LE(o); o += 4 + nl + 4 + 1 + 4;
const P = [], N = [];
for (let v = 0; v < vc; v++) P.push([b.readInt16LE(o + v * 6) * sc, b.readInt16LE(o + v * 6 + 2) * sc, b.readInt16LE(o + v * 6 + 4) * sc]);
for (let v = 0; v < vc; v++) N.push([b.readInt8(o + vc * 6 + v * 3) / 127, b.readInt8(o + vc * 6 + v * 3 + 1) / 127, b.readInt8(o + vc * 6 + v * 3 + 2) / 127]);
const H = 180;
fs.mkdirSync(outDir, { recursive: true });
const lines = [`# ${NAME} — for Mixamo auto-rig (180 units tall, faces +Z)`, `mtllib ${NAME}.mtl`, `o ${NAME}`];
// Unity (left-handed, x mirrored) → OBJ right-handed: negate x, swap winding back
P.forEach(p => lines.push(`v ${(-p[0] * H).toFixed(4)} ${(p[1] * H).toFixed(4)} ${(p[2] * H).toFixed(4)}`));
UV.forEach(u => lines.push(`vt ${u[0].toFixed(5)} ${u[1].toFixed(5)}`));
N.forEach(n => lines.push(`vn ${(-n[0]).toFixed(4)} ${n[1].toFixed(4)} ${n[2].toFixed(4)}`));
const mtl = [];
subs.forEach((idx, s) => {
  const mname = `${NAME}_${s}`;
  lines.push(`usemtl ${mname}`);
  for (let t = 0; t < idx.length; t += 3) { const a = idx[t] + 1, c = idx[t + 1] + 1, d = idx[t + 2] + 1; lines.push(`f ${a}/${a}/${a} ${d}/${d}/${d} ${c}/${c}/${c}`); }
  mtl.push(`newmtl ${mname}`, 'Kd 1 1 1', 'Ka 0 0 0', 'Ks 0 0 0');
  if (tex[s]) {
    const src = fs.readdirSync(path.join(bakedDir, 'Tex')).find(f => f.startsWith(tex[s] + '.') && !f.endsWith('.meta'));
    if (src) { fs.copyFileSync(path.join(bakedDir, 'Tex', src), path.join(outDir, src)); mtl.push(`map_Kd ${src}`); }
  }
  mtl.push('');
});
fs.writeFileSync(path.join(outDir, NAME + '.obj'), lines.join('\n') + '\n');
fs.writeFileSync(path.join(outDir, NAME + '.mtl'), mtl.join('\n'));
console.log(NAME, 'verts', vc, 'tris', subs.reduce((s, a) => s + a.length / 3, 0), '->', outDir);

// OBJ (v/vt[/vn]) -> simplified OBJ keeping UV seams. usage: node obj_simplify.js in.obj out.obj targetTris mtlName
const fs = require('fs');
const { MeshoptSimplifier } = require('meshoptimizer');
const [inF, outF, TARGET, MTL] = process.argv.slice(2);
(async () => {
  await MeshoptSimplifier.ready;
  const P = [], T = [], map = new Map(), V = [], U = [], I = [];
  let mtllib = null;
  for (const line of fs.readFileSync(inF, 'latin1').split('\n')) {
    if (line.startsWith('v ')) { const p = line.trim().split(/\s+/); P.push(+p[1], +p[2], +p[3]); }
    else if (line.startsWith('vt ')) { const p = line.trim().split(/\s+/); T.push(+p[1], +p[2]); }
    else if (line.startsWith('mtllib')) mtllib = line.trim();
    else if (line.startsWith('f ')) {
      const ids = line.trim().split(/\s+/).slice(1).map(s => {
        const [vi, ti] = s.split('/').map(Number); const key = process.env.POSONLY ? String(vi) : vi + '/' + (ti || 0);
        let id = map.get(key);
        if (id === undefined) { id = V.length / 3; map.set(key, id); V.push(P[(vi - 1) * 3], P[(vi - 1) * 3 + 1], P[(vi - 1) * 3 + 2]); U.push(ti ? T[(ti - 1) * 2] : 0, ti ? T[(ti - 1) * 2 + 1] : 0); }
        return id;
      });
      for (let k = 1; k + 1 < ids.length; k++) I.push(ids[0], ids[k], ids[k + 1]);
    }
  }
  const [out, err] = MeshoptSimplifier.simplify(new Uint32Array(I), new Float32Array(V), 3, Number(TARGET) * 3, 0.3, []);
  const remap = new Map(), OV = [], OU = [];
  for (const i of out) if (!remap.has(i)) { remap.set(i, OV.length / 3); OV.push(V[i * 3], V[i * 3 + 1], V[i * 3 + 2]); OU.push(U[i * 2], U[i * 2 + 1]); }
  const L = ['# simplified', `o ${MTL}`];
  for (let i = 0; i < OV.length; i += 3) L.push(`v ${OV[i].toFixed(5)} ${OV[i + 1].toFixed(5)} ${OV[i + 2].toFixed(5)}`);
  for (let i = 0; i < OU.length; i += 2) L.push(`vt ${OU[i].toFixed(5)} ${OU[i + 1].toFixed(5)}`);
  L.push(`usemtl ${MTL}`, 's 1');
  for (let i = 0; i < out.length; i += 3) { const a = remap.get(out[i]) + 1, b = remap.get(out[i + 1]) + 1, c = remap.get(out[i + 2]) + 1; L.push(`f ${a}/${a} ${b}/${b} ${c}/${c}`); }
  fs.writeFileSync(outF, L.join('\n') + '\n');
  let mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9];
  for (let i = 0; i < OV.length; i += 3) for (let a = 0; a < 3; a++) { mn[a] = Math.min(mn[a], OV[i + a]); mx[a] = Math.max(mx[a], OV[i + a]); }
  console.log(`${I.length / 3} -> ${out.length / 3} tris, err ${err.toFixed(4)}, bbox`, mn.map(x => x.toFixed(3)), mx.map(x => x.toFixed(3)));
})();




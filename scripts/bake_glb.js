// Bakes a glTF .glb into the game's ARB2 format (Resources/ArmyRun/Baked/<Name>.bytes):
// pre-skinned frames per clip (or one static frame), height normalised to 1, feet on 0, facing +Z,
// Unity coordinates (x mirrored), UVs + one texture per material written next to it in Tex/.
//
// usage: node bake_glb.js <in.glb> <outDir> <Name> '<clipMap json>' [fps] [doubleSided 0/1] [yawDeg]
//   clipMap: {"Idle":"cyclop idle","Walk":"cyclop walk",...}  ({} = static model, one "Idle" frame)
const fs = require('fs');
const [inFile, outDir, NAME, clipJson, fpsArg, dsArg, yawArg] = process.argv.slice(2);
const CLIPS = JSON.parse(clipJson || '{}');
const FPS = +(fpsArg || 15), DOUBLE = dsArg === '1', YAW = +(yawArg || 0) * Math.PI / 180;

const b = fs.readFileSync(inFile);
const jl = b.readUInt32LE(12);
const j = JSON.parse(b.slice(20, 20 + jl).toString());
const BIN = 20 + jl + 8;

// ── accessors ──
function acc(i) {
  const a = j.accessors[i], bv = j.bufferViews[a.bufferView];
  const n = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4, MAT4: 16 }[a.type];
  const cs = { 5126: 4, 5125: 4, 5123: 2, 5122: 2, 5121: 1, 5120: 1 }[a.componentType];
  const stride = bv.byteStride || n * cs, base = BIN + (bv.byteOffset || 0) + (a.byteOffset || 0);
  const out = new Float64Array(a.count * n);
  for (let k = 0; k < a.count; k++) for (let c = 0; c < n; c++) {
    const o = base + k * stride + c * cs; let v;
    switch (a.componentType) {
      case 5126: v = b.readFloatLE(o); break;
      case 5125: v = b.readUInt32LE(o); break;
      case 5123: v = b.readUInt16LE(o); if (a.normalized) v /= 65535; break;
      case 5122: v = b.readInt16LE(o); if (a.normalized) v = Math.max(v / 32767, -1); break;
      case 5121: v = b.readUInt8(o); if (a.normalized) v /= 255; break;
      case 5120: v = b.readInt8(o); if (a.normalized) v = Math.max(v / 127, -1); break;
    }
    out[k * n + c] = v;
  }
  return { d: out, n, count: a.count };
}

// ── mat4 (column-major) ──
const I4 = () => [1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1];
function mul(a, c) { const r = new Array(16); for (let i = 0; i < 4; i++) for (let k = 0; k < 4; k++) { let s = 0; for (let m = 0; m < 4; m++) s += a[m * 4 + k] * c[i * 4 + m]; r[i * 4 + k] = s; } return r; }
function trs(t, q, s) {
  const [x, y, z, w] = q, [sx, sy, sz] = s;
  return [(1 - 2 * (y * y + z * z)) * sx, 2 * (x * y + z * w) * sx, 2 * (x * z - y * w) * sx, 0,
          2 * (x * y - z * w) * sy, (1 - 2 * (x * x + z * z)) * sy, 2 * (y * z + x * w) * sy, 0,
          2 * (x * z + y * w) * sz, 2 * (y * z - x * w) * sz, (1 - 2 * (x * x + y * y)) * sz, 0,
          t[0], t[1], t[2], 1];
}
const xf = (m, p) => [m[0] * p[0] + m[4] * p[1] + m[8] * p[2] + m[12], m[1] * p[0] + m[5] * p[1] + m[9] * p[2] + m[13], m[2] * p[0] + m[6] * p[1] + m[10] * p[2] + m[14]];
const xv = (m, p) => [m[0] * p[0] + m[4] * p[1] + m[8] * p[2], m[1] * p[0] + m[5] * p[1] + m[9] * p[2], m[2] * p[0] + m[6] * p[1] + m[10] * p[2]];

// ── scene graph ──
const parent = new Array(j.nodes.length).fill(-1);
j.nodes.forEach((n, i) => (n.children || []).forEach(c => parent[c] = i));
const restT = j.nodes.map(n => n.translation || [0, 0, 0]);
const restR = j.nodes.map(n => n.rotation || [0, 0, 0, 1]);
const restS = j.nodes.map(n => n.scale || [1, 1, 1]);
function worlds(over) {
  const W = new Array(j.nodes.length);
  const get = i => {
    if (W[i]) return W[i];
    const n = j.nodes[i];
    let L;
    if (n.matrix && !(over && over[i])) L = n.matrix.slice();
    else { const o = (over && over[i]) || {}; L = trs(o.t || restT[i], o.r || restR[i], o.s || restS[i]); }
    return W[i] = parent[i] >= 0 ? mul(get(parent[i]), L) : L;
  };
  for (let i = 0; i < j.nodes.length; i++) get(i);
  return W;
}

// ── animation sampling ──
function slerp(a, c, t) {
  let d = a[0] * c[0] + a[1] * c[1] + a[2] * c[2] + a[3] * c[3]; let cc = c;
  if (d < 0) { d = -d; cc = c.map(v => -v); }
  if (d > 0.9995) { const r = a.map((v, i) => v + (cc[i] - v) * t); const l = Math.hypot(...r); return r.map(v => v / l); }
  const th = Math.acos(d), s = Math.sin(th), w1 = Math.sin((1 - t) * th) / s, w2 = Math.sin(t * th) / s;
  return a.map((v, i) => v * w1 + cc[i] * w2);
}
const animCache = {};
function animData(ai) {
  if (animCache[ai]) return animCache[ai];
  const an = j.animations[ai];
  const ch = an.channels.map(c => {
    const s = an.samplers[c.sampler];
    return { node: c.target.node, path: c.target.path, interp: s.interpolation || 'LINEAR', inp: acc(s.input).d, out: acc(s.output) };
  });
  let dur = 0; ch.forEach(c => dur = Math.max(dur, c.inp[c.inp.length - 1]));
  let t0 = Infinity; ch.forEach(c => t0 = Math.min(t0, c.inp[0]));
  return animCache[ai] = { ch, dur, t0 };
}
function sampleAnim(ai, t) {
  const { ch } = animData(ai);
  const over = {};
  for (const c of ch) {
    const inp = c.inp, n = c.out.n, cub = c.interp === 'CUBICSPLINE';
    const val = k => { const o = cub ? (k * 3 + 1) * n : k * n; return Array.from(c.out.d.slice(o, o + n)); };
    let v;
    if (t <= inp[0]) v = val(0);
    else if (t >= inp[inp.length - 1]) v = val(inp.length - 1);
    else {
      let k = 0; while (inp[k + 1] < t) k++;
      const f = (t - inp[k]) / (inp[k + 1] - inp[k]);
      const a = val(k), bb = val(k + 1);
      if (c.interp === 'STEP') v = a;
      else if (c.path === 'rotation') v = slerp(a, bb, f);
      else v = a.map((x, i) => x + (bb[i] - x) * f);
    }
    const o = over[c.node] = over[c.node] || {};
    if (c.path === 'translation') o.t = v; else if (c.path === 'rotation') o.r = v; else if (c.path === 'scale') o.s = v;
  }
  return over;
}

// ── gather geometry ──
const imgKey = i => { const bv = j.bufferViews[j.images[i].bufferView]; return require('crypto').createHash('md5').update(b.slice(BIN + (bv.byteOffset || 0), BIN + (bv.byteOffset || 0) + bv.byteLength)).digest('hex'); };
const prims = [];
j.nodes.forEach((n, ni) => {
  if (n.mesh == null) return;
  if (process.env.ONLY_MESHES && !process.env.ONLY_MESHES.split(',').map(Number).includes(n.mesh)) return;   // e.g. ONLY_MESHES=1
  j.meshes[n.mesh].primitives.forEach(p => {
    const mat = j.materials[p.material] || {};
    let texIdx = mat.pbrMetallicRoughness && mat.pbrMetallicRoughness.baseColorTexture ? mat.pbrMetallicRoughness.baseColorTexture.index : null;
    const sg = mat.extensions && mat.extensions.KHR_materials_pbrSpecularGlossiness;
    if (texIdx == null && sg && sg.diffuseTexture) texIdx = sg.diffuseTexture.index;
    const img = texIdx != null ? j.textures[texIdx].source : null;
    const col = (mat.pbrMetallicRoughness && mat.pbrMetallicRoughness.baseColorFactor) || (sg && sg.diffuseFactor) || [1, 1, 1, 1];
    prims.push({ node: ni, skin: n.skin, p, img, col, key: img != null ? 'img' + imgKey(img) : 'col' + col.join(',') });
  });
});
// one material per distinct texture
const matKeys = [...new Set(prims.map(p => p.key))];
const verts = []; // {prim, idx}
const P = [], N = [], UV = [], J = [], Wt = [], vNode = [];
const sub = matKeys.map(() => []);
for (const pr of prims) {
  const A = pr.p.attributes;
  const pos = acc(A.POSITION), nor = acc(A.NORMAL), uv = A.TEXCOORD_0 != null ? acc(A.TEXCOORD_0) : null;
  const jo = A.JOINTS_0 != null ? acc(A.JOINTS_0) : null, we = A.WEIGHTS_0 != null ? acc(A.WEIGHTS_0) : null;
  const ind = pr.p.indices != null ? acc(pr.p.indices).d : Float64Array.from({ length: pos.count }, (_, k) => k);
  const m = matKeys.indexOf(pr.key);
  const passes = DOUBLE ? [1, -1] : [1];
  for (const side of passes) {
    const base = P.length;
    for (let k = 0; k < pos.count; k++) {
      P.push([pos.d[k * 3], pos.d[k * 3 + 1], pos.d[k * 3 + 2]]);
      N.push([nor.d[k * 3] * side, nor.d[k * 3 + 1] * side, nor.d[k * 3 + 2] * side]);
      UV.push(uv ? [uv.d[k * 2], uv.d[k * 2 + 1]] : [0, 0]);
      J.push(jo ? Array.from(jo.d.slice(k * 4, k * 4 + 4)) : null);
      Wt.push(we ? Array.from(we.d.slice(k * 4, k * 4 + 4)) : null);
      vNode.push(pr);
    }
    for (let t = 0; t < ind.length; t += 3) {
      // glTF CCW → Unity (x mirrored) keeps CCW in mirrored space, i.e. clockwise for Unity: swap 1/2
      const a = base + ind[t], c1 = base + ind[t + 1], c2 = base + ind[t + 2];
      if (side > 0) sub[m].push(a, c2, c1); else sub[m].push(a, c1, c2);
    }
  }
}
const VC = P.length;
console.log(NAME, 'verts', VC, 'tris', sub.reduce((s, x) => s + x.length / 3, 0), 'materials', matKeys.length);

// ── skinning ──
const skinIBM = (j.skins || []).map(s => { const d = acc(s.inverseBindMatrices).d; const m = []; for (let i = 0; i < s.joints.length; i++) m.push(Array.from(d.slice(i * 16, i * 16 + 16))); return m; });
function frame(over) {
  const W = worlds(over);
  const jm = (j.skins || []).map((s, si) => s.joints.map((jn, k) => mul(W[jn], skinIBM[si][k])));
  const outP = new Array(VC), outN = new Array(VC);
  for (let v = 0; v < VC; v++) {
    const pr = vNode[v];
    if (pr.skin != null && J[v]) {
      let p = [0, 0, 0], n = [0, 0, 0];
      for (let k = 0; k < 4; k++) {
        const w = Wt[v][k]; if (w <= 0) continue;
        const m = jm[pr.skin][J[v][k]];
        const a = xf(m, P[v]), c = xv(m, N[v]);
        p[0] += a[0] * w; p[1] += a[1] * w; p[2] += a[2] * w; n[0] += c[0] * w; n[1] += c[1] * w; n[2] += c[2] * w;
      }
      outP[v] = p; outN[v] = n;
    } else { outP[v] = xf(W[pr.node], P[v]); outN[v] = xv(W[pr.node], N[v]); }
    // glTF → Unity: mirror x; then optional yaw so the model faces +Z
    let [x, y, z] = outP[v]; x = -x;
    let [nx, ny, nz] = outN[v]; nx = -nx;
    if (YAW) { const c = Math.cos(YAW), s = Math.sin(YAW); [x, z] = [x * c + z * s, -x * s + z * c]; [nx, nz] = [nx * c + nz * s, -nx * s + nz * c]; }
    const l = Math.hypot(nx, ny, nz) || 1;
    outP[v] = [x, y, z]; outN[v] = [nx / l, ny / l, nz / l];
  }
  return { P: outP, N: outN };
}

// pelvis joint for root-motion removal
let rootJoint = -1;
if (j.skins && j.skins.length) {
  const js = j.skins[0].joints;
  rootJoint = js.find(i => /pelvis|hips?\b|hip_|bip001$|j_kosi/i.test(j.nodes[i].name || '')) ?? js[0];
  console.log('  root joint', j.nodes[rootJoint].name);
}
function rootXZ(over) { if (rootJoint < 0) return [0, 0]; const W = worlds(over); return [-W[rootJoint][12], W[rootJoint][14]]; }

// ── clips ──
const clips = [];
let refRoot = null;
const anims = (j.animations || []).map(a => a.name);
const names = Object.keys(CLIPS);
if (!names.length) clips.push({ name: 'Idle', dur: 0, loop: 1, frames: [frame(null)] });
for (const cn of names) {
  const ai = anims.indexOf(CLIPS[cn].anim || CLIPS[cn]);
  if (ai < 0) { console.log('  missing anim', CLIPS[cn]); continue; }
  const { dur, t0 } = animData(ai);
  const loop = CLIPS[cn].loop != null ? CLIPS[cn].loop : (cn === 'Idle' || cn === 'Walk' || cn === 'Wave') ? 1 : 0;
  const keepRoot = !!CLIPS[cn].keepRoot;
  const fc = Math.max(2, Math.round(dur * FPS) + (loop ? 0 : 1));
  const r0 = rootXZ(sampleAnim(ai, t0));
  if (refRoot == null) refRoot = r0;
  const frames = [];
  for (let f = 0; f < fc; f++) {
    const t = t0 + (loop ? dur * f / fc : dur * f / (fc - 1));
    const over = sampleAnim(ai, t);
    const fr = frame(over);
    if (!keepRoot) {   // in-place: remove horizontal pelvis drift
      const r = rootXZ(over), dx = r[0] - refRoot[0], dz = r[1] - refRoot[1];   // pin the pelvis to the idle spot
      fr.P.forEach(p => { p[0] -= dx; p[2] -= dz; });
    }
    frames.push(fr);
  }
  clips.push({ name: cn, dur, loop, frames });
  console.log('  clip', cn, '<-', CLIPS[cn].anim || CLIPS[cn], 'dur', dur.toFixed(2), 'frames', fc);
}

// ── normalise on the first frame of Idle (height 1, feet 0, centred) ──
const ref = clips[0].frames[0].P;
let mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9];
ref.forEach(p => { for (let a = 0; a < 3; a++) { mn[a] = Math.min(mn[a], p[a]); mx[a] = Math.max(mx[a], p[a]); } });
const H = mx[1] - mn[1];
const cx = refRoot ? refRoot[0] : (mn[0] + mx[0]) / 2, cz = refRoot ? refRoot[1] : (mn[2] + mx[2]) / 2;   // skinned: centre on the pelvis
console.log('  raw bbox', mn.map(v => v.toFixed(2)), mx.map(v => v.toFixed(2)), 'height', H.toFixed(3));
let lim = 0;
clips.forEach(c => c.frames.forEach(fr => fr.P.forEach(p => { p[0] = (p[0] - cx) / H; p[1] = (p[1] - mn[1]) / H; p[2] = (p[2] - cz) / H; lim = Math.max(lim, Math.abs(p[0]), Math.abs(p[1]), Math.abs(p[2])); })));
const SCALE = Math.max(1, Math.ceil(lim / 2.0 * 4) / 4);
console.log('  max extent', lim.toFixed(2), 'pos scale', SCALE);
console.log('  normalised width', ((mx[0] - mn[0]) / H).toFixed(2), 'depth', ((mx[2] - mn[2]) / H).toFixed(2));

// ── optional procedural wing flap for static models: FLAP="x0,degrees,frames,seconds[,yMin,yPivot]" ──
if (process.env.FLAP && clips.length === 1 && clips[0].frames.length === 1) {
  const [x0, deg, fcs, secs, yMin, yPiv] = process.env.FLAP.split(',').map(Number);
  const base = clips[0].frames[0];
  let ys = 0, yn = 0;
  base.P.forEach(p => { const ax = Math.abs(p[0]); if (ax >= x0 && ax < x0 + 0.08) { ys += p[1]; yn++; } });
  const yp = !isNaN(yPiv) ? yPiv : (yn ? ys / yn : 0.5);
  console.log('  flap pivot |x|', x0, 'y', yp.toFixed(3), 'verts near pivot', yn);
  const frames = [];
  for (let f = 0; f < fcs; f++) {
    const ang = (deg * Math.sin(2 * Math.PI * f / fcs) + deg * 0.15) * Math.PI / 180;
    const P2 = [], N2 = [];
    base.P.forEach((p, v) => {
      const ax = Math.abs(p[0]), n = base.N[v];
      if (ax <= x0 || (!isNaN(yMin) && p[1] < yMin)) { P2.push(p.slice()); N2.push(n.slice()); return; }
      const sx = Math.sign(p[0]), t = Math.min(1, (ax - x0) / 0.12), w = t * t * (3 - 2 * t);
      const a = ang * w, c = Math.cos(a), sn = Math.sin(a);
      const dx = ax - x0, dy = p[1] - yp;   // work in the right-wing frame, mirror back
      P2.push([sx * (x0 + dx * c - dy * sn), yp + dx * sn + dy * c, p[2]]);
      const nx = Math.abs(n[0]) * (n[0] < 0 ? -1 : 1) * sx, ny = n[1];
      const rx = nx * c - ny * sn, ry = nx * sn + ny * c;
      N2.push([sx * rx, ry, n[2]]);
    });
    frames.push({ P: P2, N: N2 });
  }
  clips.length = 0;
  clips.push({ name: 'Idle', dur: secs, loop: 1, frames });
  clips.push({ name: 'Walk', dur: secs, loop: 1, frames });
}

// ── textures ──
fs.mkdirSync(outDir + '/Tex', { recursive: true });
const texNames = matKeys.map((k, m) => {
  const pr = prims.find(p => p.key === k);
  if (pr.img == null) return '';
  const im = j.images[pr.img], bv = j.bufferViews[im.bufferView];
  const ext = im.mimeType === 'image/png' ? '.png' : '.jpg';
  const tn = NAME + (matKeys.length > 1 ? '_' + m : '');
  fs.writeFileSync(outDir + '/Tex/' + tn + ext, b.slice(BIN + (bv.byteOffset || 0), BIN + (bv.byteOffset || 0) + bv.byteLength));
  return tn;
});

// ── write ARB2 ──
const parts = [];
const i32 = v => { const x = Buffer.alloc(4); x.writeInt32LE(v); parts.push(x); };
const f32 = v => { const x = Buffer.alloc(4); x.writeFloatLE(v); parts.push(x); };
const str = s => { const x = Buffer.from(s, 'utf8'); i32(x.length); parts.push(x); };
parts.push(Buffer.from('ARB2'));
f32(SCALE);
i32(matKeys.length);
matKeys.forEach((k, m) => { const pr = prims.find(p => p.key === k); const toSrgb = v => v <= 0.0031308 ? v * 12.92 : 1.055 * Math.pow(v, 1 / 2.4) - 0.055;
  const c = pr.img != null ? [1, 1, 1, 1] : [toSrgb(pr.col[0]), toSrgb(pr.col[1]), toSrgb(pr.col[2]), 1];   /* glTF factors are linear, the game stores sRGB */ c.forEach(f32); str(texNames[m]); });
i32(VC);
{ const x = Buffer.alloc(VC * 8); UV.forEach((u, v) => { x.writeFloatLE(u[0], v * 8); x.writeFloatLE(1 - u[1], v * 8 + 4); }); parts.push(x); }
sub.forEach(s => { i32(s.length); const x = Buffer.alloc(s.length * 4); s.forEach((v, k) => x.writeInt32LE(v, k * 4)); parts.push(x); });
i32(clips.length);
const q16 = v => Math.max(-32767, Math.min(32767, Math.round(v / SCALE * 16000)));
const q8 = v => Math.max(-127, Math.min(127, Math.round(v * 127)));
for (const c of clips) {
  str(c.name); f32(c.dur); parts.push(Buffer.from([c.loop ? 1 : 0])); i32(c.frames.length);
  for (const fr of c.frames) {
    const x = Buffer.alloc(VC * 9);
    fr.P.forEach((p, v) => { x.writeInt16LE(q16(p[0]), v * 6); x.writeInt16LE(q16(p[1]), v * 6 + 2); x.writeInt16LE(q16(p[2]), v * 6 + 4); });
    fr.N.forEach((n, v) => { x.writeInt8(q8(n[0]), VC * 6 + v * 3); x.writeInt8(q8(n[1]), VC * 6 + v * 3 + 1); x.writeInt8(q8(n[2]), VC * 6 + v * 3 + 2); });
    parts.push(x);
  }
}
const outBuf = Buffer.concat(parts);
fs.writeFileSync(outDir + '/' + NAME + '.bytes', outBuf);
console.log('  wrote', NAME + '.bytes', (outBuf.length / 1048576).toFixed(2), 'MB; textures', texNames.filter(Boolean).join(', '));

// ── preview: front (+Z camera looking -Z) and side views of frame 0 of each clip → BMP ──
if (process.env.PREVIEW) {
  const S = 160, cols = clips.length, img = Buffer.alloc(S * 2 * cols * S * 3, 40);
  const Wd = S * cols;
  clips.forEach((c, ci) => {
    const fr = c.frames[process.env.PF ? Math.min(+process.env.PF, c.frames.length - 1) : Math.floor(c.frames.length / 2)];
    [0, 1].forEach(view => {
      const zb = new Float32Array(S * S).fill(-1e9);
      const ox = ci * S, oy = view * S;
      sub.forEach(s => { for (let t = 0; t < s.length; t += 3) {
        const pts = [s[t], s[t + 1], s[t + 2]].map(v => fr.P[v]);
        const nn = fr.N[s[t]];
        // view 0: camera at +Z looking toward -Z (sees the model's front if it faces +Z); x right = -x
        const proj = p => view === 0 ? [(-p[0] * 0.9 + 0.5) * S, (1 - p[1] * 0.9 - 0.05) * S, p[2]] : [(p[2] * 0.9 + 0.5) * S, (1 - p[1] * 0.9 - 0.05) * S, -p[0]];
        const q = pts.map(proj);
        const shade = Math.max(0.15, view === 0 ? nn[2] : -nn[0]);
        const minx = Math.max(0, Math.floor(Math.min(q[0][0], q[1][0], q[2][0]))), maxx = Math.min(S - 1, Math.ceil(Math.max(q[0][0], q[1][0], q[2][0])));
        const miny = Math.max(0, Math.floor(Math.min(q[0][1], q[1][1], q[2][1]))), maxy = Math.min(S - 1, Math.ceil(Math.max(q[0][1], q[1][1], q[2][1])));
        const area = (q[1][0] - q[0][0]) * (q[2][1] - q[0][1]) - (q[2][0] - q[0][0]) * (q[1][1] - q[0][1]);
        if (Math.abs(area) < 1e-6) continue;
        for (let y = miny; y <= maxy; y++) for (let x = minx; x <= maxx; x++) {
          const w0 = ((q[1][0] - x) * (q[2][1] - y) - (q[2][0] - x) * (q[1][1] - y)) / area;
          const w1 = ((q[2][0] - x) * (q[0][1] - y) - (q[0][0] - x) * (q[2][1] - y)) / area;
          const w2 = 1 - w0 - w1;
          if (w0 < 0 || w1 < 0 || w2 < 0) continue;
          const z = w0 * q[0][2] + w1 * q[1][2] + w2 * q[2][2];
          if (z <= zb[y * S + x]) continue;
          zb[y * S + x] = z;
          const o = (((S * 2 - 1) - (oy + y)) * Wd + ox + x) * 3, g = Math.round(255 * shade);
          img[o] = g; img[o + 1] = g; img[o + 2] = g;
        }
      } });
    });
  });
  const hdr = Buffer.alloc(54); hdr.write('BM'); hdr.writeUInt32LE(54 + img.length, 2); hdr.writeUInt32LE(54, 10); hdr.writeUInt32LE(40, 14);
  hdr.writeInt32LE(Wd, 18); hdr.writeInt32LE(S * 2, 22); hdr.writeUInt16LE(1, 26); hdr.writeUInt16LE(24, 28); hdr.writeUInt32LE(img.length, 34);
  fs.writeFileSync(process.env.PREVIEW, Buffer.concat([hdr, img]));
}

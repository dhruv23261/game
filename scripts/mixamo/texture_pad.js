// Edge padding (dilation) for Meshy texture atlases: every texel NOT covered by the mesh's UV triangles gets the
// colour of the nearest covered texel. Stops the atlas background (orange) bleeding into seams, tile joints and
// far-away mip levels. usage: node texture_pad.js <mesh.obj> <in.png> <out.(jpg|png)> <outSize> [normal]
const fs = require('fs');
const { PNG } = require('pngjs');
const jpeg = require('jpeg-js');
const [objF, inF, outF, OUT, isNormal] = process.argv.slice(2);

const png = PNG.sync.read(fs.readFileSync(inF));
const W = png.width, H = png.height, src = png.data;
const UV = [], F = [];
for (const line of fs.readFileSync(objF, 'utf8').split('\n')) {
  if (line.startsWith('vt ')) { const p = line.split(/\s+/); UV.push(+p[1], +p[2]); }
  else if (line.startsWith('f ')) { const p = line.trim().split(/\s+/).slice(1).map(s => +s.split('/')[1] - 1); for (let k = 1; k + 1 < p.length; k++) F.push(p[0], p[k], p[k + 1]); }
}
// 1. mask of covered texels (rasterised UV triangles, grown by 1 px so edge texels count)
const mask = new Uint8Array(W * H);
for (let f = 0; f < F.length; f += 3) {
  const P = [0, 1, 2].map(k => [UV[F[f + k] * 2] * W, (1 - UV[F[f + k] * 2 + 1]) * H]);
  const x0 = Math.max(0, Math.floor(Math.min(P[0][0], P[1][0], P[2][0])) - 1), x1 = Math.min(W - 1, Math.ceil(Math.max(P[0][0], P[1][0], P[2][0])) + 1);
  const y0 = Math.max(0, Math.floor(Math.min(P[0][1], P[1][1], P[2][1])) - 1), y1 = Math.min(H - 1, Math.ceil(Math.max(P[0][1], P[1][1], P[2][1])) + 1);
  const [a, b, c] = P, d = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1]);
  if (Math.abs(d) < 1e-9) continue;
  for (let y = y0; y <= y1; y++) for (let x = x0; x <= x1; x++) {
    const px = x + 0.5, py = y + 0.5;
    const l1 = ((b[1] - c[1]) * (px - c[0]) + (c[0] - b[0]) * (py - c[1])) / d;
    const l2 = ((c[1] - a[1]) * (px - c[0]) + (a[0] - c[0]) * (py - c[1])) / d;
    const l3 = 1 - l1 - l2, e = -0.02;
    if (l1 >= e && l2 >= e && l3 >= e) mask[y * W + x] = 1;
  }
}
let covered = 0; for (let i = 0; i < mask.length; i++) covered += mask[i];
// 2. nearest covered texel for every texel (two raster passes, 8-neighbour propagation), then copy its colour
const N = W * H, near = new Int32Array(N).fill(-1);
for (let i = 0; i < N; i++) if (mask[i]) near[i] = i;
const d2 = (i, j) => { const dx = (i % W) - (j % W), dy = ((i / W) | 0) - ((j / W) | 0); return dx * dx + dy * dy; };
const relax = (i, j) => { const s = near[j]; if (s < 0) return; if (near[i] < 0 || d2(i, s) < d2(i, near[i])) near[i] = s; };
for (let pass = 0; pass < 2; pass++) {
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
    const i = y * W + x; if (mask[i]) continue;
    if (x > 0) relax(i, i - 1); if (y > 0) { relax(i, i - W); if (x > 0) relax(i, i - W - 1); if (x < W - 1) relax(i, i - W + 1); }
  }
  for (let y = H - 1; y >= 0; y--) for (let x = W - 1; x >= 0; x--) {
    const i = y * W + x; if (mask[i]) continue;
    if (x < W - 1) relax(i, i + 1); if (y < H - 1) { relax(i, i + W); if (x < W - 1) relax(i, i + W + 1); if (x > 0) relax(i, i + W - 1); }
  }
}
const out = Buffer.from(src);
for (let i = 0; i < N; i++) if (!mask[i] && near[i] >= 0) { const s = near[i] * 4; out[i * 4] = src[s]; out[i * 4 + 1] = src[s + 1]; out[i * 4 + 2] = src[s + 2]; out[i * 4 + 3] = 255; }
// 4. resize (box filter) + save
const S = Number(OUT), k = W / S;
const res = Buffer.alloc(S * S * 4);
for (let y = 0; y < S; y++) for (let x = 0; x < S; x++) {
  let r = 0, g = 0, b = 0, n = 0;
  for (let yy = Math.floor(y * k); yy < Math.floor((y + 1) * k); yy++) for (let xx = Math.floor(x * k); xx < Math.floor((x + 1) * k); xx++) { const j = (yy * W + xx) * 4; r += out[j]; g += out[j + 1]; b += out[j + 2]; n++; }
  const o = (y * S + x) * 4; res[o] = r / n; res[o + 1] = g / n; res[o + 2] = b / n; res[o + 3] = 255;
}
if (outF.endsWith('.png')) { const p = new PNG({ width: S, height: S }); res.copy(p.data); fs.writeFileSync(outF, PNG.sync.write(p)); }
else fs.writeFileSync(outF, jpeg.encode({ data: res, width: S, height: S }, 93).data);
console.log(`${inF.split(/[\\/]/).pop()}: ${(100 * covered / (W * H)).toFixed(1)}% texels used by the mesh, padded the rest -> ${outF.split(/[\\/]/).pop()} ${S}px${isNormal ? ' (normal map)' : ''}`);

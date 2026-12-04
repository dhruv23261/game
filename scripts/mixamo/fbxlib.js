// Minimal binary FBX (7.x) reader
const fs = require('fs'), zlib = require('zlib');
function parse(file) {
  const b = fs.readFileSync(file);
  if (b.toString('latin1', 0, 18) !== 'Kaydara FBX Binary') throw new Error('not binary fbx');
  const ver = b.readUInt32LE(23), big = ver >= 7500;
  let o = 27;
  const rd = () => { const v = big ? Number(b.readBigUInt64LE(o)) : b.readUInt32LE(o); o += big ? 8 : 4; return v; };
  function prop() {
    const t = String.fromCharCode(b[o++]);
    switch (t) {
      case 'Y': o += 2; return b.readInt16LE(o - 2);
      case 'C': return b[o++];
      case 'I': o += 4; return b.readInt32LE(o - 4);
      case 'F': o += 4; return b.readFloatLE(o - 4);
      case 'D': o += 8; return b.readDoubleLE(o - 8);
      case 'L': o += 8; return Number(b.readBigInt64LE(o - 8));
      case 'S': case 'R': { const l = b.readUInt32LE(o); o += 4; const s = t === 'S' ? b.toString('latin1', o, o + l) : b.slice(o, o + l); o += l; return s; }
      case 'f': case 'd': case 'l': case 'i': case 'b': {
        const n = b.readUInt32LE(o), enc = b.readUInt32LE(o + 4), cl = b.readUInt32LE(o + 8); o += 12;
        let raw = b.slice(o, o + cl); o += cl;
        if (enc) raw = zlib.inflateSync(raw);
        const ab = new ArrayBuffer(raw.length); new Uint8Array(ab).set(raw);
        return t === 'f' ? new Float32Array(ab, 0, n) : t === 'd' ? new Float64Array(ab, 0, n) : t === 'i' ? new Int32Array(ab, 0, n) : t === 'l' ? Array.from(new BigInt64Array(ab, 0, n), Number) : new Uint8Array(ab, 0, n);
      }
      default: throw new Error('bad prop ' + t + ' at ' + o);
    }
  }
  function node() {
    const end = rd(), np = rd(); rd();
    const nl = b[o++];
    if (end === 0) return null;
    const name = b.toString('latin1', o, o + nl); o += nl;
    const props = []; for (let i = 0; i < np; i++) props.push(prop());
    const children = [];
    while (o < end) { const c = node(); if (!c) break; children.push(c); }
    o = end;
    return { name, props, children };
  }
  const top = [];
  while (o < b.length - 200) { const n = node(); if (!n) break; top.push(n); }
  return { ver, top };
}
const child = (n, name) => n && n.children.find(c => c.name === name);
const children = (n, name) => n ? n.children.filter(c => c.name === name) : [];
function p70(n) { const r = {}; const P = child(n, 'Properties70'); if (P) for (const p of P.children) r[p.props[0]] = p.props.slice(4); return r; }
module.exports = { parse, child, children, p70 };

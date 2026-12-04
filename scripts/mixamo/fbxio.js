// Binary FBX 7.x reader/writer that keeps every property's type, so a file can be edited and written back.
const fs = require('fs'), zlib = require('zlib');

function read(file) {
  const b = fs.readFileSync(file);
  if (b.toString('latin1', 0, 18) !== 'Kaydara FBX Binary') throw new Error('not binary fbx');
  const ver = b.readUInt32LE(23), big = ver >= 7500;
  let o = 27;
  const rd = () => { const v = big ? Number(b.readBigUInt64LE(o)) : b.readUInt32LE(o); o += big ? 8 : 4; return v; };
  function prop() {
    const t = String.fromCharCode(b[o++]);
    switch (t) {
      case 'Y': o += 2; return { t, v: b.readInt16LE(o - 2) };
      case 'C': return { t, v: b[o++] };
      case 'I': o += 4; return { t, v: b.readInt32LE(o - 4) };
      case 'F': o += 4; return { t, v: b.readFloatLE(o - 4) };
      case 'D': o += 8; return { t, v: b.readDoubleLE(o - 8) };
      case 'L': o += 8; return { t, v: b.readBigInt64LE(o - 8) };
      case 'S': case 'R': { const l = b.readUInt32LE(o); o += 4; const v = Buffer.from(b.slice(o, o + l)); o += l; return { t, v }; }
      case 'f': case 'd': case 'l': case 'i': case 'b': {
        const n = b.readUInt32LE(o), enc = b.readUInt32LE(o + 4), cl = b.readUInt32LE(o + 8); o += 12;
        let raw = b.slice(o, o + cl); o += cl;
        if (enc) raw = zlib.inflateSync(raw);
        return { t, v: Buffer.from(raw), n };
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
    let hasNull = false;
    while (o < end) { const c = node(); if (!c) { hasNull = true; break; } children.push(c); }
    o = end;
    return { name, props, children, hasNull };
  }
  const top = [];
  for (;;) { const n = node(); if (!n) break; top.push(n); }
  const footId = Buffer.from(b.slice(o, o + 16));
  return { ver, top, footId, header: Buffer.from(b.slice(0, 27)) };
}

function write(fbx, file) {
  const big = fbx.ver >= 7500, W = big ? 8 : 4;
  const chunks = []; let pos = 0;
  const push = buf => { chunks.push(buf); pos += buf.length; };
  push(fbx.header);
  const u = v => { const x = Buffer.alloc(W); if (big) x.writeBigUInt64LE(BigInt(v)); else x.writeUInt32LE(v); return x; };
  function propBuf(p) {
    const t = Buffer.from(p.t, 'latin1');
    switch (p.t) {
      case 'Y': { const x = Buffer.alloc(2); x.writeInt16LE(p.v); return Buffer.concat([t, x]); }
      case 'C': return Buffer.concat([t, Buffer.from([p.v])]);
      case 'I': { const x = Buffer.alloc(4); x.writeInt32LE(p.v); return Buffer.concat([t, x]); }
      case 'F': { const x = Buffer.alloc(4); x.writeFloatLE(p.v); return Buffer.concat([t, x]); }
      case 'D': { const x = Buffer.alloc(8); x.writeDoubleLE(p.v); return Buffer.concat([t, x]); }
      case 'L': { const x = Buffer.alloc(8); x.writeBigInt64LE(p.v); return Buffer.concat([t, x]); }
      case 'S': case 'R': { const x = Buffer.alloc(4); x.writeUInt32LE(p.v.length); return Buffer.concat([t, x, p.v]); }
      default: {
        const comp = p.v.length > 128 ? zlib.deflateSync(p.v) : p.v;
        const h = Buffer.alloc(12); h.writeUInt32LE(p.n, 0); h.writeUInt32LE(comp === p.v ? 0 : 1, 4); h.writeUInt32LE(comp.length, 8);
        return Buffer.concat([t, h, comp]);
      }
    }
  }
  const cache = new Map();
  function nodeBuf(n) {
    if (cache.has(n)) return cache.get(n);
    const props = Buffer.concat(n.props.map(propBuf));
    const name = Buffer.from(n.name, 'latin1');
    let kidsLen = 0; for (const c of n.children) kidsLen += nodeBuf(c).len;
    if (n.hasNull) kidsLen += W * 3 + 1;
    const r = { props, name, len: W * 3 + 1 + name.length + props.length + kidsLen };
    cache.set(n, r); return r;
  }
  // end offsets are absolute, so build each node at its final position
  function emit(n) {
    const nb = nodeBuf(n);
    const start = pos;
    const head = Buffer.concat([u(start + nb.len), u(n.props.length), u(nb.props.length), Buffer.from([nb.name.length])]);
    push(head); push(nb.name); push(nb.props);
    for (const c of n.children) emit(c);
    if (n.hasNull) push(Buffer.alloc(W * 3 + 1));
  }
  for (const n of fbx.top) emit(n);
  push(Buffer.alloc(W * 3 + 1));                // end of top level
  push(fbx.footId);
  push(Buffer.alloc(4));
  let pad = ((pos + 15) & ~15) - pos; if (pad === 0) pad = 16;
  push(Buffer.alloc(pad));
  const v = Buffer.alloc(4); v.writeUInt32LE(fbx.ver); push(v);
  push(Buffer.alloc(120));
  push(Buffer.from([0xf8, 0x5a, 0x8c, 0x6a, 0xde, 0xf5, 0xd9, 0x7e, 0xec, 0xe9, 0x0c, 0xe3, 0x75, 0x8f, 0x29, 0x0b]));
  fs.writeFileSync(file, Buffer.concat(chunks));
}

const str = p => p && (p.t === 'S' ? p.v.toString('latin1').split('\u0000')[0] : p.v);
const child = (n, name) => n && n.children.find(c => c.name === name);
const arr = p => { const ab = new ArrayBuffer(p.v.length); new Uint8Array(ab).set(p.v);
  return p.t === 'f' ? new Float32Array(ab) : p.t === 'd' ? new Float64Array(ab) : p.t === 'i' ? new Int32Array(ab) : p.t === 'l' ? new BigInt64Array(ab) : new Uint8Array(ab); };
const setArr = (p, typed) => { p.v = Buffer.from(typed.buffer, typed.byteOffset, typed.byteLength); p.n = typed.length; };
module.exports = { read, write, str, child, arr, setArr };

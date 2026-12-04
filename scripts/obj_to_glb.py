#!/usr/bin/env python3
"""Minimal textured OBJ -> GLB (positions, normals, uvs, one embedded JPEG base colour). Used to send the split
squad heroes to Meshy rigging (model_url as a data URI).  usage: py -3 obj_to_glb.py <in.obj> <texture> <out.glb>"""
import sys, io, json, struct
from PIL import Image

src, texf, dst = sys.argv[1:4]
V, VT, VN, faces = [], [], [], []
for l in open(src):
    a = l.split()
    if not a: continue
    if a[0] == "v": V.append(tuple(map(float, a[1:4])))
    elif a[0] == "vt": VT.append(tuple(map(float, a[1:3])))
    elif a[0] == "vn": VN.append(tuple(map(float, a[1:4])))
    elif a[0] == "f": faces.append([tuple(int(x) if x else 0 for x in c.split("/")) for c in a[1:]])

key, pos, nrm, uv, idx = {}, [], [], [], []
for f in faces:
    for k in range(1, len(f) - 1):
        for c in (f[0], f[k], f[k + 1]):
            if c not in key:
                key[c] = len(pos)
                pos.append(V[c[0] - 1])
                nrm.append(VN[c[2] - 1] if len(c) > 2 and c[2] else (0, 1, 0))
                t = VT[c[1] - 1] if len(c) > 1 and c[1] else (0, 0)
                uv.append((t[0], 1 - t[1]))   # glTF uv origin is top-left
            idx.append(key[c])

img = Image.open(texf).convert("RGB")
jb = io.BytesIO(); img.save(jb, "JPEG", quality=90); jpg = jb.getvalue()

def pack(fmt, rows): return b"".join(struct.pack(fmt, *r) for r in rows)
blobs = [pack("<3f", pos), pack("<3f", nrm), pack("<2f", uv), struct.pack("<%dI" % len(idx), *idx), jpg]
views, off, binb = [], 0, b""
for b in blobs:
    views.append({"buffer": 0, "byteOffset": off, "byteLength": len(b)})
    pad = (4 - len(b) % 4) % 4
    binb += b + b"\0" * pad; off += len(b) + pad
mn = [min(p[i] for p in pos) for i in range(3)]; mx = [max(p[i] for p in pos) for i in range(3)]
gl = {
    "asset": {"version": "2.0"}, "scene": 0, "scenes": [{"nodes": [0]}],
    "nodes": [{"mesh": 0, "name": "Hero"}],
    "meshes": [{"primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2}, "indices": 3, "material": 0}]}],
    "materials": [{"pbrMetallicRoughness": {"baseColorTexture": {"index": 0}, "metallicFactor": 0, "roughnessFactor": 1}}],
    "textures": [{"source": 0, "sampler": 0}], "samplers": [{}],
    "images": [{"bufferView": 4, "mimeType": "image/jpeg"}],
    "accessors": [
        {"bufferView": 0, "componentType": 5126, "count": len(pos), "type": "VEC3", "min": mn, "max": mx},
        {"bufferView": 1, "componentType": 5126, "count": len(nrm), "type": "VEC3"},
        {"bufferView": 2, "componentType": 5126, "count": len(uv), "type": "VEC2"},
        {"bufferView": 3, "componentType": 5125, "count": len(idx), "type": "SCALAR"}],
    "bufferViews": views, "buffers": [{"byteLength": len(binb)}]}
js = json.dumps(gl).encode(); js += b" " * ((4 - len(js) % 4) % 4)
with open(dst, "wb") as o:
    o.write(struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(js) + 8 + len(binb)))
    o.write(struct.pack("<II", len(js), 0x4E4F534A) + js)
    o.write(struct.pack("<II", len(binb), 0x004E4942) + binb)
print(dst, len(pos), "verts", len(idx) // 3, "tris")

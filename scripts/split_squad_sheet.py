#!/usr/bin/env python3
"""Split the Meshy squad sheet (5 heroes in a row + assault rifle below) into separate game-ready OBJs.
usage: py -3 split_squad_sheet.py <sheet.obj> <sheet_base.png> <outDir>
Faces are assigned by centroid: y < GUN_Y -> rifle, otherwise by x cut lines (where the heroes' fingertips touch).
Heroes:  feet at y=0, centred on x/z, height 1.0 (scaled in game), facing +Z.
Rifle:   rifle convention of AssaultRifle_GameReady: barrel +Z, +Y up, z in [-0.24, 0.48] (0.72 m), grip near origin.
One shared texture (the sheet's) resized to 2048 → Squad_Atlas.png."""
import os, sys
from PIL import Image

GUN_Y = -0.05
CUTS = [-0.594, -0.214, 0.214, 0.594]
HEROES = ["Soldier", "Ranger", "Heavy", "Sniper", "Medic"]

src, tex, out = sys.argv[1:4]
os.makedirs(out, exist_ok=True)
V, VT, VN, F = [], [], [], []
for l in open(src):
    a = l.split()
    if not a:
        continue
    if a[0] == "v": V.append(tuple(map(float, a[1:4])))
    elif a[0] == "vt": VT.append(tuple(map(float, a[1:3])))
    elif a[0] == "vn": VN.append(tuple(map(float, a[1:4])))
    elif a[0] == "f": F.append([tuple(int(i) if i else 0 for i in c.split("/")) for c in a[1:]])

groups = {n: [] for n in HEROES + ["Rifle"]}
for f in F:
    cx = sum(V[c[0] - 1][0] for c in f) / len(f)
    cy = sum(V[c[0] - 1][1] for c in f) / len(f)
    if cy < GUN_Y:
        groups["Rifle"].append(f)
    else:
        groups[HEROES[sum(1 for c in CUTS if cx > c)]].append(f)


def write(name, faces, xf, nxf):
    used = sorted({c[0] for f in faces for c in f})
    pts = [xf(V[i - 1]) for i in used]
    vmap = {i: k + 1 for k, i in enumerate(used)}
    tused = sorted({c[1] for f in faces for c in f if len(c) > 1 and c[1]})
    tmap = {i: k + 1 for k, i in enumerate(tused)}
    nused = sorted({c[2] for f in faces for c in f if len(c) > 2 and c[2]})
    nmap = {i: k + 1 for k, i in enumerate(nused)}
    with open(os.path.join(out, name + ".obj"), "w") as o:
        o.write("# %s from the Meshy squad sheet (split_squad_sheet.py)\no %s\n" % (name, name))
        for p in pts: o.write("v %.6f %.6f %.6f\n" % p)
        for i in tused: o.write("vt %.6f %.6f\n" % VT[i - 1])
        for i in nused: o.write("vn %.5f %.5f %.5f\n" % nxf(VN[i - 1]))
        for f in faces:
            o.write("f " + " ".join("%d/%s/%s" % (vmap[c[0]], tmap.get(c[1], "") if len(c) > 1 else "",
                                                   nmap.get(c[2], "") if len(c) > 2 else "") for c in f) + "\n")
    return pts


def bounds(faces):
    ids = {c[0] for f in faces for c in f}
    ps = [V[i - 1] for i in ids]
    return [min(p[k] for p in ps) for k in range(3)], [max(p[k] for p in ps) for k in range(3)]


report = []
for n in HEROES:
    lo, hi = bounds(groups[n])
    s = 1.0 / (hi[1] - lo[1])
    cx, cz = (lo[0] + hi[0]) / 2, (lo[2] + hi[2]) / 2
    write("Hero_" + n, groups[n], lambda p: ((p[0] - cx) * s, (p[1] - lo[1]) * s, (p[2] - cz) * s), lambda v: v)
    report.append("%s tris=%d size=%.2fx1.00x%.2f" % (n, len(groups[n]), (hi[0] - lo[0]) * s, (hi[2] - lo[2]) * s))

# rifle: barrel points +X in the sheet -> +Z in game (yaw -90: x'=-z, z'=x)
lo, hi = bounds(groups["Rifle"])
s = 0.72 / (hi[0] - lo[0])
cx, cy, cz = (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2
OLD_YC, OLD_ZC = 0.111, 0.12   # centre of the original rifle's bounds (keeps hand/muzzle placement)
rx = lambda p: (-(p[2] - cz) * s, (p[1] - cy) * s + OLD_YC, (p[0] - cx) * s + OLD_ZC)
pts = write("Weapon_AssaultRifle", groups["Rifle"], rx, lambda v: (-v[2], v[1], v[0]))
tip = [p for p in pts if p[2] > 0.46]
muzzle_y = sum(p[1] for p in tip) / max(1, len(tip))
report.append("Rifle tris=%d depth=%.3f muzzleY=%.3f" % (len(groups["Rifle"]), (hi[2] - lo[2]) * s, muzzle_y))

im = Image.open(tex).convert("RGB")
im.resize((2048, 2048), Image.LANCZOS).save(os.path.join(out, "Squad_Atlas.png"))
print("\n".join(report))

#!/usr/bin/env python3
"""Copy the Meshy squad (5 rigged heroes + assault rifle, one shared atlas) into Unity Resources with hand-written
metas (looping clips, fixed guids so the material can reference the texture).
  Resources/Heroes/<Hero>.fbx        rigged mesh + clips Walk_Forward_While_Shooting_inplace / Rifle_Charge_inplace /
                                     Boxing_Practice_inplace (embedded texture stripped)
  Resources/Heroes/Squad_Atlas.jpg   shared base colour (heroes + rifle)
  Resources/Heroes/M_SquadHeroes.mat
  Resources/Models/Weapon_AssaultRifle.obj + Resources/Materials/M_Weapon_AssaultRifle.mat
usage: py -3 install_squad_assets.py   (needs node for mixamo/mixamo_fix.js --strip-tex)"""
import os, shutil, subprocess, hashlib
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
RES = os.path.join(HERE, "..", "unity", "Assets", "Resources")
SRC = os.path.join(os.path.expanduser("~"), "Downloads", "Squad_Meshy")
HEROES = ["Soldier", "Ranger", "Heavy", "Sniper", "Medic"]
CLIPS = [("Walk_Forward_While_Shooting_inplace", 98), ("Rifle_Charge_inplace", 15), ("Boxing_Practice_inplace", 205)]


def guid(name):   # stable per asset path, so re-running never breaks references
    return hashlib.md5(("squad-meshy/" + name).encode()).hexdigest()


def write(path, text):
    with open(path, "w", newline="\n") as f:
        f.write(text)


hd = os.path.join(RES, "Heroes")
os.makedirs(hd, exist_ok=True)

# texture
Image.open(os.path.join(SRC, "split", "Squad_Atlas.png")).convert("RGB").save(os.path.join(hd, "Squad_Atlas.jpg"), quality=92)
tex_meta = open(os.path.join(RES, "..", "Models", "Generated", "AssaultRifle", "AssaultRifle_15k_textures", "base_color.png.meta")).read()
tex_meta = tex_meta.replace("guid: a383dfcb0aaf4551a7dde554271ba5f6", "guid: " + guid("Squad_Atlas"))
write(os.path.join(hd, "Squad_Atlas.jpg.meta"), tex_meta)

# material (Standard, like the rifle; no normal / metallic maps)
mat = open(os.path.join(RES, "Materials", "M_MeshyAssaultRifle.mat")).read()
mat = mat.replace("  - _METALLICGLOSSMAP\n  - _NORMALMAP\n", "").replace("m_ValidKeywords:\n  m_InvalidKeywords", "m_ValidKeywords: []\n  m_InvalidKeywords")
mat = mat.replace("{fileID: 2800000, guid: b681e461270a41d7a424b60abaaaadf3, type: 3}", "{fileID: 0}")
mat = mat.replace("{fileID: 2800000, guid: 56269752e83b4d5a8d5d783e6f58882d, type: 3}", "{fileID: 0}")
mat = mat.replace("guid: a383dfcb0aaf4551a7dde554271ba5f6", "guid: " + guid("Squad_Atlas"))
mat = mat.replace("_Glossiness: 0.7", "_Glossiness: 0.25").replace("_Metallic: 0.5", "_Metallic: 0")
for name, folder in (("M_SquadHeroes", hd), ("M_Weapon_AssaultRifle", os.path.join(RES, "Materials"))):
    write(os.path.join(folder, name + ".mat"), mat.replace("m_Name: M_MeshyAssaultRifle", "m_Name: " + name))
    write(os.path.join(folder, name + ".mat.meta"),
          "fileFormatVersion: 2\nguid: %s\nNativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 2100000\n"
          "  userData: \n  assetBundleName: \n  assetBundleVariant: \n" % guid(name))

# rifle
shutil.copy(os.path.join(SRC, "split", "Weapon_AssaultRifle.obj"), os.path.join(RES, "Models", "Weapon_AssaultRifle.obj"))
obj_meta = open(os.path.join(RES, "Models", "AssaultRifle_GameReady.obj.meta")).read()
write(os.path.join(RES, "Models", "Weapon_AssaultRifle.obj.meta"),
      obj_meta.replace("guid: 8a5db603fc784419dac3186846468ef0", "guid: " + guid("Weapon_AssaultRifle")))

# heroes
clips = "".join(
    "    - serializedVersion: 16\n      name: %s\n      takeName: %s\n      firstFrame: 0\n      lastFrame: %d\n"
    "      wrapMode: 0\n      loopTime: 1\n      loop: 1\n" % (c, c, last) for c, last in CLIPS)
for h in HEROES:
    dst = os.path.join(hd, h + ".fbx")
    subprocess.check_call(["node", os.path.join(HERE, "mixamo", "mixamo_fix.js"),
                           os.path.join(SRC, "rig", h, h + "_Anims3.fbx"), dst, "--strip-tex"])
    write(dst + ".meta",
          "fileFormatVersion: 2\nguid: %s\nModelImporter:\n  serializedVersion: 24600\n  internalIDToNameTable: []\n"
          "  externalObjects: {}\n  materials:\n    materialImportMode: 0\n    materialName: 0\n    materialSearch: 1\n"
          "    materialLocation: 1\n    searchTexturesGlobally: 0\n  animations:\n    legacyGenerateAnimations: 4\n"
          "    bakeSimulation: 0\n    resampleCurves: 1\n    optimizeGameObjects: 0\n    removeConstantScaleCurves: 0\n"
          "    importAnimation: 1\n    clipAnimations:\n%s  meshes:\n    globalScale: 1\n    useFileScale: 1\n"
          "    isReadable: 0\n  animationType: 2\n" % (guid("Hero_" + h), clips))
    print(h, os.path.getsize(dst) // 1024, "KB")
print("done")

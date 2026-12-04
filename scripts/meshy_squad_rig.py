#!/usr/bin/env python3
"""Rig the split squad heroes on Meshy with a MIXAMO skeleton (same bone names as the game's soldier) and fetch
their clips: 690 Walk Forward While Shooting + 654 Rifle Charge + 609 Boxing Practice (all in place) -> one
merged FBX.  5 + 3*3 = 14 credits per hero. (Soldier first got 98 Run and Shoot + 609: body swings +-70 deg, not used.)
usage: py -3 meshy_squad_rig.py Soldier [Ranger ...]   (resumes from tasks.json, never pays twice)"""
import os, sys, base64
import meshy_tool as m
import meshy_frost_generate as g

OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Squad_Meshy")
g.OUT = OUT
g.STATE = os.path.join(OUT, "tasks.json")
g.BUDGET = int(os.environ.get("MESHY_BUDGET", "100"))
ACTIONS = [690, 654, 609]   # walk-forward-while-shooting (in place), rifle charge (in place), boxing idle (in place)
HEIGHT = 1.1   # chibi soldier; scaled to the old soldier's height in game anyway

s = g.load()
print("balance before:", g.balance(), "spent so far:", s.get("_spent", 0))
for n in sys.argv[1:]:
    d = os.path.join(OUT, "rig", n)
    glb = os.path.join(OUT, "split", "Hero_%s.glb" % n)
    uri = "data:model/gltf-binary;base64," + base64.b64encode(open(glb, "rb").read()).decode()
    rig = g.spend(s, n + ".rig", 5, "openapi/v1/rigging",
                  {"model_url": uri, "height_meters": HEIGHT, "skeleton_template": "mixamo"})
    r = m.poll_task("openapi/v1/rigging", rig, 900)["result"]
    m.download_model(r["rigged_character_fbx_url"], os.path.join(d, n + "_Rigged.fbx"))
    anim = g.spend(s, n + ".anim3", 3 * len(ACTIONS), "openapi/v1/animations",
                   {"rig_task_id": rig, "action_ids": ACTIONS})
    a = m.poll_task("openapi/v1/animations", anim, 900)["result"]
    m.download_model(a["animation_fbx_url"], os.path.join(d, n + "_Anims3.fbx"))
print("balance after:", g.balance(), "spent:", s.get("_spent"))

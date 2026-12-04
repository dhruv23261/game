#!/usr/bin/env python3
"""Rig a textured Meshy model and fetch walk + one attack clip (5 + 3 credits).
Usage: meshy_rig.py <downloads folder> <ModelName> <action_id> <height_m>"""
import os, sys
import meshy_frost_generate as g
import meshy_tool as m

folder, name, action, height = sys.argv[1], sys.argv[2], int(sys.argv[3]), float(sys.argv[4])
clip = sys.argv[5] if len(sys.argv) > 5 else "Attack"
g.OUT = os.path.join(os.path.expanduser("~"), "Downloads", folder)
g.STATE = os.path.join(g.OUT, "tasks.json")
s = g.load()
d = os.path.join(g.OUT, name)
rig = g.spend(s, name + ".rig", 5, "openapi/v1/rigging",
              {"input_task_id": s[name + ".refine"], "height_meters": height})
r = m.poll_task("openapi/v1/rigging", rig, 900)
m.download_model(r["result"]["basic_animations"]["walking_fbx_url"], os.path.join(d, "Walk.fbx"))
anim = g.spend(s, name + ".anim%d" % action, 3, "openapi/v1/animations",
               {"rig_task_id": rig, "action_id": action})
a = m.poll_task("openapi/v1/animations", anim, 900)
m.download_model(a["result"]["animation_fbx_url"], os.path.join(d, clip + ".fbx"))
print("spent:", s["_spent"], "balance:", g.balance())

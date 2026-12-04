#!/usr/bin/env python3
"""Level 5 "Desert" refresh props (28 Nov 2026). User approved up to ~150 credits.
Costs: EnemyCamp 20+10, GatePillar 20+10, Watchtower/SupplyCart/Sandbags/RockWall/Palm 5+10 each = 135.
Run:  set MESHY_BUDGET=150 && py -3 meshy_level5.py   (resumable: task ids saved, never pays twice)"""
import os
import meshy_frost_generate as g

g.OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Level5_Meshy")
g.STATE = os.path.join(g.OUT, "tasks.json")
g.BUDGET = int(os.environ.get("MESHY_BUDGET", "150"))
os.makedirs(g.OUT, exist_ok=True)
g.MODELS = {
    "EnemyCamp": ("meshy-6", 20, 16000, False,
        "Desert enemy war camp headquarters, large dark red and maroon canvas command tent with a round emblem on "
        "the front, wooden poles, red pennant flags on top, wooden crates and barrels around its base, bright "
        "stylized mobile game prop, warm colours, front view"),
    "GatePillar": ("meshy-6", 20, 9000, False,
        "Tall sandstone castle gate pillar, carved stone blocks, a long royal blue cloth banner with a white crown "
        "emblem hanging on its front, an iron wall torch bracket with a burning flame on top, stylized mobile game "
        "prop, warm desert colours, front view"),
    "Watchtower": ("meshy-6-lite", 5, 5000, False,
        "Wooden desert watchtower on four tall log legs with cross braces, small platform hut with a red cloth "
        "roof on top, ladder, stylized mobile game prop"),
    "SupplyCart": ("meshy-6-lite", 5, 5000, False,
        "Wooden two-wheeled desert supply cart with a red striped cloth canopy, loaded with wooden crates and "
        "sacks, stylized mobile game prop, warm colours"),
    "Sandbags": ("meshy-6-lite", 5, 4000, False,
        "Low curved wall of stacked beige sandbags, military barricade, stylized mobile game prop"),
    "RockWall": ("meshy-6-lite", 5, 4000, False,
        "Long low wall of chunky light grey stone blocks and boulders, stylized low poly game rock barrier, "
        "smooth clean shapes, mobile game prop"),
    "Palm": ("meshy-6-lite", 5, 4000, False,
        "Stylized desert palm tree, slightly curved ringed trunk, bright green fronds, mobile game prop"),
}

if __name__ == "__main__":
    g.main([])

# 28 Nov 2026 (user approved ~44 more credits): a sand golem thrower, rigged.
# Rig clips: Attack = Over Shoulder Throw (421), Roar = Angry Ground Stomp (255), Death = Dead (8); Walk = rig walk.
THROWER = ("meshy-6", 20, 16000, True,
    "Hulking desert sand golem monster made of cracked sandstone rock chunks and packed sand, broad shoulders, "
    "long heavy arms with big rocky fists, small head with glowing orange eyes, sand trickling from the cracks, "
    "stylized mobile game monster, standing upright in a T-pose, arms straight out, legs apart")

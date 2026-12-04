#!/usr/bin/env python3
"""Level 4 "Haunted Graveyard" Meshy assets (28 Nov 2026, user asked for a new zombie + a better castle gate).
Budget 100 credits: models 20+10 / 20+10 / 5+10 = 75, ghoul rig 5 + 3 clips 9 = 89.
Run:  set MESHY_BUDGET=100 && py -3 meshy_level4.py      (resumable: task ids saved, never pays twice)
Rig:  py -3 meshy_rig.py Level4_Meshy Ghoul 464 1.6 Attack   (Leap and Punch)
      py -3 meshy_rig.py Level4_Meshy Ghoul 386 1.6 Roar     (Zombie Scream)
      py -3 meshy_rig.py Level4_Meshy Ghoul 8 1.6 Death      (Dead)"""
import os
import meshy_frost_generate as g

g.OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Level4_Meshy")
g.STATE = os.path.join(g.OUT, "tasks.json")
g.BUDGET = int(os.environ.get("MESHY_BUDGET", "100"))
os.makedirs(g.OUT, exist_ok=True)
g.MODELS = {
    "Ghoul": ("meshy-6", 20, 16000, True,
        "Scary skinny graveyard ghoul zombie, hunched wiry body, long arms with sharp black claws, pale grey-green "
        "rotting skin, glowing yellow eyes, wide jaw with jagged teeth, torn dark rags, bare feet, stylized mobile "
        "game enemy, standing upright in a T-pose, arms straight out, legs apart"),
    "CastleFront": ("meshy-6", 20, 18000, False,
        "Front facade of a haunted gothic castle gatehouse, two tall round dark stone towers with pointed slate "
        "roofs and battlements joined by a thick wall, one big empty arched gateway passage in the middle, glowing "
        "green windows, carved skull above the arch, flat back, stylized mobile game prop, front view"),
    "CastleDoor": ("meshy-6-lite", 5, 4000, False,
        "Heavy arched castle double door, dark oak planks bound with black iron bands and big rivets, iron ring "
        "handles, flat slab, stylized mobile game prop, front view"),
}

if __name__ == "__main__":
    g.main([])

# 28 Nov 2026 (user: the ghouls "don't even look like zombies") — a classic rotting zombie instead, played with
# Meshy's "Mummy Stagger" walk (113). Rig: Attack 382, Roar 386, Death 8, then Walk 113 LAST (it overwrites Walk.fbx).
ZOMBIE = ("meshy-6", 20, 16000, True,
    "Classic scary horror zombie, stocky hunched man, rotting grey-green skin with dark wounds and bruises, torn "
    "dirty white shirt and ripped brown trousers, exposed ribs through the torn shirt, bloody open mouth, sunken "
    "glowing red eyes, messy hair, bare feet, stylized mobile game zombie enemy, standing upright in a T-pose, "
    "arms straight out, legs apart")

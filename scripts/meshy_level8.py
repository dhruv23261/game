#!/usr/bin/env python3
"""Level 8 final boss "THE OVERLORD". User allowed up to 500 credits, 250 preferred:
models 135 here + two rigs with three clips each (28) = 163. Run with MESHY_BUDGET=250."""
import os
import meshy_frost_generate as g

g.OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Level8_Meshy")
g.STATE = os.path.join(g.OUT, "tasks.json")
g.BUDGET = 250
g.MODELS = {
    "Overlord": ("meshy-6", 20, 22000, True,
        "Terrifying giant undead warlord boss, massive muscular rotting grey-green zombie humanoid, heavy black "
        "iron armor with spikes on shoulders, jagged iron crown, glowing purple eyes and glowing purple cracks in "
        "chest, torn dark red cape strips, standing upright in a T-pose, arms straight out, legs apart"),
    "Demon": ("meshy-6", 20, 24000, True,
        "Enormous nightmare demon zombie final form, hulking humanoid beast, black charred skin with glowing "
        "magenta veins, huge curved horns, exposed bone ribs and spine spikes, giant clawed hands, fanged open "
        "mouth, standing upright in a T-pose, arms straight out, legs apart"),
    "CitadelGate": ("meshy-6", 20, 14000, False,
        "Huge dark gothic fortress gateway, two black stone towers with spikes joined by an arch with a giant "
        "carved skull on top, wide open passage in the middle, glowing purple windows, stylized game prop"),
    "SkullPillar": ("meshy-6-lite", 5, 3500, False,
        "Tall black obsidian pillar stacked with carved skulls, topped by a glowing purple crystal, game prop"),
    "SoulTotem": ("meshy-6-lite", 5, 4000, False,
        "Evil floating totem, big glowing purple crystal held by curved black bone claws on a stone base, game prop"),
    "Hellhound": ("meshy-6-lite", 5, 5000, False,
        "Stylized undead hellhound monster in a running pose, black skin, exposed ribs, glowing purple eyes, bone "
        "spikes along the back, full body, mobile game enemy"),
}

if __name__ == "__main__":
    g.main([])

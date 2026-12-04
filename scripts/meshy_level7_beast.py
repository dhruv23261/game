#!/usr/bin/env python3
"""Level 7 final boss, third version: a savage walking beast + one small dragon (used twice).
User approved about 59 credits (45 here, 5 rig + 9 for three clips)."""
import os
import meshy_frost_generate as g

g.OUT = os.path.join(os.path.expanduser("~"), "Downloads", "Level7_Beast_Meshy")
g.STATE = os.path.join(g.OUT, "tasks.json")
g.BUDGET = 60
g.MODELS = {
    "Behemoth": ("meshy-6", 20, 24000, True,
        "Savage hulking ogre-like ice beast monster, humanoid, massive muscular body with shaggy dark charcoal "
        "fur, enormous gaping jaw with long curved tusks, glowing red eyes, jagged ice spikes bursting from "
        "shoulders and back, bone armor, huge clawed hands, ferocious, standing upright in a T-pose, arms "
        "straight out, legs apart"),
    "Whelp": ("meshy-6-lite", 5, 5000, False,
        "Small stylized baby ice dragon flying, wings spread wide and open, pale blue scales, white horns, "
        "glowing eyes, fierce, full body, mobile game enemy"),
}

if __name__ == "__main__":
    g.main([])
